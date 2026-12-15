using MigraDoc.DocumentObjectModel.IO;
using Xunit;

namespace Gineco.Pruebas;

public sealed class ObstetriciaYAlertas
{
    private static readonly DateTime Atencion = new(2026, 12, 14, 10, 0, 0);

    [Fact]
    public void CalculaLaEdadGestacionalYLaFechaProbableDeParto()
    {
        var fum = Obstetricia.LeerFum("01/05/2026", Atencion)!.Value;
        var edad = Obstetricia.Calcular(fum, Atencion);
        Assert.Equal((32, 3), (edad.Semanas, edad.Dias));
        Assert.Equal(new DateTime(2027, 2, 5), edad.ProbableParto);
        Assert.Equal("Edad gestacional por FUM: 32 semanas y 3 días · FPP 05/02/2027",
            Obstetricia.Resumen("1-5-2026", Atencion, embarazada: true));
        Assert.Equal("Amenorrea de 32 semanas y 3 días desde la FUM", Obstetricia.Resumen("01.05.2026", Atencion, embarazada: false));
        Assert.Null(Obstetricia.Resumen("no recuerda", Atencion, embarazada: true));
        Assert.Contains("42 semanas", Obstetricia.AvisoEdadGestacional("01/01/2026", Atencion, embarazada: true));
        Assert.Null(Obstetricia.AvisoEdadGestacional("01/01/2026", Atencion, embarazada: false));
    }

    [Theory]
    [InlineData("32/13/2026", "dd/mm/aaaa")]
    [InlineData("15/12/2026", "posterior")]
    [InlineData("01/01/2024", "más de dos años")]
    public void RechazaFumInvalidas(string fum, string mensaje) =>
        Assert.Contains(mensaje, Assert.Throws<ArgumentException>(() => Obstetricia.LeerFum(fum, Atencion)).Message);

    [Fact]
    public void ValidaLaFormulaObstetrica()
    {
        var datos = new Dictionary<string, string> { ["gestas"] = "3", ["partos"] = "1", ["cesareas"] = "1" };
        Obstetricia.ValidarFormula(datos);
        Assert.Equal("G3 P1 C1 A0", Obstetricia.Formula(datos));
        datos["abortos"] = "2";
        Assert.Contains("superar", Assert.Throws<ArgumentException>(() => Obstetricia.ValidarFormula(datos)).Message);
        datos["abortos"] = "uno";
        Assert.Contains("Abortos", Assert.Throws<ArgumentException>(() => Obstetricia.ValidarFormula(datos)).Message);
        Assert.Equal("", Obstetricia.Formula(new Dictionary<string, string>()));
    }

    [Theory]
    [InlineData("150/95", "", "", "", true, "TA elevada (≥140/90) en embarazada")]
    [InlineData("165/100", "", "", "", true, "rango severo")]
    [InlineData("100/60", "", "110", "", false, "Índice de choque 1.10")]
    [InlineData("120/80", "38.5", "110", "", false, "Fiebre con taquicardia")]
    [InlineData("120/80", "", "", "93", false, "menor de 95 %")]
    [InlineData("85/50", "", "70", "", false, "Hipotensión")]
    public void AvisaDeSignosVitalesDeRiesgo(string ta, string temperatura, string fc, string spo2, bool embarazada, string mensaje)
    {
        var datos = new Dictionary<string, string> { ["ta"] = ta, ["temperatura"] = temperatura, ["fc"] = fc, ["spo2"] = spo2 };
        Assert.Contains(AlertasClinicas.Evaluar(datos, embarazada), alerta => alerta.Mensaje.Contains(mensaje));
    }

    [Fact]
    public void NoAvisaConSignosNormalesNiPorTaLeveFueraDelEmbarazo()
    {
        Assert.Empty(AlertasClinicas.Evaluar(new Dictionary<string, string>
        { ["ta"] = "118/76", ["temperatura"] = "36.8", ["fc"] = "82", ["fr"] = "16", ["spo2"] = "98" }, embarazada: true));
        Assert.Empty(AlertasClinicas.Evaluar(new Dictionary<string, string> { ["ta"] = "145/92" }, embarazada: false));
        Assert.Empty(AlertasClinicas.Evaluar(new Dictionary<string, string> { ["ta"] = "PENDIENTE" }, embarazada: true));
    }

