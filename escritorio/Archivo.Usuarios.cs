using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace Gineco;

internal sealed partial class Archivo
{
    private void InicializarUsuarios()
    {
        using var comando = Comando("""
            CREATE TABLE IF NOT EXISTS medico_exequatur_anterior(
                exequatur TEXT PRIMARY KEY COLLATE NOCASE,
                titular TEXT NOT NULL COLLATE NOCASE REFERENCES medico(exequatur) ON UPDATE CASCADE);
            CREATE INDEX IF NOT EXISTS medico_exequatur_titular ON medico_exequatur_anterior(titular);
            """, null);
        comando.ExecuteNonQuery();
    }

    internal IReadOnlyList<Medico> ListarUsuarios(Medico administrador)
    {
        ExigirAdministradorLocal(administrador);
        return UsuariosActivos();
    }

    internal void EditarUsuario(Medico administrador, string actual, string nuevo, string nombre)
    {
        nuevo = nuevo.Trim();
        nombre = nombre.Trim();
        ValidarIdentidad(nuevo, nombre);
        using var transaccion = conexion.BeginTransaction();
        ExigirAdministradorLocal(administrador, transaccion);
        if (ExequaturReservado(nuevo, transaccion, actual))
            throw new InvalidOperationException("El exequátur pertenece a otra cuenta.");
        ReservarExequaturAnterior(actual, nuevo, transaccion);
        using var comando = Comando("""
            UPDATE medico SET exequatur=$nuevo,nombre=$nombre WHERE exequatur=$actual AND activo=1
            """, transaccion, ("$nuevo", nuevo), ("$nombre", nombre), ("$actual", actual));
        ExigirCuentaActiva(comando.ExecuteNonQuery() == 1);
        transaccion.Commit();
    }

    internal void CambiarClaveUsuario(Medico administrador, string exequatur, string clave)
    {
        if (clave.Length is < MinimoClave or > 256)
            throw new ArgumentException($"La contraseña debe tener entre {MinimoClave} y 256 caracteres.");
        using var transaccion = conexion.BeginTransaction();
        ExigirAdministradorLocal(administrador, transaccion);
        ExigirCuentaActiva(ActualizarClave(exequatur, clave, transaccion));
        transaccion.Commit();
    }

    private void ExigirAdministradorLocal(Medico usuario, SqliteTransaction? transaccion = null)
    {
        if (sesionCompartida is not null)
            throw new InvalidOperationException("Administra las cuentas compartidas desde el servidor.");
        ExigirAdministrador(usuario, transaccion);
    }

    private static void ExigirCuentaActiva(bool existe)
    {
        if (!existe) throw new InvalidOperationException("La cuenta seleccionada ya no está disponible.");
    }

    private static void ValidarIdentidad(string exequatur, string nombre)
    {
        if (string.IsNullOrWhiteSpace(exequatur) || exequatur.Length > 40 ||
            string.IsNullOrWhiteSpace(nombre) || nombre.Length > 300)
            throw new ArgumentException("Introduce un nombre de hasta 300 caracteres y un exequátur de hasta 40 caracteres.");
    }

    private bool ExequaturReservado(string nuevo, SqliteTransaction transaccion, string? actual = null)
    {
        using var comando = Comando("""
            SELECT EXISTS(SELECT 1 FROM medico WHERE exequatur=$nuevo AND exequatur IS NOT $actual)
                OR EXISTS(SELECT 1 FROM medico_exequatur_anterior WHERE exequatur=$nuevo AND titular IS NOT $actual)
            """, transaccion, ("$nuevo", nuevo), ("$actual", actual));
        return (long)comando.ExecuteScalar()! == 1;
    }

    private void ReservarExequaturAnterior(string actual, string nuevo, SqliteTransaction transaccion)
    {
        using var comando = Comando("""
            INSERT OR IGNORE INTO medico_exequatur_anterior(exequatur,titular)
            SELECT exequatur,exequatur FROM medico WHERE exequatur=$actual AND activo=1 AND exequatur <> $nuevo;
            DELETE FROM medico_exequatur_anterior WHERE exequatur=$nuevo AND titular=$actual;
            """, transaccion, ("$actual", actual), ("$nuevo", nuevo));
        comando.ExecuteNonQuery();
    }

    private List<string> LeerExequaturesAnteriores(string exequatur, SqliteTransaction? transaccion)
    {
        using var comando = Comando("SELECT exequatur FROM medico_exequatur_anterior WHERE titular=$id ORDER BY exequatur",
            transaccion, ("$id", exequatur));
        using var lector = comando.ExecuteReader();
        var anteriores = new List<string>();
        while (lector.Read()) anteriores.Add(lector.GetString(0));
        return anteriores;
    }

    private bool ActualizarClave(string exequatur, string clave, SqliteTransaction transaccion)
    {
        var sal = RandomNumberGenerator.GetBytes(16);
        using var comando = Comando("UPDATE medico SET sal=$sal,hash=$hash WHERE exequatur=$id AND activo=1",
            transaccion, ("$sal", sal), ("$hash", Derivar(clave, sal)), ("$id", exequatur));
        return comando.ExecuteNonQuery() == 1;
    }
}
