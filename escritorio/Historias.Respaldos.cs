namespace Gineco;

internal sealed partial class Historias
{
    private readonly Label avisoSeguridad = Estilo.Texto("", 10, true);
    private readonly System.Windows.Forms.Timer revisionRespaldo = new() { Interval = 60 * 60 * 1000 };
    private bool respaldando;

    private void PrepararRespaldoAutomatico(Control cabecera)
    {
        avisoSeguridad.Name = "avisoSeguridad";
        avisoSeguridad.ForeColor = SystemInformation.HighContrast ? Estilo.Tinta : Color.FromArgb(155, 47, 34);
        avisoSeguridad.AccessibleRole = AccessibleRole.Alert;
        avisoSeguridad.MaximumSize = new Size(900, 0);
        avisoSeguridad.Visible = false;
        cabecera.Controls.Add(avisoSeguridad);
        revisionRespaldo.Tick += async (_, _) => await Respaldar();
        Shown += async (_, _) => { revisionRespaldo.Start(); await Respaldar(); };
        Disposed += (_, _) => revisionRespaldo.Dispose();
        MostrarAvisoSeguridad();
    }

    internal async Task Respaldar(bool forzar = false)
    {
        if (respaldando || IsDisposed) return;
        respaldando = true;
        try { await archivo.RespaldarAutomaticamente(DateTimeOffset.UtcNow, forzar); }
        catch (Microsoft.Data.Sqlite.SqliteException) { }
        finally
        {
            respaldando = false;
            MostrarAvisoSeguridad();
        }
    }

    internal string AvisoSeguridad { get; private set; } = "";

    private void MostrarAvisoSeguridad()
    {
        if (IsDisposed) return;
        var avisos = new List<string>();
        EstadoRespaldoAutomatico? estado = null;
        try { estado = archivo.LeerRespaldoAutomatico(); }
        catch (Microsoft.Data.Sqlite.SqliteException) { }
        if (estado is null)
        {
            if (usuario.Administrador) avisos.Add("Respaldo automático sin configurar: actívalo en Configuración → Copias de seguridad.");
        }
        else if (estado.Error is not null && (estado.Ultimo is null || DateTimeOffset.UtcNow - estado.Ultimo > Archivo.RespaldoAtrasado))
            avisos.Add(usuario.Administrador ? estado.Error : "El respaldo automático falló. Avisa al administrador.");
        else if (estado.Ultimo is { } ultimo && DateTimeOffset.UtcNow - ultimo > Archivo.RespaldoAtrasado)
            avisos.Add($"Último respaldo: {Clinica.FechaPresentada(Clinica.HoraHospital(ultimo))}. " +
                (usuario.Administrador ? "Comprueba la carpeta de respaldos." : "Avisa al administrador."));
        if (usuario.Administrador && ProteccionLocal.Estado == EstadoProteccion.NoDisponible)
            avisos.Add("La base clínica de este equipo no está cifrada: Windows no permite EFS aquí. Activa BitLocker en el disco.");
        AvisoSeguridad = string.Join(Environment.NewLine, avisos.Select(aviso => "⚠ " + aviso));
        avisoSeguridad.Text = AvisoSeguridad;
        avisoSeguridad.Visible = avisos.Count > 0;
    }
}
