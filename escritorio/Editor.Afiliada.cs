using Microsoft.Data.Sqlite;

namespace Gineco;

internal sealed partial class Editor
{
    private Label? alergiasPrevias;
    private string referenciaAlergia = "";
    private static readonly string[] DatosReutilizables = ["nombre", "cedula", "nss", "telefono", "ars", "direccion", "nacionalidad"];
    private readonly Dictionary<string, string> valoresImportados = [];
    private bool actualizandoAfiliada;

    private void CrearAlergias(FlowLayoutPanel pagina)
    {
        var guardadas = AlergiasRegistradas.Leer(valoresIniciales.GetValueOrDefault("alergias", ""),
            valoresIniciales.GetValueOrDefault("detalle_alergias", ""));
        valoresIniciales["alergias"] = guardadas.Respuesta;
        valoresIniciales["detalle_alergias"] = guardadas.Detalle;
        var alergias = AgregarSeleccion(pagina, "alergias", "Alergias", OpcionesClinicas.Atenciones);
        alergias.FlowDirection = FlowDirection.LeftToRight;
        var panel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
        pagina.Controls.Add(panel);
        AgregarCampo(panel, "detalle_alergias");
        AdaptarAncho(pagina, panel);
        panel.Visible = alergias.Valor == "Sí";
        alergias.Editada += (_, _) => panel.Visible = alergias.Valor == "Sí";
        alergiasPrevias = Estilo.Texto(referenciaAlergia, 10);
        AdaptaReferencia(pagina, alergiasPrevias);
        alergiasPrevias.ForeColor = Estilo.Secundario;
        alergiasPrevias.Visible = referenciaAlergia.Length > 0;
        pagina.Controls.Add(alergiasPrevias);
    }

    private static void AdaptaReferencia(Control pagina, Label referencia)
    {
        void Ajustar() => referencia.MaximumSize = new Size(Math.Max(180, pagina.ClientSize.Width - 70), 0);
        Ajustar();
        pagina.SizeChanged += (_, _) => Ajustar();
    }

