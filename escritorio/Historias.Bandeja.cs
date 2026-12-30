namespace Gineco;

internal sealed partial class Historias
{
    private readonly List<(EstadoConsulta? Estado, string Nombre, RadioButton Boton)> filtros = [];
    private List<FilaHistoria> filasBandeja = [];
    private EstadoConsulta? estadoSeleccionado = EstadoConsulta.Pendiente;
    private readonly ComboBox periodoBandeja = new()
    {
        Name = "periodoBandeja",
        AccessibleName = "Filtrar por fecha",
        Width = 142,
        DropDownStyle = ComboBoxStyle.DropDownList
    };
    private PeriodoBandeja Periodo => (PeriodoBandeja)periodoBandeja.SelectedIndex;
    private readonly Button buscarEnTodas = Estilo.Boton("Buscar en todas");
    private readonly Button limpiarBusqueda = Estilo.Boton("×");
    private readonly ContextMenuStrip menuHistoria = new() { AccessibleName = "Acciones de la historia" };

    private void PrepararMenuHistoria()
    {
        AgregarOpcionDeHistoria(abrir);
        AgregarOpcionDeHistoria(imprimir);
        AgregarOpcionDeHistoria(exportar);
        AgregarOpcionDeHistoria(indicaciones);
        menuHistoria.Items.Add(new ToolStripSeparator());
        AgregarOpcionDeHistoria(retirar);
        lista.MultiSelect = usuario.Administrador;
        if (usuario.Administrador)
        {
            int inicio = -1;
            lista.CellMouseDown += (_, e) =>
            {
                if (e.Button == MouseButtons.Left) inicio = e.RowIndex;
            };
            lista.MouseUp += (_, _) => inicio = -1;
            lista.MouseCaptureChanged += (_, _) => { if (!lista.Capture) inicio = -1; };
            lista.CellMouseEnter += (_, e) =>
            {
                if (inicio < 0 || e.RowIndex < 0) return;
                foreach (DataGridViewRow fila in lista.Rows)
                    fila.Selected = fila.Index >= Math.Min(inicio, e.RowIndex) && fila.Index <= Math.Max(inicio, e.RowIndex);
            };
            var mover = new ToolStripMenuItem("Mover al listado");
            foreach (var (nombre, estado) in new (string, EstadoConsulta?)[] {
                ("Pendientes", EstadoConsulta.Pendiente), ("En atención", EstadoConsulta.EnAtencion),
                ("Finalizadas", EstadoConsulta.Finalizada), ("Impresas", EstadoConsulta.Impresa), ("Según estado clínico", null) })
                mover.DropDownItems.Add(nombre, null, (_, _) => MoverSeleccion(estado));
            menuHistoria.Items.Add(mover);
        }

        lista.CellContextMenuStripNeeded += (_, evento) => evento.ContextMenuStrip = evento.RowIndex >= 0 ? menuHistoria : null;
        lista.CellMouseDown += SeleccionarFilaConClicDerecho;
        menuHistoria.Opening += (_, _) => ActualizarAcciones();
        Disposed += (_, _) => menuHistoria.Dispose();
    }

    private FilaHistoria[] FilasSeleccionadas() => lista.SelectedRows.Cast<DataGridViewRow>()
        .Select(fila => fila.DataBoundItem).OfType<FilaHistoria>().ToArray();

    private void MoverSeleccion(EstadoConsulta? estado)
    {
        archivo.MoverEnBandeja(usuario, FilasSeleccionadas().Select(fila => fila.Clave), estado);
        Recargar();
    }

    private void AgregarOpcionDeHistoria(Button boton)
    {
        var opcion = new ToolStripMenuItem(boton.Text) { Enabled = boton.Enabled };
        boton.EnabledChanged += (_, _) => opcion.Enabled = boton.Enabled;
        boton.TextChanged += (_, _) => opcion.Text = boton.Text;
        opcion.Click += (_, _) => boton.PerformClick();
        menuHistoria.Items.Add(opcion);
    }

