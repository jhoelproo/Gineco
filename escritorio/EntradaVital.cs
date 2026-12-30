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
        WrapContents = true;
        BackColor = Estilo.Superficie;
        Padding = new Padding(10, 8, 10, 8);
        Margin = new Padding(0, 0, 0, 10);
        Estilo.DibujarTarjeta(this);
        AccessibleName = etiqueta;
        primera.AccessibleName = presion ? "Presión sistólica" : etiqueta;
        primera.PlaceholderText = clave switch
        {
            "temperatura" => "36,8",
            "fc" => "80",
            "fr" => "16",
            "spo2" => "98",
            "pc" => "0",
            _ => ""
        };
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
        Control finPrimeraLinea = segunda is not null && Controls.Contains(segunda) ? segunda : primera;
        Label? ayuda = null;
        if (unidad.Length > 0)
        {
            var rotulo = Estilo.Texto(unidad, 11, true);
            rotulo.Margin = new Padding(4, 6, 6, 0);
            rotulo.AccessibleName = $"Unidad de {AccessibleName}";
            Controls.Add(rotulo);
            finPrimeraLinea = rotulo;
        }
        SetFlowBreak(finPrimeraLinea, true);
        if (habitual.Length > 0)
        {
            ayuda = Estilo.Texto($"Habitual {habitual}", 9);
            ayuda.ForeColor = Estilo.Secundario;
            ayuda.Margin = new Padding(0, 3, 0, 0);
            Controls.Add(ayuda);
            SetFlowBreak(ayuda, true);
        }
        advertencia.Margin = new Padding(0, 3, 0, 0);
        advertencia.ForeColor = Estilo.Peligro;
        advertencia.AccessibleRole = AccessibleRole.Alert;
        advertencia.Visible = false;
        Controls.Add(advertencia);
        void AjustarAnchoTexto()
        {
            if (Parent is null) return;
            int maximo = Math.Max(140, Parent.ClientSize.Width - Padding.Horizontal - 12);
            if (ayuda is not null) ayuda.MaximumSize = new Size(maximo, 0);
            advertencia.MaximumSize = new Size(maximo, 0);
        }
        ParentChanged += (_, _) =>
        {
            if (Parent is null) return;
            AjustarAnchoTexto();
            Parent.SizeChanged += (_, _) => AjustarAnchoTexto();
        };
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
        advertencia.ForeColor = revision.Nivel == NivelVital.Imposible ? Estilo.Peligro : Estilo.Atencion;
        advertencia.Text = revision.Nivel == NivelVital.Normal ? "" : (revision.Nivel == NivelVital.Imposible ? "⚠ " : "") + revision.Mensaje;
        advertencia.Visible = advertencia.Text.Length > 0;
    }

    /// <summary>Explica el error dentro de la tarjeta y resalta las casillas hasta que se vuelvan a editar.</summary>
    internal void MarcarError(string mensaje)
    {
        advertencia.ForeColor = Estilo.Peligro;
        advertencia.Text = "⚠ " + mensaje;
        advertencia.Visible = true;
        (Controls.OfType<TextBox>().FirstOrDefault(cuadro => cuadro.Text.Trim().Length == 0) ?? primera).Focus();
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

    internal bool TieneValor => Texto() is { Length: > 0 } valor &&
        (valor == original || (FormatoValido(valor) && !advertencia.Text.StartsWith('⚠')));

    internal bool Imposible => advertencia.Text.StartsWith('⚠') ||
        (Texto() is { Length: > 0 } valor && valor != original && !FormatoValido(valor));

    private string PatronFormato => presion ? @"^[0-9]+/[0-9]+$" : decimalPermitido ? @"^[0-9]+([.,][0-9]+)?$" : @"^[0-9]+$";

    private bool FormatoValido(string valor) => Regex.IsMatch(valor, PatronFormato);

    internal string TextoActual => Texto();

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
        if (!FormatoValido(valor))
            throw Clinica.ErrorEnCampo(clave, presion ? "Completa la presión arterial con ambos números." : $"Escribe un valor numérico en {AccessibleName}.");
        if (RangosVitales.Revisar(clave, valor) is { Nivel: NivelVital.Imposible } revision)
            throw Clinica.ErrorEnCampo(clave, revision.Mensaje);
        return valor;
    }
}
