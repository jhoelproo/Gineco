namespace Gineco;

internal sealed record EdicionEstudios(string[] Habituales, bool Otros, string Detalle);

internal sealed class EntradaEstudios : FlowLayoutPanel
{
    private readonly CheckBox[] habituales;
    private readonly CheckBox otros;
    private readonly TextBox detalle = new()
    {
        CharacterCasing = CharacterCasing.Upper,
        Multiline = true,
        Height = 68,
        Width = 320,
        ScrollBars = ScrollBars.Vertical
    };

    internal EntradaEstudios(CatalogoEstudios catalogo, string guardado)
    {
        Name = catalogo.NombreControl;
        otros = Casilla(catalogo.EtiquetaOtros);
        detalle.Font = Estilo.LetraFuerte;
        detalle.Name = catalogo.NombreDetalle;
        detalle.AccessibleName = catalogo.EtiquetaDetalle;
        AutoSize = true;
        FlowDirection = FlowDirection.TopDown;
        WrapContents = false;
        Margin = new Padding(0, 0, 0, 12);
        var estudios = catalogo.Leer(guardado);
        var opciones = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = Padding.Empty };
        opciones.ColumnStyles.Add(new ColumnStyle { SizeType = SizeType.AutoSize });
        opciones.ColumnStyles.Add(new ColumnStyle { SizeType = SizeType.AutoSize });
        habituales = catalogo.Opciones.Select(Casilla).ToArray();
        foreach (var casilla in habituales)
        {
            casilla.Checked = estudios.Habituales.Contains(casilla.Text);
            casilla.Tag = casilla.Text;
            casilla.Text = casilla.Text.ToUpperInvariant();
            casilla.Font = Estilo.LetraFuerte;
            opciones.Controls.Add(casilla);
        }

        Controls.Add(opciones);
        Controls.Add(otros);
        detalle.Text = estudios.Otros.ReplaceLineEndings(Environment.NewLine);
        otros.Checked = detalle.Text.Length > 0;
        otros.CheckedChanged += (_, _) => detalle.Visible = otros.Checked;
        detalle.Visible = otros.Checked;
        Controls.Add(detalle);
    }

    internal void AjustarAncho(int ancho) => detalle.Width = ancho;
    internal bool FaltaDetalle => otros.Checked && string.IsNullOrWhiteSpace(detalle.Text);
    internal void EnfocarDetalle() => detalle.Focus();

    internal EdicionEstudios CapturarEdicion() => new(
        habituales.Where(casilla => casilla.Checked).Select(casilla => (string)casilla.Tag!).ToArray(),
        otros.Checked, detalle.Text);

    internal void RestaurarEdicion(EdicionEstudios datos)
    {
        foreach (var casilla in habituales) casilla.Checked = datos.Habituales.Contains((string)casilla.Tag!);
        detalle.Text = datos.Detalle;
        otros.Checked = datos.Otros;
    }

    internal string Valor() => new EstudiosIndicados(
        habituales.Where(casilla => casilla.Checked).Select(casilla => (string)casilla.Tag!).ToArray(),
        otros.Checked ? detalle.Text : "").Guardar();

    private static CheckBox Casilla(string texto) => new()
    {
        Text = texto,
        AutoSize = true,
        MinimumSize = new Size(0, 30),
        Margin = new Padding(3, 2, 18, 2)
    };
}
