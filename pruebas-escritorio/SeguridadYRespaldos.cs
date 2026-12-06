using Xunit;

namespace Gineco.Pruebas;

public sealed class SeguridadYRespaldos
{
    [Theory]
    [InlineData("fc", "82", "Normal")]
    [InlineData("fc", "120", "FueraDeLoHabitual")]
    [InlineData("fc", "900", "Imposible")]
    [InlineData("ta", "120/80", "Normal")]
    [InlineData("ta", "160/100", "FueraDeLoHabitual")]
    [InlineData("ta", "80/120", "Imposible")]
    [InlineData("ta", "400/80", "Imposible")]
    [InlineData("temperatura", "36,8", "Normal")]
    [InlineData("temperatura", "38.5", "FueraDeLoHabitual")]
    [InlineData("temperatura", "400", "Imposible")]
    [InlineData("spo2", "98", "Normal")]
    [InlineData("spo2", "180", "Imposible")]
    [InlineData("fr", "2", "Imposible")]
    [InlineData("pc", "3", "Normal")]
    [InlineData("pc", "30", "Imposible")]
    public void ClasificaLosSignosVitalesPorRango(string clave, string valor, string esperado) =>
        Assert.Equal(Enum.Parse<NivelVital>(esperado), RangosVitales.Revisar(clave, valor).Nivel);

    [Fact]
    public void ElVerificadorSoloAceptaLaContrasenaDeLaSesion()
    {
        var verificador = VerificadorDeClave.Crear("clave-de-la-medica");
        Assert.True(verificador.Comprobar("clave-de-la-medica"));
        Assert.False(verificador.Comprobar("otra-clave"));
        Assert.False(verificador.Comprobar(""));
    }

    [Fact]
    public void ElDetectorReiniciaLaInactividadConElTeclado()
    {
        long ahora = 0;
        var detector = new DetectorDeActividad(() => ahora);
        ahora = 11 * 60 * 1000;
        Assert.True(detector.Inactividad >= TimeSpan.FromMinutes(10));
        var tecla = Message.Create(IntPtr.Zero, 0x0100, IntPtr.Zero, IntPtr.Zero);
        Assert.False(detector.PreFilterMessage(ref tecla));
        Assert.Equal(TimeSpan.Zero, detector.Inactividad);
    }

    [Fact]
    public async Task ElRespaldoAutomaticoSeCreaUnaVezAlDiaYConservaLosRecientes()
    {
        using var archivo = new Archivo(":memory:");
        var (admin, medico) = AdministracionDeUsuarios.CrearCuentas(archivo);
        var carpeta = Directory.CreateTempSubdirectory("Gineco-Auto-");
        try
        {
            Assert.Equal(ResultadoRespaldoAutomatico.SinConfigurar, await archivo.RespaldarAutomaticamente(DateTimeOffset.UtcNow));
            Assert.ThrowsAny<InvalidOperationException>(() => archivo.ConfigurarRespaldoAutomatico(medico, carpeta.FullName, "clave-de-respaldo-qa"));
            Assert.Throws<ArgumentException>(() => archivo.ConfigurarRespaldoAutomatico(admin, carpeta.FullName, "corta"));
            archivo.ConfigurarRespaldoAutomatico(admin, carpeta.FullName, "clave-de-respaldo-qa");

            var inicio = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
            Assert.Equal(ResultadoRespaldoAutomatico.Creado, await archivo.RespaldarAutomaticamente(inicio));
            Assert.Equal(ResultadoRespaldoAutomatico.NoNecesario, await archivo.RespaldarAutomaticamente(inicio.AddHours(5)));
            Assert.Equal(inicio, archivo.LeerRespaldoAutomatico()!.Ultimo);

            var creado = Assert.Single(carpeta.GetFiles(Archivo.PrefijoRespaldoAutomatico + "*"));
            var contenido = RespaldoCifrado.Descifrar(File.ReadAllBytes(creado.FullName), "clave-de-respaldo-qa");
            Assert.Equal("SQLite format 3"u8.ToArray(), contenido[..15]);

            for (int dia = 1; dia <= Archivo.RespaldosAutomaticosConservados + 2; dia++)
                Assert.Equal(ResultadoRespaldoAutomatico.Creado, await archivo.RespaldarAutomaticamente(inicio.AddDays(dia)));
            Assert.Equal(Archivo.RespaldosAutomaticosConservados, carpeta.GetFiles(Archivo.PrefijoRespaldoAutomatico + "*").Length);
        }
        finally { carpeta.Delete(true); }
    }

