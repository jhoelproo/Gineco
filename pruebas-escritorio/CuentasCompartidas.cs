using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Gineco.Pruebas;

public sealed class CuentasEntrePuestos
{
    [Fact]
    public async Task LaMismaCuentaAdminAbreConfiguracionEnDosBasesSinCrearCuentaLocal()
    {
        using var transporte = new Servicio();
        using var primero = new Archivo(":memory:");
        using var segundo = new Archivo(":memory:");
        using var cuentas1 = Crear(transporte);
        using var cuentas2 = Crear(transporte);
        var sesion1 = Assert.IsType<SesionCompartida>(await cuentas1.Entrar("QA", "ficticia", default));
        var sesion2 = Assert.IsType<SesionCompartida>(await cuentas2.Entrar("qa", "ficticia", default));
        Assert.Equal(sesion1.Medico, sesion2.Medico);
        foreach (var (archivo, sesion) in new[] { (primero, sesion1), (segundo, sesion2) })
        {
            Assert.True(archivo.SinCuentas());
            archivo.EstablecerSesionCompartida(sesion.Medico);
            archivo.ExigirAdministrador(sesion.Medico);
            Assert.Throws<InvalidOperationException>(() => archivo.ExigirAdministrador(sesion.Medico with { }));
            archivo.EstablecerSesionCompartida(null);
            Assert.Throws<InvalidOperationException>(() => archivo.ExigirAdministrador(sesion.Medico));
        }
    }

