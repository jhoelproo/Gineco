using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Gineco.Pruebas;

public sealed class AdministracionDeUsuarios
{
    [Fact]
    public void DosProfesionalesConIgualMatriculaConservanAccesosYFirmasIndependientes()
    {
        using var archivo = new Archivo(":memory:");
        var (admin, _) = CrearCuentas(archivo);
        archivo.Alta(admin, "luz1", "Luz", "primera", "055", "Obstetricia");
        archivo.Alta(admin, "luz2", "Luz", "segunda", "055", "Ginecología");
        var titular = Assert.IsType<Medico>(archivo.Entrar("luz1", "Luz", "primera"));
        var colega = Assert.IsType<Medico>(archivo.Entrar("luz2", "Luz", "segunda"));
        Assert.Null(archivo.Entrar("luz1", "Luz", "segunda"));
        Assert.Equal(titular.MatriculaVisible, colega.MatriculaVisible);
        archivo.Guardar(titular, HistoriaDe(titular), null, "");
        Assert.Empty(archivo.Listar(colega));
        Assert.Throws<ArgumentException>(() => archivo.EditarUsuario(admin, "luz1", "nueva", "Luz", " ", "Otra"));
        archivo.EditarUsuario(admin, "luz1", "nueva", "Luz", "999", "Otra");
        var actual = Assert.IsType<Medico>(archivo.Entrar("nueva", "Luz", "primera"));
        Assert.Equal("999", actual.MatriculaVisible);
        var firma = Assert.Single(archivo.Listar(actual)).Responsable;
        Assert.Equal("055", firma.MatriculaVisible);
        Assert.Equal("Obstetricia", firma.Especialidad);
    }

    [Fact]
    public void MoverLoteSoloOrganizaYRetirarLoteEsAtomico()
    {
        using var archivo = new Archivo(":memory:");
        var (admin, medico) = CrearCuentas(archivo);
        long uno = archivo.Guardar(medico, HistoriaDe(medico), null, "");
        long dos = archivo.Guardar(medico, HistoriaDe(medico), null, "");
        string[] claves = [$"h:{uno}", $"h:{dos}"];
        Assert.Throws<InvalidOperationException>(() => archivo.MoverEnBandeja(medico, claves, EstadoConsulta.Impresa));
        foreach (var estado in Enum.GetValues<EstadoConsulta>())
        {
            archivo.MoverEnBandeja(admin, claves, estado);
            Assert.Equal(2, archivo.Carpetas().Count);
            Assert.All(archivo.Carpetas().Values, valor => Assert.Equal(estado, valor));
            Assert.All(archivo.Listar(medico), h => Assert.False(h.Impresa || h.Finalizada));
        }
        archivo.MoverEnBandeja(admin, claves, null);
        Assert.Empty(archivo.Carpetas());
        Assert.Throws<ArgumentException>(() => archivo.RetirarSeleccionadas(admin, [(uno, null), (null, null)]));
        Assert.Equal(2, archivo.Listar(medico).Count);
        Assert.Throws<InvalidOperationException>(() => archivo.RetirarSeleccionadas(medico, [(uno, null)]));
        archivo.RetirarSeleccionadas(admin, [(uno, null), (dos, null)]);
        Assert.Empty(archivo.Listar(medico));
    }

