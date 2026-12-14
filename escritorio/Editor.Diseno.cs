namespace Gineco;

/// <summary>Ayudas de captura del editor: avance por sección, campo con error resaltado y atajos.</summary>
internal sealed partial class Editor
{
    private readonly ToolTip ayudas = new() { AutoPopDelay = 8000, InitialDelay = 400 };

    /// <summary>Devuelve la marca que se dibuja junto a la sección: ✓ si todos los datos están
    /// escritos, «n/m» si faltan y «!» si hay un signo vital imposible.</summary>
    private (string Marca, Color Color) MarcaDeSeccion(int indice)
    {
        if (indice < 0 || indice >= paginas.Count) return ("", Estilo.Secundario);
        var (completos, total, error) = AvanceDeSeccion(indice);
        if (error) return ("!", Estilo.Peligro);
        if (total == 0) return ("", Estilo.Secundario);
        return completos == total ? ("✓", Estilo.Exito) : ($"{completos}/{total}", Estilo.Secundario);
    }

    internal (int Completos, int Total, bool Error) AvanceTotal()
    {
        int completos = 0, total = 0;
        bool error = false;
        for (int i = 0; i < paginas.Count; i++)
        {
            var avance = AvanceDeSeccion(i);
            completos += avance.Completos;
            total += avance.Total;
            error |= avance.Error;
        }
        return (completos, total, error);
    }

    internal (int Completos, int Total, bool Error) AvanceDeSeccion(int indice)
    {
        var pagina = paginas[indice];
        var (camposCompletos, totalCampos, errorCampos) = AvanceCampos(pagina);
        var (seleccionesCompletas, totalSelecciones) = AvanceSelecciones(pagina);
        var (vitalesCompletos, totalVitales, errorVitales) = AvanceVitales(pagina);
        var (estudiosCompletos, totalEstudios, errorEstudios) = AvanceEstudios(pagina);
        return (
            camposCompletos + seleccionesCompletas + vitalesCompletos + estudiosCompletos,
            totalCampos + totalSelecciones + totalVitales + totalEstudios,
            errorCampos || errorVitales || errorEstudios);
    }

    private (int Completos, int Total, bool Error) AvanceCampos(Control pagina)
    {
        int completos = 0, total = 0;
        bool error = false;
        foreach (var (clave, campo) in campos)
        {
            if (!pagina.Contains(campo) || !Aplica(clave)) continue;
            total++;
            if (campo.Text.Trim().Length > 0) completos++;
            else if (clave is "lugar" or "detalle_alergias") error = true;
        }
        return (completos, total, error);
    }

    private (int Completos, int Total) AvanceSelecciones(Control pagina)
    {
        int completos = 0, total = 0;
        foreach (var seleccion in selecciones.Values)
        {
            if (!pagina.Contains(seleccion)) continue;
            total++;
            if (seleccion.Valor.Length > 0) completos++;
        }
        return (completos, total);
    }

    private (int Completos, int Total, bool Error) AvanceVitales(Control pagina)
    {
        int completos = 0, total = 0;
        bool error = false;
        foreach (var vital in vitales.Values)
        {
            if (!pagina.Contains(vital)) continue;
            total++;
            if (vital.TieneValor) completos++;
            error |= vital.Imposible;
        }
        return (completos, total, error);
    }

    private (int Completos, int Total, bool Error) AvanceEstudios(Control pagina)
    {
        int completos = 0, total = 0;
        bool error = false;
        foreach (var estudio in new[] { laboratorios, sonografias })
        {
            if (!pagina.Contains(estudio)) continue;
            total++;
            if (estudio.TieneValor) completos++;
            error |= estudio.FaltaDetalle;
        }
        return (completos, total, error);
    }

    private bool Aplica(string clave) => clave switch
    {
        "lugar" => selecciones.TryGetValue("previas", out var previas) && previas.Valor == "Sí",
        "detalle_alergias" => selecciones.TryGetValue("alergias", out var alergias) && alergias.Valor == "Sí",
        _ => true
    };

    /// <summary>Resalta el campo que impide guardar hasta que se vuelva a editar.</summary>
    private static void MarcarError(TextBox campo)
    {
        if (SystemInformation.HighContrast) return;
        campo.BackColor = Estilo.FondoPeligro;
        void Limpiar(object? remitente, EventArgs evento)
        {
            campo.BackColor = SystemColors.Window;
            campo.TextChanged -= Limpiar;
        }
        campo.TextChanged += Limpiar;
    }

    private void PrepararAtajos()
    {
        KeyPreview = true;
        bool finalizada = anterior?.Finalizada == true;
        KeyDown += (_, evento) =>
        {
            Action? accion = evento.KeyData switch
            {
                Keys.Control | Keys.S => () => Guardar(finalizada),
                Keys.Control | Keys.Enter when !finalizada => () => Guardar(true),
                Keys.Control | Keys.PageDown => () => { if (navegacion.SelectedIndex < Secciones.Length - 1) navegacion.SelectedIndex++; }
                ,
                Keys.Control | Keys.PageUp => () => { if (navegacion.SelectedIndex > 0) navegacion.SelectedIndex--; }
                ,
                _ => null
            };
            if (accion is null) return;
            evento.Handled = true;
            evento.SuppressKeyPress = true;
            accion();
        };
        Disposed += (_, _) => ayudas.Dispose();
    }
}