    [Fact]
    public async Task ElAltaYElRestablecimientoUsanUnaSesionAdministradora()
    {
        using var transporte = new Servicio();
        using var cuentas = Crear(transporte);
        var admin = Assert.IsType<SesionCompartida>(await cuentas.Entrar("QA", "ficticia", default));
        await cuentas.Registrar("MED", "Médica ficticia", "nueva123", admin, default);
        await cuentas.Restablecer("MED", "modifica123", admin, default);
        await cuentas.Vincular(admin.Medico, "ficticia", "codigo-ficticio", default);
        Assert.Equal(new[] { "entrar", "registrar", "restablecer", "vincular" }, transporte.Acciones);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Conflict)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task DevuelveErroresConUnMensajeSinElCuerpoDelServidor(HttpStatusCode estado)
    {
        using var transporte = new Servicio { Estado = estado };
        using var cuentas = Crear(transporte);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => cuentas.Entrar("QA", "ficticia", default));
        Assert.DoesNotContain("detalle-privado", error.Message);
    }

    [Fact]
    public async Task RechazaCredencialesInvalidasYRespuestasConOtraIdentidad()
    {
        using var transporte = new Servicio { Estado = HttpStatusCode.Unauthorized };
        using var cuentas = Crear(transporte);
        Assert.Null(await cuentas.Entrar("QA", "ficticia", default));
        transporte.Estado = HttpStatusCode.OK;
        await Assert.ThrowsAsync<InvalidDataException>(() => cuentas.Entrar("OTRA", "ficticia", default));
    }

    [Fact]
    public void ReconoceUnaHistoriaLocalDelMismoExequaturConOtraCapitalizacion()
    {
        using var archivo = new Archivo(":memory:");
        var local = new Medico("med-001", "Médica ficticia", false);
        var remoto = local with { Exequatur = "MED-001" };
        var historia = new Atencion(0, local, new(2026, 11, 18), new() { ["nombre"] = "Paciente ficticia" });
        archivo.Guardar(local, historia, null, "");
        var guardada = Assert.Single(archivo.Listar(remoto));
        archivo.Guardar(remoto, guardada with { Finalizada = true }, guardada, "");
        Assert.True(Assert.Single(archivo.Listar(local)).Finalizada);
    }

    [Fact]
    public async Task LaActivacionConservaLaCuentaYElHistorialTrasCambiarDeUsuario()
    {
        using var archivo = new Archivo(":memory:");
        var (admin, medico) = AdministracionDeUsuarios.CrearCuentas(archivo);
        archivo.Guardar(medico, new(0, medico, new(2026, 12, 2), new() { ["nombre"] = "Paciente ficticia" }), null, "");
        archivo.EditarUsuario(admin, medico.Exequatur, "MED-02", medico.Nombre, "123", "Obstetricia");
        var local = Assert.IsType<Medico>(archivo.Entrar("MED-02", "medico123"));
        var nube = new Medico("MED-03", local.Nombre, false).ConExequaturesAnteriores(["MED-02"]);
        Assert.Empty(archivo.Listar(archivo.IncorporarNombresAnterioresLocales(nube)));
        using var transporte = new ServicioActivacion();
        using var cuentas = Crear(transporte);
        var autorizacion = new SesionCompartida(admin, "token-qa");
        await GestionarCuentaCompartida.ActivarMedico(archivo, cuentas, autorizacion, local, "medico123", default);
        await GestionarCuentaCompartida.ActivarMedico(archivo, cuentas, autorizacion, local, "medico123", default);
        Assert.Equal(1, transporte.Altas);
        Assert.NotNull(archivo.Entrar("MED-02", "medico123"));
        Assert.Single(archivo.Listar(archivo.IncorporarNombresAnterioresLocales(nube)));
        Assert.Empty(archivo.Listar(archivo.IncorporarNombresAnterioresLocales(new("OTRO", local.Nombre, false))));
        archivo.EditarUsuario(admin, "MED-02", "OTRO", local.Nombre);
        Assert.Single(archivo.Listar(archivo.IncorporarNombresAnterioresLocales(nube)));
        Assert.Empty(archivo.Listar(archivo.IncorporarNombresAnterioresLocales(new("OTRO", local.Nombre, false))));
    }

    [Fact]
    public async Task LaActivacionRechazaLaFaltaDePermisoYNoSobrescribeUnaCuentaDuplicada()
    {
        using var archivo = new Archivo(":memory:");
        var (admin, local) = AdministracionDeUsuarios.CrearCuentas(archivo);
        using var transporte = new ServicioActivacion { RechazarAlta = true };
        using var cuentas = Crear(transporte);
        await Assert.ThrowsAsync<InvalidOperationException>(() => GestionarCuentaCompartida.ActivarMedico(
            archivo, cuentas, new(local, "token-falso"), local, "medico123", default));
        Assert.Equal(0, transporte.Altas);
        await Assert.ThrowsAsync<InvalidOperationException>(() => GestionarCuentaCompartida.ActivarMedico(
            archivo, cuentas, new(admin, "token-qa"), local, "medico123", default));
        Assert.NotNull(archivo.Entrar(local.Exequatur, "medico123"));
        transporte.Administrador = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => GestionarCuentaCompartida.ActivarMedico(
            archivo, cuentas, new(admin, "token-qa"), local, "medico123", default));
        Assert.Equal(1, transporte.Altas);
    }

    internal sealed class ServicioActivacion : HttpMessageHandler
    {
        internal int Altas;
        internal bool RechazarAlta;
        internal bool Administrador;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage solicitud, CancellationToken cancelacion)
        {
            using var json = await solicitud.Content!.ReadFromJsonAsync<JsonDocument>(cancelacion);
            var datos = json!.RootElement;
            string usuario = datos.GetProperty("exequatur").GetString()!;
            Assert.Equal("medico123", datos.GetProperty("clave").GetString());
            if (datos.GetProperty("accion").GetString() == "entrar")
            {
                if (usuario == "QA")
                    return new(HttpStatusCode.OK)
                    {
                        Content = JsonContent.Create(new InicioCompartido(new(usuario, "Administradora", true), "token-qa"))
                    };
                if (Altas == 0 && !Administrador) return new(HttpStatusCode.Unauthorized);
                return new(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new InicioCompartido(new(usuario, "Médica", Administrador), "token-medica"))
                };
            }
            Altas++;
            Assert.Equal("token-qa", solicitud.Headers.Authorization?.Parameter);
            if (RechazarAlta) return new(HttpStatusCode.Conflict);
            Assert.Equal("123", datos.GetProperty("matricula").GetString());
            Assert.Equal("Obstetricia", datos.GetProperty("especialidad").GetString());
            return new(HttpStatusCode.Created);
        }
    }

    internal static CuentasCompartidas Crear(HttpMessageHandler servicio) => new(new HttpClient(servicio, false)
    {
        BaseAddress = new Uri("https://localhost/functions/v1/")
    });

    internal sealed class Servicio : HttpMessageHandler
    {
        internal List<string> Acciones { get; } = [];
        internal HttpStatusCode Estado = HttpStatusCode.OK;
        internal bool Administrador = true;
        internal bool SinRed;
        internal UsuarioCompartido[] Usuarios = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage solicitud, CancellationToken cancelacion)
        {
            if (SinRed) throw new HttpRequestException("Error de conexión simulado");
            if (Estado != HttpStatusCode.OK) return new(Estado) { Content = new StringContent("detalle-privado") };
            Assert.Equal("/functions/v1/cuentas-gineco", solicitud.RequestUri!.AbsolutePath);
            using var cuerpo = await solicitud.Content!.ReadFromJsonAsync<JsonDocument>(cancelacion);
            string accion = cuerpo!.RootElement.GetProperty("accion").GetString()!;
            Acciones.Add(accion);
            if (accion == "entrar")
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new InicioCompartido(new("QA", "Administrador ficticio", Administrador), "token-qa")) };
            var autorizacion = solicitud.Headers.Authorization;
            if (accion is "registrar" or "restablecer" or "listar" or "editar") Assert.Equal("token-qa", autorizacion?.Parameter);
            else Assert.Null(autorizacion);
            if (accion == "listar")
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new ListadoCuentas(Usuarios)) };
            return new(HttpStatusCode.Created);
        }
    }
}

