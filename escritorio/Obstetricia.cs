using System.Globalization;

namespace Gineco;

internal sealed record EdadGestacional(int Semanas, int Dias, DateTime ProbableParto)
{
    public override string ToString() => Dias == 0 ? $"{Semanas} semanas" : $"{Semanas} semanas y {Dias} días";
    internal string Corta => $"{Semanas} SEM {Dias} D";
}

/// <summary>Datos gineco-obstétricos estructurados: fecha de última menstruación (FUM), edad
/// gestacional por la regla de Naegele, fórmula obstétrica y grupo sanguíneo.</summary>
internal static class Obstetricia
{
    internal const string PerfilEmbarazada = "embarazada";
    internal static readonly string[] ClavesFormula = ["gestas", "partos", "cesareas", "abortos"];
    internal static readonly string[] Claves = ["fum", .. ClavesFormula, "grupo_rh"];
    internal static readonly string[] GruposSanguineos = ["O+", "O−", "A+", "A−", "B+", "B−", "AB+", "AB−", "Desconocido"];
    internal static readonly string[] FumDesconocida = ["NO RECUERDA", "DESCONOCIDA", "NO SABE"];
    private const int MaximoEmbarazos = 30;
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-DO");

    internal static bool EsClave(string clave) => Claves.Contains(clave);

    internal static bool EsEmbarazada(Atencion atencion) => atencion.Perfil?.Id == PerfilEmbarazada;

    internal static bool FumEsDesconocida(string texto) => FumDesconocida.Contains(texto.Trim().ToUpperInvariant());

    /// <summary>Interpreta la FUM escrita como dd/mm/aaaa (también admite guiones o puntos).
    /// Devuelve null si el campo está vacío o dice que la paciente no la recuerda.</summary>
    internal static DateTime? LeerFum(string texto, DateTime fechaAtencion)
    {
        texto = texto.Trim();
        if (texto.Length == 0 || FumEsDesconocida(texto)) return null;
        string normal = texto.Replace('-', '/').Replace('.', '/');
        if (!DateTime.TryParseExact(normal, ["d/M/yyyy", "dd/MM/yyyy"], Cultura, DateTimeStyles.None, out var fum))
            throw Clinica.ErrorEnCampo("fum", "Escribe la FUM como dd/mm/aaaa, o «NO RECUERDA» si la paciente no la conoce.");
        if (fum.Date > fechaAtencion.Date)
            throw Clinica.ErrorEnCampo("fum", "La FUM no puede ser posterior a la fecha de atención.");
        if (fechaAtencion.Date - fum.Date > TimeSpan.FromDays(366 * 2))
            throw Clinica.ErrorEnCampo("fum", "La FUM tiene más de dos años. Revisa la fecha o escribe «NO RECUERDA».");
        return fum.Date;
    }

    /// <summary>Edad gestacional por FUM (regla de Naegele: fecha probable de parto = FUM + 280 días).</summary>
    internal static EdadGestacional Calcular(DateTime fum, DateTime fechaAtencion)
    {
        int dias = (fechaAtencion.Date - fum.Date).Days;
        return new(dias / 7, dias % 7, fum.Date.AddDays(280));
    }

    /// <summary>Texto que acompaña a la FUM en el editor y en el PDF, o null si no hay datos que mostrar.</summary>
    internal static string? Resumen(string fumTexto, DateTime fechaAtencion, bool embarazada)
    {
        DateTime? fum;
        try { fum = LeerFum(fumTexto, fechaAtencion); }
        catch (ArgumentException) { return null; }
        if (fum is null) return null;
        var edad = Calcular(fum.Value, fechaAtencion);
        return embarazada
            ? $"Edad gestacional por FUM: {edad} · FPP {edad.ProbableParto:dd/MM/yyyy}"
            : $"Amenorrea de {edad} desde la FUM";
    }

    internal static string? AvisoEdadGestacional(string fumTexto, DateTime fechaAtencion, bool embarazada)
    {
        if (!embarazada) return null;
        DateTime? fum;
        try { fum = LeerFum(fumTexto, fechaAtencion); }
        catch (ArgumentException) { return null; }
        if (fum is null) return null;
        var edad = Calcular(fum.Value, fechaAtencion);
        return edad.Semanas >= 42 ? "Más de 42 semanas por FUM: confirma la fecha o la edad gestacional por sonografía." : null;
    }

