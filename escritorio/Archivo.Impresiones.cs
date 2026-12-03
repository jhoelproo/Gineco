namespace Gineco;

internal sealed partial class Archivo
{
    private void InicializarImpresiones()
    {
        using var orden = Comando("""
            CREATE TABLE IF NOT EXISTS trabajo_impresion(
                historia INTEGER PRIMARY KEY REFERENCES atencion(id), version INTEGER NOT NULL, impresora TEXT NOT NULL,
                documento TEXT NOT NULL, enviado INTEGER NOT NULL, estado INTEGER NOT NULL);
            """, null);
        orden.ExecuteNonQuery();
    }

    internal void RegistrarTrabajoDeImpresion(TrabajoImpresion trabajo, Microsoft.Data.Sqlite.SqliteTransaction? transaccion = null)
    {
        using var orden = Comando("""
            INSERT INTO trabajo_impresion(historia,version,impresora,documento,enviado,estado)
            SELECT id,version,$impresora,$documento,$enviado,$estado
                FROM atencion WHERE id=$historia AND version=$version AND finalizada=1
            ON CONFLICT(historia) DO UPDATE SET version=excluded.version,impresora=excluded.impresora,
                documento=excluded.documento,enviado=excluded.enviado,estado=excluded.estado
            """, transaccion, ("$historia", trabajo.Historia), ("$version", trabajo.Version), ("$impresora", trabajo.Impresora),
            ("$documento", trabajo.Documento), ("$enviado", trabajo.Enviado.ToUnixTimeMilliseconds()), ("$estado", (int)trabajo.Estado));
        orden.ExecuteNonQuery();
    }

    internal Dictionary<long, TrabajoImpresion> TrabajosVigentes()
    {
        using var orden = Comando("""
            SELECT t.historia,t.version,t.impresora,t.documento,t.enviado,t.estado
            FROM trabajo_impresion t JOIN atencion a ON a.id=t.historia AND a.version=t.version
            """, null);
        using var fila = orden.ExecuteReader();
        var trabajos = new Dictionary<long, TrabajoImpresion>();
        while (fila.Read())
        {
            long historia = fila.GetInt64(0);
            trabajos.Add(historia, new(historia, fila.GetInt32(1), fila.GetString(2), fila.GetString(3),
                DateTimeOffset.FromUnixTimeMilliseconds(fila.GetInt64(4)), (EstadoTrabajoImpresion)fila.GetInt32(5)));
        }
        return trabajos;
    }

    internal bool ActualizarTrabajoDeImpresion(TrabajoImpresion trabajo, EstadoTrabajoImpresion estado)
    {
        using var orden = Comando("""
            UPDATE trabajo_impresion SET estado=$estado
            WHERE historia=$historia AND version=$version AND documento=$documento AND estado<>$estado
              AND EXISTS (SELECT 1 FROM atencion WHERE id=$historia AND version=$version)
            """, null, ("$estado", (int)estado), ("$historia", trabajo.Historia), ("$version", trabajo.Version), ("$documento", trabajo.Documento));
        return orden.ExecuteNonQuery() == 1;
    }
}
