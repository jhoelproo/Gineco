using System.ComponentModel;
using Microsoft.Data.Sqlite;

namespace Gineco;

internal sealed partial class Historias
{
    private readonly System.Windows.Forms.Timer consultaImpresion = new() { Interval = 5000 };
    private bool consultandoImpresion;

    private void PrepararSeguimientoImpresion()
    {
        Shown += (_, _) => consultaImpresion.Start();
        consultaImpresion.Tick += async (_, _) => await ActualizarColaDeImpresion();
        Disposed += (_, _) => consultaImpresion.Dispose();
    }

    internal async Task ActualizarColaDeImpresion(Func<string, Dictionary<string, EstadoColaWindows>>? consultarCola = null)
    {
        if (consultandoImpresion) return;
        consultandoImpresion = true;
        try
        {
            var pendientes = archivo.TrabajosVigentes().Values
                .Where(trabajo => trabajo.Documento.Length > 0 &&
                    trabajo.Estado is EstadoTrabajoImpresion.EnCola or EstadoTrabajoImpresion.Error)
                .GroupBy(trabajo => trabajo.Impresora);
            foreach (var impresoraPendiente in pendientes)
                await ActualizarTrabajos(impresoraPendiente.Key, impresoraPendiente, consultarCola ?? ColaDeImpresion.Consultar);
        }
        catch (SqliteException) { }
        finally { consultandoImpresion = false; }
    }

    private async Task ActualizarTrabajos(string nombreImpresora, IEnumerable<TrabajoImpresion> trabajos,
        Func<string, Dictionary<string, EstadoColaWindows>> consultarCola)
    {
        Dictionary<string, EstadoColaWindows> cola;
        try { cola = await Task.Run(() => consultarCola(nombreImpresora)); }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or UnauthorizedAccessException) { return; }
        if (IsDisposed) return;
        bool cambio = false;
        foreach (var trabajo in trabajos)
        {
            EstadoColaWindows? estadoCola = cola.TryGetValue(trabajo.Documento, out var estado) ? estado : null;
            var nuevo = ColaDeImpresion.Resolver(trabajo, estadoCola, DateTimeOffset.UtcNow);
            cambio |= archivo.ActualizarTrabajoDeImpresion(trabajo, nuevo);
        }
        if (cambio) Recargar();
    }
}
