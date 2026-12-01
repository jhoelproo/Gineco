using System.Globalization;

namespace Gineco;

internal sealed record EstudiosIndicados(IReadOnlyList<string> Habituales, string Otros)
{
    internal string Guardar() =>
        string.Join("\n", Habituales.Append(Otros.Trim().ReplaceLineEndings("\n")).Where(valor => valor.Length != 0));
}

internal sealed record CatalogoEstudios(
    string NombreControl, string EtiquetaOtros, string NombreDetalle, string EtiquetaDetalle,
    IReadOnlyList<string> Opciones, StringComparer Comparador)
{
    internal static CatalogoEstudios Laboratorio { get; } = new(
        "laboratorios", "Otros análisis", "otrosAnalisisDetalle", "Detalle de otros análisis",
        Array.AsReadOnly(new[] { "Hemograma", "Examen de orina", "Prueba de embarazo", "Glicemia", "Coprológico" }),
        StringComparer.OrdinalIgnoreCase);

    internal static CatalogoEstudios Sonografias { get; } = new(
        "sonografias", "Otras", "otrasSonografiasDetalle", "Detalle de otras sonografías",
        Array.AsReadOnly(new[] { "Sonografía obstétrica", "Sonografía transvaginal", "Sonografía abdominal" }),
        StringComparer.Create(CultureInfo.GetCultureInfo("es"), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace));

    internal EstudiosIndicados Leer(string guardado)
    {
        var habituales = new HashSet<string>(Comparador);
        var otros = new List<string>();
        foreach (string linea in guardado.ReplaceLineEndings("\n").Split('\n'))
        {
            string nombre = linea.Trim();
            if (Opciones.Contains(nombre, Comparador))
                habituales.Add(nombre);
            else
                otros.Add(linea);
        }
        return new(Opciones.Where(habituales.Contains).ToArray(), string.Join("\n", otros).Trim());
    }
}
