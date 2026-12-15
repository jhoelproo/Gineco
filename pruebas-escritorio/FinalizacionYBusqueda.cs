using Xunit;

namespace Gineco.Pruebas;

public sealed class BusquedaDeAfiliadas
{
    private static Atencion Historia(long id, string nombre, string cedula, int dia, string nss = "") =>
        new(id, new Medico("01", "Médica", false), new DateTime(2026, 12, dia, 10, 0, 0),
            new() { ["nombre"] = nombre, ["cedula"] = cedula, ["nss"] = nss });

    [Fact]
    public void BuscaPorPalabrasSinTildesYAgrupaPorPaciente()
    {
        var historias = new[]
        {
            Historia(1, "MARÍA JOSÉ PÉREZ", "00100000001", 1),
            Historia(2, "MARIA JOSE PEREZ", "00100000001", 5),
            Historia(3, "MARÍA PÉREZ GÓMEZ", "00200000002", 3),
            Historia(4, "ANA PÉREZ", "", 4, "AB 7"),
            Historia(5, "JOSEFINA MARTÍNEZ", "", 2),
        };
        var encontradas = BusquedaPorNombre.Buscar(historias, "maria per");
        Assert.Equal(2, encontradas.Count);
        Assert.Equal("00100000001", encontradas[0].Cedula);
        Assert.Equal(2, encontradas[0].Visitas);
        Assert.Equal(new DateTime(2026, 12, 5, 10, 0, 0), encontradas[0].UltimaVisita);
        Assert.Equal("MARIA JOSE PEREZ", encontradas[0].Nombre);
        Assert.Single(BusquedaPorNombre.Buscar(historias, "jose mart"));
        Assert.Empty(BusquedaPorNombre.Buscar(historias, "ma"));
        Assert.Empty(BusquedaPorNombre.Buscar(historias, "Lucía"));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(5, null)]
    [InlineData(-30, "tiene más de 24 horas")]
    [InlineData(-60 * 30, "tiene más de 24 horas")]
    public void AvisaDeFechasLejanas(int minutos, string? aviso)
    {
        var ahora = new DateTime(2026, 12, 14, 10, 0, 0);
        var fecha = minutos >= 0 ? ahora.AddMinutes(minutos) : ahora.AddMinutes(minutos * 60);
        var resultado = Clinica.RevisarFecha(fecha, null, ahora);
        if (aviso is null) Assert.Null(resultado);
        else Assert.Contains(aviso, resultado);
    }

    [Fact]
    public void RechazaFechasFuturasSalvoQueYaEstuvieranGuardadas()
    {
        var ahora = new DateTime(2026, 12, 14, 10, 0, 0);
        Assert.Throws<ArgumentException>(() => Clinica.RevisarFecha(ahora.AddHours(2), null, ahora));
        Assert.Null(Clinica.RevisarFecha(ahora.AddDays(-10), ahora.AddDays(-10), ahora));
        Assert.Null(Clinica.RevisarFecha(ahora.AddHours(2), ahora.AddHours(2), ahora));
    }
}

public sealed partial class Ventanas
{
    [Fact]
    public Task FinalizarConCamposVaciosPideRevisarYPermiteIrAlCampo()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Médica ficticia", false);
            using var editor = new Editor(archivo, medico, null);
            ExportacionPreparada? revisada = null;
            editor.RevisarFinalizacion = (_, preparada, _) =>
            {
                revisada = preparada;
                return new RespuestaRevision(false, "motivo");
            };
            editor.Show();
            editor.Controls.Find("nombre", true).Single().Text = "Paciente ficticia";
            Descendientes(editor).OfType<Button>().Single(boton => boton.Text == "Finalizar").PerformClick();
            Assert.NotNull(revisada);
            Assert.Contains(revisada!.Revisiones, aviso => aviso.Estado == "sin completar");
            Assert.Empty(archivo.Listar(medico));
            Assert.True(editor.Visible);
            Assert.True(editor.Controls.Find("motivo", true).Single().Focused);

