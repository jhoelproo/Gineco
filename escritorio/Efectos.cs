using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Gineco;

/// <summary>Fundido entre pestañas o secciones: la vista anterior se desvanece sobre la nueva, que ya
/// está activa. No se usa en la lista de pacientes: ver filas viejas sobre las nuevas podría llevar a
/// abrir la historia equivocada.</summary>
internal sealed class Fundido : IDisposable
{
    private CapaAnimada? capa;

    internal void Cambiar(Control zona, Action cambio)
    {
        Preparar(zona);
        cambio();
        Revelar();
    }

    internal void Preparar(Control zona)
    {
        Dispose();
        if (zona.FindForm() is not { } ventana || !CapaAnimada.Admite(ventana) || !zona.Visible) return;
        var area = zona.RectangleToScreen(zona.ClientRectangle);
        using var imagen = CapaAnimada.Retratar(ventana, area);
        if (imagen is null) return;
        capa = CapaAnimada.Crear(ventana, imagen, area.Location);
        if (capa?.Presentar(1) == false) Dispose();
    }

    internal void Revelar() =>
        capa?.Animar(Animacion.DuracionFundido, avance => capa?.Presentar(1 - Animacion.Frenar(avance)), Dispose);

    public void Dispose()
    {
        var anterior = capa;
        capa = null;
        anterior?.Dispose();
    }
}

/// <summary>Atenúa y desenfoca la ventana mientras se responde una pregunta importante y deja nítido
/// solo aquello sobre lo que se pregunta, por ejemplo la fila de la paciente.</summary>
internal sealed class Enfoque : IDisposable
{
    private const int Reduccion = 7;
    private static readonly Color Velo = Color.FromArgb(76, 23, 46, 60);
    private readonly CapaAnimada? capa;
    private readonly Form? ventana;

    internal Enfoque(Form ventana, params IEnumerable<Rectangle> nitidas)
    {
        if (!CapaAnimada.Admite(ventana)) return;
        var area = ventana.RectangleToScreen(ventana.ClientRectangle);
        using var original = CapaAnimada.Retratar(ventana, area);
        if (original is null) return;
        using var velada = Desenfocar(original);
        using (var lienzo = Graphics.FromImage(velada))
        {
            using var velo = new SolidBrush(Velo);
            lienzo.FillRectangle(velo, 0, 0, velada.Width, velada.Height);
            lienzo.CompositingMode = CompositingMode.SourceCopy;
            foreach (var nitida in nitidas)
                lienzo.FillRectangle(Brushes.Transparent, new Rectangle(nitida.X - area.X, nitida.Y - area.Y, nitida.Width, nitida.Height));
        }
        capa = CapaAnimada.Crear(ventana, velada, area.Location);
        capa?.Presentar(0);
        capa?.Animar(Animacion.DuracionEnfoque, avance => capa.Presentar(Animacion.Frenar(avance)));
        this.ventana = ventana;
        ventana.SizeChanged += AlCambiarVentana;
        ventana.LocationChanged += AlCambiarVentana;
    }

    internal static Bitmap Desenfocar(Bitmap original)
    {
        using var reducida = new Bitmap(Math.Max(1, original.Width / Reduccion), Math.Max(1, original.Height / Reduccion), PixelFormat.Format32bppPArgb);
        Estirar(original, reducida);
        var resultado = new Bitmap(original.Width, original.Height, PixelFormat.Format32bppPArgb);
        Estirar(reducida, resultado);
        return resultado;
    }

    private static void Estirar(Bitmap origen, Bitmap destino)
    {
        using var lienzo = Graphics.FromImage(destino);
        using var bordes = new ImageAttributes();
        bordes.SetWrapMode(WrapMode.TileFlipXY);
        lienzo.CompositingMode = CompositingMode.SourceCopy;
        lienzo.InterpolationMode = InterpolationMode.HighQualityBilinear;
        lienzo.PixelOffsetMode = PixelOffsetMode.HighQuality;
        lienzo.DrawImage(origen, new Rectangle(Point.Empty, destino.Size), 0, 0, origen.Width, origen.Height, GraphicsUnit.Pixel, bordes);
    }

