using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Gineco;

internal enum EstadoConsulta { Pendiente, EnAtencion, Finalizada, Impresa }

internal sealed record CambioConsulta(Guid Evento, Guid Id, string Nombre, string Cedula, EstadoConsulta Estado,
    long Orden = 0, long Visita = 0, DateTime Llegada = default, string? Nss = null);

internal sealed partial class Archivo
{
    private void InicializarSincronizacionListado()
    {
        using var transaccion = conexion.BeginTransaction();
        using var orden = Comando("""
            CREATE TABLE IF NOT EXISTS cambio_consulta_pendiente(
                id TEXT PRIMARY KEY, evento TEXT NOT NULL, nombre TEXT NOT NULL, cedula TEXT NOT NULL, estado INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS cambio_consulta_recibido(
                id TEXT PRIMARY KEY, orden INTEGER NOT NULL, visita INTEGER NOT NULL, llegada TEXT NOT NULL,
                nombre TEXT NOT NULL, cedula TEXT NOT NULL, estado INTEGER NOT NULL);
            CREATE INDEX IF NOT EXISTS cambio_consulta_por_orden ON cambio_consulta_recibido(orden);
            CREATE INDEX IF NOT EXISTS cambio_consulta_por_visita ON cambio_consulta_recibido(visita,llegada);
            CREATE VIEW IF NOT EXISTS identidad_admision AS
                SELECT id,visita,llegada,trim(json_extract(campos,'$.nombre')) AS nombre_original FROM derivacion
                UNION ALL
                SELECT r.id,r.visita,r.llegada,trim(r.nombre) FROM cambio_consulta_recibido r
                WHERE NOT EXISTS (SELECT 1 FROM derivacion d WHERE d.id=r.id);
            CREATE TABLE IF NOT EXISTS sincronizacion_consulta(
                id INTEGER PRIMARY KEY CHECK(id=1), instante_utc INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS cursor_listado_nss(id INTEGER PRIMARY KEY CHECK(id=1), orden INTEGER NOT NULL);
            """, transaccion);
        orden.ExecuteNonQuery();
        AsegurarNss("cambio_consulta_pendiente", transaccion);
        AsegurarNss("cambio_consulta_recibido", transaccion);
        transaccion.Commit();
    }

    private void AsegurarNss(string tabla, SqliteTransaction transaccion)
    {
        using var consulta = Comando("SELECT count(*) FROM pragma_table_info($tabla) WHERE name='nss'", transaccion, ("$tabla", tabla));
        if ((long)consulta.ExecuteScalar()! != 0) return;
        using var agregar = Comando($"ALTER TABLE {tabla} ADD COLUMN nss TEXT", transaccion);
        agregar.ExecuteNonQuery();
    }

    internal DateTimeOffset? UltimaSincronizacion()
    {
        using var orden = Comando("SELECT instante_utc FROM sincronizacion_consulta WHERE id=1", null);
        return orden.ExecuteScalar() is long instante ? DateTimeOffset.FromUnixTimeMilliseconds(instante) : null;
    }

    internal void RegistrarSincronizacion(DateTimeOffset instante)
    {
        using var orden = Comando("""
            INSERT INTO sincronizacion_consulta(id,instante_utc) VALUES(1,$instante)
            ON CONFLICT(id) DO UPDATE SET instante_utc=excluded.instante_utc
            """, null, ("$instante", instante.ToUnixTimeMilliseconds()));
        orden.ExecuteNonQuery();
    }

    private void EncolarCambio(long historia, SqliteTransaction tx)
    {
        using var orden = Comando("""
            SELECT d.id, a.campos, CASE WHEN d.version_impresa=a.version THEN 3 WHEN a.finalizada=1 THEN 2 ELSE 1 END
            FROM derivacion d JOIN atencion a ON a.id=d.historia WHERE d.historia=$historia
            """, tx, ("$historia", historia));
        using var fila = orden.ExecuteReader();
        if (!fila.Read()) return;
        var campos = JsonSerializer.Deserialize<Dictionary<string, string>>(fila.GetString(1))!;
        var cambio = new CambioConsulta(Guid.NewGuid(), Guid.Parse(fila.GetString(0)),
            campos["nombre"], campos.GetValueOrDefault("cedula", ""), (EstadoConsulta)fila.GetInt32(2), Nss: campos.GetValueOrDefault("nss"));
        fila.Close();
        EncolarCambio(cambio, tx);
    }

