using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Gineco;

internal sealed partial class Archivo : IDisposable
{
    internal const int MinimoClave = 6;
    private const int Iteraciones = 600_000;
    private readonly SqliteConnection conexion;
    private Medico? sesionCompartida;

    internal void EstablecerSesionCompartida(Medico? medico) => sesionCompartida = medico;

    static Archivo() => SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());

    internal Archivo(string ruta)
    {
        conexion = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = ruta, Pooling = false, ForeignKeys = true }.ToString());
        conexion.Open();
        using var comando = Comando("""
            CREATE TABLE IF NOT EXISTS medico(
                exequatur TEXT PRIMARY KEY COLLATE NOCASE, nombre TEXT NOT NULL, admin INTEGER NOT NULL,
                activo INTEGER NOT NULL, sal BLOB NOT NULL, hash BLOB NOT NULL);
            CREATE TABLE IF NOT EXISTS atencion(
                id INTEGER PRIMARY KEY, responsable TEXT NOT NULL, nombre_medico TEXT NOT NULL,
                fecha TEXT NOT NULL, campos TEXT NOT NULL, finalizada INTEGER NOT NULL, version INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS revision(
                id INTEGER PRIMARY KEY, atencion INTEGER NOT NULL REFERENCES atencion(id),
                autor TEXT NOT NULL, fecha TEXT NOT NULL, motivo TEXT NOT NULL, anterior TEXT);
            CREATE TABLE IF NOT EXISTS impresion_historia(
                historia INTEGER PRIMARY KEY REFERENCES atencion(id), version INTEGER NOT NULL);
            """, null);
        comando.ExecuteNonQuery();
        InicializarUsuarios();
        InicializarPerfiles();
        InicializarDerivaciones();
        InicializarRetiros();
        InicializarSincronizacionListado();
        InicializarBorradores();
        InicializarEdiciones();
        InicializarImpresiones();
        InicializarRespaldoAutomatico();
    }

    private SqliteCommand Comando(string sql, SqliteTransaction? transaccion, params (string, object?)[] parametros)
    {
        var comando = conexion.CreateCommand();
        comando.Transaction = transaccion;
        comando.CommandText = sql;
        foreach (var (nombre, valor) in parametros)
            comando.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        return comando;
    }

    internal bool SinCuentas()
    {
        using var comando = Comando("SELECT NOT EXISTS(SELECT 1 FROM medico)", null);
        return (long)comando.ExecuteScalar()! == 1;
    }

    internal void Alta(Medico? autor, string exequatur, string nombre, string clave, string? matricula = null, string especialidad = "")
    {
        ValidarCuenta(exequatur, nombre, clave);
        var sal = RandomNumberGenerator.GetBytes(16);
        using var transaccion = conexion.BeginTransaction();
        if (autor is not null) ExigirAdministradorLocal(autor, transaccion);
        if (ExequaturReservado(exequatur, transaccion))
            throw new InvalidOperationException("El usuario de acceso pertenece a otra cuenta.");
        using var comando = Comando("""
            INSERT INTO medico(exequatur,nombre,admin,activo,sal,hash)
            SELECT $id,$nombre,$inicial,1,$sal,$hash
            WHERE ($inicial=1 AND NOT EXISTS(SELECT 1 FROM medico))
               OR EXISTS(SELECT 1 FROM medico WHERE exequatur=$autor AND admin=1 AND activo=1)
            """, transaccion, ("$id", exequatur), ("$nombre", nombre), ("$inicial", autor is null),
            ("$autor", autor?.Exequatur), ("$sal", sal), ("$hash", Derivar(clave, sal)));
        if (comando.ExecuteNonQuery() != 1) throw new InvalidOperationException("No tienes permiso para crear esta cuenta.");
        GuardarProfesional(exequatur, matricula, especialidad, transaccion);
        transaccion.Commit();
    }

    private static void ValidarCuenta(string exequatur, string nombre, string clave)
    {
        ValidarIdentidad(exequatur, nombre);
        if (clave.Length < MinimoClave)
            throw new ArgumentException($"La contraseña debe tener al menos {MinimoClave} caracteres.");
    }

    private static byte[] Derivar(string clave, byte[] sal) =>
        Rfc2898DeriveBytes.Pbkdf2(clave, sal, Iteraciones, HashAlgorithmName.SHA256, 32);

    internal Medico? Entrar(string exequatur, string nombre, string clave) =>
        Autenticar(exequatur, nombre, clave, null);

    internal Medico? Entrar(string usuario, string clave) => Autenticar(usuario, null, clave, null);

    private Medico? Autenticar(string exequatur, string? nombre, string clave, SqliteTransaction? transaccion)
    {
        using var comando = Comando("SELECT exequatur,nombre,admin,sal,hash,matricula,coalesce(especialidad,'') FROM medico LEFT JOIN profesional ON usuario=exequatur WHERE exequatur=$id AND activo=1",
            transaccion, ("$id", exequatur));
        using var lector = comando.ExecuteReader();
        if (!lector.Read()) return null;
        if (!CryptographicOperations.FixedTimeEquals((byte[])lector[4], Derivar(clave, (byte[])lector[3])) ||
            (nombre is not null && !string.Equals(nombre, lector.GetString(1), StringComparison.OrdinalIgnoreCase))) return null;
        var medico = new Medico(lector.GetString(0), lector.GetString(1), lector.GetBoolean(2)) { Matricula = lector.IsDBNull(5) ? null : lector.GetString(5), Especialidad = lector.GetString(6) };
        lector.Close();
        return medico.ConExequaturesAnteriores(LeerExequaturesAnteriores(medico.Exequatur, transaccion));
    }

    internal List<Medico> UsuariosActivos()
    {
        using var comando = Comando("SELECT exequatur,nombre,admin,matricula,coalesce(especialidad,'') FROM medico LEFT JOIN profesional ON usuario=exequatur WHERE activo=1 ORDER BY nombre,exequatur", null);
        using var lector = comando.ExecuteReader();
        var usuarios = new List<Medico>();
        while (lector.Read())
            usuarios.Add(new(lector.GetString(0), lector.GetString(1), lector.GetBoolean(2)) { Matricula = lector.IsDBNull(3) ? null : lector.GetString(3), Especialidad = lector.GetString(4) });
        return usuarios;
    }

    internal bool RestablecerClave(string exequatur, Medico administrador, string claveAdministrador, string nuevaClave)
    {
        if (nuevaClave.Length < MinimoClave)
            throw new ArgumentException($"La contraseña debe tener al menos {MinimoClave} caracteres.");
        using var transaccion = conexion.BeginTransaction();
        if (Autenticar(administrador.Exequatur, administrador.Nombre, claveAdministrador, transaccion)?.Administrador != true)
            return false;
        bool actualizada = ActualizarClave(exequatur, nuevaClave, transaccion);
        transaccion.Commit();
        return actualizada;
    }

    internal List<Atencion> Listar(Medico usuario)
    {
        var perfiles = LeerPerfilesDeHistorias();
        using var comando = Comando("""
            SELECT id,responsable,nombre_medico,fecha,campos,finalizada,version,
                EXISTS(SELECT 1 FROM impresion_historia i WHERE i.historia=atencion.id AND i.version=atencion.version)
                ,firma.matricula,coalesce(firma.especialidad,'')
            FROM atencion LEFT JOIN firma_profesional firma ON firma.historia=atencion.id
            WHERE (responsable=$autor COLLATE NOCASE OR instr($anteriores, '|' || hex(lower(responsable)) || '|') > 0
                OR $admin=1 OR id IN (SELECT historia FROM derivacion))
              AND NOT EXISTS (SELECT 1 FROM retiro_historia r WHERE r.historia=atencion.id)
              AND NOT EXISTS (SELECT 1 FROM retiro_derivacion r JOIN derivacion d ON d.id=r.derivacion WHERE d.historia=atencion.id)
            ORDER BY fecha DESC,id DESC
            """, null, ("$autor", usuario.Exequatur), ("$anteriores", usuario.ExequaturesAnteriores), ("$admin", usuario.Administrador));
        using var lector = comando.ExecuteReader();
        var historias = new List<Atencion>();
        while (lector.Read())
            historias.Add(new(lector.GetInt64(0), new Medico(lector.GetString(1), lector.GetString(2), false) { Matricula = lector.IsDBNull(8) ? null : lector.GetString(8), Especialidad = lector.GetString(9) },
                lector.GetDateTime(3), JsonSerializer.Deserialize<Dictionary<string, string>>(lector.GetString(4))!,
                lector.GetBoolean(5), lector.GetInt32(6))
            { Perfil = perfiles.GetValueOrDefault(lector.GetInt64(0)), Impresa = lector.GetBoolean(7) });
        return historias;
    }

    internal ResultadoAfiliada BuscarAfiliada(Medico usuario, Identificadores ids)
    {
        if (ids.Vacio) return new([]);
        if (usuario.Administrador) ExigirAdministrador(usuario);
        return Afiliadas.Buscar(Listar(usuario), ids);
    }

    internal List<CandidataAfiliada> BuscarAfiliadasPorNombre(Medico usuario, string texto)
    {
        if (usuario.Administrador) ExigirAdministrador(usuario);
        return BusquedaPorNombre.Buscar(Listar(usuario), texto);
    }

    internal long Guardar(Medico autor, Atencion actual, Atencion? anterior, string motivo)
    {
        actual = actual with { Perfil = actual.Perfil ?? anterior?.Perfil };
        Clinica.Validar(actual.Campos, anterior, actual.Finalizada);
        if (anterior?.Finalizada == true && (!actual.Finalizada || string.IsNullOrWhiteSpace(motivo)))
            throw Clinica.ErrorEnCampo(Editor.CampoMotivoCorreccion, "Escribe el motivo de la corrección de la historia finalizada.");
        using var transaccion = conexion.BeginTransaction();
        var id = anterior is null ? Insertar(autor, actual, transaccion) : Actualizar(autor, actual, anterior, transaccion);
        GuardarPerfilDeHistoria(id, actual, transaccion);
        using var revision = Comando("""
            INSERT INTO revision(atencion,autor,fecha,motivo,anterior) VALUES($id,$autor,$fecha,$motivo,$anterior)
            """, transaccion, ("$id", id), ("$autor", autor.Exequatur), ("$fecha", DateTime.UtcNow),
            ("$motivo", motivo), ("$anterior", anterior is null ? null : JsonSerializer.Serialize(anterior)));
        revision.ExecuteNonQuery();
        EncolarCambio(id, transaccion);
        DescartarBorrador(autor, anterior, transaccion);
        transaccion.Commit();
        return id;
    }

    private long Insertar(Medico autor, Atencion actual, SqliteTransaction transaccion)
    {
        using var comando = Comando("""
            INSERT INTO atencion(responsable,nombre_medico,fecha,campos,finalizada,version)
            VALUES($autor,$nombre,$fecha,$campos,$finalizada,0);
            SELECT last_insert_rowid();
            """, transaccion, ("$autor", autor.Exequatur), ("$nombre", autor.Nombre), ("$fecha", actual.Fecha),
            ("$campos", JsonSerializer.Serialize(actual.Campos)), ("$finalizada", actual.Finalizada));
        long historia = (long)comando.ExecuteScalar()!;
        GuardarFirma(historia, autor, transaccion);
        return historia;
    }

    private long Actualizar(Medico autor, Atencion actual, Atencion anterior, SqliteTransaction transaccion)
    {
        using var comando = Comando("""
            UPDATE atencion SET fecha=$fecha,campos=$campos,finalizada=$finalizada,version=version+1,
                responsable=CASE WHEN finalizada=0 AND id IN (SELECT historia FROM derivacion) THEN $autor ELSE responsable END,
                nombre_medico=CASE WHEN finalizada=0 AND id IN (SELECT historia FROM derivacion) THEN $nombre ELSE nombre_medico END
            WHERE id=$id AND version=$version AND (responsable=$autor COLLATE NOCASE
                OR instr($anteriores, '|' || hex(lower(responsable)) || '|') > 0
                OR $admin=1 OR id IN (SELECT historia FROM derivacion))
              AND NOT EXISTS (SELECT 1 FROM retiro_historia r WHERE r.historia=$id)
              AND NOT EXISTS (SELECT 1 FROM retiro_derivacion r JOIN derivacion d ON d.id=r.derivacion WHERE d.historia=$id)
            """, transaccion, ("$id", anterior.Id), ("$version", anterior.Version), ("$autor", autor.Exequatur),
            ("$admin", autor.Administrador), ("$anteriores", autor.ExequaturesAnteriores), ("$nombre", autor.Nombre),
            ("$fecha", actual.Fecha), ("$campos", JsonSerializer.Serialize(actual.Campos)),
            ("$finalizada", actual.Finalizada));
        if (comando.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("La historia cambió o no tienes acceso. Vuelve al historial.");
        if (!anterior.Finalizada)
        {
            using var derivada = Comando("SELECT EXISTS(SELECT 1 FROM derivacion WHERE historia=$id)", transaccion, ("$id", anterior.Id));
            if ((long)derivada.ExecuteScalar()! == 1) GuardarFirma(anterior.Id, autor, transaccion);
        }
        return anterior.Id;
    }

    public void Dispose() => conexion.Dispose();
}
