using Xunit;

namespace Gineco.Pruebas;

public sealed partial class Ventanas
{
    [Fact]
    public Task AlRecargarSeConservaLaPosicionYNoSeEligeOtraPaciente()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Médica ficticia", false);
            for (int i = 1; i <= 40; i++) GuardarHistoriaParaMenu(archivo, medico, $"Paciente {i:00}", 14, false);
            using var ventana = new Historias(archivo, medico);
            ventana.Show();
            FiltroDeBandeja(ventana, "En atención").Checked = true;
            var tabla = Descendientes(ventana).OfType<DataGridView>().Single();
            tabla.CurrentCell = tabla.Rows[22].Cells[0];
            tabla.FirstDisplayedScrollingRowIndex = 20;
            string elegida = (string)tabla.Rows[22].Cells[0].Value!;
            var recargar = typeof(Historias).GetMethod("Recargar", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

            recargar.Invoke(ventana, null);
            Assert.Equal(20, tabla.FirstDisplayedScrollingRowIndex);
            Assert.Equal(elegida, Assert.Single(tabla.SelectedRows.Cast<DataGridViewRow>()).Cells[0].Value);

            var historia = archivo.Listar(medico).Single(a => a.Nombre == elegida);
            archivo.Guardar(medico, historia with { Finalizada = true }, historia, "");
            for (int vez = 0; vez < 2; vez++)
            {
                recargar.Invoke(ventana, null);
                Application.DoEvents();
                Assert.Empty(tabla.SelectedRows.Cast<DataGridViewRow>());
                Assert.Equal(20, tabla.FirstDisplayedScrollingRowIndex);
                Assert.False(Descendientes(ventana).OfType<Button>().Single(b => b.Text == "Abrir historia").Enabled);
                Assert.False(Descendientes(ventana).OfType<Button>().Single(b => b.Text == "Eliminar del listado").Enabled);
            }
            Assert.StartsWith("Elige una paciente", ventana.Controls.Find("motivoAcciones", true).Single().Text);
        });
    }

    [Fact]
    public Task ElErrorApareceJuntoAlCampoYDesapareceAlCorregirlo()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            using var editor = new Editor(archivo, new Medico("01", "Médica ficticia", false), null, imprimirAlFinalizar: true);
            editor.Show();
            var guardar = Descendientes(editor).OfType<Button>().Single(b => b.Text == "Guardar borrador");
            editor.Controls.Find("nombre", true).Single().Text = "Paciente ficticia";
            var edad = editor.Controls.Find("edad", true).Single();
            edad.Text = "200";
            guardar.PerformClick();
            var error = editor.Controls.Find("errorDeCampo", true).Single();
            Assert.Same(edad.Parent, error.Parent);
            Assert.Contains("entre 0 y 130", error.Text);
            Assert.Equal("200", edad.Text);
            Capturar(editor, "error-campo");
            edad.Text = "30";
            Assert.Empty(editor.Controls.Find("errorDeCampo", true));
            editor.Size = editor.MinimumSize;
            Capturar(editor, "pie-minimo");
            guardar.PerformClick();
            Assert.Equal("Borrador guardado", editor.ResultadoGuardado);
        });
    }

    [Fact]
    public Task AlGuardarSeConfirmaYSePuedeIrALaHistoria()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            using var ventana = new Historias(archivo, new Medico("01", "Médica ficticia", false));
            ventana.Show();
            using var espera = new System.Windows.Forms.Timer { Interval = 20 };
            espera.Tick += (_, _) =>
            {
                if (Application.OpenForms.OfType<Editor>().FirstOrDefault() is not { } editor) return;
                espera.Stop();
                editor.Controls.Find("nombre", true).Single().Text = "Paciente ficticia";
                Descendientes(editor).OfType<Button>().Single(b => b.Text == "Guardar borrador").PerformClick();
            };
            espera.Start();
            Descendientes(ventana).OfType<Button>().Single(b => b.Text == "Nueva historia").PerformClick();
            EsperarHasta(() => ventana.Controls.Find("avisoGuardado", true).Single().Visible);
            Capturar(ventana, "aviso-guardado");
            Assert.Contains("Borrador guardado: PACIENTE FICTICIA", ventana.Controls.Find("textoGuardado", true).Single().Text);
            var ver = Assert.IsType<Button>(ventana.Controls.Find("verGuardada", true).Single());
            Assert.Equal("Ver en «En atención»", ver.Text);
            ver.PerformClick();
            Assert.True(FiltroDeBandeja(ventana, "En atención").Checked);
            Assert.False(ventana.Controls.Find("avisoGuardado", true).Single().Visible);
            Assert.StartsWith("Finaliza la historia", ventana.Controls.Find("motivoAcciones", true).Single().Text);
            Capturar(ventana, "motivo-apagados");
        });
    }

    [Fact]
    public Task AlRecargarConVariasElegidasSoloSeQuitaLaQueSalioDeLaLista()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Administradora ficticia", true);
            for (int i = 1; i <= 8; i++) GuardarHistoriaParaMenu(archivo, medico, $"Paciente {i:00}", 14, false);
            using var ventana = new Historias(archivo, medico);
            ventana.Show();
            FiltroDeBandeja(ventana, "En atención").Checked = true;
            var tabla = Descendientes(ventana).OfType<DataGridView>().Single();
            tabla.CurrentCell = tabla.Rows[4].Cells[0];
            tabla.Rows[5].Selected = true;
            tabla.Rows[6].Selected = true;
            string sale = (string)tabla.Rows[4].Cells[0].Value!;
            string[] quedan = [(string)tabla.Rows[5].Cells[0].Value!, (string)tabla.Rows[6].Cells[0].Value!];
            var historia = archivo.Listar(medico).Single(a => a.Nombre == sale);
            archivo.Guardar(medico, historia with { Finalizada = true }, historia, "");

            typeof(Historias).GetMethod("Recargar", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(ventana, null);
            Application.DoEvents();
            Assert.Equal(quedan.Order(), tabla.SelectedRows.Cast<DataGridViewRow>().Select(fila => (string)fila.Cells[0].Value!).Order());
        });
    }

    [Fact]
    public Task CadaErrorSeExplicaEnSuCampoYNoSeGuardaNada()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Médica ficticia", false);
            using var editor = new Editor(archivo, medico, null);
            editor.Show();
            var secciones = Assert.IsType<ListBox>(editor.Controls.Find("secciones", true).Single());
            var guardar = Descendientes(editor).OfType<Button>().Single(b => b.Text == "Guardar borrador");
            string? ErrorDeCampo() => editor.Controls.Find("errorDeCampo", true).SingleOrDefault()?.Text;

            guardar.PerformClick();
            Assert.Contains("nombre completo", ErrorDeCampo());
            editor.Controls.Find("nombre", true).Single().Text = "Paciente ficticia";
            Assert.Null(ErrorDeCampo());

            var fum = editor.Controls.Find("fum", true).Single();
            fum.Text = "31/02/2026";
            guardar.PerformClick();
            Assert.Contains("FUM", ErrorDeCampo());
            Assert.True(fum.Visible);
            fum.Text = "";

            var pulso = Assert.IsType<EntradaVital>(editor.Controls.Find("fc", true).Single());
            var casilla = pulso.Controls.OfType<TextBox>().First();
            casilla.Text = "900";
            secciones.SelectedIndex = 0;
            guardar.PerformClick();
            Assert.Null(ErrorDeCampo());
            Assert.Equal(3, secciones.SelectedIndex);
            Assert.Contains(pulso.Controls.OfType<Label>(), l => l.Visible && l.Text.StartsWith('⚠'));
            casilla.Text = "80";
            Assert.DoesNotContain(pulso.Controls.OfType<Label>(), l => l.Visible && l.Text.StartsWith('⚠'));
            Assert.Empty(archivo.Listar(medico));

            guardar.PerformClick();
            Assert.Single(archivo.Listar(medico));
        });
    }

    [Fact]
    public Task CorregirSinMotivoLoPideJuntoALaCasillaDelMotivo()
    {
        return EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("01", "Médica ficticia", false);
            GuardarHistoriaParaMenu(archivo, medico, "Paciente finalizada", 14, true);
            var historia = Assert.Single(archivo.Listar(medico));
            using var editor = new Editor(archivo, medico, historia);
            editor.Show();
            editor.Controls.Find("telefono", true).Single().Text = "8095550000";
            var guardar = Descendientes(editor).OfType<Button>().Single(b => b.Text == "Guardar corrección");
            guardar.PerformClick();
            var motivo = editor.Controls.Find(Editor.CampoMotivoCorreccion, true).Single();
            var error = editor.Controls.Find("errorDeCampo", true).Single();
            Assert.Same(motivo.Parent, error.Parent);
            Capturar(editor, "error-motivo");
            motivo.Text = "Teléfono corregido";
            Assert.Empty(editor.Controls.Find("errorDeCampo", true));
            guardar.PerformClick();
            Assert.Equal("Corrección guardada", editor.ResultadoGuardado);
        });
    }
}