    /// <summary>Valida gestas, partos, cesáreas y abortos: números enteros en los que partos,
    /// cesáreas y abortos juntos no superan las gestas (que incluyen el embarazo actual).</summary>
    internal static void ValidarFormula(IReadOnlyDictionary<string, string> datos)
    {
        var valores = new Dictionary<string, int>();
        foreach (string clave in ClavesFormula)
        {
            string texto = datos.GetValueOrDefault(clave, "").Trim();
            if (texto.Length == 0) continue;
            if (!int.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out int numero) || numero > MaximoEmbarazos)
                throw Clinica.ErrorEnCampo(clave, $"{Nombre(clave)} debe ser un número entero entre 0 y {MaximoEmbarazos}.");
            valores[clave] = numero;
        }
        if (valores.TryGetValue("gestas", out int gestas) &&
            valores.GetValueOrDefault("partos") + valores.GetValueOrDefault("cesareas") + valores.GetValueOrDefault("abortos") > gestas)
            throw Clinica.ErrorEnCampo("gestas", "Partos, cesáreas y abortos juntos no pueden superar el número de gestas.");
    }

    /// <summary>Fórmula obstétrica abreviada, por ejemplo «G3 P1 C1 A0», o vacía si no hay gestas.</summary>
    internal static string Formula(IReadOnlyDictionary<string, string> datos)
    {
        string Valor(string clave) => datos.GetValueOrDefault(clave, "").Trim();
        if (Valor("gestas").Length == 0) return "";
        return $"G{Valor("gestas")} P{Cero(Valor("partos"))} C{Cero(Valor("cesareas"))} A{Cero(Valor("abortos"))}";
    }

    private static string Cero(string valor) => valor.Length == 0 ? "0" : valor;

    private static string Nombre(string clave) => clave switch
    {
        "gestas" => "Gestas",
        "partos" => "Partos",
        "cesareas" => "Cesáreas",
        _ => "Abortos"
    };
}

/// <summary>Avisos orientativos a partir de los signos vitales. No sustituyen el juicio clínico
/// ni bloquean el guardado: solo llaman la atención sobre valores que suelen requerir acción.</summary>
internal static class AlertasClinicas
{
    internal sealed record Alerta(string Campo, string Mensaje, bool Grave);

    internal static List<Alerta> Evaluar(IReadOnlyDictionary<string, string> datos, bool embarazada)
    {
        var alertas = new List<Alerta>();
        var (sistolica, diastolica) = Presion(datos.GetValueOrDefault("ta", ""));
        decimal? temperatura = Numero(datos.GetValueOrDefault("temperatura", ""));
        decimal? fc = Numero(datos.GetValueOrDefault("fc", ""));
        decimal? fr = Numero(datos.GetValueOrDefault("fr", ""));
        decimal? spo2 = Numero(datos.GetValueOrDefault("spo2", ""));

        if (sistolica >= 160 || diastolica >= 110)
            alertas.Add(new("ta", embarazada
                ? "TA en rango severo (≥160/110) en embarazada: valora preeclampsia con criterios de severidad."
                : "TA en rango severo (≥160/110).", true));
        else if (embarazada && (sistolica >= 140 || diastolica >= 90))
            alertas.Add(new("ta", "TA elevada (≥140/90) en embarazada: valora un trastorno hipertensivo del embarazo.", false));
        if (sistolica < 90)
            alertas.Add(new("ta", "Hipotensión (TA sistólica < 90 mmHg).", true));
        if (sistolica > 0 && fc > 0 && fc / sistolica >= 0.9m)
            alertas.Add(new("fc", $"Índice de choque {Formato(fc.Value / sistolica!.Value)} (FC/TAS ≥ 0.9): valora pérdida sanguínea o inestabilidad hemodinámica.", true));
        if (temperatura >= 38)
            alertas.Add(new("temperatura", fc > 100
                ? "Fiebre con taquicardia: valora un proceso infeccioso o sepsis."
                : "Fiebre (≥38 °C).", fc > 100));
        if (spo2 < 95)
            alertas.Add(new("spo2", "Saturación de oxígeno menor de 95 %.", spo2 < 92));
        if (fr > 24)
            alertas.Add(new("fr", "Frecuencia respiratoria mayor de 24 rpm.", fr >= 30));
        return alertas;
    }

    private static (decimal? Sistolica, decimal? Diastolica) Presion(string texto)
    {
        var partes = texto.Split('/');
        return partes.Length == 2 ? (Numero(partes[0]), Numero(partes[1])) : (null, null);
    }

    private static decimal? Numero(string texto)
    {
        texto = texto.Trim().Replace(',', '.');
        foreach (string unidad in new[] { "mmHg", "°C", "lpm", "rpm", "%" })
            if (texto.EndsWith(unidad, StringComparison.OrdinalIgnoreCase)) texto = texto[..^unidad.Length].Trim();
        return decimal.TryParse(texto, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal valor) ? valor : null;
    }

    private static string Formato(decimal valor) => valor.ToString("0.00", CultureInfo.GetCultureInfo("es-DO"));
}

/// <summary>Signos de alarma que se imprimen en la hoja de indicaciones para la paciente.</summary>
internal static class SignosDeAlarma
{
    internal static readonly string[] Embarazada =
    [
        "Sangrado por la vagina.",
        "Salida de líquido por la vagina.",
        "Dolor de barriga fuerte o contracciones frecuentes.",
        "El bebé se mueve menos de lo habitual.",
        "Dolor de cabeza fuerte, visión borrosa o ve lucecitas.",
        "Hinchazón repentina de la cara, las manos o los pies.",
        "Fiebre de 38 °C o más.",
        "Convulsiones, desmayos o falta de aire."
    ];

    internal static readonly string[] General =
    [
        "Sangrado vaginal abundante (empapa más de una toalla por hora).",
        "Dolor de barriga fuerte que no mejora con la medicación indicada.",
        "Fiebre de 38 °C o más.",
        "Mareos intensos, desmayos o falta de aire.",
        "Flujo vaginal con mal olor acompañado de fiebre o dolor.",
        "Vómitos que no le permiten tomar la medicación."
    ];

    internal static string[] Para(Atencion atencion) => Obstetricia.EsEmbarazada(atencion) ? Embarazada : General;
}
