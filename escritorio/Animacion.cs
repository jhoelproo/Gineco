using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Gineco;

/// <summary>Decide si la interfaz puede animarse y con qué ritmo. Se apaga sola con los efectos de
/// animación de Windows desactivados, en alto contraste y por escritorio remoto.</summary>
internal static class Animacion
{
    internal const int DuracionFundido = 150;
    internal const int DuracionViaje = 260;
    internal const int DuracionEnfoque = 160;
    private const uint ConsultarAnimaciones = 0x1042;

    /// <summary>Las pruebas la fijan; en uso normal queda vacía y manda la configuración de Windows.</summary>
    internal static bool? Forzada { get; set; }

    internal static bool Permitida => Forzada ??
        (!SystemInformation.HighContrast && !SystemInformation.TerminalServerSession && AnimacionesDeWindows());

    /// <summary>Empieza rápido y frena al llegar.</summary>
    internal static double Frenar(double avance) => 1 - Math.Pow(1 - avance, 3);

    private static bool AnimacionesDeWindows()
    {
        int activas = 1;
        return !SystemParametersInfo(ConsultarAnimaciones, 0, ref activas, 0) || activas != 0;
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint accion, uint parametro, ref int valor, uint aviso);
}

/// <summary>Imagen que se dibuja encima de una ventana mientras dura un efecto. No recibe clics ni
/// el foco: debajo, los controles reales ya responden. Si algo falla, el efecto se omite.</summary>
internal sealed class CapaAnimada : NativeWindow, IDisposable
{
    private const int EstiloEmergente = unchecked((int)0x80000000);
    private const int CapaTransparenteSinFoco = 0x00080000 | 0x00000020 | 0x08000000 | 0x00000080;
    private const int MensajeDestruir = 0x0002;
    private const int MostrarSinActivar = 8;
    private const int CopiarOrigen = 0x00CC0020;
    private const int UsarAlfa = 2;
    private readonly System.Windows.Forms.Timer reloj = new() { Interval = 10 };
    private readonly Stopwatch tiempo = new();
    private readonly Form duena;
    private readonly Rectangle limitesDuena;
    private readonly nint memoria;
    private nint mapa;
    private nint mapaInicial;
    private Size tamano;
    private Point posicion;
    private Mezcla mezcla;
    private bool visible;
    private bool liberada;
    private Action<double>? cuadro;
    private Action? alTerminar;
    private int duracion;

    private CapaAnimada(Form duena, Bitmap imagen, Point posicion)
    {
        this.duena = duena;
        this.posicion = posicion;
        limitesDuena = duena.Bounds;
        CreateHandle(new CreateParams
        {
            Parent = duena.Handle,
            Style = EstiloEmergente,
            ExStyle = CapaTransparenteSinFoco,
            X = posicion.X,
            Y = posicion.Y,
            Width = imagen.Width,
            Height = imagen.Height
        });
        memoria = CreateCompatibleDC(0);
        Cambiar(imagen);
        reloj.Tick += (_, _) => Avanzar();
    }

    internal static bool Admite(Form? ventana) => Animacion.Permitida &&
        ventana is { IsHandleCreated: true, Visible: true, IsDisposed: false } && ventana.WindowState != FormWindowState.Minimized;

    internal static CapaAnimada? Crear(Form duena, Bitmap imagen, Point posicion)
    {
        try { return new CapaAnimada(duena, imagen, posicion); }
        catch (Exception error) when (error is Win32Exception or ExternalException or ArgumentException or OutOfMemoryException) { return null; }
    }

