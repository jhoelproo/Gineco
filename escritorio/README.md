# Gineco para Windows

Aplicación de escritorio en C# con Windows Forms. Se abre directamente desde Windows. La exportación PDF coloca el logo del Hospital Provincial Dr. Ángel Contreras a la izquierda y el del SNS a la derecha en todas las páginas. Los recursos gráficos provienen de la referencia entregada.

Para compilar y ejecutar desde la raíz del repositorio con el SDK de .NET 10:

```powershell
dotnet run --project escritorio/Gineco.csproj
dotnet test pruebas-escritorio/Gineco.Pruebas.csproj --collect 'XPlat Code Coverage'
dotnet publish escritorio/Gineco.csproj -c Release -r win-x64 --self-contained
```

Inicia sesión con tu usuario y contraseña de Gineco. Las cuentas médicas compartidas están en Supabase Auth y se pueden usar en cualquier PC con Gineco e Internet. Los administradores también usan su cuenta de Supabase para iniciar sesión y administrar cualquier puesto. Desde el historial puedes registrar historias, buscarlas, guardar borradores, finalizar una atención y exportar a PDF. Una corrección de una historia finalizada requiere un motivo. La base clínica de cada PC queda en `%LOCALAPPDATA%\Gineco\historias.sqlite3`.

Para buscar tu cuenta, escribe al menos dos caracteres del nombre, apellido o usuario. Elige de la lista el nombre con el usuario que te corresponde y escribe tu contraseña. Los puestos de consulta vinculados buscan las cuentas en Supabase. Las demás PC muestran las cuentas conocidas en ese equipo. En todos los puestos puedes escribir directamente tu usuario. El exequátur se administra como dato profesional al crear o editar una cuenta.

La base de la versión Django se conserva por separado. La aplicación de escritorio aún no migra las cuentas ni las atenciones de Django, y quedan pendientes la desactivación de cuentas desde la interfaz y la reutilización de fichas de pacientes.

En la versión 0.1.1, el editor incluye un selector AM/PM y la bandeja, el historial y el PDF muestran la hora en formato de 12 horas. El PDF destaca en negrita el nombre, NSS, teléfono y ARS de la paciente, además del nombre y exequátur del médico. La sección de origen muestra la opción seleccionada. Las observaciones del origen que se registraron antes se conservan en las historias guardadas.

**Registrarse**, **Registrar médico** y **Olvidé mi contraseña** requieren la autorización de un administrador con cuenta compartida. El mínimo es de seis caracteres al crear o restablecer una contraseña.

Para activar una cuenta administradora a partir de una cuenta local anterior, un operador del proyecto Ginecología prepara el archivo privado `%LOCALAPPDATA%\Gineco\vinculo-cuentas.dat` con un código de un solo uso. En el puesto de origen, el administrador escribe su usuario y contraseña y pulsa **Activar mi cuenta de administrador**. Una vez activada, la cuenta se usa con **Iniciar sesión** en cualquier puesto. Las cuentas médicas nuevas se crean desde **Registrar médico** y se pueden editar desde **Configuración → Control de usuarios**.


Para conservar una cuenta médica creada en un solo puesto, abre Gineco en esa PC, escribe el usuario y contraseña anteriores y pulsa **Activar mi cuenta médica anterior**. El administrador autoriza la activación con su cuenta de Gineco. La cuenta conserva el usuario, la contraseña y los datos profesionales. Después se puede usar en cualquier puesto. Si el usuario ya existe con otra contraseña, la activación informa del conflicto y conserva ambas cuentas.



La interfaz de Windows comparte tipografía, colores y controles mediante `Estilo.cs`. Usa verde para guardar, azul petróleo para acciones principales y botones neutros para navegación, cancelación y exportación. Acompaña siempre el color con una etiqueta visible. Mantén el nombre de la paciente visible en el editor y los campos clínicos en el orden indicado por el formulario. Los signos vitales se introducen sin unidades y el PDF las añade al exportar.

Los perfiles **Paciente embarazada** y **Paciente no embarazada** se eligen en el editor con **Aplicar perfil**. El administrador define sus textos en **Configuración → Perfiles y aprendizaje**. Empiezan vacíos. Los campos de identificación se escriben para cada paciente. Aplicar o cambiar de perfil rellena los campos vacíos y sustituye los predeterminados anteriores que siguen intactos. Los textos ya editados se conservan. Cada historia guarda el perfil y la copia de los valores aplicados en ese momento.

