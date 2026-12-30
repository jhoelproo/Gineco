namespace Gineco;

internal sealed record RespuestaRevision(bool Continuar, string? Campo = null);

/// <summary>Confirmaciones que el editor pide antes de guardar: la revisión de campos al finalizar,
/// la fecha de atención inusual y la elección de afiliada por nombre. Son delegados para que las
/// pruebas automáticas puedan responder sin abrir ventanas modales.</summary>
internal sealed partial class Editor
{
    internal static Func<IWin32Window, ExportacionPreparada, bool, RespuestaRevision> RevisionPredeterminada { get; set; } = MostrarRevision;
    internal static Func<IWin32Window, string, bool> ConfirmacionPredeterminada { get; set; } = MostrarConfirmacion;
    internal static Func<IWin32Window, IReadOnlyList<CandidataAfiliada>, CandidataAfiliada?> EleccionPredeterminada { get; set; } = MostrarEleccion;

    internal Func<IWin32Window, ExportacionPreparada, bool, RespuestaRevision>? RevisarFinalizacion;
    internal Func<IWin32Window, string, bool>? Confirmar;
    internal Func<IWin32Window, IReadOnlyList<CandidataAfiliada>, CandidataAfiliada?>? ElegirAfiliada;

    private static RespuestaRevision MostrarRevision(IWin32Window duena, ExportacionPreparada preparada, bool imprimir)
    {
        using var revision = new RevisionExportacion(preparada, imprimir, finalizar: true);
        var respuesta = revision.ShowDialog(duena);
        return respuesta == DialogResult.OK ? new(true)
            : new(false, respuesta == DialogResult.Retry ? revision.CampoParaRevisar : null);
    }

    private static bool MostrarConfirmacion(IWin32Window duena, string mensaje) =>
        MessageBox.Show(duena, mensaje, Clinica.Titulo, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private static CandidataAfiliada? MostrarEleccion(IWin32Window duena, IReadOnlyList<CandidataAfiliada> candidatas)
    {
        using var ventana = new SeleccionAfiliada(candidatas);
        return ventana.ShowDialog(duena) == DialogResult.OK ? ventana.Elegida : null;
    }

    /// <summary>Devuelve falso si el médico prefiere volver a revisar antes de guardar.</summary>
    private bool ConfirmarAntesDeGuardar(Atencion actual, bool finalizada)
    {
        if (Clinica.RevisarFecha(actual.Fecha, anterior?.Fecha, Clinica.HoraHospital()) is { } aviso && !ConfirmarFecha(aviso))
        {
            EnfocarFecha();
            return false;
        }
        if (!finalizada || anterior?.Finalizada == true) return true;
        var revisiones = Perfiles.Revisiones(actual);
        if (revisiones.Count == 0) return true;
        RespuestaRevision respuesta;
        using (EnfocarPaciente())
            respuesta = (RevisarFinalizacion ?? RevisionPredeterminada)(this, new(actual, revisiones, []), imprimirAlFinalizar);
        if (respuesta.Continuar) return true;
        if (respuesta.Campo is { } campo) EnfocarCampo(campo);
        return false;
    }

    private bool ConfirmarFecha(string aviso)
    {
        using var foco = EnfocarPaciente();
        return (Confirmar ?? ConfirmacionPredeterminada)(this, aviso);
    }

    private void EnfocarFecha()
    {
        navegacion.SelectedIndex = 0;
        fecha.Focus();
    }
}

/// <summary>Lista de pacientes encontradas por nombre para que el médico elija la correcta.</summary>
internal sealed class SeleccionAfiliada : Form
{
    private readonly DataGridView tabla = Estilo.Tabla("Pacientes encontradas");
    internal CandidataAfiliada? Elegida => tabla.CurrentRow?.DataBoundItem as CandidataAfiliada;

    internal SeleccionAfiliada(IReadOnlyList<CandidataAfiliada> candidatas)
    {
        Estilo.Ventana(this);
        Text = "Elegir paciente";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(820, 440);
        MinimumSize = new Size(600, 320);
        Estilo.PresentarTabla(tabla);
        tabla.ReadOnly = true;
        tabla.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Paciente", DataPropertyName = nameof(CandidataAfiliada.Paciente), FillWeight = 40 });
        tabla.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Cédula", DataPropertyName = nameof(CandidataAfiliada.CedulaVisible), FillWeight = 18 });
        tabla.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "NSS", DataPropertyName = nameof(CandidataAfiliada.NssVisible), FillWeight = 16 });
        tabla.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Última visita", DataPropertyName = nameof(CandidataAfiliada.Ultima), FillWeight = 22 });
        tabla.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Visitas", DataPropertyName = nameof(CandidataAfiliada.Visitas), FillWeight = 9 });
        tabla.DataSource = candidatas.ToList();

        var usar = Estilo.Boton("Usar esta paciente", Estilo.Principal);
        usar.Name = "usarAfiliada";
        usar.DialogResult = DialogResult.OK;
        var cancelar = Estilo.Boton("Cancelar");
        cancelar.DialogResult = DialogResult.Cancel;
        tabla.CellDoubleClick += (_, evento) => { if (evento.RowIndex >= 0) DialogResult = DialogResult.OK; };
        tabla.KeyDown += (_, evento) =>
        {
            if (evento.KeyCode != Keys.Enter) return;
            evento.SuppressKeyPress = true;
            DialogResult = DialogResult.OK;
        };
        var pie = Estilo.Barra(DockStyle.Bottom);
        pie.FlowDirection = FlowDirection.RightToLeft;
        pie.Controls.AddRange([usar, cancelar]);
        var marco = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 8, 16, 8) };
        marco.Controls.Add(tabla);
        Controls.Add(marco);
        Controls.Add(pie);
        Controls.Add(Estilo.Encabezado(Text, candidatas.Count == 1
            ? "Se encontró una paciente con ese nombre. Comprueba la cédula y la última visita antes de usarla."
            : $"Se encontraron {candidatas.Count} pacientes. Elige la correcta por su cédula, NSS y última visita."));
        AcceptButton = usar;
        CancelButton = cancelar;
        Shown += (_, _) => tabla.Focus();
    }
}
