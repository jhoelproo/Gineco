using System.ComponentModel;
using System.Drawing.Printing;
using System.Media;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Gineco;

internal sealed partial class Historias
{
    private List<FilaAdmision> admisiones = [];
    private readonly HashSet<Guid> llegadasRecientes = [];
    private readonly Label conexion = Estilo.Texto("", 10);
    private readonly System.Windows.Forms.Timer consulta = new() { Interval = 5000 };
    private readonly CancellationTokenSource cierre = new();
    private EnlaceAdmision? enlace;
    private HttpClient? http;
    private bool recibiendo;
    private DateTimeOffset? ultimaSincronizacion;
    private readonly PrinterSettings? impresora;

    private void PrepararRecepcion(Control cabecera, Func<HttpClient?>? conectar)
    {
        conexion.AutoSize = true;
        conexion.ForeColor = Estilo.Secundario;
        conexion.Margin = new Padding(0, 3, 0, 0);
        cabecera.Controls.Add(conexion);
        ultimaSincronizacion = archivo.UltimaSincronizacion();
        try
        {
            http = conectar?.Invoke();
            if (http is not null)
            {
                enlace = new(http, conectar == EnlaceAdmision.DesdeEstacion ? EnlaceAdmision.TokenRetiro() : null);
                MostrarConexion("Conectando con Admisión…");
                consulta.Tick += async (_, _) => await Recibir();
                Shown += async (_, _) => { consulta.Start(); await Recibir(); };
            }
            else MostrarConexion("Admisión sin configurar");
        }
        catch (ArgumentException error) { MostrarConexion(error.Message); }
        Disposed += LiberarRecepcion;
    }

    private void LiberarRecepcion(object? sender, EventArgs args)
    {
        Disposed -= LiberarRecepcion;
        consulta.Dispose();
        cierre.Cancel();
        http?.Dispose();
        cierre.Dispose();
    }

    internal async Task Recibir()
    {
        if (recibiendo || enlace is null) return;
        recibiendo = true;
        try
        {
            var (activo, alDia) = await SincronizarConAdmision(enlace, cierre.Token);
            ActualizarConexion(activo, alDia);
        }
        catch (HttpRequestException error) when (error.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            MostrarConexion("Admisión requiere vincular esta PC de consulta");
        }
        catch (Exception error) when (ErrorDeSincronizacion(error))
        {
            MostrarConexion("Admisión sin conexión · Reintentando");
        }
        finally { recibiendo = false; }
    }

    private async Task<(bool Activo, bool AlDia)> SincronizarConAdmision(EnlaceAdmision cliente, CancellationToken cancelacion)
    {
        var previas = admisiones.Select(a => a.Id).ToHashSet();
        bool admisionAlDia = await cliente.Sincronizar(archivo, n =>
        {
            Recargar();
            RegistrarLlegadasRecientes(previas);
            Avisar(n);
        }, cancelacion);
        cancelacion.ThrowIfCancellationRequested();
        var (activo, cambios, listadoAlDia) = await cliente.SincronizarListado(archivo, cancelacion);
        cancelacion.ThrowIfCancellationRequested();
        if (cambios) Recargar();
        var (retiros, retirosAlDia) = await cliente.SincronizarRetiros(archivo, cancelacion);
        cancelacion.ThrowIfCancellationRequested();
        if (retiros) Recargar();
        return (activo, admisionAlDia && listadoAlDia && retirosAlDia);
    }

    private static bool ErrorDeSincronizacion(Exception error) => error is HttpRequestException or OperationCanceledException
        or JsonException or InvalidDataException or SqliteException or IOException;

    private void ActualizarConexion(bool activo, bool alDia)
    {
        if (activo && alDia)
        {
            var instante = DateTimeOffset.UtcNow;
            archivo.RegistrarSincronizacion(instante);
            ultimaSincronizacion = instante;
        }

        MostrarConexion(!activo ? "Admisión conectada · Solo listado local"
            : alDia ? "Admisión conectada" : archivo.RetirosPendientes().Count > 0
                ? "Admisión conectada · Retiros por sincronizar" : "Sincronizando listado…");
    }

