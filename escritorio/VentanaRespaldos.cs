using Microsoft.Data.Sqlite;

namespace Gineco;

internal sealed class VentanaRespaldos : Form
{
    private const string Filtro = "Respaldo cifrado de Gineco (*.ginecorespaldo)|*.ginecorespaldo";
    private readonly TextBox clave = new() { Width = 310, MaxLength = 256, UseSystemPasswordChar = true };
    private readonly TextBox confirmacion = new() { Width = 310, MaxLength = 256, UseSystemPasswordChar = true };
    private readonly Label estado = Estilo.Texto("", 10);
    private readonly Label estadoAutomatico = Estilo.Texto("", 10);
    private readonly Archivo archivo;
    private readonly Medico administrador;

    internal VentanaRespaldos(Archivo archivo, Medico administrador,
        Func<bool, string?>? elegirArchivo = null, Func<string?>? confirmarRestauracion = null,
        Func<string?>? elegirCarpeta = null)
    {
        archivo.ExigirAdministrador(administrador);
        this.archivo = archivo;
        this.administrador = administrador;
        elegirArchivo ??= ElegirArchivo;
        confirmarRestauracion ??= ConfirmarRestauracion;
        elegirCarpeta ??= ElegirCarpeta;
        Estilo.Ventana(this);
        Text = "Copias de seguridad";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(620, 675);
        MinimumSize = new Size(580, 520);
        var contenido = Estilo.Columna();
        contenido.BackColor = Estilo.Fondo;
        contenido.Padding = new Padding(22, 14, 22, 16);

        var tarjetaManual = Estilo.Tarjeta("Respaldo manual cifrado", Estilo.Principal);
        tarjetaManual.MinimumSize = new Size(548, 0);
        Estilo.CampoClave(tarjetaManual, "Contraseña del respaldo", clave);
        Estilo.CampoClave(tarjetaManual, "Repite la contraseña al crear un respaldo", confirmacion);
        Estilo.AvisoMayusculas(tarjetaManual, clave, confirmacion);
        var guardar = Estilo.Boton("Crear respaldo cifrado", Estilo.Principal);
        guardar.Click += (_, _) => Ejecutar(archivo, administrador, true, elegirArchivo, confirmarRestauracion);
        var recuperar = Estilo.Boton("Restaurar respaldo");
        recuperar.Click += (_, _) => Ejecutar(archivo, administrador, false, elegirArchivo, confirmarRestauracion);
        var cerrar = Estilo.Boton("Cerrar");
        cerrar.DialogResult = DialogResult.Cancel;
        estado.MaximumSize = new Size(500, 0);
        estado.AccessibleRole = AccessibleRole.Alert;
        var acciones = Estilo.Barra(DockStyle.None);
        acciones.Padding = new Padding(0, 6, 0, 2);
        acciones.Controls.AddRange([guardar, recuperar, cerrar]);
        tarjetaManual.Controls.AddRange([acciones, estado]);

        var tarjetaAuto = Estilo.Tarjeta("Respaldo automático diario", Estilo.Guardar);
        tarjetaAuto.MinimumSize = new Size(548, 0);
        var notaAutomatico = Estilo.Texto($"Usa la contraseña de arriba. Gineco crea un respaldo cifrado cada día y conserva los {Archivo.RespaldosAutomaticosConservados} más recientes. Elige una carpeta en otra unidad o en la red para no perderlos si falla este equipo.", 10);
        notaAutomatico.ForeColor = Estilo.Secundario;
        notaAutomatico.MaximumSize = new Size(510, 0);
        estadoAutomatico.MaximumSize = new Size(510, 0);
        estadoAutomatico.Name = "estadoRespaldoAutomatico";
        var activar = Estilo.Boton("Activar respaldo diario", Estilo.Guardar);
        activar.Name = "activarRespaldoDiario";
        activar.Click += async (_, _) => await ActivarAutomatico(elegirCarpeta);
        var ahora = Estilo.Boton("Respaldar ahora");
        ahora.Name = "respaldarAhora";
        ahora.Click += async (_, _) => await RespaldarAhora();
        var accionesAutomaticas = Estilo.Barra(DockStyle.None);
        accionesAutomaticas.Padding = new Padding(0, 6, 0, 0);
        accionesAutomaticas.Controls.AddRange([activar, ahora]);
        tarjetaAuto.Controls.AddRange([notaAutomatico, estadoAutomatico, accionesAutomaticas]);

        contenido.Controls.AddRange([tarjetaManual, tarjetaAuto]);
        MostrarEstadoAutomatico();
        Controls.Add(contenido);
        Controls.Add(Estilo.Encabezado(Text, "La contraseña del respaldo debe tener al menos 12 caracteres."));
        CancelButton = cerrar;
    }

    private void Ejecutar(Archivo archivo, Medico administrador, bool crear, Func<bool, string?> elegir, Func<string?> confirmar)
    {
        estado.Text = "";
        estado.ForeColor = Estilo.Peligro;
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
                estado.ForeColor = Estilo.Guardar;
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

    private async Task ActivarAutomatico(Func<string?> elegirCarpeta)
    {
        estado.Text = "";
        estado.ForeColor = Estilo.Peligro;
        if (clave.Text != confirmacion.Text)
        {
            estado.Text = "Las contraseñas deben coincidir.";
            return;
        }
        if (elegirCarpeta() is not { } carpeta) return;
        try
        {
            archivo.ConfigurarRespaldoAutomatico(administrador, carpeta, clave.Text);
            clave.Clear();
            confirmacion.Clear();
            await RespaldarAhora();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            estado.Text = error.Message;
        }
        catch (Exception error) when (error is System.Security.Cryptography.CryptographicException or SqliteException)
        {
            estado.Text = "No se pudo guardar la configuración del respaldo automático.";
        }
    }

    private async Task RespaldarAhora()
    {
        UseWaitCursor = true;
        estadoAutomatico.Text = "Creando respaldo…";
        try
        {
            var resultado = await archivo.RespaldarAutomaticamente(DateTimeOffset.UtcNow, forzar: true);
            if (IsDisposed) return;
            MostrarEstadoAutomatico();
            if (resultado == ResultadoRespaldoAutomatico.SinConfigurar)
                estadoAutomatico.Text = "Primero activa el respaldo diario.";
        }
        finally { if (!IsDisposed) UseWaitCursor = false; }
    }

    private void MostrarEstadoAutomatico()
    {
        var actual = archivo.LeerRespaldoAutomatico();
        estadoAutomatico.ForeColor = actual?.Error is null ? Estilo.Tinta : Estilo.Peligro;
        estadoAutomatico.Text = actual is null ? "Estado: sin configurar."
            : actual.Error is { } error ? $"Estado: {error} Carpeta: {actual.Carpeta}"
            : actual.Ultimo is { } ultimo ? $"Último respaldo: {Clinica.FechaPresentada(Clinica.HoraHospital(ultimo))} en {actual.Carpeta}"
            : $"Activado en {actual.Carpeta}. El primer respaldo se crea al abrir el historial.";
    }

    private string? ElegirCarpeta()
    {
        using var dialogo = new FolderBrowserDialog
        {
            Description = "Carpeta para los respaldos automáticos",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };
        return dialogo.ShowDialog(this) == DialogResult.OK ? dialogo.SelectedPath : null;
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
