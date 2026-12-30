using System.Collections.Concurrent;

namespace Gineco;

internal static class Estilo
{
    private static readonly ConcurrentDictionary<(float Tamano, FontStyle Estilo), Font> Fuentes = new();
    internal static Color Fondo => SystemInformation.HighContrast ? SystemColors.Window : Color.FromArgb(242, 247, 249);
    internal static Color Papel => SystemColors.Window;
    internal static Color Superficie => SystemInformation.HighContrast ? Papel : Color.FromArgb(248, 251, 252);
    internal static Color Tinta => SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(23, 46, 60);
    internal static Color Secundario => SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(68, 93, 107);
    internal static Color Principal => SystemInformation.HighContrast ? SystemColors.Highlight : Color.FromArgb(0, 94, 113);
    internal static Color Guardar => SystemInformation.HighContrast ? SystemColors.Highlight : Color.FromArgb(24, 107, 76);
    internal static Color Linea => SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(190, 207, 215);
    internal static Color BordeSuave => SystemInformation.HighContrast ? Linea : Color.FromArgb(212, 224, 230);
    internal static Color Resalte => SystemInformation.HighContrast ? SystemColors.Window : Color.FromArgb(227, 241, 246);
    internal static Color FondoInsignia => SystemInformation.HighContrast ? Papel : Color.FromArgb(228, 242, 246);
    internal static Color Peligro => SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(155, 47, 34);
    internal static Color FondoPeligro => SystemInformation.HighContrast ? SystemColors.Window : Color.FromArgb(253, 237, 234);
    internal static Color Exito => SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(24, 128, 72);
    internal static Color FondoExito => SystemInformation.HighContrast ? Papel : Color.FromArgb(232, 246, 238);
    internal static Color Atencion => SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(168, 104, 0);
    internal static Color FondoAtencion => SystemInformation.HighContrast ? Papel : Color.FromArgb(255, 244, 217);
    internal static Color EnPrincipal => SystemInformation.HighContrast ? SystemColors.HighlightText : Color.White;
    internal static Font LetraFuerte => Fuente(11, true);
    internal static Font LetraFecha => Fuente(12, true);
    private static readonly Lazy<Icon> IconoGineco = new(() => new Icon(Clinica.Recurso("icono_salud.ico")));

    internal static Font Fuente(float tamano = 11, bool fuerte = false) =>
        Fuentes.GetOrAdd((tamano, fuerte ? FontStyle.Bold : FontStyle.Regular),
            clave => new Font("Segoe UI", clave.Tamano, clave.Estilo));

    internal static void Ventana(Form ventana)
    {
        ventana.AutoScaleMode = AutoScaleMode.Dpi;
        ventana.Font = Fuente(11);
        ventana.BackColor = Fondo;
        ventana.ForeColor = Tinta;
        ventana.Icon = IconoGineco.Value;
    }

    internal static Label Texto(string texto, float tamano = 11, bool fuerte = false) => new()
    {
        Text = texto,
        AutoSize = true,
        Font = Fuente(tamano, fuerte)
    };

