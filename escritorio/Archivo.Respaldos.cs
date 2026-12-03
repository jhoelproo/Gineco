using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace Gineco;

internal sealed partial class Archivo
{
    internal void CrearRespaldo(Medico admin, string destino, string clave)
    {
        ExigirAdministrador(admin);
        if (!string.IsNullOrEmpty(conexion.DataSource) && conexion.DataSource != ":memory:" &&
            string.Equals(Path.GetFullPath(conexion.DataSource), Path.GetFullPath(destino), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Elige un archivo de respaldo distinto a la base de Gineco.");
        using var temporal = new BaseTemporal();
        using (var copia = AbrirCopia(temporal.Ruta, SqliteOpenMode.ReadWriteCreate))
        {
            conexion.BackupDatabase(copia);
        }
        byte[] datos = LeerArchivo(temporal.Ruta, RespaldoCifrado.MaximoBytes);
        try { EscribirRespaldo(destino, RespaldoCifrado.Cifrar(datos, clave)); }
        finally { CryptographicOperations.ZeroMemory(datos); }
    }

    internal void RestaurarRespaldo(Medico admin, string origen, string clave, string seguridad)
    {
        ExigirAdministrador(admin);
        if (string.Equals(Path.GetFullPath(origen), Path.GetFullPath(seguridad), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Elige otra ubicación para la copia de seguridad anterior a la restauración.");
        byte[] datos = RespaldoCifrado.Descifrar(LeerArchivo(origen, RespaldoCifrado.MaximoBytes + 128), clave);
        using var temporal = new BaseTemporal();
        try { File.WriteAllBytes(temporal.Ruta, datos); }
        finally { CryptographicOperations.ZeroMemory(datos); }
        using var copia = AbrirCopia(temporal.Ruta, SqliteOpenMode.ReadOnly);
        ValidarCopia(copia);
        CrearRespaldo(admin, seguridad, clave);
        copia.BackupDatabase(conexion);
    }

    private static SqliteConnection AbrirCopia(string ruta, SqliteOpenMode modo)
    {
        var copia = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = ruta, Mode = modo, Pooling = false }.ToString());
        try { copia.Open(); return copia; }
        catch { copia.Dispose(); throw; }
    }

    private static void ValidarCopia(SqliteConnection copia)
    {
        using var consulta = copia.CreateCommand();
        consulta.CommandText = "PRAGMA quick_check";
        if (consulta.ExecuteScalar() is not string resultado || resultado != "ok")
            throw new InvalidDataException("La base del respaldo contiene errores.");
        consulta.CommandText = "PRAGMA foreign_key_check";
        if (consulta.ExecuteScalar() is not null)
            throw new InvalidDataException("La base del respaldo contiene referencias incompletas.");
        consulta.CommandText = """
            SELECT count(*) FROM sqlite_schema WHERE type='table'
            AND name IN ('atencion','medico','revision','derivacion','borrador_recuperable','impresion_historia','sincronizacion_consulta')
            """;
        if ((long)consulta.ExecuteScalar()! != 7) throw new InvalidDataException("El archivo no corresponde a esta versión de Gineco.");
    }

    private static byte[] LeerArchivo(string ruta, int limite)
    {
        using var archivo = File.OpenRead(ruta);
        if (archivo.Length is <= 0 || archivo.Length > limite)
            throw new InvalidDataException("El tamaño del respaldo no es válido.");
        var datos = new byte[(int)archivo.Length];
        archivo.ReadExactly(datos);
        return datos;
    }

    private static void EscribirRespaldo(string destino, byte[] respaldo)
    {
        var temporal = destino + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var salida = new FileStream(temporal, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                salida.Write(respaldo);
                salida.Flush(flushToDisk: true);
            }
            File.Move(temporal, destino, overwrite: true);
        }
        finally { File.Delete(temporal); }
    }

    private sealed class BaseTemporal : IDisposable
    {
        private readonly DirectoryInfo carpeta = Directory.CreateTempSubdirectory("Gineco-Respaldo-");
        internal string Ruta => Path.Combine(carpeta.FullName, "copia.sqlite3");

        public void Dispose()
        {
            foreach (string sufijo in new[] { "", "-wal", "-shm", "-journal" }) File.Delete(Ruta + sufijo);
            carpeta.Delete();
        }
    }
}
