using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Gineco;

/// <summary>Informe anónimo de lo que los médicos escriben en las historias, para diseñar los
/// perfiles clínicos. No incluye identificadores: los textos solo aparecen si los escribieron
/// en historias de al menos <see cref="MinimoPacientes"/> pacientes distintas, y se eliminan
/// números largos (teléfonos, cédulas, NSS).</summary>
internal static class AnalisisHistorias
{
    internal const int MinimoPacientes = 3;
    private const int MaximoTextos = 20;
    private static readonly string[] Narrativos =
        ["motivo", "antecedentes", "medicamentos", "abdomen", "especuloscopia", "tacto", "hallazgos", "diagnosticos", "manejo", "indicaciones"];
    private static readonly Regex Embarazo = new(@"EMBARAZ|GESTACI|GRAVIDEZ|\b\d{1,2}\s*(SEMANAS|SEM|SG|SDG)\b", RegexOptions.CultureInvariant);
    private static readonly Regex NumeroLargo = new(@"\d[\d\s\-]{5,}\d", RegexOptions.CultureInvariant);
    private static readonly (string Nombre, Regex Patron)[] DatosObstetricos =
    [
        ("FUM o última menstruación", new(@"\bFUM\b|ULTIMA MENSTRUACION|ULTIMA REGLA", RegexOptions.CultureInvariant)),
        ("Edad gestacional (semanas)", new(@"\b\d{1,2}\s*(SEMANAS|SEM|SG|SDG)\b", RegexOptions.CultureInvariant)),
        ("Fórmula obstétrica (G, P, C, A)", new(@"\bG\s*\d+\s*P\s*\d+|\bGESTAS?\s*\d|\bPARA\s*\d", RegexOptions.CultureInvariant)),
        ("Grupo sanguíneo o Rh", new(@"\bRH\b|GRUPO SANGUINEO|\b(A|B|AB|O)\s*(\+|POSITIVO|NEGATIVO|−|-)(?=\s|$|[,.;])", RegexOptions.CultureInvariant)),
        ("Movimientos fetales o FCF", new(@"MOVIMIENTOS FETALES|\bFCF\b|LATIDO", RegexOptions.CultureInvariant)),
        ("Sangrado o pérdida", new(@"SANGRADO|HEMORRAGIA|PERDIDA|MANCHADO", RegexOptions.CultureInvariant)),
    ];

    internal static string Generar(IReadOnlyCollection<Atencion> historias, DateTime generado)
    {
        var texto = new StringBuilder();
        var cultura = CultureInfo.GetCultureInfo("es-DO");
        texto.AppendLine("# Análisis anónimo de historias clínicas de Gineco");
        texto.AppendLine();
        texto.AppendLine($"Generado el {generado:dd/MM/yyyy HH:mm}. No contiene nombres, cédulas, NSS, teléfonos ni direcciones.");
        texto.AppendLine($"Los textos frecuentes solo se muestran si aparecen en historias de {MinimoPacientes} pacientes distintas o más.");
        texto.AppendLine();
        if (historias.Count == 0)
        {
            texto.AppendLine("No hay historias en este puesto.");
            return texto.ToString();
        }

        var embarazadas = historias.Where(EsEmbarazada).ToList();
        var otras = historias.Except(embarazadas).ToList();
        texto.AppendLine("## Resumen");
        texto.AppendLine();
        texto.AppendLine($"- Historias: {historias.Count} ({historias.Count(h => h.Finalizada)} finalizadas, {historias.Count(h => !h.Finalizada)} borradores).");
        texto.AppendLine($"- Período: {historias.Min(h => h.Fecha):MM/yyyy} a {historias.Max(h => h.Fecha):MM/yyyy}.");
        texto.AppendLine($"- Pacientes distintas: {historias.Select(Paciente).Distinct().Count()}.");
        texto.AppendLine($"- Perfil aplicado: embarazada {historias.Count(h => h.Perfil?.Id == "embarazada")}, no embarazada {historias.Count(h => h.Perfil?.Id == "no_embarazada")}, sin perfil {historias.Count(h => h.Perfil is null)}.");
        texto.AppendLine($"- Embarazadas por perfil o por el texto escrito: {embarazadas.Count}. Resto: {otras.Count}.");
        texto.AppendLine();
        Distribucion(texto, "Edad", historias.Select(h => GrupoEdad(h.Valor("edad"))));
        Distribucion(texto, "Estatus", historias.Select(h => Vacio(h.Valor("estatus"))));
        Distribucion(texto, "Origen de la enfermedad", historias.Select(h => Vacio(h.Valor("origen"))));

        texto.AppendLine("## Campos completados");
        texto.AppendLine();
        texto.AppendLine("| Campo | Completado | Largo medio (caracteres) |");
        texto.AppendLine("|---|---:|---:|");
        foreach (var (clave, etiqueta) in Perfiles.CamposClinicos)
        {
            var valores = historias.Select(h => h.Valor(clave).Trim()).Where(v => v.Length > 0).ToList();
            double porcentaje = 100.0 * valores.Count / historias.Count;
            string largo = valores.Count == 0 ? "—" : valores.Average(v => v.Length).ToString("0", cultura);
            texto.AppendLine($"| {etiqueta} | {porcentaje.ToString("0", cultura)} % | {largo} |");
        }
        texto.AppendLine();

        texto.AppendLine("## Datos obstétricos escritos en texto libre");
        texto.AppendLine();
        texto.AppendLine("Historias que mencionan cada dato en el motivo, los antecedentes, los hallazgos o los diagnósticos.");
        texto.AppendLine();
        texto.AppendLine("| Dato | Embarazadas | Resto |");
        texto.AppendLine("|---|---:|---:|");
        foreach (var (nombre, patron) in DatosObstetricos)
            texto.AppendLine($"| {nombre} | {Contar(embarazadas, patron)} | {Contar(otras, patron)} |");
        texto.AppendLine();

        texto.AppendLine("## Alertas de signos vitales");
        texto.AppendLine();
        var alertas = historias.SelectMany(h => AlertasClinicas.Evaluar(h.Campos, EsEmbarazada(h)).Select(a => a.Mensaje)).ToList();
        if (alertas.Count == 0) texto.AppendLine("Ninguna historia cumple los criterios de alerta.");
        foreach (var grupo in alertas.GroupBy(a => a).OrderByDescending(g => g.Count()))
            texto.AppendLine($"- {grupo.Key} — {grupo.Count()} historias.");
        texto.AppendLine();

        foreach (var (titulo, grupo) in new[] { ("embarazadas", embarazadas), ("no embarazadas", otras) })
        {
            texto.AppendLine($"## Textos frecuentes en pacientes {titulo} ({grupo.Count} historias)");
            texto.AppendLine();
            foreach (string clave in Narrativos)
            {
                var frecuentes = Frecuentes(grupo, clave);
                if (frecuentes.Count == 0) continue;
                texto.AppendLine($"### {Perfiles.CamposClinicos.GetValueOrDefault(clave, clave)}");
                texto.AppendLine();
                texto.AppendLine("| Texto | Pacientes | Historias |");
                texto.AppendLine("|---|---:|---:|");
                foreach (var (frase, pacientes, cantidad) in frecuentes)
                    texto.AppendLine($"| {frase.Replace("|", "/")} | {pacientes} | {cantidad} |");
                texto.AppendLine();
            }
        }
        return texto.ToString();
    }

