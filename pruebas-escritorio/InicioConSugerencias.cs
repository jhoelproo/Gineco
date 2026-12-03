using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Gineco.Pruebas;

public sealed class DirectorioDeAcceso
{
    [Theory]
    [InlineData("mar", true)]
    [InlineData("MARIA PER", true)]
    [InlineData("peRez", true)]
    [InlineData("turno.", true)]
    [InlineData("erez", false)]
    [InlineData("mat-123", false)]
    public void ElPuestoEncuentraNombresApellidosYUsuariosSinExigirAcentos(string texto, bool esperado)
    {
        var cuenta = new SugerenciaCuenta("turno.noche", "María Pérez");
        Assert.Equal(esperado, cuenta.Coincide(texto));
    }

    [Fact]
    public void TrasReabrirSeConservaElNombreRecienteYSeRetiraElAliasSustituido()
    {
        string ruta = Path.GetTempFileName();
        try
        {
            using (var archivo = new Archivo(ruta))
            {
                archivo.RecordarCuentaCompartida(new("turno", "Médica de turno", false));
                archivo.RecordarCuentaCompartida(new("guardia", "Médica de guardia", false));
            }
            using (var archivo = new Archivo(ruta))
            {
                Assert.Contains(new SugerenciaCuenta("turno", "Médica de turno"), archivo.SugerenciasLocales());
                archivo.RecordarCuentaCompartida(new Medico("turno.noche", "Médica de noche", false)
                    .ConExequaturesAnteriores(["turno"]));
                var recientes = archivo.SugerenciasLocales();
                Assert.Contains(new SugerenciaCuenta("turno.noche", "Médica de noche"), recientes);
                Assert.Contains(new SugerenciaCuenta("guardia", "Médica de guardia"), recientes);
                Assert.DoesNotContain(recientes, cuenta => cuenta.Usuario == "turno");
            }
        }
        finally
        {
            File.Delete(ruta);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("credencial\r\nX-Otro: valor")]
    public async Task UnaEstacionSinCredencialNoConsultaElDirectorio(string? token)
    {
        using var servicio = new ServicioDirectorio();
        using var cuentas = CrearCuentas(servicio, token);
        Assert.False(cuentas.PuedeSugerir);
        Assert.Empty(await cuentas.Sugerir("pér", default));
        Assert.Empty(servicio.Solicitudes);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task SoloLaConsultaDeSugerenciasEnviaLaCredencialDeEstacion(HttpStatusCode estado)
    {
        using var servicio = new ServicioDirectorio { Estado = estado };
        using var cuentas = CrearCuentas(servicio, "credencial-qa");
        Assert.True(cuentas.PuedeSugerir);
        if (estado == HttpStatusCode.OK)
        {
            var sugerencia = Assert.Single(await cuentas.Sugerir("pér", default));
            Assert.Equal(new SugerenciaCuenta("turno.noche", "María Pérez"), sugerencia);
        }
        else
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => cuentas.Sugerir("pér", default));
        }
        Assert.Null(await cuentas.Entrar("turno.noche", "ficticia", default));
        Assert.Equal(new[] { ("sugerir", "credencial-qa"), ("entrar", (string?)null) }, servicio.Solicitudes);
    }

    private static CuentasCompartidas CrearCuentas(HttpMessageHandler servicio, string? token)
    {
        var cliente = new HttpClient(servicio, false) { BaseAddress = new Uri("https://localhost/functions/v1/") };
        return new(cliente, token);
    }

    [Fact]
    public async Task ElDirectorioDetectaUnaRespuestaIncompleta()
    {
        using var servicio = new ServicioDirectorio { Incompleto = true };
        using var cuentas = CrearCuentas(servicio, "credencial-qa");
        await Assert.ThrowsAsync<InvalidDataException>(() => cuentas.Sugerir("pér", default));
    }

    private sealed class ServicioDirectorio : HttpMessageHandler
    {
        internal HttpStatusCode Estado { get; init; } = HttpStatusCode.OK;
        internal bool Incompleto { get; init; }
        internal List<(string Accion, string? Credencial)> Solicitudes { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage solicitud, CancellationToken cancelacion)
        {
            Assert.Equal("/functions/v1/cuentas-gineco", solicitud.RequestUri!.AbsolutePath);
            using var cuerpo = await solicitud.Content!.ReadFromJsonAsync<JsonDocument>(cancelacion);
            var datos = cuerpo!.RootElement;
            string accion = datos.GetProperty("accion").GetString()!;
            string? credencial = solicitud.Headers.TryGetValues("x-gineco-estacion", out var valores)
                ? Assert.Single(valores) : null;
            Solicitudes.Add((accion, credencial));
            if (accion == "entrar") return new(HttpStatusCode.Unauthorized);
            Assert.Equal("pér", datos.GetProperty("prefijo").GetString());
            if (Incompleto) return new(Estado) { Content = JsonContent.Create(new { }) };
            return new(Estado)
            {
                Content = JsonContent.Create(new { usuarios = new[] { new { usuario = "turno.noche", nombre = "María Pérez" } } })
            };
        }
    }
}

