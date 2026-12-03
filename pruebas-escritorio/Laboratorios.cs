using Gineco;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.IO;
using MigraDoc.DocumentObjectModel.Tables;
using Xunit;

namespace Gineco.Pruebas;

public sealed class Laboratorios
{
    [Theory]
    [InlineData("", "", "")]
    [InlineData("Hemograma, perfil renal", "", "Hemograma, perfil renal")]
    [InlineData(" hEmOgRaMa\r\nExamen de orina\r\nHemograma\r\nPerfil renal\r\n\r\nCoagulación", "Hemograma\nExamen de orina", "Perfil renal\n\nCoagulación")]
    public void RestauraSeleccionesYConservaTextoLibre(string guardado, string habituales, string otros)
    {
        var analisis = CatalogoEstudios.Laboratorio.Leer(guardado);
        Assert.Equal(habituales, string.Join("\n", analisis.Habituales));
        Assert.Equal(otros, analisis.Otros);
        Assert.Equal(analisis.Guardar(), CatalogoEstudios.Laboratorio.Leer(analisis.Guardar()).Guardar());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InformeOmiteEstadoDeHistoriaYConservaEstatusClinico(bool finalizada)
    {
        var atencion = new Atencion(1, new Medico("01", "Médica ficticia", false), new DateTime(2026, 11, 15, 12, 20, 0),
            new() { ["pruebas"] = "Hemograma\nPerfil renal", ["estatus"] = "Admitida" }, finalizada);
        string documento = DdlWriter.WriteToString(Informe.CrearDocumento(atencion));
        Assert.Contains("15/11/2026 12:20 PM", documento);
        Assert.Contains(finalizada ? "Finalizada" : "Borrador", atencion.ToString());
        Assert.DoesNotContain("BORRADOR", documento);
        Assert.DoesNotContain("FINALIZADA", documento);
        Assert.Contains("HEMOGRAMA", documento);
        Assert.Contains("PERFIL RENAL", documento);
        Assert.Contains("ADMITIDA", documento);
    }

    [Theory]
    [InlineData(0, 0, "12:00 AM")]
    [InlineData(11, 59, "11:59 AM")]
    [InlineData(12, 0, "12:00 PM")]
    [InlineData(13, 5, "01:05 PM")]
    [InlineData(23, 59, "11:59 PM")]
    public void ElPdfPresentaLaHoraDeDoceHorasEnUnTamanoMayor(int hora, int minuto, string esperado)
    {
        var atencion = new Atencion(1, new Medico("01", "Médica ficticia", false), new DateTime(2026, 11, 15, hora, minuto, 0), []);
        var fecha = Assert.Single(TextosDelInforme(atencion), texto => Contenido(texto) == $"ATENCIÓN  15/11/2026 {esperado}");
        Assert.True(fecha.Bold);
        Assert.True(fecha.Size.Point >= 12);
        Assert.Contains(esperado, atencion.ToString());
    }

    [Fact]
    public void ElPdfResaltaLosValoresSolicitadosDeLaPaciente()
    {
        var atencion = new Atencion(1, new Medico("01", "Médica ficticia", false), new DateTime(2026, 11, 15), new()
        {
            ["nombre"] = "Paciente ficticia",
            ["nss"] = "001234567890",
            ["telefono"] = "8095550123",
            ["ars"] = "ARS ficticia",
            ["direccion"] = "Domicilio ficticio"
        });
        string[] negritas = TextosDelInforme(atencion).Where(texto => texto.Bold).Select(Contenido).ToArray();
        Assert.Contains("PACIENTE FICTICIA", negritas);
        Assert.Contains("001234567890", negritas);
        Assert.Contains("8095550123", negritas);
        Assert.Contains("ARS FICTICIA", negritas);
        Assert.DoesNotContain("DOMICILIO FICTICIO", negritas);
        Assert.DoesNotContain("SIN REGISTRAR", negritas);
    }

    [Fact]
    public void ElPdfConservaElOrigenYOcultaLasObservacionesGuardadas()
    {
        const string observacion = "Observación ficticia de una historia anterior";
        var atencion = new Atencion(1, new Medico("01", "Médica ficticia", false), new DateTime(2026, 11, 15),
            new() { ["origen"] = "Maternidad", ["observaciones_origen"] = observacion });

        string documento = DdlWriter.WriteToString(Informe.CrearDocumento(atencion));

        Assert.Contains("MATERNIDAD", documento);
        Assert.DoesNotContain("OBSERVACIONES DEL ORIGEN", documento);
        Assert.DoesNotContain(observacion, documento);
        Assert.Equal(observacion, atencion.Valor("observaciones_origen"));
    }

    [Fact]
    public void ElPdfResaltaElNombreYExequaturDelMedico()
    {
        var medico = new Medico("EX-02451", "Dra. de demostración", false);
        var atencion = new Atencion(1, medico, new DateTime(2026, 11, 15), []);

        string[] negritas = TextosDelInforme(atencion).Where(texto => texto.Bold).Select(Contenido).ToArray();

        Assert.Contains(medico.Nombre.ToUpperInvariant(), negritas);
        Assert.Contains(medico.Exequatur, negritas);
    }

    private static IEnumerable<FormattedText> TextosDelInforme(Atencion atencion)
    {
        var elementos = Informe.CrearDocumento(atencion).Sections[0].Elements;
        var celdas = elementos.OfType<Table>().SelectMany(tabla => tabla.Rows.OfType<Row>())
            .SelectMany(fila => fila.Cells.OfType<Cell>())
            .SelectMany(celda => celda.Elements.OfType<Paragraph>());
        return elementos.OfType<Paragraph>().Concat(celdas)
            .SelectMany(parrafo => parrafo.Elements.OfType<FormattedText>());
    }

    private static string Contenido(FormattedText texto) =>
        string.Concat(texto.Elements.OfType<Text>().Select(fragmento => fragmento.Content));

    [Theory]
    [InlineData("Hemograma\r\n\r\n Examen de orina \nPerfil renal", "Hemograma, Examen de orina, Perfil renal")]
    [InlineData("Hemograma, perfil renal", "Hemograma, perfil renal")]
    [InlineData("Hemograma", "Hemograma")]
    public void ElPdfResaltaLosAnalisisEnUnaListaConComas(string pruebas, string esperado)
    {
        var atencion = new Atencion(1, new Medico("01", "Médica ficticia", false), new DateTime(2026, 11, 15),
            new() { ["pruebas"] = pruebas });
        var parrafos = Informe.CrearDocumento(atencion).Sections[0].Elements.Cast<DocumentObject>().OfType<Paragraph>();
        var analisis = Assert.Single(parrafos.SelectMany(parrafo => parrafo.Elements.Cast<DocumentObject>())
            .OfType<FormattedText>(), texto =>
                string.Concat(texto.Elements.Cast<DocumentObject>().OfType<Text>().Select(fragmento => fragmento.Content)) == esperado.ToUpperInvariant());
        Assert.True(analisis.Bold);
    }

    [Fact]
    public void LosDiagnosticosYLasSonografiasResaltanTodasLasLineasRegistradas()
    {
        var atencion = new Atencion(1, new Medico("01", "Médica ficticia", false), new DateTime(2026, 11, 15),
            new()
            {
                ["diagnosticos"] = "Diagnóstico A\r\n\r\nDiagnóstico B",
                ["sonografias"] = "Sonografía A\nSonografía B",
                ["hallazgos"] = "Hallazgo de referencia"
            });
        var parrafos = Informe.CrearDocumento(atencion).Sections[0].Elements.OfType<Paragraph>().ToArray();
        var resaltados = parrafos.SelectMany(parrafo => parrafo.Elements.OfType<FormattedText>())
            .Where(texto => texto.Bold).SelectMany(texto => texto.Elements.OfType<Text>()).Select(texto => texto.Content).ToArray();
        Assert.Contains("DIAGNÓSTICO A", resaltados);
        Assert.Contains("DIAGNÓSTICO B", resaltados);
        Assert.Contains("SONOGRAFÍA A", resaltados);
        Assert.Contains("SONOGRAFÍA B", resaltados);
        Assert.DoesNotContain("HALLAZGO DE REFERENCIA", resaltados);
        Assert.DoesNotContain("SIN REGISTRAR", resaltados);
        Assert.DoesNotContain("DIAGNÓSTICOS (UNO POR LÍNEA): ", resaltados);
    }

    [Fact]
    public void ElPdfAgrupaLasSonografiasSeleccionadasYConservaLasLineasDelDetalle()
    {
        var atencion = new Atencion(1, new Medico("01", "Médica ficticia", false), new DateTime(2026, 11, 15), new()
        {
            ["sonografias"] = "Sonografía obstétrica\nSonografía abdominal\nSonografía de pelvis\nNota clínica ficticia"
        });

        var textos = TextosDelInforme(atencion).Where(texto => texto.Bold).Select(Contenido);
        Assert.Contains("SONOGRAFÍA OBSTÉTRICA, SONOGRAFÍA ABDOMINAL, SONOGRAFÍA DE PELVIS", textos);
        Assert.Contains("NOTA CLÍNICA FICTICIA", textos);
    }
}
