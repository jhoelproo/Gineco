using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Gineco;

internal sealed partial class Editor
{
    private readonly System.Windows.Forms.Timer temporizadorBorrador = new() { Interval = 3000 };
    private readonly Label estadoBorrador = Estilo.Texto("", 10);
    private string ultimoBorrador = "";
    private bool guardadoConfirmado;

    private void PrepararAutoguardado()
    {
        ultimoBorrador = CapturarBorrador();
        try
        {
            if (archivo.RecuperarBorrador(usuario, anterior) is { } recuperado)
            {
                CargarBorrador(JsonSerializer.Deserialize<ContenidoBorrador>(recuperado.Contenido)!);
                ultimoBorrador = CapturarBorrador();
                MostrarEstadoBorrador($"Borrador recuperado · {HoraDeBorrador(recuperado.Guardado)}");
            }
        }
        catch (Exception error) when (error is SqliteException or JsonException)
        {
            MostrarEstadoBorrador("No se pudo recuperar el borrador.");
        }
        temporizadorBorrador.Tick += (_, _) => AutoguardarBorrador();
        Shown += (_, _) => temporizadorBorrador.Start();
        FormClosing += (_, evento) =>
        {
            if (guardadoConfirmado || AutoguardarBorrador() || evento.CloseReason != CloseReason.UserClosing) return;
            if (MessageBox.Show(this,
                "No se pudo guardar el borrador automáticamente. ¿Cerrar de todos modos sin guardar los últimos cambios?",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                evento.Cancel = true;
        };
        Disposed += (_, _) => temporizadorBorrador.Dispose();
    }

    internal bool AutoguardarBorrador()
    {
        string contenido = CapturarBorrador();
        if (contenido == ultimoBorrador) return true;
        try
        {
            var guardado = DateTimeOffset.UtcNow;
            archivo.GuardarBorradorRecuperable(usuario, anterior, contenido, guardado);
            ultimoBorrador = contenido;
            MostrarEstadoBorrador($"Borrador guardado · {HoraDeBorrador(guardado)}");
            return true;
        }
        catch (SqliteException)
        {
            MostrarEstadoBorrador("No se pudo autoguardar. Usa Guardar borrador para reintentar.");
            return false;
        }
    }

    private string CapturarBorrador() => JsonSerializer.Serialize(new ContenidoBorrador(fecha.Value, perfilAplicado,
        campos.ToDictionary(par => par.Key, par => par.Value.Text),
        selecciones.ToDictionary(par => par.Key, par => par.Value.Valor),
        vitales.ToDictionary(par => par.Key, par => par.Value.CapturarEdicion()),
        laboratorios.CapturarEdicion(), sonografias.CapturarEdicion(), motivo.Text));

    private void CargarBorrador(ContenidoBorrador datos)
    {
        fecha.Value = datos.Fecha;
        perfilAplicado = datos.Perfil;
        perfil.SelectedItem = perfil.Items.Cast<PerfilClinico>().FirstOrDefault(opcion => opcion.Id == perfilAplicado?.Id);
        foreach (var (clave, entrada) in campos)
            if (datos.Campos.TryGetValue(clave, out string? texto)) entrada.Text = texto;
        foreach (var (clave, entrada) in selecciones)
            if (datos.Selecciones.TryGetValue(clave, out string? texto)) entrada.Elegir(texto);
        foreach (var (clave, entrada) in vitales)
            if (datos.Vitales.TryGetValue(clave, out var valores)) entrada.RestaurarEdicion(valores);
        laboratorios.RestaurarEdicion(datos.Laboratorios);
        sonografias.RestaurarEdicion(datos.Sonografias);
        motivo.Text = datos.Motivo;
    }

    private void DescartarBorrador()
    {
        using (EnfocarPaciente())
            if (MessageBox.Show(this, "¿Descartar los cambios de este borrador?", "Descartar cambios",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        try
        {
            archivo.DescartarBorrador(usuario, anterior);
            guardadoConfirmado = true;
            Close();
        }
        catch (SqliteException) { MostrarAviso("No se pudo descartar el borrador."); }
    }

    private void MostrarEstadoBorrador(string mensaje)
    {
        estadoBorrador.Text = mensaje;
        estadoBorrador.Visible = true;
    }

    private static string HoraDeBorrador(DateTimeOffset hora) =>
        Clinica.HoraHospital(hora).ToString("hh:mm tt", System.Globalization.CultureInfo.InvariantCulture);

    private sealed record ContenidoBorrador(DateTime Fecha, PerfilAplicado? Perfil, Dictionary<string, string> Campos,
        Dictionary<string, string> Selecciones, Dictionary<string, EdicionVital> Vitales,
        EdicionEstudios Laboratorios, EdicionEstudios Sonografias, string Motivo);
}
