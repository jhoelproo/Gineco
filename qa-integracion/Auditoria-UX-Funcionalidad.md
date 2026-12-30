# Auditoría de UX/UI y funcionalidad — Gineco 0.1.6

Fecha: 6/12/2026 · Alcance: aplicación de escritorio (`escritorio/`), funciones y migraciones de Supabase (`supabase/`). El prototipo Django no se auditó.

**Método.** Revisión del código fuente apoyada en un grafo de conocimiento generado con Graphify (`escritorio/graphify-out/`, 854 nodos y 42 comunidades). Los núcleos con más dependencias son `Archivo` (persistencia), `Historias` (bandeja), `Editor`, `Medico` y `Atencion`, y concentran el riesgo de regresión. No se ejecutó la aplicación ni la suite de 156 pruebas porque este equipo solo tiene el runtime de .NET, no el SDK 10. Los hallazgos de interfaz salen del código y no de una sesión real con usuarios.

**Prioridad:** P0 = riesgo clínico, de seguridad o de pérdida de datos · P1 = afecta el trabajo diario · P2 = pulido.

---

## 1. Resumen ejecutivo

El sistema tiene una base sólida: contraseñas con PBKDF2 (600 000 iteraciones), control de versiones optimista al guardar, auditoría de correcciones con motivo, autoguardado cada 3 s, respaldos cifrados con AES-GCM, RLS en Supabase, soporte de alto contraste y nombres accesibles en los campos. Para considerarlo de calidad en producción hospitalaria quedan cinco frentes:

1. **Protección del dato clínico en el puesto.** La base local no está cifrada, la sesión no se bloquea por inactividad y los respaldos solo son manuales.
2. **Validación clínica.** Los signos vitales solo se validan como números. Se aceptan valores imposibles y fechas futuras.
3. **Robustez.** No hay manejador global de errores ni registro de diagnóstico. Una excepción no prevista cierra la aplicación sin dejar rastro.
4. **Escalabilidad de la bandeja.** Cada recarga lee y deserializa todas las historias, cada 5 s cuando hay cambios.
5. **Eficiencia de captura.** No hay atajos de teclado ni indicadores de avance por sección. Todo el texto se fuerza a MAYÚSCULAS y los errores aparecen lejos del campo.

**Estado de los P0 (6/12/2026):** F1, F2, F3 (con U5) y F4 están corregidos en el código y cubiertos por `pruebas-escritorio/SeguridadYRespaldos.cs`. La suite pasa 281/281. F1 se resolvió con EFS y no con SQLCipher (ver la nota en F1). Falta verificarlos en los puestos del hospital.

**Rediseño de la interfaz (6/12/2026):** también quedan corregidos U2, U3, U4, U10, U11, U13, U14, U15, U16 y U17, y U8 en parte: hay ayudas emergentes en la bandeja y en las acciones del editor. La suite pasa 284/284.

**Rediseño integral y auditoría visual en local (11/12/2026):** además de las correcciones estructurales previas (`F1`–`F6`, `F9`, `F11`, `U2`–`U5`, `U7`–`U8`, `U10`–`U18`, `V1`–`V8`), se aplicó una mejora visual y de experiencia de usuario completa en todas las pantallas locales (`AccesoCompartido`, `Historias`, `Editor`, `VistaHistorias`, `Configuracion`, `ControlUsuarios`, `VentanaRespaldos`, `BloqueoDeSesion` y `Estilo`): tarjeta centrada de acceso con identificador de compilación local y botón **Mostrar/Ocultar** contraseña; píldoras de estado y barra de progreso global en vivo en `Editor`; numeración visual y tarjeta de atajos en la barra lateral; pie del editor en orden natural al envolver; insignias de estado, `DoubleBuffered`, limpieza rápida de búsqueda (`×`), fechas sin truncamiento y barra de resumen de selección en `Historias`; tabla estructurada de campos modificados en **Comparar atenciones**; tarjetas de dos columnas en `ControlUsuarios`; tarjetas separadas en `VentanaRespaldos`; y resumen visual de avisos en `RevisionExportacion` y **Corrección ortográfica**. Ver secciones 5 y 6.