    internal static bool EsEmbarazada(Atencion historia) =>
        historia.Perfil is { } perfil ? perfil.Id == Obstetricia.PerfilEmbarazada
            : Embarazo.IsMatch(Normalizar(historia.Valor("motivo") + " " + historia.Valor("antecedentes") + " " + historia.Valor("diagnosticos")));

    /// <summary>Frases de un campo (una por línea o separadas por punto y coma o punto) que aparecen
    /// en historias de al menos <see cref="MinimoPacientes"/> pacientes distintas.</summary>
    internal static List<(string Frase, int Pacientes, int Historias)> Frecuentes(IEnumerable<Atencion> historias, string clave)
    {
        var conteo = new Dictionary<string, (HashSet<string> Pacientes, int Historias)>();
        foreach (var historia in historias)
        {
            var frases = Regex.Split(Normalizar(historia.Valor(clave)), @"[\n;]|\.(?!\d)")
                .Select(f => NumeroLargo.Replace(f, "#").Trim(' ', ',', ':', '-'))
                .Where(f => f.Length >= 4).Distinct();
            foreach (string frase in frases)
            {
                if (!conteo.TryGetValue(frase, out var datos)) datos = ([], 0);
                datos.Pacientes.Add(Paciente(historia));
                conteo[frase] = (datos.Pacientes, datos.Historias + 1);
            }
        }
        return conteo.Where(par => par.Value.Pacientes.Count >= MinimoPacientes)
            .OrderByDescending(par => par.Value.Pacientes.Count).ThenBy(par => par.Key, StringComparer.Ordinal)
            .Take(MaximoTextos).Select(par => (par.Key, par.Value.Pacientes.Count, par.Value.Historias)).ToList();
    }

    private static string Paciente(Atencion historia)
    {
        var ids = Identificadores.De(historia);
        if (ids.Cedula.Length > 0) return "c" + ids.Cedula;
        if (ids.Nss.Length > 0) return "n" + ids.Nss;
        string nombre = string.Join(' ', BusquedaPorNombre.Palabras(historia.Nombre));
        return nombre.Length > 0 ? "p" + nombre : "h" + historia.Id;
    }

    private static int Contar(IEnumerable<Atencion> historias, Regex patron) => historias.Count(h =>
        patron.IsMatch(Normalizar(string.Join(" ", new[] { "motivo", "antecedentes", "hallazgos", "diagnosticos", "tacto", "sonografias" }.Select(h.Valor)))));

    private static string Normalizar(string texto) =>
        Regex.Replace(BusquedaPorNombre.SinTildes(texto.Replace("\r", "")), @"[ \t]+", " ");

    private static string GrupoEdad(string edad) => int.TryParse(edad.Trim(), out int años) ? años switch
    {
        < 15 => "Menos de 15",
        < 20 => "15 a 19",
        < 35 => "20 a 34",
        < 45 => "35 a 44",
        _ => "45 o más"
    } : "Sin registrar";

    private static string Vacio(string valor) => valor.Trim().Length == 0 ? "Sin registrar" : valor.Trim();

    private static void Distribucion(StringBuilder texto, string titulo, IEnumerable<string> valores)
    {
        texto.AppendLine($"**{titulo}:** " + string.Join(" · ", valores.GroupBy(v => v).OrderByDescending(g => g.Count())
            .Select(g => $"{g.Key} {g.Count()}")) + ".");
        texto.AppendLine();
    }
}
