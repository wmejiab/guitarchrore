# Guía de GuitarChords: cómo funciona

Actualizada el 28 de diciembre de 2026.

## Qué es GuitarChords

GuitarChords escucha una canción y escribe los acordes de guitarra que suenan y en qué momento. Acepta un archivo de audio (MP3, WAV y otros) o un link de YouTube.

Con lo que detecta prepara cuatro cosas para practicar:

- **Hoja de acordes:** los compases de la canción, 4 por línea, con el minuto de cada línea.
- **Letra con acordes:** cada acorde escrito sobre la palabra donde empieza.
- **Diagramas:** dónde poner los dedos para cada acorde, con una versión fácil cuando el acorde lleva cejilla.
- **PDF para imprimir:** todo lo anterior en una hoja para el atril, en español.

Detecta acordes mayores y menores. Es para uso personal: el audio descargado se borra al terminar y solo se guardan los acordes.

## Requisitos e instalación

Funciona en Windows y necesita tres programas instalados y accesibles desde la terminal (en el `PATH`):

| Programa | Para qué sirve | Cómo comprobarlo |
| --- | --- | --- |
| SDK de .NET 10 | Compilar y ejecutar el programa | `dotnet --version` |
| FFmpeg | Leer el audio (MP3, WAV y otros) | `ffmpeg -version` |
| yt-dlp | Descargar el audio y los subtítulos de YouTube | `yt-dlp --version` |

yt-dlp solo hace falta para links de YouTube. Conviene actualizarlo a menudo, porque YouTube cambia: `winget upgrade yt-dlp.yt-dlp`.

Para compilar todo y correr las pruebas, desde la carpeta del proyecto:

```powershell
dotnet build GuitarChords.sln
dotnet test GuitarChords.sln
```

La ventana avisa al abrirse si falta FFmpeg o yt-dlp.

### Ejecutable sin dependencias de .NET

Para usarlo en otro equipo sin instalar .NET:

```powershell
dotnet publish src/GuitarChords.WinForms -p:PublishProfile=win-x64
```

En `publish/win-x64/` quedan `GuitarChords.exe` (unos 48 MB) y dos scripts. El .exe ya lleva dentro .NET, Windows Forms y las librerías del programa. FFmpeg y yt-dlp no pueden ir dentro, porque son programas aparte; se instalan con los scripts, que usan winget:

| Script | Qué hace |
| --- | --- |
| `install-dependencies.ps1` | Instala FFmpeg y yt-dlp si faltan y comprueba que se encuentran |
| `update-dependencies.ps1` | Los actualiza y muestra sus versiones; úsalo cuando fallen los links de YouTube |

Se ejecutan con clic derecho, «Ejecutar con PowerShell». Necesitan winget e internet, y después hay que volver a abrir GuitarChords. También se pueden copiar `ffmpeg.exe` y `yt-dlp.exe` junto al .exe, pero eso obliga a cumplir sus licencias; el README lo explica.

## Uso con la ventana

La ventana es la forma más sencilla: se arrastra la canción y se pulsa «Analizar». Se abre con:

```powershell
dotnet run --project src/GuitarChords.WinForms
```

1. **Elegir la canción.** Arrastra a la ventana un archivo de audio desde el Explorador, o un video de YouTube desde el navegador (el link, la miniatura o la barra de direcciones). También puedes pegar el link o usar «Abrir archivo…».
2. **Elegir las opciones.**
    - «Letra con acordes»: buscar la letra y poner los acordes encima.
    - «Idioma de la letra»: solo si el video no dice en qué idioma canta.
    - «Archivo de letra…»: una letra propia en .lrc, .srt, .vtt o .txt.
    - «Analizar al soltar»: empieza solo al arrastrar.
3. **Analizar.** La barra muestra el avance y «Cancelar» lo detiene.
4. **Leer los resultados** en las pestañas:
    - «Letra y acordes»: la letra con cada acorde sobre su palabra.
    - «Hoja de acordes»: los compases.
    - «Diagramas»: las posiciones de los dedos, con o sin versiones fáciles.
    - «Detalle»: cada acorde detectado con su inicio, fin y confianza.
