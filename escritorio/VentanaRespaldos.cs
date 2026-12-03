using Microsoft.Data.Sqlite;

namespace Gineco;

internal sealed class VentanaRespaldos : Form
{
    private const string Filtro = "Respaldo cifrado de Gineco (*.ginecorespaldo)|*.ginecorespaldo";
    private readonly TextBox clave = new() { Width = 340, MaxLength = 256, UseSystemPasswordChar = true };
    private readonly TextBox confirmacion = new() { Width = 340, MaxLength = 256, UseSystemPasswordChar = true };
    private readonly Label estado = Estilo.Texto("", 10);

    internal VentanaRespaldos(Archivo archivo, Medico administrador,
        Func<bool, string?>? elegirArchivo = null, Func<string?>? confirmarRestauracion = null)
    {
        archivo.ExigirAdministrador(administrador);
        elegirArchivo ??= ElegirArchivo;
        confirmarRestauracion ??= ConfirmarRestauracion;
        Estilo.Ventana(this);
        Text = "Copias de seguridad";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(570, 390);
        var contenido = Estilo.Columna();
        Estilo.Campo(contenido, "Contraseña del respaldo", clave);
        Estilo.Campo(contenido, "Repite la contraseña al crear un respaldo", confirmacion);
        var guardar = Estilo.Boton("Crear respaldo cifrado", Estilo.Principal);
        guardar.Click += (_, _) => Ejecutar(archivo, administrador, true, elegirArchivo, confirmarRestauracion);
        var recuperar = Estilo.Boton("Restaurar respaldo");
        recuperar.Click += (_, _) => Ejecutar(archivo, administrador, false, elegirArchivo, confirmarRestauracion);
        var cerrar = Estilo.Boton("Cerrar");
        cerrar.DialogResult = DialogResult.Cancel;
        estado.MaximumSize = new Size(500, 0);
        estado.AccessibleRole = AccessibleRole.Alert;
        var acciones = Estilo.Barra(DockStyle.None);
        acciones.Controls.AddRange([guardar, recuperar, cerrar]);
        contenido.Controls.AddRange([acciones, estado]);
        Controls.Add(contenido);
        Controls.Add(Estilo.Encabezado(Text, "La contraseña del respaldo debe tener al menos 12 caracteres."));
        CancelButton = cerrar;
    }

    private void Ejecutar(Archivo archivo, Medico administrador, bool crear, Func<bool, string?> elegir, Func<string?> confirmar)
    {
        estado.Text = "";
        if (crear && clave.Text != confirmacion.Text)
        {
            estado.Text = "Las contraseñas deben coincidir.";
            return;
        }
        UseWaitCursor = true;
        try
        {
            if (elegir(crear) is not { } ruta) return;
            if (crear)
            {
                archivo.CrearRespaldo(administrador, ruta, clave.Text);
                estado.Text = "Respaldo cifrado guardado.";
            }
            else if (confirmar() is { } seguridad)
            {
                archivo.RestaurarRespaldo(administrador, ruta, clave.Text, seguridad);
                DialogResult = DialogResult.OK;
            }
        }
        catch (Exception error) when (error is ArgumentException or InvalidDataException)
        {
            estado.Text = error.Message;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SqliteException)
        {
            estado.Text = "No se pudo completar la operación. Comprueba el archivo y el espacio disponible.";
        }
        finally { UseWaitCursor = false; }
    }

    private string? ElegirArchivo(bool crear)
    {
        using FileDialog dialogo = crear ? new SaveFileDialog
        {
            DefaultExt = "ginecorespaldo",
            AddExtension = true,
            FileName = $"Gineco-{Clinica.HoraHospital():yyyyMMdd-HHmm}.ginecorespaldo"
        } : new OpenFileDialog { CheckFileExists = true };
        dialogo.Filter = Filtro;
        return dialogo.ShowDialog(this) == DialogResult.OK ? dialogo.FileName : null;
    }

    private string? ConfirmarRestauracion()
    {
        if (MessageBox.Show(this, "La restauración reemplaza la base local. Gineco guardará primero una copia cifrada de la base actual en la carpeta Respaldos. ¿Restaurar ahora?",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return null;
        string carpeta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gineco", "Respaldos");
        Directory.CreateDirectory(carpeta);
        return Path.Combine(carpeta, $"Antes-de-restaurar-{Clinica.HoraHospital():yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.ginecorespaldo");
    }
}
