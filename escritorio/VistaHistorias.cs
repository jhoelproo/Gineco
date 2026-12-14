namespace Gineco;

internal sealed class VistaHistorias : Form
{
    private readonly ListBox lista = new()
    {
        Dock = DockStyle.Fill,
        AccessibleName = "Historias anteriores",
        BorderStyle = BorderStyle.None,
        BackColor = Estilo.Fondo,
        IntegralHeight = false,
        DrawMode = DrawMode.OwnerDrawFixed,
        ItemHeight = 38,
        Font = Estilo.LetraFuerte
    };
    private readonly TextBox detalle = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        Multiline = true,
        ScrollBars = ScrollBars.Vertical,
        BackColor = Estilo.Papel,
        AccessibleName = "Contenido de la historia",
        Name = "detalleHistoriaAnterior"
    };

    internal VistaHistorias(IReadOnlyList<Atencion> historias, Atencion? actual = null)
    {
        Estilo.Ventana(this);
        Text = "Historias anteriores · Vista de solo lectura";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(890, 575);
        MinimumSize = new Size(650, 420);

        var marco = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18, 8, 18, 14) };
        detalle.BorderStyle = BorderStyle.FixedSingle;
        var lateral = new Panel { Dock = DockStyle.Left, Width = 294, Padding = new Padding(0, 0, 14, 0) };
        var titulo = Estilo.Texto("Atenciones registradas", 12, true);
        titulo.Dock = DockStyle.Top;
        titulo.Padding = new Padding(0, 0, 0, 8);
        lateral.Controls.Add(lista);
        lateral.Controls.Add(titulo);
        marco.Controls.Add(detalle);
        marco.Controls.Add(lateral);
        var pie = Estilo.Barra(DockStyle.Bottom);
        var cerrar = Estilo.Boton("Volver a la historia actual", Estilo.Principal);
        cerrar.DialogResult = DialogResult.Cancel;
        pie.Controls.Add(cerrar);
        if (actual is not null)
        {
            var comparar = Estilo.Boton("Comparar con la historia actual");
            comparar.Click += (_, _) =>
            {
                if (lista.SelectedItem is not Atencion previa) return;
                using var comparacion = CrearComparacion(previa, actual);
                comparacion.ShowDialog(this);
            };
            pie.Controls.Add(comparar);
        }
        Controls.Add(marco);
        Controls.Add(pie);
        Controls.Add(Estilo.Encabezado("Historias anteriores", actual?.Nombre ?? historias.FirstOrDefault()?.Nombre));
        AcceptButton = CancelButton = cerrar;

        lista.Format += (_, evento) =>
        {
            if (evento.ListItem is Atencion historia)
                evento.Value = $"{Clinica.FechaPresentada(historia.Fecha)} · {(historia.Finalizada ? "Finalizada" : "Borrador")}";
        };
        Estilo.HabilitarDobleBufer(lista);
        lista.FormattingEnabled = true;
        lista.DrawItem += DibujarHistoria;
        lista.SelectedIndexChanged += (_, _) => ActualizarDetalle();
        lista.Items.AddRange(historias.ToArray());
        if (lista.Items.Count > 0) lista.SelectedIndex = 0;
        else detalle.Text = "Todavía no hay historias anteriores de esta paciente.";
    }

    private void DibujarHistoria(object? remitente, DrawItemEventArgs evento)
    {
        if (evento.Index < 0 || evento.Index >= lista.Items.Count) return;
        bool seleccionada = evento.State.HasFlag(DrawItemState.Selected);
        bool contrasteAlto = seleccionada && SystemInformation.HighContrast;
        using var fondo = new SolidBrush(contrasteAlto ? Estilo.Principal : seleccionada ? Estilo.Resalte : Estilo.Fondo);
        evento.Graphics.FillRectangle(fondo, evento.Bounds);
        if (seleccionada)
        {
            using var indicador = new SolidBrush(Estilo.Principal);
            evento.Graphics.FillRectangle(indicador, evento.Bounds.X, evento.Bounds.Y, 3, evento.Bounds.Height);
        }
        var area = new Rectangle(evento.Bounds.X + 12, evento.Bounds.Y, evento.Bounds.Width - 18, evento.Bounds.Height);
        TextRenderer.DrawText(evento.Graphics, lista.GetItemText(lista.Items[evento.Index]),
            seleccionada ? Estilo.LetraFuerte : Font, area, contrasteAlto ? Estilo.EnPrincipal : Estilo.Tinta,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        evento.DrawFocusRectangle();
    }

    private void ActualizarDetalle()
    {
        if (lista.SelectedItem is not Atencion historia) return;
        detalle.Text = Contenido(historia);
        detalle.Select(0, 0);
    }

    private static string Contenido(Atencion historia)
    {
        var profesional = historia.Responsable;
        string firma = $"Registrada por {profesional.Nombre} · Exequátur {profesional.MatriculaVisible}";
        if (profesional.Especialidad.Length > 0) firma += $" · {profesional.Especialidad}";
        var lineas = new List<string> { historia.Nombre, firma };
        foreach (var (seccion, campos) in Clinica.Secciones)
        {
            var registrados = campos.Where(campo => !string.IsNullOrWhiteSpace(historia.Valor(campo.Key)))
                .Select(campo => $"{campo.Value}: {historia.Valor(campo.Key)}").ToArray();
            if (registrados.Length == 0) continue;
            lineas.AddRange(["", seccion.ToUpperInvariant(), .. registrados]);
        }
        return string.Join(Environment.NewLine, lineas);
    }

    private static Form CrearComparacion(Atencion anterior, Atencion actual)
    {
        var ventana = new Form
        {
            Text = "Comparar atenciones",
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(980, 670),
            MinimumSize = new Size(670, 460)
        };
        Estilo.Ventana(ventana);
        var resumen = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            BackColor = Estilo.Resalte,
            Padding = new Padding(22, 8, 22, 8)
        };
        var cambios = CamposCambiados(anterior, actual);
        var textoResumen = Estilo.Texto(FormatearResumenDiferencias(cambios), 10, true);
        textoResumen.ForeColor = SystemInformation.HighContrast ? Estilo.Tinta : Estilo.Principal;
        void AjustarResumen() => textoResumen.MaximumSize = new Size(Math.Max(240, ventana.ClientSize.Width - resumen.Padding.Horizontal - 4), 0);
        AjustarResumen();
        ventana.SizeChanged += (_, _) => AjustarResumen();
        resumen.Controls.Add(textoResumen);
        var tablaDiferencias = CrearTablaDiferencias(cambios);
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = new Padding(16) };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        AgregarComparacion(panel, 0, $"Anterior · {Clinica.FechaPresentada(anterior.Fecha)}", anterior);
        AgregarComparacion(panel, 1, $"Actual · {Clinica.FechaPresentada(actual.Fecha)}", actual);
        var pie = Estilo.Barra(DockStyle.Bottom);
        var volver = Estilo.Boton("Volver al historial");
        volver.DialogResult = DialogResult.Cancel;
        pie.Controls.Add(volver);
        ventana.Controls.Add(panel);
        ventana.Controls.Add(tablaDiferencias);
        ventana.Controls.Add(resumen);
        ventana.Controls.Add(pie);
        ventana.Controls.Add(Estilo.Encabezado("Comparar atenciones", actual.Nombre));
        ventana.CancelButton = volver;
        ventana.ActiveControl = volver;
        return ventana;
    }

    private static (string Campo, string Anterior, string Actual)[] CamposCambiados(Atencion anterior, Atencion actual) =>
        Clinica.Secciones.Values.SelectMany(seccion => seccion)
            .Select(campo => (campo.Value, Anterior: anterior.Valor(campo.Key).Trim(), Actual: actual.Valor(campo.Key).Trim()))
            .Where(dato => !string.Equals(dato.Anterior, dato.Actual, StringComparison.OrdinalIgnoreCase))
            .ToArray();

    private static string FormatearResumenDiferencias((string Campo, string Anterior, string Actual)[] cambiados)
    {
        if (cambiados.Length == 0) return "Sin diferencias clínicas registradas entre ambas atenciones.";
        string muestra = cambiados.Length <= 5 ? string.Join(", ", cambiados.Select(c => c.Campo))
            : $"{string.Join(", ", cambiados.Take(5).Select(c => c.Campo))} (+{cambiados.Length - 5} más)";
        return $"Campos con cambios ({cambiados.Length}): {muestra}";
    }

    private static Panel CrearTablaDiferencias((string Campo, string Anterior, string Actual)[] cambios)
    {
        var contenedor = new Panel
        {
            Dock = DockStyle.Top,
            Height = cambios.Length == 0 ? 0 : Math.Min(190, 44 + cambios.Length * 36),
            Visible = cambios.Length > 0,
            Padding = new Padding(22, 8, 22, 4),
            BackColor = Estilo.Fondo
        };
        var tabla = Estilo.Tabla("Diferencias clínicas entre atenciones");
        Estilo.PresentarTabla(tabla);
        tabla.Name = "diferenciasComparacion";
        tabla.ReadOnly = true;
        tabla.RowTemplate.Height = 34;
        tabla.ColumnHeadersHeight = 36;
        tabla.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        tabla.DefaultCellStyle.SelectionBackColor = Estilo.Resalte;
        tabla.DefaultCellStyle.SelectionForeColor = Estilo.Tinta;
        tabla.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        tabla.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Campo con cambio", FillWeight = 26 });
        tabla.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Atención anterior", FillWeight = 37 });
        tabla.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Atención actual", FillWeight = 37 });
        foreach (var (campo, previo, ahora) in cambios)
            tabla.Rows.Add(campo, previo.Length == 0 ? "—" : previo, ahora.Length == 0 ? "—" : ahora);
        contenedor.Controls.Add(tabla);
        return contenedor;
    }

    private static void AgregarComparacion(TableLayoutPanel panel, int columna, string titulo, Atencion historia)
    {
        var cabecera = Estilo.Texto(titulo, 12, true);
        cabecera.ForeColor = Estilo.Principal;
        cabecera.Margin = new Padding(8, 2, 8, 10);
        panel.Controls.Add(cabecera, columna, 0);
        panel.Controls.Add(new TextBox
        {
            AccessibleName = titulo,
            Dock = DockStyle.Fill,
            Margin = new Padding(8, 0, 8, 0),
            Multiline = true,
            ReadOnly = true,
            BackColor = Estilo.Papel,
            BorderStyle = BorderStyle.FixedSingle,
            ScrollBars = ScrollBars.Vertical,
            Text = Contenido(historia)
        }, columna, 1);
    }
}
