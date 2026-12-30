using Xunit;

namespace Gineco.Pruebas;

public sealed class HigieneVisualYDiagnostico
{
    [Fact]
    public void EstiloReutilizaLasFuentesEnCachePorTamanoYPeso()
    {
        using var primero = Estilo.Texto("Etiqueta A", 10, false);
        using var segundo = Estilo.Texto("Etiqueta B", 10, false);
        using var fuerte = Estilo.Texto("Título", 11, true);
        using var fecha = Estilo.Texto("Fecha", 12, true);

        Assert.Same(primero.Font, segundo.Font);
        Assert.Same(Estilo.LetraFuerte, fuerte.Font);
        Assert.Same(Estilo.LetraFecha, fecha.Font);
        Assert.NotSame(primero.Font, fuerte.Font);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(RegistroDiagnostico.MaximoBytes - 1, false)]
    [InlineData(RegistroDiagnostico.MaximoBytes, true)]
    [InlineData(RegistroDiagnostico.MaximoBytes + 1, true)]
    public void RegistroDiagnosticoRotaEnLaFronteraExactaYOmiteMensajesSensibles(int tamanoPrevio, bool debeRotar)
    {
        var carpeta = Directory.CreateTempSubdirectory("Gineco-Diag-");
        try
        {
            string registro = Path.Combine(carpeta.FullName, "Registros", "diagnostico.log");
            Directory.CreateDirectory(Path.GetDirectoryName(registro)!);
            if (tamanoPrevio > 0) File.WriteAllBytes(registro, new byte[tamanoPrevio]);

            string ruta = RegistroDiagnostico.Registrar(carpeta.FullName, new InvalidOperationException("Paciente confidencial"), "Interfaz");
            Assert.Equal(registro, ruta);
            Assert.True(File.Exists(ruta));
            Assert.Equal(debeRotar, File.Exists(ruta + ".1"));
            string contenido = File.ReadAllText(ruta);
            Assert.Contains("InvalidOperationException", contenido);
            Assert.Contains("[Interfaz]", contenido);
            Assert.DoesNotContain("Paciente confidencial", contenido);
        }
        finally
        {
            carpeta.Delete(true);
        }
    }

    [Fact]
    public void RegistroDiagnosticoToleraExcepcionNulaYRutaInvalidaSinPropagarFallo()
    {
        var archivoBloqueante = Path.GetTempFileName();
        try
        {
            string resultado = RegistroDiagnostico.Registrar(archivoBloqueante, null, "Arranque");
            Assert.NotEmpty(resultado);
        }
        finally
        {
            File.Delete(archivoBloqueante);
        }
    }

    [Fact]
    public void RegistroDiagnosticoExportaElHistorialRotadoEnOrdenCronologicoODevuelveFalsoSiNoExiste()
    {
        var carpeta = Directory.CreateTempSubdirectory("Gineco-ExportDiag-");
        try
        {
            string destino = Path.Combine(carpeta.FullName, "exportado.log");
            Assert.False(RegistroDiagnostico.Exportar(carpeta.FullName, destino));
            Assert.False(File.Exists(destino));

            string ruta = RegistroDiagnostico.Registrar(carpeta.FullName, new IOException("Ruta privada"), "Primero");
            Assert.True(RegistroDiagnostico.Exportar(carpeta.FullName, destino));
            Assert.Contains("[Primero]", File.ReadAllText(destino));

            File.Move(ruta, ruta + ".1", overwrite: true);
            string soloRotado = Path.Combine(carpeta.FullName, "solo-rotado.log");
            Assert.True(RegistroDiagnostico.Exportar(carpeta.FullName, soloRotado));
            Assert.Contains("[Primero]", File.ReadAllText(soloRotado));

            RegistroDiagnostico.Registrar(carpeta.FullName, new TimeoutException("Detalle interno"), "Segundo");
            Assert.True(RegistroDiagnostico.Exportar(carpeta.FullName, destino));
            string combinado = File.ReadAllText(destino);
            int posPrimero = combinado.IndexOf("[Primero]", StringComparison.Ordinal);
            int posSegundo = combinado.IndexOf("[Segundo]", StringComparison.Ordinal);
            Assert.True(posPrimero >= 0 && posSegundo > posPrimero);
            Assert.DoesNotContain("Ruta privada", combinado);
            Assert.DoesNotContain("Detalle interno", combinado);
        }
        finally
        {
            carpeta.Delete(true);
        }
    }

    [Fact]
    public void ManejadoresGlobalesYExportacionDeDiagnosticoRegistranElSitioSinDatosClinicos()
    {
        var carpeta = Directory.CreateTempSubdirectory("Gineco-Global-");
        try
        {
            string vacio = Path.Combine(carpeta.FullName, "vacio.log");
            var sinDatos = Configuracion.ExportarDiagnosticoEnRuta(carpeta.FullName, vacio);
            Assert.Contains("Todavía no hay incidentes", sinDatos.Mensaje);
            Assert.Equal(MessageBoxIcon.Information, sinDatos.Icono);

            Exception lanzada;
            try { LanzarFalloSimulado(); lanzada = null!; }
            catch (Exception capturada) { lanzada = capturada; }

            string avisoRecibido = "";
            Program.ManejarFalloInterfaz(carpeta.FullName, lanzada, mensaje => avisoRecibido = mensaje);
            Assert.Equal(Program.MensajeFalloInesperado, avisoRecibido);
            Program.ManejarFalloDominio(carpeta.FullName, "objeto-no-excepcion");

            string destino = Path.Combine(carpeta.FullName, "diagnostico-exportado.log");
            var exportado = Configuracion.ExportarDiagnosticoEnRuta(carpeta.FullName, destino);
            Assert.Contains("sin datos de pacientes", exportado.Mensaje);
            Assert.Equal(MessageBoxIcon.Information, exportado.Icono);

            string texto = File.ReadAllText(destino);
            Assert.Contains("[Interfaz]", texto);
            Assert.Contains(nameof(LanzarFalloSimulado), texto);
            Assert.Contains("[Dominio] ExcepcionDesconocida", texto);
            Assert.DoesNotContain("Nombre sensible", texto);

            var bloqueado = Configuracion.ExportarDiagnosticoEnRuta(carpeta.FullName, carpeta.FullName);
            Assert.Contains("No se pudo guardar", bloqueado.Mensaje);
            Assert.Equal(MessageBoxIcon.Warning, bloqueado.Icono);
        }
        finally
        {
            carpeta.Delete(true);
        }
    }

    private static void LanzarFalloSimulado() =>
        throw new InvalidOperationException("Nombre sensible de paciente");