    private void MostrarConexion(string estado)
    {
        if (IsDisposed) return;
        puntoConexion.ForeColor = estado switch
        {
            "Admisión conectada" => Estilo.Exito,
            _ when estado.Contains("sin conexión", StringComparison.Ordinal) || estado.Contains("requiere", StringComparison.Ordinal) => Estilo.Peligro,
            _ when estado.Contains("sin configurar", StringComparison.Ordinal) => Estilo.Secundario,
            _ => Estilo.Atencion
        };
        ayudas.SetToolTip(conexion, estado);
        conexion.Text = ultimaSincronizacion is { } instante
            ? $"{estado} · Última sincronización {Clinica.FechaPresentada(Clinica.HoraHospital(instante))}"
            : estado;
    }

    internal bool EsLlegadaReciente(Guid derivacion) => llegadasRecientes.Contains(derivacion);

    internal void DescartarLlegadaReciente(Guid? derivacion)
    {
        if (derivacion is { } id && llegadasRecientes.Remove(id)) lista.Invalidate();
    }

    private void RegistrarLlegadasRecientes(HashSet<Guid> previas)
    {
        foreach (var admision in admisiones.Where(a => !a.Historia.HasValue && !previas.Contains(a.Id)))
            llegadasRecientes.Add(admision.Id);
        lista.Invalidate();
    }

    private void PintarLlegadaReciente(object? remitente, DataGridViewRowPostPaintEventArgs evento)
    {
        if (evento.RowIndex < 0 || SystemInformation.HighContrast ||
            lista.Rows[evento.RowIndex].DataBoundItem is not FilaHistoria { Admision.Id: var id, Situacion: EstadoConsulta.Pendiente } ||
            !llegadasRecientes.Contains(id)) return;
        using var pincel = new SolidBrush(Estilo.Atencion);
        evento.Graphics.FillRectangle(pincel, evento.RowBounds.Left, evento.RowBounds.Top + 2, 4, evento.RowBounds.Height - 4);
    }

    private void Avisar(int cantidad)
    {
        var ventana = ActiveForm is { } activa && activa is not BloqueoDeSesion ? activa : this;
        var aviso = new Label
        {
            Text = cantidad == 1 ? "Nueva paciente de Admisión" : $"{cantidad} pacientes de Admisión",
            Font = Estilo.Fuente(10, true),
            AutoSize = true,
            Padding = new Padding(14, 10, 14, 10),
            BackColor = SystemInformation.HighContrast ? Estilo.Papel : Color.FromArgb(255, 239, 182),
            ForeColor = SystemInformation.HighContrast ? Estilo.Tinta : Color.FromArgb(78, 52, 0),
            Cursor = Cursors.Hand,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            AccessibleRole = AccessibleRole.Alert
        };
        aviso.Paint += (_, evento) =>
        {
            using var borde = new Pen(Estilo.Atencion);
            evento.Graphics.DrawRectangle(borde, 0, 0, aviso.Width - 1, aviso.Height - 1);
        };
        aviso.Click += (_, _) =>
        {
            if (filtros.FirstOrDefault(f => f.Estado == EstadoConsulta.Pendiente).Boton is { } pendientes)
                pendientes.Checked = true;
            lista.Focus();
            aviso.Dispose();
        };
        ventana.Controls.Add(aviso);
        aviso.Location = new Point(Math.Max(0, ventana.ClientSize.Width - aviso.Width - 14), 12);
        aviso.BringToFront();
        SystemSounds.Asterisk.Play();
        var ocultar = new System.Windows.Forms.Timer { Interval = 8500 };
        ocultar.Tick += (_, _) => aviso.Dispose();
        aviso.Disposed += (_, _) => ocultar.Dispose();
        ocultar.Start();
    }

