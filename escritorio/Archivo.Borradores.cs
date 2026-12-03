using Microsoft.Data.Sqlite;

namespace Gineco;

internal sealed record BorradorRecuperable(string Contenido, DateTimeOffset Guardado);

internal sealed partial class Archivo
{
    private void InicializarBorradores()
    {
        using var orden = Comando("""
            CREATE TABLE IF NOT EXISTS borrador_recuperable(
                autor TEXT NOT NULL COLLATE NOCASE, historia INTEGER NOT NULL,
                version INTEGER NOT NULL, contenido TEXT NOT NULL, guardado INTEGER NOT NULL,
                PRIMARY KEY(autor,historia));
            """, null);
        orden.ExecuteNonQuery();
    }

    internal BorradorRecuperable? RecuperarBorrador(Medico usuario, Atencion? historia)
    {
        using var orden = Comando("""
            SELECT contenido,guardado FROM borrador_recuperable
            WHERE (autor=$autor OR instr($anteriores, '|' || hex(lower(autor)) || '|') > 0)
                AND historia=$historia AND version=$version ORDER BY guardado DESC LIMIT 1
            """, null, ("$autor", usuario.Exequatur), ("$anteriores", usuario.ExequaturesAnteriores),
            ("$historia", historia?.Id ?? 0), ("$version", historia?.Version ?? 0));
        using var fila = orden.ExecuteReader();
        return fila.Read() ? new(fila.GetString(0), DateTimeOffset.FromUnixTimeMilliseconds(fila.GetInt64(1))) : null;
    }

    internal void GuardarBorradorRecuperable(Medico usuario, Atencion? historia, string contenido, DateTimeOffset guardado)
    {
        using var orden = Comando("""
            INSERT INTO borrador_recuperable VALUES($autor,$historia,$version,$contenido,$guardado)
            ON CONFLICT(autor,historia) DO UPDATE SET
                version=excluded.version,contenido=excluded.contenido,guardado=excluded.guardado
            WHERE excluded.version >= borrador_recuperable.version
            """, null, ("$autor", usuario.Exequatur), ("$historia", historia?.Id ?? 0), ("$version", historia?.Version ?? 0),
            ("$contenido", contenido), ("$guardado", guardado.ToUnixTimeMilliseconds()));
        orden.ExecuteNonQuery();
    }

    internal void DescartarBorrador(Medico usuario, Atencion? historia, SqliteTransaction? transaccion = null)
    {
        using var orden = Comando("""
            DELETE FROM borrador_recuperable WHERE (autor=$autor OR instr($anteriores, '|' || hex(lower(autor)) || '|') > 0)
                AND historia=$historia AND version=$version
            """, transaccion, ("$autor", usuario.Exequatur), ("$anteriores", usuario.ExequaturesAnteriores),
            ("$historia", historia?.Id ?? 0), ("$version", historia?.Version ?? 0));
        orden.ExecuteNonQuery();
    }
}
