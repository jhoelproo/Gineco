using System.Diagnostics;
using Xunit;
namespace Gineco.Pruebas;
public sealed partial class Ventanas
{
    [Fact]
    public Task ZZTiempos() => EnVentana(() =>
    {
        var log = new List<string>();
        using var archivo = new Archivo(":memory:");
        for (int instancia = 0; instancia < 3; instancia++) {
        using var editor = new Editor(archivo, new Medico("01", "Médica ficticia", false), null);
        var w = Stopwatch.StartNew(); editor.Show(); Application.DoEvents(); log.Add($"abrir {w.ElapsedMilliseconds}");
        var sec = (ListBox)editor.Controls.Find("secciones", true).Single();
        var cuenta = new Dictionary<string, int>();
        foreach (var c in Descendientes(editor)) { var k = c.GetType().Name + ":" + c.Name + ":" + (c.Text.Length > 18 ? c.Text[..18] : c.Text); c.Layout += (_, _) => cuenta[k] = cuenta.GetValueOrDefault(k) + 1; }
        int n0 = 0; editor.Layout += (_, _) => n0++;
        for (int vuelta = 0; vuelta < 2; vuelta++)
            for (int i = 1; i <= 8; i++)
            {
                cuenta.Clear(); n0 = 0; w.Restart(); sec.SelectedIndex = i % 8; double a = w.Elapsed.TotalMilliseconds; Application.DoEvents(); double b = w.Elapsed.TotalMilliseconds;
                log.Add($"e{instancia} v{vuelta} s{i % 8}: cambio {a:0} pintado {b - a:0} | layouts {cuenta.Values.Sum()} form {n0} | " + string.Join("; ", cuenta.OrderByDescending(p => p.Value).Take(3).Select(p => p.Key + "=" + p.Value)));
            }
        }
        File.WriteAllLines(@"C:\Users\ampar\AppData\Local\Temp\claude\s\596517038999\scratchpad\tiempos.txt", log);
    });
}
