namespace Gineco;

internal sealed record OcupacionDeEdicion(bool Propia, string Medico, DateTimeOffset Desde);

internal sealed partial class Archivo
{
    private const int VigenciaEdicionMinutos = 2;

    private void InicializarEdiciones()
    {
        using var orden = Comando("""
            CREATE TABLE IF NOT EXISTS edicion_abierta(
                historia TEXT PRIMARY KEY, llave TEXT NOT NULL, medico TEXT NOT NULL, desde INTEGER NOT NULL, vence INTEGER NOT NULL);
            """, null);
        orden.ExecuteNonQuery();
    }

    internal OcupacionDeEdicion ReservarEdicion(string historia, Guid llave, Medico medico, DateTimeOffset ahora)
    {
        using var transaccion = conexion.BeginTransaction();
        using var reservar = Comando("""
            INSERT INTO edicion_abierta VALUES($historia,$llave,$medico,$ahora,$vence)
            ON CONFLICT(historia) DO UPDATE SET llave=excluded.llave,medico=excluded.medico,
                desde=CASE WHEN edicion_abierta.llave=excluded.llave THEN edicion_abierta.desde ELSE excluded.desde END,vence=excluded.vence
            WHERE edicion_abierta.llave=excluded.llave OR edicion_abierta.vence <= excluded.desde
            """, transaccion, ("$historia", historia), ("$llave", llave.ToString()), ("$medico", medico.Nombre),
            ("$ahora", ahora.ToUnixTimeMilliseconds()), ("$vence", ahora.AddMinutes(VigenciaEdicionMinutos).ToUnixTimeMilliseconds()));
        bool propia = reservar.ExecuteNonQuery() == 1;
        using var consultar = Comando("SELECT medico,desde FROM edicion_abierta WHERE historia=$historia", transaccion, ("$historia", historia));
        using var fila = consultar.ExecuteReader();
        fila.Read();
        var ocupacion = new OcupacionDeEdicion(propia, fila.GetString(0), DateTimeOffset.FromUnixTimeMilliseconds(fila.GetInt64(1)));
        fila.Close();
        transaccion.Commit();
        return ocupacion;
    }

    internal void LiberarEdicion(string historia, Guid llave)
    {
        using var orden = Comando("DELETE FROM edicion_abierta WHERE historia=$historia AND llave=$llave", null,
            ("$historia", historia), ("$llave", llave.ToString()));
        orden.ExecuteNonQuery();
    }
}