    private void AlCambiarVentana(object? remitente, EventArgs evento) => capa?.Dispose();

    public void Dispose()
    {
        if (ventana is null) return;
        ventana.SizeChanged -= AlCambiarVentana;
        ventana.LocationChanged -= AlCambiarVentana;
        capa?.Animar(Animacion.DuracionEnfoque, avance => capa.Presentar(1 - Animacion.Frenar(avance)), capa.Dispose);
    }
}

/// <summary>El nombre de la paciente viaja desde su fila de la bandeja hasta el título del editor:
/// confirma a la vista que se abrió la historia que se eligió.</summary>
internal static class ViajeDeTitulo
{
    private const double InicioAterrizaje = 0.8;

    /// <summary>Prepara el viaje. El título solo se oculta mientras su copia está en el aire.</summary>
    internal static void Preparar(Form ventana, Label titulo, Rectangle origen)
    {
        if (!Animacion.Permitida) return;
        var tinta = titulo.ForeColor;
        titulo.ForeColor = ventana.BackColor;
        ventana.Shown += (_, _) =>
        {
            void Mostrar() => titulo.ForeColor = tinta;
            if (!Despegar(ventana, titulo, origen, tinta, Mostrar)) Mostrar();
        };
    }

    private static bool Despegar(Form ventana, Label titulo, Rectangle origen, Color tinta, Action mostrar)
    {
        if (!CapaAnimada.Admite(ventana)) return false;
        float alturaFinal = titulo.Font.SizeInPoints * titulo.DeviceDpi / 72f;
        float alturaInicial = Estilo.LetraFecha.SizeInPoints * titulo.DeviceDpi / 72f;
        int margen = titulo.Font.Height / 6;
        int ancho = Math.Min(titulo.Width, TextRenderer.MeasureText(titulo.Text, titulo.Font).Width) + margen;
        var destino = titulo.RectangleToScreen(new Rectangle(0, 0, ancho, titulo.Height));
        using var inicial = Pintar(0);
        var capa = CapaAnimada.Crear(ventana, inicial, origen.Location);
        if (capa is null || !capa.Presentar(1))
        {
            capa?.Dispose();
            return false;
        }
        bool visible = false;
        void Aterrizar()
        {
            if (!visible) mostrar();
            visible = true;
        }
        capa.Animar(Animacion.DuracionViaje, avance =>
        {
            double viaje = Math.Min(1, avance / InicioAterrizaje);
            using var imagen = Pintar(viaje);
            capa.Cambiar(imagen);
            double suave = Animacion.Frenar(viaje);
            var posicion = new Point((int)Math.Round(Entre(origen.X, destino.X, suave)), (int)Math.Round(Entre(origen.Y, destino.Y, suave)));
            if (viaje >= 1) Aterrizar();
            capa.Presentar(viaje < 1 ? 1 : 1 - (avance - InicioAterrizaje) / (1 - InicioAterrizaje), posicion);
        }, () =>
        {
            Aterrizar();
            capa.Dispose();
        });
        return true;

        Bitmap Pintar(double viaje)
        {
            double suave = Animacion.Frenar(viaje);
            var tamano = new Size(Math.Max(1, (int)Entre(origen.Width, destino.Width, suave)), Math.Max(1, (int)Entre(origen.Height, destino.Height, suave)));
            var imagen = new Bitmap(tamano.Width, tamano.Height, PixelFormat.Format32bppPArgb);
            using var lienzo = Graphics.FromImage(imagen);
            lienzo.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            using var fondo = new SolidBrush(Color.FromArgb((int)(255 * (1 - suave)), Estilo.Principal));
            lienzo.FillRectangle(fondo, 0, 0, tamano.Width, tamano.Height);
            using var letra = new Font(titulo.Font.FontFamily, (float)Entre(alturaInicial, alturaFinal, suave), FontStyle.Bold, GraphicsUnit.Pixel);
            using var pincel = new SolidBrush(Mezclar(Estilo.EnPrincipal, tinta, suave));
            using var formato = new StringFormat(StringFormat.GenericTypographic)
            { LineAlignment = viaje < 1 ? StringAlignment.Center : StringAlignment.Near, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            lienzo.DrawString(titulo.Text, letra, pincel, new RectangleF(margen, 0, tamano.Width - margen, tamano.Height), formato);
            return imagen;
        }
    }

    private static double Entre(double desde, double hasta, double avance) => desde + (hasta - desde) * avance;

    private static Color Mezclar(Color desde, Color hasta, double avance) => Color.FromArgb(
        (int)Entre(desde.R, hasta.R, avance), (int)Entre(desde.G, hasta.G, avance), (int)Entre(desde.B, hasta.B, avance));
}

/// <summary>Aumento tipo «dock» para la lista de secciones: el texto crece bajo el puntero y un poco en
/// las vecinas. Las filas no cambian de tamaño ni de lugar, así que el clic cae siempre donde se apunta.</summary>
internal sealed class Lupa
{
    private const float AumentoMaximo = 1.5f;
    private const float Paso = 0.25f;
    private const double AlcanceEnFilas = 2;
    private const int DuracionEntrada = 120;
    private readonly ListBox lista;
    private readonly System.Windows.Forms.Timer reloj = new() { Interval = 10 };
    private readonly System.Diagnostics.Stopwatch tiempo = new();
    private double intensidad;
    private double desde;
    private bool dentro;
    private int puntero;
    private float[] aumentos = [];

