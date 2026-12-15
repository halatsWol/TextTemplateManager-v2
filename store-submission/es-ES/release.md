### Novedades de esta versión

#### Nuevo

- **Perfiles de pegado:** cada modo de pegado es ahora un perfil de pegado, y puede haber más que los integrados. **Configuración ▸ Perfiles de pegado** los muestra, y las plantillas y Quick Paste eligen un perfil igual que un modo de pegado. Los perfiles oficiales para editores concretos vienen con la aplicación o del sitio web; la comprobación diaria de perfiles nuevos y sus actualizaciones está desactivada hasta que la actives allí.
- **HTML/Atlassian:** HTML/Jira ahora se llama HTML/Atlassian, el perfil oficial para los editores de Atlassian como Jira Cloud. Las plantillas con HTML/Jira lo conservan.
- **HTML/Xurrent:** un nuevo perfil oficial para el editor de Xurrent, para descargar en **Configuración ▸ Perfiles de pegado**: las líneas en blanco se mantienen y los paneles pasan a ser tablas con su símbolo.
- **Tus propios perfiles:** importa un archivo `.ttmprofile` de un compañero, o simplemente ábrelo; exporta cualquier perfil para pasarlo a otros, o **duplica** uno oficial para cambiarlo. **Exportar perfil inicial** te da un punto de partida para Texto sin formato, Markdown, HTML, RTF o un perfil compuesto de varios formatos. La página de perfiles de pegado del sitio web explica cómo hacerlo y cómo pedir un perfil para un editor al que aún no se ajusta ninguno.
- **Formato de texto de Automático:** **Configuración ▸ General ▸ Automático: formato de texto** elige si Automático pone texto sin formato o Markdown junto a HTML y RTF.
- **Perfiles que faltan:** una plantilla cuyo perfil no está instalado en este PC, por ejemplo de un archivo sincronizado, se pega con su perfil de reserva (Texto sin formato, Markdown, RTF o HTML) y muestra un distintivo. Las versiones anteriores de TextTemplateManager la pegan en su antiguo modo de pegado.
- **Extensión del navegador:** TTM-Connect 1.3 muestra los perfiles de pegado y pega con ellos. Las versiones anteriores de la extensión siguen funcionando con los modos de pegado.
- **Aplicación predeterminada:** **Configuración ▸ Integraciones ▸ Establecer como predeterminada…** abre las aplicaciones predeterminadas de Windows en TextTemplateManager, para volver a elegirla para los archivos `.ttmdata` y `.ttmprofile`.

#### Mejorado

- **Editor:** los menús Formato, Panel y alineación marcan dónde está el cursor, y el botón Formato ahora muestra H₁.
- **Windows App SDK 2.7:** TextTemplateManager ahora funciona con el Windows App SDK más reciente.

#### Corregido

- **Listas Markdown:** los párrafos posteriores de un elemento de lista ya no se juntan con el primero, y los subelementos bajo pasos numerados se alinean con el texto del paso.
- **Listas RTF:** el texto de un elemento está ahora en la línea de su viñeta en lugar de debajo, por ejemplo en Word y Outlook.
