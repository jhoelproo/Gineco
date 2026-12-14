using System.Diagnostics;
using System.IO.MemoryMappedFiles;

namespace Gineco;

/// <summary>Hora de la última interacción, común a todas las copias de Gineco abiertas en la misma sesión
/// de Windows. Sin esto, una copia olvidada se bloquea y tapa la que el médico está usando.</summary>
internal sealed class ActividadCompartida : IDisposable
{
    private const string NombrePorDefecto = @"Local\HospitalContreras.Gineco.UltimaActividad";
    private readonly MemoryMappedFile memoria;
    private readonly MemoryMappedViewAccessor vista;

    private ActividadCompartida(MemoryMappedFile memoria)
    {
        this.memoria = memoria;
        vista = memoria.CreateViewAccessor(0, sizeof(long));
    }

    /// <summary>Devuelve null si Windows no permite compartirla; cada copia mide entonces solo su actividad.</summary>
    internal static ActividadCompartida? Abrir(string nombre = NombrePorDefecto)
    {
        try { return new(MemoryMappedFile.CreateOrOpen(nombre, sizeof(long))); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            RegistroDiagnostico.RegistrarPorDefecto(error, "Actividad compartida");
            return null;
        }
    }

    internal long Ultima
    {
        get => vista.ReadInt64(0);
        set => vista.Write(0, value);
    }

    public void Dispose()
    {
        vista.Dispose();
        memoria.Dispose();
    }
}

internal static class VentanasSimultaneas
{
    /// <summary>Indica si hay otra copia de Gineco abierta. El actualizador termina todas las copias
    /// al instalar, así que no debe ejecutarse mientras otra pueda tener una historia a medias.</summary>
    internal static bool HayOtras()
    {
        using var actual = Process.GetCurrentProcess();
        return HayOtras(actual.ProcessName, actual.Id);
    }

    internal static bool HayOtras(string programa, int propio)
    {
        var copias = Process.GetProcessesByName(programa);
        try { return copias.Any(copia => copia.Id != propio); }
        finally { foreach (var copia in copias) copia.Dispose(); }
    }
}
