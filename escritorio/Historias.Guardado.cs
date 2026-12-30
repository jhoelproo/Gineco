namespace Gineco;

/// <summary>Confirmación que aparece al volver del editor: qué se guardó y dónde encontrarlo si la
/// vista actual no lo muestra.</summary>
internal sealed partial class Historias
{
    private const int DuracionAvisoGuardado = 30_000;
    private (long Historia, string Accion)? ultimoGuardado;
    private readonly Label textoGuardado = Estilo.Texto("", 10, true);
    private readonly Button verGuardada = Estilo.Boton("");
    private readonly System.Windows.Forms.Timer ocultarGuardado = new() { Interval = DuracionAvisoGuardado };
    private readonly TableLayoutPanel avisoGuardado = new()
    {
        Name = "avisoGuardado",
        Dock = DockStyle.Bottom,
        AutoSize = true,
        ColumnCount = 2,
        RowCount = 1,
        Visible = false,
        BackColor = Estilo.FondoExito,
        Padding = new Padding(18, 5, 16, 5)
    };

    private Control CrearAvisoGuardado()
    {
        avisoGuardado.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        avisoGuardado.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        avisoGuardado.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        textoGuardado.Name = "textoGuardado";
        textoGuardado.ForeColor = Estilo.Tinta;
        textoGuardado.AccessibleRole = AccessibleRole.Alert;
        textoGuardado.AutoSize = false;
        textoGuardado.AutoEllipsis = true;
        textoGuardado.TextAlign = ContentAlignment.MiddleLeft;
        textoGuardado.Height = 26;
        textoGuardado.Dock = DockStyle.Fill;
        textoGuardado.Margin = Padding.Empty;
        verGuardada.Name = "verGuardada";
        verGuardada.Margin = new Padding(12, 0, 0, 0);
        verGuardada.Click += (_, _) => VerGuardada();
        avisoGuardado.Controls.Add(textoGuardado, 0, 0);
        avisoGuardado.Controls.Add(verGuardada, 1, 0);
        avisoGuardado.Paint += (_, evento) =>
        {
            using var linea = new Pen(Estilo.Exito);
            evento.Graphics.DrawLine(linea, 0, 0, avisoGuardado.Width, 0);
        };
        ocultarGuardado.Tick += (_, _) =>
        {
            ultimoGuardado = null;
            ActualizarAvisoGuardado([]);
            ActualizarAcciones();
        };
        Disposed += (_, _) => ocultarGuardado.Dispose();
        return avisoGuardado;
    }

    private void RegistrarGuardado(Editor editor)
    {
        ultimoGuardado = (editor.HistoriaGuardada, editor.ResultadoGuardado);
        ocultarGuardado.Stop();
        ocultarGuardado.Start();
    }

    private void ActualizarAvisoGuardado(List<FilaHistoria> visibles)
    {
        var fila = ultimoGuardado is { } guardado ? filasBandeja.FirstOrDefault(f => f.Atencion?.Id == guardado.Historia) : null;
        if (fila is null)
        {
            ultimoGuardado = null;
            ocultarGuardado.Stop();
            avisoGuardado.Visible = false;
            return;
        }
        string texto = $"✓ {ultimoGuardado!.Value.Accion}: {fila.Nombre}";
        bool anunciar = textoGuardado.Text != texto || !avisoGuardado.Visible;
        textoGuardado.Text = texto;
        verGuardada.Text = $"Ver en «{filtros.Single(filtro => filtro.Estado == fila.Listado).Nombre}»";
        verGuardada.Visible = visibles.All(visible => visible.Clave != fila.Clave);
        avisoGuardado.Visible = true;
        if (anunciar) Estilo.Anunciar(textoGuardado);
    }

    private void VerGuardada()
    {
        if (ultimoGuardado is not { } guardado ||
            filasBandeja.FirstOrDefault(fila => fila.Atencion?.Id == guardado.Historia) is not { } destino) return;
        buscar.Clear();
        if (!FiltroDeHistorias.Incluye(Periodo, destino.FechaBandeja, Clinica.HoraHospital()))
            periodoBandeja.SelectedIndex = (int)PeriodoBandeja.TodasLasFechas;
        filtros.Single(filtro => filtro.Estado == destino.Listado).Boton.Checked = true;
        if (lista.Rows.Cast<DataGridViewRow>().FirstOrDefault(fila => (fila.DataBoundItem as FilaHistoria)?.Clave == destino.Clave) is not { } encontrada) return;
        lista.CurrentCell = encontrada.Cells[0];
        lista.Focus();
    }
}
