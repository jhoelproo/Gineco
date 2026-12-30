using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Gineco;

internal record Medico(string Exequatur, string Nombre, bool Administrador)
{
    public string? Matricula { get; init; }
    public string Especialidad { get; init; } = "";
    internal string MatriculaVisible => Matricula ?? Exequatur;
    internal string ExequaturesAnteriores { get; private init; } = "";

    internal Medico ConExequaturesAnteriores(IReadOnlyCollection<string> anteriores) => anteriores.Count == 0
        ? this : this with
        {
            ExequaturesAnteriores = (ExequaturesAnteriores.Length == 0 ? "|" : ExequaturesAnteriores) +
                string.Join("|", anteriores.Select(CodificarExequatur)) + "|"
        };

    private static string CodificarExequatur(string exequatur)
    {
        // SQLite lower() solo cambia las letras ASCII.
        string normalizado = string.Concat(exequatur.Select(letra => char.IsAsciiLetterUpper(letra) ? char.ToLowerInvariant(letra) : letra));
        return Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(normalizado));
    }
}
internal record Atencion(long Id, Medico Responsable, DateTime Fecha, Dictionary<string, string> Campos,
    bool Finalizada = false, int Version = 0)
{
    public PerfilAplicado? Perfil { get; init; }
    public bool Impresa { get; init; }
    public string Nombre => Valor("nombre");
    public string Valor(string clave) => Campos.GetValueOrDefault(clave, "");
    public override string ToString() => $"{Clinica.FechaPresentada(Fecha)} · {Nombre} · {(Finalizada ? "Finalizada" : "Borrador")}";
}

internal static class Clinica
{
    internal const string Titulo = "Historia clínica de emergencia ginecológica";
    internal const string FormatoFecha = "dd/MM/yyyy hh:mm tt";
    internal static string FechaPresentada(DateTime fecha) => fecha.ToString(FormatoFecha, CultureInfo.InvariantCulture);
    internal static bool IdentificacionDestacada(string campo) => campo is "nombre" or "nss" or "telefono" or "ars";
    internal static string Recurso(string nombre) => Path.Combine(AppContext.BaseDirectory, "Recursos", nombre);
    internal static readonly Dictionary<string, Dictionary<string, string>> Secciones =
        JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(Recurso("campos.json")))!;

    internal static DateTime HoraHospital() => HoraHospital(DateTimeOffset.UtcNow);

    internal static DateTime HoraHospital(DateTimeOffset instante) =>
        TimeZoneInfo.ConvertTime(instante, TimeZoneInfo.FindSystemTimeZoneById("SA Western Standard Time")).DateTime;

    private const string DatoCampo = "campo";

    /// <summary>Error de captura que indica a qué campo pertenece para mostrarlo a su lado.</summary>
    internal static ArgumentException ErrorEnCampo(string campo, string mensaje) => new(mensaje) { Data = { [DatoCampo] = campo } };

    internal static string? CampoConError(Exception error) => error.Data[DatoCampo] as string;

    internal static void Validar(Dictionary<string, string> campos, Atencion? anterior = null, bool finalizada = false)
    {
        if (string.IsNullOrWhiteSpace(campos.GetValueOrDefault("nombre")))
            throw ErrorEnCampo("nombre", "Escribe el nombre completo de la paciente.");
        var edad = campos.GetValueOrDefault("edad", "");
        if (edad != anterior?.Valor("edad") && edad.Length > 0 && (!int.TryParse(edad, out int valor) || valor is < 0 or > 130))
            throw ErrorEnCampo("edad", "Introduce una edad entre 0 y 130.");
        NormalizarNumero(campos, anterior, "cedula", "Cédula", 11);
        NormalizarNumero(campos, anterior, "telefono", "Teléfono", 10);
        campos["nss"] = campos.GetValueOrDefault("nss", "").Trim();
        if (finalizada && DetallePendiente(campos) is { } pendiente)
            throw ErrorEnCampo(pendiente.Campo, pendiente.Mensaje);
    }

    private static void NormalizarNumero(Dictionary<string, string> campos, Atencion? anterior, string clave, string etiqueta, int longitud)
    {
        string valor = campos.GetValueOrDefault(clave, "");
        if (anterior is not null && valor == anterior.Valor(clave)) return;
        try { campos[clave] = NormalizarIdentificador(valor, etiqueta, longitud); }
        catch (ArgumentException error) { throw ErrorEnCampo(clave, error.Message); }
    }

    internal static readonly TimeSpan MargenFechaFutura = TimeSpan.FromMinutes(10);
    internal static readonly TimeSpan DiferenciaFechaInusual = TimeSpan.FromHours(24);

    /// <summary>Rechaza una fecha de atención futura y avisa si se aleja más de 24 h de la hora
    /// actual del hospital. Una fecha que no cambió respecto a la versión guardada no se revisa.</summary>
    internal static string? RevisarFecha(DateTime fecha, DateTime? guardada, DateTime ahora)
    {
        if (guardada == fecha) return null;
        if (fecha > ahora + MargenFechaFutura)
            throw ErrorEnCampo("fecha", "La fecha de atención no puede ser posterior a la hora actual del hospital.");
        return ahora - fecha > DiferenciaFechaInusual
            ? $"La fecha de atención ({FechaPresentada(fecha)}) tiene más de 24 horas. ¿Es correcta?"
            : null;
    }

    internal static (string Campo, string Mensaje)? DetallePendiente(IReadOnlyDictionary<string, string> campos)
    {
        if (campos.GetValueOrDefault("alergias") is "Sí" or "Si" && string.IsNullOrWhiteSpace(campos.GetValueOrDefault("detalle_alergias")))
            return ("detalle_alergias", "Especifica las alergias antes de finalizar.");
        if (campos.GetValueOrDefault("previas") is "Sí" or "Si" && string.IsNullOrWhiteSpace(campos.GetValueOrDefault("lugar")))
            return ("lugar", "Completa el detalle de las atenciones previas antes de finalizar.");
        return null;
    }

    internal static string DigitosIdentificador(string numero) => Regex.Replace(numero, @"[\s().-]", "");

    internal static string NormalizarIdentificador(string numero, string etiqueta, int longitud)
    {
        string limpio = DigitosIdentificador(numero);
        if (limpio.Length > 0 && (limpio.Length != longitud || limpio.Any(c => !char.IsAsciiDigit(c))))
            throw new ArgumentException($"{etiqueta} debe tener {longitud} dígitos.");
        return limpio;
    }

    internal static bool CedulaDominicanaValida(string numero)
    {
        string limpio = DigitosIdentificador(numero);
        if (limpio.Length != 11 || limpio.Any(c => !char.IsAsciiDigit(c)) || limpio.All(c => c == '0'))
            return false;
        int suma = 0;
        for (int i = 0; i < 10; i++)
        {
            int producto = (limpio[i] - '0') * (i % 2 == 0 ? 1 : 2);
            suma += producto >= 10 ? producto - 9 : producto;
        }
        return limpio[10] - '0' == (10 - suma % 10) % 10;
    }
}
