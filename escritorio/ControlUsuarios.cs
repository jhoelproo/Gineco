using Microsoft.Data.Sqlite;

namespace Gineco;

internal sealed class ControlUsuarios : Form
{
    private readonly ComboBox usuarios = new()
    {
        Width = 285,
        AccessibleName = "Cuenta",
        DropDownStyle = ComboBoxStyle.DropDownList,
        FormattingEnabled = true,
        AutoCompleteSource = AutoCompleteSource.ListItems,
        AutoCompleteMode = AutoCompleteMode.SuggestAppend
    };
    private readonly TextBox nombre = new() { Width = 340, MaxLength = 300 };
    private readonly TextBox exequatur = new() { Width = 340, MaxLength = 40 };
    private readonly TextBox matricula = new() { Width = 340, MaxLength = 40 };
    private readonly TextBox especialidad = new() { Width = 340, MaxLength = 300 };
    private readonly TextBox clave = new() { Width = 248, MaxLength = 256, UseSystemPasswordChar = true };
    private readonly TextBox confirmacion = new() { Width = 248, MaxLength = 256, UseSystemPasswordChar = true };
    private readonly Button guardar = Estilo.Boton("Guardar datos", Estilo.Guardar);
    private readonly Button cambiar = Estilo.Boton("Cambiar contraseña", Estilo.Principal);
    private readonly Button recargar = Estilo.Boton("Actualizar lista");
    private readonly Label estado = Estilo.Texto("", 10);
    private readonly FlowLayoutPanel datos = Estilo.Columna();
    private readonly Func<Task<IReadOnlyList<Medico>>> listar;
    private readonly Func<string, string, string, string, string, Task> editar;
    private readonly Func<string, string, Task> cambiarClave;
    private readonly string cuentaActual;
    private bool ocupado;

    internal ControlUsuarios(Archivo archivo, Medico administrador) : this(administrador.Exequatur,
        () => Task.FromResult(archivo.ListarUsuarios(administrador)),
        (actual, nuevo, nombre, matricula, especialidad) => EjecutarLocal(() => archivo.EditarUsuario(administrador, actual, nuevo, nombre, matricula, especialidad)),
        (actual, clave) => EjecutarLocal(() => archivo.CambiarClaveUsuario(administrador, actual, clave)))
    {
        archivo.ExigirAdministrador(administrador);
    }

    internal ControlUsuarios(CuentasCompartidas cuentas, SesionCompartida administrador, Medico usuario, CancellationToken token)
        : this(usuario.Exequatur, () => cuentas.Listar(administrador, token),
            (actual, nuevo, nombre, matricula, especialidad) => cuentas.EditarDatos(actual, nuevo, nombre, administrador, token, matricula, especialidad),
            (actual, clave) => cuentas.Restablecer(actual, clave, administrador, token))
    {
        if (!administrador.Medico.Administrador || !usuario.Administrador)
            throw new InvalidOperationException("Solo un administrador puede gestionar usuarios.");
    }

