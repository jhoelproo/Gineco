using Xunit;
using System.Net;
using System.Net.Http.Json;

namespace Gineco.Pruebas;

public sealed class OperacionesClinicas
{
    [Theory]
    [InlineData("María", true)]
    [InlineData("001-000 123", true)]
    [InlineData("AB-7", true)]
    [InlineData("999", false)]
    [InlineData("-", false)]
    public void BuscaPorNombreCedulaONssFlexible(string texto, bool esperado) =>
        Assert.Equal(esperado, FiltroDeHistorias.Coincide("María ficticia", "001000123", "AB 7",
            texto, FiltroDeHistorias.Identificador(texto)));

    [Theory]
    [InlineData(7, -1, 20, true)]
    [InlineData(7, -1, 19, false)]
    [InlineData(7, 0, 8, false)]
    [InlineData(8, 0, 8, true)]
    [InlineData(19, 0, 20, false)]
    [InlineData(20, 0, 19, false)]
    [InlineData(20, 1, 7, true)]
    public void ElTurnoRespetaAmbosCortesYLaMedianoche(int hora, int diaAtencion, int horaAtencion, bool esperado)
    {
        var dia = new DateTime(2026, 12, 3);
        Assert.Equal(esperado, FiltroDeHistorias.Incluye(PeriodoBandeja.Turno,
            dia.AddDays(diaAtencion).AddHours(horaAtencion), dia.AddHours(hora)));
        Assert.True(FiltroDeHistorias.Incluye(PeriodoBandeja.TodasLasFechas, dia.AddYears(-1), dia));
        Assert.True(FiltroDeHistorias.Incluye(PeriodoBandeja.Hoy, dia.AddHours(1), dia.AddHours(hora)));
        Assert.False(FiltroDeHistorias.Incluye(PeriodoBandeja.Hoy, dia.AddMinutes(-1), dia.AddHours(hora)));
    }

    [Fact]
    public void ElServicioCompletaNssRemotosSinRetrocederElListado()
    {
        using var archivo = new Archivo(":memory:");
        var id = Guid.NewGuid();
        var visita = new CambioConsulta(Guid.NewGuid(), id, "Paciente de prueba", "", EstadoConsulta.EnAtencion, 10,
            42, new DateTime(2026, 12, 3));
        Assert.True(archivo.IntegrarCambios([visita], []));
        Assert.Equal(0, archivo.UltimoCambioConNss());
        Assert.False(archivo.IntegrarCambios([visita with { Orden = 5, Nss = "ANTERIOR" }], [], conNss: true));
        Assert.Equal(5, archivo.UltimoCambioConNss());
        Assert.True(archivo.IntegrarCambios([visita with { Nss = "AB 123" }], [], conNss: true));
        Assert.Equal("AB 123", Assert.Single(archivo.Bandeja()).Nss);
        Assert.Equal(10, archivo.UltimoCambioConNss());
        Assert.True(archivo.IntegrarCambios([visita with { Orden = 11, Nss = "", Estado = EstadoConsulta.Finalizada }], [], conNss: true));
        Assert.Empty(Assert.Single(archivo.Bandeja()).Nss);
    }

    [Fact]
    public void LaRecuperacionRespetaElUsuarioLaVersionYElGuardadoDefinitivo()
    {
        using var archivo = new Archivo(":memory:");
        var (admin, medica) = AdministracionDeUsuarios.CrearCuentas(archivo);
        var hora = new DateTimeOffset(2026, 12, 3, 8, 0, 0, TimeSpan.Zero);
        archivo.GuardarBorradorRecuperable(medica, null, "{} antiguo", hora);
        Assert.Null(archivo.RecuperarBorrador(admin, null));
        var actual = medica with { Exequatur = "Med-renombrada" };
        actual = actual.ConExequaturesAnteriores([medica.Exequatur]);
        Assert.Equal(new BorradorRecuperable("{} antiguo", hora), archivo.RecuperarBorrador(actual, null));
        archivo.Guardar(actual, Historia(actual), null, "");
        Assert.Null(archivo.RecuperarBorrador(actual, null));
        var guardada = Assert.Single(archivo.Listar(actual));
        archivo.GuardarBorradorRecuperable(actual, guardada, "versión 0", hora);
        Assert.Null(archivo.RecuperarBorrador(actual, guardada with { Version = 1 }));
        archivo.GuardarBorradorRecuperable(actual, guardada with { Version = 1 }, "versión 1", hora);
        archivo.GuardarBorradorRecuperable(actual, guardada, "otra versión 0", hora);
        Assert.Equal("versión 1", archivo.RecuperarBorrador(actual, guardada with { Version = 1 })?.Contenido);
        archivo.DescartarBorrador(actual, guardada with { Version = 1 });
        Assert.Null(archivo.RecuperarBorrador(actual, guardada with { Version = 1 }));
    }