---

## 2. Funcionalidad, seguridad y robustez

| # | Prio | Hallazgo | Evidencia | Recomendación |
|---|---|---|---|---|
| F1 | P0 · **Corregido** | La base clínica `%LOCALAPPDATA%\Gineco\historias.sqlite3` se guarda sin cifrar. Cualquier persona con acceso a la cuenta de Windows o al disco puede leerla. | `Archivo.cs:18-21`, `Program.cs:16-18` | Cifrar la base (SQLCipher, o una clave protegida con DPAPI) o, como mínimo, exigir BitLocker en los puestos y documentarlo como requisito. **Hecho:** `ProteccionLocal.cs` cifra la carpeta con EFS al iniciar, sin migrar la base ni añadir bibliotecas nativas. Si EFS no está disponible (Windows Home), la bandeja pide BitLocker al administrador. SQLCipher queda como opción si se quiere una clave independiente de Windows. |
| F2 | P0 · **Corregido** | La sesión no se bloquea por inactividad. En una PC de consultorio compartida, la sesión del médico queda abierta para el siguiente usuario. | No hay temporizador de inactividad en `Historias` ni en `Editor` | Bloquear la sesión tras N minutos sin actividad y pedir la contraseña para volver. El borrador ya se autoguarda, así que no se pierde nada. **Hecho:** pantalla completa a los 15 minutos sin interacción en ninguna ventana de Gineco, desbloqueo sin conexión y **Cerrar sesión** tras 5 intentos fallidos (`BloqueoDeSesion.cs`, `Historias.Bloqueo.cs`). |
| F3 | P0 · **Corregido** | Los signos vitales solo se validan como formato numérico. Se aceptan valores como FC 900, SpO₂ 180, temperatura 400 o una TA sistólica menor que la diastólica. | `EntradaVital.cs:69-78` | Definir rangos fisiológicos por campo. Si un valor queda fuera de lo plausible, pedir confirmación con un aviso; si es imposible, bloquearlo. Validar que la sistólica sea mayor que la diastólica. Mostrar la unidad junto al campo. **Hecho:** `RangosVitales` en `SignoVital.cs` y aviso junto al campo en `EntradaVital.cs`. |
| F4 | P0 · **Corregido** | Los respaldos solo son manuales y el contenido clínico vive en una sola PC (el README indica que no se sincroniza). Si falla el disco, se pierden las historias. | `Archivo.Respaldos.cs`, `escritorio/README.md` | Programar un respaldo cifrado diario automático, guardarlo fuera del equipo (unidad de red o Supabase Storage) y avisar en la bandeja cuando no haya un respaldo reciente. **Hecho:** respaldo cifrado cada 24 h en la carpeta que elige el administrador, con rotación de 14 copias y aviso en la bandeja (`Archivo.RespaldoAutomatico.cs`, `Historias.Respaldos.cs`, `VentanaRespaldos.cs`). |
| F5 | P1 · **Corregido** | No hay manejador global de excepciones (`Application.ThreadException` ni `AppDomain.UnhandledException`). Con varios `async void` (`AbrirSeleccion`, `Editar`) y acciones sin `try` (`MoverSeleccion`), un error inesperado cierra la aplicación sin mensaje. | `Program.cs:10-26`, `Program.cs:309,362`, `Historias.Bandeja.cs:56-60` | Instalar manejadores globales que muestren un mensaje amable, registren el error y conserven el borrador. **Hecho:** `Program.InstalarManejadoresGlobales` captura excepciones de interfaz y dominio, registra el tipo de fallo en `RegistroDiagnostico` y tranquiliza al médico sobre la conservación del borrador. |
| F6 | P1 · **Corregido** | No hay registro de diagnóstico. Los errores de sincronización solo se muestran en una etiqueta y hay `catch (Exception)` que no dejan rastro. Un fallo en el hospital no se puede investigar a distancia. | `Historias.Actualizaciones.cs:24,114,136`, `Historias.Admision.cs:79-82` | Añadir un registro local rotativo (sin datos de pacientes) en `%LOCALAPPDATA%\Gineco\Registros` y una opción para exportarlo desde Configuración. **Hecho:** `RegistroDiagnostico.cs` escribe tipo de excepción y método de origen (nunca `Message` ni datos clínicos) con rotación automática a 256 KB, traza fallos de actualización en segundo plano y permite exportarlo en orden cronológico mediante **Exportar diagnóstico** en Configuración. |
| F7 | P1 | La bandeja no escala. `Recargar()` lee todas las historias y deserializa su JSON completo. Se ejecuta al recibir admisiones, cambios o retiros (sondeo cada 5 s) y al cerrar el editor. `BuscarAfiliada` hace lo mismo en memoria. Con un año de uso (unas 10 000 historias) se notará lentitud. | `Archivo.cs:132-154`, `Historias.Bandeja.cs:228-245`, `Historias.Admision.cs:60-72` | Guardar nombre, cédula y NSS en columnas indexadas. Paginar o limitar la bandeja por fecha y hacer recargas incrementales. Buscar a la afiliada con SQL, no en memoria. |
| F8 | P1 | La fecha de atención no se valida: se acepta una fecha futura o muy antigua, que también se puede cambiar al corregir una historia finalizada. | `Clinica.cs:53-66`, `Editor.cs:546` | Impedir fechas futuras (con un margen de minutos) y pedir confirmación si la fecha difiere más de 24 h de la actual. **Corregido (14/12/2026):** se rechaza una fecha futura (margen de 10 min) y se pide confirmar si se aleja más de 24 h; una fecha ya guardada no se vuelve a revisar. |
| F9 | P1 · **Corregido** | La cédula solo se valida por longitud (11 dígitos), no por su dígito verificador. Un error al teclear provoca coincidencias falsas en **Buscar afiliada**. | `Clinica.cs:79-85` | Validar el dígito verificador de la cédula dominicana y mostrar un aviso que no bloquee el guardado, porque existen cédulas antiguas atípicas. **Hecho:** `Clinica.CedulaDominicanaValida` comprueba el algoritmo módulo 10 y `Editor.AgregarAvisoCedula` muestra un aviso ámbar contextual bajo el campo sin impedir guardar ni buscar. |
| F10 | P1 | La contraseña mínima tiene 6 caracteres y el inicio de sesión local no limita los intentos fallidos (el compartido sí, gracias a Supabase). | `Archivo.cs:9`, `Program.cs:59-67` | Subir el mínimo a 8–10 caracteres y bloquear temporalmente tras 5 intentos fallidos en el inicio de sesión local. |
| F11 | P1 · **Corregido** | El autoguardado puede atrapar al usuario: si falla al cerrar, la ventana cancela el cierre y la única salida es **Guardar borrador**, que también escribe en SQLite. | `Editor.Autoguardado.cs:31-35` | Si el autoguardado falla, preguntar «No se pudo guardar el borrador. ¿Cerrar de todos modos?» en vez de bloquear el cierre. **Hecho:** confirmación `YesNo` con opción predeterminada segura (`No`) en `Editor.Autoguardado.cs`. |
| F12 | P1 | Las actualizaciones se descargan de GitHub Releases sin firma de código, por lo que Windows SmartScreen advierte en cada instalación y no se comprueba quién publicó el paquete. | `Empaquetar.ps1` (sin `signtool` ni firma de Velopack) | Firmar el instalador y los paquetes (certificado de firma de código; Velopack admite `--signParams`). |
| F13 | P2 | El inicio de sesión sugiere nombres y usuarios de las cuentas desde 2 caracteres, lo que permite enumerar el personal desde cualquier puesto vinculado. | `SugerenciasDeAcceso.cs`, `gineco_sugerir_cuentas` | Es aceptable en una red interna. Si preocupa, exigir 3 caracteres y devolver solo el nombre visible. |
| F14 | P2 | Funciones pendientes según el README: desactivar cuentas desde la interfaz y reutilizar fichas de pacientes. | `escritorio/README.md` | Incluirlas en el plan de la próxima beta. La desactivación es necesaria cuando un médico deja el hospital. **Parcial (14/12/2026):** **Buscar afiliada** sin cédula ni NSS busca por nombre (sin tildes, palabras en cualquier orden) y deja elegir la paciente en una lista con cédula, NSS y última visita. Falta desactivar cuentas desde la interfaz. |
| F15 | P2 | El prototipo Django sigue en la raíz del repositorio (`clinica/`, `manage.py`). Confunde a quien llega nuevo y suma superficie de mantenimiento. | Raíz del repositorio | Moverlo a `archivo/django/` o a una rama aparte. |
| F16 | P2 | No hay integración continua (falta `.github/workflows`). Las pruebas, el formato y la cobertura dependen de ejecuciones manuales. | Raíz del repositorio | Añadir un workflow de Windows con `dotnet test`, `dotnet format --verify-no-changes` y las pruebas SQL de Supabase. |

