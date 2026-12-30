namespace Gineco;

/// <summary>Registra fallos inesperados de infraestructura o interfaz sin incluir mensajes ni datos clínicos.</summary>
internal static class RegistroDiagnostico
{
    internal const int MaximoBytes = 256 * 1024;
    private static readonly Lock Candado = new();
    internal static string CarpetaPorDefecto =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gineco");

    /// <summary>Carpeta donde escribe <see cref="RegistrarPorDefecto"/>. Las pruebas usan otra para no mezclar
    /// sus fallos simulados con los del puesto.</summary>
    internal static string CarpetaDeRegistro { get; set; } = CarpetaPorDefecto;

    internal static string RegistrarPorDefecto(Exception? error, string origen) =>
        Registrar(CarpetaDeRegistro, error, origen);

    internal static string Registrar(string carpetaBase, Exception? error, string origen)
    {
        string carpeta = Path.Combine(carpetaBase, "Registros");
        string ruta = RutaPrincipal(carpetaBase);
        string tipo = error?.GetType().FullName ?? "ExcepcionDesconocida";
        string metodo = error?.TargetSite is { } sitio ? $" ({sitio.DeclaringType?.Name}.{sitio.Name})" : "";
        string linea = $"{DateTimeOffset.UtcNow:O} [{origen}] {tipo}{metodo}{Environment.NewLine}";
        try
        {
            lock (Candado)
            {
                Directory.CreateDirectory(carpeta);
                RotarSiExcedeLimite(ruta);
                File.AppendAllText(ruta, linea);
            }
        }
        catch (Exception fallo) when (fallo is IOException or UnauthorizedAccessException or NotSupportedException)
        {
        }
        return ruta;
    }

    internal static bool Exportar(string carpetaBase, string destino)
    {
        string ruta = RutaPrincipal(carpetaBase);
        string rotado = ruta + ".1";
        string contenido;
        lock (Candado)
        {
            bool hayRotado = File.Exists(rotado);
            bool hayActual = File.Exists(ruta);
            if (!hayRotado && !hayActual) return false;
            contenido = (hayRotado ? File.ReadAllText(rotado) : "") + (hayActual ? File.ReadAllText(ruta) : "");
        }
        File.WriteAllText(destino, contenido);
        return true;
    }

    private static string RutaPrincipal(string carpetaBase) =>
        Path.Combine(carpetaBase, "Registros", "diagnostico.log");

    private static void RotarSiExcedeLimite(string ruta)
    {
        var info = new FileInfo(ruta);
        if (!info.Exists || info.Length < MaximoBytes) return;
        File.Move(ruta, ruta + ".1", overwrite: true);
    }
}