            editor.RevisarFinalizacion = (_, _, _) => new RespuestaRevision(true);
            Descendientes(editor).OfType<Button>().Single(boton => boton.Text == "Finalizar").PerformClick();
            Assert.True(Assert.Single(archivo.Listar(medico)).Finalizada);
        });
    }

    [Fact]
    public Task ElBorradorNoPideRevisionYLaFechaLejanaSePuedeCancelar()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Médica ficticia", false);
            using var editor = new Editor(archivo, medico, null);
            bool revisada = false;
            string? pregunta = null;
            editor.RevisarFinalizacion = (_, _, _) => { revisada = true; return new RespuestaRevision(true); };
            editor.Confirmar = (_, mensaje) => { pregunta = mensaje; return false; };
            editor.Show();
            editor.Controls.Find("nombre", true).Single().Text = "Paciente ficticia";
            var fecha = Descendientes(editor).OfType<DateTimePicker>().Single();
            fecha.Value = fecha.Value.AddDays(-3);
            var guardar = Descendientes(editor).OfType<Button>().Single(boton => boton.Text == "Guardar borrador");
            guardar.PerformClick();
            Assert.Contains("más de 24 horas", pregunta);
            Assert.Empty(archivo.Listar(medico));
            editor.Confirmar = (_, _) => true;
            guardar.PerformClick();
            Assert.False(revisada);
            Assert.Single(archivo.Listar(medico));
        });
    }

    [Fact]
    public Task BuscarAfiliadaSinIdentificadoresUsaElNombreYCompletaLosDatos()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Médica ficticia", false);
            archivo.Guardar(medico, new Atencion(0, medico, new DateTime(2026, 12, 1, 9, 0, 0), new()
            {
                ["nombre"] = "MARÍA JOSÉ PÉREZ",
                ["cedula"] = "00100000001",
                ["telefono"] = "8095550101",
                ["ars"] = "SENASA"
            }), null, "");
            using var editor = new Editor(archivo, medico, null);
            IReadOnlyList<CandidataAfiliada>? ofrecidas = null;
            editor.ElegirAfiliada = (_, candidatas) => { ofrecidas = candidatas; return candidatas[0]; };
            editor.Show();
            editor.Controls.Find("nombre", true).Single().Text = "maria perez";
            Descendientes(editor).OfType<Button>().Single(boton => boton.Text == "Buscar afiliada").PerformClick();
            Assert.Single(ofrecidas!);
            Assert.Equal("MARÍA JOSÉ PÉREZ", editor.Controls.Find("nombre", true).Single().Text);
            Assert.Equal("00100000001", editor.Controls.Find("cedula", true).Single().Text);
            Assert.Equal("SENASA", editor.Controls.Find("ars", true).Single().Text);
            Assert.Contains(Descendientes(editor).OfType<Label>(), etiqueta => etiqueta.Text.StartsWith("Datos de MARÍA JOSÉ PÉREZ completados"));

            using var otro = new Editor(archivo, medico, null);
            otro.ElegirAfiliada = (_, _) => throw new InvalidOperationException("No debía ofrecer pacientes.");
            otro.Show();
            otro.Controls.Find("nombre", true).Single().Text = "Lucía";
            Descendientes(otro).OfType<Button>().Single(boton => boton.Text == "Buscar afiliada").PerformClick();
            Assert.Contains(Descendientes(otro).OfType<Label>(), etiqueta => etiqueta.Text.StartsWith("No se encontraron pacientes con ese nombre"));
        });
    }

    [Fact]
    public Task LaListaDePacientesPermiteElegirUna()
    {
        return EnVentana(() =>
        {
            var historia = new Atencion(1, new Medico("01", "Médica", false), new DateTime(2026, 12, 1), new() { ["nombre"] = "ANA PÉREZ" });
            var candidatas = new[] { new CandidataAfiliada("ANA PÉREZ", "", "", historia.Fecha, [historia]) };
            using var ventana = new SeleccionAfiliada(candidatas);
            ventana.Show();
            Assert.Equal("ANA PÉREZ", ventana.Elegida?.Nombre);
            Assert.Contains(Descendientes(ventana).OfType<Button>(), boton => boton.Text == "Usar esta paciente");
        });
    }
}