    private void CrearAccionesAfiliada(FlowLayoutPanel pagina)
    {
        var tarjeta = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Estilo.Superficie,
            Padding = new Padding(12, 8, 12, 8),
            Margin = new Padding(0, 2, 0, 8)
        };
        Estilo.DibujarTarjeta(tarjeta);
        var rotulo = Estilo.Texto("Afiliación e historial clínico", 9, true);
        rotulo.ForeColor = Estilo.Principal;
        rotulo.Margin = new Padding(0, 0, 0, 4);
        var barra = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(430, 0), Margin = Padding.Empty };
        var buscar = Estilo.Boton("Buscar afiliada");
        buscar.Click += (_, _) => ConsultarAfiliada(vistaPrevia: false);
        ayudas.SetToolTip(buscar, "Autocompletar los datos a partir de la cédula, el NSS o el nombre de la paciente");
        var anteriores = Estilo.Boton("Historias anteriores");
        anteriores.Click += (_, _) => ConsultarAfiliada(vistaPrevia: true);
        ayudas.SetToolTip(anteriores, "Consultar visitas anteriores y compararlas con la atención actual");
        barra.Controls.Add(buscar);
        barra.Controls.Add(anteriores);
        tarjeta.Controls.AddRange([rotulo, barra]);
        pagina.Controls.Add(tarjeta);

        foreach (var clave in new[] { "cedula", "nss" })
        {
            campos[clave].Validated += (_, _) =>
            {
                if (anterior is null) ConsultarAfiliada(vistaPrevia: false, silenciosa: true);
            };
            campos[clave].TextChanged += (_, _) => LimpiarImportacion(clave);
        }
    }

    private void ConsultarAfiliada(bool vistaPrevia, bool silenciosa = false)
    {
        if (actualizandoAfiliada) return;
        try
        {
            var ids = Identificadores.Leer(campos["cedula"].Text, campos["nss"].Text);
            if (ids.Vacio && !silenciosa)
            {
                ConsultarPorNombre(vistaPrevia);
                return;
            }
            var resultado = archivo.BuscarAfiliada(usuario, ids);
            if (resultado.Conflicto)
            {
                MostrarAlergiaPrevia(null);
                MostrarAviso("Los identificadores coinciden con datos de distintas pacientes. Verifica la cédula y el NSS.");
                return;
            }
            if (vistaPrevia)
                AbrirHistoriasAnteriores(resultado);
            else if (resultado.Ultima is not null)
                AutocompletarAfiliada(resultado);
            else if (!silenciosa)
                MostrarAviso("No se encontraron datos para esos identificadores.");
        }
        catch (ArgumentException error)
        {
            if (!silenciosa) MostrarAviso(error.Message);
        }
        catch (Exception error) when (error is SqliteException or InvalidOperationException)
        {
            MostrarAviso("No se pudo consultar el historial de la afiliada.");
        }
    }

    /// <summary>Sin cédula ni NSS, busca por el nombre escrito y pide elegir la paciente de una lista,
    /// porque un nombre puede repetirse entre pacientes distintas.</summary>
    private void ConsultarPorNombre(bool vistaPrevia)
    {
        string nombre = campos["nombre"].Text.Trim();
        if (BusquedaPorNombre.Palabras(nombre).Sum(palabra => palabra.Length) < BusquedaPorNombre.MinimoCaracteres)
        {
            MostrarAviso("Escribe la cédula, el NSS o al menos tres letras del nombre de la paciente.");
            campos["nombre"].Focus();
            return;
        }
        var candidatas = archivo.BuscarAfiliadasPorNombre(usuario, nombre)
            .Select(candidata => candidata with { Historias = candidata.Historias.Where(historia => historia.Id != anterior?.Id).ToList() })
            .Where(candidata => candidata.Historias.Count > 0).ToList();
        if (candidatas.Count == 0)
        {
            MostrarAviso("No se encontraron pacientes con ese nombre. Escribe la cédula o el NSS si los tienes.");
            return;
        }
        if ((ElegirAfiliada ?? EleccionPredeterminada)(this, candidatas) is not { } elegida) return;
        var resultado = new ResultadoAfiliada(elegida.Historias);
        if (vistaPrevia)
        {
            AbrirHistoriasAnteriores(resultado);
            return;
        }
        actualizandoAfiliada = true;
        try { campos["nombre"].Text = elegida.Nombre; }
        finally { actualizandoAfiliada = false; }
        AutocompletarAfiliada(resultado);
        aviso.ForeColor = Estilo.Guardar;
        aviso.Text = $"Datos de {elegida.Nombre} completados desde su visita del {elegida.UltimaVisita:dd/MM/yyyy}. Revisa que correspondan a la paciente.";
        aviso.Visible = true;
    }

    private void AbrirHistoriasAnteriores(ResultadoAfiliada resultado)
    {
        var historias = resultado.Historias.Where(historia => historia.Id != anterior?.Id).ToArray();
        if (historias.Length == 0)
        {
            MostrarAviso("No hay historias anteriores disponibles para estos identificadores.");
            return;
        }
        var actual = new Atencion(anterior?.Id ?? 0, usuario, fecha.Value, LeerDatos(false, validarSignos: false), false);
        using var ventana = new VistaHistorias(historias, actual);
        ventana.ShowDialog(this);
    }

    private void AutocompletarAfiliada(ResultadoAfiliada resultado)
    {
        var ultima = resultado.Ultima!;
        var nombre = campos["nombre"].Text.Trim();
        if (nombre.Length > 0 && !string.Equals(nombre, ultima.Nombre, StringComparison.OrdinalIgnoreCase))
        {
            MostrarAlergiaPrevia(null);
            MostrarAviso("El nombre escrito no coincide con el registro. Verifica los datos de la afiliada.");
            return;
        }
        MostrarAlergiaPrevia(resultado.Historias.FirstOrDefault(historia => historia.Id != anterior?.Id &&
            AlergiasRegistradas.EsRespuestaExplicita(historia.Valor("alergias"))));
        actualizandoAfiliada = true;
        try
        {
            foreach (string clave in DatosReutilizables)
            {
                var valor = resultado.Historias.Select(historia => historia.Valor(clave)).FirstOrDefault(texto => texto.Length > 0);
                Importar(clave, valor ?? "");
            }
        }
        finally { actualizandoAfiliada = false; }
    }

    private void MostrarAlergiaPrevia(Atencion? previa)
    {
        referenciaAlergia = "";
        if (previa is not null)
        {
            var alergia = AlergiasRegistradas.Leer(previa.Valor("alergias"), previa.Valor("detalle_alergias"));
            string detalle = alergia.Detalle.Length == 0 ? "" : $" · {alergia.Detalle}";
            referenciaAlergia = $"Referencia del {previa.Fecha:dd/MM/yyyy}: {alergia.Respuesta}{detalle}";
        }
        if (alergiasPrevias is null) return;
        alergiasPrevias.Text = referenciaAlergia;
        alergiasPrevias.Visible = referenciaAlergia.Length > 0;
    }

    private void Importar(string clave, string valor)
    {
        if (campos[clave].Text.Trim().Length > 0 || valor.Length == 0) return;
        campos[clave].Text = valor;
        valoresImportados[clave] = campos[clave].Text;
    }

    private void LimpiarImportacion(string editado)
    {
        if (actualizandoAfiliada) return;
        MostrarAlergiaPrevia(null);
        if (valoresImportados.Count == 0) return;
        actualizandoAfiliada = true;
        try
        {
            foreach (var (clave, valor) in valoresImportados)
            {
                if (clave == editado) continue;
                if (campos[clave].Text == valor) campos[clave].Clear();
            }
            valoresImportados.Clear();
        }
        finally { actualizandoAfiliada = false; }
    }
}
