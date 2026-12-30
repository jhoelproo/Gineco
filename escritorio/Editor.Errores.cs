namespace Gineco;

/// <summary>Errores de captura: el mensaje aparece debajo del campo, que recibe el foco y conserva
/// lo escrito. Desaparece en cuanto se corrige.</summary>
internal sealed partial class Editor
{
    internal const string CampoMotivoCorreccion = "motivo_correccion";
    private Action? quitarError;

    private Control CrearMotivoDeCorreccion()
    {
        motivo.Name = CampoMotivoCorreccion;
        motivo.AccessibleName = "Motivo de la corrección, obligatorio";
        motivo.Margin = Padding.Empty;
        var rotulo = Estilo.Texto("Motivo de la corrección (obligatorio)", 9, true);
        rotulo.Margin = Padding.Empty;
        var celda = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = new Padding(0, 0, 8, 0)
        };
        celda.Controls.AddRange([rotulo, motivo]);
        return celda;
    }

    private void MostrarErrorDeCampo(string clave, string mensaje)
    {
        QuitarErrorDeCampo();
        EnfocarCampo(clave);
        string seccion = clave == CampoMotivoCorreccion ? "" : $" en «{Secciones[navegacion.SelectedIndex]}»";
        MostrarAviso($"No se guardó. Corrige el campo marcado{seccion}.");
        if (vitales.TryGetValue(clave, out var vital)) vital.MarcarError(mensaje);
        else if (CampoDeCaptura(clave) is { } campo) MarcarError(campo, mensaje);
    }

    private Control? CampoDeCaptura(string clave) => clave switch
    {
        "fecha" => fecha,
        CampoMotivoCorreccion => motivo,
        _ when clave == laboratorios.Name => laboratorios.Detalle,
        _ when clave == sonografias.Name => sonografias.Detalle,
        _ => campos.GetValueOrDefault(clave)
    };

    private void MarcarError(Control campo, string mensaje)
    {
        var celda = campo.Parent!;
        var error = Estilo.Texto("⚠ " + mensaje, 9, true);
        error.Name = "errorDeCampo";
        error.ForeColor = Estilo.Peligro;
        error.AccessibleRole = AccessibleRole.Alert;
        error.Margin = new Padding(0, 0, 0, 8);
        void AjustarAncho(object? remitente, EventArgs evento) => error.MaximumSize = new Size(Math.Max(140, campo.Width), 0);
        void Corregir(object? remitente, EventArgs evento) => QuitarErrorDeCampo();
        AjustarAncho(null, EventArgs.Empty);
        campo.SizeChanged += AjustarAncho;
        campo.TextChanged += Corregir;
        fecha.ValueChanged += Corregir;
        if (campo is TextBox) campo.BackColor = Estilo.FondoPeligro;
        campo.AccessibleDescription = mensaje;
        quitarError = () =>
        {
            campo.SizeChanged -= AjustarAncho;
            campo.TextChanged -= Corregir;
            fecha.ValueChanged -= Corregir;
            if (campo is TextBox) campo.BackColor = SystemColors.Window;
            campo.AccessibleDescription = null;
            error.Dispose();
        };
        celda.Controls.Add(error);
        celda.Controls.SetChildIndex(error, celda.Controls.GetChildIndex(campo) + 1);
        campo.Focus();
        if (paginas.FirstOrDefault(pagina => pagina.Contains(error)) is ScrollableControl pagina) pagina.ScrollControlIntoView(error);
    }

    private void QuitarErrorDeCampo()
    {
        var quitar = quitarError;
        quitarError = null;
        quitar?.Invoke();
    }
}