    /// <summary>Copia lo que muestra ahora mismo una zona de la ventana, aunque otra la tape.</summary>
    internal static Bitmap? Retratar(Form ventana, Rectangle zonaEnPantalla)
    {
        if (zonaEnPantalla.Width <= 0 || zonaEnPantalla.Height <= 0) return null;
        try
        {
            using var copia = new Bitmap(zonaEnPantalla.Width, zonaEnPantalla.Height, PixelFormat.Format32bppRgb);
            var origen = ventana.PointToClient(zonaEnPantalla.Location);
            using (var lienzo = Graphics.FromImage(copia))
            {
                nint destino = lienzo.GetHdc();
                nint fuente = GetDC(ventana.Handle);
                try { BitBlt(destino, 0, 0, copia.Width, copia.Height, fuente, origen.X, origen.Y, CopiarOrigen); }
                finally
                {
                    _ = ReleaseDC(ventana.Handle, fuente);
                    lienzo.ReleaseHdc(destino);
                }
            }
            return copia.Clone(new Rectangle(Point.Empty, copia.Size), PixelFormat.Format32bppPArgb);
        }
        catch (Exception error) when (error is ExternalException or ArgumentException or OutOfMemoryException) { return null; }
    }

    internal void Cambiar(Bitmap imagen)
    {
        nint nuevo = imagen.GetHbitmap(Color.FromArgb(0));
        nint previo = SelectObject(memoria, nuevo);
        if (mapa == 0) mapaInicial = previo;
        else DeleteObject(mapa);
        mapa = nuevo;
        tamano = imagen.Size;
    }

    internal bool Presentar(double opacidad, Point? destino = null)
    {
        if (liberada) return false;
        posicion = destino ?? posicion;
        mezcla = new Mezcla { Opacidad = (byte)Math.Clamp(opacidad * 255, 0, 255), Formato = 1 };
        var origen = Point.Empty;
        if (!UpdateLayeredWindow(Handle, 0, ref posicion, ref tamano, memoria, ref origen, 0, ref mezcla, UsarAlfa)) return false;
        if (!visible) ShowWindow(Handle, MostrarSinActivar);
        visible = true;
        return true;
    }

    /// <summary>Llama a <paramref name="alAvanzar"/> con valores de 0 a 1. El tiempo empieza a contar en el
    /// primer cuadro, cuando la ventana ya terminó de dibujarse.</summary>
    internal void Animar(int milisegundos, Action<double> alAvanzar, Action? terminar = null)
    {
        if (liberada) return;
        duracion = milisegundos;
        cuadro = alAvanzar;
        alTerminar = terminar;
        tiempo.Reset();
        reloj.Start();
    }

    private void Avanzar()
    {
        if (duena.IsDisposed || duena.Bounds != limitesDuena)
        {
            Dispose();
            return;
        }
        tiempo.Start();
        double avance = Math.Min(1, tiempo.Elapsed.TotalMilliseconds / duracion);
        cuadro?.Invoke(avance);
        if (avance < 1) return;
        reloj.Stop();
        var terminar = alTerminar;
        alTerminar = null;
        terminar?.Invoke();
    }

    protected override void WndProc(ref Message mensaje)
    {
        if (mensaje.Msg == MensajeDestruir) Liberar();
        base.WndProc(ref mensaje);
    }

    public void Dispose()
    {
        if (Handle != 0) DestroyHandle();
        Liberar();
    }

    private void Liberar()
    {
        if (liberada) return;
        liberada = true;
        reloj.Dispose();
        if (mapa != 0)
        {
            SelectObject(memoria, mapaInicial);
            DeleteObject(mapa);
        }
        DeleteDC(memoria);
        var terminar = alTerminar;
        alTerminar = null;
        terminar?.Invoke();
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Mezcla
    {
        internal byte Operacion;
        internal byte Reservado;
        internal byte Opacidad;
        internal byte Formato;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateLayeredWindow(nint ventana, nint pantalla, ref Point posicion, ref Size tamano,
        nint fuente, ref Point origen, int clave, ref Mezcla mezcla, int modo);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(nint ventana, int modo);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint ventana);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint ventana, nint contexto);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint contexto);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(nint contexto);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint contexto, nint objeto);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(nint objeto);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BitBlt(nint destino, int x, int y, int ancho, int alto, nint fuente, int origenX, int origenY, int operacion);
}
