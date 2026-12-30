namespace Gineco;

/// <summary>Estructura visual de la bandeja: cabecera con la sesión activa, estado de Admisión,
/// aviso de seguridad, pie con las acciones de la historia y atajos de teclado.</summary>
internal sealed partial class Historias
{
    private readonly ToolTip ayudas = new() { AutoPopDelay = 8000, InitialDelay = 400 };
    private readonly FlowLayoutPanel estadoConexion = new() { AutoSize = true, WrapContents = false, Margin = new Padding(0, 4, 0, 0) };
    private readonly Label puntoConexion = new() { Text = "●", AutoSize = true, Font = Estilo.Fuente(10), Margin = new Padding(0, 2, 2, 0) };
    private readonly Panel bannerSeguridad = new() { Dock = DockStyle.Top, AutoSize = true, Visible = false, Name = "bannerSeguridad" };
    private readonly Panel resumenSeleccion = new() { Dock = DockStyle.Bottom, AutoSize = true, Visible = false, Name = "resumenSeleccion", BackColor = Estilo.Superficie, Padding = new Padding(18, 5, 18, 5) };
    private readonly Label textoResumenSeleccion = Estilo.Texto("", 9);
    private readonly Label motivoAcciones = Estilo.Texto("", 9, true);
    private Button? botonConfigurarRespaldo;

    private Control CrearCabecera(bool bloqueoDisponible)
    {
        var cabecera = new TableLayoutPanel
        {
            Name = "cabecera",
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(18, 10, 18, 8),
            BackColor = Estilo.Fondo
        };
        cabecera.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        cabecera.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var izquierda = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
        var servicio = Estilo.Texto("Emergencia ginecológica", 10, true);
        servicio.ForeColor = Estilo.Principal;
        izquierda.Controls.Add(servicio);
        izquierda.Controls.Add(Estilo.Texto("Historias clínicas", 24, true));
        puntoConexion.ForeColor = Estilo.Secundario;
        puntoConexion.AccessibleName = "Estado de la conexión con Admisión";
        estadoConexion.Controls.Add(puntoConexion);
        izquierda.Controls.Add(estadoConexion);
        var sesion = CrearSesion(bloqueoDisponible);
        cabecera.Controls.Add(izquierda, 0, 0);
        cabecera.Controls.Add(sesion, 1, 0);
        cabecera.SizeChanged += (_, _) =>
        {
            int maximo = Math.Max(220, cabecera.ClientSize.Width - sesion.Width - cabecera.Padding.Horizontal - 36);
            conexion.MaximumSize = new Size(maximo, 0);
        };
        return cabecera;
    }