    [Fact]
    public void RenombrarConservaLasHistoriasYReservaLosExequaturesHastaVolverAlAnterior()
    {
        var ruta = Path.GetTempFileName();
        try
        {
            using (var archivo = new Archivo(ruta))
            {
                var (admin, medico) = CrearCuentas(archivo);
                var historia = HistoriaDe(medico);
                archivo.Guardar(medico, historia, null, "");
                archivo.EditarUsuario(admin, "MED-01", " MED-02 ", " Nombre actualizado ");
                Assert.Null(archivo.Entrar("MED-01", medico.Nombre, "medico123"));
                Assert.Null(archivo.Entrar("MED-02", medico.Nombre, "medico123"));
                Assert.Throws<InvalidOperationException>(() => archivo.Alta(admin, "med-01", "Otro titular", "nueva123"));
                Assert.Throws<InvalidOperationException>(() => archivo.EditarUsuario(admin, "AD", "MED-01", "Administrador"));
            }
            using var reabierto = new Archivo(ruta);
            var adminActual = Assert.IsType<Medico>(reabierto.Entrar("AD", "Administradora", "admin123"));
            var medicaActual = Assert.IsType<Medico>(reabierto.Entrar("med-02", "Nombre actualizado", "medico123"));
            var historiaOriginal = Assert.Single(reabierto.Listar(medicaActual));
            Assert.Equal("MED-01", historiaOriginal.Responsable.Exequatur);
            Assert.Equal("Médica", historiaOriginal.Responsable.Nombre);
            reabierto.Guardar(medicaActual, historiaOriginal with { Finalizada = true }, historiaOriginal, "");
            Assert.True(Assert.Single(reabierto.Listar(medicaActual)).Finalizada);
            reabierto.Guardar(medicaActual, HistoriaDe(medicaActual), null, "");
            reabierto.EditarUsuario(adminActual, "MED-02", "med-02", "Otro nombre");
            reabierto.EditarUsuario(adminActual, "med-02", "MED-01", "Médica");
            var restaurada = Assert.IsType<Medico>(reabierto.Entrar("MED-01", "Médica", "medico123"));
            Assert.Equal(2, reabierto.Listar(restaurada).Count);
            Assert.Empty(reabierto.Listar(new("OTRA", "Otra médica", false)));
        }
        finally { File.Delete(ruta); }
    }

    [Fact]
    public void PermisosValidacionYDuplicadosProtegenLosDatosDeCuenta()
    {
        using var archivo = new Archivo(":memory:");
        var (admin, medico) = CrearCuentas(archivo);
        Assert.Throws<InvalidOperationException>(() => archivo.ListarUsuarios(medico));
        Assert.Throws<InvalidOperationException>(() => archivo.EditarUsuario(medico, "MED-01", "MED-02", "Médica"));
        Assert.Throws<InvalidOperationException>(() => archivo.CambiarClaveUsuario(medico, "AD", "nueva123"));
        Assert.Throws<InvalidOperationException>(() => archivo.EditarUsuario(admin, "MED-01", "ad", "Médica"));
        Assert.Throws<InvalidOperationException>(() => archivo.EditarUsuario(admin, "inexistente", "MED-03", "Médica"));
        Assert.Throws<InvalidOperationException>(() => archivo.CambiarClaveUsuario(admin, "inexistente", "nueva123"));
        Assert.Throws<ArgumentException>(() => archivo.EditarUsuario(admin, "MED-01", " ", "Médica"));
        Assert.Throws<ArgumentException>(() => archivo.EditarUsuario(admin, "MED-01", new('x', 41), "Médica"));
        Assert.Throws<ArgumentException>(() => archivo.EditarUsuario(admin, "MED-01", "MED-01", " "));
        Assert.Throws<ArgumentException>(() => archivo.EditarUsuario(admin, "MED-01", "MED-01", new('n', 301)));
        Assert.Throws<ArgumentException>(() => archivo.CambiarClaveUsuario(admin, "MED-01", "12345"));
        Assert.Throws<ArgumentException>(() => archivo.CambiarClaveUsuario(admin, "MED-01", new('x', 257)));
        Assert.Equal(new[] { admin, medico }, archivo.ListarUsuarios(admin));
        Assert.NotNull(archivo.Entrar("MED-01", "Médica", "medico123"));
        archivo.EstablecerSesionCompartida(admin);
        Assert.Throws<InvalidOperationException>(() => archivo.ListarUsuarios(admin));
        archivo.EstablecerSesionCompartida(null);
        string maximoExequatur = new('x', 40), maximoNombre = new('n', 300);
        archivo.EditarUsuario(admin, "MED-01", maximoExequatur, maximoNombre);
        archivo.CambiarClaveUsuario(admin, maximoExequatur, new('a', 256));
        Assert.Null(archivo.Entrar(maximoExequatur, maximoNombre, "medico123"));
        Assert.NotNull(archivo.Entrar(maximoExequatur, maximoNombre, new('a', 256)));
        archivo.CambiarClaveUsuario(admin, maximoExequatur, "123456");
        Assert.NotNull(archivo.Entrar(maximoExequatur, maximoNombre, "123456"));
    }

