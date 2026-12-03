namespace Gineco;

internal enum PeriodoBandeja { TodasLasFechas, Hoy, Turno }

internal static class FiltroDeHistorias
{
    internal static string Identificador(string texto) =>
        string.Concat(texto.Where(caracter => caracter != '-' && !char.IsWhiteSpace(caracter)));

    internal static bool Coincide(string nombre, string cedula, string nss, string consulta, string identificador) =>
        nombre.Contains(consulta, StringComparison.CurrentCultureIgnoreCase) ||
        (identificador.Length > 0 && (Identificador(cedula).Contains(identificador, StringComparison.OrdinalIgnoreCase) ||
                                     Identificador(nss).Contains(identificador, StringComparison.OrdinalIgnoreCase)));

    internal static bool Incluye(PeriodoBandeja periodo, DateTime fecha, DateTime ahora)
    {
        if (periodo == PeriodoBandeja.TodasLasFechas) return true;
        var inicio = periodo == PeriodoBandeja.Hoy ? ahora.Date : InicioDelTurno(ahora);
        var fin = periodo == PeriodoBandeja.Hoy ? inicio.AddDays(1) : inicio.AddHours(12);
        return fecha >= inicio && fecha < fin;
    }

    private static DateTime InicioDelTurno(DateTime ahora)
    {
        var inicioDiurno = ahora.Date.AddHours(8);
        var inicioNocturno = ahora.Date.AddHours(20);
        if (ahora >= inicioNocturno) return inicioNocturno;
        return ahora >= inicioDiurno ? inicioDiurno : inicioNocturno.AddDays(-1);
    }
}