    internal static Button Boton(string texto, Color? acento = null)
    {
        var boton = new Button
        {
            Text = texto,
            AutoSize = true,
            MinimumSize = new Size(0, 42),
            Padding = new Padding(12, 0, 12, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = acento ?? Papel,
            ForeColor = acento.HasValue ? EnPrincipal : Tinta,
            UseVisualStyleBackColor = false
        };
        boton.FlatAppearance.BorderColor = acento ?? Linea;
        if (!acento.HasValue && !SystemInformation.HighContrast)
        {
            boton.FlatAppearance.MouseOverBackColor = Resalte;
            boton.FlatAppearance.MouseDownBackColor = FondoInsignia;
        }
        boton.Cursor = Cursors.Hand;
        boton.Margin = new Padding(0, 3, 8, 3);
        if (acento is { } activo) boton.EnabledChanged += (_, _) => PintarBoton(boton, activo);
        else boton.EnabledChanged += (_, _) =>
        {
            boton.BackColor = boton.Enabled ? Papel : Fondo;
            boton.ForeColor = boton.Enabled ? Tinta : Secundario;
            boton.FlatAppearance.BorderColor = boton.Enabled ? Linea : BordeSuave;
        };
        return boton;
    }

    /// <summary>Acción destructiva: contorno y texto rojos para distinguirla de las acciones habituales.</summary>
    internal static Button BotonPeligro(string texto)
    {
        var boton = Boton(texto);
        void Pintar()
        {
            boton.ForeColor = boton.Enabled ? Peligro : Secundario;
            boton.FlatAppearance.BorderColor = boton.Enabled ? Peligro : BordeSuave;
        }
        boton.FlatAppearance.MouseOverBackColor = FondoPeligro;
        boton.EnabledChanged += (_, _) => Pintar();
        Pintar();
        return boton;
    }

    private static void PintarBoton(Button boton, Color activo)
    {
        boton.BackColor = boton.Enabled ? activo : Fondo;
        boton.ForeColor = boton.Enabled ? EnPrincipal : Secundario;
        boton.FlatAppearance.BorderColor = boton.Enabled ? activo : Linea;
    }

    internal static FlowLayoutPanel Columna() => new()
    {
        Dock = DockStyle.Fill,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoScroll = true,
        BackColor = Papel,
        Padding = new Padding(24)
    };

    internal static void Campo(Control panel, string etiqueta, Control entrada)
    {
        entrada.AccessibleName = etiqueta;
        var rotulo = Texto(etiqueta, fuerte: true);
        rotulo.Margin = new Padding(0, 7, 0, 2);
        entrada.Margin = new Padding(0, 0, 0, 8);
        panel.Controls.Add(rotulo);
        panel.Controls.Add(entrada);
    }

    internal static void CampoClave(Control panel, string etiqueta, TextBox campo, string? placeholder = null)
    {
        if (!string.IsNullOrEmpty(placeholder)) campo.PlaceholderText = placeholder;
        campo.AccessibleName = etiqueta;
        var rotulo = Texto(etiqueta, fuerte: true);
        rotulo.Margin = new Padding(0, 7, 0, 2);
        var fila = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            Margin = new Padding(0, 0, 0, 8),
            Padding = Padding.Empty
        };
        campo.Margin = new Padding(0, 2, 8, 0);
        var alternar = Boton("Mostrar");
        alternar.MinimumSize = new Size(80, 30);
        alternar.Padding = new Padding(8, 0, 8, 0);
        alternar.Margin = Padding.Empty;
        alternar.AccessibleName = $"Mostrar u ocultar {etiqueta}";
        alternar.Click += (_, _) =>
        {
            campo.UseSystemPasswordChar = !campo.UseSystemPasswordChar;
            alternar.Text = campo.UseSystemPasswordChar ? "Mostrar" : "Ocultar";
            campo.Focus();
        };
        fila.Controls.AddRange([campo, alternar]);
        panel.Controls.Add(rotulo);
        panel.Controls.Add(fila);
    }

    internal static Label Insignia(string texto, Color fondo, Color tinta)
    {
        var etiqueta = new Label
        {
            Text = texto,
            AutoSize = true,
            Font = Fuente(9, true),
            BackColor = fondo,
            ForeColor = tinta,
            Padding = new Padding(9, 4, 9, 4),
            Margin = new Padding(0, 2, 6, 2)
        };
        if (SystemInformation.HighContrast)
        {
            etiqueta.Paint += (_, evento) =>
            {
                using var borde = new Pen(Linea);
                evento.Graphics.DrawRectangle(borde, 0, 0, etiqueta.Width - 1, etiqueta.Height - 1);
            };
        }
        return etiqueta;
    }