---

## 3. UX/UI

### 3.1 Editor de la historia clínica

| # | Prio | Hallazgo | Evidencia | Recomendación |
|---|---|---|---|---|
| U1 | P1 | Todos los campos fuerzan MAYÚSCULAS, incluidos los textos narrativos largos (motivo, examen físico, manejo). El texto en mayúsculas se lee más despacio, oculta los acentos al revisar y hace el PDF más denso. | `Editor.cs:417` (`CharacterCasing.Upper`) y `Editor.cs:493` (`ToUpperInvariant`) | Mantener mayúsculas en nombre, ARS y nacionalidad. Usar escritura normal en los campos narrativos. |
| U2 | P1 · **Corregido** | Los errores aparecen en una sola etiqueta al pie de la ventana, lejos del campo. El campo con error no se marca. | `Editor.cs:586-592` | Marcar el campo (borde rojo e icono), mostrar el mensaje debajo de él y mantener el resumen al pie. |
| U3 | P1 · **Corregido** | La navegación por secciones no muestra el avance: no se ve qué secciones están completas, vacías o tienen errores antes de **Finalizar**. | `Editor.cs:163-180` (`DibujarSeccion`) | Añadir un indicador por sección (✓ completa · ● pendiente · ! error), calculado con la misma lógica que la revisión antes de imprimir. |
| U4 | P1 · **Corregido** | No hay atajos de teclado en toda la aplicación (0 `ShortcutKeys` ni `KeyPreview` para acciones). | `grep` sobre `escritorio/` | Ctrl+S guardar borrador · Ctrl+Enter finalizar · Ctrl+Re Pág/Av Pág cambiar de sección · Ctrl+N nueva historia · Ctrl+F buscar · F5 actualizar. Indicarlos en las etiquetas o en información sobre herramientas. |
| U5 | P1 · **Corregido** | Los signos vitales no muestran la unidad en pantalla (solo se añade en el PDF), así que la temperatura o la presión pueden introducirse en otra escala sin que nadie lo note. | `EntradaVital.cs`, README | Mostrar la unidad a la derecha de cada campo (mmHg, °C, lpm, rpm, %) y un rango orientativo como texto de ayuda. |
| U6 | P1 | **Finalizar** guarda sin resumen previo, aunque después cualquier cambio exige escribir un motivo de corrección. | `Editor.cs:461`, `Archivo.cs:167` | Antes de finalizar, mostrar la misma revisión que se usa al imprimir (campos vacíos y predeterminados intactos) con **Finalizar de todos modos** y **Volver**. **Corregido (14/12/2026):** **Finalizar** muestra antes la revisión de campos vacíos y predeterminados sin cambios, con **Finalizar de todos modos** o doble clic para ir al campo. Los borradores no la piden. |
| U7 | P2 · **Corregido** | Al aplicar un perfil se reconstruyen todas las páginas: se pierde el desplazamiento, el foco y el historial de deshacer de los campos. | `Editor.cs:211-245` | Actualizar los valores de los controles existentes en vez de recrearlos. **Hecho:** `Editor.SincronizarControlesConPerfil` actualiza en sitio solo los controles cuyo texto cambió, conservando instancias, foco, scroll e historial `Ctrl+Z`. |
| U8 | P2 · **Corregido** | No hay información sobre herramientas en ningún control (0 `ToolTip`). | `grep` sobre `escritorio/` | Añadir ayudas breves a **Aplicar perfil**, **Buscar afiliada**, **Descartar cambios** y los estados de la bandeja. **Hecho:** ayudas emergentes completas en filtros de estado, período, acciones del editor, perfil y búsqueda de afiliada. |
| U9 | P2 | La hora se muestra como `AM/PM` (cultura invariante), mientras la documentación y el uso local en español emplean `a. m./p. m.`. | `Clinica.cs:41-42`, `Editor.Autoguardado.cs:100` | Unificar con la cultura `es-DO`. |