Antes de imprimir o exportar, la revisión reúne los campos vacíos, los predeterminados intactos y las palabras corregidas. Selecciona un campo y pulsa **Ir al campo** para abrir esa parte del editor. La acción **Confirmar e imprimir** o **Continuar y exportar** permite generar el documento desde el mismo aviso.

El aprendizaje recoge localmente los textos clínicos editados de historias finalizadas con perfil. Cada historia cuenta una vez por campo y una corrección posterior actualiza su propuesta. En **Configuración → Perfiles y aprendizaje**, selecciona un campo para editar su texto en una ventana amplia o compara una propuesta con el texto actual antes de aplicarla. Revisa el texto y retira datos identificativos antes de guardarlo como predeterminado.

Gineco corrige automáticamente faltas claras de palabras en los campos narrativos del PDF. El corrector funciona localmente, conserva la puntuación y muestra las sustituciones antes de imprimir o exportar. Los campos de identificación, diagnósticos, medicación, alergias y signos vitales conservan sus valores. Las reglas autorizadas en versiones anteriores siguen disponibles para las historias guardadas. El léxico dominicano es [RLA-ES v2.6](https://github.com/sbosio/rla-es/releases/tag/v2.6) y se ejecuta con [WeCantSpell.Hunspell](https://github.com/aarondandy/WeCantSpell.Hunspell). Sus avisos de licencia están en `Recursos/Ortografia`.

En **Configuración → Sugerencias de medicamentos**, el administrador revisa textos de medicación de historias finalizadas y puede aprobarlos o retirarlos por perfil. Antes de aprobar, revisa que el diagnóstico y el texto se puedan reutilizar y que no incluyan datos de una paciente. El editor muestra los textos aprobados para el perfil aplicado y una coincidencia del diagnóstico completo, ignorando mayúsculas y diferencias de espacios. El médico revisa el texto y pulsa **Añadir sugerencia** para incorporarlo a su nota editable.

En **Datos de la paciente**, escribe una cédula o NSS completo y sal del campo o pulsa **Buscar afiliada**. Gineco completa los datos identificativos vacíos a partir de las historias que el usuario puede consultar. La edad y los datos de la atención actual se escriben para esa visita. Si hay identificadores incompatibles, se muestra un aviso. Si la paciente no trae cédula ni NSS, escribe al menos tres letras de su nombre y pulsa **Buscar afiliada**: Gineco muestra las pacientes que coinciden, con su cédula, NSS y última visita, para que elijas la correcta. Desde **Historias anteriores**, selecciona una visita y pulsa **Comparar con la historia actual** para ver las dos versiones en paralelo.

Al pulsar **Finalizar**, si quedan campos vacíos o valores predeterminados sin revisar, Gineco los muestra antes de cerrar la atención. Haz doble clic en uno para ir a él o pulsa **Finalizar de todos modos**. La fecha de atención no puede ser posterior a la hora actual, y si tiene más de 24 horas Gineco pide confirmarla.

La última respuesta explícita de alergias de la afiliada aparece con la fecha como referencia. El médico decide qué marcar en la atención actual. **Sí** abre el detalle y **No** lo oculta. Los signos vitales y la sección de pruebas, incluidos hallazgos y sonografías, se llenan en cada atención.

## Efectos de la interfaz

Las secciones del editor se funden al cambiar, el nombre de la paciente viaja de la bandeja al título de su historia, la lista de secciones se agranda bajo el puntero y la ventana se desenfoca al confirmar algo importante, dejando nítida a la paciente afectada. Los efectos no retrasan la escritura ni los clics. Para quitarlos, desactiva los **Efectos de animación** en la configuración de accesibilidad de Windows. Por escritorio remoto y en alto contraste se apagan solos.

## Datos obstétricos, alertas e indicaciones

En **Consulta y antecedentes**, el grupo **Antecedentes gineco-obstétricos** recoge la FUM (dd/mm/aaaa, o «NO RECUERDA»), las gestas, partos, cesáreas y abortos, y el grupo sanguíneo con su Rh. Con el perfil **Paciente embarazada**, Gineco calcula la edad gestacional por FUM y la fecha probable de parto (FUM + 280 días) y avisa si supera las 42 semanas. Sin ese perfil muestra solo los días de amenorrea. La FUM no puede ser posterior a la atención ni tener más de dos años, y partos, cesáreas y abortos juntos no pueden superar las gestas. El PDF imprime estos datos al final de los antecedentes.

En **Signos vitales** aparecen alertas clínicas orientativas: TA de 140/90 o más en embarazada, TA de 160/110 o más, hipotensión, índice de choque (FC/TAS) de 0.9 o más, fiebre con o sin taquicardia, SpO₂ menor de 95 % y FR mayor de 24. No bloquean el guardado y también se muestran en la revisión antes de finalizar.

En **Manejo de medicamentos**, el campo **Indicaciones al alta** recoge la medicación en casa, los cuidados y la cita de seguimiento. El administrador puede definir un texto predeterminado por perfil. En la bandeja, **Indicaciones** guarda y abre una hoja para la paciente con el diagnóstico, esas indicaciones y los signos de alarma de su perfil.

En **Configuración → Perfiles y aprendizaje**, **Analizar historias…** genera un informe anónimo (Markdown) de lo que se escribe en las historias del puesto: campos completados, datos obstétricos escritos en texto libre, alertas y textos frecuentes por campo, separados entre embarazadas y no embarazadas. No incluye nombres, cédulas, NSS, teléfonos ni direcciones, y un texto solo aparece si se escribió en historias de al menos tres pacientes distintas.

## Seguridad del puesto y respaldos

Tras 15 minutos sin ninguna interacción con Gineco, la aplicación cubre la pantalla y pide la contraseña del médico que tiene la sesión abierta. El desbloqueo funciona sin Internet. Después de cinco intentos fallidos solo queda **Cerrar sesión**, que guarda el borrador abierto y vuelve a la pantalla de acceso.

Si hay varias ventanas de Gineco abiertas en el mismo equipo, usar cualquiera de ellas cuenta como actividad para todas. Las actualizaciones no se instalan mientras haya otra ventana de Gineco abierta, porque el instalador las cierra todas.

Al abrirse, Gineco cifra la carpeta `%LOCALAPPDATA%\Gineco` con el cifrado de archivos de Windows (EFS), ligado a la cuenta de Windows del consultorio. La subcarpeta `Respaldos` queda fuera porque sus archivos ya van cifrados con su propia contraseña. Windows Home y algunas unidades no admiten EFS. En ese caso, la bandeja avisa al administrador para que active BitLocker en el disco. Si se restablece la contraseña de esa cuenta de Windows desde otra cuenta administradora, la carpeta cifrada deja de poder leerse. Por eso el respaldo automático es imprescindible.

En **Configuración → Copias de seguridad**, el administrador escribe dos veces una contraseña de al menos 12 caracteres y pulsa **Activar respaldo diario**. Después elige una carpeta, de preferencia en otra unidad o en la red. Gineco crea un respaldo cifrado al abrir el historial y una vez cada 24 horas, y conserva los 14 más recientes con el nombre `Gineco-auto-AAAAMMDD-HHMMSS.ginecorespaldo`. La contraseña queda protegida para esa cuenta de Windows. Para restaurar se usa **Restaurar respaldo** con la misma contraseña. Si el respaldo falla o tiene más de 48 horas, la bandeja muestra un aviso.

Los signos vitales muestran su unidad y el rango habitual junto al campo. Un valor fuera del rango habitual se marca, pero se puede guardar. Un valor fuera de los límites posibles, o una presión sistólica que no supera a la diastólica, impide guardar hasta corregirlo. Los valores de historias anteriores se conservan sin volver a validarse.

## Conectar Admisión y el consultorio

En Admisión se usa SIGEH y en el consultorio se usa Gineco. Instala los archivos de programa de la beta en cada puesto y conserva su carpeta de datos. En una instalación portable de SIGEH, los datos se guardan en `_internal/data` salvo que el puesto tenga configurada otra ruta.

1. En la PC de Admisión, extrae la carpeta privada `Vinculo-Gineco-admision` y abre **Vincular-Estacion.cmd** con la cuenta de Windows que usa SIGEH.
2. En la PC del consultorio, repite con `Vinculo-Gineco-consulta` y la cuenta de Windows que abre Gineco. Cada médico inicia sesión con su propio usuario de Gineco.
3. Cierra y vuelve a abrir las aplicaciones. En el consultorio debe aparecer **Admisión conectada**. Selecciona la impresora predeterminada de Windows y prueba una derivación de demostración.

Cuando Admisión confirma una visita de Ginecología, SIGEH guarda la derivación y deja el registro disponible para facturación. Si a Admisión le falta el vínculo o la conexión, la visita permanece en su cola local hasta que pueda enviarla. Si el consultorio está desconectado, recibe las visitas al reconectarse. Gineco consulta las novedades cada cinco segundos y muestra un aviso con sonido. El médico escribe el motivo en la historia.

El reenvío desde el historial de SIGEH conserva la atención de origen. Gineco reconoce su identificador y, para envíos antiguos con otro identificador, compara el número de visita, la fecha y hora y el nombre de admisión. Los reingresos se muestran como visitas separadas.

**Pendiente** (amarillo) indica que aún no se ha abierto la historia. **En atención** (azul) indica que ya se abrió. **Enviada a impresión** (verde) indica que Windows aceptó el trabajo en la cola de impresión. La historia se guarda en la PC del consultorio y se puede reimprimir a partir de los datos guardados. La integración está preparada para un consultorio receptor compartido. La recepción se confirma después de guardar la visita en esa estación.

### Preparar un vínculo como administrador

Desde una cuenta de Windows que ya tenga configurado ese rol, ejecuta `./supabase/Vincular-Estacion.ps1 -Funcion admision -ExportarA <carpeta-privada>`. Para el consultorio usa `-Funcion consulta`. Pasa cada carpeta completa solo al puesto correspondiente. El archivo de vínculo contiene la credencial de esa función. Para registrar una credencial nueva, usa `supabase/Registrar-Estacion.ps1` y ejecuta la sentencia de huella que devuelve en el SQL Editor del proyecto **Ginecología**.

## Actualizaciones de Gineco

Cierra la copia anterior de Gineco. Descarga y ejecuta una vez **HospitalContreras.Gineco-win-Setup.exe** con la cuenta de Windows que usa el consultorio. Abre **Gineco** desde el menú Inicio. Se conservan las cuentas y las historias de esa cuenta de Windows en `%LOCALAPPDATA%\Gineco` y el vínculo de Admisión existente. [Publicaciones en GitHub](https://github.com/jhoelproo/Gineco/releases)

Desde la beta 4, Gineco consulta el repositorio público sin token. Si usas una beta anterior, ejecuta el instalador de la beta 4 una vez para activar esa consulta.

Al abrir **Historias clínicas**, Gineco consulta GitHub y descarga las actualizaciones en segundo plano. Cuando aparezca **Actualización lista al reabrir**, podrás cerrar y abrir Gineco al terminar la atención para que se instale. También puedes usar **Actualizaciones** para buscar una versión o instalarla en el momento. Desde una beta anterior, usa **Actualización disponible → Instalar y reiniciar** una vez para pasar a la versión con descarga automática.

El botón **Actualizaciones** en la pantalla de inicio muestra la versión instalada y permite buscar una actualización antes de entrar.

### Publicar una versión nueva

Sube el número de versión en `escritorio/Gineco.csproj` y ejecuta `./escritorio/Empaquetar.ps1` con el SDK de .NET 10 y el runtime de .NET 9. Si están instalados en carpetas distintas, pasa sus ejecutables con `-Dotnet` y `-DotnetVelopack`. En la publicación de GitHub de esa versión, adjunta `HospitalContreras.Gineco-win-Setup.exe`, `releases.win.json` y todos los `.nupkg` referenciados por el manifiesto que generó Velopack. Publica el instalador y el manifiesto juntos en la misma etiqueta.

## Cambios en la beta 4

- El NSS admite los valores recibidos de Admisión, incluidos los de menos o más de nueve caracteres. El médico puede editarlo.
- Al finalizar, **Sí** en Alergias o Atenciones previas requiere su detalle. Seleccionar **Otros análisis** requiere escribir cuáles. El borrador admite campos incompletos.
- El PDF y el trabajo enviado a Windows usan papel carta (8,5 × 11 pulgadas).
- **Eliminar del listado** permite al administrador retirar la atención seleccionada. Se conserva la historia con el registro de quién la retiró.

### Sincronizar el listado entre consultorios

El administrador de Supabase aplica una vez [la migración del listado](../supabase/migrations/20261118100017_sincronizar_listado_gineco.sql) en el proyecto **Ginecología**, después de la migración de Admisión. Si todavía no está aplicada, Gineco indica **Admisión conectada · Solo listado local** y conserva los cambios por enviar.

En las estaciones vinculadas se comparten el nombre, la cédula, la visita y el estado de las admisiones que el médico abre o modifica. Las historias que se crean directamente en Gineco y el contenido clínico de cada historia se guardan en la PC de origen. **Eliminar del listado** es una acción del administrador sobre la visita seleccionada.

Para compartir los retiros de visitas de Admisión, aplica [la migración de retiros](../supabase/migrations/20261123163757_retiros_compartidos_gineco.sql) y actualiza los puestos de Gineco. En el puesto de consulta autorizado para publicar retiros, ejecuta `./supabase/Registrar-Estacion.ps1 -Funcion consulta_admin` y registra en Supabase la huella que devuelve. Los puestos de consulta pueden recibir el retiro con su vínculo actual. Cuando falta Internet o esa credencial administrativa, Gineco conserva la solicitud de publicación en el puesto que hizo el retiro. Los retiros de historias creadas manualmente corresponden al puesto donde se guardó esa historia.

### Revisar la bandeja

Gineco abre en **Pendientes**. Selecciona **En atención** para retomar un borrador, **Finalizadas** para ver historias listas para imprimir o **Enviadas a impresión** para revisar las que Windows aceptó en la cola. **Todas** abarca todos los estados. Los contadores muestran el total de cada grupo.

La búsqueda acepta nombre, cédula o NSS. La cédula y el NSS pueden incluir guiones o espacios. **Hoy** filtra por fecha del hospital y **Este turno** usa los cortes de las 8:00 a. m. y 8:00 p. m. El turno nocturno abarca el cambio de fecha.

El editor guarda una copia recuperable de los cambios cada tres segundos y al cerrar. La hora del último autoguardado aparece al pie. Al reabrir la misma historia con la misma cuenta se recupera el borrador correspondiente. **Descartar cambios** elimina esa copia después de confirmar.

En **Configuración → Copias de seguridad**, el administrador puede crear un respaldo cifrado de la base local y restaurarlo con la contraseña del archivo. Al restaurar, Gineco guarda primero la base actual en una copia cifrada dentro de `%LOCALAPPDATA%\Gineco\Respaldos`.

Los puestos vinculados consultan si una atención de Admisión está abierta en otro equipo. El aviso muestra el nombre del médico y la hora. Para una historia manual, el aviso funciona entre sesiones que abren la misma base local. La reserva se renueva mientras el editor está abierto y se libera al cerrar.

Si Windows informa de un fallo del trabajo de impresión, la bandeja muestra **Error de impresión** y habilita **Reintentar impresión**. **Impresión confirmada** indica que Windows informó el trabajo como impreso o completado. Cuando Windows retira el trabajo de la cola sin ese estado, permanece **Enviada a impresión**.

Haz clic derecho sobre una fila para abrir la historia, imprimirla o exportar el PDF según su estado. Para quitar una atención, elige **Eliminar del listado**, confirma y solicita la contraseña de una cuenta de administrador. La autorización se usa para ese retiro. La historia y su registro de auditoría se conservan.

Cuando la bandeja se actualiza, conserva la posición y la paciente elegida. Si esa paciente ya no está en la lista, no queda ninguna elegida y los botones se desactivan: Gineco nunca la sustituye por otra. Junto a los botones se explica por qué alguno no está disponible. Al guardar en el editor, una franja verde confirma el resultado y permite ir a la historia si quedó en otro filtro.

Si un dato impide guardar, el editor va a ese campo y muestra el motivo debajo. El aviso desaparece al corregirlo.

Si la búsqueda queda vacía con un filtro activo, pulsa **Buscar en todas**. En ventanas reducidas, el editor muestra un selector de secciones arriba del formulario. El estado junto al selector de perfil indica cuál se aplicó y si hay otro por aplicar. Desde la bandeja, **Cambiar médico** vuelve a solicitar la cuenta de acceso.

La última sincronización muestra la fecha y hora del hospital. Si se pierde la conexión, Gineco conserva en pantalla el listado disponible y esa hora. Cuando recibe un lote completo, muestra **Sincronizando listado…** hasta que termine de ponerse al día.
