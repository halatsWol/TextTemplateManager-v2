### Novedades de esta versión

#### Corregido

- **Archivos de sincronización protegidos contra escritura:** si no tienes permiso para modificar un archivo sincronizado, **Guardar** aparece ahora atenuado en **Configuración ▸ Sincronización** y la carpeta es de solo lectura. Tu ajuste vuelve en cuanto puedas modificar el archivo. Un archivo que solo puedes leer ya no se reemplaza.
- **Guardado:** un archivo abierto en otro programa ya no hace que la aplicación se cierre. Lo vuelve a intentar y, si sigue sin poder guardar, conserva tus cambios, te avisa y los guarda en cuanto el archivo quede libre.
- **Salir:** la aplicación también se cierra cuando el editor ha dejado de responder, y ya no se detiene en plena instalación de un idioma de traducción.
- **Cuadros de diálogo:** botones más cortos, con el texto completo a la vista, y redacción corregida en varios idiomas.

#### Seguridad

- **Vista previa de Quick Paste:** ya no ejecuta scripts de una plantilla ni carga nada de Internet. Los enlaces se abren en el navegador.
- **Archivos de otras personas:** al abrir un archivo `.ttmdata`, la aplicación pregunta antes de vincularlo. Al restaurar una copia de seguridad, las carpetas sincronizadas se escriben solo en archivos `.ttmdata`, y la aplicación pregunta antes de conectarse a un servidor que aún no está en tu configuración de sincronización.
- **Idiomas de traducción:** los idiomas importados y descargados solo pueden escribir en su propia carpeta.