### 3.2 Bandeja (Historias clínicas)

| # | Prio | Hallazgo | Evidencia | Recomendación |
|---|---|---|---|---|
| U10 | P1 · **Corregido** | La terminología de impresión es confusa: «Enviada a impresión», «En cola de impresión», «Impresión confirmada» y «Error de impresión» conviven con el filtro «Enviadas a impresión». Son cuatro términos para un mismo concepto. | `Historias.Bandeja.cs:205-217` | Reducirlos a «Impresa» (con ✓ si Windows lo confirma) e «Impresión fallida». Dejar el detalle de la cola en la información sobre herramientas. |
| U11 | P1 · **Corregido** | **Eliminar del listado** está junto a **Exportar PDF**, tiene el mismo estilo neutro y aparece habilitado para todos los usuarios, aunque los médicos necesitan autorización de un administrador. | `Program.cs:184,232-236,304` | Separarlo a la izquierda o llevarlo al menú contextual, darle un estilo de acción destructiva y mostrar «Requiere administrador» a los médicos. |
| U12 | P1 · **Corregido** | El aviso «Nueva paciente de Admisión» desaparece a los 6,5 s. Si el médico no estaba mirando, solo queda el contador. | `Historias.Admision.cs:111-135` | Resaltar las filas nuevas hasta que alguien las abra y mostrar una insignia persistente en **Pendientes**. **Hecho:** las filas recién llegadas conservan un indicador lateral ámbar (`EsLlegadaReciente`) hasta que se abren, y pulsar el aviso lleva directamente a **Pendientes**. |
| U13 | P2 · **Corregido** | **Cambiar médico** tiene el mismo peso visual que **Nueva historia**, justo a su lado. | `Program.cs:217-218` | Moverlo a la derecha, junto al nombre del médico activo, que hoy no se muestra en la cabecera. |
| U14 | P2 · **Corregido** | La cabecera no indica qué médico tiene la sesión abierta. Esto es clave en una PC compartida. | `Program.cs:204-215` | Mostrar «Dr./Dra. Nombre · Administrador» en la cabecera. |
| U15 | P2 · **Corregido** | El PDF exportado se llama `Historia-{id}.pdf` por defecto, un nombre que no permite reconocerlo en una carpeta. | `Program.cs:434` | Usar `AAAA-MM-DD_Apellido-Nombre_Historia-{id}.pdf`. |
| U16 | P2 · **Corregido** | En la tabla, el ancho fijo de la columna Paciente y la letra en negrita de 12 pt también se aplican a la columna Fecha, que compite visualmente con el nombre. | `Program.cs:275-283` | Usar negrita solo en el nombre y letra normal en la fecha. |