    [Fact]
    public async Task UnaCarpetaInaccesibleRegistraElFalloDelRespaldo()
    {
        using var archivo = new Archivo(":memory:");
        var (admin, _) = AdministracionDeUsuarios.CrearCuentas(archivo);
        var carpeta = Directory.CreateTempSubdirectory("Gineco-Auto-");
        archivo.ConfigurarRespaldoAutomatico(admin, carpeta.FullName, "clave-de-respaldo-qa");
        carpeta.Delete();
        File.WriteAllText(carpeta.FullName, "ocupa la ruta de la carpeta");
        try
        {
            Assert.Equal(ResultadoRespaldoAutomatico.Fallido, await archivo.RespaldarAutomaticamente(DateTimeOffset.UtcNow));
            Assert.NotNull(archivo.LeerRespaldoAutomatico()!.Error);
        }
        finally { File.Delete(carpeta.FullName); }
    }

    [Fact]
    public void LaProteccionLocalNoCifraLaCarpetaDeRespaldos()
    {
        var carpeta = Directory.CreateTempSubdirectory("Gineco-EFS-");
        try
        {
            string baseClinica = Path.Combine(carpeta.FullName, "historias.sqlite3");
            File.WriteAllText(baseClinica, "base ficticia");
            var estado = ProteccionLocal.Proteger(carpeta.FullName, baseClinica);
            Assert.NotEqual(EstadoProteccion.Desconocido, estado);
            Assert.True(Directory.Exists(Path.Combine(carpeta.FullName, "Respaldos")));
            Assert.False(File.GetAttributes(Path.Combine(carpeta.FullName, "Respaldos")).HasFlag(FileAttributes.Encrypted));
            Assert.Equal(estado == EstadoProteccion.Cifrada, File.GetAttributes(baseClinica).HasFlag(FileAttributes.Encrypted));
        }
        finally
        {
            foreach (var archivo in carpeta.EnumerateFiles("*", SearchOption.AllDirectories)) archivo.Delete();
            carpeta.Delete(true);
        }
    }
}

public sealed partial class Ventanas
{
    [Fact]
    public Task LosSignosImposiblesSeRechazanYLosInusualesSeAdvierten()
    {
        return EnVentana(() =>
        {
            using var frecuencia = new EntradaVital("fc", "Frecuencia cardíaca", "");
            frecuencia.Controls.OfType<TextBox>().Single().Text = "900";
            Assert.Throws<ArgumentException>(() => frecuencia.Valor());
            Assert.StartsWith("⚠", frecuencia.Advertencia);
            frecuencia.Controls.OfType<TextBox>().Single().Text = "120";
            Assert.Equal("120", frecuencia.Valor());
            Assert.Contains("rango habitual", frecuencia.Advertencia);
            Assert.Contains(frecuencia.Controls.OfType<Label>(), etiqueta => etiqueta.Text == "lpm");

            using var anterior = new EntradaVital("fc", "Frecuencia cardíaca", "900");
            Assert.Equal("900", anterior.Valor());

            using var presion = new EntradaVital("ta", "Presión arterial", "");
            var cuadros = presion.Controls.OfType<TextBox>().ToArray();
            cuadros[0].Text = "70";
            cuadros[1].Text = "110";
            var error = Assert.Throws<ArgumentException>(() => presion.Valor());
            Assert.Contains("sistólica debe ser mayor", error.Message);
        });
    }