    [Fact]
    public void DosConexionesCompartenReservaYSoloLaLlavePuedeLiberarla()
    {
        using var carpeta = new CarpetaDePrueba();
        var ruta = Path.Combine(carpeta.Ruta, "base.sqlite3");
        using var uno = new Archivo(ruta);
        using var dos = new Archivo(ruta);
        var titular = new Medico("primero", "Dra. Primero", false);
        var siguiente = new Medico("segundo", "Dra. Segundo", false);
        var inicio = new DateTimeOffset(2026, 12, 3, 8, 0, 0, TimeSpan.Zero);
        Guid llaveUno = Guid.NewGuid(), llaveDos = Guid.NewGuid();
        Assert.True(uno.ReservarEdicion("d:1", llaveUno, titular, inicio).Propia);
        dos.LiberarEdicion("d:1", llaveDos);
        Assert.Equal(new OcupacionDeEdicion(false, titular.Nombre, inicio), dos.ReservarEdicion("d:1", llaveDos, siguiente, inicio.AddMinutes(1)));
        Assert.Equal(inicio, uno.ReservarEdicion("d:1", llaveUno, titular, inicio.AddMinutes(1)).Desde);
        Assert.False(dos.ReservarEdicion("d:1", llaveDos, siguiente, inicio.AddMinutes(3).AddMilliseconds(-1)).Propia);
        Assert.True(dos.ReservarEdicion("d:1", llaveDos, siguiente, inicio.AddMinutes(3)).Propia);
        dos.LiberarEdicion("d:1", llaveDos);
        Assert.True(uno.ReservarEdicion("d:1", llaveUno, titular, inicio.AddMinutes(3)).Propia);
    }

