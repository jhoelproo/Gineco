namespace Gineco;

/// <summary>Antecedentes gineco-obstétricos estructurados, alertas de signos vitales e
/// indicaciones al alta dentro del editor.</summary>
internal sealed partial class Editor
{
    private Label? resumenFum;
    private Label? formulaObstetrica;
    private FlowLayoutPanel? alertasClinicas;

    private void CrearObstetricia(FlowLayoutPanel pagina)
    {
        AgregarGrupo(pagina, "Antecedentes gineco-obstétricos");
        var fila = Cuadricula(pagina, 2);
        var celdaFum = Celda(fila);
        AgregarCampo(celdaFum, "fum");
        resumenFum = Estilo.Texto("", 9);
        resumenFum.Name = "resumenFum";
        resumenFum.ForeColor = Estilo.Principal;
        resumenFum.Margin = new Padding(0, 0, 0, 6);
        resumenFum.MaximumSize = new Size(360, 0);
        celdaFum.Controls.Add(resumenFum);
        var celdaGrupo = Celda(fila);
        var grupo = AgregarSeleccion(celdaGrupo, "grupo_rh", "Grupo sanguíneo y Rh", Obstetricia.GruposSanguineos);
        grupo.FlowDirection = FlowDirection.LeftToRight;
        grupo.WrapContents = true;
        grupo.MaximumSize = new Size(380, 0);

        var formula = Cuadricula(pagina, 4);
        foreach (string clave in Obstetricia.ClavesFormula) AgregarCampo(Celda(formula), clave);
        formulaObstetrica = Estilo.Texto("", 9, true);
        formulaObstetrica.Name = "formulaObstetrica";
        formulaObstetrica.ForeColor = Estilo.Principal;
        formulaObstetrica.Margin = new Padding(0, 0, 0, 6);
        pagina.Controls.Add(formulaObstetrica);
        ayudas.SetToolTip(campos["gestas"], "Número total de embarazos, incluido el actual");
        ayudas.SetToolTip(campos["fum"], "Fecha de la última menstruación. Con el perfil Paciente embarazada se calculan la edad gestacional y la FPP");
        fecha.ValueChanged += (_, _) => ActualizarAyudasClinicas();
    }

    private void CrearAlertas(FlowLayoutPanel pagina)
    {
        alertasClinicas = new FlowLayoutPanel
        {
            Name = "alertasClinicas",
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Estilo.FondoAtencion,
            Padding = new Padding(12, 8, 12, 8),
            Margin = new Padding(0, 10, 0, 8),
            Visible = false,
            AccessibleName = "Alertas clínicas orientativas",
            AccessibleRole = AccessibleRole.Alert
        };
        pagina.Controls.Add(alertasClinicas);
        AdaptarAncho(pagina, alertasClinicas);
    }

    private void CrearIndicaciones(FlowLayoutPanel pagina)
    {
        AgregarGrupo(pagina, "Indicaciones para la paciente");
        var nota = Estilo.Texto("Se imprimen en una hoja aparte para la paciente, junto con los signos de alarma de su perfil. Se esperan cuando el estatus es Alta.", 9);
        nota.ForeColor = Estilo.Secundario;
        nota.Margin = new Padding(0, 0, 0, 4);
        pagina.Controls.Add(nota);
        AdaptarAncho(pagina, nota);
        nota.AutoSize = true;
        nota.MaximumSize = new Size(nota.Width, 0);
        AgregarCampo(pagina, "indicaciones");
        ayudas.SetToolTip(campos["indicaciones"], "Medicación en casa, cuidados y cita de seguimiento");
    }

    private bool EsEmbarazadaActual() => perfilAplicado?.Id == Obstetricia.PerfilEmbarazada;

    /// <summary>Recalcula la edad gestacional, la fórmula obstétrica y las alertas cada vez que
    /// cambia un dato del que dependen.</summary>
    private void ActualizarAyudasClinicas()
    {
        if (resumenFum is not null && campos.TryGetValue("fum", out var fum))
        {
            bool embarazada = EsEmbarazadaActual();
            string? aviso = Obstetricia.AvisoEdadGestacional(fum.Text, fecha.Value, embarazada);
            string? resumen = Obstetricia.Resumen(fum.Text, fecha.Value, embarazada);
            if (resumen is not null && !embarazada && perfilAplicado is null)
                resumen += ". Si está embarazada, aplica el perfil para ver la edad gestacional y la FPP.";
            resumenFum.Text = aviso ?? resumen ?? "";
            resumenFum.ForeColor = aviso is null ? Estilo.Principal : Estilo.Atencion;
            resumenFum.Visible = resumenFum.Text.Length > 0;
        }
        if (formulaObstetrica is not null)
        {
            string formula = Obstetricia.Formula(campos.Where(par => Obstetricia.EsClave(par.Key))
                .ToDictionary(par => par.Key, par => par.Value.Text));
            formulaObstetrica.Text = formula.Length == 0 ? "" : $"Fórmula obstétrica: {formula}";
            formulaObstetrica.Visible = formula.Length > 0;
        }
        if (alertasClinicas is null) return;
        var signos = vitales.ToDictionary(par => par.Key, par => par.Value.TextoActual);
        var alertas = AlertasClinicas.Evaluar(signos, EsEmbarazadaActual());
        alertasClinicas.SuspendLayout();
        alertasClinicas.Controls.Clear();
        if (alertas.Count > 0)
        {
            var titulo = Estilo.Texto("Alertas clínicas orientativas · no sustituyen el juicio clínico", 10, true);
            titulo.ForeColor = Estilo.Atencion;
            alertasClinicas.Controls.Add(titulo);
            foreach (var alerta in alertas)
            {
                var linea = Estilo.Texto((alerta.Grave ? "● " : "○ ") + alerta.Mensaje, 10, alerta.Grave);
                linea.ForeColor = alerta.Grave ? Estilo.Peligro : Estilo.Tinta;
                linea.MaximumSize = new Size(Math.Max(200, alertasClinicas.Width - 30), 0);
                alertasClinicas.Controls.Add(linea);
            }
        }
        alertasClinicas.Visible = alertas.Count > 0;
        alertasClinicas.ResumeLayout();
    }

    private void ValidarObstetricia(Dictionary<string, string> datos)
    {
        try { Obstetricia.LeerFum(datos.GetValueOrDefault("fum", ""), fecha.Value); }
        catch (ArgumentException)
        {
            EnfocarConError("fum");
            throw;
        }
        try { Obstetricia.ValidarFormula(datos); }
        catch (ArgumentException)
        {
            EnfocarConError("gestas");
            throw;
        }
    }

    private void EnfocarConError(string clave)
    {
        EnfocarCampo(clave);
        MarcarError(campos[clave]);
    }
}