    [Fact]
    public Task ElBloqueoPideLaContrasenaYLimitaLosIntentos()
    {
        return EnVentana(() =>
        {
            var medico = new Medico("01", "Médica ficticia", false);
            using var bloqueo = new BloqueoDeSesion(medico, clave => clave == "correcta", new Rectangle(0, 0, 800, 600));
            bloqueo.Show();
            var clave = Descendientes(bloqueo).OfType<TextBox>().Single();
            var desbloquear = Descendientes(bloqueo).OfType<Button>().Single(boton => boton.Text == "Desbloquear");
            bloqueo.Close();
            Assert.True(bloqueo.Visible);
            for (int intento = 0; intento < 5; intento++)
            {
                clave.Text = "incorrecta";
                desbloquear.PerformClick();
            }
            Assert.False(desbloquear.Enabled);
            Assert.Contains(Descendientes(bloqueo).OfType<Label>(), etiqueta => etiqueta.Text.StartsWith("Demasiados intentos"));

            using var otro = new BloqueoDeSesion(medico, clave => clave == "correcta", new Rectangle(0, 0, 800, 600));
            otro.Show();
            Descendientes(otro).OfType<TextBox>().Single().Text = "correcta";
            Descendientes(otro).OfType<Button>().Single(boton => boton.Text == "Desbloquear").PerformClick();
            Assert.Equal(ResultadoBloqueo.Desbloqueada, otro.Resultado);
            Assert.Equal(DialogResult.OK, otro.DialogResult);
        });
    }

    [Fact]
    public Task LaBandejaSeBloqueaTrasLaInactividadYSeDesbloqueaConLaClave()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Médica ficticia", false);
            long ahora = 0;
            var detector = new DetectorDeActividad(() => ahora);
            using var bandeja = new Historias(archivo, medico, verificarClave: clave => clave == "correcta",
                limiteInactividad: TimeSpan.FromMinutes(10), detectorActividad: detector);
            bandeja.Show();
            bandeja.RevisarInactividad();
            Assert.False(bandeja.Bloqueada);

            bool vistoBloqueado = false;
            using var desbloqueo = new System.Windows.Forms.Timer { Interval = 50 };
            desbloqueo.Tick += (_, _) =>
            {
                if (Application.OpenForms.OfType<BloqueoDeSesion>().FirstOrDefault() is not { } bloqueo) return;
                desbloqueo.Stop();
                vistoBloqueado = bandeja.Bloqueada;
                Descendientes(bloqueo).OfType<TextBox>().Single().Text = "correcta";
                Descendientes(bloqueo).OfType<Button>().Single(boton => boton.Text == "Desbloquear").PerformClick();
            };
            desbloqueo.Start();
            ahora = 11 * 60 * 1000;
            bandeja.RevisarInactividad();
            Assert.True(vistoBloqueado);
            Assert.False(bandeja.Bloqueada);
            Assert.False(bandeja.CambioDeMedico);
        });
    }

    [Fact]
    public Task LaBandejaAvisaAlAdministradorSiFaltaElRespaldoAutomatico()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (admin, medico) = AdministracionDeUsuarios.CrearCuentas(archivo);
            using (var bandeja = new Historias(archivo, admin))
                Assert.Contains("Respaldo automático sin configurar", bandeja.AvisoSeguridad);
            using (var bandeja = new Historias(archivo, medico))
                Assert.DoesNotContain("Respaldo", bandeja.AvisoSeguridad);
        });
    }

    [Fact]
    public async Task ElAdministradorActivaElRespaldoDiarioDesdeElFormulario()
    {
        var carpeta = Directory.CreateTempSubdirectory("Gineco-Auto-");
        try
        {
            await EnVentana(() =>
            {
                using var archivo = new Archivo(":memory:");
                var (admin, _) = AdministracionDeUsuarios.CrearCuentas(archivo);
                using var ventana = new VentanaRespaldos(archivo, admin, _ => null, () => null, () => carpeta.FullName);
                ventana.Show();
                var claves = Descendientes(ventana).OfType<TextBox>().ToArray();
                claves[0].Text = "clave-de-respaldo-qa";
                claves[1].Text = "clave-de-respaldo-qa";
                Descendientes(ventana).OfType<Button>().Single(boton => boton.Name == "activarRespaldoDiario").PerformClick();
                var estado = Descendientes(ventana).OfType<Label>().Single(etiqueta => etiqueta.Name == "estadoRespaldoAutomatico");
                var limite = DateTime.UtcNow.AddSeconds(10);
                while (!estado.Text.StartsWith("Último respaldo") && DateTime.UtcNow < limite)
                {
                    Application.DoEvents();
                    Thread.Sleep(20);
                }
                Assert.StartsWith("Último respaldo", estado.Text);
                Assert.Single(carpeta.GetFiles(Archivo.PrefijoRespaldoAutomatico + "*"));
            });
        }
        finally { carpeta.Delete(true); }
    }
}
