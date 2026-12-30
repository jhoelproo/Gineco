using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Gineco;

internal sealed partial class Historias
{
    private bool abriendoEditor;
    private Rectangle? origenDelTitulo;
    private readonly Action<string>? avisarEdicion;

    private async Task AbrirEditor(Func<Atencion?> preparar, string clave, Guid? derivacion, string? revisarCampo = null)
    {
        if (abriendoEditor) return;
        abriendoEditor = true;
        ultimoGuardado = null;
        var llave = Guid.NewGuid();
        long? imprimirAlCerrar = null;
        try
        {
            var local = archivo.ReservarEdicion(clave, llave, usuario, DateTimeOffset.UtcNow);
            if (MostrarSiOcupada(local)) return;
            var remota = await ConsultarEdicionRemota(derivacion, llave);
            if (MostrarSiOcupada(remota)) return;
            if (!IsDisposed)
            {
                DescartarLlegadaReciente(derivacion);
                imprimirAlCerrar = await EditarConReserva(preparar(), clave, derivacion, llave, revisarCampo, remota is not null);
            }
        }
        catch (Exception error) when (error is SqliteException or InvalidOperationException)
        {
            if (!IsDisposed) MessageBox.Show(this, "No se pudo abrir esta atención. Actualiza la bandeja y vuelve a intentarlo.", this.Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        finally
        {
            await LiberarReserva(clave, derivacion, llave);
            abriendoEditor = false;
            origenDelTitulo = null;
            if (!IsDisposed) Recargar();
        }
        ImprimirAlCerrar(imprimirAlCerrar);
    }

    private void ImprimirAlCerrar(long? historia)
    {
        if (!IsDisposed && historia is { } id && atenciones.FirstOrDefault(a => a.Id == id) is { } guardada)
            Imprimir(guardada);
    }

    private bool MostrarSiOcupada(OcupacionDeEdicion? ocupacion)
    {
        if (ocupacion is not { Propia: false }) return false;
        if (!IsDisposed) MostrarOcupacion(ocupacion);
        return true;
    }

    private async Task<long?> EditarConReserva(Atencion? atencion, string clave, Guid? derivacion, Guid llave, string? revisarCampo, bool reservaRemota)
    {
        using var editor = new Editor(archivo, usuario, atencion, imprimirAlFinalizar: true);
        bool consultaRemota = derivacion.HasValue && enlace is not null;
        if (consultaRemota && !reservaRemota) editor.AvisarEdicion("No se pudo verificar si otro puesto está editando esta atención.");
        if (origenDelTitulo is { } origen) editor.TraerTitulo(origen);
        if (revisarCampo is not null) editor.Shown += (_, _) => editor.EnfocarCampo(revisarCampo);
        using var renovar = new System.Windows.Forms.Timer { Interval = 25_000 };
        Task latido = Task.CompletedTask;
        renovar.Tick += async (_, _) =>
        {
            renovar.Stop();
            latido = RenovarReserva(editor, clave, derivacion, llave);
            await latido;
            if (!editor.IsDisposed && editor.Visible) renovar.Start();
        };
        renovar.Start();
        var resultado = editor.ShowDialog(this);
        renovar.Stop();
        await latido;
        if (resultado == DialogResult.OK) RegistrarGuardado(editor);
        return resultado == DialogResult.OK && editor.SolicitaImpresion ? editor.HistoriaGuardada : null;
    }

    private async Task MostrarEdicionEnOtroPuesto(Guid derivacion)
    {
        var llave = Guid.NewGuid();
        var ocupacion = await ConsultarEdicionRemota(derivacion, llave);
        if (ocupacion is { Propia: true }) await LiberarReserva($"d:{derivacion}", derivacion, llave);
        if (IsDisposed) return;
        if (ocupacion is { Propia: false }) MostrarOcupacion(ocupacion);
        else AvisarEdicion("Esta historia está disponible en el puesto donde se abrió.");
    }

    internal async Task RenovarReserva(Editor editor, string clave, Guid? derivacion, Guid llave)
    {
        try
        {
            var local = archivo.ReservarEdicion(clave, llave, usuario, DateTimeOffset.UtcNow);
            var remota = local.Propia ? await ConsultarEdicionRemota(derivacion, llave) : null;
            PresentarReserva(editor, derivacion.HasValue && enlace is not null, local, remota);
        }
        catch (SqliteException)
        {
            if (!editor.IsDisposed) editor.AvisarEdicion("No se pudo verificar la edición local. Cierra y vuelve a abrir la historia.", impedirGuardado: true);
        }
    }

    private static void PresentarReserva(Editor editor, bool requiereRemota, OcupacionDeEdicion local, OcupacionDeEdicion? remota)
    {
        if (editor.IsDisposed || !editor.Visible) return;
        if (!local.Propia || remota is { Propia: false })
        {
            editor.AvisarEdicion(MensajeEdicion(remota ?? local), impedirGuardado: true);
            return;
        }
        editor.AvisarEdicion(requiereRemota && remota is null
            ? "No se pudo verificar la edición en otros puestos. Los cambios siguen en el borrador de este equipo." : "");
    }

    private async Task<OcupacionDeEdicion?> ConsultarEdicionRemota(Guid? derivacion, Guid llave)
    {
        if (enlace is null || derivacion is not { } id) return null;
        try { return await enlace.ReservarEdicion(id, llave, usuario.Nombre, cierre.Token); }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or InvalidDataException or JsonException)
        { return null; }
    }

    private async Task LiberarReserva(string clave, Guid? derivacion, Guid llave)
    {
        if (IsDisposed) return;
        try { archivo.LiberarEdicion(clave, llave); }
        catch (SqliteException) { }
        if (enlace is null || derivacion is not { } id) return;
        try { await enlace.LiberarEdicion(id, llave, cierre.Token); }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException) { }
    }

    private void MostrarOcupacion(OcupacionDeEdicion ocupacion) => AvisarEdicion(MensajeEdicion(ocupacion));

    private void AvisarEdicion(string mensaje)
    {
        if (avisarEdicion is not null) avisarEdicion(mensaje);
        else MessageBox.Show(this, mensaje, "Historia en edición", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static string MensajeEdicion(OcupacionDeEdicion ocupacion) =>
        $"{ocupacion.Medico} tiene abierta esta historia desde {Clinica.FechaPresentada(Clinica.HoraHospital(ocupacion.Desde))}. Vuelve a abrirla cuando se libere.";
}