    [Fact]
    public void RespaldoCifradoRestauraYConservaUnaCopiaDeLaBaseReemplazada()
    {
        const string clave = "clave-para-respaldo-qa";
        using var carpeta = new CarpetaDePrueba();
        using var archivo = new Archivo(":memory:");
        var (admin, medica) = AdministracionDeUsuarios.CrearCuentas(archivo);
        archivo.Guardar(medica, Historia(medica), null, "");
        string original = Path.Combine(carpeta.Ruta, "original.ginecorespaldo");
        string previo = Path.Combine(carpeta.Ruta, "previo.ginecorespaldo");
        Assert.Throws<InvalidOperationException>(() => archivo.CrearRespaldo(medica, original, clave));
        archivo.CrearRespaldo(admin, original, clave);
        Assert.DoesNotContain("Paciente ficticia", System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(original)));
        archivo.Guardar(medica, Historia(medica), null, "");
        Assert.Throws<InvalidDataException>(() => archivo.RestaurarRespaldo(admin, original, "clave-distinta-qa", previo));
        Assert.Equal(2, archivo.Listar(medica).Count);
        Assert.False(File.Exists(previo));
        archivo.RestaurarRespaldo(admin, original, clave, previo);
        Assert.Single(archivo.Listar(medica));
        archivo.RestaurarRespaldo(admin, previo, clave, original);
        Assert.Equal(2, archivo.Listar(medica).Count);
    }

    [Fact]
    public void RespaldoRechazaClaveCortaFormatoInvalidoYDatosAlterados()
    {
        byte[] texto = [10, 30, 20];
        const string clave = "clave-para-respaldo-qa";
        Assert.Throws<ArgumentException>(() => RespaldoCifrado.Cifrar(texto, "12345678901"));
        Assert.Throws<InvalidDataException>(() => RespaldoCifrado.Cifrar([], clave));
        Assert.Throws<InvalidDataException>(() => RespaldoCifrado.Descifrar(texto, clave));
        byte[] cifrado = RespaldoCifrado.Cifrar(texto, clave);
        Assert.Equal(texto, RespaldoCifrado.Descifrar(cifrado, clave));
        cifrado[^1] ^= 1;
        Assert.Throws<InvalidDataException>(() => RespaldoCifrado.Descifrar(cifrado, clave));
    }

    [Fact]
    public void RespaldoRechazaReemplazarLaBaseActivaYUnaCopiaDeOtroSistema()
    {
        const string clave = "clave-para-respaldo-qa";
        using var carpeta = new CarpetaDePrueba();
        string activa = Path.Combine(carpeta.Ruta, "activa.sqlite3");
        using var archivo = new Archivo(activa);
        var (admin, _) = AdministracionDeUsuarios.CrearCuentas(archivo);
        Assert.Throws<ArgumentException>(() => archivo.CrearRespaldo(admin, activa, clave));
        string origen = Path.Combine(carpeta.Ruta, "externa.ginecorespaldo");
        string aplicacionAjena = Path.Combine(carpeta.Ruta, "externa.sqlite3");
        using (var otra = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={aplicacionAjena};Pooling=False"))
        {
            otra.Open();
            using var tabla = otra.CreateCommand();
            tabla.CommandText = "CREATE TABLE ajena(id INTEGER)";
            tabla.ExecuteNonQuery();
        }
        File.WriteAllBytes(origen, RespaldoCifrado.Cifrar(File.ReadAllBytes(aplicacionAjena), clave));
        Assert.Throws<ArgumentException>(() => archivo.RestaurarRespaldo(admin, origen, clave, origen));
        var error = Assert.Throws<InvalidDataException>(() => archivo.RestaurarRespaldo(admin, origen, clave, origen + ".previo"));
        Assert.Contains("versión de Gineco", error.Message);
        Assert.NotNull(archivo.Entrar("AD", "admin123"));
    }

    [Fact]
    public void RespaldoRechazaLosArchivosVaciosYLasReferenciasIncompletas()
    {
        const string clave = "clave-para-respaldo-qa";
        using var carpeta = new CarpetaDePrueba();
        using var archivo = new Archivo(":memory:");
        var (admin, _) = AdministracionDeUsuarios.CrearCuentas(archivo);
        string origen = Path.Combine(carpeta.Ruta, "entrada.ginecorespaldo");
        string previo = Path.Combine(carpeta.Ruta, "previo.ginecorespaldo");
        File.WriteAllBytes(origen, []);
        var vacio = Assert.Throws<InvalidDataException>(() => archivo.RestaurarRespaldo(admin, origen, clave, previo));
        Assert.Contains("tamaño", vacio.Message);
        string baseInvalida = Path.Combine(carpeta.Ruta, "referencias.sqlite3");
        using (var copia = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={baseInvalida};Pooling=False"))
        {
            copia.Open();
            using var consulta = copia.CreateCommand();
            consulta.CommandText = """
                PRAGMA foreign_keys=OFF;
                CREATE TABLE categorias(id INTEGER PRIMARY KEY);
                CREATE TABLE entradas(categoria INTEGER REFERENCES categorias(id));
                INSERT INTO entradas VALUES(12);
                """;
            consulta.ExecuteNonQuery();
        }
        File.WriteAllBytes(origen, RespaldoCifrado.Cifrar(File.ReadAllBytes(baseInvalida), clave));
        var referencias = Assert.Throws<InvalidDataException>(() => archivo.RestaurarRespaldo(admin, origen, clave, previo));
        Assert.Contains("referencias incompletas", referencias.Message);
        Assert.False(File.Exists(previo));
        Assert.NotNull(archivo.Entrar("AD", "admin123"));
    }

    [Theory]
    [InlineData(null, 19, (int)EstadoTrabajoImpresion.EnCola)]
    [InlineData(null, 20, (int)EstadoTrabajoImpresion.Aceptado)]
    [InlineData((uint)EstadoColaWindows.Pausado, 25, (int)EstadoTrabajoImpresion.EnCola)]
    [InlineData((uint)EstadoColaWindows.SinPapel, 20, (int)EstadoTrabajoImpresion.Error)]
    [InlineData((uint)EstadoColaWindows.Impreso, 20, (int)EstadoTrabajoImpresion.Completado)]
    [InlineData((uint)(EstadoColaWindows.Error | EstadoColaWindows.Completado), 25, (int)EstadoTrabajoImpresion.Error)]
    public void LaColaSoloConfirmaCuandoWindowsLoInforma(uint? estado, int segundos, int esperado)
    {
        var salida = new DateTimeOffset(2026, 12, 3, 8, 0, 0, TimeSpan.Zero);
        var trabajo = new TrabajoImpresion(1, 0, "Impresora de prueba", "Gineco A", salida, EstadoTrabajoImpresion.EnCola);
        Assert.Equal((EstadoTrabajoImpresion)esperado, ColaDeImpresion.Resolver(trabajo, (EstadoColaWindows?)estado, salida.AddSeconds(segundos)));
    }

    [Fact]
    public void UnaActualizacionTardiaDeLaColaNoMarcaOtroTrabajoNiOtraVersion()
    {
        using var archivo = new Archivo(":memory:");
        var (_, medica) = AdministracionDeUsuarios.CrearCuentas(archivo);
        archivo.Guardar(medica, Historia(medica) with { Finalizada = true }, null, "");
        var historia = Assert.Single(archivo.Listar(medica));
        var trabajo = new TrabajoImpresion(historia.Id, historia.Version, "QA", "Gineco A",
            new(2026, 12, 3, 8, 0, 0, TimeSpan.Zero), EstadoTrabajoImpresion.EnCola);
        archivo.RegistrarImpresion(historia, trabajo);
        Assert.True(archivo.ActualizarTrabajoDeImpresion(trabajo, EstadoTrabajoImpresion.Error));
        var reintento = trabajo with { Documento = "Gineco B" };
        archivo.RegistrarTrabajoDeImpresion(reintento);
        Assert.False(archivo.ActualizarTrabajoDeImpresion(trabajo, EstadoTrabajoImpresion.Completado));
        Assert.Equal(reintento, archivo.TrabajosVigentes()[historia.Id]);
        archivo.Guardar(medica, historia, historia, "Corrección de prueba");
        Assert.Empty(archivo.TrabajosVigentes());
    }

    [Fact]
    public void ElAdaptadorLeeElTrabajoDeUnImpresorVirtualDeWindows()
    {
        Assert.Throws<System.ComponentModel.Win32Exception>(() => ColaDeImpresion.Consultar("Impresora inexistente Gineco QA"));
        using var carpeta = new CarpetaDePrueba();
        using var salida = new System.Drawing.Printing.PrintDocument();
        salida.PrinterSettings.PrinterName = "Microsoft Print to PDF";
        if (!salida.PrinterSettings.IsValid) return;
        salida.PrinterSettings.PrintToFile = true;
        salida.PrinterSettings.PrintFileName = Path.Combine(carpeta.Ruta, "prueba.pdf");
        salida.PrintController = new System.Drawing.Printing.StandardPrintController();
        salida.DocumentName = $"Gineco {Guid.NewGuid():N}";
        Assert.DoesNotContain(salida.DocumentName, ColaDeImpresion.Consultar(salida.PrinterSettings.PrinterName).Keys);
        Dictionary<string, EstadoColaWindows>? trabajos = null;
        salida.PrintPage += (_, pagina) =>
        {
            trabajos = ColaDeImpresion.Consultar(salida.PrinterSettings.PrinterName);
            pagina.HasMorePages = false;
        };
        salida.Print();
        Assert.NotNull(trabajos);
        Assert.Contains(salida.DocumentName, trabajos.Keys);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LaReservaRemotaRespetaLaLlaveYEsCompatibleConElServidorAnterior(bool soportada)
    {
        var desde = new DateTimeOffset(2026, 12, 3, 8, 0, 0, TimeSpan.Zero);
        using var servidor = new OperacionesDeEdicionQa(soportada ? new(false, "Turno A", desde) : null);
        using var cliente = new HttpClient(servidor) { BaseAddress = new Uri("https://localhost/") };
        var enlace = new EnlaceAdmision(cliente);
        Assert.Equal(soportada ? new OcupacionDeEdicion(false, "Turno A", desde) : null,
            await enlace.ReservarEdicion(servidor.Derivacion, servidor.Llave, "Turno B", default));
        await enlace.LiberarEdicion(servidor.Derivacion, servidor.Llave, default);
        Assert.Equal(new[] { "/reservar_edicion_consulta", "/liberar_edicion_consulta" }, servidor.Rutas);
    }

    private sealed class OperacionesDeEdicionQa(OcupacionDeEdicion? respuesta) : HttpMessageHandler
    {
        internal Guid Derivacion { get; } = Guid.NewGuid();
        internal Guid Llave { get; } = Guid.NewGuid();
        internal List<string> Rutas { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage solicitud, CancellationToken token)
        {
            string ruta = solicitud.RequestUri!.AbsolutePath;
            Rutas.Add(ruta);
            using var cuerpo = await solicitud.Content!.ReadFromJsonAsync<System.Text.Json.JsonDocument>(token);
            Assert.Equal(Derivacion, cuerpo!.RootElement.GetProperty("id_derivacion").GetGuid());
            Assert.Equal(Llave, cuerpo.RootElement.GetProperty("llave_edicion").GetGuid());
            if (respuesta is null) return new(HttpStatusCode.NotFound);
            if (ruta == "/liberar_edicion_consulta") return new(HttpStatusCode.NoContent);
            Assert.Equal("Turno B", cuerpo.RootElement.GetProperty("nombre_medico").GetString());
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(respuesta) };
        }
    }

    private static Atencion Historia(Medico medica) =>
        new(0, medica, new(2026, 12, 3), new() { ["nombre"] = "Paciente ficticia" });

    private sealed class CarpetaDePrueba : IDisposable
    {
        private readonly DirectoryInfo carpeta = Directory.CreateTempSubdirectory("Gineco-QA-");
        internal string Ruta => carpeta.FullName;

        public void Dispose()
        {
            foreach (var archivo in carpeta.EnumerateFiles()) archivo.Delete();
            carpeta.Delete();
        }
    }
}

public sealed partial class Ventanas
{
    [Fact]
    public Task ElAdministradorCreaYRestauraUnRespaldoDesdeElFormulario()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (admin, _) = AdministracionDeUsuarios.CrearCuentas(archivo);
            string origen = Path.GetTempFileName();
            string previo = Path.GetTempFileName();
            try
            {
                bool elegir = false;
                bool confirmar = false;
                using var ventana = new VentanaRespaldos(archivo, admin, _ => elegir ? origen : null, () => confirmar ? previo : null);
                ventana.Show();
                var claves = Descendientes(ventana).OfType<TextBox>().ToArray();
                var crear = Descendientes(ventana).OfType<Button>().Single(boton => boton.Text == "Crear respaldo cifrado");
                var restaurar = Descendientes(ventana).OfType<Button>().Single(boton => boton.Text == "Restaurar respaldo");
                claves[0].Text = "clave-de-respaldo-qa";
                crear.PerformClick();
                Assert.Contains(Descendientes(ventana).OfType<Label>(), etiqueta => etiqueta.Text.StartsWith("Las contraseñas"));
                claves[1].Text = claves[0].Text;
                crear.PerformClick();
                restaurar.PerformClick();
                Assert.Equal(0, new FileInfo(origen).Length);
                elegir = true;
                crear.PerformClick();
                Assert.Contains(Descendientes(ventana).OfType<Label>(), etiqueta => etiqueta.Text.StartsWith("Respaldo cifrado guardado"));
                restaurar.PerformClick();
                Assert.Equal(0, new FileInfo(previo).Length);
                confirmar = true;
                claves[0].Text = "contraseña-distinta";
                restaurar.PerformClick();
                Assert.Contains(Descendientes(ventana).OfType<Label>(), etiqueta => etiqueta.Text.Contains("integridad"));
                claves[0].Text = claves[1].Text;
                restaurar.PerformClick();
                Assert.Equal(DialogResult.OK, ventana.DialogResult);
                Assert.True(new FileInfo(previo).Length > 0);
            }
            finally
            {
                File.Delete(origen);
                File.Delete(previo);
            }
        });
    }

    [Fact]
    public Task ElEditorRecuperaLaPresionIncompletaYLosEstudiosSinFinalizarLaHistoria()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (_, medica) = AdministracionDeUsuarios.CrearCuentas(archivo);
            using (var editor = new Editor(archivo, medica, null))
            {
                editor.Show();
                editor.Controls.Find("nombre", true).Single().Text = "Paciente de prueba";
                var presion = (EntradaVital)editor.Controls.Find("ta", true).Single();
                presion.Controls.OfType<TextBox>().First().Text = "120";
                var analisis = (EntradaEstudios)editor.Controls.Find("laboratorios", true).Single();
                Descendientes(analisis).OfType<CheckBox>().Single(casilla => casilla.Text == "Otros análisis").Checked = true;
                EsperarHasta(() => archivo.RecuperarBorrador(medica, null) is not null);
                editor.Close();
            }

            Assert.Empty(archivo.Listar(medica));
            using var recuperado = new Editor(archivo, medica, null);
            recuperado.Show();
            Assert.Equal("PACIENTE DE PRUEBA", recuperado.Controls.Find("nombre", true).Single().Text.ToUpperInvariant());
            var presionRecuperada = (EntradaVital)recuperado.Controls.Find("ta", true).Single();
            Assert.Equal("120", presionRecuperada.Controls.OfType<TextBox>().First().Text);
            Assert.Throws<ArgumentException>(presionRecuperada.Valor);
            var otros = (EntradaEstudios)recuperado.Controls.Find("laboratorios", true).Single();
            Assert.True(otros.FaltaDetalle);
            Assert.Contains(Descendientes(recuperado).OfType<Label>(), etiqueta => etiqueta.Text.StartsWith("Borrador recuperado"));
            presionRecuperada.Controls.OfType<TextBox>().Last().Text = "80";
            Descendientes(recuperado).OfType<Button>().Single(boton => boton.Text == "Guardar borrador").PerformClick();
            Assert.Null(archivo.RecuperarBorrador(medica, null));
            Assert.Equal("120/80", Assert.Single(archivo.Listar(medica)).Valor("ta"));
        });
    }

    [Fact]
    public Task UnBorradorDañadoSeInformaYLaHistoriaSigueAbriendo()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (_, medica) = AdministracionDeUsuarios.CrearCuentas(archivo);
            archivo.GuardarBorradorRecuperable(medica, null, "{", DateTimeOffset.UtcNow);
            using var editor = new Editor(archivo, medica, null);
            editor.Show();
            Assert.Contains(Descendientes(editor).OfType<Label>(), etiqueta => etiqueta.Text == "No se pudo recuperar el borrador.");
            editor.Controls.Find("nombre", true).Single().Text = "Paciente posterior";
            Assert.True(editor.AutoguardarBorrador());
            Assert.Contains("PACIENTE POSTERIOR", archivo.RecuperarBorrador(medica, null)!.Contenido.ToUpperInvariant());
        });
    }

    [Fact]
    public Task LaBandejaEncuentraNssConSeparadoresYPresentaElReintento()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (_, medica) = AdministracionDeUsuarios.CrearCuentas(archivo);
            var ahora = Clinica.HoraHospital();
            archivo.Guardar(medica, new(0, medica, ahora, new() { ["nombre"] = "Paciente ficticia", ["nss"] = "1234567" }, true), null, "");
            var historia = Assert.Single(archivo.Listar(medica));
            archivo.RegistrarTrabajoDeImpresion(new(historia.Id, historia.Version, "QA", "", DateTimeOffset.UtcNow, EstadoTrabajoImpresion.Error));
            using var ventana = new Historias(archivo, medica);
            ventana.Show();
            FiltroDeBandeja(ventana, "Todas").Checked = true;
            var periodo = (ComboBox)ventana.Controls.Find("periodoBandeja", true).Single();
            periodo.SelectedIndex = 1;
            ventana.Controls.Find("buscarPaciente", true).Single().Text = "123-45 67";
            var tabla = Assert.Single(Descendientes(ventana).OfType<DataGridView>());
            var fila = Assert.Single(tabla.Rows.Cast<DataGridViewRow>());
            Assert.Equal("Error de impresión", fila.Cells[4].Value);
            Assert.Contains(Descendientes(ventana).OfType<Button>(), boton => boton.Text == "Reintentar impresión" && boton.Enabled);
            using var icono = new Icon(Clinica.Recurso("icono_salud.ico"));
            using var esperado = icono.ToBitmap();
            using var aplicado = ventana.Icon!.ToBitmap();
            Assert.Equal(esperado.GetPixel(esperado.Width / 2, esperado.Height / 2),
                aplicado.GetPixel(aplicado.Width / 2, aplicado.Height / 2));
        });
    }

    [Fact]
    public Task ElSeguimientoActualizaLaBandejaSiLaColaFallaYDespuesConfirma()
    {
        return EnVentanaAsincrona(async () =>
        {
            using var archivo = new Archivo(":memory:");
            var (_, medica) = AdministracionDeUsuarios.CrearCuentas(archivo);
            archivo.Guardar(medica, new(0, medica, Clinica.HoraHospital(), new() { ["nombre"] = "Paciente ficticia" }, true), null, "");
            var historia = Assert.Single(archivo.Listar(medica));
            const string documento = "Gineco prueba";
            var trabajo = new TrabajoImpresion(historia.Id, historia.Version, "Impresora QA", documento,
                DateTimeOffset.UtcNow, EstadoTrabajoImpresion.EnCola);
            archivo.RegistrarImpresion(historia, trabajo);
            using var ventana = new Historias(archivo, medica);
            ventana.Show();
            FiltroDeBandeja(ventana, "Todas").Checked = true;
            var tabla = Assert.Single(Descendientes(ventana).OfType<DataGridView>());
            Assert.Equal("En cola de impresión", tabla.Rows[0].Cells[4].Value);

            await ventana.ActualizarColaDeImpresion(_ => throw new System.ComponentModel.Win32Exception(5));
            Assert.Equal("En cola de impresión", tabla.Rows[0].Cells[4].Value);
            await VerEstado(null, "En cola de impresión");
            await VerEstado(EstadoColaWindows.SinPapel, "Error de impresión");
            await VerEstado(EstadoColaWindows.Pausado, "En cola de impresión");
            await VerEstado(EstadoColaWindows.Completado, "Impresión confirmada");

            async Task VerEstado(EstadoColaWindows? estado, string texto)
            {
                await ventana.ActualizarColaDeImpresion(impresora =>
                {
                    Assert.Equal(trabajo.Impresora, impresora);
                    return estado is { } flags ? new() { [documento] = flags } : [];
                });
                Assert.Equal(texto, tabla.Rows[0].Cells[4].Value);
            }
        });
    }

    private static Task EnVentanaAsincrona(Func<Task> accion)
    {
        var resultado = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var interfaz = new Thread(() =>
        {
            using var contexto = new ApplicationContext();
            async void Ejecutar(object? sender, EventArgs e)
            {
                Application.Idle -= Ejecutar;
                try
                {
                    await accion();
                    resultado.SetResult();
                }
                catch (Exception error) { resultado.SetException(error); }
                finally { contexto.ExitThread(); }
            }
            Application.Idle += Ejecutar;
            Application.Run(contexto);
        })
        { IsBackground = true };
        interfaz.SetApartmentState(ApartmentState.STA);
        interfaz.Start();
        return resultado.Task.WaitAsync(TimeSpan.FromSeconds(15));
    }

    [Fact]
    public Task SiElEditorPierdeLaReservaConservaElBorradorYBloqueaElGuardadoDefinitivo()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (admin, medica) = AdministracionDeUsuarios.CrearCuentas(archivo);
            const string clave = "h:1";
            archivo.ReservarEdicion(clave, Guid.NewGuid(), admin, DateTimeOffset.UtcNow);
            using var ventana = new Historias(archivo, medica);
            ventana.Show();
            using var editor = new Editor(archivo, medica, null);
            editor.Show();
            editor.Controls.Find("nombre", true).Single().Text = "Historia para recuperar";
            var renovacion = ventana.RenovarReserva(editor, clave, null, Guid.NewGuid());
            EsperarHasta(() => renovacion.IsCompleted);
            renovacion.GetAwaiter().GetResult();
            Descendientes(editor).OfType<Button>().Single(boton => boton.Text == "Guardar borrador").PerformClick();
            Assert.Contains(Descendientes(editor).OfType<Label>(), etiqueta => etiqueta.Text.Contains("tiene abierta esta historia"));
            Assert.Empty(archivo.Listar(medica));
            editor.Close();
            Assert.NotNull(archivo.RecuperarBorrador(medica, null));
        });
    }

    [Fact]
    public Task LaBandejaAvisaUnaOcupacionLocalYRemotaYConservaLaEdicionAnteUnCorte()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (admin, medica) = AdministracionDeUsuarios.CrearCuentas(archivo);
            var visita = Ficticia(12);
            archivo.Recibir([visita]);
            using var servicio = new EstacionQa(visita.Id);
            var avisos = new List<string>();
            using var ventana = new Historias(archivo, medica,
                () => new HttpClient(servicio, false) { BaseAddress = new Uri("https://localhost/") }, avisarEdicion: avisos.Add);
            ventana.Show();
            var abrir = Descendientes(ventana).OfType<Button>().Single(boton => boton.Text == "Abrir historia");
            var local = Guid.NewGuid();
            archivo.ReservarEdicion($"d:{visita.Id}", local, admin, DateTimeOffset.UtcNow);
            abrir.PerformClick();
            EsperarHasta(() => avisos.Count == 1);
            Assert.Contains(admin.Nombre, avisos[0]);
            Assert.Equal(0, servicio.Reservas);
            archivo.LiberarEdicion($"d:{visita.Id}", local);
            servicio.Estado = "ocupada";
            abrir.PerformClick();
            EsperarHasta(() => avisos.Count == 2);
            Assert.Contains("Turno remoto", avisos[1]);
            Assert.Equal(1, servicio.Reservas);
            servicio.Estado = "offline";
            CerrarEditorAlAbrir(abrir);
            Assert.NotNull(Assert.Single(archivo.Bandeja()).Historia);
            Assert.True(servicio.Liberaciones > 0);
        });
    }

    [Fact]
    public Task UnaHistoriaSoloRemotaMuestraSuEstadoYElEditorRevisaLaReservaRenovada()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (_, medica) = AdministracionDeUsuarios.CrearCuentas(archivo);
            var visita = Ficticia(13);
            archivo.IntegrarCambios([new(Guid.NewGuid(), visita.Id, visita.Campos["nombre"], "", EstadoConsulta.EnAtencion,
                1, visita.Visita, visita.Llegada)], []);
            using var servicio = new EstacionQa(visita.Id) { Estado = "libre" };
            var avisos = new List<string>();
            using var ventana = new Historias(archivo, medica,
                () => new HttpClient(servicio, false) { BaseAddress = new Uri("https://localhost/") }, avisarEdicion: avisos.Add);
            ventana.Show();
            FiltroDeBandeja(ventana, "En atención").Checked = true;
            var abrir = Descendientes(ventana).OfType<Button>().Single(boton => boton.Text == "Abrir historia");
            abrir.PerformClick();
            EsperarHasta(() => avisos.Count == 1);
            Assert.Contains("puesto donde se abrió", avisos[0]);
            Assert.Equal(1, servicio.Liberaciones);
            using var editor = new Editor(archivo, medica, null);
            editor.Show();
            var llave = Guid.NewGuid();
            var correcta = ventana.RenovarReserva(editor, "QA", visita.Id, llave);
            EsperarHasta(() => correcta.IsCompleted);
            correcta.GetAwaiter().GetResult();
            servicio.Estado = "offline";
            var sinConexion = ventana.RenovarReserva(editor, "QA", visita.Id, llave);
            EsperarHasta(() => sinConexion.IsCompleted);
            sinConexion.GetAwaiter().GetResult();
            Assert.Contains(Descendientes(editor).OfType<Label>(), l => l.Text.StartsWith("No se pudo verificar"));
            servicio.Estado = "ocupada";
            var ocupada = ventana.RenovarReserva(editor, "QA", visita.Id, llave);
            EsperarHasta(() => ocupada.IsCompleted);
            ocupada.GetAwaiter().GetResult();
            Assert.Contains(Descendientes(editor).OfType<Label>(), l => l.Text.Contains("Turno remoto"));
        });
    }

    private static void CerrarEditorAlAbrir(Button abrir)
    {
        bool visto = false;
        using var reloj = new System.Windows.Forms.Timer { Interval = 25 };
        reloj.Tick += (_, _) =>
        {
            if (Application.OpenForms.OfType<Editor>().FirstOrDefault(f => f.Visible) is { } editor)
            {
                visto = true;
                reloj.Stop();
                editor.Close();
            }
        };
        reloj.Start();
        abrir.PerformClick();
        EsperarHasta(() => visto);
        Application.DoEvents();
    }

    private sealed class EstacionQa(Guid derivacion) : HttpMessageHandler
    {
        internal string Estado = "libre";
        internal int Reservas;
        internal int Liberaciones;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage solicitud, CancellationToken token)
        {
            string ruta = solicitud.RequestUri!.AbsolutePath;
            if (ruta == "/liberar_edicion_consulta")
            {
                Liberaciones++;
                return new(HttpStatusCode.NoContent);
            }
            if (ruta != "/reservar_edicion_consulta") return new(HttpStatusCode.OK) { Content = JsonContent.Create(Array.Empty<object>()) };
            Reservas++;
            using var cuerpo = await solicitud.Content!.ReadFromJsonAsync<System.Text.Json.JsonDocument>(token);
            Assert.Equal(derivacion, cuerpo!.RootElement.GetProperty("id_derivacion").GetGuid());
            if (Estado == "offline") throw new HttpRequestException("Sin conexión de prueba");
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new OcupacionDeEdicion(Estado == "libre", "Turno remoto", DateTimeOffset.UtcNow))
            };
        }
    }

    [Fact]
    public Task DescartarCambiosConfirmaAntesDeEliminarElBorradorRecuperable()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (_, medica) = AdministracionDeUsuarios.CrearCuentas(archivo);
            using var editor = new Editor(archivo, medica, null);
            editor.Show();
            editor.Controls.Find("nombre", true).Single().Text = "Paciente de prueba";
            editor.AutoguardarBorrador();
            var boton = Descendientes(editor).OfType<Button>().Single(control => control.Text == "Descartar cambios");
            Responder(7);
            Assert.NotNull(archivo.RecuperarBorrador(medica, null));
            Assert.True(editor.Visible);
            Responder(6);
            Assert.Null(archivo.RecuperarBorrador(medica, null));

            void Responder(int id)
            {
                using var reloj = new System.Windows.Forms.Timer { Interval = 25 };
                reloj.Tick += (_, _) =>
                {
                    nint dialogo = GetActiveWindow();
                    if (GetDlgItem(dialogo, 6) == 0 || GetDlgItem(dialogo, 7) == 0) return;
                    reloj.Stop();
                    SendMessage(dialogo, CommandMessage, id, 0);
                };
                reloj.Start();
                boton.PerformClick();
            }
        });
    }
}