### 3.3 Consistencia y accesibilidad

| # | Prio | Hallazgo | Evidencia | Recomendación |
|---|---|---|---|---|
| U17 | P2 · **Corregido** | Hay 10 `MessageBox.Show(this, "...")` sin título ni icono, por lo que la ventana aparece en blanco y es inconsistente con el resto. | `grep` en `escritorio/*.cs` | Crear un helper `Avisos.Error/Info/Confirmar` con el título y el icono de la aplicación. **Hecho:** el 100 % de los `MessageBox.Show` de `escritorio/` incluye título, icono explícito y botón predeterminado seguro (`Button2`) en confirmaciones destructivas. |
| U18 | P2 · **Corregido** | `Estilo.Texto` crea una `Font` nueva por cada etiqueta y nunca la libera, lo que consume identificadores GDI en sesiones largas. | `Estilo.cs:33-38` | Reutilizar fuentes en caché por tamaño y peso, como ya se hace con `LetraFuerte`. **Hecho:** caché `ConcurrentDictionary` en `Estilo.Fuente` compartido en toda la aplicación; además se retiró la clase duplicada sin uso `Apariencia.cs`. |
| U19 | P2 | En el formulario de acceso antiguo, un botón **Iniciar sesión** deshabilitado hace de pestaña activa. Parece un botón roto. | `Program.cs:165-170` | Usar pestañas o un título. Si ese flujo ya no se usa con cuentas compartidas, eliminarlo. |
| ✓ | — | Puntos fuertes: soporte de alto contraste, nombres accesibles en todos los campos, color acompañado de una etiqueta, objetivos de clic de 42 px, escalado por DPI y navegación compacta en ventanas pequeñas. | `Estilo.cs`, `Editor.cs` | Mantenerlos. Falta verificarlo con el Narrador de Windows. |

