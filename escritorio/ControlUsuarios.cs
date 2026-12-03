using Microsoft.Data.Sqlite;

namespace Gineco;

internal sealed class ControlUsuarios : Form
{
    private readonly ComboBox usuarios = new()
    {
        Width = 425,
        DropDownStyle = ComboBoxStyle.DropDownList,
        FormattingEnabled = true,
        AutoCompleteSource = AutoCompleteSource.ListItems,
        AutoCompleteMode = AutoCompleteMode.SuggestAppend
    };
    private readonly TextBox nombre = new() { Width = 425, MaxLength = 300 };
    private readonly TextBox exequatur = new() { Width = 425, MaxLength = 40 };
    private readonly TextBox matricula = new() { Width = 425, MaxLength = 40 };
    private readonly TextBox especialidad = new() { Width = 425, MaxLength = 300 };
    private readonly TextBox clave = new() { Width = 205, MaxLength = 256, UseSystemPasswordChar = true };
    private readonly TextBox confirmacion = new() { Width = 205, MaxLength = 256, UseSystemPasswordChar = true };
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
        ClientSize = new Size(550, 610);
        MinimumSize = new Size(525, 480);
        StartPosition = FormStartPosition.CenterParent;
        var contenido = Estilo.Columna();
        contenido.Padding = new Padding(24, 10, 24, 14);
        Estilo.Campo(contenido, "Cuenta", usuarios);
        contenido.Controls.Add(recargar);
        PrepararDatos();
        contenido.Controls.Add(datos);
        estado.MaximumSize = new Size(425, 0);
        estado.AccessibleRole = AccessibleRole.Alert;
        contenido.Controls.Add(estado);
        Controls.Add(contenido);
        Controls.Add(Estilo.Encabezado(Text, "Edita los datos o restablece la contraseña de una cuenta."));
        usuarios.Format += (_, evento) =>
        {
            if (evento.ListItem is Medico medico)
                evento.Value = $"{medico.Nombre} · {medico.MatriculaVisible} {medico.Especialidad} · {medico.Exequatur}{(medico.Administrador ? " · Administrador" : "")}";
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
        datos.Padding = Padding.Empty;
        datos.Margin = Padding.Empty;
        Estilo.Campo(datos, "Nombre", nombre);
        Estilo.Campo(datos, "Usuario de acceso", exequatur);
        Estilo.Campo(datos, "Exequátur", matricula);
        Estilo.Campo(datos, "Especialidad", especialidad);
        datos.Controls.Add(guardar);
        var claves = Estilo.Barra(DockStyle.None);
        claves.Margin = new Padding(0, 10, 0, 0);
        claves.Padding = Padding.Empty;
        claves.WrapContents = false;
        foreach (var (etiqueta, campo) in new[] { ("Nueva contraseña", clave), ("Confirma la contraseña", confirmacion) })
        {
            var columna = Estilo.Columna();
            columna.AutoSize = true;
            columna.AutoScroll = false;
            columna.Dock = DockStyle.None;
            columna.Padding = Padding.Empty;
            Estilo.Campo(columna, etiqueta, campo);
            claves.Controls.Add(columna);
        }
        datos.Controls.Add(claves);
        datos.Controls.Add(cambiar);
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

    private async Task GuardarDatos()
    {
        if (usuarios.SelectedItem is not Medico seleccion) return;
        string nuevo = exequatur.Text.Trim();
        string nuevoNombre = nombre.Text.Trim();
        if (nuevo.Length == 0 || nuevoNombre.Length == 0 || matricula.Text.Trim().Length == 0)
        {
            estado.Text = "Completa el nombre, el usuario y el exequátur.";
            return;
        }
        if (!await Ejecutar(() => editar(seleccion.Exequatur, nuevo, nuevoNombre, matricula.Text.Trim(), especialidad.Text.Trim()))) return;
        if (FinalizarSiEsCuentaActual(seleccion)) return;
        int fila = usuarios.SelectedIndex;
        usuarios.Items[fila] = seleccion with { Exequatur = nuevo, Nombre = nuevoNombre, Matricula = matricula.Text.Trim(), Especialidad = especialidad.Text.Trim() };
        usuarios.SelectedIndex = fila;
        estado.Text = "Datos de la cuenta actualizados.";
    }

    private async Task CambiarClave()
    {
        if (usuarios.SelectedItem is not Medico seleccion) return;
        string nueva = clave.Text;
        if (nueva.Length < Archivo.MinimoClave || nueva != confirmacion.Text)
        {
            estado.Text = $"Escribe la misma contraseña en ambos campos. Mínimo {Archivo.MinimoClave} caracteres.";
            return;
        }
        if (!await Ejecutar(() => cambiarClave(seleccion.Exequatur, nueva))) return;
        LimpiarClaves();
        if (!FinalizarSiEsCuentaActual(seleccion)) estado.Text = "Contraseña actualizada.";
    }

    private async Task<bool> Ejecutar(Func<Task> operacion)
    {
        ocupado = true;
        ActualizarControles();
        estado.Text = "Procesando…";
        try { await operacion(); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        { estado.Text = error.Message; }
        catch (SqliteException) { estado.Text = "No se pudo actualizar el archivo local. Vuelve a intentarlo."; }
        catch (Exception error) when (GestionarCuentaCompartida.FalloDeConexion(error))
        { estado.Text = "Comprueba la conexión y vuelve a intentarlo."; }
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
