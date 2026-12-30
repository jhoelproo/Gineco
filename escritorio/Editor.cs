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
    private readonly Label progresoHistoria = Estilo.Texto("", 9, true);
    private readonly Panel barraProgresoVisual = new() { Height = 6, Width = 140, Margin = new Padding(10, 9, 0, 0) };
    private int porcentajeProgreso;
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
    internal const int AnchoMinimoNavegacionLateral = 860;
    private const int MargenAlturaNavegacion = 30;
    private FlowLayoutPanel? barraAccionesPie;
    private TableLayoutPanel? barraPie;
    private Panel? zonaDeSecciones;
    private readonly Fundido fundido = new();
    private readonly Lupa lupa;

    internal long HistoriaGuardada { get; private set; }
    internal bool SolicitaImpresion { get; private set; }
    internal string ResultadoGuardado { get; private set; } = "";
    private readonly bool imprimirAlFinalizar;
    private string? impedimentoDeEdicion;

    internal Editor(Archivo archivo, Medico usuario, Atencion? anterior, bool imprimirAlFinalizar = false)
    {
        this.archivo = archivo;
        this.imprimirAlFinalizar = imprimirAlFinalizar;
        this.usuario = usuario;
        this.anterior = anterior;
        perfilAplicado = anterior?.Perfil;
        lupa = new Lupa(navegacion);
        valoresIniciales = new Dictionary<string, string>(anterior?.Campos ?? []);
        if (anterior is null) valoresIniciales["origen"] = OpcionesClinicas.Maternidad;
        perfil.Items.AddRange(archivo.LeerPerfiles().ToArray());
        perfil.SelectedIndex = -1;
        if (perfilAplicado is not null)
            perfil.SelectedItem = perfil.Items.Cast<PerfilClinico>().FirstOrDefault(opcion => opcion.Id == perfilAplicado.Id);
        (laboratorios, sonografias) = CrearEntradasDeEstudios(valoresIniciales);
        laboratorios.Editada += (_, _) => { aviso.Visible = false; QuitarErrorDeCampo(); RefrescarAvance(); };
        sonografias.Editada += (_, _) => { aviso.Visible = false; QuitarErrorDeCampo(); RefrescarAvance(); };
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
        RefrescarAvance();
        navegacion.SelectedIndex = 0;
        cuerpo.SizeChanged += (_, _) => AjustarNavegacion(cuerpo, lateral);
        zonaDeSecciones = cuerpo;
        Disposed += (_, _) => fundido.Dispose();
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
            Padding = new Padding(20, 8, 20, 8)
        };
        string estado = anterior is null ? "Nueva historia" : anterior.Finalizada ? "Historia finalizada" : "Borrador";
        var (fondoEstado, tintaEstado) = anterior is null
            ? (Estilo.FondoInsignia, Estilo.Principal)
            : anterior.Finalizada ? (Estilo.FondoExito, Estilo.Exito) : (Estilo.FondoAtencion, Estilo.Atencion);
        var filaEstado = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        filaEstado.Controls.Add(Estilo.Insignia(estado.ToUpperInvariant(), fondoEstado, tintaEstado));
        progresoHistoria.Name = "progresoHistoria";
        progresoHistoria.ForeColor = Estilo.Secundario;
        progresoHistoria.Margin = new Padding(6, 5, 0, 0);
        filaEstado.Controls.Add(progresoHistoria);
        ConfigurarBarraProgreso();
        filaEstado.Controls.Add(barraProgresoVisual);
        paciente.AutoSize = false;
        paciente.Height = 36;
        paciente.AutoEllipsis = true;
        paciente.AccessibleName = "Nombre de la paciente";
        panel.SizeChanged += (_, _) => paciente.Width = Math.Max(100, panel.ClientSize.Width - panel.Padding.Horizontal - 10);
        panel.Controls.Add(filaEstado);
        panel.Controls.Add(paciente);
        var opciones = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            BackColor = Estilo.Superficie,
            Padding = new Padding(10, 4, 12, 4),
            Margin = new Padding(0, 2, 0, 0)
        };
        Estilo.DibujarTarjeta(opciones);
        var etiquetaPerfil = Estilo.Texto("Perfil clínico", 10, true);
        etiquetaPerfil.Margin = new Padding(2, 10, 10, 0);
        perfil.Margin = new Padding(0, 6, 10, 0);
        opciones.Controls.Add(etiquetaPerfil);
        opciones.Controls.Add(perfil);
        var aplicar = Estilo.Boton("Aplicar perfil");
        aplicar.Margin = new Padding(0, 1, 10, 0);
        aplicar.Click += (_, _) => AplicarPerfil();
        ayudas.SetToolTip(aplicar, "Rellena los campos vacíos con el perfil elegido sin borrar lo que ya escribiste");
        opciones.Controls.Add(aplicar);
        estadoPerfil.MaximumSize = new Size(300, 0);
        estadoPerfil.ForeColor = Estilo.Secundario;
        opciones.Controls.Add(estadoPerfil);
        perfil.SelectedIndexChanged += (_, _) => ActualizarEstadoPerfil();
        ActualizarEstadoPerfil();
        panel.Controls.Add(opciones);
        return panel;
    }

    private void ConfigurarBarraProgreso()
    {
        Estilo.HabilitarDobleBufer(barraProgresoVisual);
        barraProgresoVisual.Paint += (_, evento) =>
        {
            using var fondo = new SolidBrush(Estilo.BordeSuave);
            evento.Graphics.FillRectangle(fondo, 0, 0, barraProgresoVisual.Width, barraProgresoVisual.Height);
            int lleno = (int)Math.Round(barraProgresoVisual.Width * (porcentajeProgreso / 100.0));
            if (lleno <= 0) return;
            using var relleno = new SolidBrush(porcentajeProgreso == 100 ? Estilo.Exito : Estilo.Principal);
            evento.Graphics.FillRectangle(relleno, 0, 0, lleno, barraProgresoVisual.Height);
        };
    }

    private void RefrescarAvance()
    {
        var (completos, total, error) = AvanceTotal();
        porcentajeProgreso = total == 0 ? 0 : (int)Math.Round(100.0 * completos / total);
        progresoHistoria.Text = $"Progreso: {completos}/{total} ({porcentajeProgreso} %)" + (error ? " · Revisar !" : "");
        progresoHistoria.ForeColor = error ? Estilo.Peligro : porcentajeProgreso == 100 ? Estilo.Exito : Estilo.Secundario;
        barraProgresoVisual.Invalidate();
        Lupa.Redibujar(navegacion, navegacion.ClientRectangle);
        ActualizarAyudasClinicas();
    }

    private void ActualizarPaciente() => paciente.Text = string.IsNullOrWhiteSpace(campos["nombre"].Text)
        ? "Paciente sin identificar" : campos["nombre"].Text.Trim();

    private Control CrearNavegacion()
    {
        var lateral = new Panel { Dock = DockStyle.Left, Width = 300, Padding = new Padding(8, 0, 14, 0) };
        var titulo = Estilo.Texto("Secciones · avance", 10, true);
        titulo.Dock = DockStyle.Top;
        titulo.Padding = new Padding(5, 0, 0, 7);
        Estilo.HabilitarDobleBufer(navegacion);
        navegacion.BackColor = Estilo.Fondo;
        navegacion.ItemHeight = 34;
        navegacion.Items.AddRange(Secciones);
        navegacion.DrawItem += DibujarSeccion;
        navegacion.SelectedIndexChanged += (_, _) =>
        {
            if (zonaDeSecciones is null) MostrarSeccion();
            else fundido.Cambiar(zonaDeSecciones, MostrarSeccion);
        };

        var tarjetaAtajos = new Panel
        {
            Name = "atajosEditor",
            Dock = DockStyle.Bottom,
            AutoSize = true,
            MinimumSize = new Size(278, 0),
            BackColor = Estilo.Superficie,
            Padding = new Padding(10, 7, 10, 7)
        };
        Estilo.DibujarTarjeta(tarjetaAtajos);
        var textoAtajos = Estilo.Texto("Atajos: Ctrl+S Guardar · Ctrl+Enter Finalizar · Ctrl+Re/Av Pág Sección", 8);
        textoAtajos.ForeColor = Estilo.Secundario;
        textoAtajos.MaximumSize = new Size(258, 0);
        tarjetaAtajos.Controls.Add(textoAtajos);

        lateral.Controls.Add(navegacion);
        lateral.Controls.Add(tarjetaAtajos);
        lateral.Controls.Add(titulo);
        return lateral;
    }

    private void DibujarSeccion(object? remitente, DrawItemEventArgs evento)
    {
        if (evento.Index < 0 || evento.Bounds.Width <= 0 || evento.Bounds.Height <= 0) return;
        using var imagen = PintarSeccion(evento.Index, evento.Bounds.Size, evento.State.HasFlag(DrawItemState.Selected));
        evento.Graphics.DrawImage(imagen, evento.Bounds, 0, 0, imagen.Width, imagen.Height, GraphicsUnit.Pixel);
        evento.DrawFocusRectangle();
    }

    /// <summary>Tipo de letra de una sección con el aumento de la lupa, sin pasar del ancho disponible.</summary>
    private Font LetraDeSeccion(int indice, string etiqueta, bool seleccionada, int ancho)
    {
        var normal = seleccionada ? Estilo.LetraFuerte : Estilo.Fuente(11);
        float aumento = lupa.Aumento(indice);
        if (aumento <= 0) return normal;
        var ampliada = Estilo.Fuente(11 + aumento, seleccionada);
        int medido = TextRenderer.MeasureText(etiqueta, ampliada).Width;
        return medido <= ancho ? ampliada : Estilo.Fuente(Math.Max(11, MathF.Floor((11 + aumento) * ancho / medido * 4) / 4), seleccionada);
    }

    /// <summary>Dibuja la fila completa en una imagen propia, con su origen en 0,0: así el texto cae en su
    /// lugar en todas las filas y la lista no parpadea mientras la lupa la agranda.</summary>
    internal Bitmap PintarSeccion(int indice, Size tamano, bool seleccionada)
    {
        var imagen = new Bitmap(tamano.Width, tamano.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using var lienzo = Graphics.FromImage(imagen);
        var zona = new Rectangle(Point.Empty, tamano);
        bool contrasteAlto = seleccionada && SystemInformation.HighContrast;
        using var fondo = new SolidBrush(contrasteAlto ? Estilo.Principal : seleccionada ? Estilo.Resalte : Estilo.Fondo);
        lienzo.FillRectangle(fondo, zona);
        if (seleccionada)
        {
            using var indicador = new SolidBrush(Estilo.Principal);
            lienzo.FillRectangle(indicador, zona.X, zona.Y, 3, zona.Height);
        }
        var (marca, colorMarca) = MarcaDeSeccion(indice);
        const int anchoMarca = 42;
        var texto = new Rectangle(zona.X + 10, zona.Y, zona.Width - 18 - anchoMarca, zona.Height);
        var color = contrasteAlto ? Estilo.EnPrincipal : Estilo.Tinta;
        string etiqueta = $"{indice + 1}. {Secciones[indice]}";
        TextRenderer.DrawText(lienzo, etiqueta, LetraDeSeccion(indice, etiqueta, seleccionada, texto.Width), texto, color,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        var zonaMarca = new Rectangle(zona.Right - anchoMarca - 6, zona.Y + 6, anchoMarca, zona.Height - 12);
        if (!contrasteAlto && marca.Length > 0)
        {
            Color fondoMarca = marca == "!" ? Estilo.FondoPeligro : marca == "✓" ? Estilo.FondoExito : Estilo.Papel;
            using var relleno = new SolidBrush(fondoMarca);
            lienzo.FillRectangle(relleno, zonaMarca);
        }
        TextRenderer.DrawText(lienzo, marca, Estilo.Fuente(9, true), zonaMarca, contrasteAlto ? Estilo.EnPrincipal : colorMarca,
            TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        return imagen;
    }

    /// <summary>Trae el nombre de la paciente desde su fila de la bandeja al abrir la historia.</summary>
    internal void TraerTitulo(Rectangle origen) => ViajeDeTitulo.Preparar(this, paciente, origen);

    /// <summary>Deja nítido solo el nombre de la paciente mientras se confirma algo sobre su historia.</summary>
    private Enfoque EnfocarPaciente() => new(this, paciente.RectangleToScreen(new Rectangle(0, 0,
        Math.Min(paciente.Width, paciente.PreferredWidth), paciente.Height)));

    private void MostrarSeccion()
    {
        int indice = navegacion.SelectedIndex;
        if (indice < 0) return;
        if (navegacionCompacta.SelectedIndex != indice) navegacionCompacta.SelectedIndex = indice;
        Estilo.DistribuirUnaVez(contenido, () =>
        {
            foreach (var pagina in paginas.Where(pagina => pagina != paginas[indice])) pagina.Visible = false;
            paginas[indice].Bounds = contenido.DisplayRectangle;
            paginas[indice].Visible = true;
            paginas[indice].BringToFront();
        });
        if (Secciones[indice] == "Manejo de medicamentos") sugerencias?.Actualizar();
        retroceder.Enabled = indice > 0;
        avanzar.Enabled = indice < paginas.Count - 1;
    }

    private void AjustarNavegacion(Control cuerpo, Control lateral)
    {
        bool compacta = DebeUsarNavegacionCompacta(cuerpo.ClientSize, navegacion.ItemHeight * Secciones.Length, DeviceDpi);
        lateral.Visible = !compacta;
        navegacionCompacta.Visible = compacta;
    }

    internal static bool DebeUsarNavegacionCompacta(Size areaCuerpo, int altoListaSecciones, int dpi) =>
        areaCuerpo.Height < altoListaSecciones + EscalarDpi(MargenAlturaNavegacion, dpi) ||
        areaCuerpo.Width < EscalarDpi(AnchoMinimoNavegacionLateral, dpi);

    private static int EscalarDpi(int valorLogico, int dpi) => (int)Math.Round(valorLogico * (dpi / 96.0));

    private void ActualizarEstadoPerfil()
    {
        var aplicado = perfil.Items.Cast<PerfilClinico>().FirstOrDefault(opcion => opcion.Id == perfilAplicado?.Id);
        var elegido = perfil.SelectedItem as PerfilClinico;
        bool dosLineas = elegido is not null && elegido.Id != aplicado?.Id;
        estadoPerfil.Margin = new Padding(4, dosLineas ? 4 : 12, 0, 0);
        estadoPerfil.Text = aplicado is null ? "Sin perfil aplicado" : $"Aplicado: {aplicado.Nombre}";
        if (dosLineas)
            estadoPerfil.Text += Environment.NewLine + $"Por aplicar: {elegido!.Nombre}";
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
            var datos = LeerDatos(exigirNombre: false, validarSignos: false);
            perfilAplicado = Perfiles.Aplicar(elegido, datos, perfilAplicado);
            ActualizarEstadoPerfil();
            valoresIniciales.Clear();
            foreach (var dato in datos) valoresIniciales.Add(dato.Key, dato.Value);
            SincronizarControlesConPerfil(datos);
            ActualizarPaciente();
            sugerencias?.Actualizar();
            RefrescarAvance();
            aviso.ForeColor = Estilo.Guardar;
            aviso.Text = $"Perfil aplicado: {elegido.Nombre}. Puedes editar todos los campos.";
            aviso.Visible = true;
        }
        catch (ArgumentException error) { MostrarAviso(error.Message); }
    }

    private void SincronizarControlesConPerfil(IReadOnlyDictionary<string, string> datos)
    {
        foreach (var (clave, entrada) in campos)
        {
            string nuevo = datos.GetValueOrDefault(clave, "").ReplaceLineEndings(Environment.NewLine);
            if (entrada.Text.Trim() == nuevo.Trim()) continue;
            entrada.Text = nuevo;
        }
        foreach (var (clave, seleccion) in selecciones)
        {
            string nuevo = datos.GetValueOrDefault(clave, "");
            if (!string.Equals(seleccion.Valor, nuevo, StringComparison.OrdinalIgnoreCase))
                seleccion.Elegir(nuevo);
        }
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
        CrearObstetricia(consulta);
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
        seleccion.Editada += (_, _) => RefrescarAvance();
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
        CrearIndicaciones(pagina);
    }

    private void CrearDatos()
    {
        var pagina = Pagina(Secciones[0]);
        var cabecera = Cuadricula(pagina, 2);
        AgregarCampo(Celda(cabecera), "nombre");
        Estilo.Campo(Celda(cabecera), "Fecha y hora de atención", fecha);
        var identificadores = Cuadricula(pagina, 2);
        var celdaCedula = Celda(identificadores);
        AgregarCampo(celdaCedula, "cedula");
        AgregarAvisoCedula(celdaCedula, campos["cedula"]);
        AgregarCampo(Celda(identificadores), "nss");
        CrearAccionesAfiliada(pagina);
        var contacto = Cuadricula(pagina, 3);
        foreach (string clave in new[] { "edad", "telefono", "ars" })
            AgregarCampo(Celda(contacto), clave);
        var domicilio = Cuadricula(pagina, 2);
        AgregarCampo(Celda(domicilio), "direccion");
        AgregarCampo(Celda(domicilio), "nacionalidad");
    }

    private static void AgregarAvisoCedula(FlowLayoutPanel celda, TextBox cedula)
    {
        var avisoCedula = Estilo.Texto("Verifica el dígito final de la cédula (no impide guardar).", 9);
        avisoCedula.Name = "avisoCedula";
        avisoCedula.ForeColor = Estilo.Atencion;
        avisoCedula.AccessibleRole = AccessibleRole.Alert;
        avisoCedula.Margin = new Padding(0, 0, 0, 6);
        void Actualizar()
        {
            string limpio = Clinica.DigitosIdentificador(cedula.Text);
            avisoCedula.Visible = limpio.Length == 11 && limpio.All(char.IsAsciiDigit) && !Clinica.CedulaDominicanaValida(limpio);
        }
        void AjustarAncho() => avisoCedula.MaximumSize = new Size(Math.Max(120, celda.ClientSize.Width - 6), 0);
        AjustarAncho();
        celda.SizeChanged += (_, _) => AjustarAncho();
        cedula.TextChanged += (_, _) => Actualizar();
        Actualizar();
        celda.Controls.Add(avisoCedula);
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
        CrearAlertas(pagina);
    }

    private void AgregarVital(TableLayoutPanel columnas, string clave, string etiqueta)
    {
        var entrada = new EntradaVital(clave, etiqueta, valoresIniciales.GetValueOrDefault(clave, "")) { Name = clave };
        vitales.Add(clave, entrada);
        entrada.Editada += (_, _) =>
        {
            aviso.Visible = false;
            RefrescarAvance();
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
        bool larga = !identificacion && !Obstetricia.EsClave(clave) && clave is not ("previas" or "lugar" or "alergias" or "estatus" or "origen");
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
        entrada.PlaceholderText = clave switch
        {
            "nss" => "NSS tal como está registrado",
            "cedula" => "11 dígitos (ej. 001-0000000-0)",
            "telefono" => "10 dígitos (ej. 809-000-0000)",
            "edad" => "Años",
            "fum" => "dd/mm/aaaa o NO RECUERDA",
            "gestas" or "partos" or "cesareas" or "abortos" => "0",
            _ => ""
        };
        if (larga) entrada.Height = clave is "motivo" or "manejo" or "diagnosticos" or "indicaciones" ? 100 : 64;
        if (panel.Parent is TableLayoutPanel tabla)
            tabla.ClientSizeChanged += (_, _) => entrada.Width = Math.Max(110, tabla.Width / tabla.ColumnCount - 27);
        else
            AdaptarAncho(panel, entrada);
        entrada.TextChanged += (_, _) =>
        {
            aviso.Visible = false;
            RefrescarAvance();
        };
        campos.Add(clave, entrada);
        Estilo.Campo(panel, etiqueta, entrada);
    }

    private static void AdaptarAncho(FlowLayoutPanel panel, Control control)
    {
        int margenScroll = panel.AutoScroll ? 20 : 0;
        void Ajustar()
        {
            int ancho = Math.Max(125, panel.ClientSize.Width - panel.Padding.Horizontal - margenScroll);
            if (control.AutoSize) control.MinimumSize = new Size(ancho, 0);
            control.Width = ancho;
        }
        Ajustar();
        panel.ClientSizeChanged += (_, _) => Ajustar();
    }

    private Control CrearAcciones()
    {
        var pie = new TableLayoutPanel
        {
            Name = "pieEditor",
            Dock = DockStyle.Bottom,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Estilo.Papel,
            Padding = new Padding(0, 2, 0, 0)
        };
        pie.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 4; i++) pie.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        pie.Paint += (_, evento) =>
        {
            using var linea = new Pen(Estilo.Linea);
            evento.Graphics.DrawLine(linea, 0, 0, pie.Width, 0);
        };

        aviso.Margin = new Padding(18, 4, 18, 0);
        aviso.ForeColor = Estilo.Peligro;
        aviso.Visible = false;
        estadoReserva.Margin = new Padding(18, 2, 18, 0);
        estadoReserva.ForeColor = Estilo.Peligro;
        estadoReserva.AccessibleRole = AccessibleRole.Alert;
        estadoReserva.Visible = false;
        estadoBorrador.Margin = new Padding(18, 2, 18, 0);
        estadoBorrador.ForeColor = Estilo.Secundario;
        estadoBorrador.Visible = false;
        pie.SizeChanged += (_, _) =>
        {
            int anchoUtil = Math.Max(200, pie.ClientSize.Width - 36);
            aviso.MaximumSize = new Size(anchoUtil, 0);
            estadoReserva.MaximumSize = new Size(anchoUtil, 0);
            estadoBorrador.MaximumSize = new Size(anchoUtil, 0);
        };

        var barra = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 2,
            BackColor = Estilo.Papel,
            Padding = new Padding(14, 4, 14, 6),
            Margin = Padding.Empty
        };
        barraPie = barra;
        barra.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        barra.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        barra.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        barra.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        barra.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var navegacionSecciones = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        retroceder.Click += (_, _) => navegacion.SelectedIndex--;
        avanzar.Click += (_, _) => navegacion.SelectedIndex++;
        navegacionSecciones.Controls.AddRange([retroceder, avanzar]);
        ayudas.SetToolTip(avanzar, "Sección siguiente (Ctrl+Av Pág)");
        ayudas.SetToolTip(retroceder, "Sección anterior (Ctrl+Re Pág)");

        var acciones = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Margin = Padding.Empty
        };
        barraAccionesPie = acciones;
        ayudas.SetToolTip(SetAccion(acciones, "Cerrar", Close), "Cerrar el editor. Los cambios no finalizados quedan en el borrador recuperable.");
        if (anterior?.Finalizada == true)
        {
            acciones.Controls.Add(CrearMotivoDeCorreccion());
            ayudas.SetToolTip(SetAccion(acciones, "Guardar corrección", () => Guardar(true), Estilo.Guardar), "Guardar la corrección con su motivo (Ctrl+S)");
        }
        else
        {
            ayudas.SetToolTip(SetAccion(acciones, "Guardar borrador", () => Guardar(false), Estilo.Guardar), "Guardar sin finalizar (Ctrl+S)");
            ayudas.SetToolTip(SetAccion(acciones, imprimirAlFinalizar ? "Finalizar e imprimir" : "Finalizar", () => Guardar(true), Estilo.Principal),
                "Cerrar la atención. Los cambios posteriores requerirán un motivo (Ctrl+Enter)");
        }
        var descartar = Estilo.BotonPeligro("Descartar cambios");
        descartar.Margin = new Padding(0, 3, 24, 3);
        descartar.Click += (_, _) => DescartarBorrador();
        ayudas.SetToolTip(descartar, "Eliminar el borrador recuperable de esta sesión previa confirmación");
        var principal = acciones.Controls[^1];
        principal.Margin = new Padding(0, principal.Margin.Top, 0, principal.Margin.Bottom);

        barra.Controls.Add(navegacionSecciones, 1, 0);
        barra.Controls.Add(acciones, 2, 0);
        barra.Controls.Add(descartar, 0, 0);
        pie.Controls.Add(aviso, 0, 0);
        pie.Controls.Add(estadoReserva, 0, 1);
        pie.Controls.Add(estadoBorrador, 0, 2);
        pie.Controls.Add(barra, 0, 3);
        return pie;
    }

    protected override void OnLayout(LayoutEventArgs evento)
    {
        if (ClientSize.Width > 0 && barraAccionesPie is not null && barraPie is not null)
        {
            // Si no caben en una fila, guardar y finalizar bajan juntos y siguen a la derecha.
            int ocupado = barraPie.Controls.Cast<Control>().Sum(c => c.PreferredSize.Width + c.Margin.Horizontal);
            bool caben = ocupado + barraPie.Padding.Horizontal <= ClientSize.Width;
            var celda = caben ? new TableLayoutPanelCellPosition(2, 0) : new TableLayoutPanelCellPosition(0, 1);
            if (barraPie.GetCellPosition(barraAccionesPie) != celda)
            {
                barraPie.SetColumnSpan(barraAccionesPie, caben ? 1 : 3);
                barraPie.SetCellPosition(barraAccionesPie, celda);
            }
        }
        base.OnLayout(evento);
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
            throw Clinica.ErrorEnCampo("nombre", "Escribe el nombre completo de la paciente.");
        }
        if (validarSignos)
        {
            Obstetricia.LeerFum(datos.GetValueOrDefault("fum", ""), fecha.Value);
            Obstetricia.ValidarFormula(datos);
        }
        foreach (var (clave, entrada) in vitales)
        {
            try { datos[clave] = entrada.Valor(); }
            catch (ArgumentException) when (!validarSignos) { datos[clave] = ""; }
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
            if (!ConfirmarAntesDeGuardar(actual, finalizada)) return;
            HistoriaGuardada = archivo.Guardar(usuario, actual, anterior, motivo.Text.Trim());
            guardadoConfirmado = true;
            ResultadoGuardado = anterior?.Finalizada == true ? "Corrección guardada"
                : finalizada ? "Historia finalizada" : "Borrador guardado";
            SolicitaImpresion = finalizada && imprimirAlFinalizar && anterior?.Finalizada != true;
            DialogResult = DialogResult.OK;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            if (Clinica.CampoConError(error) is { } campo) MostrarErrorDeCampo(campo, error.Message);
            else MostrarAviso(error.Message);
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
            throw Clinica.ErrorEnCampo(pendiente.Campo, pendiente.Mensaje);
        if (laboratorios.FaltaDetalle)
            throw Clinica.ErrorEnCampo(laboratorios.Name, "Completa el detalle de otros análisis antes de finalizar.");
        if (sonografias.FaltaDetalle)
            throw Clinica.ErrorEnCampo(sonografias.Name, "Especifica las otras sonografías antes de finalizar.");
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
        aviso.ForeColor = Estilo.Peligro;
        aviso.Text = mensaje;
        aviso.AccessibleRole = AccessibleRole.Alert;
        aviso.Visible = true;
        Estilo.Anunciar(aviso);
    }
}