    [Theory]
    [InlineData("", false)]
    [InlineData("0010000001", false)]
    [InlineData("001000000179", false)]
    [InlineData("00000000000", false)]
    [InlineData("00100000018", false)]
    [InlineData("00100000017", true)]
    [InlineData("001-0000001-7", true)]
    [InlineData("402-9000000-5", true)]
    [InlineData("001-000000A-7", false)]
    public void CedulaDominicanaValidaCompruebaModuloDiezYRechazaCerosOLongitudesInvalidas(string entrada, bool esperada)
    {
        Assert.Equal(esperada, Clinica.CedulaDominicanaValida(entrada));
    }
    [Theory]
    [InlineData(859, 400, 304, 96, true)]
    [InlineData(860, 400, 304, 96, false)]
    [InlineData(861, 400, 304, 96, false)]
    [InlineData(860, 333, 304, 96, true)]
    [InlineData(860, 334, 304, 96, false)]
    [InlineData(962, 600, 380, 120, true)]
    [InlineData(1074, 600, 380, 120, true)]
    [InlineData(1075, 600, 380, 120, false)]
    [InlineData(1155, 700, 456, 144, true)]
    [InlineData(1289, 700, 456, 144, true)]
    [InlineData(1290, 700, 456, 144, false)]
    public void NavegacionCompactaEscalaElUmbralSegunElDpiDeLaPantalla(int ancho, int alto, int altoLista, int dpi, bool esperada)
    {
        Assert.Equal(esperada, Editor.DebeUsarNavegacionCompacta(new Size(ancho, alto), altoLista, dpi));
    }
}

public sealed partial class Ventanas
{
    [Fact]
    public Task ElPieDelEditorPermaneceVisibleYSeparaLaNavegacionEnVentanaReducida()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Médica ficticia", false);
            using var editor = new Editor(archivo, medico, null);
            editor.Show();
            editor.PerformLayout();
            var botones = Descendientes(editor).OfType<Button>().ToDictionary(b => b.Text);
            var pie = editor.Controls.Find("pieEditor", true).Single();
            Assert.True(editor.Controls.Find("secciones", true).Single().Visible,
                "La barra lateral de secciones debe mostrarse en el tamaño normal del editor.");
            Assert.True(pie.Height <= botones["Guardar borrador"].Height + 24,
                $"El pie del editor dejó espacio en blanco innecesario: pie={pie.Height}, botón={botones["Guardar borrador"].Height}");

            editor.Size = editor.MinimumSize;
            editor.PerformLayout();

            foreach (string nombre in new[] { "Anterior", "Siguiente", "Guardar borrador", "Finalizar", "Descartar cambios", "Cerrar" })
            {
                var boton = botones[nombre];
                Assert.True(boton.Visible, nombre);
                var enEditor = editor.PointToClient(boton.Parent!.PointToScreen(boton.Location));
                Assert.True(enEditor.Y >= 0 && enEditor.Y + boton.Height <= editor.ClientSize.Height,
                    $"El botón '{nombre}' quedó recortado en ventana reducida: Y={enEditor.Y}, H={boton.Height}, EditorH={editor.ClientSize.Height}");
            }