    private Control CrearSesion(bool bloqueoDisponible)
    {
        var tarjeta = new TableLayoutPanel
        {
            Name = "sesionActiva",
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Estilo.Papel,
            Padding = new Padding(14, 8, 10, 8),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Margin = new Padding(12, 4, 0, 0),
            AccessibleName = "Sesión activa"
        };
        Estilo.DibujarTarjeta(tarjeta, Estilo.Principal);
        var datos = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 0, 12, 0) };
        var rotulo = Estilo.Texto("SESIÓN ACTIVA", 8, true);
        rotulo.ForeColor = Estilo.Secundario;
        var nombre = Estilo.Texto(usuario.Nombre, 12, true);
        nombre.Name = "nombreSesion";
        nombre.MaximumSize = new Size(320, 0);
        nombre.AutoEllipsis = true;
        var rol = Estilo.Insignia(
            $"{(usuario.Administrador ? "Administrador" : "Médico")} · {usuario.Exequatur}",
            usuario.Administrador ? Estilo.FondoInsignia : Estilo.Fondo,
            usuario.Administrador ? Estilo.Principal : Estilo.Secundario);
        rol.Margin = new Padding(0, 3, 0, 0);
        datos.Controls.AddRange([rotulo, nombre, rol]);
        tarjeta.Controls.Add(datos, 0, 0);

        var botones = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 4, 0, 0), Anchor = AnchorStyles.Right };
        if (bloqueoDisponible)
        {
            var bloquear = Estilo.Boton("Bloquear");
            bloquear.Click += (_, _) => Bloquear();
            ayudas.SetToolTip(bloquear, "Bloquear la pantalla al alejarte del equipo (Ctrl+L)");
            botones.Controls.Add(bloquear);
        }
        var cambiar = Estilo.Boton("Cambiar médico");
        cambiar.Click += (_, _) => { CambioDeMedico = true; Close(); };
        ayudas.SetToolTip(cambiar, "Cerrar esta sesión y entrar con otra cuenta");
        botones.Controls.Add(cambiar);
        foreach (Control boton in botones.Controls) boton.Margin = new Padding(0, 0, 6, 0);
        tarjeta.Controls.Add(botones, 1, 0);
        return tarjeta;
    }

    private Control CrearBannerSeguridad()
    {
        bannerSeguridad.BackColor = Estilo.FondoPeligro;
        bannerSeguridad.Padding = new Padding(18, 8, 18, 8);
        var fila = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Estilo.FondoPeligro,
            Margin = Padding.Empty
        };
        fila.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fila.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fila.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        avisoSeguridad.Margin = new Padding(0, 4, 12, 4);
        fila.Controls.Add(avisoSeguridad, 0, 0);
        if (usuario.Administrador)
        {
            botonConfigurarRespaldo = Estilo.BotonPeligro("Configurar respaldo");
            botonConfigurarRespaldo.Name = "configurarRespaldo";
            botonConfigurarRespaldo.BackColor = Estilo.Papel;
            botonConfigurarRespaldo.Anchor = AnchorStyles.Right;
            botonConfigurarRespaldo.Margin = new Padding(6, 2, 0, 2);
            botonConfigurarRespaldo.Click += (_, _) => AbrirRespaldos();
            fila.Controls.Add(botonConfigurarRespaldo, 1, 0);
        }
        avisoSeguridad.TextChanged += (_, _) => AjustarBannerSeguridad();
        bannerSeguridad.Controls.Add(fila);
        bannerSeguridad.Paint += (_, evento) =>
        {
            using var borde = new SolidBrush(Estilo.Peligro);
            evento.Graphics.FillRectangle(borde, 0, 0, 4, bannerSeguridad.Height);
        };
        return bannerSeguridad;
    }

    protected override void OnLayout(LayoutEventArgs evento)
    {
        AjustarBannerSeguridad();
        resumenSeleccion.Visible = MostrarResumen;
        base.OnLayout(evento);
    }

    private void AjustarBannerSeguridad()
    {
        if (ClientSize.Width <= 0) return;
        int ocupadoBoton = botonConfigurarRespaldo is not null
            ? botonConfigurarRespaldo.PreferredSize.Width + botonConfigurarRespaldo.Margin.Horizontal : 0;
        int anchoMaximo = Math.Max(180, ClientSize.Width - bannerSeguridad.Padding.Horizontal - ocupadoBoton - avisoSeguridad.Margin.Horizontal);
        int altoTexto = avisoSeguridad.Text.Length == 0 ? 0
            : TextRenderer.MeasureText(avisoSeguridad.Text, avisoSeguridad.Font,
                new Size(anchoMaximo, int.MaxValue), TextFormatFlags.WordBreak).Height;
        var minimo = new Size(anchoMaximo, altoTexto);
        if (avisoSeguridad.MinimumSize == minimo && avisoSeguridad.MaximumSize.Width == anchoMaximo) return;
        avisoSeguridad.MinimumSize = minimo;
        avisoSeguridad.MaximumSize = new Size(anchoMaximo, 0);
    }

    private void AbrirRespaldos()
    {
        try
        {
            using var ventana = new VentanaRespaldos(archivo, usuario);
            if (ventana.ShowDialog(this) == DialogResult.OK) Recargar();
        }
        catch (InvalidOperationException error) { MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); }
        MostrarAvisoSeguridad();
    }

    private Control CrearPie()
    {
        var pie = new TableLayoutPanel
        {
            Name = "accionesHistoria",
            Dock = DockStyle.Bottom,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Estilo.Papel,
            Padding = new Padding(16, 8, 16, 8)
        };
        pie.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pie.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var izquierda = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        resultados.Margin = new Padding(0, 11, 16, 4);
        izquierda.Controls.Add(resultados);
        retirar.Margin = new Padding(0, 3, 8, 3);
        izquierda.Controls.Add(retirar);
        ayudas.SetToolTip(retirar, usuario.Administrador
            ? "Quita la atención del listado. La historia clínica y su auditoría se conservan."
            : "Quita la atención del listado. Requiere la contraseña de un administrador. La historia se conserva.");
        var derecha = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
        derecha.Controls.AddRange([indicaciones, exportar, imprimir, abrir]);
        abrir.Margin = new Padding(0, 3, 0, 3);
        ayudas.SetToolTip(abrir, "Abrir la historia seleccionada (Enter o doble clic)");
        ayudas.SetToolTip(imprimir, "Imprimir la historia finalizada en papel carta");
        ayudas.SetToolTip(exportar, "Guardar la historia como PDF");
        ayudas.SetToolTip(indicaciones, "Hoja para la paciente con sus indicaciones y los signos de alarma (historias finalizadas)");
        void AjustarResultados()
        {
            int disponible = pie.ClientSize.Width - pie.Padding.Horizontal - derecha.PreferredSize.Width;
            int maximo = Math.Max(110, disponible - retirar.PreferredSize.Width - retirar.Margin.Horizontal - resultados.Margin.Horizontal - 8);
            resultados.MaximumSize = new Size(maximo, 0);
        }
        AjustarResultados();
        pie.SizeChanged += (_, _) => AjustarResultados();
        pie.Controls.Add(izquierda, 0, 0);
        pie.Controls.Add(derecha, 1, 0);
        pie.Paint += (_, evento) =>
        {
            using var linea = new Pen(Estilo.Linea);
            evento.Graphics.DrawLine(linea, 0, 0, pie.Width, 0);
        };
        return pie;
    }

    private Control CrearResumenSeleccion()
    {
        textoResumenSeleccion.ForeColor = Estilo.Secundario;
        textoResumenSeleccion.Name = "textoResumenSeleccion";
        textoResumenSeleccion.AutoSize = false;
        textoResumenSeleccion.AutoEllipsis = true;
        textoResumenSeleccion.Dock = DockStyle.Fill;
        textoResumenSeleccion.Margin = Padding.Empty;
        motivoAcciones.Name = "motivoAcciones";
        motivoAcciones.ForeColor = Estilo.Tinta;
        motivoAcciones.MinimumSize = new Size(0, motivoAcciones.Font.Height + 2);
        motivoAcciones.Margin = new Padding(12, 0, 0, 0);
        var fila = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        fila.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fila.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fila.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        fila.Controls.Add(textoResumenSeleccion, 0, 0);
        fila.Controls.Add(motivoAcciones, 1, 0);
        resumenSeleccion.Controls.Add(fila);
        resumenSeleccion.Paint += (_, evento) =>
        {
            using var linea = new Pen(Estilo.BordeSuave);
            evento.Graphics.DrawLine(linea, 0, 0, resumenSeleccion.Width, 0);
        };
        return resumenSeleccion;
    }

    /// <summary>El aviso de guardado ocupa el mismo lugar que el resumen, y en una ventana baja con
    /// el aviso de seguridad se cede ese espacio a la lista.</summary>
    private bool MostrarResumen => ultimoGuardado is null && textoResumenSeleccion.Text.Length > 0 &&
        (ClientSize.Height >= 630 || !bannerSeguridad.Visible);

    private void ActualizarResumenSeleccion(FilaHistoria? fila, int seleccionadas)
    {
        (textoResumenSeleccion.Text, motivoAcciones.Text) = fila switch
        {
            null when lista.Rows.Count == 0 => ("", ""),
            null => ("Ninguna paciente seleccionada", "Elige una paciente para abrir, imprimir o exportar"),
            _ when seleccionadas > 1 => ($"{seleccionadas} atenciones seleccionadas · Clic derecho para mover o retirar",
                "Elige solo una para abrir, imprimir o exportar"),
            _ => ($"Seleccionada: {fila.Nombre} · {fila.Estado} · {fila.Fecha}", MotivoDeAcciones(fila))
        };
        resumenSeleccion.Visible = MostrarResumen;
    }

    /// <summary>Explica por qué hay botones apagados; Windows no muestra ayudas sobre ellos.</summary>
    private string MotivoDeAcciones(FilaHistoria fila) => fila switch
    {
        _ when !PuedeAbrir(fila) => "Solo se puede abrir en el puesto donde se empezó",
        { Admision.SoloRemota: true } => "Se atiende en otro puesto; aquí no se puede imprimir ni exportar",
        { Atencion: null } => "Abre y finaliza la historia para poder imprimirla",
        { Atencion.Finalizada: false } => "Finaliza la historia para imprimir o dar indicaciones",
        _ => "Doble clic o Enter para abrir"
    };

    private void PrepararAtajos()
    {
        KeyPreview = true;
        KeyDown += (_, evento) =>
        {
            Action? accion = evento.KeyData switch
            {
                Keys.Control | Keys.N => () => Editar(null),
                Keys.Control | Keys.F => () => { buscar.Focus(); buscar.SelectAll(); }
                ,
                Keys.Control | Keys.L when verificarClave is not null => Bloquear,
                Keys.F5 => Recargar,
                Keys.Escape when buscar.Focused && buscar.Text.Length > 0 => buscar.Clear,
                _ => null
            };
            if (accion is null) return;
            evento.Handled = true;
            evento.SuppressKeyPress = true;
            accion();
        };
        ayudas.SetToolTip(buscar, "Buscar por nombre, cédula o NSS (Ctrl+F). Esc borra la búsqueda.");
        Disposed += (_, _) => ayudas.Dispose();
    }
}