---

## 4. Plan sugerido

**Sprint 1 (seguridad y calidad clínica):** F1, F2, F3, F4, F5, F6, U5.
**Sprint 2 (eficiencia del médico):** U1, U2, U3, U4, U6, U10, U11, U12, F8, F9.
**Sprint 3 (escala y mantenimiento):** F7, F10, F11, F12, F16, U14 y el resto de P2.

**Validación pendiente:** hacer una prueba con 2 o 3 médicos reales (tiempo para completar una historia y errores cometidos) y repetir el QA en los puestos del hospital, que sigue **NO VERIFICADO** en `Mejoras-Gineco.md`.

---

## 5. Hallazgos adicionales de la auditoría visual renderizada (8/12/2026)

| # | Severidad | Hallazgo visual / UX detectado en capturas | Causa raíz | Solución aplicada en local |
|---|---|---|---|---|
| V1 | Crítica · **Corregido** | En ventana reducida (`MinimumSize` 770×505), los botones **Guardar borrador**, **Finalizar**, **Descartar cambios**, **Cerrar** y **Siguiente** quedaban cortados al pie del editor; además, en tamaño normal (`1040×660`) el pie crecía a 204 px y ocultaba la barra lateral **Secciones · avance**. | `Panel`/`TableLayoutPanel` con `AutoSizeMode.GrowOnly` y medición sin ancho propuesto apilaban 4 filas de botones (204 px), reduciendo `cuerpo.Height` por debajo del umbral compacto. | `TableLayoutPanel` con `AutoSizeMode.GrowAndShrink` y pre-cálculo de `MaximumSize`/`MinimumSize` en `Editor.OnLayout`: pie de 60 px en una fila a tamaño normal (con barra lateral `Secciones · avance` visible) y envoltura limpia en 2 filas a tamaño mínimo. |
| V2 | Crítica · **Corregido** | En **Signos vitales**, el rango habitual de presión arterial (`Habitual 90–140 / 60–90`) aparecía cortado incluso a tamaño normal, y las alertas fisiológicas (`⚠`) quedaban fuera de la celda e invisibles. | `EntradaVital` usaba `FlowLayoutPanel` con `WrapContents = false` (~700 px en una columna de ~340 px). | `WrapContents = true` con `SetFlowBreak` para separar casillas+unidad, referencia habitual y alerta clínica con color diferenciado (`Peligro` vs `Atencion`). |
| V3 | Alta · **Corregido** | El contador de avance lateral mostraba `0/1` en **Pruebas de laboratorio** aunque hubiera análisis y sonografías marcadas, no alertaba `!` cuando faltaban detalles obligatorios y truncaba 3 títulos de sección (`...`). | `Editor.AvanceDeSeccion` omitía `EntradaEstudios` y detalles condicionales; barra lateral de 254 px insuficiente. | Incorporados `laboratorios` y `sonografias` (`TieneValor`/`FaltaDetalle`), resaltado de error en detalles vacíos y barra lateral ampliada a 292 px sin truncamientos. |
| V4 | Alta · **Corregido** | En ventana compacta de la bandeja, el banner rojo de seguridad recortaba líneas envueltas cuando coexistían alertas de respaldo y EFS, y la tabla forzaba scroll horizontal truncando `Admisi...`. | `avisoSeguridad` medía el alto antes de ajustar ancho (`DT_CALCRECT`) y suma de `MinimumWidth` de columnas (714 px) excedía el área útil. | Pre-medición exacta con `TextRenderer.MeasureText(..., WordBreak)` en `Historias.OnLayout`, ajuste dinámico de `conexion.MaximumSize` y calibración de `MinimumWidth` (664 px totales, `Admisión` 98 px). |
| V5 | Alta · **Corregido** | **Revisar antes de exportar / Confirmar impresión** abría con todas las secciones colapsadas (`[+]`) y pulsar `Esc` abría el editor en vez de cancelar. | Solo se expandía cuando había 1 nodo y `CancelButton` apuntaba a `Revisar historia` (`DialogResult.Retry`). | `ExpandAll()` al abrir, navegación con doble clic sobre cualquier campo y botón explícito **Cancelar** (`DialogResult.Cancel`) en `CancelButton`. |
| V6 | Media · **Corregido** | Campos **Especificación de alergias** y bloque **Sugerencias de historias anteriores** quedaban estrechos respecto al resto de la página; desalineación vertical en barra de perfil. | Doble resta de margen de scrollbar en contenedores anidados y tope fijo de `460 px` en `SugerenciasMedicacion`. | `AdaptarAncho` distingue paneles con y sin `AutoScroll` usando `MinimumSize` en controles `AutoSize`, logrando alineación exacta al píxel. |
| V7 | Media · **Corregido** | **Control de usuarios** forzaba scroll vertical ocultando **Cambiar contraseña** tras el pie, duplicaba identificadores (`MED-01 · MED-01`) con doble espacio y carecía de botón **Cerrar** (igual que **Configuración interna**); encabezado `22 pt` duplicado en **Sugerencias de medicamentos**. | `[Actualizar lista]` en fila propia, alto inicial de 650 px insuficiente, plantilla de texto sin filtrar campos vacíos y barra inferior sin acción de salida. | `[Actualizar lista]` en línea con `Cuenta`, `ClientSize` de `560×705` sin scroll vertical, formato limpio con `Exeq.` cuando difiere, botón **Cerrar** (`CancelButton`) en ambas ventanas (**Exportar diagnóstico** añadido en `Configuracion`) y subtítulo limpio en `ConfigurarMedicacion`. |
| V8 | Media · **Corregido** | **Historias anteriores**, **Sugerencias de acceso** y **Comparar atenciones** usaban listas sin estilo o requerían lectura línea por línea; bloqueo de sesión no indicaba intentos restantes ni `Bloq Mayús`. | `ListBox` nativo sin `OwnerDrawFixed` y comparación sin síntesis previa. | Listas estilizadas con `Estilo.Resalte`/`Estilo.Principal`, banda superior con resumen de **Campos con cambios** y tabla estructurada `diferenciasComparacion` en comparación, contador de intentos restantes y detector de `Bloq Mayús`. |

