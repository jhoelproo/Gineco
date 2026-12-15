using System.Runtime.CompilerServices;

namespace Gineco.Pruebas;

internal static class ConfiguracionDePruebas
{
    /// <summary>Las pruebas no pueden responder ventanas modales: por defecto aceptan la revisión
    /// al finalizar, confirman la fecha y no eligen ninguna paciente por nombre. Cada prueba que
    /// verifica esos pasos asigna su propia respuesta en el editor.</summary>
    [ModuleInitializer]
    internal static void Iniciar()
    {
        Editor.RevisionPredeterminada = (_, _, _) => new RespuestaRevision(true);
        Editor.ConfirmacionPredeterminada = (_, _) => true;
        Editor.EleccionPredeterminada = (_, _) => null;
    }
}
