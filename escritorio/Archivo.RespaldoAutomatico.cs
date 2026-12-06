using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Gineco;

internal sealed record EstadoRespaldoAutomatico(string Carpeta, DateTimeOffset? Ultimo, string? Error);

internal enum ResultadoRespaldoAutomatico { SinConfigurar, NoNecesario, Creado, Fallido }

internal sealed partial class Archivo
{
    internal const string PrefijoRespaldoAutomatico = "Gineco-auto-";
    internal const int RespaldosAutomaticosConservados = 14;
    internal static readonly TimeSpan FrecuenciaRespaldo = TimeSpan.FromHours(24);
    internal static readonly TimeSpan RespaldoAtrasado = TimeSpan.FromHours(48);
    private static readonly byte[] EntropiaRespaldo = "Gineco.RespaldoAutomatico.v1"u8.ToArray();

    private void InicializarRespaldoAutomatico()
    {
        using var comando = Comando("""
            CREATE TABLE IF NOT EXISTS respaldo_automatico(
                id INTEGER PRIMARY KEY CHECK(id=1), carpeta TEXT NOT NULL, clave BLOB NOT NULL,
                ultimo TEXT, error TEXT);
            """, null);
        comando.ExecuteNonQuery();
    }

    /// <summary>Guarda la carpeta y la contraseña del respaldo diario. La contraseña se protege
    /// con DPAPI para la cuenta de Windows actual, de modo que solo esta cuenta puede usarla.</summary>
    internal void ConfigurarRespaldoAutomatico(Medico admin, string carpeta, string clave)
    {
        ExigirAdministrador(admin);
        if (clave.Length < RespaldoCifrado.MinimoClave || string.IsNullOrWhiteSpace(clave))
            throw new ArgumentException($"La contraseña del respaldo debe tener al menos {RespaldoCifrado.MinimoClave} caracteres.");
        if (string.IsNullOrWhiteSpace(carpeta) || !Directory.Exists(carpeta))
            throw new ArgumentException("Elige una carpeta existente para los respaldos automáticos.");
        byte[] protegida = ProtectedData.Protect(Encoding.UTF8.GetBytes(clave), EntropiaRespaldo, DataProtectionScope.CurrentUser);
        using var comando = Comando("""
            INSERT INTO respaldo_automatico(id,carpeta,clave,ultimo,error) VALUES(1,$carpeta,$clave,NULL,NULL)
            ON CONFLICT(id) DO UPDATE SET carpeta=excluded.carpeta, clave=excluded.clave, ultimo=NULL, error=NULL
            """, null, ("$carpeta", Path.GetFullPath(carpeta)), ("$clave", protegida));
        comando.ExecuteNonQuery();
    }

    internal void DesactivarRespaldoAutomatico(Medico admin)
    {
        ExigirAdministrador(admin);
        using var comando = Comando("DELETE FROM respaldo_automatico", null);
        comando.ExecuteNonQuery();
    }

    internal EstadoRespaldoAutomatico? LeerRespaldoAutomatico()
    {
        using var comando = Comando("SELECT carpeta,ultimo,error FROM respaldo_automatico WHERE id=1", null);
        using var lector = comando.ExecuteReader();
        if (!lector.Read()) return null;
        DateTimeOffset? ultimo = lector.IsDBNull(1) ? null
            : DateTimeOffset.Parse(lector.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        return new(lector.GetString(0), ultimo, lector.IsDBNull(2) ? null : lector.GetString(2));
    }

    /// <summary>Crea el respaldo diario si ya pasó la frecuencia. La copia de SQLite se toma en el
    /// hilo de la interfaz (es rápida); el cifrado y la escritura se hacen en segundo plano.</summary>
    internal async Task<ResultadoRespaldoAutomatico> RespaldarAutomaticamente(DateTimeOffset ahora, bool forzar = false)
    {
        string carpeta;
        byte[] protegida;
        using (var comando = Comando("SELECT carpeta,clave,ultimo FROM respaldo_automatico WHERE id=1", null))
        using (var lector = comando.ExecuteReader())
        {
            if (!lector.Read()) return ResultadoRespaldoAutomatico.SinConfigurar;
            carpeta = lector.GetString(0);
            protegida = (byte[])lector[1];
            if (!forzar && !lector.IsDBNull(2) &&
                ahora - DateTimeOffset.Parse(lector.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) < FrecuenciaRespaldo)
                return ResultadoRespaldoAutomatico.NoNecesario;
        }
        byte[]? datos = null;
        try
        {
            datos = CapturarBase();
            var capturados = datos;
            string destino = Path.Combine(carpeta, $"{PrefijoRespaldoAutomatico}{Clinica.HoraHospital(ahora):yyyyMMdd-HHmmss}.ginecorespaldo");
            await Task.Run(() =>
            {
                byte[] clave = ProtectedData.Unprotect(protegida, EntropiaRespaldo, DataProtectionScope.CurrentUser);
                try
                {
                    Directory.CreateDirectory(carpeta);
                    EscribirRespaldo(destino, RespaldoCifrado.Cifrar(capturados, Encoding.UTF8.GetString(clave)));
                }
                finally { CryptographicOperations.ZeroMemory(clave); }
                PodarRespaldosAutomaticos(carpeta);
            });
            RegistrarRespaldoAutomatico(ahora, null);
            return ResultadoRespaldoAutomatico.Creado;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException
            or InvalidDataException or ArgumentException or SqliteException)
        {
            try { RegistrarRespaldoAutomatico(null, "No se pudo crear el respaldo automático. Comprueba la carpeta de destino."); }
            catch (SqliteException) { }
            return ResultadoRespaldoAutomatico.Fallido;
        }
        finally { if (datos is not null) CryptographicOperations.ZeroMemory(datos); }
    }

    private byte[] CapturarBase()
    {
        using var temporal = new BaseTemporal();
        using (var copia = AbrirCopia(temporal.Ruta, SqliteOpenMode.ReadWriteCreate))
        {
            conexion.BackupDatabase(copia);
        }
        return LeerArchivo(temporal.Ruta, RespaldoCifrado.MaximoBytes);
    }

    private void RegistrarRespaldoAutomatico(DateTimeOffset? ultimo, string? error)
    {
        using var comando = Comando(ultimo is null
            ? "UPDATE respaldo_automatico SET error=$error WHERE id=1"
            : "UPDATE respaldo_automatico SET ultimo=$ultimo, error=NULL WHERE id=1", null,
            ("$ultimo", ultimo?.ToString("O", CultureInfo.InvariantCulture)), ("$error", error));
        comando.ExecuteNonQuery();
    }

    private static void PodarRespaldosAutomaticos(string carpeta)
    {
        // El nombre incluye la fecha en formato ordenable, así que el orden alfabético es cronológico.
        foreach (var viejo in Directory.GetFiles(carpeta, PrefijoRespaldoAutomatico + "*.ginecorespaldo")
            .OrderByDescending(ruta => Path.GetFileName(ruta), StringComparer.Ordinal).Skip(RespaldosAutomaticosConservados))
            File.Delete(viejo);
    }
}
