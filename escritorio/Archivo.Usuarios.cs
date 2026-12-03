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
            CREATE TABLE IF NOT EXISTS profesional(usuario TEXT PRIMARY KEY COLLATE NOCASE REFERENCES medico(exequatur) ON UPDATE CASCADE,
                matricula TEXT NOT NULL, especialidad TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS firma_profesional(historia INTEGER PRIMARY KEY REFERENCES atencion(id), matricula TEXT NOT NULL, especialidad TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS acceso_reciente(usuario TEXT PRIMARY KEY COLLATE NOCASE, nombre TEXT NOT NULL, fecha TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS cuenta_medica_vinculada(
                usuario TEXT PRIMARY KEY COLLATE NOCASE REFERENCES medico(exequatur) ON UPDATE CASCADE,
                alias_compartido TEXT NOT NULL COLLATE NOCASE);
            CREATE UNIQUE INDEX IF NOT EXISTS medico_administrador_unico ON medico(admin) WHERE admin=1 AND activo=1;
            CREATE INDEX IF NOT EXISTS medico_exequatur_titular ON medico_exequatur_anterior(titular);
            """, null);
        comando.ExecuteNonQuery();
    }

    internal void RecordarCuentaCompartida(Medico medico)
    {
        using var transaccion = conexion.BeginTransaction();
        using var orden = Comando("""
            DELETE FROM acceso_reciente WHERE instr($anteriores, '|' || hex(lower(usuario)) || '|') > 0;
            INSERT INTO acceso_reciente(usuario,nombre,fecha) VALUES($usuario,$nombre,$fecha)
            ON CONFLICT(usuario) DO UPDATE SET usuario=excluded.usuario,nombre=excluded.nombre,fecha=excluded.fecha;
            DELETE FROM acceso_reciente WHERE usuario IN
                (SELECT usuario FROM acceso_reciente ORDER BY fecha DESC,usuario LIMIT -1 OFFSET 50);
            """, transaccion, ("$usuario", medico.Exequatur), ("$nombre", medico.Nombre),
            ("$fecha", DateTime.UtcNow), ("$anteriores", medico.ExequaturesAnteriores));
        orden.ExecuteNonQuery();
        transaccion.Commit();
    }

    internal IReadOnlyList<SugerenciaCuenta> SugerenciasLocales()
    {
        using var orden = Comando("""
            SELECT usuario,nombre FROM acceso_reciente ORDER BY fecha DESC,usuario
            """, null);
        using var lector = orden.ExecuteReader();
        var cuentas = new List<SugerenciaCuenta>();
        while (lector.Read()) cuentas.Add(new(lector.GetString(0), lector.GetString(1)));
        lector.Close();
        using var anteriores = Comando("""
            SELECT exequatur,nombre FROM medico WHERE activo=1 AND NOT EXISTS (
                SELECT 1 FROM cuenta_medica_vinculada WHERE usuario=medico.exequatur)
            ORDER BY nombre,exequatur
            """, null);
        using var lectorAnterior = anteriores.ExecuteReader();
        while (lectorAnterior.Read()) cuentas.Add(new(lectorAnterior.GetString(0), lectorAnterior.GetString(1)));
        return cuentas;
    }

    internal void ConservarCuentaMedicaVinculada(Medico medico)
    {
        using var guardar = Comando("""
            INSERT INTO cuenta_medica_vinculada(usuario,alias_compartido)
            SELECT exequatur,exequatur FROM medico WHERE exequatur=$usuario AND activo=1 AND admin=0
            ON CONFLICT(usuario) DO NOTHING
            """, null, ("$usuario", medico.Exequatur));
        guardar.ExecuteNonQuery();
    }

    internal Medico IncorporarNombresAnterioresLocales(Medico cuenta)
    {
        using var comando = Comando("""
            SELECT anterior.exequatur
            FROM cuenta_medica_vinculada vinculo
            JOIN medico_exequatur_anterior anterior ON anterior.titular=vinculo.usuario
            WHERE vinculo.alias_compartido=$usuario
                OR instr($anteriores, '|' || hex(lower(vinculo.alias_compartido)) || '|') > 0
            """, null, ("$usuario", cuenta.Exequatur), ("$anteriores", cuenta.ExequaturesAnteriores));
        using var lector = comando.ExecuteReader();
        var anteriores = new List<string>();
        while (lector.Read()) anteriores.Add(lector.GetString(0));
        return cuenta.ConExequaturesAnteriores(anteriores);
    }

    internal IReadOnlyList<Medico> ListarUsuarios(Medico administrador)
    {
        ExigirAdministradorLocal(administrador);
        return UsuariosActivos();
    }

    internal void EditarUsuario(Medico administrador, string actual, string nuevo, string nombre, string? matricula = null, string especialidad = "")
    {
        nuevo = nuevo.Trim();
        nombre = nombre.Trim();
        ValidarIdentidad(nuevo, nombre);
        using var transaccion = conexion.BeginTransaction();
        ExigirAdministradorLocal(administrador, transaccion);
        if (ExequaturReservado(nuevo, transaccion, actual))
            throw new InvalidOperationException("El usuario de acceso pertenece a otra cuenta.");
        ReservarExequaturAnterior(actual, nuevo, transaccion);
        using var comando = Comando("""
            UPDATE medico SET exequatur=$nuevo,nombre=$nombre WHERE exequatur=$actual AND activo=1
            """, transaccion, ("$nuevo", nuevo), ("$nombre", nombre), ("$actual", actual));
        ExigirCuentaActiva(comando.ExecuteNonQuery() == 1);
        GuardarProfesional(nuevo, matricula, especialidad, transaccion);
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

    private void GuardarProfesional(string usuario, string? matricula, string especialidad, SqliteTransaction tx)
    {
        if (matricula is null) return;
        if (string.IsNullOrWhiteSpace(matricula) || matricula.Length > 40 || especialidad.Length > 300)
            throw new ArgumentException("Verifica el exequátur y la especialidad.");
        using var guardar = Comando("""
            INSERT INTO profesional VALUES($usuario,$matricula,$especialidad)
            ON CONFLICT(usuario) DO UPDATE SET matricula=excluded.matricula,especialidad=excluded.especialidad
            """, tx, ("$usuario", usuario), ("$matricula", matricula.Trim()), ("$especialidad", especialidad.Trim()));
        guardar.ExecuteNonQuery();
    }

    private void GuardarFirma(long historia, Medico medico, SqliteTransaction tx)
    {
        using var guardar = Comando("INSERT OR REPLACE INTO firma_profesional VALUES($id,$matricula,$especialidad)",
            tx, ("$id", historia), ("$matricula", medico.MatriculaVisible), ("$especialidad", medico.Especialidad));
        guardar.ExecuteNonQuery();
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
