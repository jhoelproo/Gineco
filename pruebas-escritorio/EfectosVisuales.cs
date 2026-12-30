using System.Runtime.InteropServices;
using Xunit;

namespace Gineco.Pruebas;

public sealed partial class Ventanas
{
    [Fact]
    public Task ElFundidoDeSeccionesNoRetrasaLaCapturaYSeRetiraSolo()
    {
        return ConAnimaciones(() =>
        {
            using var archivo = new Archivo(":memory:");
            using var editor = new Editor(archivo, new Medico("01", "Médica ficticia", false), null);
            editor.Show();
            Application.DoEvents();
            var secciones = Assert.IsType<ListBox>(editor.Controls.Find("secciones", true).Single());
            for (int seccion = 1; seccion < secciones.Items.Count; seccion++)
            {
                secciones.SelectedIndex = seccion;
                Assert.Single(CapasDelHilo());
            }
            secciones.SelectedIndex = 1;
            var motivo = editor.Controls.Find("motivo", true).Single();
            Assert.True(motivo.Visible);
            Assert.True(motivo.Focus());
            motivo.Text = "DOLOR";
            EsperarHasta(() => CapasDelHilo().Count == 0);
            Assert.Equal("DOLOR", motivo.Text);
        });
    }

    [Fact]
    public Task ElNombreViajaAlEditorYElTituloSiempreQuedaVisible()
    {
        return ConAnimaciones(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Médica ficticia", false);
            GuardarHistoriaParaMenu(archivo, medico, "Paciente ficticia", 14, false);
            foreach (bool cerrarEnPlenoVuelo in new[] { false, true })
            {
                using var editor = new Editor(archivo, medico, archivo.Listar(medico).Single());
                var titulo = Descendientes(editor).OfType<Label>().Single(l => l.AccessibleName == "Nombre de la paciente");
                var tinta = titulo.ForeColor;
                editor.TraerTitulo(new Rectangle(200, 300, 260, 46));
                editor.Show();
                EsperarHasta(() => CapasDelHilo().Count == 1);
                if (cerrarEnPlenoVuelo) editor.Location = new Point(editor.Left + 40, editor.Top);
                EsperarHasta(() => CapasDelHilo().Count == 0);
                Assert.Equal(tinta, titulo.ForeColor);
            }
        });
    }

    [Fact]
    public Task ElEnfoqueDejaNitidaSoloLaZonaIndicadaYSeRetira()
    {
        return ConAnimaciones(() =>
        {
            using var ventana = new Form { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(80, 80, 500, 400) };
            ventana.Show();
            Application.DoEvents();
            var foco = new Enfoque(ventana, ventana.RectangleToScreen(new Rectangle(20, 20, 200, 40)));
            Assert.Single(CapasDelHilo());
            foco.Dispose();
            EsperarHasta(() => CapasDelHilo().Count == 0);
            using (new Enfoque(ventana)) ventana.Size = new Size(520, 420);
            Assert.Empty(CapasDelHilo());

            using var original = new Bitmap(70, 70);
            using (var lienzo = Graphics.FromImage(original))
            {
                lienzo.Clear(Color.White);
                lienzo.FillRectangle(Brushes.Black, 34, 0, 2, 70);
            }
            using var borrosa = Enfoque.Desenfocar(original);
            Assert.True(borrosa.GetPixel(35, 35).R > 120);
            Assert.Equal(255, borrosa.GetPixel(35, 35).A);
        });
    }

    [Fact]
    public Task LaLupaAgrandaLaSeccionBajoElPunteroSinMoverLasFilas()
    {
        return ConAnimaciones(() =>
        {
            using var ventana = new Form { ClientSize = new Size(300, 300) };
            using var lista = new ListBox { Dock = DockStyle.Fill, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 34, IntegralHeight = false };
            lista.Items.AddRange(Editor.Secciones);
            ventana.Controls.Add(lista);
            ventana.Show();
            var antes = Enumerable.Range(0, lista.Items.Count).Select(lista.GetItemRectangle).ToArray();
            var lupa = new Lupa(lista);
            lupa.Seguir(antes[3].Top + 17);
            EsperarHasta(() => lupa.Aumento(3) >= 1.5f);
            Assert.InRange(lupa.Aumento(2), 0.25f, 1f);
            Assert.Equal(lupa.Aumento(2), lupa.Aumento(4));
            Assert.Equal(0, lupa.Aumento(0));
            Assert.Equal(0, lupa.Aumento(6));
            Assert.Equal(antes, Enumerable.Range(0, lista.Items.Count).Select(lista.GetItemRectangle));
        });
    }

    [Fact]
    public Task TodasLasSeccionesMuestranSuNombre()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            using var editor = new Editor(archivo, new Medico("01", "Médica ficticia", false), null);
            for (int seccion = 0; seccion < Editor.Secciones.Length; seccion++)
                foreach (bool seleccionada in new[] { false, true })
                {
                    using var fila = editor.PintarSeccion(seccion, new Size(280, 34), seleccionada);
                    int tinta = Enumerable.Range(12, 190).Sum(x => Enumerable.Range(0, 34).Count(y => fila.GetPixel(x, y).GetBrightness() < 0.5f));
                    Assert.True(tinta > 60, $"Sección {seccion + 1} sin nombre visible ({tinta} píxeles).");
                }
        });
    }

    [Fact]
    public Task SinAnimacionesDeWindowsNoSeCreaNingunEfecto()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            using var editor = new Editor(archivo, new Medico("01", "Médica ficticia", false), null);
            var titulo = Descendientes(editor).OfType<Label>().Single(l => l.AccessibleName == "Nombre de la paciente");
            var tinta = titulo.ForeColor;
            editor.TraerTitulo(new Rectangle(200, 300, 260, 46));
            Assert.Equal(tinta, titulo.ForeColor);
            editor.Show();
            Assert.IsType<ListBox>(editor.Controls.Find("secciones", true).Single()).SelectedIndex = 4;
            using var foco = new Enfoque(editor);
            Assert.Empty(CapasDelHilo());
        });
    }

    private static Task ConAnimaciones(Action accion) => EnVentana(() =>
    {
        Animacion.Forzada = true;
        try { accion(); }
        finally { Animacion.Forzada = false; }
    });

    private static List<nint> CapasDelHilo()
    {
        const int estiloExtendido = -20;
        const int capaSinFoco = 0x00080000 | 0x08000000;
        var capas = new List<nint>();
        EnumThreadWindows(GetCurrentThreadId(), (ventana, _) =>
        {
            if (IsWindowVisible(ventana) && (GetWindowLong(ventana, estiloExtendido) & capaSinFoco) == capaSinFoco) capas.Add(ventana);
            return true;
        }, 0);
        return capas;
    }

    private delegate bool VisitarVentana(nint ventana, nint dato);

    [DllImport("user32.dll")]
    private static extern bool EnumThreadWindows(uint hilo, VisitarVentana visitar, nint dato);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint ventana);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(nint ventana, int indice);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
