namespace Gineco;

internal sealed class AccesoCompartido : Form
{
    private readonly CuentasCompartidas cuentas;
    private readonly Archivo? archivo;
    private readonly string? archivoVinculo;
    private readonly TextBox usuario = new() { Width = 320, MaxLength = 80, Name = "exequaturCompartido" };
    private readonly TextBox clave = new() { Width = 320, MaxLength = 256, UseSystemPasswordChar = true, Name = "claveCompartida" };
    private readonly Label estado = Estilo.Texto("", 10);
    private readonly FlowLayoutPanel contenido = Estilo.Columna();
    private readonly CancellationTokenSource cierre = new();
    private readonly SugerenciasDeAcceso? sugerencias;

    internal SesionCompartida? Sesion { get; private set; }
    internal VerificadorDeClave? Verificador { get; private set; }

    internal AccesoCompartido(CuentasCompartidas cuentas, Archivo? archivo = null, string? archivoVinculo = null,
        Func<string, CancellationToken, Task<IReadOnlyList<SugerenciaCuenta>>>? sugerir = null,
        IActualizaciones? actualizaciones = null)
    {
        this.cuentas = cuentas;
        this.archivo = archivo;
        this.archivoVinculo = archivoVinculo;
        Estilo.Ventana(this);
        Text = archivo is null ? "Autorizar como administrador" : "Iniciar sesión en Gineco";
        ClientSize = new Size(485, 520);
        StartPosition = FormStartPosition.CenterParent;
        contenido.Padding = new Padding(24, 10, 24, 20);
        Estilo.Campo(contenido, "Usuario de acceso", usuario);
        sugerencias = PrepararSugerencias(sugerir);
        Estilo.Campo(contenido, "Contraseña", clave);
        var entrar = Estilo.Boton(archivo is null ? "Autorizar" : "Iniciar sesión", Estilo.Principal);
        entrar.Click += async (_, _) => await Ejecutar(Iniciar);
        contenido.Controls.Add(entrar);
        estado.MaximumSize = new Size(380, 0);
        estado.AccessibleRole = AccessibleRole.Alert;
        contenido.Controls.Add(estado);
        if (archivo is not null) AgregarOpciones(actualizaciones);
        Controls.Add(contenido);
        Controls.Add(Estilo.Encabezado(Text, archivo is null ? "Usa tu cuenta de administración." : "Usa tu cuenta de Gineco en cualquier puesto."));
        AcceptButton = entrar;
        Shown += (_, _) => usuario.Focus();
        FormClosed += (_, _) => cierre.Cancel();
        Disposed += (_, _) =>
        {
            sugerencias?.Dispose();
            cierre.Dispose();
        };
    }

    private SugerenciasDeAcceso? PrepararSugerencias(
        Func<string, CancellationToken, Task<IReadOnlyList<SugerenciaCuenta>>>? sugerir)
    {
        if (archivo is null && sugerir is null) return null;
        usuario.PlaceholderText = "Escribe tu usuario o busca por nombre";
        sugerir ??= cuentas.PuedeSugerir ? cuentas.Sugerir : null;
        var directorio = new SugerenciasDeAcceso(usuario, clave, () => archivo?.SugerenciasLocales() ?? [], sugerir);
        contenido.Controls.Add(directorio.Lista);
        return directorio;
    }

