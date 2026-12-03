using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Gineco;

internal sealed record UsuarioCompartido(string Exequatur, string Nombre, bool Administrador)
{
    public string? Matricula { get; init; }
    public string Especialidad { get; init; } = "";
    public string[]? ExequaturesAnteriores { get; init; }

    internal Medico ComoMedico() =>
        new Medico(Exequatur, Nombre, Administrador) { Matricula = Matricula, Especialidad = Especialidad }.ConExequaturesAnteriores(ExequaturesAnteriores ?? []);
}
internal sealed record InicioCompartido(UsuarioCompartido Medico, string Token);
internal sealed record SesionCompartida(Medico Medico, string Token);
internal sealed record ListadoCuentas(UsuarioCompartido[] Usuarios);
internal sealed record SugerenciasCuentas(SugerenciaCuenta[] Usuarios);

internal sealed class CuentasCompartidas(HttpClient cliente, string? tokenEstacion = null) : IDisposable
{
    private const string Proyecto = "agnhgwtmczrtuqlsuefx";
    private const string ClavePublica = "sb_publishable_SLBaZpWFq-7RnF3CNYsi7w_dNgcf-pO";

    internal static CuentasCompartidas DelHospital()
    {
        var cliente = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri($"https://{Proyecto}.supabase.co/functions/v1/"),
            Timeout = TimeSpan.FromSeconds(15)
        };
        cliente.DefaultRequestHeaders.Add("apikey", ClavePublica);
        return new(cliente, EnlaceAdmision.TokenConsultaEn(Proyecto));
    }

    internal bool PuedeSugerir => tokenEstacion is { Length: > 0 and <= 128 } &&
        tokenEstacion.All(caracter => char.IsAsciiLetterOrDigit(caracter) || caracter is '+' or '/' or '=' or '-' or '_');

    internal async Task<IReadOnlyList<SugerenciaCuenta>> Sugerir(string prefijo, CancellationToken cancelacion)
    {
        if (!PuedeSugerir) return [];
        using var solicitud = new HttpRequestMessage(HttpMethod.Post, "cuentas-gineco")
        {
            Content = JsonContent.Create(new { accion = "sugerir", prefijo })
        };
        solicitud.Headers.Add("x-gineco-estacion", tokenEstacion);
        using var respuesta = await cliente.SendAsync(solicitud, cancelacion);
        Verificar(respuesta.StatusCode);
        var resultado = await respuesta.Content.ReadFromJsonAsync<SugerenciasCuentas>(cancelacion);
        return resultado?.Usuarios ?? throw new InvalidDataException("El servicio devolvió sugerencias incompletas.");
    }

    internal async Task<SesionCompartida?> Entrar(string usuario, string clave, CancellationToken cancelacion)
    {
        using var respuesta = await Enviar(new { accion = "entrar", exequatur = usuario, clave }, null, cancelacion);
        if (respuesta.StatusCode == HttpStatusCode.Unauthorized) return null;
        Verificar(respuesta.StatusCode);
        var inicio = await respuesta.Content.ReadFromJsonAsync<InicioCompartido>(cancelacion);
        if (inicio?.Medico is not { } verificado || string.IsNullOrWhiteSpace(inicio.Token) ||
            !string.Equals(verificado.Exequatur, usuario, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(verificado.Nombre))
            throw new InvalidDataException("El servicio de cuentas devolvió un acceso incompleto.");
        return new(verificado.ComoMedico(), inicio.Token);
    }

    internal Task Vincular(Medico admin, string clave, string codigo, CancellationToken cancelacion) =>
        Ejecutar(new { accion = "vincular", matricula = admin.Matricula, especialidad = admin.Especialidad, exequatur = admin.Exequatur, nombre = admin.Nombre, clave, codigo }, null, cancelacion);

    internal Task Registrar(string exequatur, string nombre, string clave, SesionCompartida admin, CancellationToken cancelacion, string? matricula = null, string especialidad = "") =>
        Ejecutar(new { matricula, especialidad, accion = "registrar", exequatur, nombre, clave }, admin.Token, cancelacion);

    internal Task Restablecer(string exequatur, string clave, SesionCompartida admin, CancellationToken cancelacion) =>
        Ejecutar(new { accion = "restablecer", exequatur, clave }, admin.Token, cancelacion);

    internal async Task<IReadOnlyList<Medico>> Listar(SesionCompartida admin, CancellationToken cancelacion)
    {
        using var respuesta = await Enviar(new { accion = "listar" }, admin.Token, cancelacion);
        Verificar(respuesta.StatusCode);
        var listado = await respuesta.Content.ReadFromJsonAsync<ListadoCuentas>(cancelacion);
        if (listado?.Usuarios is not { } usuarios)
            throw new InvalidDataException("El servicio de cuentas devolvió un listado incompleto.");
        return usuarios.Select(usuario => usuario.ComoMedico()).ToArray();
    }

    internal Task EditarDatos(string actual, string exequatur, string nombre, SesionCompartida admin, CancellationToken cancelacion, string? matricula = null, string especialidad = "") =>
        Ejecutar(new { matricula, especialidad, accion = "editar", actual, exequatur, nombre }, admin.Token, cancelacion);

    private async Task Ejecutar(object datos, string? token, CancellationToken cancelacion)
    {
        using var respuesta = await Enviar(datos, token, cancelacion);
        Verificar(respuesta.StatusCode);
    }

    private async Task<HttpResponseMessage> Enviar(object datos, string? token, CancellationToken cancelacion)
    {
        using var solicitud = new HttpRequestMessage(HttpMethod.Post, "cuentas-gineco") { Content = JsonContent.Create(datos) };
        if (token is not null) solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await cliente.SendAsync(solicitud, cancelacion);
    }

    private static void Verificar(HttpStatusCode estado)
    {
        if (estado is HttpStatusCode.OK or HttpStatusCode.Created) return;
        throw new InvalidOperationException(estado switch
        {
            HttpStatusCode.BadRequest => "Verifica los datos y la contraseña.",
            HttpStatusCode.Forbidden => "Verifica la autorización del administrador.",
            HttpStatusCode.NotFound => "La cuenta o el servicio compartido no está disponible.",
            HttpStatusCode.Conflict => "El usuario de acceso ya está registrado o la contraseña no cumple los requisitos del servicio.",
            HttpStatusCode.TooManyRequests => "Hubo varios intentos. Espera un momento y vuelve a probar.",
            _ => "El servicio de cuentas no está disponible. Vuelve a intentarlo."
        });
    }

    public void Dispose() => cliente.Dispose();
}
