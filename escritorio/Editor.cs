using Microsoft.Data.Sqlite;

namespace Gineco;

internal sealed partial class Editor : Form
{
    internal static readonly string[] Secciones =
    [
        "Datos de la paciente", "Consulta y antecedentes", "Examen físico", "Signos vitales",
        "Pruebas de laboratorio", "Diagnóstico", "Manejo de medicamentos", "Origen de la enfermedad"
    ];

    private EntradaEstudios laboratorios;
    private EntradaEstudios sonografias;
    private PerfilAplicado? perfilAplicado;
    private readonly ComboBox perfil = new()
    {
        Name = "perfilHistoria",
        Width = 245,
        DropDownStyle = ComboBoxStyle.DropDownList,
        AccessibleName = "Perfil de la paciente"
    };
    private readonly Dictionary<string, string> valoresIniciales;
    private readonly Archivo archivo;
    private readonly Medico usuario;
    private readonly Atencion? anterior;
    private readonly Dictionary<string, TextBox> campos = [];
    private readonly Dictionary<string, SeleccionClinica> selecciones = [];
    private SugerenciasMedicacion? sugerencias;
    private readonly Dictionary<string, EntradaVital> vitales = [];
    private readonly List<Control> paginas = [];
    private readonly Panel contenido = new() { Dock = DockStyle.Fill, BackColor = Estilo.Papel };
    private readonly ListBox navegacion = new()
    {
        Name = "secciones",
        Dock = DockStyle.Fill,
        AccessibleName = "Secciones de la historia",
        IntegralHeight = false,
        BorderStyle = BorderStyle.None,
        DrawMode = DrawMode.OwnerDrawFixed
    };
    private readonly Label paciente = Estilo.Texto("", 23, true);
    private readonly Label aviso = Estilo.Texto("", 10);
    private readonly Label estadoPerfil = Estilo.Texto("", 10);
    private readonly Label estadoReserva = Estilo.Texto("", 10);
    private readonly ComboBox navegacionCompacta = new()
    {
        Name = "seccionesVentanaReducida",
        Dock = DockStyle.Top,
        DropDownStyle = ComboBoxStyle.DropDownList,
        AccessibleName = "Secciones de la historia en ventana reducida"
    };
    private readonly EntradaFecha fecha = new();
    private readonly TextBox motivo = new() { Width = 235 };
    private readonly Button retroceder = Estilo.Boton("Anterior");
    private readonly Button avanzar = Estilo.Boton("Siguiente");

    internal long HistoriaGuardada { get; private set; }
    internal bool SolicitaImpresion { get; private set; }
    private readonly bool imprimirAlFinalizar;
    private string? impedimentoDeEdicion;