    [Fact]
    public void LaRevisionMuestraAlertasYPideIndicacionesSoloAlAlta()
    {
        var medico = new Medico("01", "Médica", false);
        var campos = new Dictionary<string, string> { ["ta"] = "150/95", ["estatus"] = "Admitida", ["previas"] = "Sí" };
        var historia = new Atencion(1, medico, Atencion, campos) { Perfil = new("embarazada", 1, []) };
        var revisiones = Perfiles.Revisiones(historia);
        Assert.Equal("Alertas clínicas orientativas", revisiones[0].Seccion);
        Assert.Equal("ta", revisiones[0].Campos.Single().Key);
        Assert.DoesNotContain(revisiones.SelectMany(r => r.Campos), campo => campo.Key == "indicaciones");
        Assert.Contains(revisiones.SelectMany(r => r.Campos), campo => campo.Key == "lugar");
        campos["estatus"] = "Alta";
        campos["previas"] = "No";
        revisiones = Perfiles.Revisiones(historia with { Campos = campos });
        Assert.Contains(revisiones.SelectMany(r => r.Campos), campo => campo.Key == "indicaciones");
        Assert.DoesNotContain(revisiones.SelectMany(r => r.Campos), campo => campo.Key == "lugar");
    }

    [Fact]
    public void ElPdfIncluyeLosDatosObstetricosYLaHojaDeIndicaciones()
    {
        var medico = new Medico("01", "Dra. Ficticia", false);
        var campos = new Dictionary<string, string>
        {
            ["nombre"] = "Paciente ficticia",
            ["fum"] = "01/05/2026",
            ["gestas"] = "2",
            ["partos"] = "1",
            ["grupo_rh"] = "O+",
            ["diagnosticos"] = "Amenaza de parto pretérmino",
            ["indicaciones"] = "Reposo relativo"
        };
        var historia = new Atencion(1, medico, Atencion, campos, true) { Perfil = new("embarazada", 1, []) };
        string documento = DdlWriter.WriteToString(Informe.CrearDocumento(historia));
        Assert.Contains("32 SEMANAS Y 3 DÍAS", documento);
        Assert.Contains("G2 P1 C0 A0", documento);
        Assert.Contains("REPOSO RELATIVO", documento);
        string hoja = DdlWriter.WriteToString(Informe.CrearIndicaciones(historia));
        Assert.Contains("INDICACIONES PARA LA PACIENTE", hoja);
        Assert.Contains("El bebé se mueve menos de lo habitual.", hoja);
        Assert.Contains("REPOSO RELATIVO", hoja);
        string general = DdlWriter.WriteToString(Informe.CrearIndicaciones(historia with { Perfil = null }));
        Assert.DoesNotContain("El bebé se mueve", general);
        Assert.Contains("Fiebre de 38 °C o más.", general);
    }
}

public sealed class AnalisisAnonimo
{
    private static Atencion Historia(long id, string nombre, string cedula, string motivo, string diagnosticos, string edad = "25") =>
        new(id, new Medico("01", "Médica", false), new DateTime(2026, 11, (int)id % 28 + 1, 9, 0, 0), new()
        {
            ["nombre"] = nombre,
            ["cedula"] = cedula,
            ["telefono"] = "8095550101",
            ["edad"] = edad,
            ["motivo"] = motivo,
            ["diagnosticos"] = diagnosticos,
            ["ta"] = "150/95"
        }, true);

