using System.Diagnostics;
using System.Runtime.InteropServices;
using Xunit;
namespace Gineco.Pruebas;
public sealed partial class Ventanas
{
    static readonly string Salida = @"C:\Users\ampar\AppData\Local\Temp\claude\s\596517038999\scratchpad\fotos";
    [DllImport("msimg32.dll")] static extern bool AlphaBlend(nint d, int x, int y, int w, int h, nint o, int ox, int oy, int ow, int oh, int mezcla);
    static void Foto(Form v, string n)
    {
        // Solo ventanas propias de la prueba: nunca se copia la pantalla.
        using var b = new Bitmap(v.Width, v.Height); v.DrawToBitmap(b, new Rectangle(Point.Empty, v.Size));
        foreach (var ed in v.OwnedForms.Where(o => o.Visible)) { using var e = new Bitmap(ed.Width, ed.Height); ed.DrawToBitmap(e, new Rectangle(Point.Empty, ed.Size)); using var ge = Graphics.FromImage(b); ge.DrawImageUnscaled(e, ed.Left - v.Left, ed.Top - v.Top); }
        const System.Reflection.BindingFlags f = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        foreach (var h in CapasDelHilo())
        {
            var c = NativeWindow.FromHandle(h)!; object C(string x) => c.GetType().GetField(x, f)!.GetValue(c)!;
            var p = (Point)C("posicion"); var s = (Size)C("tamano"); var m = C("mezcla");
            int bl = ((byte)m.GetType().GetField("Opacidad", f)!.GetValue(m)! << 16) | (1 << 24);
            using var g = Graphics.FromImage(b); nint d = g.GetHdc();
            AlphaBlend(d, p.X - v.Left, p.Y - v.Top, s.Width, s.Height, (nint)C("memoria"), 0, 0, s.Width, s.Height, bl); g.ReleaseHdc(d);
        }
        b.Save(Path.Combine(Salida, n + ".png"));
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindow(string? c, string t);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")] static extern bool Enviar(nint v, uint m, nint w, nint l);
    [Fact]
    public Task ZZFotogramas() => ConAnimaciones(() =>
    {
        Directory.CreateDirectory(Salida);
        var log = new List<string>();
        using var archivo = new Archivo(":memory:");
        archivo.Alta(null, "A", "Administradora ficticia", "abcdef");
        var medico = Assert.IsType<Medico>(archivo.Entrar("A", "Administradora ficticia", "abcdef"));
        string[] nombres = ["Ana Ficticia Pérez", "Elena Ficticia Martínez", "Luisa Ficticia Gómez", "Marta Ficticia Ruiz", "Rosa Ficticia Díaz"];
        foreach (var n in nombres) GuardarHistoriaParaMenu(archivo, medico, n, 14, false);
        using var bandeja = new Historias(archivo, medico) { TopMost = true };
        bandeja.Show(); FiltroDeBandeja(bandeja, "En atención").Checked = true; Application.DoEvents();
        var lista = Descendientes(bandeja).OfType<DataGridView>().Single();
        lista.CurrentCell = lista.Rows[3].Cells[0]; bandeja.Refresh();
        // blur al eliminar
        var t = new System.Windows.Forms.Timer { Interval = 450 };
        t.Tick += (_, _) => { t.Stop(); Foto(bandeja, "blur-eliminar"); Enviar(FindWindow("#32770", "Eliminar del listado"), 0x0111, 7, 0); };
        t.Start();
        Descendientes(bandeja).OfType<Button>().Single(b => b.Text == "Eliminar del listado").PerformClick();
        EsperarHasta(() => CapasDelHilo().Count == 0);
        // viaje del título
        var sw = new Stopwatch(); int k = 0;
        var t2 = new System.Windows.Forms.Timer { Interval = 15 };
        t2.Tick += (_, _) =>
        {
            if (Application.OpenForms.OfType<Editor>().FirstOrDefault() is not { Visible: true } ed) return;
            if (!sw.IsRunning) sw.Start();
            if (k < 14) { Foto(bandeja, $"viaje-{k++:00}-{sw.ElapsedMilliseconds}"); return; }
            if (CapasDelHilo().Count > 0) return;
            t2.Stop(); ed.Close();
        };
        t2.Start();
        Descendientes(bandeja).OfType<Button>().Single(b => b.Text == "Abrir historia").PerformClick();
        EsperarHasta(() => !t2.Enabled);
        bandeja.Hide();
        // fundido, lupa y tiempos
        using var editor = new Editor(archivo, medico, archivo.Listar(medico).First()) { TopMost = true };
        editor.Show(); Application.DoEvents();
        var sec = (ListBox)editor.Controls.Find("secciones", true).Single();
        var cr = new Stopwatch();
        for (int i = 1; i < 8; i++) { cr.Restart(); sec.SelectedIndex = i; var a = cr.Elapsed.TotalMilliseconds; int c = 0; while (CapasDelHilo().Count > 0) { Application.DoEvents(); c++; } log.Add($"seccion {i}: cambio {a:0.0} ms, fundido total {cr.ElapsedMilliseconds} ms"); }
        Animacion.Forzada = false;
        for (int i = 6; i >= 0; i--) { cr.Restart(); sec.SelectedIndex = i; log.Add($"sin efectos {i}: {cr.Elapsed.TotalMilliseconds:0.0} ms"); Application.DoEvents(); }
        Animacion.Forzada = true;
        sec.SelectedIndex = 3; cr.Restart(); int f = 0;
        while (CapasDelHilo().Count > 0) { Application.DoEvents(); if (f < 6 && cr.ElapsedMilliseconds > f * 35) Foto(editor, $"fundido-{f++}-{cr.ElapsedMilliseconds}"); }
        cr.Restart(); var foco = new Enfoque(editor); log.Add($"enfoque preparar {cr.Elapsed.TotalMilliseconds:0.0} ms"); foco.Dispose();
        EsperarHasta(() => CapasDelHilo().Count == 0);
        SendMessage(sec.Handle, 0x0200, 0, Coordenadas(new Point(120, 34 * 5 + 17)));
        cr.Restart(); while (cr.ElapsedMilliseconds < 125) Application.DoEvents();
        Foto(editor, "lupa");
        File.WriteAllLines(Path.Combine(Salida, "tiempos.txt"), log);
    });
}