---

## 6. Renovación integral de UI/UX aplicada en local (11/12/2026)

| Área | Mejora visible y de experiencia aplicada | Archivos |
|---|---|---|
| Sistema visual (`Estilo`) | Tokens de superficie y píldoras (`Superficie`, `FondoInsignia`, `FondoExito`, `FondoAtencion`, `BordeSuave`), helper compartido `Tarjeta`/`DibujarTarjeta`, `Insignia`, `Separador`, `CampoClave` (**Mostrar/Ocultar** contraseña) y `HabilitarDobleBufer` en tablas y listas. | `Estilo.cs` |
| Inicio de sesión y bloqueo | Tarjeta centrada con acento superior, insignia **Compilación local · v0.1.7**, botón **Mostrar/Ocultar** contraseña y separador claro de acciones secundarias. | `AccesoCompartido.cs`, `BloqueoDeSesion.cs`, `SugerenciasDeAcceso.cs` |
| Bandeja de historias | Píldoras de estado con soporte de fila seleccionada, marcador `—` en celdas vacías, botón `×` para limpiar búsqueda, columna `Fecha y hora` y `Cédula` sin truncamiento en ventana mínima y barra inferior de resumen de selección. | `Program.cs`, `Historias.Diseno.cs`, `Historias.Bandeja.cs`, `Historias.Admision.cs` |
| Editor clínico | Píldora de estado + barra de **progreso global** en vivo (`Progreso: c/t (%)`), barra de perfil en tarjeta, numeración visual y tarjeta de **atajos de teclado** en la barra lateral, tarjetas en **Signos vitales** y **Afiliación**, y orden natural del pie (`Guardar borrador` siempre arriba al envolver). | `Editor.cs`, `Editor.Diseno.cs`, `Editor.Afiliada.cs`, `EntradaVital.cs`, `SugerenciasMedicacion.cs` |
| Diálogos de revisión y administración | Tabla estructurada de diferencias (`Campo`, `Anterior`, `Actual`) en **Comparar atenciones**; diseño en 2 columnas por tarjetas en **Control de usuarios**; tarjetas diferenciadas en **Copias de seguridad**; panel informativo ampliado en **Corrección ortográfica** y resumen con insignias en **Revisar antes de exportar**. | `VistaHistorias.cs`, `ControlUsuarios.cs`, `VentanaRespaldos.cs`, `Configuracion.cs` |

