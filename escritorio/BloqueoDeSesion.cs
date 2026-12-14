using System.Security.Cryptography;

namespace Gineco;

/// <summary>Comprueba la contraseña de la sesión abierta sin guardarla: solo conserva en memoria
/// una derivación PBKDF2 con sal aleatoria, de modo que el desbloqueo funciona sin Internet.</summary>
internal sealed class VerificadorDeClave
{
    private const int Iteraciones = 100_000;
    private readonly byte[] sal = RandomNumberGenerator.GetBytes(16);
    private readonly byte[] huella;

    private VerificadorDeClave(string clave) => huella = Derivar(clave);

    internal static VerificadorDeClave Crear(string clave) => new(clave);

    internal bool Comprobar(string clave) => CryptographicOperations.FixedTimeEquals(huella, Derivar(clave));

    private byte[] Derivar(string clave) => Rfc2898DeriveBytes.Pbkdf2(clave, sal, Iteraciones, HashAlgorithmName.SHA256, 32);
}

/// <summary>Registra la última interacción con Gineco: teclado, ratón, rueda, pantalla táctil, barra de título
/// y barras de desplazamiento. Con <see cref="ActividadCompartida"/> cuenta la de todas las copias abiertas.</summary>
internal sealed class DetectorDeActividad : IMessageFilter, IDisposable
{
    private const int TeclaPulsada = 0x0100, TeclaSistema = 0x0104, RatonMovido = 0x0200,
        IzquierdoPulsado = 0x0201, DerechoPulsado = 0x0204, CentralPulsado = 0x0207, Rueda = 0x020A,
        LateralPulsado = 0x020B, RuedaHorizontal = 0x020E, MarcoMovido = 0x00A0, MarcoIzquierdoPulsado = 0x00A1,
        MarcoDerechoPulsado = 0x00A4, PunteroPulsado = 0x0246;
    private readonly Func<long> reloj;
    private readonly ActividadCompartida? compartida;
    private long propia;
    private Point ultimaPosicion = Point.Empty;

    internal DetectorDeActividad(Func<long>? reloj = null, ActividadCompartida? compartida = null)
    {
        // TickCount64 cuenta desde el arranque de Windows, por lo que vale lo mismo en todas las copias.
        this.reloj = reloj ?? (() => Environment.TickCount64);
        this.compartida = compartida;
        Registrar();
    }

    internal long UltimaActividad => compartida is null ? propia : Math.Max(propia, compartida.Ultima);

    internal TimeSpan Inactividad => TimeSpan.FromMilliseconds(reloj() - UltimaActividad);

    internal void Registrar()
    {
        propia = reloj();
        compartida?.Ultima = propia;
    }

    public void Dispose() => compartida?.Dispose();

    public bool PreFilterMessage(ref Message mensaje)
    {
        switch (mensaje.Msg)
        {
            case TeclaPulsada or TeclaSistema or IzquierdoPulsado or DerechoPulsado or CentralPulsado or Rueda
                or LateralPulsado or RuedaHorizontal or MarcoIzquierdoPulsado or MarcoDerechoPulsado or PunteroPulsado:
                Registrar();
                break;
            case RatonMovido or MarcoMovido:
                // Windows repite WM_MOUSEMOVE sin desplazamiento real; solo cuenta un movimiento verdadero.
                var posicion = Cursor.Position;
                if (posicion != ultimaPosicion) Registrar();
                ultimaPosicion = posicion;
                break;
        }
        return false;
    }
}

internal enum ResultadoBloqueo { Desbloqueada, CerrarSesion }

/// <summary>Pantalla que cubre la aplicación tras la inactividad para que nadie vea ni edite
/// historias con la sesión de otro médico. El borrador abierto sigue autoguardándose.</summary>
internal sealed class BloqueoDeSesion : Form
{
    private const int IntentosAntesDeEspera = 5;
    private readonly Func<string, bool> verificar;
    private readonly TextBox clave = new() { Width = 290, MaxLength = 256, UseSystemPasswordChar = true, Name = "claveDesbloqueo" };
    private readonly Label estado = Estilo.Texto("", 10);
    private readonly Button desbloquear = Estilo.Boton("Desbloquear", Estilo.Principal);
    private int fallos;
    private bool permitirCierre;