    internal static FlowLayoutPanel Tarjeta(string titulo, Color? acento = null)
    {
        var tarjeta = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Papel,
            Padding = new Padding(18, 14, 18, 14),
            Margin = new Padding(0, 0, 0, 12)
        };
        DibujarTarjeta(tarjeta, acento);
        var rotulo = Texto(titulo, 12, true);
        rotulo.ForeColor = acento ?? Principal;
        rotulo.Margin = new Padding(0, 0, 0, 6);
        tarjeta.Controls.Add(rotulo);
        return tarjeta;
    }

    internal static void DibujarTarjeta(Control tarjeta, Color? acentoSuperior = null)
    {
        tarjeta.Paint += (_, evento) =>
        {
            if (acentoSuperior is { } acento)
            {
                using var franja = new SolidBrush(acento);
                evento.Graphics.FillRectangle(franja, 0, 0, tarjeta.Width, 4);
            }
            using var borde = new Pen(Linea);
            evento.Graphics.DrawRectangle(borde, 0, 0, tarjeta.Width - 1, tarjeta.Height - 1);
        };
    }

    /// <summary>Lee el mensaje en voz alta si hay un lector de pantalla activo.</summary>
    internal static void Anunciar(Label mensaje) => mensaje.AccessibilityObject.RaiseAutomationNotification(
        System.Windows.Forms.Automation.AutomationNotificationKind.ActionCompleted,
        System.Windows.Forms.Automation.AutomationNotificationProcessing.ImportantMostRecent, mensaje.Text);

    internal static Panel Separador(int ancho = 360, int margenVertical = 10) => new()
    {
        Width = ancho,
        Height = 1,
        BackColor = BordeSuave,
        Margin = new Padding(0, margenVertical, 0, margenVertical)
    };

    internal static void HabilitarDobleBufer(Control control) =>
        typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?.SetValue(control, true);

    /// <summary>Aplica un cambio que afecta a muchos controles anidados y recalcula la distribución una
    /// sola vez, de dentro hacia fuera, en vez de repetirla por cada control.</summary>
    internal static void DistribuirUnaVez(Control raiz, Action cambio)
    {
        var contenedores = new List<Control> { raiz };
        for (int i = 0; i < contenedores.Count; i++)
            contenedores.AddRange(contenedores[i].Controls.Cast<Control>().Where(hijo => hijo.HasChildren));
        foreach (var contenedor in contenedores) contenedor.SuspendLayout();
        try { cambio(); }
        finally
        {
            for (int i = contenedores.Count - 1; i >= 0; i--) contenedores[i].ResumeLayout();
        }
    }

    internal static void AvisoMayusculas(Control panel, params Control[] camposClave)
    {
        var aviso = Texto("Bloq Mayús está activado.", 9, true);
        aviso.ForeColor = Atencion;
        aviso.AccessibleRole = AccessibleRole.Alert;
        aviso.Margin = new Padding(0, 0, 0, 6);
        aviso.Visible = false;
        void Revisar() => aviso.Visible = Control.IsKeyLocked(Keys.CapsLock);
        foreach (var clave in camposClave)
        {
            clave.Enter += (_, _) => Revisar();
            clave.KeyDown += (_, _) => Revisar();
            clave.KeyUp += (_, _) => Revisar();
        }
        panel.Controls.Add(aviso);
    }

    internal static Control Encabezado(string titulo, string? descripcion = null)
    {
        var panel = Barra(DockStyle.Top);
        panel.FlowDirection = FlowDirection.TopDown;
        panel.WrapContents = false;
        panel.BackColor = Fondo;
        panel.Padding = new Padding(22, 13, 22, 12);
        panel.Controls.Add(Texto(titulo, 22, true));
        if (descripcion is not null)
        {
            var nota = Texto(descripcion, 10);
            nota.ForeColor = Secundario;
            panel.Controls.Add(nota);
        }
        return panel;
    }

    internal static DataGridView Tabla(string nombre) => new()
    {
        Dock = DockStyle.Fill,
        AccessibleName = nombre,
        AutoGenerateColumns = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false,
        RowHeadersVisible = false,
        MultiSelect = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect
    };

    internal static void PresentarTabla(DataGridView tabla)
    {
        HabilitarDobleBufer(tabla);
        tabla.BorderStyle = BorderStyle.None;
        tabla.BackgroundColor = Papel;
        tabla.GridColor = BordeSuave;
        tabla.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        tabla.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        tabla.EnableHeadersVisualStyles = false;
        tabla.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        tabla.ColumnHeadersHeight = 42;
        tabla.RowTemplate.Height = 44;
        tabla.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            Font = LetraFuerte,
            BackColor = Fondo,
            ForeColor = Tinta,
            Padding = new Padding(10, 0, 6, 0),
            SelectionBackColor = Fondo,
            SelectionForeColor = Tinta
        };
        tabla.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Papel,
            ForeColor = Tinta,
            Padding = new Padding(10, 6, 6, 6),
            SelectionBackColor = Principal,
            SelectionForeColor = EnPrincipal
        };
        tabla.AlternatingRowsDefaultCellStyle.BackColor = Superficie;
    }

    internal static Label MensajeVacio(string mensaje) => new()
    {
        Dock = DockStyle.Fill,
        Text = mensaje,
        TextAlign = ContentAlignment.MiddleCenter,
        ForeColor = Secundario,
        BackColor = Papel,
        Font = LetraFuerte,
        Padding = new Padding(16)
    };

    internal static FlowLayoutPanel Barra(DockStyle lado) => new()
    {
        Dock = lado,
        AutoSize = true,
        Padding = new Padding(16, 8, 16, 8),
        BackColor = Papel
    };
}