    private void SeleccionarFilaConClicDerecho(object? remitente, DataGridViewCellMouseEventArgs evento)
    {
        if (evento.Button != MouseButtons.Right || evento.RowIndex < 0) return;
        if (lista.Rows[evento.RowIndex].Selected) return;
        lista.ClearSelection();
        lista.CurrentCell = lista.Rows[evento.RowIndex].Cells[Math.Max(0, evento.ColumnIndex)];
        lista.Rows[evento.RowIndex].Selected = true;
    }

    private Control CrearBarraSuperior(Control acciones, Button? configuracion, IActualizaciones? actualizaciones)
    {
        var barra = new TableLayoutPanel
        {
            Name = "barraSuperior",
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Estilo.Papel,
            Padding = new Padding(0, 0, 16, 0)
        };
        barra.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        barra.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        barra.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        acciones.Dock = DockStyle.Fill;
        acciones.Margin = Padding.Empty;
        barra.Controls.Add(acciones, 0, 0);

        var derecha = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            Anchor = AnchorStyles.Right | AnchorStyles.Top,
            Margin = new Padding(6, 7, 0, 6)
        };
        if (configuracion is not null) derecha.Controls.Add(configuracion);
        if (actualizaciones is not null) PrepararActualizaciones(derecha, actualizaciones);
        foreach (Control boton in derecha.Controls) boton.Margin = new Padding(0, 14, 8, 0);
        derecha.Controls.Add(CrearBusqueda());
        barra.Controls.Add(derecha, 1, 0);
        return barra;
    }

    private Control CrearBusqueda()
    {
        var busqueda = new FlowLayoutPanel
        {
            Name = "busquedaPaciente",
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = Padding.Empty
        };
        var rotulo = Estilo.Texto("Buscar paciente", 10, true);
        rotulo.Margin = new Padding(0, 0, 0, 3);
        buscar.Name = "buscarPaciente";
        buscar.AccessibleName = "Buscar paciente por nombre, cédula o NSS";
        buscar.Width = 225;
        buscar.Margin = new Padding(0, 3, 4, 0);
        limpiarBusqueda.Name = "limpiarBusqueda";
        limpiarBusqueda.AccessibleName = "Limpiar búsqueda";
        limpiarBusqueda.MinimumSize = new Size(34, 30);
        limpiarBusqueda.Padding = new Padding(6, 0, 6, 0);
        limpiarBusqueda.Margin = new Padding(0, 1, 0, 0);
        limpiarBusqueda.Visible = false;
        limpiarBusqueda.Click += (_, _) => { buscar.Clear(); buscar.Focus(); };
        ayudas.SetToolTip(limpiarBusqueda, "Limpiar búsqueda (Esc)");
        buscar.TextChanged += (_, _) => limpiarBusqueda.Visible = buscar.Text.Length > 0;
        var fila = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, Padding = Padding.Empty };
        fila.Controls.AddRange([buscar, limpiarBusqueda]);
        busqueda.Controls.AddRange([rotulo, fila]);
        return busqueda;
    }

    private Control CrearFiltros()
    {
        var barra = Estilo.Barra(DockStyle.Top);
        barra.AccessibleName = "Filtrar historias por estado";
        barra.Padding = new Padding(16, 4, 16, 8);
        AgregarFiltro(barra, EstadoConsulta.Pendiente, "Pendientes", "Pacientes derivadas o pendientes de abrir");
        AgregarFiltro(barra, EstadoConsulta.EnAtencion, "En atención", "Historias abiertas o guardadas como borrador");
        AgregarFiltro(barra, EstadoConsulta.Finalizada, "Finalizadas", "Historias cerradas listas para imprimir");
        AgregarFiltro(barra, EstadoConsulta.Impresa, "Impresas", "Historias enviadas a la cola de impresión");
        AgregarFiltro(barra, null, "Todas", "Mostrar todas las atenciones del período elegido");
        periodoBandeja.Margin = new Padding(8, 8, 6, 3);
        periodoBandeja.Items.AddRange(["Todas las fechas", "Hoy", "Este turno"]);
        periodoBandeja.SelectedIndex = (int)PeriodoBandeja.TodasLasFechas;
        ayudas.SetToolTip(periodoBandeja, "Filtrar por fecha del hospital o por el turno actual (8:00 a. m. – 8:00 p. m.)");
        periodoBandeja.SelectedIndexChanged += (_, _) =>
        {
            ActualizarContadores();
            Filtrar();
        };
        barra.Controls.Add(periodoBandeja);
        ayudas.SetToolTip(buscarEnTodas, "Mostrar coincidencias en todos los estados");
        buscarEnTodas.Click += (_, _) => filtros.Single(filtro => filtro.Estado is null).Boton.Checked = true;
        barra.Controls.Add(buscarEnTodas);
        barra.Paint += (_, evento) =>
        {
            using var linea = new Pen(Estilo.Linea);
            evento.Graphics.DrawLine(linea, 0, barra.Height - 1, barra.Width, barra.Height - 1);
        };
        return barra;
    }

    private void AgregarFiltro(Control barra, EstadoConsulta? estado, string nombre, string descripcion)
    {
        var boton = new RadioButton
        {
            Text = nombre,
            Appearance = Appearance.Button,
            AutoSize = true,
            MinimumSize = new Size(0, 38),
            Padding = new Padding(8, 0, 8, 0),
            Margin = new Padding(0, 3, 5, 3),
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false,
            Checked = estadoSeleccionado == estado
        };
        ayudas.SetToolTip(boton, descripcion);
        PintarFiltro(boton);
        boton.CheckedChanged += (_, _) =>
        {
            PintarFiltro(boton);
            if (!boton.Checked) return;
            estadoSeleccionado = estado;
            Filtrar();
        };
        barra.Controls.Add(boton);
        filtros.Add((estado, nombre, boton));
    }

    private static void PintarFiltro(RadioButton boton)
    {
        boton.BackColor = boton.Checked ? Estilo.Principal : Estilo.Papel;
        boton.ForeColor = boton.Checked
            ? (SystemInformation.HighContrast ? SystemColors.HighlightText : Color.White)
            : Estilo.Tinta;
        boton.FlatAppearance.CheckedBackColor = Estilo.Principal;
        boton.FlatAppearance.BorderColor = boton.Checked ? Estilo.Principal : Estilo.Linea;
    }

    private sealed record FilaHistoria(Atencion? Atencion, FilaAdmision? Admision)
    {
        internal string Clave => Admision is null ? $"h:{Atencion!.Id}" : $"d:{Admision.Id}";
        internal EstadoConsulta? Carpeta { get; init; }
        internal EstadoTrabajoImpresion? Impresion { get; init; }
        internal EstadoConsulta Listado => Carpeta ?? Situacion;
        public string Nombre => Atencion?.Nombre ?? Admision!.Nombre;
        public string Cedula => Atencion?.Valor("cedula") ?? Admision!.Cedula;
        internal string Nss => Atencion?.Valor("nss") ?? Admision!.Nss;
        internal DateTime FechaBandeja => Admision?.Llegada ?? Atencion!.Fecha;
        public string Fecha => Clinica.FechaPresentada(FechaBandeja);
        public string Visita => Admision is null ? "" : $"#{Admision.Visita}";
        internal EstadoConsulta Situacion => Admision?.Situacion ?? EstadoLocal(Atencion!);
        public string Estado => Impresion switch
        {
            EstadoTrabajoImpresion.Error => "Impresión fallida",
            EstadoTrabajoImpresion.EnCola => "Imprimiendo…",
            EstadoTrabajoImpresion.Completado => "Impresa ✓",
            _ => EstadoClinico
        };
        private string EstadoClinico => Admision?.Estado ?? (Situacion switch
        {
            EstadoConsulta.Impresa => "Impresa",
            EstadoConsulta.Finalizada => "Finalizada",
            _ => "Borrador"
        });

        private static EstadoConsulta EstadoLocal(Atencion historia) =>
            historia.Impresa ? EstadoConsulta.Impresa : historia.Finalizada ? EstadoConsulta.Finalizada : EstadoConsulta.EnAtencion;
    }

    private void Recargar()
    {
        atenciones = archivo.Listar(usuario);
        admisiones = archivo.Bandeja();
        var vinculadas = admisiones.Where(a => a.Historia.HasValue).ToDictionary(a => a.Historia!.Value);
        filasBandeja = admisiones.Where(a => !a.Historia.HasValue).Select(a => new FilaHistoria(null, a))
            .Concat(atenciones.Select(a => new FilaHistoria(a, vinculadas.GetValueOrDefault(a.Id)))).ToList();
        var carpetas = archivo.Carpetas();
        var trabajos = archivo.TrabajosVigentes();
        filasBandeja = filasBandeja.Select(fila => fila with
        {
            Carpeta = carpetas.TryGetValue(fila.Clave, out var carpeta) ? carpeta : null,
            Impresion = fila.Atencion is { } historia ? trabajos.GetValueOrDefault(historia.Id)?.Estado : null
        }).ToList();
        ActualizarContadores();
        Filtrar(cambiaVista: false);
    }

    private void ActualizarContadores()
    {
        var cantidades = FilasDelPeriodo().CountBy(fila => fila.Listado).ToDictionary();
        foreach (var (estado, nombre, boton) in filtros)
        {
            int cantidad = estado is { } situacion ? cantidades.GetValueOrDefault(situacion) : cantidades.Values.Sum();
            boton.Text = $"{nombre} ({cantidad})";
        }
    }

    private IEnumerable<FilaHistoria> FilasDelPeriodo()
    {
        var ahora = Clinica.HoraHospital();
        return filasBandeja.Where(fila => FiltroDeHistorias.Incluye(Periodo, fila.FechaBandeja, ahora));
    }

    /// <summary>Vuelve a llenar la lista. Si el médico cambió el filtro o la búsqueda, empieza por la
    /// primera coincidencia; si solo se actualizaron los datos, conserva la posición y nunca
    /// sustituye a la paciente elegida por otra.</summary>
    private void Filtrar(bool cambiaVista = true)
    {
        menuHistoria.Close();
        if (cambiaVista) ultimoGuardado = null;
        bool habiaFilas = lista.Rows.Count > 0;
        int posicion = cambiaVista ? -1 : lista.FirstDisplayedScrollingRowIndex;
        string? primera = posicion > 0 ? (lista.Rows[posicion].DataBoundItem as FilaHistoria)?.Clave : null;
        var elegida = Seleccion;
        var seleccionadas = FilasSeleccionadas().Select(fila => fila.Clave).ToHashSet();
        var consulta = buscar.Text.Trim();
        string identificador = FiltroDeHistorias.Identificador(consulta);
        var visibles = FilasDelPeriodo()
            .Where(fila => estadoSeleccionado is null || fila.Listado == estadoSeleccionado)
            .Where(fila => FiltroDeHistorias.Coincide(fila.Nombre, fila.Cedula, fila.Nss, consulta, identificador))
            .ToList();
        lista.DataSource = visibles;
        if (!RestaurarSeleccion(visibles, elegida) && !cambiaVista && habiaFilas) QuitarSeleccion();
        if (seleccionadas.Count > 1)
            foreach (DataGridViewRow fila in lista.Rows)
                fila.Selected = fila.DataBoundItem is FilaHistoria historia && seleccionadas.Contains(historia.Clave);
        bool ampliar = visibles.Count == 0 && consulta.Length > 0 && estadoSeleccionado is not null;
        buscarEnTodas.Visible = ampliar;
        string resumen = ampliar
            ? $"Sin coincidencias en {filtros.Single(filtro => filtro.Estado == estadoSeleccionado).Nombre}"
            : TextoDeResultados(visibles.Count, consulta);
        bandejaVacia.Text = resumen;
        siguientePaso.Text = visibles.Count == 0 ? SiguientePaso(consulta, ampliar) : "";
        zonaVacia.Visible = visibles.Count == 0;
        resultados.Text = visibles.Count == 0 ? "" : resumen;
        lista.Visible = visibles.Count > 0;
        RestaurarPosicion(visibles, posicion, primera);
        ActualizarAvisoGuardado(visibles);
        ActualizarAcciones();
    }

    private void RestaurarPosicion(List<FilaHistoria> visibles, int posicion, string? primera)
    {
        if (posicion < 0 || lista.Rows.Count == 0 || lista.DisplayedRowCount(true) == 0) return;
        int ancla = primera is null ? -1 : visibles.FindIndex(fila => fila.Clave == primera);
        lista.FirstDisplayedScrollingRowIndex = ancla >= 0 ? ancla : Math.Min(posicion, lista.Rows.Count - 1);
    }

    private void QuitarSeleccion()
    {
        lista.CurrentCell = null;
        lista.ClearSelection();
    }

    private bool RestaurarSeleccion(List<FilaHistoria> visibles, FilaHistoria? elegida)
    {
        if (elegida is null) return false;
        int indice = visibles.FindIndex(fila => elegida.Admision is { } d
            ? fila.Admision?.Id == d.Id : fila.Atencion?.Id == elegida.Atencion!.Id);
        if (indice >= 0) lista.CurrentCell = lista.Rows[indice].Cells[0];
        return indice >= 0;
    }

    /// <summary>Sin filas, la bandeja dice qué pasa y, debajo, qué se puede hacer.</summary>
    private Control PrepararZonaVacia()
    {
        bandejaVacia.TextAlign = ContentAlignment.BottomCenter;
        bandejaVacia.Font = Estilo.Fuente(14, true);
        bandejaVacia.ForeColor = Estilo.Tinta;
        bandejaVacia.Padding = new Padding(16, 0, 16, 4);
        siguientePaso.Name = "siguientePaso";
        siguientePaso.Dock = DockStyle.Bottom;
        siguientePaso.TextAlign = ContentAlignment.TopCenter;
        siguientePaso.Font = Estilo.Fuente(11);
        siguientePaso.Padding = new Padding(16, 4, 16, 0);
        zonaVacia.Controls.Add(bandejaVacia);
        zonaVacia.Controls.Add(siguientePaso);
        zonaVacia.SizeChanged += (_, _) => siguientePaso.Height = zonaVacia.ClientSize.Height / 2;
        return zonaVacia;
    }

    private string SiguientePaso(string consulta, bool ampliar)
    {
        if (filasBandeja.Count == 0) return "Pulsa «Nueva historia» (Ctrl+N) para crear la primera.";
        if (ampliar) return "Pulsa «Buscar en todas» para buscar también en los demás estados.";
        if (Periodo != PeriodoBandeja.TodasLasFechas) return "Elige «Todas las fechas» para ver otros días.";
        if (consulta.Length > 0) return "Revisa la escritura o prueba con la cédula o el NSS.";
        return estadoSeleccionado == EstadoConsulta.Pendiente
            ? "Las pacientes que envíe Admisión aparecerán aquí. Para atender a otra, pulsa «Nueva historia» (Ctrl+N)."
            : "Elige otro estado arriba para ver más historias.";
    }

    private string TextoDeResultados(int cantidad, string consulta) => cantidad switch
    {
        0 when filasBandeja.Count == 0 => "Todavía no hay historias",
        0 when consulta.Length != 0 => "No se encontraron pacientes",
        0 when estadoSeleccionado == EstadoConsulta.Pendiente => "No hay pacientes pendientes",
        0 => "No hay historias en esta vista",
        1 => "1 historia",
        _ => $"{cantidad} historias"
    };
}
