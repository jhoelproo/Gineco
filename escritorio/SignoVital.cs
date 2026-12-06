using System.Text.RegularExpressions;

namespace Gineco;

internal sealed record SignoVital(string Clave, string Nombre, string RotuloPdf, string Unidad = "", bool Decimal = false)
{
    internal static readonly SignoVital Presion = new("ta", "Presión arterial (TA)", "TA", "mmHg");
    internal static readonly SignoVital[] Campos =
    [
        Presion, new("temperatura", "Temperatura", "Temp.", "°C", true),
        new("fc", "Frecuencia cardíaca", "FC", "lpm"), new("fr", "Frecuencia respiratoria", "FR", "rpm"),
        new("pc", "PC por 10 minutos", "PC/10 MIN"), new("spo2", "Saturación de oxígeno", "Sat. O2", "%")
    ];
    private static readonly Dictionary<string, SignoVital> PorClave = Campos.ToDictionary(campo => campo.Clave);

    internal static SignoVital? Buscar(string clave) => PorClave.GetValueOrDefault(clave);

    internal string SinUnidad(string valor)
    {
        var limpio = valor.Trim();
        return Unidad.Length > 0 && limpio.EndsWith(Unidad, StringComparison.OrdinalIgnoreCase)
            ? limpio[..^Unidad.Length].TrimEnd() : limpio;
    }

    internal string FormatoPdf(string valor)
    {
        var limpio = SinUnidad(valor);
        return Unidad.Length > 0 && EsNumero(limpio) ? $"{Normalizar(limpio)} {Unidad}" : valor;
    }

    internal bool EsNumero(string valor) => Regex.IsMatch(valor, Patron, RegexOptions.CultureInvariant);

    private string Patron => Clave == Presion.Clave ? @"\A[0-9]+\s*/\s*[0-9]+\z"
        : Decimal ? @"\A[0-9]+(?:[.,][0-9]+)?\z" : @"\A[0-9]+\z";

    internal string Normalizar(string valor) => valor.Replace(" ", "").Replace(',', '.');
}

internal sealed record RangoVital(string Nombre, decimal Minimo, decimal Maximo, decimal HabitualMinimo, decimal HabitualMaximo);

internal enum NivelVital { Normal, FueraDeLoHabitual, Imposible }

internal sealed record RevisionVital(NivelVital Nivel, string Mensaje);

/// <summary>Límites fisiológicos para detectar errores de digitación. Fuera de los límites
/// absolutos el valor se rechaza; fuera del rango habitual solo se advierte, porque en una
/// emergencia pueden darse valores extremos reales.</summary>
internal static class RangosVitales
{
    private static readonly Dictionary<string, RangoVital[]> Rangos = new()
    {
        ["ta"] = [new("Presión sistólica", 50, 300, 90, 140), new("Presión diastólica", 20, 200, 60, 90)],
        ["temperatura"] = [new("Temperatura", 30, 45, 36, 37.5m)],
        ["fc"] = [new("Frecuencia cardíaca", 20, 250, 60, 100)],
        ["fr"] = [new("Frecuencia respiratoria", 4, 80, 12, 20)],
        ["spo2"] = [new("Saturación de oxígeno", 50, 100, 95, 100)],
        ["pc"] = [new("PC en 10 minutos", 0, 15, 0, 5)],
    };

    internal static string Indicacion(string clave) => Rangos.TryGetValue(clave, out var rangos)
        ? string.Join(" / ", rangos.Select(rango => $"{Numero(rango.HabitualMinimo)}–{Numero(rango.HabitualMaximo)}"))
        : "";

    internal static RevisionVital Revisar(string clave, string valor)
    {
        if (!Rangos.TryGetValue(clave, out var rangos)) return new(NivelVital.Normal, "");
        var partes = valor.Split('/');
        if (partes.Length != rangos.Length) return new(NivelVital.Normal, "");
        var numeros = new decimal[partes.Length];
        for (int indice = 0; indice < partes.Length; indice++)
            if (!decimal.TryParse(partes[indice].Trim().Replace(',', '.'), System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out numeros[indice])) return new(NivelVital.Normal, "");
        for (int indice = 0; indice < rangos.Length; indice++)
        {
            var rango = rangos[indice];
            if (numeros[indice] < rango.Minimo || numeros[indice] > rango.Maximo)
                return new(NivelVital.Imposible,
                    $"{rango.Nombre} fuera de los límites posibles ({Numero(rango.Minimo)}–{Numero(rango.Maximo)}). Revisa el valor.");
        }
        if (numeros.Length == 2 && numeros[0] <= numeros[1])
            return new(NivelVital.Imposible, "La presión sistólica debe ser mayor que la diastólica.");
        for (int indice = 0; indice < rangos.Length; indice++)
        {
            var rango = rangos[indice];
            if (numeros[indice] < rango.HabitualMinimo || numeros[indice] > rango.HabitualMaximo)
                return new(NivelVital.FueraDeLoHabitual,
                    $"Fuera del rango habitual ({Numero(rango.HabitualMinimo)}–{Numero(rango.HabitualMaximo)}). Confirma el valor.");
        }
        return new(NivelVital.Normal, "");
    }

    private static string Numero(decimal valor) => valor.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("es-DO"));
}