    private void EncolarCambio(CambioConsulta cambio, SqliteTransaction tx)
    {
        using var orden = Comando("""
            INSERT INTO cambio_consulta_pendiente(id,evento,nombre,cedula,estado,nss) VALUES($id,$evento,$nombre,$cedula,$estado,$nss)
            ON CONFLICT(id) DO UPDATE SET evento=excluded.evento,nombre=excluded.nombre,cedula=excluded.cedula,estado=excluded.estado,nss=excluded.nss
            """, tx, ("$id", cambio.Id.ToString()), ("$evento", cambio.Evento.ToString()), ("$nombre", cambio.Nombre),
            ("$cedula", cambio.Cedula), ("$estado", (int)cambio.Estado), ("$nss", cambio.Nss));
        orden.ExecuteNonQuery();
    }

    internal List<CambioConsulta> CambiosPendientes()
    {
        using var orden = Comando("SELECT evento,id,nombre,cedula,estado,nss FROM cambio_consulta_pendiente ORDER BY rowid LIMIT 100", null);
        using var fila = orden.ExecuteReader();
        var cambios = new List<CambioConsulta>();
        while (fila.Read()) cambios.Add(new(Guid.Parse(fila.GetString(0)), Guid.Parse(fila.GetString(1)),
            fila.GetString(2), fila.GetString(3), (EstadoConsulta)fila.GetInt32(4), Nss: fila.IsDBNull(5) ? null : fila.GetString(5)));
        return cambios;
    }

    internal long UltimoCambioRecibido()
    {
        using var orden = Comando("SELECT coalesce(max(orden),0) FROM cambio_consulta_recibido", null);
        return (long)orden.ExecuteScalar()!;
    }

    internal long UltimoCambioConNss()
    {
        using var orden = Comando("SELECT coalesce((SELECT orden FROM cursor_listado_nss WHERE id=1),0)", null);
        return (long)orden.ExecuteScalar()!;
    }

    internal bool IntegrarCambios(IEnumerable<CambioConsulta> recibidos, IEnumerable<CambioConsulta> enviados, bool conNss = false)
    {
        using var tx = conexion.BeginTransaction();
        bool actualizado = false;
        long cursor = 0;
        foreach (var fila in recibidos)
        {
            actualizado |= GuardarCambioRecibido(fila, tx);
            cursor = Math.Max(cursor, fila.Orden);
        }
        if (conNss && cursor > 0)
        {
            using var guardarCursor = Comando("""
                INSERT INTO cursor_listado_nss VALUES(1,$orden)
                ON CONFLICT(id) DO UPDATE SET orden=MAX(orden,excluded.orden)
                """, tx, ("$orden", cursor));
            guardarCursor.ExecuteNonQuery();
        }
        foreach (var fila in enviados)
        {
            using var orden = Comando("""
                DELETE FROM cambio_consulta_pendiente WHERE id=$id AND evento=$evento
                """, tx, ("$id", fila.Id.ToString()), ("$evento", fila.Evento.ToString()));
            orden.ExecuteNonQuery();
        }
        tx.Commit();
        return actualizado;
    }

    private bool GuardarCambioRecibido(CambioConsulta fila, SqliteTransaction tx)
    {
        if (fila.Id == Guid.Empty || fila.Visita < 1 || fila.Orden < 1 || fila.Llegada == default ||
            fila.Estado is < EstadoConsulta.EnAtencion or > EstadoConsulta.Impresa || string.IsNullOrWhiteSpace(fila.Nombre))
            throw new InvalidDataException("El servidor devolvió un cambio incompleto.");
        using var orden = Comando("""
            INSERT INTO cambio_consulta_recibido(id,orden,visita,llegada,nombre,cedula,estado,nss)
                VALUES($id,$orden,$visita,$llegada,$nombre,$cedula,$estado,$nss)
            ON CONFLICT(id) DO UPDATE SET orden=excluded.orden,nombre=excluded.nombre,cedula=excluded.cedula,estado=excluded.estado,
                nss=coalesce(excluded.nss,cambio_consulta_recibido.nss)
                WHERE excluded.orden > cambio_consulta_recibido.orden OR
                    (excluded.orden=cambio_consulta_recibido.orden AND cambio_consulta_recibido.nss IS NULL AND excluded.nss IS NOT NULL)
            """, tx, ("$id", fila.Id.ToString()), ("$orden", fila.Orden), ("$visita", fila.Visita), ("$llegada", fila.Llegada),
            ("$nombre", fila.Nombre), ("$cedula", fila.Cedula), ("$estado", (int)fila.Estado), ("$nss", fila.Nss));
        return orden.ExecuteNonQuery() > 0;
    }
}