    [Fact]
    public void SoloMuestraTextosDeTresPacientesYOcultaIdentificadores()
    {
        var historias = new List<Atencion>
        {
            Historia(1, "ANA PÉREZ", "00100000001", "Embarazo de 30 semanas. Dolor pélvico. Llamar al 809-555-0101", "Amenaza de parto pretérmino"),
            Historia(2, "LUZ GÓMEZ", "00100000002", "Embarazo de 28 semanas. Dolor pélvico", "Amenaza de parto pretérmino"),
            Historia(3, "EVA DÍAZ", "00100000003", "Gestación de 25 SG. Dolor pélvico", "Amenaza de parto pretérmino"),
            Historia(4, "ANA PÉREZ", "00100000001", "Sangrado escaso, texto único de una paciente", "Vaginosis", "40"),
            Historia(5, "ROSA LIMA", "00100000005", "Flujo vaginal", "Vaginosis"),
        };
        string informe = AnalisisHistorias.Generar(historias, new DateTime(2026, 12, 14));
        Assert.Contains("Historias: 5", informe);
        Assert.Contains("Pacientes distintas: 4", informe);
        Assert.Contains("| DOLOR PELVICO | 3 | 3 |", informe);
        Assert.Contains("| AMENAZA DE PARTO PRETERMINO | 3 | 3 |", informe);
        Assert.DoesNotContain("VAGINOSIS", informe);
        Assert.DoesNotContain("TEXTO UNICO", informe);
        foreach (string dato in new[] { "PÉREZ", "PEREZ", "GOMEZ", "00100000001", "8095550101", "555" })
            Assert.DoesNotContain(dato, informe, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Embarazadas por perfil o por el texto escrito: 3", informe);
        Assert.Contains("TA elevada (≥140/90) en embarazada", informe);
    }

    [Fact]
    public void InformeSinHistorias() =>
        Assert.Contains("No hay historias", AnalisisHistorias.Generar([], new DateTime(2026, 12, 14)));
}

public sealed partial class Ventanas
{
    [Fact]
    public Task ElEditorCalculaLaEdadGestacionalYMuestraAlertas()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Médica ficticia", false);
            using var editor = new Editor(archivo, medico, null);
            editor.Show();
            editor.Controls.Find("nombre", true).Single().Text = "Paciente ficticia";
            var fecha = Descendientes(editor).OfType<DateTimePicker>().Single();
            var fum = fecha.Value.Date.AddDays(-70).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
            editor.Controls.Find("fum", true).Single().Text = fum;
            var resumen = Assert.IsType<Label>(editor.Controls.Find("resumenFum", true).Single());
            Assert.StartsWith("Amenorrea de 10 semanas", resumen.Text);

            Assert.IsType<ComboBox>(editor.Controls.Find("perfilHistoria", true).Single()).SelectedIndex = 0;
            Descendientes(editor).OfType<Button>().Single(b => b.Text == "Aplicar perfil").PerformClick();
            Assert.StartsWith("Edad gestacional por FUM: 10 semanas", resumen.Text);

            var ta = Assert.IsType<EntradaVital>(editor.Controls.Find("ta", true).Single());
            var cajas = Descendientes(ta).OfType<TextBox>().ToArray();
            cajas[0].Text = "150";
            cajas[1].Text = "95";
            editor.EnfocarCampo("ta");
            var alertas = editor.Controls.Find("alertasClinicas", true).Single();
            Assert.True(alertas.Visible);
            Assert.Contains(Descendientes(alertas).OfType<Label>(), l => l.Text.Contains("TA elevada"));

            editor.Controls.Find("gestas", true).Single().Text = "1";
            editor.Controls.Find("partos", true).Single().Text = "2";
            Descendientes(editor).OfType<Button>().Single(b => b.Text == "Guardar borrador").PerformClick();
            Assert.Empty(archivo.Listar(medico));
            Assert.Contains(Descendientes(editor).OfType<Label>(), l => l.Text.Contains("no pueden superar el número de gestas"));

            editor.Controls.Find("partos", true).Single().Text = "0";
            Descendientes(editor).OfType<Button>().Single(b => b.Text == "Guardar borrador").PerformClick();
            var guardada = Assert.Single(archivo.Listar(medico));
            Assert.Equal(fum, guardada.Valor("fum"));
            Assert.Equal("G1 P0 C0 A0", Obstetricia.Formula(guardada.Campos));
        });
    }

    [Fact]
    public Task LaConfiguracionGeneraElInformeAnonimo()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (admin, _) = AdministracionDeUsuarios.CrearCuentas(archivo);
            string ruta = Path.Combine(Path.GetTempPath(), $"gineco-analisis-{Guid.NewGuid():N}.md");
            var anterior = Configuracion.ElegirDestinoAnalisis;
            Configuracion.ElegirDestinoAnalisis = _ => ruta;
            try
            {
                using var configuracion = new Configuracion(archivo, admin);
                configuracion.Show();
                Descendientes(configuracion).OfType<Button>().Single(b => b.Text == "Analizar historias…").PerformClick();
                Assert.Contains("Análisis anónimo de historias clínicas", File.ReadAllText(ruta));
            }
            finally
            {
                Configuracion.ElegirDestinoAnalisis = anterior;
                File.Delete(ruta);
            }
        });
    }
}