            var anteriorX = editor.PointToClient(botones["Anterior"].Parent!.PointToScreen(botones["Anterior"].Location)).X;
            var guardarX = editor.PointToClient(botones["Guardar borrador"].Parent!.PointToScreen(botones["Guardar borrador"].Location)).X;
            Assert.True(anteriorX < guardarX);
            if (!SystemInformation.HighContrast)
                Assert.Equal(Estilo.Peligro, botones["Descartar cambios"].ForeColor);
        });
    }

    [Fact]
    public Task LosSignosVitalesMuestranElRangoCompletoYLasAlertasDentroDeSuCelda()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Médica ficticia", false);
            using var editor = new Editor(archivo, medico, null);
            editor.Show();
            var secciones = Assert.IsType<ListBox>(editor.Controls.Find("secciones", true).Single());
            secciones.SelectedIndex = 3;
            editor.PerformLayout();

            var presion = Assert.IsType<EntradaVital>(editor.Controls.Find("ta", true).Single());
            var cuadros = presion.Controls.OfType<TextBox>().ToArray();
            cuadros[0].Text = "70";
            cuadros[1].Text = "110";
            editor.PerformLayout();

            var habitual = presion.Controls.OfType<Label>().Single(l => l.Text.StartsWith("Habitual"));
            var alerta = presion.Controls.OfType<Label>().Single(l => l.Text.StartsWith("⚠"));
            Assert.True(alerta.Visible);
            Assert.True(habitual.Right <= presion.Parent!.ClientSize.Width,
                $"Rango habitual truncado: {habitual.Right} > {presion.Parent.ClientSize.Width}");
            Assert.True(alerta.Right <= presion.Parent.ClientSize.Width,
                $"Alerta vital truncada: {alerta.Right} > {presion.Parent.ClientSize.Width}");
            Assert.True(alerta.Top >= cuadros[0].Bottom - 2);
        });
    }

    [Fact]
    public Task ElAvanceDeSeccionesCuentaEstudiosMarcaDetallesFaltantesYNoTruncaTitulos()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Médica ficticia", false);
            using var editor = new Editor(archivo, medico, null);
            editor.Show();

            Assert.Equal(3, editor.AvanceDeSeccion(4).Total);
            Assert.Equal(0, editor.AvanceDeSeccion(4).Completos);

            var (casillas, otros, detalle) = AbrirLaboratorios(editor);
            casillas[0].Checked = true;
            Assert.Equal(1, editor.AvanceDeSeccion(4).Completos);
            Assert.False(editor.AvanceDeSeccion(4).Error);

            otros.Checked = true;
            Assert.True(editor.AvanceDeSeccion(4).Error);
            editor.Controls.Find("nombre", true).Single().Text = "Paciente de prueba";
            Descendientes(editor).OfType<Button>().Single(b => b.Text == "Finalizar").PerformClick();
            if (!SystemInformation.HighContrast)
                Assert.Equal(Estilo.FondoPeligro, detalle.BackColor);
            detalle.Text = "Perfil hepático";
            if (!SystemInformation.HighContrast)
                Assert.Equal(SystemColors.Window, detalle.BackColor);
            Assert.False(editor.AvanceDeSeccion(4).Error);

            ElegirCasilla(editor, "alergias", "Sí");
            Assert.True(editor.AvanceDeSeccion(1).Error);
            editor.Controls.Find("detalle_alergias", true).Single().Text = "Penicilina";
            Assert.False(editor.AvanceDeSeccion(1).Error);

            var navegacion = Assert.IsType<ListBox>(editor.Controls.Find("secciones", true).Single());
            int anchoDisponible = navegacion.ClientSize.Width - 64;
            foreach (string titulo in Editor.Secciones)
            {
                int medido = TextRenderer.MeasureText(titulo, Estilo.LetraFuerte).Width;
                Assert.True(medido <= anchoDisponible, $"Título '{titulo}' ({medido}px) excede {anchoDisponible}px");
            }
        });
    }

    [Fact]
    public Task AplicarPerfilConservaLosControlesExistentesYLosValoresEditados()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (admin, medica) = AdministracionDeUsuarios.CrearCuentas(archivo);
            var perfil = archivo.LeerPerfiles()[0] with
            {
                Campos = new() { ["motivo"] = "Motivo predeterminado", ["abdomen"] = "Abdomen normal" }
            };
            archivo.GuardarPerfil(admin, perfil);

            using var editor = new Editor(archivo, medica, null);
            editor.Show();
            var secciones = Assert.IsType<ListBox>(editor.Controls.Find("secciones", true).Single());
            secciones.SelectedIndex = 2;
            var abdomenOriginal = Assert.IsType<TextBox>(editor.Controls.Find("abdomen", true).Single());
            var motivoOriginal = Assert.IsType<TextBox>(editor.Controls.Find("motivo", true).Single());
            abdomenOriginal.Focus();
            abdomenOriginal.Paste("Dolor en hipogastrio");
            Assert.True(abdomenOriginal.CanUndo);

            var selector = Assert.IsType<ComboBox>(editor.Controls.Find("perfilHistoria", true).Single());
            secciones.SelectedIndex = 1;
            secciones.SelectedIndex = 7;
            ElegirCasilla(editor, "origen", "Otros");
            selector.SelectedIndex = 0;
            Descendientes(editor).OfType<Button>().Single(b => b.Text == "Aplicar perfil").PerformClick();

            Assert.Same(abdomenOriginal, editor.Controls.Find("abdomen", true).Single());
            Assert.Same(motivoOriginal, editor.Controls.Find("motivo", true).Single());
            Assert.True(abdomenOriginal.CanUndo);
            Assert.Equal("DOLOR EN HIPOGASTRIO", abdomenOriginal.Text);
            Assert.Equal("MOTIVO PREDETERMINADO", motivoOriginal.Text);
        });
    }

    [Fact]
    public Task LosCamposDeAlergiasYSugerenciasSeAdaptanAlAnchoDeLaPagina()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Médica ficticia", false);
            using var editor = new Editor(archivo, medico, null);
            editor.Show();
            var secciones = Assert.IsType<ListBox>(editor.Controls.Find("secciones", true).Single());
            secciones.SelectedIndex = 1;
            ElegirCasilla(editor, "alergias", "Sí");
            editor.PerformLayout();

            var medicamentos = editor.Controls.Find("medicamentos", true).Single();
            var detalleAlergias = editor.Controls.Find("detalle_alergias", true).Single();
            Assert.InRange(Math.Abs(medicamentos.Width - detalleAlergias.Width), 0, 10);

            secciones.SelectedIndex = 6;
            editor.PerformLayout();
            var manejo = editor.Controls.Find("manejo", true).Single();
            var sugerencias = Descendientes(editor).OfType<SugerenciasMedicacion>().Single();
            Assert.InRange(Math.Abs(manejo.Width - sugerencias.Width), 0, 10);
        });
    }

    [Fact]
    public async Task ElBannerDeSeguridadEnvuelveElTextoCompletoEnVentanaReducida()
    {
        var carpeta = Directory.CreateTempSubdirectory("Gineco-Banner-Red-Compartida-Consultorio-");
        string rutaOcupada = carpeta.FullName;
        try
        {
            await EnVentana(() =>
            {
                ProteccionLocal.Proteger("?:\\invalida", "?:\\invalida\\db");
                using var archivo = new Archivo(":memory:");
                var (admin, _) = AdministracionDeUsuarios.CrearCuentas(archivo);
                archivo.ConfigurarRespaldoAutomatico(admin, rutaOcupada, "clave-de-respaldo-qa");
                carpeta.Delete();
                File.WriteAllText(rutaOcupada, "bloqueo");
                archivo.RespaldarAutomaticamente(DateTimeOffset.UtcNow).GetAwaiter().GetResult();
                using var bandeja = new Historias(archivo, admin);
                bandeja.Show();
                bandeja.Size = bandeja.MinimumSize;
                bandeja.PerformLayout();

                var banner = bandeja.Controls.Find("bannerSeguridad", true).Single();
                var aviso = Assert.IsType<Label>(bandeja.Controls.Find("avisoSeguridad", true).Single());
                var boton = Assert.IsType<Button>(bandeja.Controls.Find("configurarRespaldo", true).Single());
                int altoRequerido = TextRenderer.MeasureText(aviso.Text, aviso.Font,
                    new Size(Math.Max(1, aviso.Width), int.MaxValue), TextFormatFlags.WordBreak).Height;
                Assert.True(aviso.Height >= altoRequerido,
                    $"Texto del banner recortado verticalmente: alto={aviso.Height}, requerido={altoRequerido}");
                var botonEnBanner = banner.PointToClient(boton.Parent!.PointToScreen(boton.Location));
                Assert.True(botonEnBanner.Y + boton.Height <= banner.ClientSize.Height,
                    $"Botón recortado en banner: {botonEnBanner.Y + boton.Height} > {banner.ClientSize.Height}");
            });
        }
        finally
        {
            if (File.Exists(rutaOcupada)) File.Delete(rutaOcupada);
            if (Directory.Exists(rutaOcupada)) Directory.Delete(rutaOcupada, true);
        }
    }

    [Fact]
    public Task LaTablaCompactaEvitaRecorteYScrollHorizontal()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var llegada = Ficticia(7);
            archivo.Recibir([llegada]);
            using var ventana = new Historias(archivo, new("01", "Médica", false));
            ventana.Show();
            ventana.Size = ventana.MinimumSize;
            ventana.PerformLayout();
            var tabla = Assert.Single(Descendientes(ventana).OfType<DataGridView>());
            int sumaMinimos = tabla.Columns.Cast<DataGridViewColumn>().Sum(c => c.MinimumWidth);
            Assert.True(sumaMinimos <= tabla.ClientSize.Width - SystemInformation.VerticalScrollBarWidth,
                $"Suma de mínimos ({sumaMinimos}) fuerza scroll horizontal en {tabla.ClientSize.Width}px");
            int anchoAdmision = TextRenderer.MeasureText("Admisión", Estilo.LetraFuerte).Width + 16;
            Assert.True(tabla.Columns[3].Width >= anchoAdmision,
                $"Encabezado Admisión truncado: {tabla.Columns[3].Width} < {anchoAdmision}");
        });
    }

    [Fact]
    public Task RevisionDeExportacionExpandeLosAvisosYPermiteCancelarSinAbrirElEditor()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Médica ficticia", false);
            var historia = new Atencion(1, medico, new(2026, 12, 8), new()
            {
                ["nombre"] = "Paciente ficticia",
                ["motivo"] = "pediatria"
            }, true);

            using var revision = new RevisionExportacion(archivo.PrepararExportacion(historia));
            revision.Show();
            var arbol = Assert.Single(Descendientes(revision).OfType<TreeView>());
            Assert.True(arbol.Nodes.Count > 1);
            Assert.All(arbol.Nodes.Cast<TreeNode>(), nodo => Assert.True(nodo.IsExpanded, nodo.Text));

            var cancelar = Assert.IsType<Button>(revision.CancelButton);
            Assert.Equal("Cancelar", cancelar.Text);
            Assert.Equal(DialogResult.Cancel, cancelar.DialogResult);

            var nodoCampo = arbol.Nodes.Cast<TreeNode>().SelectMany(n => n.Nodes.Cast<TreeNode>())
                .First(n => n.Tag is string);
            arbol.SelectedNode = nodoCampo;
            nodoCampo.EnsureVisible();
            var punto = new Point(nodoCampo.Bounds.Left + 10, nodoCampo.Bounds.Top + nodoCampo.Bounds.Height / 2);
            const uint dobleClicIzquierdo = 0x0203;
            PostMessage(arbol.Handle, LeftButtonDown, LeftButtonKey, Coordenadas(punto));
            PostMessage(arbol.Handle, LeftButtonUp, 0, Coordenadas(punto));
            PostMessage(arbol.Handle, dobleClicIzquierdo, LeftButtonKey, Coordenadas(punto));
            PostMessage(arbol.Handle, LeftButtonUp, 0, Coordenadas(punto));
            Application.DoEvents();
            Assert.Equal((string)nodoCampo.Tag!, revision.CampoParaRevisar);
            Assert.Equal(DialogResult.Retry, revision.DialogResult);
        });
    }

    [Fact]
    public Task ConfiguracionYControlDeUsuariosEvitanDuplicadosEIncluyenCerrar()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (admin, _) = AdministracionDeUsuarios.CrearCuentas(archivo);
            archivo.Alta(admin, "luz1", "Dra. Luz", "clave123", "055", "Obstetricia");
            using var configuracion = new Configuracion(archivo, admin);
            configuracion.Show();
            configuracion.Size = configuracion.MinimumSize;
            configuracion.PerformLayout();
            var cerrarConfig = Assert.IsType<Button>(configuracion.CancelButton);
            Assert.Equal("Cerrar", cerrarConfig.Text);
            var exportarDiag = Descendientes(configuracion).OfType<Button>().Single(b => b.Text == "Exportar diagnóstico");
            Assert.True(exportarDiag.Visible);
            var diagEnConfig = configuracion.PointToClient(exportarDiag.Parent!.PointToScreen(exportarDiag.Location));
            Assert.True(diagEnConfig.X >= 0 && diagEnConfig.X + exportarDiag.Width <= configuracion.ClientSize.Width);

            using var usuarios = new ControlUsuarios(archivo, admin);
            usuarios.Show();
            var selector = Assert.Single(Descendientes(usuarios).OfType<ComboBox>());
            EsperarHasta(() => selector.Items.Count == 3);
            string textoAdmin = selector.GetItemText(selector.Items[0]) ?? "";
            string textoLuz = selector.GetItemText(selector.Items[1]) ?? "";
            string textoMedico = selector.GetItemText(selector.Items[2]) ?? "";
            Assert.Contains("Administrador", textoAdmin);
            Assert.Contains("Exeq. 055 · Obstetricia · luz1", textoLuz);
            Assert.DoesNotContain("  ", textoMedico);
            Assert.DoesNotContain("MED-01 · MED-01", textoMedico);
            var cerrarUsuarios = Assert.IsType<Button>(usuarios.CancelButton);
            Assert.Equal("Cerrar", cerrarUsuarios.Text);
            var cambiarClave = Descendientes(usuarios).OfType<Button>().Single(b => b.Text == "Cambiar contraseña");
            var cambiarEnUsuarios = usuarios.PointToClient(cambiarClave.Parent!.PointToScreen(cambiarClave.Location));
            var cerrarEnUsuarios = usuarios.PointToClient(cerrarUsuarios.Parent!.PointToScreen(cerrarUsuarios.Location));
            Assert.True(cambiarEnUsuarios.Y + cambiarClave.Height <= cerrarEnUsuarios.Y,
                $"Cambiar contraseña queda oculto tras el pie en tamaño normal: {cambiarEnUsuarios.Y + cambiarClave.Height} > {cerrarEnUsuarios.Y}");
        });
    }

    [Fact]
    public Task ElBloqueoInformaLosIntentosRestantesAntesDeDeshabilitar()
    {
        return EnVentana(() =>
        {
            var medico = new Medico("01", "Médica ficticia", false);
            using var bloqueo = new BloqueoDeSesion(medico, clave => clave == "correcta", new Rectangle(0, 0, 800, 600));
            bloqueo.Show();
            var clave = Descendientes(bloqueo).OfType<TextBox>().Single();
            var desbloquear = Descendientes(bloqueo).OfType<Button>().Single(b => b.Text == "Desbloquear");

            clave.Text = "erronea";
            desbloquear.PerformClick();
            Assert.Contains(Descendientes(bloqueo).OfType<Label>(), l => l.Text.Contains("4 intentos"));
            for (int i = 0; i < 3; i++)
            {
                clave.Text = "erronea";
                desbloquear.PerformClick();
            }
            Assert.Contains(Descendientes(bloqueo).OfType<Label>(), l => l.Text.Contains("queda 1 intento"));
            clave.Focus();
            PulsarTeclaDeInicio(clave, Keys.Capital);
        });
    }

    [Fact]
    public Task SiFallaElAutoguardadoAlCerrarPreguntaEnLugarDeAtraparAlMedico()
    {
        return EnVentana(() =>
        {
            string ruta = Path.Combine(Path.GetTempPath(), $"gineco-cierre-{Guid.NewGuid():N}.sqlite3");
            try
            {
                using var archivo = new Archivo(ruta);
                var (_, medica) = AdministracionDeUsuarios.CrearCuentas(archivo);
                using var editor = new Editor(archivo, medica, null);
                editor.Show();
                editor.Controls.Find("nombre", true).Single().Text = "Paciente con disco lleno";

                using (var saboteo = new Microsoft.Data.Sqlite.SqliteConnection(
                    new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = ruta, Pooling = false }.ToString()))
                {
                    saboteo.Open();
                    using var drop = saboteo.CreateCommand();
                    drop.CommandText = "DROP TABLE borrador_recuperable";
                    drop.ExecuteNonQuery();
                }

                bool dialogoVisto = false;
                void CerrarRespondiendo(int botonId)
                {
                    dialogoVisto = false;
                    using var reloj = new System.Windows.Forms.Timer { Interval = 20 };
                    int intentos = 0;
                    reloj.Tick += (_, _) =>
                    {
                        intentos++;
                        nint dialogo = GetActiveWindow();
                        if (GetDlgItem(dialogo, 6) != 0 && GetDlgItem(dialogo, 7) != 0)
                        {
                            dialogoVisto = true;
                            reloj.Stop();
                            SendMessage(dialogo, CommandMessage, botonId, 0);
                        }
                        else if (intentos > 10)
                        {
                            reloj.Stop();
                        }
                    };
                    reloj.Start();
                    editor.Close();
                }

                CerrarRespondiendo(7);
                Assert.True(dialogoVisto);
                Assert.True(editor.Visible);

                CerrarRespondiendo(6);
                Assert.True(dialogoVisto);
                Assert.False(editor.Visible);
            }
            finally
            {
                if (File.Exists(ruta)) File.Delete(ruta);
            }
        });
    }

    [Fact]
    public Task LaComparacionDeHistoriasResumeLosCamposConDiferencias()
    {
        return EnVentana(() =>
        {
            var medico = new Medico("01", "Médica ficticia", false);
            var previa = new Atencion(1, medico, new(2026, 11, 1, 9, 0, 0), new()
            {
                ["nombre"] = "PACIENTE FICTICIA",
                ["diagnosticos"] = "AMENAZA DE ABORTO"
            }, true);
            var actual = new Atencion(0, medico, new(2026, 12, 8, 10, 0, 0), new()
            {
                ["nombre"] = "PACIENTE FICTICIA",
                ["diagnosticos"] = "EMBARAZO DE 12 SEMANAS"
            }, false);

            using var vista = new VistaHistorias([previa], actual);
            vista.Show();
            string resumen = "";
            using var reloj = new System.Windows.Forms.Timer { Interval = 20 };
            reloj.Tick += (_, _) =>
            {
                if (Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Text == "Comparar atenciones") is not { } comparacion)
                    return;
                reloj.Stop();
                resumen = string.Join(" | ", Descendientes(comparacion).OfType<Label>().Select(l => l.Text));
                comparacion.Close();
            };
            reloj.Start();
            Descendientes(vista).OfType<Button>().Single(b => b.Text == "Comparar con la historia actual").PerformClick();
            Assert.Contains("Campos con cambios (1)", resumen);
            Assert.Contains("Diagnósticos", resumen);

            using var sinCambios = new VistaHistorias([previa], previa);
            sinCambios.Show();
            string resumenIgual = "";
            using var relojIgual = new System.Windows.Forms.Timer { Interval = 20 };
            relojIgual.Tick += (_, _) =>
            {
                if (Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Text == "Comparar atenciones") is not { } comparacion)
                    return;
                relojIgual.Stop();
                resumenIgual = string.Join(" | ", Descendientes(comparacion).OfType<Label>().Select(l => l.Text));
                comparacion.Close();
            };
            relojIgual.Start();
            Descendientes(sinCambios).OfType<Button>().Single(b => b.Text == "Comparar con la historia actual").PerformClick();
            Assert.Contains("Sin diferencias clínicas", resumenIgual);

            var muchosCambios = new Atencion(0, medico, new(2026, 12, 8), new()
            {
                ["nombre"] = "OTRA",
                ["edad"] = "28",
                ["cedula"] = "00100000011",
                ["telefono"] = "8095550000",
                ["ars"] = "SENASA",
                ["motivo"] = "DOLOR",
                ["abdomen"] = "BLANDO"
            });
            using var vistaMuchos = new VistaHistorias([previa], muchosCambios);
            vistaMuchos.Show();
            string resumenMuchos = "";
            using var relojMuchos = new System.Windows.Forms.Timer { Interval = 20 };
            relojMuchos.Tick += (_, _) =>
            {
                if (Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Text == "Comparar atenciones") is not { } comparacion)
                    return;
                relojMuchos.Stop();
                resumenMuchos = string.Join(" | ", Descendientes(comparacion).OfType<Label>().Select(l => l.Text));
                comparacion.Close();
            };
            relojMuchos.Start();
            Descendientes(vistaMuchos).OfType<Button>().Single(b => b.Text == "Comparar con la historia actual").PerformClick();
            Assert.Contains("más)", resumenMuchos);
        });
    }

    [Fact]
    public Task LasNuevasPacientesSeDestacanHastaAbrirlasYElAvisoLlevaAPendientes()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var llegada = Ficticia(19);
            using var transporte = new BandejaDePrueba { Pendientes = [llegada] };
            using var ventana = new Historias(archivo, new("01", "Médica", false),
                () => new HttpClient(transporte) { BaseAddress = new("https://localhost/") });
            ventana.Show();
            EsperarHasta(() => archivo.UltimaSincronizacion().HasValue);
            Assert.True(ventana.EsLlegadaReciente(llegada.Id));
            ventana.Refresh();

            FiltroDeBandeja(ventana, "Finalizadas").Checked = true;
            var aviso = Descendientes(ventana).OfType<Label>().Single(l => l.Text == "Nueva paciente de Admisión");
            // Un clic simulado con mensajes solo llega si ninguna otra ventana del escritorio tapa el aviso.
            typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(aviso, [EventArgs.Empty]);
            Assert.True(FiltroDeBandeja(ventana, "Pendientes").Checked);

            using var cerrar = new System.Windows.Forms.Timer { Interval = 20 };
            cerrar.Tick += (_, _) =>
            {
                if (Application.OpenForms.OfType<Editor>().FirstOrDefault() is not { } editor) return;
                cerrar.Stop();
                editor.Close();
            };
            cerrar.Start();
            Descendientes(ventana).OfType<Button>().Single(b => b.Text == "Abrir historia").PerformClick();
            Assert.False(ventana.EsLlegadaReciente(llegada.Id));
        });
    }

    [Fact]
    public Task ElEditorAdvierteDigitoVerificadorAtipicoEnCedulaSinBloquearElGuardado()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Médica ficticia", false);
            using var editor = new Editor(archivo, medico, null);
            editor.Show();

            var cedula = Assert.IsType<TextBox>(editor.Controls.Find("cedula", true).Single());
            var avisoCedula = Assert.IsType<Label>(editor.Controls.Find("avisoCedula", true).Single());
            Assert.False(avisoCedula.Visible);

            cedula.Text = "001-0000001-8";
            Assert.True(avisoCedula.Visible);

            editor.Controls.Find("nombre", true).Single().Text = "Paciente con cédula antigua";
            Descendientes(editor).OfType<Button>().Single(b => b.Text == "Guardar borrador").PerformClick();
            Assert.Equal("00100000018", Assert.Single(archivo.Listar(medico)).Valor("cedula"));

            using var reabierto = new Editor(archivo, medico, archivo.Listar(medico)[0]);
            reabierto.Show();
            var avisoReabierto = Assert.IsType<Label>(reabierto.Controls.Find("avisoCedula", true).Single());
            Assert.True(avisoReabierto.Visible);
            reabierto.Controls.Find("cedula", true).Single().Text = "001-0000001-7";
            Assert.False(avisoReabierto.Visible);
            reabierto.Refresh();
        });
    }

    [Fact]
    public Task RecuperacionLocalYEstadosDeSeguridadPorRolMuestranMensajesAdecuados()
    {
        return EnVentana(() =>
        {
            var carpeta = Directory.CreateTempSubdirectory("Gineco-RolSeg-");
            try
            {
                using var archivo = new Archivo(":memory:");
                var (admin, medica) = AdministracionDeUsuarios.CrearCuentas(archivo);
                archivo.ConfigurarRespaldoAutomatico(admin, carpeta.FullName, "clave-respaldo-123");
                archivo.RespaldarAutomaticamente(DateTimeOffset.UtcNow.AddDays(-3)).GetAwaiter().GetResult();

                using var bandejaAdmin = new Historias(archivo, admin);
                Assert.Contains("Comprueba la carpeta de respaldos.", bandejaAdmin.AvisoSeguridad);
                using var bandejaMedica = new Historias(archivo, medica);
                Assert.Contains("Avisa al administrador.", bandejaMedica.AvisoSeguridad);

                using var recuperar = new RecuperarCuenta(archivo, medica.Exequatur);
                recuperar.Show();
                var cuadros = Descendientes(recuperar).OfType<TextBox>().ToArray();
                var boton = Descendientes(recuperar).OfType<Button>().Single(b => b.Text == "Restablecer");

                void PulsarCerrandoAviso()
                {
                    using var reloj = new System.Windows.Forms.Timer { Interval = 15 };
                    reloj.Tick += (_, _) =>
                    {
                        nint dialogo = GetActiveWindow();
                        if (dialogo == 0 || dialogo == recuperar.Handle) return;
                        reloj.Stop();
                        SendMessage(dialogo, CommandMessage, 2, 0);
                    };
                    reloj.Start();
                    boton.PerformClick();
                }

                cuadros[2].Text = "123";
                cuadros[3].Text = "456";
                PulsarCerrandoAviso();
                Assert.NotEqual(DialogResult.OK, recuperar.DialogResult);

                cuadros[1].Text = "erronea";
                cuadros[2].Text = "nueva123";
                cuadros[3].Text = "nueva123";
                PulsarCerrandoAviso();
                Assert.NotEqual(DialogResult.OK, recuperar.DialogResult);

                cuadros[1].Text = "admin123";
                PulsarCerrandoAviso();
                Assert.Equal(DialogResult.OK, recuperar.DialogResult);
                Assert.NotNull(archivo.Entrar(medica.Exequatur, "nueva123"));
            }
            finally
            {
                carpeta.Delete(true);
            }
        });
    }

    [Fact]
    public Task LosAtajosDeTecladoRespetanLasFronterasDeSeccionYBusquedaYElPieDeCorreccion()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (admin, medica) = AdministracionDeUsuarios.CrearCuentas(archivo);
            var perfil = archivo.LeerPerfiles()[0] with
            {
                Campos = new() { ["motivo"] = "Dolor", ["estatus"] = OpcionesClinicas.Estatus[0] }
            };
            archivo.GuardarPerfil(admin, perfil);

            using var editor = new Editor(archivo, medica, null);
            editor.Show();
            var secciones = Assert.IsType<ListBox>(editor.Controls.Find("secciones", true).Single());
            Assert.Equal(0, secciones.SelectedIndex);

            DispararKeyDown(editor, Keys.Control | Keys.PageUp);
            Assert.Equal(0, secciones.SelectedIndex);

            for (int esperado = 1; esperado < Editor.Secciones.Length; esperado++)
            {
                DispararKeyDown(editor, Keys.Control | Keys.PageDown);
                Assert.Equal(esperado, secciones.SelectedIndex);
            }
            DispararKeyDown(editor, Keys.Control | Keys.PageDown);
            Assert.Equal(Editor.Secciones.Length - 1, secciones.SelectedIndex);

            DispararKeyDown(editor, Keys.Control | Keys.PageUp);
            Assert.Equal(Editor.Secciones.Length - 2, secciones.SelectedIndex);

            Assert.IsType<ComboBox>(editor.Controls.Find("perfilHistoria", true).Single()).SelectedIndex = 0;
            Descendientes(editor).OfType<Button>().Single(b => b.Text == "Aplicar perfil").PerformClick();
            Assert.Equal(OpcionesClinicas.Estatus[0], Assert.IsType<SeleccionClinica>(editor.Controls.Find("estatus", true).Single()).Valor);

            var previa1 = new Atencion(1, medica, new(2026, 10, 5, 8, 0, 0), new() { ["nombre"] = "PACIENTE UNO", ["motivo"] = "PRIMERA" }, true);
            var previa2 = new Atencion(2, medica, new(2026, 11, 9, 9, 0, 0), new() { ["nombre"] = "PACIENTE UNO", ["motivo"] = "SEGUNDA" }, true);
            long idCerrada = archivo.Guardar(medica, previa2 with { Id = 0 }, null, "");
            var cerrada = archivo.Listar(medica).Single(h => h.Id == idCerrada);
            using var editorCorreccion = new Editor(archivo, medica, cerrada);
            editorCorreccion.Show();
            editorCorreccion.Size = editorCorreccion.MinimumSize;
            editorCorreccion.PerformLayout();
            Assert.Contains(Descendientes(editorCorreccion).OfType<Button>(), b => b.Text == "Guardar corrección" && b.Visible);

            using var historialMultiple = new VistaHistorias([previa1, previa2], cerrada);
            historialMultiple.Show();
            historialMultiple.Refresh();
            var listaHistorial = Assert.Single(Descendientes(historialMultiple).OfType<ListBox>());
            listaHistorial.SelectedIndex = 1;
            historialMultiple.Refresh();
            Assert.Contains("SEGUNDA", editorCorreccion.IsDisposed ? "" : historialMultiple.Controls.Find("detalleHistoriaAnterior", true).Single().Text);

            using var revision = new RevisionExportacion(archivo.PrepararExportacion(cerrada));
            revision.Show();
            var arbol = Assert.Single(Descendientes(revision).OfType<TreeView>());
            arbol.SelectedNode = arbol.Nodes[0];
            var botonRevisar = Descendientes(revision).OfType<Button>().Single(b => b.Text == "Revisar historia");
            botonRevisar.PerformClick();
            Assert.Null(revision.CampoParaRevisar);
            Assert.Equal(DialogResult.Retry, revision.DialogResult);

            using var bandeja = new Historias(archivo, medica);
            bandeja.Show();
            var cuadroBuscar = Assert.IsType<TextBox>(bandeja.Controls.Find("buscarPaciente", true).Single());
            cuadroBuscar.Text = "PACIENTE";
            DispararKeyDown(bandeja, Keys.Control | Keys.F);
            Assert.True(cuadroBuscar.Focused);
            Assert.Equal("PACIENTE", cuadroBuscar.SelectedText);
            DispararKeyDown(bandeja, Keys.Escape);
            Assert.Equal("", cuadroBuscar.Text);
            DispararKeyDown(bandeja, Keys.F5);
        });
    }

    [Fact]
    public Task AplicarPerfilEmparejaSeleccionesSinDistinguirMayusculasYPermiteSignosEnCurso()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (admin, medica) = AdministracionDeUsuarios.CrearCuentas(archivo);
            var perfiles = archivo.LeerPerfiles();
            archivo.GuardarPerfil(admin, perfiles[0] with
            {
                Campos = new()
                {
                    ["motivo"] = "Línea uno\nLínea dos",
                    ["estatus"] = "ALTA",
                    ["previas"] = "no"
                }
            });
            archivo.GuardarPerfil(admin, perfiles[1] with
            {
                Campos = new()
                {
                    ["motivo"] = "Línea uno\nLínea dos",
                    ["estatus"] = "admitida",
                    ["previas"] = "SÍ"
                }
            });

            using var editor = new Editor(archivo, medica, null);
            editor.Show();
            var presion = Assert.IsType<EntradaVital>(editor.Controls.Find("ta", true).Single());
            presion.Controls.OfType<TextBox>().First().Text = "110";

            var selector = Assert.IsType<ComboBox>(editor.Controls.Find("perfilHistoria", true).Single());
            selector.SelectedIndex = 0;
            var botonAplicar = Descendientes(editor).OfType<Button>().Single(b => b.Text == "Aplicar perfil");
            botonAplicar.PerformClick();

            Assert.Equal("Alta", Assert.IsType<SeleccionClinica>(editor.Controls.Find("estatus", true).Single()).Valor);
            Assert.Equal("No", Assert.IsType<SeleccionClinica>(editor.Controls.Find("previas", true).Single()).Valor);
            Assert.Equal("Maternidad", Assert.IsType<SeleccionClinica>(editor.Controls.Find("origen", true).Single()).Valor);
            Assert.Equal("Línea uno" + Environment.NewLine + "Línea dos", editor.Controls.Find("motivo", true).Single().Text);

            selector.SelectedIndex = 1;
            botonAplicar.PerformClick();
            Assert.Equal("Admitida", Assert.IsType<SeleccionClinica>(editor.Controls.Find("estatus", true).Single()).Valor);
            Assert.Equal("Sí", Assert.IsType<SeleccionClinica>(editor.Controls.Find("previas", true).Single()).Valor);
        });
    }

    [Fact]
    public Task LaComparacionYConfiguracionDeMedicacionEnvuelvenTextosLargosSinRecorteHorizontal()
    {
        return EnVentana(() =>
        {
            var medico = new Medico("01", "Médica ficticia", false);
            var previa = new Atencion(1, medico, new(2026, 11, 1, 9, 0, 0), new()
            {
                ["nombre"] = "PACIENTE FICTICIA"
            }, true);
            var actual = new Atencion(0, medico, new(2026, 12, 8, 10, 0, 0), new()
            {
                ["nombre"] = "PACIENTE FICTICIA",
                ["motivo"] = "DOLOR PÉLVICO",
                ["antecedentes"] = "HTA",
                ["medicamentos"] = "LOSARTÁN",
                ["lugar"] = "HOSPITAL CENTRAL",
                ["detalle_alergias"] = "PENICILINA",
                ["diagnosticos"] = "EMBARAZO ECTÓPICO"
            }, false);

            using var vista = new VistaHistorias([previa], actual);
            vista.Show();
            int derechaResumen = 0, anchoContenedorResumen = 0;
            using var reloj = new System.Windows.Forms.Timer { Interval = 20 };
            reloj.Tick += (_, _) =>
            {
                if (Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Text == "Comparar atenciones") is not { } comparacion)
                    return;
                reloj.Stop();
                comparacion.PerformLayout();
                var etiquetaResumen = Descendientes(comparacion).OfType<Label>()
                    .Single(l => l.Text.StartsWith("Campos con cambios"));
                derechaResumen = etiquetaResumen.Right;
                anchoContenedorResumen = etiquetaResumen.Parent!.ClientSize.Width;
                comparacion.Close();
            };
            reloj.Start();
            Descendientes(vista).OfType<Button>().Single(b => b.Text == "Comparar con la historia actual").PerformClick();
            Assert.True(anchoContenedorResumen > 0);
            Assert.True(derechaResumen <= anchoContenedorResumen,
                $"Resumen de comparación recortado horizontalmente al abrir: Right={derechaResumen} > Contenedor={anchoContenedorResumen}");

            using var archivo = new Archivo(":memory:");
            var (admin, _) = AdministracionDeUsuarios.CrearCuentas(archivo);
            using var configuracion = new Configuracion(archivo, admin, _ => { });
            configuracion.Show();
            var pestanas = Assert.Single(Descendientes(configuracion).OfType<TabControl>());
            pestanas.SelectedIndex = 2;
            configuracion.Size = configuracion.MinimumSize;
            configuracion.PerformLayout();

            var notaMedicacion = Descendientes(pestanas.SelectedTab!).OfType<Label>()
                .Single(l => l.Text.StartsWith("Revisa cada texto"));
            Assert.True(notaMedicacion.Right <= notaMedicacion.Parent!.ClientSize.Width,
                $"Nota de medicación recortada en ventana mínima: Right={notaMedicacion.Right} > Contenedor={notaMedicacion.Parent.ClientSize.Width}");

            foreach (string textoBoton in new[] { "Copias de seguridad", "Control de usuarios", "Exportar diagnóstico", "Cerrar" })
            {
                var boton = Descendientes(configuracion).OfType<Button>().Single(b => b.Text == textoBoton);
                var pos = configuracion.PointToClient(boton.Parent!.PointToScreen(boton.Location));
                Assert.True(pos.X >= 0 && pos.X + boton.Width <= configuracion.ClientSize.Width,
                    $"Botón '{textoBoton}' recortado en Configuración compacta: X={pos.X}, W={boton.Width}, ClientW={configuracion.ClientSize.Width}");
            }
        });
    }

    [Fact]
    public Task SignosVitalesIncompletosONoNumericosMarcanErrorYNoCuentanComoCompletos()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Médica ficticia", false);
            using var editor = new Editor(archivo, medico, null);
            editor.Show();

            var presion = Assert.IsType<EntradaVital>(editor.Controls.Find("ta", true).Single());
            var cuadrosPresion = presion.Controls.OfType<TextBox>().ToArray();
            cuadrosPresion[0].Text = "110";
            Assert.Equal(0, editor.AvanceDeSeccion(3).Completos);
            Assert.True(editor.AvanceDeSeccion(3).Error);

            cuadrosPresion[0].Text = "";
            cuadrosPresion[1].Text = "70";
            Assert.Equal(0, editor.AvanceDeSeccion(3).Completos);
            Assert.True(editor.AvanceDeSeccion(3).Error);

            cuadrosPresion[0].Text = "110";
            Assert.Equal(1, editor.AvanceDeSeccion(3).Completos);
            Assert.False(editor.AvanceDeSeccion(3).Error);

            var frecuencia = Assert.IsType<EntradaVital>(editor.Controls.Find("fc", true).Single());
            frecuencia.Controls.OfType<TextBox>().Single().Text = "abc";
            Assert.Equal(1, editor.AvanceDeSeccion(3).Completos);
            Assert.True(editor.AvanceDeSeccion(3).Error);
        });
    }

    [Fact]
    public Task LasAlertasContextualesExponenRolAccesibleYElPieDeBandejaNoRecortaEliminar()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (admin, medica) = AdministracionDeUsuarios.CrearCuentas(archivo);
            using var editor = new Editor(archivo, medica, null);
            editor.Show();
            var avisoCedula = Assert.IsType<Label>(editor.Controls.Find("avisoCedula", true).Single());
            Assert.Equal(AccessibleRole.Alert, avisoCedula.AccessibleRole);

            using var bloqueo = new BloqueoDeSesion(medica, _ => false, new Rectangle(0, 0, 800, 600));
            bloqueo.Show();
            var avisoMayus = Descendientes(bloqueo).OfType<Label>().Single(l => l.Text.Contains("Bloq Mayús"));
            Assert.Equal(AccessibleRole.Alert, avisoMayus.AccessibleRole);

            using var respaldos = new VentanaRespaldos(archivo, admin);
            respaldos.Show();
            Assert.Contains(Descendientes(respaldos).OfType<Label>(),
                l => l.Text.Contains("Bloq Mayús") && l.AccessibleRole == AccessibleRole.Alert);

            using var bandeja = new Historias(archivo, admin);
            bandeja.Show();
            bandeja.Size = bandeja.MinimumSize;
            var pie = Descendientes(bandeja).Single(c => c.Name == "accionesHistoria");
            var etiquetaResultados = Descendientes(pie).OfType<Label>().Single();
            etiquetaResultados.Text = "Cuenta registrada. Ya se puede usar en otra computadora.";
            bandeja.PerformLayout();

            var eliminar = Descendientes(pie).OfType<Button>().Single(b => b.Text == "Eliminar del listado");
            var abrir = Descendientes(pie).OfType<Button>().Single(b => b.Text == "Abrir historia");
            var posEliminar = pie.PointToClient(eliminar.Parent!.PointToScreen(eliminar.Location));
            var posAbrir = pie.PointToClient(abrir.Parent!.PointToScreen(abrir.Location));
            var exportar = Descendientes(pie).OfType<Button>().Single(b => b.Text == "Exportar PDF");
            var posExportar = pie.PointToClient(exportar.Parent!.PointToScreen(exportar.Location));
            Assert.True(posEliminar.X + eliminar.Width <= posExportar.X,
                $"Eliminar del listado se solapa o recorta en ventana mínima: EliminarRight={posEliminar.X + eliminar.Width}, ExportarX={posExportar.X}");
            Assert.True(posAbrir.X + abrir.Width <= pie.ClientSize.Width);
        });
    }

    [Fact]
    public Task AccesoCompartidoMuestraTarjetaLocalYAlternaVisibilidadDeClave()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            archivo.Alta(null, "A", "Administradora ficticia", "abcdef");
            Velopack.VelopackApp.Build().SetAutoApplyOnStartup(false).Run();
            using var cuentas = new CuentasCompartidas(new HttpClient { BaseAddress = new("https://localhost/") }, "clave");
            using var acceso = new AccesoCompartido(cuentas, archivo, actualizaciones: new Actualizaciones());
            acceso.Show();
            acceso.PerformLayout();
            Capturar(acceso, "acceso-compartido");

            Assert.NotEmpty(acceso.Controls.Find("tarjetaAcceso", true));
            Assert.Contains(Descendientes(acceso).OfType<Label>(), l => l.Text.Contains("Compilación local", StringComparison.OrdinalIgnoreCase));
            var clave = Assert.IsType<TextBox>(acceso.Controls.Find("claveCompartida", true).Single());
            var alternar = Descendientes(acceso).OfType<Button>().Single(b => b.Text == "Mostrar");
            Assert.True(clave.UseSystemPasswordChar);
            alternar.PerformClick();
            Assert.False(clave.UseSystemPasswordChar);
            Assert.Equal("Ocultar", alternar.Text);
            alternar.PerformClick();
            Assert.True(clave.UseSystemPasswordChar);
            Assert.Equal("Mostrar", alternar.Text);
        });
    }

    [Fact]
    public Task BandejaLimpiaBusquedaNoTruncaFechaYRespetaSeleccionEnEstado()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (admin, _) = AdministracionDeUsuarios.CrearCuentas(archivo);
            var llegada = Ficticia(31);
            archivo.Recibir([llegada]);
            archivo.Guardar(admin, new Atencion(0, admin, new(2026, 11, 18, 10, 30, 0), new() { ["nombre"] = "Paciente Impresa" }, true), null, "");
            var impresa = archivo.Listar(admin)[0];
            archivo.RegistrarImpresion(impresa);

            using var bandeja = new Historias(archivo, admin, actualizaciones: new Actualizaciones());
            bandeja.Show();
            bandeja.PerformLayout();
            Capturar(bandeja, "bandeja-admin");

            var tabla = Assert.Single(Descendientes(bandeja).OfType<DataGridView>());
            var propDouble = typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            Assert.True((bool)propDouble.GetValue(tabla)!);

            var buscar = Assert.IsType<TextBox>(bandeja.Controls.Find("buscarPaciente", true).Single());
            var limpiar = Assert.IsType<Button>(bandeja.Controls.Find("limpiarBusqueda", true).Single());
            Assert.False(limpiar.Visible);
            buscar.Text = "Paciente";
            Assert.True(limpiar.Visible);
            limpiar.PerformClick();
            Assert.Equal("", buscar.Text);
            Assert.False(limpiar.Visible);

            FiltroDeBandeja(bandeja, "Todas").Checked = true;
            bandeja.Size = bandeja.MinimumSize;
            bandeja.PerformLayout();
            Capturar(bandeja, "bandeja-admin-reducida");
            int anchoFecha = TextRenderer.MeasureText("01/01/2026 12:01 AM", tabla.Font).Width + 12;
            Assert.True(tabla.Columns[2].Width >= anchoFecha,
                $"Columna 'Fecha y hora' trunca la hora en ventana mínima: Width={tabla.Columns[2].Width}, Requerido={anchoFecha}");
        });
    }

    [Fact]
    public Task EditorMuestraProgresoGlobalAtajosYOrdenNaturalEnPieReducido()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Médica ficticia", false);
            using var editor = new Editor(archivo, medico, null);
            editor.Show();
            editor.PerformLayout();
            Capturar(editor, "editor-datos-completo");

            var progreso = Assert.IsType<Label>(editor.Controls.Find("progresoHistoria", true).Single());
            string inicial = progreso.Text;
            Assert.Contains("1/", inicial);
            editor.Controls.Find("nombre", true).Single().Text = "Elena Martínez";
            editor.Controls.Find("cedula", true).Single().Text = "00100000017";
            Assert.NotEqual(inicial, progreso.Text);

            var atajos = editor.Controls.Find("atajosEditor", true).Single();
            Assert.True(atajos.Visible);

            var secciones = Assert.IsType<ListBox>(editor.Controls.Find("secciones", true).Single());
            secciones.SelectedIndex = 3;
            editor.PerformLayout();
            Capturar(editor, "editor-vitales-tarjetas");

            editor.Size = editor.MinimumSize;
            editor.PerformLayout();
            Capturar(editor, "editor-reducido-pie");
            var botones = Descendientes(editor).OfType<Button>().ToDictionary(b => b.Text);
            var posGuardar = editor.PointToClient(botones["Guardar borrador"].Parent!.PointToScreen(botones["Guardar borrador"].Location));
            var posCerrar = editor.PointToClient(botones["Cerrar"].Parent!.PointToScreen(botones["Cerrar"].Location));
            Assert.True(posGuardar.Y <= posCerrar.Y,
                $"Guardar borrador no debe caer debajo de Cerrar al envolver: GuardarY={posGuardar.Y}, CerrarY={posCerrar.Y}");
        });
    }

    [Fact]
    public Task DialogosSecundariosMuestranDiferenciasEstructuradasTarjetasYMostrarClave()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var (admin, medica) = AdministracionDeUsuarios.CrearCuentas(archivo);
            var previa = new Atencion(1, medica, new(2026, 11, 1, 9, 0, 0),
                new() { ["nombre"] = "PACIENTE", ["motivo"] = "CEFALEA", ["diagnosticos"] = "OBSERVACIÓN" }, true);
            var actual = new Atencion(0, medica, new(2026, 12, 8, 10, 0, 0),
                new() { ["nombre"] = "PACIENTE", ["motivo"] = "DOLOR PÉLVICO", ["diagnosticos"] = "OBSERVACIÓN" }, false);

            using var vista = new VistaHistorias([previa], actual);
            vista.Show();
            int filasDiferencias = 0;
            using var reloj = new System.Windows.Forms.Timer { Interval = 20 };
            reloj.Tick += (_, _) =>
            {
                if (Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Text == "Comparar atenciones") is not { } comparacion) return;
                reloj.Stop();
                try
                {
                    var tabla = Assert.IsType<DataGridView>(comparacion.Controls.Find("diferenciasComparacion", true).Single());
                    filasDiferencias = tabla.Rows.Count;
                    Capturar(comparacion, "comparacion-estructurada");
                }
                finally { comparacion.Close(); }
            };
            reloj.Start();
            Descendientes(vista).OfType<Button>().Single(b => b.Text == "Comparar con la historia actual").PerformClick();
            Assert.Equal(1, filasDiferencias);

            using var bloqueo = new BloqueoDeSesion(medica, _ => false, new Rectangle(0, 0, 900, 650));
            bloqueo.Show();
            Capturar(bloqueo, "bloqueo-sesion");
            Assert.Contains(Descendientes(bloqueo).OfType<Button>(), b => b.Text == "Mostrar");

            using var respaldos = new VentanaRespaldos(archivo, admin);
            respaldos.Show();
            Capturar(respaldos, "respaldos");
            Assert.Contains(Descendientes(respaldos).OfType<Button>(), b => b.Text == "Mostrar");

            using var revision = new RevisionExportacion(archivo.PrepararExportacion(actual));
            revision.Show();
            Capturar(revision, "revision-exportacion");
            Assert.NotEmpty(revision.Controls.Find("resumenRevision", true));
        });
    }

    private static void DispararKeyDown(Control control, Keys combinacion)
    {
        typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(control, [new KeyEventArgs(combinacion)]);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(nint ventana, uint mensaje, nint wParam, nint lParam);
}
