namespace Gineco;

internal sealed class Configuracion : Form
{
    private readonly Archivo archivo;
    private readonly Medico usuario;
    private readonly ComboBox perfil = new() { Width = 275, DropDownStyle = ComboBoxStyle.DropDownList, Name = "perfilConfiguracion" };
    private readonly DataGridView campos = Estilo.Tabla("Campos predeterminados");
    private readonly DataGridView propuestas = Estilo.Tabla("Propuestas de los médicos");
    private readonly Label sinPropuestas = Estilo.MensajeVacio("Todavía no hay propuestas para este perfil.");
    private readonly Button aceptar = Estilo.Boton("Usar propuesta como predeterminado");
    private PerfilClinico activo = new("", "", []);
    private readonly Label estado = Estilo.Texto("", 10);
    private bool cargando;
    private bool modificado;

    internal Configuracion(Archivo archivo, Medico usuario, Action<Form>? administrarUsuarios = null)
    {
        archivo.ExigirAdministrador(usuario);
        this.archivo = archivo;
        this.usuario = usuario;
        Estilo.Ventana(this);
        Text = "Configuración interna";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(1000, 700);
        MinimumSize = new Size(780, 546);
        var pestanas = new TabControl
        {
            Dock = DockStyle.Fill,
            Padding = new Point(14, 8),
            DrawMode = TabDrawMode.OwnerDrawFixed,
            AccessibleName = "Secciones de configuración"
        };
        pestanas.DrawItem += DibujarPestana;
        var fundido = new Fundido();
        pestanas.Deselecting += (_, _) => fundido.Preparar(pestanas);
        pestanas.Selected += (_, _) => fundido.Revelar();
        Disposed += (_, _) => fundido.Dispose();
        pestanas.TabPages.Add(PaginaPerfiles());
        pestanas.TabPages.Add(PaginaCorrecciones());
        pestanas.TabPages.Add(new TabPage("Sugerencias de medicamentos")
        {
            BackColor = Estilo.Fondo,
            Controls = { new ConfigurarMedicacion(archivo, usuario) }
        });
        var marco = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18, 0, 18, 12) };
        marco.Controls.Add(pestanas);
        Controls.Add(marco);
        estado.Dock = DockStyle.Bottom;
        estado.Padding = new Padding(22, 0, 22, 7);
        estado.ForeColor = Estilo.Guardar;
        estado.Visible = false;
        Controls.Add(estado);
        var barra = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Estilo.Papel,
            Padding = new Padding(16, 8, 16, 8)
        };
        barra.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        barra.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        barra.Paint += (_, evento) =>
        {
            using var linea = new Pen(Estilo.Linea);
            evento.Graphics.DrawLine(linea, 0, 0, barra.Width, 0);
        };
        var izquierda = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        var respaldos = Estilo.Boton("Copias de seguridad");
        respaldos.Click += (_, _) =>
        {
            using var ventana = new VentanaRespaldos(archivo, usuario);
            if (ventana.ShowDialog(this) == DialogResult.OK) DialogResult = DialogResult.Retry;
        };
        izquierda.Controls.Add(respaldos);
        if (administrarUsuarios is not null)
        {
            var usuarios = Estilo.Boton("Control de usuarios");
            usuarios.Click += (_, _) => administrarUsuarios(this);
            izquierda.Controls.Add(usuarios);
        }
        var diagnostico = Estilo.Boton("Exportar diagnóstico");
        diagnostico.Click += (_, _) => ExportarDiagnostico();
        izquierda.Controls.Add(diagnostico);
        var cerrar = Estilo.Boton("Cerrar");
        cerrar.Margin = new Padding(0, 3, 0, 3);
        cerrar.DialogResult = DialogResult.Cancel;
        barra.Controls.Add(izquierda, 0, 0);
        barra.Controls.Add(cerrar, 1, 0);
        Controls.Add(barra);
        Controls.Add(Estilo.Encabezado(Text, "Administra los perfiles clínicos y las sugerencias que verán los médicos."));
        CancelButton = cerrar;
        perfil.SelectedIndexChanged += (_, _) => CargarPerfil();
        perfil.DataSource = archivo.LeerPerfiles();
        FormClosing += ConfirmarSalida;
    }

    private static void DibujarPestana(object? remitente, DrawItemEventArgs evento)
    {
        if (remitente is not TabControl pestanas || evento.Index < 0) return;
        bool activa = evento.Index == pestanas.SelectedIndex;
        using var fondo = new SolidBrush(activa ? Estilo.Principal : Estilo.Fondo);
        evento.Graphics.FillRectangle(fondo, evento.Bounds);
        TextRenderer.DrawText(evento.Graphics, pestanas.TabPages[evento.Index].Text, pestanas.Font, evento.Bounds,
            activa ? Estilo.EnPrincipal : Estilo.Tinta, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        evento.DrawFocusRectangle();
    }

    private TabPage PaginaPerfiles()
    {
        var pagina = new TabPage("Perfiles y aprendizaje") { Padding = new Padding(10), BackColor = Estilo.Fondo };
        Estilo.PresentarTabla(campos);
        Estilo.PresentarTabla(propuestas);
        var barra = Estilo.Barra(DockStyle.Top);
        perfil.AccessibleName = "Perfil para editar";
        perfil.Width = 220;
        perfil.Margin = new Padding(0, 10, 12, 0);
        barra.Controls.Add(perfil);
        var guardar = Estilo.Boton("Guardar predeterminados", Estilo.Guardar);
        guardar.Click += (_, _) => Ejecutar(GuardarPerfil);
        barra.Controls.Add(guardar);
        var editar = Estilo.Boton("Editar texto seleccionado");
        editar.Click += (_, _) =>
        {
            if (campos.CurrentRow is { } fila) EditarTexto(fila);
        };
        barra.Controls.Add(editar);
        var analizar = Estilo.Boton("Analizar historias…");
        analizar.Name = "analizarHistorias";
        analizar.Click += (_, _) => AnalizarHistorias();
        barra.Controls.Add(analizar);
        campos.Name = "predeterminados";
        campos.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Sección / campo", ReadOnly = true, FillWeight = 45 });
        campos.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Texto predeterminado editable", FillWeight = 55 });
        campos.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        campos.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        campos.CellValueChanged += (_, _) => { if (!cargando) modificado = true; };
        campos.CellDoubleClick += (_, evento) =>
        {
            if (evento.RowIndex >= 0) EditarTexto(campos.Rows[evento.RowIndex]);
        };

        var aprendizaje = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
        propuestas.ReadOnly = true;
        propuestas.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        propuestas.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        propuestas.Name = "propuestas";
        propuestas.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Campo", DataPropertyName = nameof(Propuesta.Etiqueta), FillWeight = 20 });
        propuestas.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Texto escrito por médicos", DataPropertyName = nameof(Propuesta.Texto), FillWeight = 65 });
        propuestas.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Historias", DataPropertyName = nameof(Propuesta.Historias), FillWeight = 15 });
        propuestas.CellDoubleClick += (_, evento) =>
        {
            if (evento.RowIndex >= 0) UsarPropuesta();
        };
        var acciones = Estilo.Barra(DockStyle.Top);
        var titulo = Estilo.Texto("Propuestas de los médicos", 12, true);
        titulo.Margin = new Padding(0, 12, 16, 0);
        acciones.Controls.Add(titulo);
        aceptar.Enabled = false;
        aceptar.Click += (_, _) => UsarPropuesta();
        propuestas.SelectionChanged += (_, _) => aceptar.Enabled = propuestas.CurrentRow?.DataBoundItem is Propuesta;
        acciones.Controls.Add(aceptar);
        aprendizaje.Controls.Add(propuestas);
        aprendizaje.Controls.Add(sinPropuestas);
        aprendizaje.Controls.Add(acciones);
        var tablas = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        tablas.RowStyles.Add(new RowStyle(SizeType.Percent, 61));
        tablas.RowStyles.Add(new RowStyle(SizeType.Percent, 39));
        campos.Margin = Padding.Empty;
        tablas.Controls.Add(campos, 0, 0);
        tablas.Controls.Add(aprendizaje, 0, 1);
        pagina.Controls.Add(tablas);
        pagina.Controls.Add(barra);
        return pagina;
    }

    private TabPage PaginaCorrecciones()
    {
        var pagina = new TabPage("Corrección ortográfica") { Padding = new Padding(10), BackColor = Estilo.Fondo };
        var contenido = Estilo.Columna();
        contenido.BackColor = Estilo.Fondo;
        var tarjeta = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Estilo.Papel,
            Padding = new Padding(20, 18, 20, 18)
        };
        Estilo.DibujarTarjeta(tarjeta, Estilo.Guardar);
        tarjeta.MinimumSize = new Size(720, 0);
        tarjeta.Controls.Add(Estilo.Insignia("ACTIVA ANTES DE EXPORTAR E IMPRIMIR", Estilo.FondoExito, Estilo.Exito));
        var titulo = Estilo.Texto("Corrección automática activa", 17, true);
        titulo.ForeColor = Estilo.Guardar;
        titulo.Margin = new Padding(0, 6, 0, 4);
        tarjeta.Controls.Add(titulo);
        var nota = Estilo.Texto("Antes de imprimir o exportar, la revisión muestra las palabras que se corregirán en el documento.", 11);
        nota.MaximumSize = new Size(680, 0);
        nota.Margin = new Padding(0, 0, 0, 10);
        tarjeta.Controls.Add(nota);
        var detalles = Estilo.Texto("• Diccionario español dominicano (es_DO) con glosario clínico de ginecología y obstetricia.\n• Las historias editadas conservan el texto original del médico; las correcciones se revisan en pantalla antes de generar el PDF.", 10);
        detalles.ForeColor = Estilo.Secundario;
        detalles.MaximumSize = new Size(680, 0);
        tarjeta.Controls.Add(detalles);
        contenido.Controls.Add(tarjeta);
        pagina.Controls.Add(contenido);
        return pagina;
    }

    internal static Func<IWin32Window, string?> ElegirDestinoAnalisis { get; set; } = duena =>
    {
        using var selector = new SaveFileDialog
        {
            Filter = "Informe de texto (*.md)|*.md",
            FileName = $"Gineco-analisis-{DateTime.Now:yyyy-MM-dd}.md"
        };
        return selector.ShowDialog(duena) == DialogResult.OK ? selector.FileName : null;
    };

    /// <summary>Genera el informe anónimo de lo escrito en las historias de este puesto para
    /// diseñar los perfiles. Solo el administrador puede generarlo.</summary>
    private void AnalizarHistorias()
    {
        if (ElegirDestinoAnalisis(this) is not { } ruta) return;
        try
        {
            File.WriteAllText(ruta, AnalisisHistorias.Generar(archivo.Listar(usuario), Clinica.HoraHospital()), System.Text.Encoding.UTF8);
            estado.ForeColor = Estilo.Guardar;
            estado.Text = $"Informe anónimo guardado en {ruta}.";
            estado.Visible = true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "No se pudo guardar el informe. Elige otra carpeta.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void CargarPerfil()
    {
        if (perfil.SelectedItem is not PerfilClinico elegido || elegido.Id == activo.Id) return;
        if (modificado && MessageBox.Show(this, "Hay cambios sin guardar. ¿Deseas descartarlos al cambiar de perfil?",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            perfil.SelectedIndex = ((List<PerfilClinico>)perfil.DataSource!).FindIndex(opcion => opcion.Id == activo.Id);
            return;
        }
        cargando = true;
        activo = archivo.LeerPerfiles().Single(opcion => opcion.Id == elegido.Id);
        campos.Rows.Clear();
        foreach (var (seccion, definicion) in Clinica.Secciones.Where(seccion => seccion.Key != "Datos de la paciente"))
        {
            foreach (var (clave, etiqueta) in definicion.Where(campo => Perfiles.EsPredeterminadoEditable(campo.Key)))
            {
                int indice = campos.Rows.Add($"{seccion} / {etiqueta}", activo.Campos.GetValueOrDefault(clave, ""));
                campos.Rows[indice].Tag = clave;
            }
        }
        var aprendidas = archivo.LeerPropuestas(usuario, activo.Id);
        propuestas.DataSource = aprendidas;
        propuestas.Visible = aprendidas.Count > 0;
        sinPropuestas.Visible = aprendidas.Count == 0;
        aceptar.Enabled = propuestas.CurrentRow?.DataBoundItem is Propuesta;
        estado.Visible = false;
        modificado = false;
        cargando = false;
    }

    private void UsarPropuesta()
    {
        if (propuestas.CurrentRow?.DataBoundItem is not Propuesta propuesta) return;
        var fila = campos.Rows.Cast<DataGridViewRow>().Single(fila => fila.Tag as string == propuesta.Campo);
        EditarTexto(fila, propuesta.Texto);
    }

    private void EditarTexto(DataGridViewRow fila, string? propuesta = null)
    {
        campos.EndEdit();
        using var editor = new EditarPredeterminado(Convert.ToString(fila.Cells[0].Value) ?? "",
            Convert.ToString(fila.Cells[1].Value) ?? "", propuesta);
        if (editor.ShowDialog(this) != DialogResult.OK) return;
        fila.Cells[1].Value = editor.Valor;
        campos.CurrentCell = fila.Cells[1];
    }

    private void GuardarPerfil()
    {
        campos.EndEdit();
        var valores = campos.Rows.Cast<DataGridViewRow>()
            .ToDictionary(fila => Convert.ToString(fila.Tag) ?? throw new InvalidOperationException("Campo sin identificador."), fila => Convert.ToString(fila.Cells[1].Value)?.Trim() ?? "");
        var actualizado = activo with { Campos = valores };
        archivo.GuardarPerfil(usuario, actualizado);
        activo = actualizado with { Version = activo.Version + 1 };
        modificado = false;
        estado.Text = "Predeterminados guardados. Se aplicarán cuando el médico elija este perfil.";
        estado.Visible = true;
    }

    private void Ejecutar(Action accion)
    {
        try { accion(); }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ExportarDiagnostico()
    {
        using var dialogo = new SaveFileDialog
        {
            Filter = "Registro de diagnóstico (*.log)|*.log",
            FileName = $"Diagnostico-Gineco-{Clinica.HoraHospital():yyyy-MM-dd}.log"
        };
        if (dialogo.ShowDialog(this) != DialogResult.OK) return;
        var (mensaje, icono) = ExportarDiagnosticoEnRuta(RegistroDiagnostico.CarpetaPorDefecto, dialogo.FileName);
        MessageBox.Show(this, mensaje, Text, MessageBoxButtons.OK, icono);
    }

    internal static (string Mensaje, MessageBoxIcon Icono) ExportarDiagnosticoEnRuta(string carpetaOrigen, string destino)
    {
        try
        {
            bool exportado = RegistroDiagnostico.Exportar(carpetaOrigen, destino);
            return (exportado ? "Registro de diagnóstico exportado sin datos de pacientes."
                : "Todavía no hay incidentes registrados en este equipo.", MessageBoxIcon.Information);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return ("No se pudo guardar el registro en la carpeta elegida.", MessageBoxIcon.Warning);
        }
    }

    private void ConfirmarSalida(object? remitente, FormClosingEventArgs evento)
    {
        campos.EndEdit();
        if (modificado && MessageBox.Show(this, "Hay cambios sin guardar. ¿Cerrar y descartar los cambios?",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) evento.Cancel = true;
    }
}

internal sealed class EditarPredeterminado : Form
{
    private readonly TextBox texto;
    internal string Valor => texto.Text.Trim();

    internal EditarPredeterminado(string campo, string actual, string? propuesta)
    {
        Estilo.Ventana(this);
        Text = campo;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(propuesta is null ? 580 : 840, 400);
        MinimumSize = new Size(480, 320);
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = propuesta is null ? 1 : 2, RowCount = 2, Padding = new Padding(16) };
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        texto = AgregarTexto(panel, 0, "Texto predeterminado", actual, false);
        if (propuesta is not null) AgregarTexto(panel, 1, "Propuesta de los médicos", propuesta, true);
        var pie = Estilo.Barra(DockStyle.Bottom);
        if (propuesta is not null)
        {
            var copiar = Estilo.Boton("Copiar propuesta al editor");
            copiar.Click += (_, _) => { texto.Text = propuesta; texto.Focus(); };
            pie.Controls.Add(copiar);
        }
        var aceptar = Estilo.Boton("Aceptar texto", Estilo.Guardar);
        var cancelar = Estilo.Boton("Cancelar");
        aceptar.DialogResult = DialogResult.OK;
        cancelar.DialogResult = DialogResult.Cancel;
        pie.Controls.AddRange([aceptar, cancelar]);
        Controls.Add(panel);
        Controls.Add(pie);
        Controls.Add(Estilo.Encabezado(propuesta is null ? "Editar predeterminado" : "Revisar propuesta"));
        CancelButton = cancelar;
    }

    private static TextBox AgregarTexto(TableLayoutPanel panel, int columna, string titulo, string valor, bool lectura)
    {
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / panel.ColumnCount));
        panel.Controls.Add(Estilo.Texto(titulo, 12, true), columna, 0);
        var campo = new TextBox
        {
            AccessibleName = titulo,
            Multiline = true,
            Dock = DockStyle.Fill,
            ReadOnly = lectura,
            ScrollBars = ScrollBars.Vertical,
            Text = valor
        };
        panel.Controls.Add(campo, columna, 1);
        return campo;
    }
}

internal sealed class RevisionExportacion : Form
{
    private readonly TreeView detalle = new()
    {
        Dock = DockStyle.Fill,
        AccessibleName = "Avisos y correcciones del PDF",
        FullRowSelect = true,
        HideSelection = false,
        ShowLines = false,
        BorderStyle = BorderStyle.FixedSingle,
        BackColor = Estilo.Papel,
        ForeColor = Estilo.Tinta,
        ItemHeight = 28
    };
    internal string? CampoParaRevisar { get; private set; }

    internal RevisionExportacion(ExportacionPreparada preparada, bool imprimir = false, bool finalizar = false)
    {
        Estilo.Ventana(this);
        Text = finalizar ? "Revisar antes de finalizar" : imprimir ? "Confirmar impresión" : "Revisar antes de exportar";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(740, 500);
        MinimumSize = new Size(560, 350);
        CargarAvisos(preparada);
        detalle.ExpandAll();
        if (detalle.Nodes.Count > 0) detalle.Nodes[0].EnsureVisible();
        var barra = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Estilo.Papel,
            Padding = new Padding(16, 8, 16, 8)
        };
        barra.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        barra.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        barra.Paint += (_, evento) =>
        {
            using var linea = new Pen(Estilo.Linea);
            evento.Graphics.DrawLine(linea, 0, 0, barra.Width, 0);
        };
        var cancelar = Estilo.Boton(finalizar ? "Seguir editando" : "Cancelar");
        cancelar.DialogResult = DialogResult.Cancel;
        var acciones = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
        var revisar = Estilo.Boton("Revisar historia");
        revisar.Click += (_, _) => RevisarSeleccion(detalle.SelectedNode?.Tag as string);
        detalle.AfterSelect += (_, evento) => revisar.Text = evento.Node?.Tag is string ? "Ir al campo" : "Revisar historia";
        detalle.NodeMouseDoubleClick += (_, evento) => { if (evento.Node?.Tag is string campo) RevisarSeleccion(campo); };
        var continuar = Estilo.Boton(finalizar ? (imprimir ? "Finalizar e imprimir de todos modos" : "Finalizar de todos modos")
            : imprimir ? "Confirmar e imprimir" : "Continuar y exportar", Estilo.Principal);
        continuar.Margin = new Padding(0, 3, 0, 3);
        continuar.DialogResult = DialogResult.OK;
        acciones.Controls.AddRange([revisar, continuar]);
        barra.Controls.Add(cancelar, 0, 0);
        barra.Controls.Add(acciones, 1, 0);
        var marco = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 8, 16, 10) };
        marco.Controls.Add(detalle);
        Controls.Add(marco);
        Controls.Add(CrearResumen(preparada));
        Controls.Add(barra);
        Controls.Add(Estilo.Encabezado(Text, finalizar
            ? "Después de finalizar, cada cambio exigirá un motivo de corrección. Haz doble clic en un campo para completarlo ahora."
            : "Selecciona o haz doble clic en un campo para abrirlo directamente en el editor."));
        AcceptButton = continuar;
        CancelButton = cancelar;
        Shown += (_, _) => continuar.Focus();
    }

    private static Control CrearResumen(ExportacionPreparada preparada)
    {
        var barra = Estilo.Barra(DockStyle.Top);
        barra.Name = "resumenRevision";
        barra.BackColor = Estilo.Superficie;
        barra.Padding = new Padding(16, 8, 16, 8);
        if (preparada.Revisiones.Count == 0 && preparada.Correcciones.Count == 0)
        {
            barra.Controls.Add(Estilo.Insignia("Lista para imprimir sin observaciones", Estilo.FondoExito, Estilo.Exito));
            return barra;
        }
        if (preparada.Revisiones.Count > 0)
            barra.Controls.Add(Estilo.Insignia($"{preparada.Revisiones.Count} secciones con avisos", Estilo.FondoAtencion, Estilo.Atencion));
        if (preparada.Correcciones.Count > 0)
            barra.Controls.Add(Estilo.Insignia($"{preparada.Correcciones.Count} correcciones ortográficas", Estilo.FondoInsignia, Estilo.Principal));
        return barra;
    }

    private void CargarAvisos(ExportacionPreparada preparada)
    {
        foreach (var aviso in preparada.Revisiones) AgregarAviso(aviso);
        if (preparada.Correcciones.Count > 0)
        {
            var correcciones = detalle.Nodes.Add("Palabras corregidas en el PDF");
            correcciones.ForeColor = Estilo.Principal;
            foreach (string palabra in preparada.Correcciones) correcciones.Nodes.Add(palabra);
        }
        if (detalle.Nodes.Count == 0)
        {
            var listo = detalle.Nodes.Add("La historia está lista para enviar a la impresora.");
            listo.ForeColor = Estilo.Exito;
        }
    }

    private void AgregarAviso(AvisoRevision aviso)
    {
        var titulo = detalle.Nodes.Add(aviso.Estado.Length == 0 ? aviso.Seccion : $"{aviso.Seccion} · {aviso.Estado}");
        titulo.ForeColor = Estilo.Atencion;
        foreach (var campo in aviso.Campos) titulo.Nodes.Add(new TreeNode(campo.Value) { Tag = campo.Key });
    }

    private void RevisarSeleccion(string? campo)
    {
        CampoParaRevisar = campo;
        DialogResult = DialogResult.Retry;
    }
}