    private void AgregarOpciones(IActualizaciones? actualizaciones)
    {
        var acciones = Estilo.Barra(DockStyle.None);
        acciones.Padding = new Padding(0, 10, 0, 0);
        var registrar = Estilo.Boton("Registrarse");
        registrar.Click += async (_, _) => await Ejecutar(async () =>
        {
            if (await GestionarCuentaCompartida.Registrar(this, cuentas, cierre.Token)) estado.Text = "Cuenta registrada. Ya puedes iniciar sesión.";
        });
        var recuperar = Estilo.Boton("Olvidé mi contraseña");
        recuperar.Click += (_, _) =>
        {
            if (GestionarCuentaCompartida.Recuperar(this, cuentas, usuario.Text.Trim()))
                estado.Text = "Contraseña actualizada. Ya puedes iniciar sesión.";
        };
        acciones.Controls.AddRange([registrar, recuperar]);
        contenido.Controls.Add(acciones);
        if (actualizaciones is not null)
        {
            var actualizar = Estilo.Boton($"Actualizaciones · {actualizaciones.Version}");
            actualizar.Click += (_, _) =>
            {
                using var ventana = new VentanaActualizaciones(actualizaciones);
                if (ventana.ShowDialog(this) == DialogResult.OK) Close();
            };
            contenido.Controls.Add(actualizar);
        }

        if (archivo!.UsuariosActivos().Any(medico => !medico.Administrador))
        {
            var migrar = Estilo.Boton("Activar mi cuenta médica anterior");
            migrar.Click += async (_, _) => await Ejecutar(ActivarCuentaMedica);
            contenido.Controls.Add(migrar);
        }

        if (File.Exists(archivoVinculo))
        {
            var vincular = Estilo.Boton("Activar mi cuenta de administrador");
            vincular.Click += async (_, _) => await Ejecutar(Vincular);
            contenido.Controls.Add(vincular);
        }
    }

    private async Task Iniciar()
    {
        string identificador = usuario.Text.Trim();
        if (identificador.Length is 0 or > 40 || clave.Text.Length == 0)
        {
            estado.Text = "Escribe el usuario de acceso y la contraseña. También puedes elegir tu nombre de la lista.";
            return;
        }
        var sesion = await cuentas.Entrar(identificador, clave.Text, cierre.Token);
        if (sesion is null || archivo is null && !sesion.Medico.Administrador)
        {
            estado.Text = "Verifica el usuario y la contraseña.";
            return;
        }
        if (archivo is not null)
        {
            try { archivo.RecordarCuentaCompartida(sesion.Medico); }
            catch (Microsoft.Data.Sqlite.SqliteException) { }
            sesion = sesion with { Medico = archivo.IncorporarNombresAnterioresLocales(sesion.Medico) };
        }
        Sesion = sesion;
        Verificador = VerificadorDeClave.Crear(clave.Text);
        DialogResult = DialogResult.OK;
    }

    private async Task ActivarCuentaMedica()
    {
        if (archivo!.Entrar(usuario.Text.Trim(), clave.Text) is not { Administrador: false } medico)
        {
            estado.Text = "Escribe el usuario y la contraseña de tu cuenta médica anterior.";
            return;
        }
        var autorizacion = GestionarCuentaCompartida.Autorizar(this, cuentas);
        if (autorizacion is null)
        {
            estado.Text = "La activación requiere autorización de un administrador de Gineco.";
            return;
        }
        await GestionarCuentaCompartida.ActivarMedico(archivo, cuentas, autorizacion, medico, clave.Text, cierre.Token);
        await Iniciar();
    }

    private async Task Vincular()
    {
        var candidato = archivo!.UsuariosActivos().FirstOrDefault(medico => medico.Administrador &&
            string.Equals(medico.Exequatur, usuario.Text.Trim(), StringComparison.OrdinalIgnoreCase));
        if (candidato is null || archivo.Entrar(candidato.Exequatur, candidato.Nombre, clave.Text) is not { Administrador: true } admin)
        {
            estado.Text = "Introduce las credenciales del administrador de esta PC.";
            return;
        }
        var codigo = (await File.ReadAllTextAsync(archivoVinculo!, cierre.Token)).Trim();
        await cuentas.Vincular(admin, clave.Text, codigo, cierre.Token);
        File.Delete(archivoVinculo!);
        await Iniciar();
    }

    private async Task Ejecutar(Func<Task> accion)
    {
        sugerencias?.Limpiar();
        contenido.Enabled = false;
        estado.Text = "Consultando las cuentas de Gineco…";
        try { await accion(); }
        catch (InvalidOperationException error) { estado.Text = error.Message; }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            estado.Text = "No se pudo consultar el archivo de este puesto. Vuelve a intentarlo.";
        }
        catch (Exception error) when (GestionarCuentaCompartida.FalloDeConexion(error))
        {
            if (!IsDisposed) estado.Text = "No se pudo completar la solicitud. Comprueba la conexión e inténtalo de nuevo.";
        }
        finally { if (!IsDisposed) contenido.Enabled = true; }
    }
}
