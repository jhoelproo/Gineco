using System.Text.RegularExpressions;

namespace Gineco;

internal sealed record EdicionVital(string Primera, string? Segunda);

internal sealed class EntradaVital : FlowLayoutPanel
{
    private readonly TextBox primera = new() { Width = 76 };
    private readonly TextBox? segunda;
    private readonly string clave;
    private readonly string original;
    private readonly bool presion;
    private readonly bool decimalPermitido;
    private readonly Label advertencia = Estilo.Texto("", 9);

    internal event EventHandler? Editada;

    /// <summary>Mensaje del rango que se muestra junto al campo; vacío si el valor es habitual.</summary>
    internal string Advertencia => advertencia.Text;

    internal EntradaVital(string clave, string etiqueta, string valor)
    {
        this.clave = clave;
        original = valor;
        presion = clave == "ta";
        decimalPermitido = clave is "temperatura" or "spo2";
        AutoSize = true;
        WrapContents = false;
        AccessibleName = etiqueta;
        primera.AccessibleName = presion ? "Presión sistólica" : etiqueta;
        Controls.Add(primera);
        primera.TextChanged += (_, _) => Cambiar();

        if (!presion || (valor.Length > 0 && !Regex.IsMatch(valor, @"^[0-9]+\s*/\s*[0-9]+$")))
        {
            primera.Text = valor;
            primera.Width = presion ? 170 : 76;
            AgregarUnidad();
            return;
        }

        Controls.Add(Estilo.Texto("/", 16));
        segunda = new TextBox { Width = 76, AccessibleName = "Presión diastólica" };
        Controls.Add(segunda);
        primera.PlaceholderText = "110";
        segunda.PlaceholderText = "70";
        segunda.TextChanged += (_, _) => Cambiar();
        primera.KeyPress += (_, tecla) =>
        {
            if (tecla.KeyChar != '/') return;
            tecla.Handled = true;
            segunda.Focus();
        };
        AgregarUnidad();
        if (valor.Length == 0) return;
        var partes = valor.Split('/');
        primera.Text = partes[0].Trim();
        segunda.Text = partes[1].Trim();
    }

    private void AgregarUnidad()
    {
        string unidad = SignoVital.Buscar(clave)?.Unidad ?? "";
        string habitual = RangosVitales.Indicacion(clave);
        if (unidad.Length > 0 || habitual.Length > 0)
        {
            var rotulo = Estilo.Texto(unidad, 11, true);
            rotulo.Margin = new Padding(4, 6, 6, 0);
            rotulo.AccessibleName = $"Unidad de {AccessibleName}";
            if (unidad.Length > 0) Controls.Add(rotulo);
            var ayuda = Estilo.Texto(habitual.Length > 0 ? $"Habitual {habitual}" : "", 9);
            ayuda.ForeColor = Estilo.Secundario;
            ayuda.Margin = new Padding(2, 9, 6, 0);
            if (habitual.Length > 0) Controls.Add(ayuda);
        }
        advertencia.Margin = new Padding(2, 9, 0, 0);
        advertencia.ForeColor = SystemInformation.HighContrast ? Estilo.Tinta : Color.FromArgb(155, 47, 34);
        advertencia.AccessibleRole = AccessibleRole.Alert;
        advertencia.Visible = false;
        Controls.Add(advertencia);
    }

    private void Cambiar()
    {
        RevisarRango();
        Editada?.Invoke(this, EventArgs.Empty);
    }

    private void RevisarRango()
    {
        string valor = Texto();
        var revision = valor.Length == 0 || valor == original ? new RevisionVital(NivelVital.Normal, "") : RangosVitales.Revisar(clave, valor);
        advertencia.Text = revision.Nivel == NivelVital.Normal ? "" : (revision.Nivel == NivelVital.Imposible ? "⚠ " : "") + revision.Mensaje;
        advertencia.Visible = advertencia.Text.Length > 0;
    }

    /// <summary>Resalta las casillas hasta que se vuelvan a editar.</summary>
    internal void MarcarError()
    {
        if (SystemInformation.HighContrast) return;
        foreach (var cuadro in Controls.OfType<TextBox>())
        {
            cuadro.BackColor = Estilo.FondoPeligro;
            void Limpiar(object? remitente, EventArgs evento)
            {
                foreach (var otro in Controls.OfType<TextBox>()) otro.BackColor = SystemColors.Window;
                cuadro.TextChanged -= Limpiar;
            }
            cuadro.TextChanged += Limpiar;
        }
    }

    internal bool TieneValor => primera.Text.Trim().Length > 0;

    internal bool Imposible => advertencia.Text.StartsWith('⚠');

    internal EdicionVital CapturarEdicion() => new(primera.Text, segunda?.Text);

    internal void RestaurarEdicion(EdicionVital valores)
    {
        primera.Text = valores.Primera;
        if (segunda is not null) segunda.Text = valores.Segunda ?? "";
    }

    private string Texto()
    {
        string valor = primera.Text.Trim();
        if (segunda is not null && (valor.Length > 0 || segunda.Text.Trim().Length > 0))
            valor += "/" + segunda.Text.Trim();
        return valor;
    }

    internal string Valor()
    {
        string valor = Texto();
        if (valor == original || valor.Length == 0) return valor;
        string formato = presion ? @"^[0-9]+/[0-9]+$" : decimalPermitido ? @"^[0-9]+([.,][0-9]+)?$" : @"^[0-9]+$";
        if (!Regex.IsMatch(valor, formato))
            throw new ArgumentException(presion ? "Completa la presión arterial con ambos números." : $"Escribe un valor numérico en {AccessibleName}.");
        if (RangosVitales.Revisar(clave, valor) is { Nivel: NivelVital.Imposible } revision)
            throw new ArgumentException(revision.Mensaje);
        return valor;
    }
}
