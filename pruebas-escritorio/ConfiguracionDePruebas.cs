using System.Runtime.CompilerServices;

namespace Gineco.Pruebas;

internal static class ConfiguracionDePruebas
{
    /// <summary>Las pruebas no pueden responder ventanas modales: por defecto aceptan la revisión
    /// al finalizar, confirman la fecha y no eligen ninguna paciente por nombre. Cada prueba que
    /// verifica esos pasos asigna su propia respuesta en el editor. El registro de errores va a una
    /// carpeta temporal para no ensuciar el del puesto.</summary>
    [ModuleInitializer]
    internal static void Iniciar()
    {
        RegistroDiagnostico.CarpetaDeRegistro = Path.Combine(Path.GetTempPath(), "GinecoPruebas");
        Editor.RevisionPredeterminada = (_, _, _) => new RespuestaRevision(true);
        Editor.ConfirmacionPredeterminada = (_, _) => true;
        Editor.EleccionPredeterminada = (_, _) => null;
    }
}
