using System.Globalization;

namespace Gineco;

internal sealed record SugerenciaCuenta(string Usuario, string Nombre)
{
    public override string ToString() => $"{Nombre} · {Usuario}";

    internal bool Coincide(string prefijo) => Empieza(Usuario, prefijo) ||
        Nombre.Split(' ', StringSplitOptions.RemoveEmptyEntries).Prepend(Nombre).Any(parte => Empieza(parte, prefijo));

    private static bool Empieza(string texto, string prefijo) =>
        CultureInfo.GetCultureInfo("es").CompareInfo.IsPrefix(texto, prefijo, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);
}

internal sealed class SugerenciasDeAcceso : IDisposable
{
    private const int Limite = 8;
    private readonly TextBox usuario;
    private readonly TextBox clave;
    private readonly Func<IEnumerable<SugerenciaCuenta>> conocidas;
    private readonly Func<string, CancellationToken, Task<IReadOnlyList<SugerenciaCuenta>>>? buscar;
    private CancellationTokenSource? consulta;
    private bool eligiendo;

    internal ListBox Lista { get; } = new()
    {
        Name = "sugerenciasCuenta",
        AccessibleName = "Sugerencias de usuarios de Gineco",
        Width = 320,
        IntegralHeight = false,
        BorderStyle = BorderStyle.FixedSingle,
        BackColor = Estilo.Resalte,
        ForeColor = Estilo.Tinta,
        DrawMode = DrawMode.OwnerDrawFixed,
        ItemHeight = 32,
        Visible = false,
        Margin = new Padding(0, 0, 0, 8)
    };

    internal SugerenciasDeAcceso(TextBox usuario, TextBox clave, Func<IEnumerable<SugerenciaCuenta>> conocidas,
        Func<string, CancellationToken, Task<IReadOnlyList<SugerenciaCuenta>>>? buscar)
    {
        this.usuario = usuario;
        this.clave = clave;
        this.conocidas = conocidas;
        this.buscar = buscar;
        usuario.TextChanged += AlEscribir;
        usuario.KeyDown += TeclaDeUsuario;
        usuario.PreviewKeyDown += (_, evento) =>
            evento.IsInputKey = evento.KeyCode is Keys.Down or Keys.Escape;
        clave.Enter += (_, _) => Limpiar();
        Lista.KeyDown += TeclaDeLista;
        Lista.DrawItem += DibujarSugerencia;
        Estilo.HabilitarDobleBufer(Lista);
        Lista.PreviewKeyDown += (_, evento) =>
            evento.IsInputKey = evento.KeyCode is Keys.Enter or Keys.Escape;
        Lista.MouseDown += (_, evento) =>
        {
            if (evento.Button != MouseButtons.Left) return;
            int indice = Lista.IndexFromPoint(evento.Location);
            if (indice < 0) return;
            Lista.SelectedIndex = indice;
            Elegir();
        };
    }

    private void AlEscribir(object? remitente, EventArgs evento)
    {
        Limpiar();
        string prefijo = usuario.Text.Trim();
        if (eligiendo || prefijo.Length < 2) return;

        SugerenciaCuenta[] locales = [];
        try
        {
            locales = conocidas().Where(cuenta => cuenta.Coincide(prefijo)).ToArray();
            Mostrar(locales);
        }
        catch (Microsoft.Data.Sqlite.SqliteException) { }
        if (buscar is null || !usuario.IsHandleCreated) return;
        consulta = new();
        _ = Consultar(prefijo, locales, buscar, consulta.Token);
    }

    private async Task Consultar(string prefijo, SugerenciaCuenta[] locales,
        Func<string, CancellationToken, Task<IReadOnlyList<SugerenciaCuenta>>> proveedor, CancellationToken cancelacion)
    {
        try
        {
            await Task.Delay(250, cancelacion).ConfigureAwait(false);
            var remotas = await proveedor(prefijo, cancelacion).ConfigureAwait(false);
            cancelacion.ThrowIfCancellationRequested();
            await usuario.InvokeAsync(() => Mostrar(remotas.Concat(locales)), cancelacion).ConfigureAwait(false);
        }
        catch (InvalidOperationException) { }
        catch (Exception error) when (GestionarCuentaCompartida.FalloDeConexion(error)) { }
    }

    private void Mostrar(IEnumerable<SugerenciaCuenta> cuentas)
    {
        var opciones = cuentas.DistinctBy(cuenta => cuenta.Usuario, StringComparer.OrdinalIgnoreCase).Take(Limite).ToArray();
        string? seleccion = (Lista.SelectedItem as SugerenciaCuenta)?.Usuario;
        Lista.Items.Clear();
        Lista.Items.AddRange(opciones);
        Lista.Height = Math.Min(4, opciones.Length) * Lista.ItemHeight + 4;
        Lista.Visible = opciones.Length > 0;
        if (seleccion is not null)
            Lista.SelectedIndex = Array.FindIndex(opciones, opcion => opcion.Usuario == seleccion);
    }

    private void DibujarSugerencia(object? remitente, DrawItemEventArgs evento)
    {
        if (evento.Index < 0 || evento.Index >= Lista.Items.Count) return;
        bool seleccionada = evento.State.HasFlag(DrawItemState.Selected);
        using var fondo = new SolidBrush(seleccionada ? Estilo.Principal : Estilo.Resalte);
        evento.Graphics.FillRectangle(fondo, evento.Bounds);
        var area = new Rectangle(evento.Bounds.X + 10, evento.Bounds.Y, evento.Bounds.Width - 16, evento.Bounds.Height);
        TextRenderer.DrawText(evento.Graphics, Lista.GetItemText(Lista.Items[evento.Index]),
            seleccionada ? Estilo.LetraFuerte : Lista.Font, area, seleccionada ? Estilo.EnPrincipal : Estilo.Tinta,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        evento.DrawFocusRectangle();
    }

    private void TeclaDeUsuario(object? remitente, KeyEventArgs evento)
    {
        if (!Lista.Visible) return;
        if (evento.KeyCode == Keys.Escape) Limpiar();
        else if (evento.KeyCode == Keys.Down)
        {
            Lista.SelectedIndex = 0;
            Lista.Focus();
        }
        else return;
        evento.SuppressKeyPress = true;
    }

    private void TeclaDeLista(object? remitente, KeyEventArgs evento)
    {
        if (evento.KeyCode == Keys.Enter) Elegir();
        else if (evento.KeyCode == Keys.Escape)
        {
            Limpiar();
            usuario.Focus();
        }
        else return;
        evento.SuppressKeyPress = true;
    }

    private void Elegir()
    {
        if (Lista.SelectedItem is not SugerenciaCuenta seleccion) return;
        eligiendo = true;
        usuario.Text = seleccion.Usuario;
        eligiendo = false;
        Limpiar();
        clave.Focus();
    }

    internal void Limpiar()
    {
        CancelarConsulta();
        Lista.Visible = false;
        Lista.Items.Clear();
    }

    private void CancelarConsulta()
    {
        using var pendiente = consulta;
        consulta = null;
        pendiente?.Cancel();
    }

    public void Dispose()
    {
        CancelarConsulta();
        usuario.TextChanged -= AlEscribir;
    }
}