public sealed partial class Ventanas
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task LasActualizacionesSeAbrenSinIniciarSesion(bool instalar)
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            using var servicio = new ServicioInicio("usuario.prueba");
            using var cuentas = CuentasEntrePuestos.Crear(servicio);
            var actualizaciones = new ActualizacionesDePrueba();
            using var inicio = new AccesoCompartido(cuentas, archivo, actualizaciones: actualizaciones);
            inicio.Show();

            bool dialogoMostrado = false;
            using var decidir = new System.Windows.Forms.Timer { Interval = 10 };
            decidir.Tick += (_, _) =>
            {
                if (Application.OpenForms.OfType<VentanaActualizaciones>().FirstOrDefault() is not { } dialogo) return;
                var botones = Descendientes(dialogo).OfType<Button>().ToList();
                if (!dialogoMostrado)
                {
                    dialogoMostrado = true;
                    botones.Single(boton => boton.Text == "Buscar ahora").PerformClick();
                }

                string accion = instalar ? "Instalar y reiniciar" : "Cerrar";
                var ejecutar = botones.Single(boton => boton.Text == accion);
                if (!ejecutar.Enabled) return;
                decidir.Stop();
                ejecutar.PerformClick();
            };

            decidir.Start();
            Descendientes(inicio).OfType<Button>().Single(boton => boton.Text == $"Actualizaciones · {actualizaciones.Version}")
                .PerformClick();
            Assert.True(dialogoMostrado);
            Assert.Equal(1, actualizaciones.Consultas);
            Assert.Equal(instalar, actualizaciones.Aplicada);
            Assert.Equal(instalar, inicio.IsDisposed);
            Assert.Empty(servicio.Solicitudes);
            Assert.Null(inicio.Sesion);
        });
    }

    [Fact]
    public Task ElInicioSugiereNombresYSeleccionaElUsuarioDeAccesoConElTeclado()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            using var servicio = new ServicioInicio("maria.noche");
            using var cuentas = CuentasEntrePuestos.Crear(servicio);
            var busquedas = new List<string>();
            IReadOnlyList<SugerenciaCuenta> coincidencias =
            [
                new("maria.dia", "María Pérez"),
                new("maria.noche", "María Pérez")
            ];
            using var inicio = new AccesoCompartido(cuentas, archivo, sugerir: (texto, _) =>
            {
                busquedas.Add(texto);
                return Task.FromResult(coincidencias);
            });
            inicio.Show();
            var usuario = UsuarioDeInicio(inicio);
            var clave = ClaveDeInicio(inicio);
            var lista = ListaDeInicio(inicio);
            usuario.Text = "M";
            Assert.False(lista.Visible);
            usuario.Text = "Mar";
            EsperarHasta(() => lista.Visible && lista.Items.Count == 2);

            Assert.Contains("Mar", Assert.Single(busquedas), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(new[] { "María Pérez · maria.dia", "María Pérez · maria.noche" },
                lista.Items.Cast<object>().Select(lista.GetItemText));
            var etiquetas = Descendientes(inicio).OfType<Label>().Select(etiqueta => etiqueta.Text).ToArray();
            Assert.Contains(etiquetas, texto => texto.Contains("Usuario", StringComparison.OrdinalIgnoreCase));
            Assert.Contains("nombre", usuario.PlaceholderText, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(etiquetas, texto => texto.Contains("exequátur", StringComparison.OrdinalIgnoreCase));
            Assert.True(clave.UseSystemPasswordChar);
            PulsarTeclaDeInicio(usuario, Keys.Down);
            Assert.Equal(0, lista.SelectedIndex);
            lista.SelectedIndex = 1;
            PulsarTeclaDeInicio(lista, Keys.Enter);
            Assert.Equal("maria.noche", usuario.Text);
            Assert.Same(clave, inicio.ActiveControl);
            Assert.Empty(servicio.Solicitudes);

            clave.Text = "clave-ficticia";
            BotonIniciarSesion(inicio).PerformClick();
            EsperarHasta(() => inicio.Sesion is not null);
            Assert.Equal(("maria.noche", "clave-ficticia"), Assert.Single(servicio.Solicitudes));
            Assert.Equal("MAT-123", inicio.Sesion!.Medico.MatriculaVisible);
        });
    }

    [Fact]
    public Task ElInicioPermiteCerrarLasSugerenciasYSeleccionarlasConElRaton()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            archivo.RecordarCuentaCompartida(new("turno", "María Pérez", false));
            using var servicio = new ServicioInicio("turno");
            using var cuentas = CuentasEntrePuestos.Crear(servicio);
            using var inicio = new AccesoCompartido(cuentas, archivo);
            inicio.Show();
            var usuario = UsuarioDeInicio(inicio);
            var lista = ListaDeInicio(inicio);

            usuario.Text = "Ma";
            Capturar(inicio, "inicio-sugerencias");
            PulsarTeclaDeInicio(usuario, Keys.Escape);
            Assert.False(lista.Visible);
            usuario.Text = "Mar";
            PulsarTeclaDeInicio(usuario, Keys.Down);
            PulsarTeclaDeInicio(lista, Keys.Escape);
            Assert.False(lista.Visible);
            Assert.Same(usuario, inicio.ActiveControl);

            usuario.Text = "Marí";
            PulsarTeclaDeInicio(usuario, Keys.F2);
            Assert.True(lista.Visible);
            const int botonAbajo = 0x0201;
            const int botonDerecho = 0x0204;
            nint punto = (4 << 16) | 4;
            SendMessage(lista.Handle, botonDerecho, 2, punto);
            Assert.Equal("Marí", usuario.Text);
            SendMessage(lista.Handle, botonAbajo, 1, punto);
            Assert.Equal("turno", usuario.Text);
            Assert.Same(ClaveDeInicio(inicio), inicio.ActiveControl);
            Assert.Empty(servicio.Solicitudes);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ElInicioManualFuncionaSinSugerencias(bool fallaLaBusqueda)
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            using var servicio = new ServicioInicio("usuario.prueba");
            using var cuentas = CuentasEntrePuestos.Crear(servicio);
            bool busquedaIntentada = false;
            using var inicio = new AccesoCompartido(cuentas, archivo, sugerir: fallaLaBusqueda ? (_, _) =>
            {
                busquedaIntentada = true;
                return Task.FromException<IReadOnlyList<SugerenciaCuenta>>(new HttpRequestException("Sin red"));
            }
            : null);
            inicio.Show();
            UsuarioDeInicio(inicio).Text = "usuario.prueba";
            if (fallaLaBusqueda) EsperarHasta(() => busquedaIntentada);
            Assert.DoesNotContain(Descendientes(inicio).OfType<ListBox>(),
                lista => lista.Name == "sugerenciasCuenta" && lista.Visible);
            ClaveDeInicio(inicio).Text = "clave-ficticia";
            BotonIniciarSesion(inicio).PerformClick();
            EsperarHasta(() => inicio.Sesion is not null);
            Assert.Equal("usuario.prueba", Assert.Single(servicio.Solicitudes).Usuario);
        });
    }

    [Fact]
    public Task ElDirectorioVacioConservaElNombreDeUnaCuentaMedicaAnteriorDelPuesto()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (admin, _) = AdministracionDeUsuarios.CrearCuentas(archivo);
            archivo.Alta(admin, "noche", "Médica Pérez", "ficticia");
            using var servicio = new ServicioInicio("noche");
            using var cuentas = CuentasEntrePuestos.Crear(servicio);
            bool respuestaRemota = false;
            using var inicio = new AccesoCompartido(cuentas, archivo, sugerir: (_, _) =>
            {
                respuestaRemota = true;
                return Task.FromResult<IReadOnlyList<SugerenciaCuenta>>([]);
            });
            inicio.Show();
            var lista = ListaDeInicio(inicio);
            UsuarioDeInicio(inicio).Text = "Perez";
            Assert.True(lista.Visible);
            Assert.Equal("Médica Pérez · noche", lista.GetItemText(Assert.Single(lista.Items.Cast<object>())));
            EsperarHasta(() => respuestaRemota);
            Assert.True(lista.Visible);
            Assert.Equal("Médica Pérez · noche", lista.GetItemText(Assert.Single(lista.Items.Cast<object>())));
            Assert.Contains(Descendientes(inicio).OfType<Button>(), boton => boton.Text == "Activar mi cuenta médica anterior");
            Assert.Empty(servicio.Solicitudes);
        });
    }

    [Theory]
    [InlineData(0, true, false)]
    [InlineData(1, false, false)]
    [InlineData(40, true, true)]
    [InlineData(41, true, false)]
    public Task ElInicioValidaLongitudYLaPresenciaDeLaClaveAntesDeConsultar(int longitud, bool tieneClave, bool debeConsultar)
    {
        return EnVentana(() =>
        {
            string usuario = new('a', longitud);
            using var archivo = new Archivo(":memory:");
            using var servicio = new ServicioInicio(usuario);
            using var cuentas = CuentasEntrePuestos.Crear(servicio);
            using var inicio = new AccesoCompartido(cuentas, archivo);
            inicio.Show();
            UsuarioDeInicio(inicio).Text = usuario;
            ClaveDeInicio(inicio).Text = tieneClave ? "ficticia" : "";
            BotonIniciarSesion(inicio).PerformClick();
            if (debeConsultar)
            {
                EsperarHasta(() => inicio.Sesion is not null);
                Assert.Equal(usuario, Assert.Single(servicio.Solicitudes).Usuario);
                return;
            }
            Assert.Empty(servicio.Solicitudes);
            Assert.Contains(Descendientes(inicio).OfType<Label>(),
                etiqueta => etiqueta.Text.StartsWith("Escribe el usuario de acceso"));
        });
    }

    [Fact]
    public Task ElInicioCancelaLaBusquedaAnteriorAlSeguirEscribiendo()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            using var servicio = new ServicioInicio("usuario.prueba");
            using var cuentas = CuentasEntrePuestos.Crear(servicio);
            var antigua = new TaskCompletionSource<IReadOnlyList<SugerenciaCuenta>>();
            CancellationToken? cancelacionAnterior = null;
            using var inicio = new AccesoCompartido(cuentas, archivo, sugerir: (texto, cancelacion) =>
            {
                if (string.Equals(texto, "Mar", StringComparison.OrdinalIgnoreCase))
                {
                    cancelacionAnterior = cancelacion;
                    return antigua.Task;
                }
                return Task.FromResult<IReadOnlyList<SugerenciaCuenta>>([new("ana", "Ana Pérez")]);
            });
            inicio.Show();
            var usuario = UsuarioDeInicio(inicio);
            var lista = ListaDeInicio(inicio);
            usuario.Text = "Mar";
            EsperarHasta(() => cancelacionAnterior.HasValue);
            usuario.Text = "Ana";
            EsperarHasta(() => lista.Visible && lista.Items.Count == 1);
            Assert.True(cancelacionAnterior!.Value.IsCancellationRequested);
            antigua.SetResult([new("maria", "María Pérez")]);
            Application.DoEvents();
            Assert.Equal("Ana Pérez · ana", lista.GetItemText(Assert.Single(lista.Items.Cast<object>())));
        });
    }

    private static TextBox UsuarioDeInicio(Form inicio) =>
        Assert.IsType<TextBox>(Assert.Single(inicio.Controls.Find("exequaturCompartido", true)));

    private static TextBox ClaveDeInicio(Form inicio) =>
        Assert.IsType<TextBox>(Assert.Single(inicio.Controls.Find("claveCompartida", true)));

    private static ListBox ListaDeInicio(Form inicio) =>
        Assert.IsType<ListBox>(Assert.Single(inicio.Controls.Find("sugerenciasCuenta", true)));

    private static Button BotonIniciarSesion(Form inicio) =>
        Descendientes(inicio).OfType<Button>().Single(boton => boton.Text == "Iniciar sesión");

    private static void PulsarTeclaDeInicio(Control control, Keys tecla)
    {
        const int mensajeTeclaAbajo = 0x0100;
        var mensaje = Message.Create(control.Handle, mensajeTeclaAbajo, (nint)tecla, 0);
        if (control.PreProcessControlMessage(ref mensaje) == PreProcessControlState.MessageNeeded)
            SendMessage(control.Handle, mensajeTeclaAbajo, (nint)tecla, 0);
    }

    private sealed class ServicioInicio(string usuarioEsperado) : HttpMessageHandler
    {
        internal List<(string Usuario, string Clave)> Solicitudes { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage solicitud, CancellationToken cancelacion)
        {
            using var cuerpo = await solicitud.Content!.ReadFromJsonAsync<JsonDocument>(cancelacion);
            var datos = cuerpo!.RootElement;
            Assert.Equal("entrar", datos.GetProperty("accion").GetString());
            string usuario = datos.GetProperty("exequatur").GetString()!;
            Solicitudes.Add((usuario, datos.GetProperty("clave").GetString()!));
            if (usuario != usuarioEsperado) return new(HttpStatusCode.Unauthorized);
            var medico = new UsuarioCompartido(usuario, "Médica ficticia", false) { Matricula = "MAT-123" };
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new InicioCompartido(medico, "token-qa")) };
        }
    }
}