5. **Ajustar la cejuela.** Si una cejuela hace la canción más fácil, la lista «Cejuela (capo)» marca el traste «(recomendado)». Al elegir un traste se reescriben las hojas y los diagramas al momento.
6. **Guardar.** Los botones de abajo copian el texto o guardan la letra (.txt), el ChordPro (.cho), el análisis (.json) o el PDF para imprimir.

La línea de estado explica lo que pasó. Si la letra no tiene tiempos, lo dice en naranja y la pestaña de letra empieza con un AVISO.

## Uso desde la consola

La consola hace lo mismo que la ventana y además permite medir la precisión. Todos los comandos empiezan con `dotnet run --project src/GuitarChords.Cli --`; abajo se omite ese prefijo.

| Comando | Qué hace |
| --- | --- |
| `cancion.mp3` o `"https://youtu.be/ID"` | Analiza y muestra la hoja de acordes |
| `… --lyrics` | Añade la letra con acordes (de YouTube, o de un archivo si se indica: `--lyrics letra.lrc`) |
| `sheet analisis.json` | Rehace la hoja desde un análisis guardado, sin volver a escuchar |
| `lyrics analisis.json letra.lrc` | Rehace la letra con acordes desde un análisis guardado |
| `compare analisis.json referencia.txt` | Compara con unos acordes correctos y da la precisión |
| `evaluate carpeta/ --log precision.csv` | Mide la precisión de todas las canciones de una carpeta |

Opciones principales:

| Opción | Qué hace |
| --- | --- |
| `--json a.json` | Guarda el análisis para reusarlo con `sheet` y `lyrics` |
| `--sheet a.txt` | Guarda la hoja de acordes |
| `--lyrics-out a.txt` / `--chordpro a.cho` | Guarda la letra con acordes en texto o en ChordPro |
| `--lyrics-lang es` | Idioma de los subtítulos de YouTube |
| `--capo 3` o `--capo auto` | Escribe las posiciones para tocar con cejuela en ese traste, o en el recomendado |
| `--pdf a.pdf` y `--paper a4` | Guarda el PDF para imprimir (carta por defecto) |
| `--no-diagrams` | No imprime los diagramas en la consola |
| `--segments` | Muestra los acordes detectados en bruto en vez de la hoja |

Ejemplo completo, de un video a un PDF con cejuela recomendada:

```powershell
dotnet run --project src/GuitarChords.Cli -- "https://youtu.be/ID" --lyrics --capo auto --json cancion.json --pdf cancion.pdf
```

## De dónde sale la letra

Para poner un acorde sobre una palabra hay que saber en qué segundo se canta cada línea. Por eso el programa prefiere las letras que traen tiempos y avisa cuando no los tiene.

Con un link de YouTube y sin archivo de letra, busca en este orden:

1. **Subtítulos escritos por personas** en el idioma de la canción. Traen tiempos exactos.
2. **Letra escrita en la descripción del video.** La descripción no trae tiempos, así que el programa los toma de los subtítulos automáticos: busca las palabras de cada línea entre las que reconoció YouTube. Las líneas que no encuentra toman un tiempo estimado entre sus vecinas, y la nota dice cuántas fueron.
3. **Subtítulos automáticos** solos, como último recurso: tienen tiempos pero suelen tener palabras mal reconocidas.

Cuando la letra de la descripción no coincide con lo que se oye (menos del 30 % de sus palabras aparecen en los subtítulos automáticos), o el video no tiene subtítulos automáticos, la letra queda **sin tiempos**. Lo mismo pasa con un archivo .txt sin marcas de tiempo.

Una letra sin tiempos se muestra igual, pero sin acordes encima. Después de ella vienen los acordes de la canción en orden, por compases, y un aviso explica por qué. Así el usuario siempre sabe lo que ocurrió.

Con tiempos, cada acorde se escribe sobre la palabra que se canta cuando el acorde empieza. Los acordes de las partes sin voz salen en filas propias: Intro, Instrumental y Final.

## Cómo detecta los acordes

El motor compara, fracción a fracción de segundo, las notas que suenan con las notas de cada acorde, y elige la sucesión de acordes más probable. No usa inteligencia artificial entrenada: son reglas de procesamiento de audio. El proceso tiene ocho pasos:

