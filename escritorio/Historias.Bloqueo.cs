namespace Gineco;

internal sealed partial class Historias
{
    internal static readonly TimeSpan InactividadPermitida = TimeSpan.FromMinutes(10);
    private readonly System.Windows.Forms.Timer vigilanciaInactividad = new() { Interval = 15_000 };
    private DetectorDeActividad? actividad;
    private Func<string, bool>? verificarClave;
    private TimeSpan limiteInactividad = InactividadPermitida;
    private bool bloqueada;

    internal bool Bloqueada => bloqueada;

    private void PrepararBloqueo(Func<string, bool>? verificar, TimeSpan? limite, DetectorDeActividad? detector)
    {
        if (verificar is null) return;
        verificarClave = verificar;
        limiteInactividad = limite ?? InactividadPermitida;
        actividad = detector ?? new DetectorDeActividad();
        Application.AddMessageFilter(actividad);
        vigilanciaInactividad.Tick += (_, _) => RevisarInactividad();
        Shown += (_, _) => vigilanciaInactividad.Start();
        Disposed += (_, _) =>
        {
            vigilanciaInactividad.Dispose();
            Application.RemoveMessageFilter(actividad);
        };
    }

    internal void RevisarInactividad()
    {
        if (actividad is null || bloqueada || IsDisposed || actividad.Inactividad < limiteInactividad) return;
        Bloquear();
    }

    internal void Bloquear()
    {
        if (verificarClave is null || bloqueada) return;
        bloqueada = true;
        vigilanciaInactividad.Stop();
        try
        {
            var duena = ActiveForm ?? this;
            var area = Screen.FromControl(duena).Bounds;
            using var bloqueo = new BloqueoDeSesion(usuario, verificarClave, area);
            bloqueo.ShowDialog(duena);
            if (bloqueo.Resultado == ResultadoBloqueo.CerrarSesion) CerrarSesionBloqueada();
        }
        finally
        {
            bloqueada = false;
            actividad?.Registrar();
            if (!IsDisposed && !CambioDeMedico) vigilanciaInactividad.Start();
        }
    }

    /// <summary>Cierra las ventanas abiertas (el editor autoguarda su borrador al cerrarse)
    /// y vuelve a la pantalla de acceso.</summary>
    private void CerrarSesionBloqueada()
    {
        CambioDeMedico = true;
        foreach (var ventana in Application.OpenForms.Cast<Form>().Where(ventana => ventana != this).Reverse().ToArray())
            ventana.Close();
        var espera = new System.Windows.Forms.Timer { Interval = 100 };
        espera.Tick += (_, _) =>
        {
            if (Application.OpenForms.Cast<Form>().Any(ventana => ventana != this && ventana.Visible)) return;
            espera.Dispose();
            if (!IsDisposed) Close();
        };
        espera.Start();
    }
}
