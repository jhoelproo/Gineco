using Xunit;

namespace Gineco.Pruebas;

public sealed partial class Ventanas
{
    [Fact]
    public async Task LasSonografiasSeSeleccionanYRestauranEnElEditor()
    {
        await EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("1", "Médica ficticia", false);
            using var editor = new Editor(archivo, medico, null);
            editor.Show();
            editor.Controls.Find("nombre", true).Single().Text = "Paciente ficticia";
            var (casillas, otras, detalle) = AbrirSonografias(editor);
            Assert.Equal(new[] { "Sonografía obstétrica", "Sonografía transvaginal", "Sonografía abdominal" }.Select(texto => texto.ToUpperInvariant()),
                casillas.Select(casilla => casilla.Text));
            Assert.All(casillas, casilla => Assert.True(casilla.Font.Bold));
            Assert.All(casillas, casilla => Assert.False(casilla.Checked));
            Assert.False(detalle.Visible);

            foreach (var casilla in casillas) casilla.Checked = true;
            otras.Checked = true;
            Assert.True(detalle.Visible);
            detalle.Text = "Sonografía de pelvis";
            otras.Checked = false;
            Assert.False(detalle.Visible);
            otras.Checked = true;
            Assert.Equal("SONOGRAFÍA DE PELVIS", detalle.Text);

            var perfil = Assert.IsType<ComboBox>(editor.Controls.Find("perfilHistoria", true).Single());
            perfil.SelectedIndex = 0;
            Descendientes(editor).OfType<Button>().Single(boton => boton.Text == "Aplicar perfil").PerformClick();
            Capturar(editor, "sonografias");
            Descendientes(editor).OfType<Button>().Single(boton => boton.Text == "Guardar borrador").PerformClick();
            var guardada = Assert.Single(archivo.Listar(medico));
            Assert.Equal("Sonografía obstétrica\nSonografía transvaginal\nSonografía abdominal\nSONOGRAFÍA DE PELVIS",
                guardada.Valor("sonografias"));
            Assert.Equal(guardada.Valor("sonografias"), archivo.PrepararExportacion(guardada).Atencion.Valor("sonografias"));

            using var reabierto = new Editor(archivo, medico, guardada);
            reabierto.Show();
            var (restauradas, otrasRestauradas, detalleRestaurado) = AbrirSonografias(reabierto);
            Assert.All(restauradas, casilla => Assert.True(casilla.Checked));
            Assert.True(otrasRestauradas.Checked);
            Assert.True(detalleRestaurado.Visible);
            Assert.Equal("SONOGRAFÍA DE PELVIS", detalleRestaurado.Text);
        });
    }

    [Fact]
    public async Task FinalizarPideElDetalleAlMarcarOtrasSonografias()
    {
        await EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("1", "Médica ficticia", false);
            using var editor = new Editor(archivo, medico, null);
            editor.Show();
            editor.Controls.Find("nombre", true).Single().Text = "Paciente ficticia";
            var (casillas, otras, detalle) = AbrirSonografias(editor);
            casillas[2].Checked = true;
            otras.Checked = true;
            detalle.Text = "   ";
            editor.EnfocarCampo("diagnosticos");
            var finalizar = Descendientes(editor).OfType<Button>().Single(boton => boton.Text == "Finalizar");
            finalizar.PerformClick();
            Assert.Empty(archivo.Listar(medico));
            Assert.True(detalle.Focused);
            Assert.Contains(Descendientes(editor).OfType<Label>(),
                aviso => aviso.Visible && aviso.Text.Contains("Especifica las otras sonografías"));

            otras.Checked = false;
            finalizar.PerformClick();
            var guardada = Assert.Single(archivo.Listar(medico));
            Assert.True(guardada.Finalizada);
            Assert.Equal("Sonografía abdominal", guardada.Valor("sonografias"));
        });
    }

    [Fact]
    public async Task ElEditorConservaLasSonografiasDeHistoriasAnteriores()
    {
        await EnVentana(() =>
        {
            using var archivo = new Archivo(":memory:");
            var medico = new Medico("1", "Médica ficticia", false);
            var anterior = new Atencion(1, medico, new DateTime(2026, 11, 29),
                new() { ["nombre"] = "Paciente ficticia", ["sonografias"] = "SONOGRAFIA TRANSVAGINAL\r\nSonografía de pelvis, control" });
            using var editor = new Editor(archivo, medico, anterior);
            editor.Show();
            var (casillas, otras, detalle) = AbrirSonografias(editor);

            Assert.Equal("SONOGRAFÍA TRANSVAGINAL", Assert.Single(casillas, casilla => casilla.Checked).Text);
            Assert.True(otras.Checked);
            Assert.True(detalle.Visible);
            Assert.Equal("SONOGRAFÍA DE PELVIS, CONTROL", detalle.Text);
        });
    }

    private static (CheckBox[] Habituales, CheckBox Otras, TextBox Detalle) AbrirSonografias(Editor editor)
    {
        editor.EnfocarCampo("sonografias");
        var control = Assert.Single(editor.Controls.Find("sonografias", true));
        var casillas = Descendientes(control).OfType<CheckBox>().ToArray();
        var otras = Assert.Single(casillas, casilla => casilla.Text == "Otras");
        return (casillas.Where(casilla => casilla != otras).ToArray(), otras, Assert.Single(Descendientes(control).OfType<TextBox>()));
    }
}