---

## 7. Efectos de interfaz y reauditoría (31/12/2026)

Los efectos orientan y no decoran: duran entre 120 y 260 ms, no reciben clics ni el foco y no retrasan la escritura. Se apagan solos si Windows tiene desactivados los efectos de animación, en alto contraste y por escritorio remoto.

| Efecto | Dónde se aplica | Dónde no, y por qué | Archivos |
|---|---|---|---|
| Crossfade | Secciones del editor y pestañas de **Configuración** | Lista de pacientes: ver filas viejas sobre las nuevas podría llevar a abrir la historia equivocada | `Efectos.cs` (`Fundido`), `Editor.cs`, `Configuracion.cs` |
| Shared element | El nombre de la paciente viaja de su fila al título del editor | Historias nuevas: no tienen una fila de origen | `Efectos.cs` (`ViajeDeTitulo`), `Program.cs`, `Historias.Edicion.cs` |
| Magnification | El texto de las secciones crece bajo el puntero | Las filas no cambian de tamaño ni de lugar, para que el clic caiga donde se apunta | `Efectos.cs` (`Lupa`), `Editor.cs` |
| Blur | Preguntas importantes: retirar, descartar, finalizar, fecha dudosa, imprimir y exportar. Queda nítida la paciente afectada | Ventanas de trabajo normales | `Efectos.cs` (`Enfoque`) |

### Hallazgos corregidos

| # | Prio | Hallazgo | Solución |
|---|---|---|---|
| R1 | P1 | Abrir una sección recalculaba el diseño hasta 217 veces. | `Estilo.DistribuirUnaVez` agrupa el cálculo. En Wine, la primera apertura de **Consulta y antecedentes** pasó de unos 1100 ms a 160 ms y la de **Signos vitales** de unos 600 ms a 230 ms. |
| R2 | P1 | Tras cambiar el tamaño de la ventana, algunas secciones conservaban el ancho anterior: los datos obstétricos se salían de la ventana mínima. | La sección toma el tamaño disponible antes de mostrarse. |
| R3 | P2 | Contraste insuficiente en **Pendiente** (4,13:1) y **Finalizada** (4,47:1). | Tonos más oscuros: 5,49:1 y 5,82:1. Lo vigila una prueba. |
| R4 | P2 | La bandeja vacía no decía qué hacer. | Debajo del mensaje aparece el siguiente paso según el filtro, la fecha y la búsqueda. |

### Siguen abiertos

F7 (la bandeja lee todas las historias en cada recarga), F10 (contraseña mínima de 6 caracteres y sin límite de intentos en el acceso local), F12 (instalador sin firma), F16 (sin integración continua) y U1 (todo en mayúsculas). Cambian datos, seguridad o la forma de escribir, así que necesitan una decisión previa.

**Falta comprobar en Windows:** la fluidez de los efectos en los equipos del consultorio y con escalas de pantalla de 125 % y 150 %. Las pruebas de esta ronda se ejecutaron en Wine.