    internal Lupa(ListBox lista)
    {
        this.lista = lista;
        lista.MouseMove += (_, evento) => Seguir(evento.Y);
        lista.MouseLeave += (_, _) => Cambiar(false);
        lista.Disposed += (_, _) => reloj.Dispose();
        reloj.Tick += (_, _) => Avanzar();
    }

    internal float Aumento(int indice) => indice < aumentos.Length ? aumentos[indice] : 0;

    internal void Seguir(int y)
    {
        puntero = y;
        if (!dentro) Cambiar(true);
        Calcular();
    }

    private void Cambiar(bool entra)
    {
        if (entra && !Animacion.Permitida) return;
        dentro = entra;
        desde = intensidad;
        tiempo.Restart();
        reloj.Start();
    }

    private void Avanzar()
    {
        double avance = Math.Min(1, tiempo.Elapsed.TotalMilliseconds / DuracionEntrada);
        intensidad = desde + ((dentro ? 1 : 0) - desde) * Animacion.Frenar(avance);
        if (avance >= 1) reloj.Stop();
        Calcular();
    }

    private void Calcular()
    {
        var nuevos = new float[lista.Items.Count];
        for (int i = 0; i < nuevos.Length; i++)
        {
            var fila = lista.GetItemRectangle(i);
            double distancia = Math.Abs(fila.Top + fila.Height / 2.0 - puntero) / fila.Height;
            double cercania = Math.Max(0, 1 - distancia / AlcanceEnFilas);
            nuevos[i] = (float)Math.Round(AumentoMaximo * cercania * cercania * intensidad / Paso) * Paso;
        }
        for (int i = 0; i < nuevos.Length; i++)
            if (nuevos[i] != Aumento(i)) Redibujar(lista, lista.GetItemRectangle(i));
        aumentos = nuevos;
    }

    /// <summary>Pide redibujar sin borrar antes el fondo, que es lo que produce el parpadeo.</summary>
    internal static void Redibujar(ListBox lista, Rectangle zona)
    {
        if (!lista.IsHandleCreated) return;
        var limites = new Limites { Izquierda = zona.Left, Arriba = zona.Top, Derecha = zona.Right, Abajo = zona.Bottom };
        InvalidateRect(lista.Handle, ref limites, false);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Limites
    {
        internal int Izquierda, Arriba, Derecha, Abajo;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool InvalidateRect(nint ventana, ref Limites zona, [MarshalAs(UnmanagedType.Bool)] bool borrar);
}