    private void ColorearEstado(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || lista.Rows[e.RowIndex].DataBoundItem is not FilaHistoria fila || SystemInformation.HighContrast) return;
        string propiedad = lista.Columns[e.ColumnIndex].DataPropertyName;
        if (propiedad is nameof(FilaHistoria.Cedula) or nameof(FilaHistoria.Visita) &&
            string.IsNullOrWhiteSpace(Convert.ToString(e.Value)))
        {
            e.Value = "—";
            e.CellStyle!.ForeColor = Estilo.Secundario;
            return;
        }
        if (propiedad != nameof(FilaHistoria.Estado)) return;
        var (_, tinta) = ColoresEstado(fila);
        e.CellStyle!.ForeColor = tinta;
        e.CellStyle.SelectionBackColor = Estilo.Principal;
        e.CellStyle.SelectionForeColor = Estilo.EnPrincipal;
    }

    private void PintarCeldaBandeja(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0 || lista.Columns[e.ColumnIndex].DataPropertyName != nameof(FilaHistoria.Estado) ||
            lista.Rows[e.RowIndex].DataBoundItem is not FilaHistoria fila || SystemInformation.HighContrast) return;
        e.PaintBackground(e.ClipBounds, true);
        bool seleccionada = (e.State & DataGridViewElementStates.Selected) != 0;
        var (fondo, tinta) = ColoresEstado(fila);
        string texto = Convert.ToString(e.FormattedValue) ?? "";
        var medido = TextRenderer.MeasureText(texto, Estilo.Fuente(9, true));
        int ancho = Math.Min(e.CellBounds.Width - 14, medido.Width + 16);
        int alto = Math.Min(e.CellBounds.Height - 12, 26);
        var pildora = new Rectangle(e.CellBounds.X + 8, e.CellBounds.Y + (e.CellBounds.Height - alto) / 2, ancho, alto);
        using (var relleno = new SolidBrush(seleccionada ? Color.FromArgb(40, 255, 255, 255) : fondo))
            e.Graphics!.FillRectangle(relleno, pildora);
        if (seleccionada)
        {
            using var borde = new Pen(Color.FromArgb(140, 255, 255, 255));
            e.Graphics.DrawRectangle(borde, pildora.X, pildora.Y, pildora.Width - 1, pildora.Height - 1);
        }
        TextRenderer.DrawText(e.Graphics!, texto, Estilo.Fuente(9, true), pildora,
            seleccionada ? Estilo.EnPrincipal : tinta, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        e.Handled = true;
    }

    private static (Color Fondo, Color Tinta) ColoresEstado(FilaHistoria fila) =>
        fila.Impresion == EstadoTrabajoImpresion.Error ? (Estilo.FondoPeligro, Estilo.Peligro) : fila.Situacion switch
        {
            EstadoConsulta.Pendiente => (Estilo.FondoAtencion, Estilo.Atencion),
            EstadoConsulta.EnAtencion => (Estilo.FondoInsignia, Estilo.Principal),
            EstadoConsulta.Impresa or EstadoConsulta.Finalizada => (Estilo.FondoExito, Estilo.Exito),
            _ => (Estilo.Fondo, Estilo.Secundario)
        };

    private void Imprimir(Atencion historia)
    {
        var preparada = archivo.PrepararExportacion(historia);
        using var revision = new RevisionExportacion(preparada, imprimir: true);
        DialogResult respuesta;
        using (EnfocarSeleccion()) respuesta = revision.ShowDialog(this);
        if (respuesta == DialogResult.Retry) Editar(historia, revision.CampoParaRevisar);
        if (respuesta != DialogResult.OK) return;
        var configurada = impresora ?? new PrinterSettings();
        var trabajo = new TrabajoImpresion(historia.Id, historia.Version, configurada.PrinterName, $"Gineco {Guid.NewGuid():N}",
            DateTimeOffset.UtcNow, configurada.PrintToFile ? EstadoTrabajoImpresion.Aceptado : EstadoTrabajoImpresion.EnCola);
        try { Impresion.Enviar(preparada.Atencion, configurada, trabajo.Documento); }
        catch (Exception error) when (error is InvalidPrinterException or InvalidOperationException or Win32Exception or ExternalException or IOException)
        {
            try { archivo.RegistrarTrabajoDeImpresion(trabajo with { Estado = EstadoTrabajoImpresion.Error, Documento = "" }); Recargar(); }
            catch (SqliteException) { }
            MessageBox.Show(this, "La historia está guardada. Comprueba la impresora y pulsa Reintentar impresión.", "Impresión", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        try
        {
            archivo.RegistrarImpresion(historia, trabajo);
            Recargar();
            resultados.Text = "Enviada a la impresora";
        }
        catch (Exception error) when (error is SqliteException or InvalidOperationException)
        {
            MessageBox.Show(this, "Windows aceptó la impresión. No se pudo actualizar el estado. Comprueba la cola antes de reimprimir.", this.Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