public sealed partial class Ventanas
{
    [Fact]
    public Task ActivarCuentaMedicaSolicitaAmbasCredencialesYAbreUnaSesionCompartida()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (admin, medico) = AdministracionDeUsuarios.CrearCuentas(archivo);
            archivo.EditarUsuario(admin, medico.Exequatur, medico.Exequatur, medico.Nombre, "123", "Obstetricia");
            using var transporte = new CuentasEntrePuestos.ServicioActivacion();
            using var cuentas = CuentasEntrePuestos.Crear(transporte);
            using var acceso = new AccesoCompartido(cuentas, archivo);
            acceso.Show();
            acceso.Controls.Find("exequaturCompartido", true).Single().Text = medico.Exequatur;
            var clave = acceso.Controls.Find("claveCompartida", true).Single();
            var activar = Descendientes(acceso).OfType<Button>().Single(b => b.Text == "Activar mi cuenta médica anterior");
            clave.Text = "incorrecta";
            activar.PerformClick();
            Assert.Contains(Descendientes(acceso).OfType<Label>(), etiqueta => etiqueta.Text.StartsWith("Escribe el usuario"));
            Assert.Equal(0, transporte.Altas);

            clave.Text = "medico123";
            using var reloj = new System.Windows.Forms.Timer { Interval = 25 };
            bool cancelar = true;
            reloj.Tick += (_, _) =>
            {
                if (Application.OpenForms.OfType<AccesoCompartido>().FirstOrDefault(f => f != acceso && f.Visible) is not { } permiso)
                    return;
                reloj.Stop();
                if (cancelar) permiso.Close();
                else EscribirCuentaCompartida(permiso, "Autorizar", "medico123");
            };
            reloj.Start();
            activar.PerformClick();
            Assert.Contains(Descendientes(acceso).OfType<Label>(), etiqueta => etiqueta.Text.StartsWith("La activación requiere"));
            Assert.Equal(0, transporte.Altas);

