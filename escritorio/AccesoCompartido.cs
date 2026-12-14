namespace Gineco;

internal sealed class AccesoCompartido : Form
{
    private readonly CuentasCompartidas cuentas;
    private readonly Archivo? archivo;
    private readonly string? archivoVinculo;
    private readonly TextBox usuario = new() { Width = 352, MaxLength = 80, Name = "exequaturCompartido" };
    private readonly TextBox clave = new() { Width = 264, MaxLength = 256, UseSystemPasswordChar = true, Name = "claveCompartida" };
    private readonly Label estado = Estilo.Texto("", 10);
    private readonly FlowLayoutPanel contenido = Estilo.Columna();
    private readonly FlowLayoutPanel tarjeta = new()
    {
        Name = "tarjetaAcceso",
        AutoSize = true,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        BackColor = Estilo.Papel,
        Padding = new Padding(26, 22, 26, 22),
        Margin = Padding.Empty
    };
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
        ClientSize = new Size(540, archivo is null ? 430 : 620);
        MinimumSize = new Size(490, archivo is null ? 400 : 540);
        StartPosition = FormStartPosition.CenterParent;
        contenido.BackColor = Estilo.Fondo;
        contenido.Padding = new Padding(24, 14, 24, 20);
        Estilo.DibujarTarjeta(tarjeta, Estilo.Principal);
        var servicio = Estilo.Texto("EMERGENCIA GINECOLÓGICA", 9, true);
        servicio.ForeColor = Estilo.Principal;
        servicio.Margin = new Padding(0, 0, 0, 2);
        tarjeta.Controls.Add(servicio);
        var tituloTarjeta = Estilo.Texto(archivo is null ? "Autorización requerida" : "Acceso del personal", 14, true);
        tituloTarjeta.Margin = new Padding(0, 0, 0, 4);
        tarjeta.Controls.Add(tituloTarjeta);
        if (actualizaciones is { Instalada: false })
            tarjeta.Controls.Add(Estilo.Insignia($"Compilación local · v{actualizaciones.Version}", Estilo.FondoInsignia, Estilo.Principal));
        Estilo.Campo(tarjeta, "Usuario de acceso", usuario);
        sugerencias = PrepararSugerencias(sugerir);
        Estilo.CampoClave(tarjeta, "Contraseña", clave, "Contraseña de tu cuenta");
        Estilo.AvisoMayusculas(tarjeta, clave);
        var entrar = Estilo.Boton(archivo is null ? "Autorizar" : "Iniciar sesión", Estilo.Principal);
        entrar.Width = 352;
        entrar.Margin = new Padding(0, 6, 0, 6);
        entrar.Click += async (_, _) => await Ejecutar(Iniciar);
        tarjeta.Controls.Add(entrar);
        estado.MaximumSize = new Size(352, 0);
        estado.AccessibleRole = AccessibleRole.Alert;
        tarjeta.Controls.Add(estado);
        if (archivo is not null) AgregarOpciones(actualizaciones);
        contenido.Controls.Add(tarjeta);
        void CentrarTarjeta() => tarjeta.Margin = new Padding(Math.Max(0, (contenido.ClientSize.Width - contenido.Padding.Horizontal - tarjeta.Width) / 2), 6, 0, 12);
        contenido.SizeChanged += (_, _) => CentrarTarjeta();
        tarjeta.SizeChanged += (_, _) => CentrarTarjeta();
        Controls.Add(contenido);
        Controls.Add(Estilo.Encabezado(Text, archivo is null ? "Usa tu cuenta de administración." : "Usa tu cuenta de Gineco en cualquier puesto."));
        AcceptButton = entrar;
        Shown += (_, _) => { CentrarTarjeta(); usuario.Focus(); };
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
        directorio.Lista.Width = 352;
        tarjeta.Controls.Add(directorio.Lista);
        return directorio;
    }

    private void AgregarOpciones(IActualizaciones? actualizaciones)
    {
        tarjeta.Controls.Add(Estilo.Separador(352, 8));
        var acciones = Estilo.Barra(DockStyle.None);
        acciones.Padding = Padding.Empty;
        acciones.Margin = Padding.Empty;
        acciones.MaximumSize = new Size(358, 0);
        var registrar = Estilo.Boton("Registrarse");
        registrar.Click += async (_, _) => await Ejecutar(async () =>
        {
            if (await GestionarCuentaCompartida.Registrar(this, cuentas, cierre.Token)) Informar("Cuenta registrada. Ya puedes iniciar sesión.", exito: true);
        });
        var recuperar = Estilo.Boton("Olvidé mi contraseña");
        recuperar.Click += (_, _) =>
        {
            if (GestionarCuentaCompartida.Recuperar(this, cuentas, usuario.Text.Trim()))
                Informar("Contraseña actualizada. Ya puedes iniciar sesión.", exito: true);
        };
        acciones.Controls.AddRange([registrar, recuperar]);
        tarjeta.Controls.Add(acciones);
        if (actualizaciones is not null)
        {
            var actualizar = Estilo.Boton($"Actualizaciones · {actualizaciones.Version}");
            actualizar.Margin = new Padding(0, 6, 0, 2);
            actualizar.Click += (_, _) =>
            {
                using var ventana = new VentanaActualizaciones(actualizaciones);
                if (ventana.ShowDialog(this) == DialogResult.OK) Close();
            };
            tarjeta.Controls.Add(actualizar);
        }

        if (archivo!.UsuariosActivos().Any(medico => !medico.Administrador))
        {
            var migrar = Estilo.Boton("Activar mi cuenta médica anterior");
            migrar.Margin = new Padding(0, 4, 0, 2);
            migrar.Click += async (_, _) => await Ejecutar(ActivarCuentaMedica);
            tarjeta.Controls.Add(migrar);
        }

        if (File.Exists(archivoVinculo))
        {
            var vincular = Estilo.Boton("Activar mi cuenta de administrador");
            vincular.Margin = new Padding(0, 4, 0, 2);
            vincular.Click += async (_, _) => await Ejecutar(Vincular);
            tarjeta.Controls.Add(vincular);
        }
    }

    private void Informar(string mensaje, bool exito = false)
    {
        estado.ForeColor = exito ? Estilo.Guardar : Estilo.Peligro;
        estado.Text = mensaje;
    }

    private async Task Iniciar()
    {
        string identificador = usuario.Text.Trim();
        if (identificador.Length is 0 or > 40 || clave.Text.Length == 0)
        {
            Informar("Escribe el usuario de acceso y la contraseña. También puedes elegir tu nombre de la lista.");
            return;
        }
        var sesion = await cuentas.Entrar(identificador, clave.Text, cierre.Token);
        if (sesion is null || archivo is null && !sesion.Medico.Administrador)
        {
            Informar("Verifica el usuario y la contraseña.");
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
            Informar("Escribe el usuario y la contraseña de tu cuenta médica anterior.");
            return;
        }
        var autorizacion = GestionarCuentaCompartida.Autorizar(this, cuentas);
        if (autorizacion is null)
        {
            Informar("La activación requiere autorización de un administrador de Gineco.");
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
            Informar("Introduce las credenciales del administrador de esta PC.");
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
        estado.ForeColor = Estilo.Secundario;
        estado.Text = "Consultando las cuentas de Gineco…";
        try { await accion(); }
        catch (InvalidOperationException error) { Informar(error.Message); }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            Informar("No se pudo consultar el archivo de este puesto. Vuelve a intentarlo.");
        }
        catch (Exception error) when (GestionarCuentaCompartida.FalloDeConexion(error))
        {
            if (!IsDisposed) Informar("No se pudo completar la solicitud. Comprueba la conexión e inténtalo de nuevo.");
        }
        finally { if (!IsDisposed) contenido.Enabled = true; }
    }
}
