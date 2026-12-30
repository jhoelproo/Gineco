using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Velopack;

namespace Gineco;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        VelopackApp.Build().SetAutoApplyOnStartup(!VentanasSimultaneas.HayOtras()).Run();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        ApplicationConfiguration.Initialize();
        var carpeta = RegistroDiagnostico.CarpetaPorDefecto;
        InstalarManejadoresGlobales(carpeta);
        try
        {
            Directory.CreateDirectory(carpeta);
            string baseClinica = Path.Combine(carpeta, "historias.sqlite3");
            ProteccionLocal.Proteger(carpeta, baseClinica);
            using var archivo = new Archivo(baseClinica);
            using var cuentas = CuentasCompartidas.DelHospital();
            IniciarCompartido(archivo, new Actualizaciones(), cuentas, Path.Combine(carpeta, "vinculo-cuentas.dat"), EnlaceAdmision.DesdeEstacion);
        }
        catch (Exception error) when (error is IOException or SqliteException or UnauthorizedAccessException)
        {
            RegistroDiagnostico.Registrar(carpeta, error, "Arranque");
            MessageBox.Show("No se pudo abrir el archivo clínico local.", Clinica.Titulo, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    internal const string MensajeFalloInesperado =
        "Ocurrió un problema inesperado. Si tenías una historia abierta, el borrador recuperable se conserva al volver a abrirla.";

    private static void InstalarManejadoresGlobales(string carpeta)
    {
        Application.ThreadException += (_, evento) => ManejarFalloInterfaz(carpeta, evento.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, evento) => ManejarFalloDominio(carpeta, evento.ExceptionObject);
    }

    internal static void ManejarFalloInterfaz(string carpeta, Exception? error, Action<string>? avisar = null)
    {
        RegistroDiagnostico.Registrar(carpeta, error, "Interfaz");
        (avisar ?? MostrarAvisoFallo)(MensajeFalloInesperado);
    }

    internal static void ManejarFalloDominio(string carpeta, object? error) =>
        RegistroDiagnostico.Registrar(carpeta, error as Exception, "Dominio");

    private static void MostrarAvisoFallo(string mensaje) =>
        MessageBox.Show(mensaje, Clinica.Titulo, MessageBoxButtons.OK, MessageBoxIcon.Warning);

    internal static void IniciarCompartido(Archivo archivo, IActualizaciones? actualizaciones, CuentasCompartidas cuentas,
        string? vinculo = null, Func<HttpClient?>? conectar = null)
    {
        while (true)
        {
            using var acceso = new AccesoCompartido(cuentas, archivo, vinculo, actualizaciones: actualizaciones);
            acceso.ShowDialog();
            if (acceso.Sesion is not { } sesion) return;
            archivo.EstablecerSesionCompartida(sesion.Medico);
            try
            {
                var verificador = acceso.Verificador;
                using var historias = new Historias(archivo, sesion.Medico, conectar, actualizaciones: actualizaciones, cuentasCompartidas: cuentas,
                    verificarClave: verificador is null ? null : verificador.Comprobar);
                Application.Run(historias);
                if (!historias.CambioDeMedico) return;
            }
            finally { archivo.EstablecerSesionCompartida(null); }
        }
    }

    internal static void Iniciar(Archivo archivo, IActualizaciones? actualizaciones, Func<HttpClient?>? conectar = null)
    {
        if (archivo.SinCuentas())
        {
            using var alta = new Cuenta("Crear administrador");
            if (alta.ShowDialog() != DialogResult.OK) return;
            archivo.Alta(null, alta.Exequatur, alta.Nombre, alta.Clave, alta.Matricula, alta.Especialidad);
        }
        while (true)
        {
            using var acceso = new Cuenta("Iniciar sesión", archivo);
            if (acceso.ShowDialog() != DialogResult.OK) return;
            var usuario = archivo.Entrar(acceso.Exequatur, acceso.Clave);
            if (usuario is not null)
            {
                var cuenta = usuario;
                using var historias = new Historias(archivo, usuario, conectar, actualizaciones: actualizaciones,
                    verificarClave: clave => archivo.Entrar(cuenta.Exequatur, clave) is not null);
                Application.Run(historias);
                if (!historias.CambioDeMedico) return;
                continue;
            }
            MessageBox.Show("Verifica el usuario de acceso y la contraseña.", Clinica.Titulo, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}

internal sealed class Cuenta : Form
{
    private readonly TextBox exequatur = new() { MaxLength = 40, Width = 320 };
    private readonly TextBox nombre = new() { MaxLength = 300, Width = 320 };
    private readonly TextBox clave = new() { UseSystemPasswordChar = true, Width = 320 };
    internal string Exequatur => exequatur.Text.Trim();
    internal string Nombre => nombre.Text.Trim();
    private readonly TextBox matricula = new() { Width = 320, MaxLength = 40 };
    private readonly TextBox especialidad = new() { Width = 320, MaxLength = 300 };
    internal string Matricula => matricula.Text.Trim();
    internal string Especialidad => especialidad.Text.Trim();
    internal string Clave => clave.Text;

    internal Cuenta(string titulo, Archivo? archivo = null)
    {
        Estilo.Ventana(this);
        Text = titulo;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(445, 470);
        matricula.Name = "matriculaProfesional";
        nombre.Name = "nombreCuenta";
        exequatur.Name = "exequaturCuenta";
        clave.Name = "claveCuenta";
        var campos = Estilo.Columna();
        campos.Padding = new Padding(24, 10, 24, 18);
        if (archivo is not null) campos.Controls.Add(CrearNavegacion(archivo));
        Estilo.Campo(campos, "Usuario de acceso", exequatur);
        if (archivo is null)
        {
            Estilo.Campo(campos, "Nombre completo", nombre);
            Estilo.Campo(campos, "Exequátur", matricula);
            Estilo.Campo(campos, "Especialidad", especialidad);
        }
        Estilo.Campo(campos, "Contraseña", clave);
        Estilo.AvisoMayusculas(campos, clave);
        var aceptar = Estilo.Boton(archivo is null ? "Guardar cuenta" : "Continuar", Estilo.Principal);
        aceptar.Click += (_, _) => ValidarAcceso(archivo is not null);
        campos.Controls.Add(aceptar);
        if (archivo is not null)
        {
            ConfigurarSugerencias(archivo.UsuariosActivos());
            var recuperar = Estilo.Boton("Olvidé mi contraseña");
            recuperar.Click += (_, _) =>
            {
                using var dialogo = new RecuperarCuenta(archivo, Exequatur);
                dialogo.ShowDialog(this);
            };
            campos.Controls.Add(recuperar);
        }
        AcceptButton = aceptar;
        Shown += (_, _) => (archivo is null ? nombre : exequatur).Focus();
        Controls.Add(campos);
        Controls.Add(Estilo.Encabezado(titulo, archivo is null ? "Registra el acceso y los datos profesionales del médico." : "Emergencia ginecológica"));
    }

    private void ValidarAcceso(bool inicioSesion)
    {
        if ((inicioSesion || (Matricula.Length > 0 && Nombre.Length > 0)) && Exequatur.Length > 0 && Clave.Length >= Archivo.MinimoClave)
            DialogResult = DialogResult.OK;
        else MessageBox.Show(this, $"Completa los campos. La contraseña debe tener al menos {Archivo.MinimoClave} caracteres.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private FlowLayoutPanel CrearNavegacion(Archivo archivo)
    {
        var opciones = new FlowLayoutPanel { AutoSize = true };
        opciones.Controls.Add(NuevaOpcionActiva());
        var registro = Estilo.Boton("Registrarse");
        registro.Click += (_, _) =>
        {
            using var dialogo = new Registro(archivo);
            if (dialogo.ShowDialog(this) != DialogResult.OK) return;
            ConfigurarSugerencias(archivo.UsuariosActivos());
            clave.Clear();
            MessageBox.Show(this, "Cuenta registrada. Ya puedes iniciar sesión.", this.Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            exequatur.Focus();
        };
        opciones.Controls.Add(registro);
        return opciones;
    }

    private void ConfigurarSugerencias(List<Medico> usuarios)
    {
        Sugerir(exequatur, usuarios.Select(usuario => usuario.Exequatur));
    }

    private static void Sugerir(TextBox campo, IEnumerable<string> opciones)
    {
        var sugerencias = new AutoCompleteStringCollection();
        sugerencias.AddRange(opciones.ToArray());
        campo.AutoCompleteCustomSource = sugerencias;
        campo.AutoCompleteSource = AutoCompleteSource.CustomSource;
        campo.AutoCompleteMode = AutoCompleteMode.Suggest;
    }

    private static Button NuevaOpcionActiva()
    {
        var boton = Estilo.Boton("Iniciar sesión");
        boton.Enabled = false;
        return boton;
    }
}

internal sealed partial class Historias : Form
{
    private readonly Archivo archivo;
    private readonly Medico usuario;
    private readonly CuentasCompartidas? cuentasCompartidas;
    private readonly DataGridView lista = Estilo.Tabla("Historias clínicas de pacientes");
    private readonly Label bandejaVacia = Estilo.MensajeVacio("");
    private readonly Label siguientePaso = Estilo.MensajeVacio("");
    private readonly Panel zonaVacia = new() { Dock = DockStyle.Fill, BackColor = Estilo.Papel, Name = "zonaVacia" };
    private readonly Label resultados = Estilo.Texto("", 10);
    private readonly Button abrir = Estilo.Boton("Abrir historia", Estilo.Principal);
    private readonly Button exportar = Estilo.Boton("Exportar PDF");
    private readonly Button imprimir = Estilo.Boton("Imprimir");
    private readonly Button indicaciones = Estilo.Boton("Indicaciones");
    private readonly Button retirar = Estilo.BotonPeligro("Eliminar del listado");
    private readonly TextBox buscar = new() { PlaceholderText = "Nombre, cédula o NSS  (Ctrl+F)", Width = 240 };
    private List<Atencion> atenciones = [];
    internal bool CambioDeMedico { get; private set; }

    internal Historias(Archivo archivo, Medico usuario, Func<HttpClient?>? conectar = null,
        System.Drawing.Printing.PrinterSettings? impresora = null, IActualizaciones? actualizaciones = null,
        CuentasCompartidas? cuentasCompartidas = null, Action<string>? avisarEdicion = null,
        Func<string, bool>? verificarClave = null, TimeSpan? limiteInactividad = null, DetectorDeActividad? detectorActividad = null)
    {
        this.archivo = archivo;
        this.usuario = usuario;
        this.cuentasCompartidas = cuentasCompartidas;
        this.avisarEdicion = avisarEdicion;
        this.impresora = impresora;
        Estilo.Ventana(this);
        Text = "Historias clínicas";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1020, 650);
        MinimumSize = new Size(820, 620);

        var cabecera = CrearCabecera(verificarClave is not null);
        var acciones = Estilo.Barra(DockStyle.Top);
        var nueva = Estilo.Boton("Nueva historia", Estilo.Principal);
        nueva.Click += (_, _) => Editar(null);
        acciones.Controls.Add(nueva);
        ayudas.SetToolTip(nueva, "Crear una historia clínica (Ctrl+N)");
        Button? configuracion = null;
        if (usuario.Administrador)
        {
            var alta = Estilo.Boton("Registrar médico");
            alta.Click += async (_, _) => await Alta(alta);
            acciones.Controls.Add(alta);
            ayudas.SetToolTip(alta, "Crear la cuenta de un médico");
            configuracion = Estilo.Boton("Configuración");
            configuracion.Click += (_, _) => Configurar();
            ayudas.SetToolTip(configuracion, "Administrar perfiles clínicos, sugerencias, respaldos y usuarios");
        }
        var barraSuperior = CrearBarraSuperior(acciones, configuracion, actualizaciones);
        var pie = CrearPie();
        retirar.Click += (_, _) => RetirarSeleccion();
        abrir.Click += (_, _) => AbrirSeleccion();
        imprimir.Click += (_, _) => { if (Seleccion?.Atencion is { } a) Imprimir(a); };
        exportar.Click += (_, _) => { if (Seleccion?.Atencion is { } a) Exportar(a); };
        indicaciones.Click += (_, _) => { if (Seleccion?.Atencion is { } a) ExportarIndicaciones(a); };
        ConfigurarLista();
        PrepararMenuHistoria();
        lista.CellDoubleClick += (_, evento) => { if (evento.RowIndex >= 0) AbrirSeleccion(); };
        lista.KeyDown += AbrirConTeclado;
        lista.SelectionChanged += (_, _) => ActualizarAcciones();
        buscar.TextChanged += (_, _) => Filtrar();
        PrepararAtajos();

        var marco = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18, 6, 18, 6) };
        marco.Controls.Add(lista);
        marco.Controls.Add(PrepararZonaVacia());
        Controls.Add(marco);
        Controls.Add(CrearFiltros());
        Controls.Add(CrearResumenSeleccion());
        Controls.Add(CrearAvisoGuardado());
        Controls.Add(pie);
        Controls.Add(barraSuperior);
        Controls.Add(CrearBannerSeguridad());
        Controls.Add(cabecera);
        PrepararRecepcion(estadoConexion, conectar);
        PrepararRespaldoAutomatico();
        PrepararSeguimientoImpresion();
        PrepararBloqueo(verificarClave, limiteInactividad, detectorActividad);
        Recargar();
    }

    private void AbrirConTeclado(object? remitente, KeyEventArgs evento)
    {
        if (evento.KeyCode != Keys.Enter) return;
        evento.Handled = true;
        evento.SuppressKeyPress = true;
        AbrirSeleccion();
    }

    private void ConfigurarLista()
    {
        Estilo.PresentarTabla(lista);
        lista.ReadOnly = true;
        lista.RowTemplate.Height = 46;
        lista.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        var paciente = new DataGridViewTextBoxColumn { HeaderText = "Paciente", DataPropertyName = nameof(FilaHistoria.Nombre), FillWeight = 46, MinimumWidth = 160 };
        paciente.DefaultCellStyle.Font = Estilo.LetraFecha;
        lista.Columns.Add(paciente);
        lista.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Cédula", DataPropertyName = nameof(FilaHistoria.Cedula), FillWeight = 16, MinimumWidth = 114 });
        lista.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Fecha y hora", DataPropertyName = nameof(FilaHistoria.Fecha), FillWeight = 25, MinimumWidth = 184 });
        lista.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Admisión", DataPropertyName = nameof(FilaHistoria.Visita), FillWeight = 13, MinimumWidth = 104 });
        lista.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Estado", DataPropertyName = nameof(FilaHistoria.Estado), FillWeight = 22, MinimumWidth = 138 });
        lista.CellFormatting += ColorearEstado;
        lista.CellPainting += PintarCeldaBandeja;
        lista.RowPostPaint += PintarLlegadaReciente;
    }

    private static void Accion(Control panel, string texto, Action ejecutar, Color? color = null)
    {
        var boton = Estilo.Boton(texto, color);
        boton.Click += (_, _) => ejecutar();
        panel.Controls.Add(boton);
    }

    /// <summary>Paciente sobre la que actúan los botones: siempre una fila resaltada, nunca una que
    /// conserve el foco sin estar seleccionada.</summary>
    private FilaHistoria? Seleccion => lista.SelectedRows.Count switch
    {
        0 => null,
        1 => lista.SelectedRows[0].DataBoundItem as FilaHistoria,
        _ => (lista.CurrentRow is { Selected: true } actual ? actual : lista.SelectedRows[0]).DataBoundItem as FilaHistoria
    };

    private void ActualizarAcciones()
    {
        bool individual = lista.SelectedRows.Count == 1;
        var fila = Seleccion;
        abrir.Enabled = individual && PuedeAbrir(fila);
        exportar.Enabled = individual && fila?.Atencion is not null;
        imprimir.Enabled = individual && fila?.Atencion?.Finalizada == true;
        indicaciones.Enabled = individual && fila?.Atencion?.Finalizada == true;
        imprimir.Text = fila?.Impresion == EstadoTrabajoImpresion.Error ? "Reintentar impresión" : "Imprimir";
        retirar.Enabled = fila is not null;
        ActualizarResumenSeleccion(fila, lista.SelectedRows.Count);
    }

    private bool PuedeAbrir(FilaHistoria? fila) => fila is not null && (fila.Admision?.SoloRemota != true || enlace is not null);

    private async void AbrirSeleccion()
    {
        var fila = Seleccion;
        if (fila is null) return;
        if (fila.Admision is { SoloRemota: true } remota)
        {
            if (enlace is not null) await MostrarEdicionEnOtroPuesto(remota.Id);
            return;
        }
        if (!abriendoEditor) origenDelTitulo = NombreEnPantalla();
        await AbrirEditor(() => fila.Atencion ?? archivo.AbrirDerivacion(fila.Admision!.Id, usuario), fila.Clave, fila.Admision?.Id);
    }

    /// <summary>Lugar que ocupa en la pantalla el nombre de la paciente elegida, si su fila está a la vista.</summary>
    private Rectangle? NombreEnPantalla()
    {
        if (lista.SelectedRows.Count != 1) return null;
        var celda = lista.GetCellDisplayRectangle(0, lista.SelectedRows[0].Index, true);
        return celda.Width <= 0 || celda.Height <= 0 ? null : lista.RectangleToScreen(celda);
    }

    /// <summary>Atenúa la bandeja y deja nítidas solo las filas sobre las que se pregunta.</summary>
    private Enfoque EnfocarSeleccion() => new(this, lista.SelectedRows.Cast<DataGridViewRow>()
        .Select(fila => lista.GetRowDisplayRectangle(fila.Index, true))
        .Where(zona => zona.Width > 0 && zona.Height > 0)
        .Select(lista.RectangleToScreen));

    private void RetirarSeleccion()
    {
        var filas = FilasSeleccionadas();
        if (filas.Length == 0) return;
        using var foco = EnfocarSeleccion();
        string objetivo = filas.Length == 1 ? filas[0].Nombre : $"las {filas.Length} atenciones seleccionadas";
        if (MessageBox.Show(this, $"¿Retirar {objetivo} del listado? Se conservará el historial clínico.",
            "Eliminar del listado", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        try
        {
            if (!usuario.Administrador)
            {
                if (filas.Length == 1 && AutorizarYRetirar(filas[0])) Recargar();
                return;
            }
            archivo.RetirarSeleccionadas(usuario, filas.Select(fila => (fila.Atencion?.Id, fila.Admision?.Id)));
            Recargar();
        }
        catch (Exception error) when (error is SqliteException or InvalidOperationException or ArgumentException)
        {
            MessageBox.Show(this, "No se pudo retirar la selección. Actualiza el listado y vuelve a intentarlo.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private bool AutorizarYRetirar(FilaHistoria fila)
    {
        long? historia = fila.Atencion?.Id;
        Guid? derivacion = fila.Admision?.Id;
        if (cuentasCompartidas is { } cuentas)
        {
            if (GestionarCuentaCompartida.Autorizar(this, cuentas) is not { } autorizacion) return false;
            archivo.Retirar(usuario, historia, derivacion, autorizacion);
        }
        else
        {
            using var permiso = new AutorizarRetiroLocal(archivo);
            if (permiso.ShowDialog(this) != DialogResult.OK || permiso.Administrador is not { } administrador) return false;
            archivo.Retirar(administrador, historia, derivacion);
        }
        return true;
    }

    private async void Editar(Atencion? atencion, string? revisarCampo = null)
    {
        Guid? vinculada = atencion is null ? null : admisiones.FirstOrDefault(fila => fila.Historia == atencion.Id)?.Id;
        string clave = vinculada is { } id ? $"d:{id}" : atencion is null ? $"n:{usuario.Exequatur}" : $"h:{atencion.Id}";
        await AbrirEditor(() => atencion, clave, vinculada, revisarCampo);
    }

    private void Configurar()
    {
        try
        {
            using var configuracion = new Configuracion(archivo, usuario, AdministrarUsuarios);
            if (configuracion.ShowDialog(this) == DialogResult.Retry) Recargar();
            if (CambioDeMedico) Close();
            else MostrarAvisoSeguridad();
        }
        catch (InvalidOperationException error) { MessageBox.Show(this, error.Message, this.Text, MessageBoxButtons.OK, MessageBoxIcon.Information); }
    }

    private void AdministrarUsuarios(Form origen)
    {
        try
        {
            archivo.ExigirAdministrador(usuario);
            using var control = AbrirControlUsuarios(origen);
            if (control?.ShowDialog(origen) != DialogResult.OK) return;
            CambioDeMedico = true;
            origen.Close();
        }
        catch (InvalidOperationException error) { MessageBox.Show(origen, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private ControlUsuarios? AbrirControlUsuarios(Form origen)
    {
        if (cuentasCompartidas is null) return new(archivo, usuario);
        var autorizacion = GestionarCuentaCompartida.Autorizar(origen, cuentasCompartidas);
        return autorizacion is null ? null : new(cuentasCompartidas, autorizacion, usuario, cierre.Token);
    }

    private async Task Alta(Button boton)
    {
        boton.Enabled = false;
        try
        {
            if (cuentasCompartidas is null) AltaLocal();
            else if (await GestionarCuentaCompartida.Registrar(this, cuentasCompartidas, cierre.Token) && !IsDisposed)
                resultados.Text = "Cuenta registrada. Ya se puede usar en otra computadora.";
        }
        catch (InvalidOperationException error) { MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        catch (Exception error) when (GestionarCuentaCompartida.FalloDeConexion(error))
        { if (!IsDisposed) MessageBox.Show(this, "Comprueba la conexión y vuelve a intentarlo.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        finally { if (!IsDisposed) boton.Enabled = true; }
    }

    private void AltaLocal()
    {
        using var alta = new Cuenta("Alta de médico");
        if (alta.ShowDialog(this) != DialogResult.OK) return;
        try { archivo.Alta(usuario, alta.Exequatur, alta.Nombre, alta.Clave, alta.Matricula, alta.Especialidad); }
        catch (SqliteException) { MessageBox.Show(this, "No se pudo crear la cuenta. Verifica si el usuario ya existe.", this.Text, MessageBoxButtons.OK, MessageBoxIcon.Information); }
        catch (InvalidOperationException error) { MessageBox.Show(this, error.Message, this.Text, MessageBoxButtons.OK, MessageBoxIcon.Information); }
    }

    internal static string NombrePdf(Atencion atencion)
    {
        var invalidos = Path.GetInvalidFileNameChars();
        string paciente = string.Join("-", new string(atencion.Nombre.Select(letra => invalidos.Contains(letra) ? ' ' : letra).ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (paciente.Length > 60) paciente = paciente[..60];
        return $"{atencion.Fecha:yyyy-MM-dd}_{(paciente.Length > 0 ? paciente : "Paciente")}_Historia-{atencion.Id}.pdf";
    }

    /// <summary>Guarda y abre la hoja de indicaciones para entregar a la paciente al alta.</summary>
    private void ExportarIndicaciones(Atencion atencion)
    {
        using var selector = new SaveFileDialog
        {
            Filter = "Documento PDF (*.pdf)|*.pdf",
            FileName = NombrePdf(atencion).Replace("_Historia-", "_Indicaciones-", StringComparison.Ordinal)
        };
        if (selector.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            Informe.ExportarIndicaciones(atencion, selector.FileName);
            Process.Start(new ProcessStartInfo(selector.FileName) { UseShellExecute = true });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(this, "Comprueba que la carpeta permita escribir y que Windows tenga un visor PDF asociado.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private void Exportar(Atencion atencion)
    {
        var preparada = archivo.PrepararExportacion(atencion);
        if (preparada.Revisiones.Count > 0 || preparada.Correcciones.Count > 0)
        {
            using var revision = new RevisionExportacion(preparada);
            DialogResult respuesta;
            using (EnfocarSeleccion()) respuesta = revision.ShowDialog(this);
            if (respuesta == DialogResult.Retry) Editar(atencion, revision.CampoParaRevisar);
            if (respuesta != DialogResult.OK) return;
        }
        using var selector = new SaveFileDialog { Filter = "Documento PDF (*.pdf)|*.pdf", FileName = NombrePdf(atencion) };
        if (selector.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            Informe.Exportar(preparada.Atencion, selector.FileName);
            if (MessageBox.Show(this, "PDF guardado. ¿Deseas abrirlo?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                Process.Start(new ProcessStartInfo(selector.FileName) { UseShellExecute = true });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(this, "Comprueba que la carpeta permita escribir y que Windows tenga un visor PDF asociado.", this.Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