            cancelar = false;
            reloj.Start();
            activar.PerformClick();
            EsperarHasta(() => acceso.Sesion is not null);
            Assert.False(acceso.Sesion!.Medico.Administrador);
            Assert.Equal(medico.Exequatur, acceso.Sesion.Medico.Exequatur);
            Assert.Equal(1, transporte.Altas);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CuentaCompartidaAbreLaBandejaSinNecesitarUnaCuentaLocal(bool administrador)
    {
        await EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            using var transporte = new CuentasEntrePuestos.Servicio { Administrador = administrador };
            using var cuentas = CuentasEntrePuestos.Crear(transporte);
            int paso = 0;
            using var reloj = new System.Windows.Forms.Timer { Interval = 25 };
            reloj.Tick += (_, _) =>
            {
                if (paso == 0 && Application.OpenForms.OfType<AccesoCompartido>().FirstOrDefault(f => f.Visible) is { } acceso)
                {
                    paso++;
                    Assert.DoesNotContain(Descendientes(acceso).OfType<Button>(), b => b.Text == "Usar una cuenta de esta PC");
                    EscribirCuentaCompartida(acceso, "Iniciar sesión", "ficticia");
                }
                else if (paso == 1 && Application.OpenForms.OfType<Historias>().FirstOrDefault(f => f.Visible) is { } historias)
                {
                    paso++;
                    Assert.Equal(administrador, Descendientes(historias).OfType<Button>().Any(boton => boton.Text == "Configuración"));
                    Descendientes(historias).OfType<Button>().Single(b => b.Text == "Cambiar médico").PerformClick();
                }
                else if (paso == 2 && Application.OpenForms.OfType<AccesoCompartido>().FirstOrDefault(f => f.Visible) is { } siguiente)
                {
                    paso++;
                    siguiente.Close();
                }
            };
            reloj.Start();
            Program.IniciarCompartido(archivo, null, cuentas);
            Assert.Equal(3, paso);
            Assert.True(archivo.SinCuentas());
        });
    }

    [Fact]
    public Task LaPantallaPrincipalNoOfreceInicioLocalAunqueExistaUnaCuentaAnterior()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            archivo.Alta(null, "QA", "Administrador anterior", "ficticia");
            using var transporte = new CuentasEntrePuestos.Servicio { Estado = HttpStatusCode.Unauthorized };
            using var cuentas = CuentasEntrePuestos.Crear(transporte);
            using var acceso = new AccesoCompartido(cuentas, archivo);
            acceso.Show();
            Assert.DoesNotContain(Descendientes(acceso).OfType<Button>(), b =>
                b.Text is "Usar una cuenta de esta PC" or "Crear administrador de esta PC");
            EscribirCuentaCompartida(acceso, "Iniciar sesión", "ficticia");
            EsperarHasta(() => Descendientes(acceso).OfType<Label>().Any(l => l.Text.StartsWith("Verifica el usuario")));
            Assert.Null(acceso.Sesion);
        });
    }

    [Fact]
    public async Task VincularExigeLaClaveLocalYConservaLaIdentidad()
    {
        await EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            archivo.Alta(null, "QA", "Administrador ficticio", "ficticia");
            using var transporte = new CuentasEntrePuestos.Servicio();
            using var cuentas = CuentasEntrePuestos.Crear(transporte);
            string vinculo = Path.GetTempFileName();
            try
            {
                File.WriteAllText(vinculo, "codigo-ficticio");
                using var acceso = new AccesoCompartido(cuentas, archivo, vinculo);
                acceso.Show();
                EscribirCuentaCompartida(acceso, "Activar mi cuenta de administrador", "incorrecta");
                Assert.Contains(Descendientes(acceso).OfType<Label>(), etiqueta => etiqueta.Text.Contains("credenciales del administrador de esta PC"));
                Assert.Empty(transporte.Acciones);
                EscribirCuentaCompartida(acceso, "Activar mi cuenta de administrador", "ficticia");
                EsperarHasta(() => acceso.Sesion is not null);
                Assert.True(acceso.Sesion!.Medico.Administrador);
                Assert.False(File.Exists(vinculo));
                Assert.NotNull(archivo.Entrar("QA", "Administrador ficticio", "ficticia"));
                Assert.Equal(new[] { "vincular", "entrar" }, transporte.Acciones);
            }
            finally { File.Delete(vinculo); }
        });
    }

    private static void EscribirCuentaCompartida(AccesoCompartido acceso, string accion, string clave)
    {
        acceso.Controls.Find("exequaturCompartido", true).Single().Text = "QA";
        acceso.Controls.Find("claveCompartida", true).Single().Text = clave;
        Descendientes(acceso).OfType<Button>().Single(boton => boton.Text == accion).PerformClick();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ElBuscadorSeMantieneArribaALaDerecha(bool administrador)
    {
        await EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            using var bandeja = new Historias(archivo, new("QA", "Médica ficticia", administrador));
            bandeja.Show();
            Comprobar("bandeja-buscador-derecha");
            bandeja.Size = bandeja.MinimumSize;
            bandeja.PerformLayout();
            Comprobar("bandeja-buscador-derecha-compacta");

            void Comprobar(string captura)
            {
                var buscar = bandeja.Controls.Find("buscarPaciente", true).Single();
                var acciones = Descendientes(bandeja).OfType<Button>().Single(boton => boton.Text == (administrador ? "Configuración" : "Cambiar médico"));
                var tabla = Descendientes(bandeja).OfType<DataGridView>().Single();
                int separacion = buscar.PointToScreen(Point.Empty).X - acciones.PointToScreen(new(acciones.Width, 0)).X;
                Assert.True(separacion > 0);
                if (administrador) Assert.InRange(separacion, 1, 30);
                Assert.True(buscar.PointToScreen(new(0, buscar.Height)).Y < tabla.PointToScreen(Point.Empty).Y);
                if (administrador) Capturar(bandeja, captura);
            }
        });
    }
}