    private ControlUsuarios(string cuentaActual, Func<Task<IReadOnlyList<Medico>>> listar,
        Func<string, string, string, string, string, Task> editar, Func<string, string, Task> cambiarClave)
    {
        this.cuentaActual = cuentaActual;
        this.listar = listar;
        this.editar = editar;
        this.cambiarClave = cambiarClave;
        Estilo.Ventana(this);
        Text = "Control de usuarios";
        ClientSize = new Size(880, 640);
        MinimumSize = new Size(560, 520);
        StartPosition = FormStartPosition.CenterParent;
        var contenido = Estilo.Columna();
        contenido.BackColor = Estilo.Fondo;
        contenido.Padding = new Padding(22, 12, 22, 14);
        var filaCuenta = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 10) };
        usuarios.Margin = new Padding(0, 7, 10, 0);
        recargar.Margin = Padding.Empty;
        filaCuenta.Controls.AddRange([usuarios, recargar]);
        var rotuloCuenta = Estilo.Texto("Cuenta", fuerte: true);
        rotuloCuenta.Margin = new Padding(0, 4, 0, 2);
        contenido.Controls.Add(rotuloCuenta);
        contenido.Controls.Add(filaCuenta);
        PrepararDatos();
        contenido.Controls.Add(datos);
        estado.MaximumSize = new Size(440, 0);
        estado.AccessibleRole = AccessibleRole.Alert;
        contenido.Controls.Add(estado);
        var pie = Estilo.Barra(DockStyle.Bottom);
        pie.FlowDirection = FlowDirection.RightToLeft;
        pie.Paint += (_, evento) =>
        {
            using var linea = new Pen(Estilo.Linea);
            evento.Graphics.DrawLine(linea, 0, 0, pie.Width, 0);
        };
        var cerrar = Estilo.Boton("Cerrar");
        cerrar.Margin = new Padding(0, 3, 0, 3);
        cerrar.DialogResult = DialogResult.Cancel;
        pie.Controls.Add(cerrar);
        Controls.Add(contenido);
        Controls.Add(pie);
        Controls.Add(Estilo.Encabezado(Text, "Edita los datos o restablece la contraseña de una cuenta."));
        CancelButton = cerrar;
        usuarios.Format += (_, evento) =>
        {
            if (evento.ListItem is Medico medico)
                evento.Value = FormatearCuenta(medico);
        };
        usuarios.SelectedIndexChanged += (_, _) => CargarSeleccion();
        recargar.Click += async (_, _) => await CargarUsuarios();
        guardar.Click += async (_, _) => await GuardarDatos();
        cambiar.Click += async (_, _) => await CambiarClave();
        FormClosing += (_, evento) => evento.Cancel = ocupado;
        Shown += async (_, _) => await CargarUsuarios();
        ActualizarControles();
    }

    private void PrepararDatos()
    {
        datos.Dock = DockStyle.None;
        datos.AutoSize = true;
        datos.AutoScroll = false;
        datos.FlowDirection = FlowDirection.LeftToRight;
        datos.WrapContents = true;
        datos.BackColor = Estilo.Fondo;
        datos.Padding = Padding.Empty;
        datos.Margin = Padding.Empty;
        SizeChanged += (_, _) => datos.MaximumSize = new Size(Math.Max(390, ClientSize.Width - 44), 0);

        var tarjetaPerfil = Estilo.Tarjeta("1. Datos profesionales", Estilo.Principal);
        tarjetaPerfil.Margin = new Padding(0, 0, 14, 12);
        Estilo.Campo(tarjetaPerfil, "Nombre", nombre);
        Estilo.Campo(tarjetaPerfil, "Usuario de acceso", exequatur);
        Estilo.Campo(tarjetaPerfil, "Exequátur", matricula);
        Estilo.Campo(tarjetaPerfil, "Especialidad", especialidad);
        tarjetaPerfil.Controls.Add(guardar);
        datos.Controls.Add(tarjetaPerfil);

        var tarjetaClave = Estilo.Tarjeta("2. Restablecer contraseña", Estilo.Principal);
        tarjetaClave.Margin = new Padding(0, 0, 0, 12);
        Estilo.CampoClave(tarjetaClave, "Nueva contraseña", clave);
        Estilo.CampoClave(tarjetaClave, "Confirma la contraseña", confirmacion);
        Estilo.AvisoMayusculas(tarjetaClave, clave, confirmacion);
        tarjetaClave.Controls.Add(cambiar);
        datos.Controls.Add(tarjetaClave);
    }

    private async Task CargarUsuarios()
    {
        if (!await Ejecutar(async () => MostrarUsuarios(await listar())))
            return;
        estado.Text = usuarios.Items.Count == 0 ? "No hay cuentas disponibles." : "";
    }

    private void MostrarUsuarios(IReadOnlyList<Medico> lista)
    {
        usuarios.Items.Clear();
        usuarios.Items.AddRange(lista.Cast<object>().ToArray());
        usuarios.SelectedIndex = -1;
        CargarSeleccion();
    }

    private void CargarSeleccion()
    {
        var seleccion = usuarios.SelectedItem as Medico;
        nombre.Text = seleccion?.Nombre ?? "";
        matricula.Text = seleccion?.MatriculaVisible ?? "";
        especialidad.Text = seleccion?.Especialidad ?? "";
        exequatur.Text = seleccion?.Exequatur ?? "";
        LimpiarClaves();
        estado.Text = "";
        ActualizarControles();
    }

    private static string FormatearCuenta(Medico medico)
    {
        var partes = new List<string> { medico.Nombre };
        if (!string.Equals(medico.MatriculaVisible, medico.Exequatur, StringComparison.OrdinalIgnoreCase))
            partes.Add($"Exeq. {medico.MatriculaVisible}");
        if (!string.IsNullOrWhiteSpace(medico.Especialidad))
            partes.Add(medico.Especialidad.Trim());
        partes.Add(medico.Exequatur);
        if (medico.Administrador) partes.Add("Administrador");
        return string.Join(" · ", partes);
    }

    private void Informar(string mensaje, bool exito = false)
    {
        estado.ForeColor = exito ? Estilo.Guardar : Estilo.Peligro;
        estado.Text = mensaje;
    }

    private async Task GuardarDatos()
    {
        if (usuarios.SelectedItem is not Medico seleccion) return;
        string nuevo = exequatur.Text.Trim();
        string nuevoNombre = nombre.Text.Trim();
        if (nuevo.Length == 0 || nuevoNombre.Length == 0 || matricula.Text.Trim().Length == 0)
        {
            Informar("Completa el nombre, el usuario y el exequátur.");
            return;
        }
        if (!await Ejecutar(() => editar(seleccion.Exequatur, nuevo, nuevoNombre, matricula.Text.Trim(), especialidad.Text.Trim()))) return;
        if (FinalizarSiEsCuentaActual(seleccion)) return;
        int fila = usuarios.SelectedIndex;
        usuarios.Items[fila] = seleccion with { Exequatur = nuevo, Nombre = nuevoNombre, Matricula = matricula.Text.Trim(), Especialidad = especialidad.Text.Trim() };
        usuarios.SelectedIndex = fila;
        Informar("Datos de la cuenta actualizados.", exito: true);
    }

    private async Task CambiarClave()
    {
        if (usuarios.SelectedItem is not Medico seleccion) return;
        string nueva = clave.Text;
        if (nueva.Length < Archivo.MinimoClave || nueva != confirmacion.Text)
        {
            Informar($"Escribe la misma contraseña en ambos campos. Mínimo {Archivo.MinimoClave} caracteres.");
            return;
        }
        if (!await Ejecutar(() => cambiarClave(seleccion.Exequatur, nueva))) return;
        LimpiarClaves();
        if (!FinalizarSiEsCuentaActual(seleccion)) Informar("Contraseña actualizada.", exito: true);
    }

    private async Task<bool> Ejecutar(Func<Task> operacion)
    {
        ocupado = true;
        ActualizarControles();
        estado.ForeColor = Estilo.Secundario;
        estado.Text = "Procesando…";
        try { await operacion(); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        { Informar(error.Message); }
        catch (SqliteException) { Informar("No se pudo actualizar el archivo local. Vuelve a intentarlo."); }
        catch (Exception error) when (GestionarCuentaCompartida.FalloDeConexion(error))
        { Informar("Comprueba la conexión y vuelve a intentarlo."); }
        finally
        {
            ocupado = false;
            ActualizarControles();
        }
        return false;
    }

    private bool FinalizarSiEsCuentaActual(Medico seleccion)
    {
        if (!string.Equals(cuentaActual, seleccion.Exequatur, StringComparison.OrdinalIgnoreCase)) return false;
        DialogResult = DialogResult.OK;
        return true;
    }

    private void LimpiarClaves()
    {
        clave.Clear();
        confirmacion.Clear();
    }

    private void ActualizarControles()
    {
        usuarios.Enabled = !ocupado && usuarios.Items.Count > 0;
        datos.Enabled = !ocupado && usuarios.SelectedIndex >= 0;
        recargar.Enabled = !ocupado;
    }

    private static Task EjecutarLocal(Action operacion)
    {
        operacion();
        return Task.CompletedTask;
    }
}