1. **Leer el audio.** FFmpeg lo convierte a una sola pista (mono) a 22 050 muestras por segundo.
2. **Ver qué frecuencias suenan.** El audio se corta en ventanas de unos 0,37 s, que avanzan de 0,09 s en 0,09 s, y en cada una se buscan los picos de frecuencia entre 60 y 2000 Hz.
3. **Corregir la afinación.** Si la grabación no está afinada en La = 440 Hz, se mide cuánto se desvía y se compensa.
4. **Sumar por nota.** Los picos se agrupan en las 12 notas (Do, Do#, Re…), sin importar la octava. Ese perfil de 12 valores se llama *croma*. Los momentos casi en silencio cuentan como «sin acorde».
5. **Comparar con los acordes.** El croma de cada momento se compara con 24 modelos (12 mayores y 12 menores) y con uno de «sin acorde». Los acordes de la tonalidad de la canción reciben una pequeña ventaja.
6. **Elegir la sucesión más probable.** Un algoritmo (Viterbi) evita que el acorde cambie a cada instante: solo cambia si el nuevo encaja claramente mejor.
7. **Medir el pulso.** Se calcula el tempo y dónde cae cada tiempo, y los cambios de acorde muy cercanos a un tiempo se mueven sobre él.
8. **Ordenar y nombrar.** Se unen los tramos iguales seguidos, se estima la tonalidad y los acordes se nombran con sostenidos o bemoles según ella.

Después, la hoja de acordes da a cada tiempo el acorde que más lo cubre, ignora los de muy poca confianza y absorbe los que duran menos de 2 tiempos. Eso mejora la lectura, no la precisión.

## Hojas, diagramas, cejuela y PDF

### Hoja de acordes

Muestra 4 compases por línea con el minuto al inicio. Un punto «.» significa que sigue el acorde anterior y «N.C.» que no hay acorde:

```
[0:00]  | C#m       | B         | E         | A . B .   |
```

### Diagramas

Cada diagrama dibuja el mástil visto de frente: las cuerdas en vertical y los trastes en horizontal. Los números son los dedos (1 índice, 2 medio, 3 anular, 4 meñique), «○» es cuerda al aire, «×» es cuerda que no se toca y la barra es la cejilla. A los acordes con cejilla se les añade una versión fácil de 4 cuerdas, marcada «fácil».

### Cejuela (capo)

Una cejuela en un traste permite tocar con posiciones abiertas una canción que, sin ella, pide muchas cejillas. El programa prueba los trastes 0 a 7 y calcula lo difícil que sería cada uno:

- acorde abierto: 1 punto;
- acorde con cejilla que tiene versión fácil: 2,5 puntos;
- otro acorde con cejilla: 4 puntos.

Cada acorde cuenta según el tiempo que suena. Solo recomienda un traste si baja la dificultad al menos 0,5 puntos y tiene menos cejillas. Por ejemplo, una canción en Ab (La bemol) con Bbm y Db se toca con la cejuela en el traste 1 usando G, Am y C.

Con una cejuela elegida, los acordes y diagramas muestran lo que se toca, y debajo de cada uno dice cómo suena («suena Bm»).

### Formatos que se pueden guardar

| Formato | Para qué sirve |
| --- | --- |
| Texto (.txt) | Leer o imprimir tal cual, con letra monoespaciada |
| ChordPro (.cho) | Abrir en aplicaciones de cancioneros que leen ese formato |
| Análisis (.json) | Rehacer las hojas sin volver a analizar |
| PDF | Imprimir la hoja de práctica |

### PDF para imprimir

El PDF está en español y pensado para el atril. Lleva el nombre, la tonalidad, el tempo y la cejuela; luego los diagramas de todos los acordes; luego la letra grande con los acordes en azul y negrita sobre cada palabra. Un tiempo pequeño a la izquierda de cada línea ayuda a ubicarse en la grabación, y una estrofa no se parte entre dos páginas si cabe en una. Sin letra, el PDF muestra los compases. Sale en tamaño carta o A4.

## Precisión y limitaciones

El programa acierta el acorde en el 60 % del tiempo en grabaciones limpias de guitarra sola que no usó para ajustarse. Hay que comprobar los acordes de oído antes de aprenderlos.

| Prueba (GuitarSet, guitarra sola) | Acierto |
| --- | --- |
| Guitarristas usados para ajustar el motor | 78,6 % |
| Guitarristas nunca usados para ajustarlo | 60,3 % |

El acierto es la fracción del tiempo en que el acorde detectado coincide con el correcto, contando solo mayor o menor. La cifra honesta es la segunda: mide canciones que el motor nunca "vio". Las canciones completas, con batería y voz, no se han medido; lo esperable es que el acierto sea menor. El historial de mediciones está en [accuracy-log.md](accuracy-log.md).

Limitaciones conocidas:

- Solo detecta acordes mayores y menores: un G7 sale como G y un Am7 como Am; los acordes disminuidos, aumentados y suspendidos no se reconocen.
- Los bajos, la voz y la batería confunden al motor.
- Los subtítulos automáticos de YouTube pueden tener palabras mal reconocidas, y eso mueve algunos acordes de palabra.
- Si YouTube cambia, la descarga puede fallar hasta que se actualice yt-dlp.
- El PDF solo se genera en Windows, porque usa sus fuentes.

Para medir el acierto con canciones propias: guarda junto al audio un archivo .txt con el mismo nombre y una línea por acorde (`inicio fin acorde`, en segundos, por ejemplo `0.00 2.35 G`), y ejecuta `evaluate carpeta/ --log precision.csv`.

## Estructura del proyecto

El código es una solución de .NET 10 (`GuitarChords.sln`) con cinco proyectos. La ventana y la consola son dos puertas al mismo motor: lo que funciona en una funciona en la otra.

```mermaid
flowchart TB
    Ventana["<b>Ventana</b> · GuitarChords.WinForms<br/>Arrastrar, analizar, pestañas y cejuela<br/>Botones para copiar, guardar y PDF"]
    Consola["<b>Consola</b> · GuitarChords.Cli<br/>Comandos, opciones, compare y evaluate<br/>Lee y escribe el análisis .json"]
    Motor["<b>Motor</b> · GuitarChords.Audio<br/>Lee el audio y los videos de YouTube<br/>Croma, modelos de acordes y Viterbi<br/>Tempo, pulsos y tonalidad"]
    Pdf["<b>PDF</b> · GuitarChords.Pdf<br/>Hoja de práctica con PDFsharp 6.2.4<br/>Textos y avisos en español<br/>Carta o A4, solo en Windows"]
    Base["<b>Base</b> · GuitarChords.Core<br/>Acordes, tonalidad, hoja de acordes y letra con acordes<br/>Letra de la descripción, cejuela, diagramas y medición"]
    Externos["<b>Programas externos</b><br/>FFmpeg: decodifica el audio<br/>yt-dlp: baja de YouTube"]

    Ventana -- usa su .json --> Consola
    Ventana --> Motor
    Ventana --> Pdf
    Consola --> Motor
    Consola --> Pdf
    Motor --> Base
    Motor -.-> Externos
    Pdf --> Base
```

Las flechas indican qué proyecto usa a cuál. La ventana reutiliza el formato .json de la consola, así que un análisis guardado en una se abre en la otra.

| Prueba | Qué cubre |
| --- | --- |
| `GuitarChords.Core.Tests` | Hoja de acordes, letras, letra de la descripción, cejuela, diagramas |
| `GuitarChords.Audio.Tests` | Motor con audio sintético, YouTube y subtítulos |
| `GuitarChords.Pdf.Tests` | PDF: tamaños de papel, páginas, casos sin letra o sin tiempos |
| `GuitarChords.WinForms.Tests` | Arrastrar y soltar en la ventana |

Son 328 pruebas y todas pasan (28 de diciembre de 2026). El plan completo por fases está en [PLAN-GuitarChords.md](../PLAN-GuitarChords.md) y los detalles técnicos en [README.md](../README.md).

## Uso personal y derechos de autor

GuitarChords es para practicar en casa, no para distribuir música ni letras.

- El audio y los subtítulos descargados se guardan en una carpeta temporal y se borran al terminar; solo quedan los acordes.
- Las letras tienen derechos de autor: las hojas y PDFs que las incluyen son para uso propio.
- El audio nunca se sube al repositorio, tampoco las canciones usadas para medir la precisión. La carpeta `output/` está excluida de git.
- La librería del PDF, PDFsharp, está fijada en la versión 6.2.4, la última con licencia MIT; las versiones 6.5.0 y posteriores son AGPL-3.0.
