using Xunit;

namespace Gineco.Pruebas;

public sealed partial class Ventanas
{
    [Fact]
    public Task LaBandejaVaciaIndicaElSiguientePaso()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Médica ficticia", false);
            using (var sinHistorias = new Historias(archivo, medico))
            {
                sinHistorias.Show();
                Assert.Contains("Nueva historia", SiguientePasoVisible(sinHistorias)!.Text);
            }

            GuardarHistoriaParaMenu(archivo, medico, "Paciente ficticia", 14, false);
            using var ventana = new Historias(archivo, medico);
            ventana.Show();
            Assert.Contains("Admisión", SiguientePasoVisible(ventana)!.Text);
            FiltroDeBandeja(ventana, "Finalizadas").Checked = true;
            Assert.Contains("otro estado", SiguientePasoVisible(ventana)!.Text);
            var buscar = Descendientes(ventana).OfType<TextBox>().Single();
            buscar.Text = "ficticia";
            Assert.Contains("Buscar en todas", SiguientePasoVisible(ventana)!.Text);
            FiltroDeBandeja(ventana, "Todas").Checked = true;
            Assert.Null(SiguientePasoVisible(ventana));
            buscar.Text = "inexistente";
            Assert.Contains("cédula", SiguientePasoVisible(ventana)!.Text);
        });
    }

    [Fact]
    public void LosEstadosTienenContrasteSuficiente()
    {
        if (SystemInformation.HighContrast) return;
        (Color Tinta, Color Fondo)[] pares =
        [
            (Estilo.Atencion, Estilo.FondoAtencion), (Estilo.Atencion, Estilo.Papel), (Estilo.Atencion, Estilo.Fondo),
            (Estilo.Exito, Estilo.FondoExito), (Estilo.Exito, Estilo.Papel), (Estilo.Exito, Estilo.Fondo),
            (Estilo.Peligro, Estilo.FondoPeligro), (Estilo.Principal, Estilo.FondoInsignia),
            (Estilo.Secundario, Estilo.Fondo), (Estilo.EnPrincipal, Estilo.Principal), (Estilo.EnPrincipal, Estilo.Guardar)
        ];
        Assert.All(pares, par => Assert.True(Contraste(par.Tinta, par.Fondo) >= 4.5, $"{par.Tinta} sobre {par.Fondo}"));
    }

    private static Label? SiguientePasoVisible(Form ventana) =>
        Descendientes(ventana).OfType<Label>().SingleOrDefault(rotulo => rotulo.Name == "siguientePaso" && rotulo.Visible);

    private static double Contraste(Color una, Color otra)
    {
        double a = Luminancia(una), b = Luminancia(otra);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminancia(Color color)
    {
        static double Canal(byte valor)
        {
            double v = valor / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Canal(color.R) + 0.7152 * Canal(color.G) + 0.0722 * Canal(color.B);
    }
}
