namespace Gineco;

internal enum EstadoProteccion { Desconocido, Cifrada, NoDisponible }

/// <summary>Cifra la carpeta de datos de Gineco con EFS (cifrado de archivos de Windows), ligado a
/// la cuenta de Windows del consultorio. Así la base clínica no se puede leer copiando el disco ni
/// desde otra cuenta. La subcarpeta de respaldos queda fuera porque esos archivos ya van cifrados
/// con su propia contraseña y deben poder restaurarse desde otra cuenta o equipo.</summary>
internal static class ProteccionLocal
{
    internal static EstadoProteccion Estado { get; private set; } = EstadoProteccion.Desconocido;

    internal static EstadoProteccion Proteger(string carpeta, string baseClinica)
    {
        Estado = Aplicar(carpeta, baseClinica);
        return Estado;
    }

    private static EstadoProteccion Aplicar(string carpeta, string baseClinica)
    {
        try
        {
            string respaldos = Path.Combine(carpeta, "Respaldos");
            Directory.CreateDirectory(respaldos);
            if (!Cifrado(carpeta)) File.Encrypt(carpeta);
            foreach (var ruta in Directory.EnumerateFiles(carpeta, "*", SearchOption.AllDirectories))
            {
                if (ruta.StartsWith(respaldos + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                if (!Cifrado(ruta)) File.Encrypt(ruta);
            }
            if (Cifrado(respaldos)) File.Decrypt(respaldos);
            return !File.Exists(baseClinica) || Cifrado(baseClinica) ? EstadoProteccion.Cifrada : EstadoProteccion.NoDisponible;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or PlatformNotSupportedException or NotSupportedException)
        {
            // Windows Home, unidades FAT o directivas de dominio pueden impedir EFS.
            return EstadoProteccion.NoDisponible;
        }
    }

    private static bool Cifrado(string ruta) => File.GetAttributes(ruta).HasFlag(FileAttributes.Encrypted);
}