    [Fact]
    public async Task ElClienteCompartidoUsaLaSesionYReconoceElExequaturHistorico()
    {
        var usuario = new UsuarioCompartido("MED-02", "Médica ficticia", false) { ExequaturesAnteriores = ["med-01"] };
        using var transporte = new ServicioDeUsuarios(usuario);
        using var cuentas = CuentasEntrePuestos.Crear(transporte);
        using var archivo = new Archivo(":memory:");
        var admin = new SesionCompartida(new("AD", "Administradora", true), "token-qa");
        var original = new Medico("MED-01", "Médica", false);
        archivo.Guardar(original, HistoriaDe(original), null, "");
        var sesion = Assert.IsType<SesionCompartida>(await cuentas.Entrar("MED-02", "clave-qa", default));
        Assert.Single(archivo.Listar(sesion.Medico));
        Assert.Equal("MED-02", Assert.Single(await cuentas.Listar(admin, default)).Exequatur);
        await cuentas.EditarDatos("MED-02", "MED-03", "Médica actualizada", admin, default);
        await cuentas.Restablecer("MED-03", "clave-nueva", admin, default);
        Assert.Equal(new[] { "entrar", "listar", "editar", "restablecer" }, transporte.Acciones);
        transporte.ListadoIncompleto = true;
        await Assert.ThrowsAsync<InvalidDataException>(() => cuentas.Listar(admin, default));
    }

    internal static (Medico Admin, Medico Medico) CrearCuentas(Archivo archivo)
    {
        archivo.Alta(null, "AD", "Administradora", "admin123");
        var admin = Assert.IsType<Medico>(archivo.Entrar("AD", "Administradora", "admin123"));
        archivo.Alta(admin, "MED-01", "Médica", "medico123");
        return (admin, Assert.IsType<Medico>(archivo.Entrar("MED-01", "Médica", "medico123")));
    }

    private static Atencion HistoriaDe(Medico medico) =>
        new(0, medico, new(2026, 12, 1), new() { ["nombre"] = "Paciente ficticia" });

    [Fact]
    public void LosExequaturesHistoricosSeComparanCompletosAunqueContenganSeparadores()
    {
        using var archivo = new Archivo(":memory:");
        var titular = new Medico("Med-Actual", "Médica", false);
        foreach (var exequatur in new[] { "x|Ñ-A", "Ñ-A", "x|ñ-a", "x", "MED-ACTUAL" })
        {
            var responsable = titular with { Exequatur = exequatur };
            archivo.Guardar(responsable, HistoriaDe(responsable), null, "");
        }
        var identificada = titular.ConExequaturesAnteriores(["X|Ñ-a"]);
        Assert.Equal(new[] { "MED-ACTUAL", "x|Ñ-A" }, archivo.Listar(identificada).Select(historia => historia.Responsable.Exequatur));
    }

    private sealed class ServicioDeUsuarios(UsuarioCompartido usuario) : HttpMessageHandler
    {
        internal List<string> Acciones { get; } = [];
        internal bool ListadoIncompleto;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage solicitud, CancellationToken cancelacion)
        {
            using var documento = (await solicitud.Content!.ReadFromJsonAsync<JsonDocument>(cancelacion))!;
            var datos = documento.RootElement;
            string accion = datos.GetProperty("accion").GetString()!;
            Acciones.Add(accion);
            if (accion == "entrar")
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new InicioCompartido(usuario, "token-medico")) };
            Assert.Equal("token-qa", solicitud.Headers.Authorization?.Parameter);
            if (accion == "listar")
                return new(HttpStatusCode.OK) { Content = ListadoIncompleto ? JsonContent.Create(new { }) : JsonContent.Create(new ListadoCuentas([usuario])) };
            if (accion == "editar")
            {
                Assert.Equal("MED-02", datos.GetProperty("actual").GetString());
                Assert.Equal("MED-03", datos.GetProperty("exequatur").GetString());
                Assert.Equal("Médica actualizada", datos.GetProperty("nombre").GetString());
                Assert.False(datos.TryGetProperty("clave", out _));
            }
            if (accion == "restablecer")
                Assert.Equal("clave-nueva", datos.GetProperty("clave").GetString());
            return new(HttpStatusCode.OK);
        }
    }
}

