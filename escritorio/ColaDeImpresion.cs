using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Gineco;

internal enum EstadoTrabajoImpresion { EnCola, Error, Completado, Aceptado }
[Flags]
internal enum EstadoColaWindows : uint
{
    Pausado = 0x0001, Error = 0x0002, FueraDeLinea = 0x0020, SinPapel = 0x0040,
    Impreso = 0x0080, Bloqueado = 0x0200, Intervencion = 0x0400, Completado = 0x1000
}

internal sealed record TrabajoImpresion(long Historia, int Version, string Impresora, string Documento,
    DateTimeOffset Enviado, EstadoTrabajoImpresion Estado);

internal static class ColaDeImpresion
{
    private const EstadoColaWindows Fallos = EstadoColaWindows.Error | EstadoColaWindows.FueraDeLinea | EstadoColaWindows.SinPapel |
        EstadoColaWindows.Bloqueado | EstadoColaWindows.Intervencion;
    private const EstadoColaWindows Terminado = EstadoColaWindows.Impreso | EstadoColaWindows.Completado;
    private const int BufferInsuficiente = 122;
    private const uint BufferMaximo = 8 * 1024 * 1024;
    private static readonly TimeSpan EsperaDeCola = TimeSpan.FromSeconds(20);

    internal static EstadoTrabajoImpresion Resolver(TrabajoImpresion trabajo, EstadoColaWindows? estado, DateTimeOffset ahora)
    {
        if (estado is not { } flags)
            return trabajo.Estado == EstadoTrabajoImpresion.EnCola && ahora - trabajo.Enviado >= EsperaDeCola
                ? EstadoTrabajoImpresion.Aceptado : trabajo.Estado;
        if ((flags & Fallos) != 0) return EstadoTrabajoImpresion.Error;
        if ((flags & Terminado) != 0) return EstadoTrabajoImpresion.Completado;
        return EstadoTrabajoImpresion.EnCola;
    }

    internal static Dictionary<string, EstadoColaWindows> Consultar(string impresora)
    {
        if (!OpenPrinter(impresora, out nint cola, 0)) throw new Win32Exception(Marshal.GetLastPInvokeError());
        try { return Trabajos(cola); }
        finally { ClosePrinter(cola); }
    }

    private static Dictionary<string, EstadoColaWindows> Trabajos(nint cola)
    {
        if (EnumJobs(cola, 0, uint.MaxValue, 1, 0, 0, out uint necesarios, out _)) return [];
        int error = Marshal.GetLastPInvokeError();
        if (error != BufferInsuficiente || necesarios == 0 || necesarios > BufferMaximo) throw new Win32Exception(error);
        nint buffer = Marshal.AllocHGlobal((int)necesarios);
        try
        {
            if (!EnumJobs(cola, 0, uint.MaxValue, 1, buffer, necesarios, out _, out uint devueltos))
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            return LeerTrabajos(buffer, devueltos);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static Dictionary<string, EstadoColaWindows> LeerTrabajos(nint buffer, uint cantidad)
    {
        int paso = Marshal.SizeOf<InformacionTrabajo>();
        var resultado = new Dictionary<string, EstadoColaWindows>(StringComparer.Ordinal);
        for (int indice = 0; indice < cantidad; indice++)
        {
            var trabajo = Marshal.PtrToStructure<InformacionTrabajo>(buffer + indice * paso);
            string? documento = Marshal.PtrToStringUni(trabajo.Documento);
            if (documento?.StartsWith("Gineco ", StringComparison.Ordinal) == true)
                resultado[documento] = trabajo.Estado;
        }
        return resultado;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InformacionTrabajo
    {
        public uint Id;
        public nint Impresora, Equipo, Usuario, Documento, Tipo, TextoEstado;
        public EstadoColaWindows Estado;
        public uint Prioridad, Posicion, Paginas, Impresas;
        public ushort Anio, Mes, DiaSemana, Dia, Hora, Minuto, Segundo, Milisegundo;
    }

    [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenPrinter(string nombre, out nint cola, nint configuracion);

    [DllImport("winspool.drv", EntryPoint = "EnumJobsW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumJobs(nint cola, uint inicio, uint cantidad, uint nivel, nint buffer, uint longitud,
        out uint necesarios, out uint devueltos);

    [DllImport("winspool.drv", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClosePrinter(nint cola);
}