    internal Editor(Archivo archivo, Medico usuario, Atencion? anterior, bool imprimirAlFinalizar = false)
    {
        this.archivo = archivo;
        this.imprimirAlFinalizar = imprimirAlFinalizar;
        this.usuario = usuario;
        this.anterior = anterior;
        perfilAplicado = anterior?.Perfil;
        valoresIniciales = new Dictionary<string, string>(anterior?.Campos ?? []);
        if (anterior is null) valoresIniciales["origen"] = OpcionesClinicas.Maternidad;
        perfil.Items.AddRange(archivo.LeerPerfiles().ToArray());
        perfil.SelectedIndex = -1;
        if (perfilAplicado is not null)
            perfil.SelectedItem = perfil.Items.Cast<PerfilClinico>().FirstOrDefault(opcion => opcion.Id == perfilAplicado.Id);
        (laboratorios, sonografias) = CrearEntradasDeEstudios(valoresIniciales);
        Estilo.Ventana(this);
        Text = "Historia clínica";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(1040, 660);
        MinimumSize = new Size(770, 505);
        fecha.Value = anterior?.Fecha ?? Clinica.HoraHospital();
        CrearPaginas();

        var cuerpo = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 0, 14, 0) };
        var lateral = CrearNavegacion();
        navegacionCompacta.Items.AddRange(Secciones);
        navegacionCompacta.SelectedIndexChanged += (_, _) => navegacion.SelectedIndex = navegacionCompacta.SelectedIndex;
        cuerpo.Controls.Add(contenido);
        cuerpo.Controls.Add(lateral);
        cuerpo.Controls.Add(navegacionCompacta);
        Controls.Add(cuerpo);
        Controls.Add(CrearAcciones());
        Controls.Add(CrearCabecera());
        campos["nombre"].TextChanged += (_, _) => ActualizarPaciente();
        ActualizarPaciente();
        navegacion.SelectedIndex = 0;
        cuerpo.SizeChanged += (_, _) => AjustarNavegacion(cuerpo, lateral);
        AjustarNavegacion(cuerpo, lateral);
        var rueda = new RuedaDeSeccion(this, () => paginas.FirstOrDefault(pagina => pagina.Visible));
        Application.AddMessageFilter(rueda);
        Disposed += (_, _) => Application.RemoveMessageFilter(rueda);
        PrepararAutoguardado();
        PrepararAtajos();
    }

    private Control CrearCabecera()
    {
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(20, 12, 20, 13)
        };
        string estado = anterior is null ? "Nueva historia" : anterior.Finalizada ? "Historia finalizada" : "Borrador";
        var contexto = Estilo.Texto(estado, 10, true);
        contexto.ForeColor = Estilo.Secundario;
        paciente.AutoSize = false;
        paciente.Height = 42;
        paciente.AutoEllipsis = true;
        paciente.AccessibleName = "Nombre de la paciente";
        panel.SizeChanged += (_, _) => paciente.Width = Math.Max(100, panel.ClientSize.Width - panel.Padding.Horizontal - 10);
        panel.Controls.Add(contexto);
        panel.Controls.Add(paciente);
        var opciones = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        var etiquetaPerfil = Estilo.Texto("Perfil clínico", 11, true);
        etiquetaPerfil.Margin = new Padding(3, 13, 10, 0);
        perfil.Margin = new Padding(0, 9, 10, 0);
        opciones.Controls.Add(etiquetaPerfil);
        opciones.Controls.Add(perfil);
        var aplicar = Estilo.Boton("Aplicar perfil");
        aplicar.Click += (_, _) => AplicarPerfil();
        opciones.Controls.Add(aplicar);
        estadoPerfil.MaximumSize = new Size(265, 0);
        estadoPerfil.Margin = new Padding(10, 5, 0, 0);
        opciones.Controls.Add(estadoPerfil);
        perfil.SelectedIndexChanged += (_, _) => ActualizarEstadoPerfil();
        ActualizarEstadoPerfil();
        panel.Controls.Add(opciones);
        return panel;
    }

    private void ActualizarPaciente() => paciente.Text = string.IsNullOrWhiteSpace(campos["nombre"].Text)
        ? "Paciente sin identificar" : campos["nombre"].Text.Trim();

    private Control CrearNavegacion()
    {
        var lateral = new Panel { Dock = DockStyle.Left, Width = 254, Padding = new Padding(8, 0, 14, 0) };
        var titulo = Estilo.Texto("Secciones", 10, true);
        titulo.Dock = DockStyle.Top;
        titulo.Padding = new Padding(5, 0, 0, 7);
        navegacion.BackColor = Estilo.Fondo;
        navegacion.ItemHeight = 38;
        navegacion.Items.AddRange(Secciones);
        navegacion.DrawItem += DibujarSeccion;
        titulo.Text = "Secciones · avance";
        navegacion.SelectedIndexChanged += (_, _) => MostrarSeccion();
        lateral.Controls.Add(navegacion);
        lateral.Controls.Add(titulo);
        return lateral;
    }

    private void DibujarSeccion(object? remitente, DrawItemEventArgs evento)
    {
        if (evento.Index < 0) return;
        bool seleccionada = evento.State.HasFlag(DrawItemState.Selected);
        bool contrasteAlto = seleccionada && SystemInformation.HighContrast;
        using var fondo = new SolidBrush(contrasteAlto ? Estilo.Principal : seleccionada ? Estilo.Resalte : Estilo.Fondo);
        evento.Graphics.FillRectangle(fondo, evento.Bounds);
        if (seleccionada)
        {
            using var indicador = new SolidBrush(Estilo.Principal);
            evento.Graphics.FillRectangle(indicador, evento.Bounds.X, evento.Bounds.Y, 3, evento.Bounds.Height);
        }
        var (marca, colorMarca) = MarcaDeSeccion(evento.Index);
        const int anchoMarca = 44;
        var texto = new Rectangle(evento.Bounds.X + 12, evento.Bounds.Y, evento.Bounds.Width - 20 - anchoMarca, evento.Bounds.Height);
        var color = contrasteAlto ? Estilo.EnPrincipal : Estilo.Tinta;
        TextRenderer.DrawText(evento.Graphics, Secciones[evento.Index], seleccionada ? Estilo.LetraFuerte : evento.Font, texto, color,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        var zonaMarca = new Rectangle(evento.Bounds.Right - anchoMarca - 6, evento.Bounds.Y, anchoMarca, evento.Bounds.Height);
        TextRenderer.DrawText(evento.Graphics, marca, Estilo.LetraFuerte, zonaMarca, contrasteAlto ? Estilo.EnPrincipal : colorMarca,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
        evento.DrawFocusRectangle();
    }

    private void MostrarSeccion()
    {
        int indice = navegacion.SelectedIndex;
        if (indice < 0) return;
        if (navegacionCompacta.SelectedIndex != indice) navegacionCompacta.SelectedIndex = indice;
        foreach (var pagina in paginas) pagina.Visible = pagina == paginas[indice];
        paginas[indice].BringToFront();
        if (Secciones[indice] == "Manejo de medicamentos") sugerencias?.Actualizar();
        retroceder.Enabled = indice > 0;
        avanzar.Enabled = indice < paginas.Count - 1;
    }

    private void AjustarNavegacion(Control cuerpo, Control lateral)
    {
        bool compacta = cuerpo.ClientSize.Height < navegacion.ItemHeight * Secciones.Length + 30 ||
            cuerpo.ClientSize.Width < LogicalToDeviceUnits(825);
        lateral.Visible = !compacta;
        navegacionCompacta.Visible = compacta;
    }

    private void ActualizarEstadoPerfil()
    {
        var aplicado = perfil.Items.Cast<PerfilClinico>().FirstOrDefault(opcion => opcion.Id == perfilAplicado?.Id);
        var elegido = perfil.SelectedItem as PerfilClinico;
        estadoPerfil.Text = aplicado is null ? "Sin perfil aplicado" : $"Aplicado: {aplicado.Nombre}";
        if (elegido is not null && elegido.Id != aplicado?.Id)
            estadoPerfil.Text += Environment.NewLine + $"Por aplicar: {elegido.Nombre}";
    }

    private void AplicarPerfil()
    {
        if (perfil.SelectedItem is not PerfilClinico elegido)
        {
            MostrarAviso("Elige paciente embarazada o paciente no embarazada.");
            return;
        }
        try
        {
            var datos = LeerDatos(false);
            perfilAplicado = Perfiles.Aplicar(elegido, datos, perfilAplicado);
            ActualizarEstadoPerfil();
            valoresIniciales.Clear();
            foreach (var dato in datos) valoresIniciales.Add(dato.Key, dato.Value);
            int seccion = navegacion.SelectedIndex;
            contenido.SuspendLayout();
            fecha.Parent?.Controls.Remove(fecha);
            foreach (var pagina in paginas) pagina.Dispose();
            paginas.Clear();
            campos.Clear();
            selecciones.Clear();
            vitales.Clear();
            (laboratorios, sonografias) = CrearEntradasDeEstudios(valoresIniciales);
            CrearPaginas();
            campos["nombre"].TextChanged += (_, _) => ActualizarPaciente();
            ActualizarPaciente();
            contenido.ResumeLayout(true);
            navegacion.SelectedIndex = seccion;
            MostrarSeccion();
            aviso.ForeColor = Estilo.Guardar;
            aviso.Text = $"Perfil aplicado: {elegido.Nombre}. Puedes editar todos los campos.";
            aviso.Visible = true;
        }
        catch (ArgumentException error) { MostrarAviso(error.Message); }
    }

    private void CrearPaginas()
    {
        CrearDatos();
        var consulta = Pagina(Secciones[1]);
        AgregarGrupo(consulta, "Motivo de consulta y breve historia clínica", "motivo");
        AgregarGrupo(consulta, "Antecedentes");
        CrearAtencionesPrevias(consulta);
        AgregarCampos(consulta, "antecedentes", "medicamentos");
        CrearAlergias(consulta);
        AgregarCampos(Pagina(Secciones[2]), "abdomen", "especuloscopia", "tacto");
        CrearVitales();
        CrearLaboratorios();
        AgregarCampos(Pagina(Secciones[5]), "diagnosticos");
        CrearManejo();
        var origen = Pagina(Secciones[7]);
        AgregarSeleccion(origen, "origen", "Selecciona el origen", OpcionesClinicas.Origen);
        foreach (var pagina in paginas) pagina.Controls.Add(new Panel { Width = 1, Height = 16 });
    }

    private void CrearAtencionesPrevias(FlowLayoutPanel pagina)
    {
        var previas = AgregarSeleccion(pagina, "previas", "Atenciones previas", OpcionesClinicas.Atenciones);
        previas.FlowDirection = FlowDirection.LeftToRight;
        var detalle = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        pagina.Controls.Add(detalle);
        AgregarCampo(detalle, "lugar");
        AdaptarAncho(pagina, detalle);
        detalle.Visible = previas.Valor == "Sí";
        previas.Editada += (_, _) => detalle.Visible = previas.Valor == "Sí";
    }

    private SeleccionClinica AgregarSeleccion(FlowLayoutPanel pagina, string clave, string etiqueta, string[] opciones)
    {
        var seleccion = new SeleccionClinica(clave, opciones, valoresIniciales.GetValueOrDefault(clave, ""));
        seleccion.Editada += (_, _) => navegacion.Invalidate();
        selecciones.Add(clave, seleccion);
        Estilo.Campo(pagina, etiqueta, seleccion);
        return seleccion;
    }

    private void CrearManejo()
    {
        var pagina = Pagina(Secciones[6]);
        AgregarCampo(pagina, "manejo");
        sugerencias = new SugerenciasMedicacion(
            () => archivo.SugerenciasDisponibles(perfilAplicado?.Id, campos["diagnosticos"].Text),
            texto => campos["manejo"].Text = RepertorioMedicacion.Anadir(campos["manejo"].Text, texto));
        pagina.Controls.Add(sugerencias);
        AdaptarAncho(pagina, sugerencias);
        AgregarSeleccion(pagina, "estatus", "Estatus del paciente", OpcionesClinicas.Estatus);
    }

    private void CrearDatos()
    {
        var pagina = Pagina(Secciones[0]);
        var cabecera = Cuadricula(pagina, 2);
        AgregarCampo(Celda(cabecera), "nombre");
        Estilo.Campo(Celda(cabecera), "Fecha y hora de atención", fecha);
        var identificadores = Cuadricula(pagina, 2);
        AgregarCampo(Celda(identificadores), "cedula");
        AgregarCampo(Celda(identificadores), "nss");
        CrearAccionesAfiliada(pagina);
        var contacto = Cuadricula(pagina, 3);
        foreach (string clave in new[] { "edad", "telefono", "ars" })
            AgregarCampo(Celda(contacto), clave);
        var domicilio = Cuadricula(pagina, 2);
        AgregarCampo(Celda(domicilio), "direccion");
        AgregarCampo(Celda(domicilio), "nacionalidad");
    }

    private static (EntradaEstudios Laboratorios, EntradaEstudios Sonografias) CrearEntradasDeEstudios(
        IReadOnlyDictionary<string, string> datos) =>
        (new(CatalogoEstudios.Laboratorio, datos.GetValueOrDefault("pruebas") ?? ""),
            new(CatalogoEstudios.Sonografias, datos.GetValueOrDefault("sonografias") ?? ""));

    private void CrearLaboratorios()
    {
        var pagina = Pagina(Secciones[4]);
        Estilo.Campo(pagina, "Pruebas de laboratorio indicadas", laboratorios);
        Estilo.Campo(pagina, "Sonografías", sonografias);
        AgregarCampo(pagina, "hallazgos");
        pagina.ClientSizeChanged += (_, _) =>
        {
            int ancho = Math.Max(160, pagina.ClientSize.Width - pagina.Padding.Horizontal - 20);
            laboratorios.AjustarAncho(ancho);
            sonografias.AjustarAncho(ancho);
        };
    }

    private void CrearVitales()
    {
        var pagina = Pagina(Secciones[3]);
        var columnas = Cuadricula(pagina, 2);
        AgregarVital(columnas, "ta", "Presión arterial");
        AgregarVital(columnas, "temperatura", "Temperatura");
        AgregarVital(columnas, "fc", "Frecuencia cardíaca");
        AgregarVital(columnas, "fr", "Frecuencia respiratoria");
        AgregarVital(columnas, "spo2", "Saturación de oxígeno");
        AgregarVital(columnas, "pc", "PC en 10 minutos");
    }

    private void AgregarVital(TableLayoutPanel columnas, string clave, string etiqueta)
    {
        var entrada = new EntradaVital(clave, etiqueta, valoresIniciales.GetValueOrDefault(clave, "")) { Name = clave };
        vitales.Add(clave, entrada);
        entrada.Editada += (_, _) =>
        {
            aviso.Visible = false;
            navegacion.Invalidate();
        };
        Estilo.Campo(Celda(columnas), etiqueta, entrada);
    }

    private FlowLayoutPanel Pagina(string titulo)
    {
        var pagina = Estilo.Columna();
        pagina.AutoScrollMargin = new Size(0, 20);
        pagina.Visible = false;
        var encabezado = Estilo.Texto(titulo, 18, true);
        encabezado.Margin = new Padding(0, 0, 0, 10);
        pagina.Controls.Add(encabezado);
        paginas.Add(pagina);
        contenido.Controls.Add(pagina);
        return pagina;
    }

    private static TableLayoutPanel Cuadricula(FlowLayoutPanel pagina, int columnas)
    {
        var tabla = new TableLayoutPanel { AutoSize = true, ColumnCount = columnas, Margin = Padding.Empty };
        for (int indice = 0; indice < columnas; indice++)
            tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columnas));
        pagina.ClientSizeChanged += (_, _) =>
            tabla.MinimumSize = new Size(Math.Max(0, pagina.ClientSize.Width - pagina.Padding.Horizontal - 20), 0);
        pagina.Controls.Add(tabla);
        return tabla;
    }

    private static FlowLayoutPanel Celda(TableLayoutPanel tabla)
    {
        var celda = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 14, 0)
        };
        tabla.Controls.Add(celda);
        return celda;
    }

    private void AgregarGrupo(FlowLayoutPanel pagina, string titulo, params string[] claves)
    {
        var encabezado = Estilo.Texto(titulo, 12, true);
        encabezado.ForeColor = Estilo.Principal;
        encabezado.Margin = new Padding(0, 12, 0, 2);
        pagina.Controls.Add(encabezado);
        AgregarCampos(pagina, claves);
    }

    private void AgregarCampos(FlowLayoutPanel pagina, params string[] claves)
    {
        foreach (var clave in claves) AgregarCampo(pagina, clave);
    }

    private void AgregarCampo(FlowLayoutPanel panel, string clave)
    {
        bool identificacion = Clinica.Secciones["Datos de la paciente"].ContainsKey(clave);
        bool larga = !identificacion && clave is not ("previas" or "lugar" or "alergias" or "estatus" or "origen");
        string etiqueta = Clinica.Secciones.Values.First(seccion => seccion.ContainsKey(clave))[clave];
        if (clave == "nombre") etiqueta += " (obligatorio)";
        if (clave == "motivo") etiqueta = "Motivo y evolución";
        var entrada = new TextBox
        {
            Name = clave,
            CharacterCasing = CharacterCasing.Upper,
            Text = valoresIniciales.GetValueOrDefault(clave, ""),
            Width = 185,
            Multiline = larga,
            ScrollBars = larga ? ScrollBars.Vertical : ScrollBars.None
        };
        if (Clinica.IdentificacionDestacada(clave)) entrada.Font = Estilo.LetraFuerte;
        if (clave == "nss") entrada.PlaceholderText = "NSS tal como está registrado";
        if (larga) entrada.Height = clave is "motivo" or "manejo" or "diagnosticos" ? 100 : 64;
        if (panel.Parent is TableLayoutPanel tabla)
            tabla.ClientSizeChanged += (_, _) => entrada.Width = Math.Max(110, tabla.Width / tabla.ColumnCount - 27);
        else
            AdaptarAncho(panel, entrada);
        entrada.TextChanged += (_, _) =>
        {
            aviso.Visible = false;
            navegacion.Invalidate();
        };
        campos.Add(clave, entrada);
        Estilo.Campo(panel, etiqueta, entrada);
    }

    private static void AdaptarAncho(FlowLayoutPanel panel, Control control)
    {
        panel.ClientSizeChanged += (_, _) =>
            control.Width = Math.Max(125, panel.ClientSize.Width - panel.Padding.Horizontal - 20);
    }

    private Control CrearAcciones()
    {
        var pie = new Panel { Dock = DockStyle.Bottom, AutoSize = true, BackColor = Estilo.Papel };
        aviso.Dock = DockStyle.Top;
        aviso.Padding = new Padding(18, 3, 0, 0);
        aviso.ForeColor = SystemInformation.HighContrast ? Estilo.Tinta : Color.FromArgb(155, 47, 34);
        aviso.Visible = false;
        var acciones = Estilo.Barra(DockStyle.Bottom);
        acciones.FlowDirection = FlowDirection.RightToLeft;
        SetAccion(acciones, "Cerrar", Close);
        SetAccion(acciones, "Descartar cambios", DescartarBorrador);
        if (anterior?.Finalizada == true)
        {
            ayudas.SetToolTip(SetAccion(acciones, "Guardar corrección", () => Guardar(true), Estilo.Guardar), "Guardar la corrección con su motivo (Ctrl+S)");
            motivo.PlaceholderText = "Motivo de la corrección";
            motivo.AccessibleName = "Motivo de la corrección";
            acciones.Controls.Add(motivo);
        }
        else
        {
            ayudas.SetToolTip(SetAccion(acciones, imprimirAlFinalizar ? "Finalizar e imprimir" : "Finalizar", () => Guardar(true), Estilo.Principal),
                "Cerrar la atención. Los cambios posteriores requerirán un motivo (Ctrl+Enter)");
            ayudas.SetToolTip(SetAccion(acciones, "Guardar borrador", () => Guardar(false), Estilo.Guardar), "Guardar sin finalizar (Ctrl+S)");
        }
        retroceder.Click += (_, _) => navegacion.SelectedIndex--;
        avanzar.Click += (_, _) => navegacion.SelectedIndex++;
        acciones.Controls.Add(avanzar);
        acciones.Controls.Add(retroceder);
        ayudas.SetToolTip(avanzar, "Sección siguiente (Ctrl+Av Pág)");
        ayudas.SetToolTip(retroceder, "Sección anterior (Ctrl+Re Pág)");
        pie.Controls.Add(acciones);
        estadoBorrador.Dock = DockStyle.Top;
        estadoBorrador.ForeColor = Estilo.Secundario;
        estadoBorrador.Padding = new Padding(18, 2, 0, 0);
        estadoBorrador.Visible = false;
        pie.Controls.Add(estadoBorrador);
        estadoReserva.Dock = DockStyle.Top;
        estadoReserva.Padding = new Padding(18, 2, 0, 0);
        estadoReserva.AccessibleRole = AccessibleRole.Alert;
        estadoReserva.Visible = false;
        pie.Controls.Add(estadoReserva);
        pie.Controls.Add(aviso);
        return pie;
    }

    private static Button SetAccion(Control barra, string texto, Action ejecutar, Color? color = null)
    {
        var boton = Estilo.Boton(texto, color);
        boton.Click += (_, _) => ejecutar();
        barra.Controls.Add(boton);
        return boton;
    }

    private Dictionary<string, string> LeerDatos(bool exigirNombre = true, bool validarSignos = true)
    {
        var datos = new Dictionary<string, string>(valoresIniciales);
        foreach (var (clave, campo) in campos) datos[clave] = campo.Text.Trim().ToUpperInvariant();
        foreach (var (clave, seleccion) in selecciones) datos[clave] = seleccion.Valor;
        if (datos["alergias"] != "Sí") datos["detalle_alergias"] = "";
        datos["pruebas"] = laboratorios.Valor();
        datos["sonografias"] = sonografias.Valor();
        if (exigirNombre && datos["nombre"].Length == 0)
        {
            navegacion.SelectedIndex = 0;
            campos["nombre"].Focus();
            MarcarError(campos["nombre"]);
            throw new ArgumentException("Escribe el nombre completo de la paciente.");
        }
        foreach (var (clave, entrada) in vitales)
        {
            try { datos[clave] = entrada.Valor(); }
            catch (ArgumentException) when (!validarSignos) { datos[clave] = ""; }
            catch (ArgumentException)
            {
                navegacion.SelectedIndex = 3;
                entrada.SelectNextControl(null, true, true, true, false);
                entrada.MarcarError();
                throw;
            }
        }
        return datos;
    }

    private void Guardar(bool finalizada)
    {
        if (impedimentoDeEdicion is not null)
        {
            MostrarAviso(impedimentoDeEdicion);
            return;
        }
        try
        {
            var datos = LeerDatos();
            if (finalizada) RevisarDetalles(datos);
            var actual = HistoriaActual(datos, finalizada);
            HistoriaGuardada = archivo.Guardar(usuario, actual, anterior, motivo.Text.Trim());
            guardadoConfirmado = true;
            SolicitaImpresion = finalizada && imprimirAlFinalizar && anterior?.Finalizada != true;
            DialogResult = DialogResult.OK;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            MostrarAviso(error.Message);
        }
        catch (SqliteException)
        {
            MostrarAviso("No se pudo guardar la historia. Vuelve a intentarlo.");
        }
    }

    private Atencion HistoriaActual(Dictionary<string, string> datos, bool finalizada) =>
        new(anterior?.Id ?? 0, anterior?.Responsable ?? usuario, fecha.Value, datos, finalizada) { Perfil = perfilAplicado };

    internal void AvisarEdicion(string mensaje, bool impedirGuardado = false)
    {
        if (impedirGuardado) impedimentoDeEdicion = mensaje;
        estadoReserva.Text = impedimentoDeEdicion ?? mensaje;
        estadoReserva.Visible = estadoReserva.Text.Length > 0;
    }

    private void RevisarDetalles(Dictionary<string, string> datos)
    {
        if (Clinica.DetallePendiente(datos) is { } pendiente)
        {
            navegacion.SelectedIndex = 1;
            campos[pendiente.Campo].Focus();
            MarcarError(campos[pendiente.Campo]);
            throw new ArgumentException(pendiente.Mensaje);
        }
        if (laboratorios.FaltaDetalle)
        {
            navegacion.SelectedIndex = 4;
            laboratorios.EnfocarDetalle();
            throw new ArgumentException("Completa el detalle de otros análisis antes de finalizar.");
        }
        if (sonografias.FaltaDetalle)
        {
            navegacion.SelectedIndex = 4;
            sonografias.EnfocarDetalle();
            throw new ArgumentException("Especifica las otras sonografías antes de finalizar.");
        }
    }

    internal void EnfocarCampo(string clave)
    {
        var campo = Controls.Find(clave == "pruebas" ? "laboratorios" : clave, true).FirstOrDefault();
        if (campo is null) return;
        int indice = paginas.FindIndex(pagina => pagina.Contains(campo));
        if (indice >= 0) navegacion.SelectedIndex = indice;
        if (!campo.Focus()) campo.SelectNextControl(null, true, true, true, false);
    }

    private void MostrarAviso(string mensaje)
    {
        aviso.ForeColor = SystemInformation.HighContrast ? Estilo.Tinta : Color.FromArgb(155, 47, 34);
        aviso.Text = mensaje;
        aviso.AccessibleRole = AccessibleRole.Alert;
        aviso.Visible = true;
    }
}