public sealed partial class Ventanas
{
    [Fact]
    public Task ControlDeUsuariosCompartidoAutorizaYCargaTrasUnaInterrupcion()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var admin = new Medico("QA", "Administrador ficticio", true);
            archivo.EstablecerSesionCompartida(admin);
            using var transporte = new CuentasEntrePuestos.Servicio();
            using var cuentas = CuentasEntrePuestos.Crear(transporte);
            Assert.Throws<InvalidOperationException>(() => new ControlUsuarios(cuentas, new(admin, "token-qa"),
                admin with { Administrador = false }, default));
            Assert.Throws<InvalidOperationException>(() => new ControlUsuarios(cuentas,
                new(admin with { Administrador = false }, "token-qa"), admin, default));
            using var bandeja = new Historias(archivo, admin, cuentasCompartidas: cuentas);
            bandeja.Show();
            using var reloj = new System.Windows.Forms.Timer { Interval = 25 };
            bool cancelar = true;
            reloj.Tick += (_, _) =>
            {
                if (Application.OpenForms.OfType<AccesoCompartido>().FirstOrDefault(ventana => ventana.Visible) is { } acceso)
                {
                    if (cancelar) acceso.Close();
                    else if (BotonDeUsuarios(acceso, "Autorizar").Enabled)
                        EscribirCuentaCompartida(acceso, "Autorizar", "ficticia");
                    return;
                }
                if (Application.OpenForms.OfType<ControlUsuarios>().FirstOrDefault(ventana => ventana.Visible) is { } control)
                {
                    reloj.Stop();
                    ProbarCargaDeUsuariosCompartidos(control, transporte);
                    return;
                }
                if (Application.OpenForms.OfType<Configuracion>().FirstOrDefault(ventana => ventana.Visible) is { } configuracion)
                {
                    BotonDeUsuarios(configuracion, "Control de usuarios").PerformClick();
                    configuracion.Close();
                }
            };
            reloj.Start();
            BotonDeUsuarios(bandeja, "Configuración").PerformClick();
            Assert.Empty(transporte.Acciones);
            cancelar = false;
            BotonDeUsuarios(bandeja, "Configuración").PerformClick();
            Assert.Equal(new[] { "entrar", "listar", "listar", "editar" }, transporte.Acciones);
            Assert.False(bandeja.CambioDeMedico);
        });
    }

    private static void ProbarCargaDeUsuariosCompartidos(ControlUsuarios control, CuentasEntrePuestos.Servicio transporte)
    {
        try
        {
            var etiquetas = Descendientes(control).OfType<Label>().ToArray();
            var selector = Assert.Single(Descendientes(control).OfType<ComboBox>());
            var recargar = BotonDeUsuarios(control, "Actualizar lista");
            EsperarHasta(() => etiquetas.Any(etiqueta => etiqueta.Text == "No hay cuentas disponibles."));
            Assert.False(selector.Enabled);
            transporte.SinRed = true;
            recargar.PerformClick();
            EsperarHasta(() => etiquetas.Any(etiqueta => etiqueta.Text.Contains("Comprueba la conexión")));
            transporte.SinRed = false;
            transporte.Usuarios = [new("MED-01", "Médica compartida", false)];
            recargar.PerformClick();
            EsperarHasta(() => selector.Enabled);
            selector.SelectedIndex = 0;
            var nombre = Descendientes(control).OfType<TextBox>().Single(campo => campo.AccessibleName == "Nombre");
            Assert.Equal("Médica compartida", nombre.Text);
            nombre.Text = "Médica actualizada";
            BotonDeUsuarios(control, "Guardar datos").PerformClick();
            EsperarHasta(() => etiquetas.Any(etiqueta => etiqueta.Text == "Datos de la cuenta actualizados."));
        }
        finally { control.Close(); }
    }

    [Fact]
    public Task ElAdminGestionaUsuariosDesdeConfiguracionYReingresaAlCambiarSuCuenta()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (admin, medico) = AdministracionDeUsuarios.CrearCuentas(archivo);
            using var bandejaMedica = new Historias(archivo, medico);
            Assert.DoesNotContain(Descendientes(bandejaMedica).OfType<Button>(), boton => boton.Text == "Configuración");
            Assert.Throws<InvalidOperationException>(() => new ControlUsuarios(archivo, medico));

            using var bandejaAdmin = new Historias(archivo, admin);
            bandejaAdmin.Show();
            using var reloj = new System.Windows.Forms.Timer { Interval = 25 };
            reloj.Tick += (_, _) => AbrirYEditarUsuarios(reloj);
            reloj.Start();
            BotonDeUsuarios(bandejaAdmin, "Configuración").PerformClick();
            Assert.True(bandejaAdmin.CambioDeMedico);
            Assert.NotNull(archivo.Entrar("AD", "Nombre de administración", "admin123"));
            Assert.Null(archivo.Entrar("MED-01", "Médica", "medico123"));
            Assert.NotNull(archivo.Entrar("MED-02", "Médica actualizada", "nueva123"));
        });
    }

    private static void AbrirYEditarUsuarios(System.Windows.Forms.Timer reloj)
    {
        if (Application.OpenForms.OfType<ControlUsuarios>().FirstOrDefault(ventana => ventana.Visible) is { } usuarios)
        {
            reloj.Stop();
            ProbarEdicionDeUsuarios(usuarios);
            return;
        }
        if (Application.OpenForms.OfType<Configuracion>().FirstOrDefault(ventana => ventana.Visible) is { } configuracion)
            BotonDeUsuarios(configuracion, "Control de usuarios").PerformClick();
    }

    private static void ProbarEdicionDeUsuarios(ControlUsuarios ventana)
    {
        var seleccionar = Assert.Single(Descendientes(ventana).OfType<ComboBox>());
        var textos = Descendientes(ventana).OfType<TextBox>().ToDictionary(entrada => entrada.AccessibleName!);
        var guardar = BotonDeUsuarios(ventana, "Guardar datos");
        var cambiar = BotonDeUsuarios(ventana, "Cambiar contraseña");
        Assert.False(guardar.Enabled);
        Assert.False(cambiar.Enabled);
        seleccionar.SelectedIndex = 1;
        Assert.Equal("Médica", textos["Nombre"].Text);
        Assert.Equal("MED-01", textos["Exequátur"].Text);
        Capturar(ventana, "control-de-usuarios");
        textos["Nombre"].Clear();
        guardar.PerformClick();
        Assert.Contains(Descendientes(ventana).OfType<Label>(), etiqueta => etiqueta.Text.StartsWith("Completa el nombre"));
        textos["Nombre"].Text = "Médica actualizada";
        textos["Usuario de acceso"].Text = "AD";
        guardar.PerformClick();
        Assert.Contains(Descendientes(ventana).OfType<Label>(), etiqueta => etiqueta.Text.Contains("pertenece a otra cuenta"));
        textos["Usuario de acceso"].Text = "MED-02";
        guardar.PerformClick();
        Assert.Contains(Descendientes(ventana).OfType<Label>(), etiqueta => etiqueta.Text.Contains("Datos de la cuenta actualizados"));
        textos["Nueva contraseña"].Text = "nueva123";
        cambiar.PerformClick();
        Assert.Contains(Descendientes(ventana).OfType<Label>(), etiqueta => etiqueta.Text.Contains("ambos campos"));
        textos["Confirma la contraseña"].Text = textos["Nueva contraseña"].Text;
        cambiar.PerformClick();
        Assert.Contains(Descendientes(ventana).OfType<Label>(), etiqueta => etiqueta.Text == "Contraseña actualizada.");
        Assert.Empty(textos["Nueva contraseña"].Text);
        BotonDeUsuarios(ventana, "Actualizar lista").PerformClick();
        Assert.False(guardar.Enabled);
        seleccionar.SelectedIndex = 0;
        textos["Nombre"].Text = "Nombre de administración";
        guardar.PerformClick();
    }

    private static Button BotonDeUsuarios(Form ventana, string texto) =>
        Descendientes(ventana).OfType<Button>().Single(boton => boton.Text == texto);
}