    internal ResultadoBloqueo Resultado { get; private set; } = ResultadoBloqueo.Desbloqueada;

    internal BloqueoDeSesion(Medico medico, Func<string, bool> verificar, Rectangle? area = null)
    {
        this.verificar = verificar;
        Estilo.Ventana(this);
        Text = "Sesión bloqueada";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Bounds = area ?? Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1024, 768);
        TopMost = true;
        KeyPreview = true;

        var tarjeta = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Estilo.Papel,
            Padding = new Padding(32, 28, 32, 26)
        };
        Estilo.DibujarTarjeta(tarjeta, Estilo.Principal);
        var servicio = Estilo.Texto("Emergencia ginecológica", 10, true);
        servicio.ForeColor = Estilo.Principal;
        tarjeta.Controls.Add(servicio);
        tarjeta.Controls.Add(Estilo.Texto("Sesión bloqueada", 22, true));
        var nota = Estilo.Texto($"Sesión de {medico.Nombre} ({medico.Exequatur}). Lo que tenías abierto sigue ahí: escribe tu contraseña para continuar.", 10);
        nota.ForeColor = Estilo.Secundario;
        nota.MaximumSize = new Size(380, 0);
        nota.Margin = new Padding(0, 2, 0, 10);
        tarjeta.Controls.Add(nota);
        Estilo.CampoClave(tarjeta, "Contraseña", clave);
        Estilo.AvisoMayusculas(tarjeta, clave);
        estado.MaximumSize = new Size(380, 0);
        estado.AccessibleRole = AccessibleRole.Alert;
        estado.ForeColor = Estilo.Peligro;
        tarjeta.Controls.Add(estado);
        var acciones = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
        desbloquear.Click += (_, _) => Desbloquear();
        acciones.Controls.Add(desbloquear);
        var salir = Estilo.Boton("Cerrar sesión");
        salir.Click += (_, _) => Terminar(ResultadoBloqueo.CerrarSesion);
        acciones.Controls.Add(salir);
        tarjeta.Controls.Add(acciones);
        var ayuda = Estilo.Texto("Cerrar sesión conserva el borrador abierto y permite entrar con otra cuenta.", 9);
        ayuda.ForeColor = Estilo.Secundario;
        ayuda.MaximumSize = new Size(380, 0);
        tarjeta.Controls.Add(ayuda);

        Controls.Add(tarjeta);
        AcceptButton = desbloquear;
        void Centrar() => tarjeta.Location = new Point(Math.Max(0, (ClientSize.Width - tarjeta.Width) / 2),
            Math.Max(0, (ClientSize.Height - tarjeta.Height) / 2));
        tarjeta.SizeChanged += (_, _) => Centrar();
        Resize += (_, _) => Centrar();
        Shown += (_, _) => { Centrar(); clave.Focus(); };
        FormClosing += (_, evento) =>
        {
            if (!permitirCierre && evento.CloseReason == CloseReason.UserClosing) evento.Cancel = true;
        };
    }

    private void Desbloquear()
    {
        if (fallos >= IntentosAntesDeEspera)
        {
            estado.Text = "Demasiados intentos. Usa Cerrar sesión y vuelve a entrar con tu cuenta.";
            return;
        }
        if (clave.Text.Length > 0 && verificar(clave.Text))
        {
            Terminar(ResultadoBloqueo.Desbloqueada);
            return;
        }
        fallos++;
        clave.Clear();
        clave.Focus();
        int restantes = IntentosAntesDeEspera - fallos;
        estado.Text = restantes <= 0
            ? "Demasiados intentos. Usa Cerrar sesión y vuelve a entrar con tu cuenta."
            : $"Contraseña incorrecta. Te {(restantes == 1 ? "queda 1 intento" : $"quedan {restantes} intentos")}.";
        if (restantes <= 0) desbloquear.Enabled = false;
    }

    private void Terminar(ResultadoBloqueo resultado)
    {
        Resultado = resultado;
        permitirCierre = true;
        DialogResult = DialogResult.OK;
    }
}
