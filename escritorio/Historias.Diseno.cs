namespace Gineco;

/// <summary>Estructura visual de la bandeja: cabecera con la sesión activa, estado de Admisión,
/// aviso de seguridad, pie con las acciones de la historia y atajos de teclado.</summary>
internal sealed partial class Historias
{
    private readonly ToolTip ayudas = new() { AutoPopDelay = 8000, InitialDelay = 400 };
    private readonly FlowLayoutPanel estadoConexion = new() { AutoSize = true, WrapContents = false, Margin = new Padding(0, 4, 0, 0) };
    private readonly Label puntoConexion = new() { Text = "●", AutoSize = true, Font = new Font("Segoe UI", 10), Margin = new Padding(0, 2, 2, 0) };
    private readonly Panel bannerSeguridad = new() { Dock = DockStyle.Top, AutoSize = true, Visible = false, Name = "bannerSeguridad" };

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
        cabecera.Controls.Add(izquierda, 0, 0);
        cabecera.Controls.Add(CrearSesion(bloqueoDisponible), 1, 0);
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
        tarjeta.Paint += (_, evento) =>
        {
            using var borde = new Pen(Estilo.Linea);
            evento.Graphics.DrawRectangle(borde, 0, 0, tarjeta.Width - 1, tarjeta.Height - 1);
        };
        var datos = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 0, 12, 0) };
        var rotulo = Estilo.Texto("SESIÓN ACTIVA", 8, true);
        rotulo.ForeColor = Estilo.Secundario;
        var nombre = Estilo.Texto(usuario.Nombre, 12, true);
        nombre.Name = "nombreSesion";
        nombre.MaximumSize = new Size(320, 0);
        nombre.AutoEllipsis = true;
        var rol = Estilo.Texto($"{(usuario.Administrador ? "Administrador" : "Médico")} · {usuario.Exequatur}", 9);
        rol.ForeColor = usuario.Administrador ? Estilo.Principal : Estilo.Secundario;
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
        bannerSeguridad.Padding = new Padding(18, 6, 18, 6);
        var fila = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = Estilo.FondoPeligro };
        fila.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fila.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        avisoSeguridad.Margin = new Padding(0, 8, 12, 4);
        fila.Controls.Add(avisoSeguridad, 0, 0);
        if (usuario.Administrador)
        {
            var configurar = Estilo.BotonPeligro("Configurar respaldo");
            configurar.Name = "configurarRespaldo";
            configurar.BackColor = Estilo.Papel;
            configurar.Anchor = AnchorStyles.Right;
            configurar.Click += (_, _) => AbrirRespaldos();
            fila.Controls.Add(configurar, 1, 0);
        }
        bannerSeguridad.Controls.Add(fila);
        bannerSeguridad.Paint += (_, evento) =>
        {
            using var borde = new SolidBrush(Estilo.Peligro);
            evento.Graphics.FillRectangle(borde, 0, 0, 4, bannerSeguridad.Height);
        };
        return bannerSeguridad;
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
        var izquierda = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        resultados.Margin = new Padding(0, 13, 24, 0);
        izquierda.Controls.Add(resultados);
        retirar.Margin = new Padding(0, 3, 8, 3);
        izquierda.Controls.Add(retirar);
        ayudas.SetToolTip(retirar, usuario.Administrador
            ? "Quita la atención del listado. La historia clínica y su auditoría se conservan."
            : "Quita la atención del listado. Requiere la contraseña de un administrador. La historia se conserva.");
        var derecha = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
        derecha.Controls.AddRange([exportar, imprimir, abrir]);
        abrir.Margin = new Padding(0, 3, 0, 3);
        ayudas.SetToolTip(abrir, "Abrir la historia seleccionada (Enter o doble clic)");
        ayudas.SetToolTip(imprimir, "Imprimir la historia finalizada en papel carta");
        ayudas.SetToolTip(exportar, "Guardar la historia como PDF");
        pie.Controls.Add(izquierda, 0, 0);
        pie.Controls.Add(derecha, 1, 0);
        pie.Paint += (_, evento) =>
        {
            using var linea = new Pen(Estilo.Linea);
            evento.Graphics.DrawLine(linea, 0, 0, pie.Width, 0);
        };
        return pie;
    }

    private void PrepararAtajos()
    {
        KeyPreview = true;
        KeyDown += (_, evento) =>
        {
            Action? accion = evento.KeyData switch
            {
                Keys.Control | Keys.N => () => Editar(null),
                Keys.Control | Keys.F => () => { buscar.Focus(); buscar.SelectAll(); },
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
