# GuitarChords: plan de implementación

Aplicación en C# que analiza el audio de una canción (video de YouTube o archivo) y muestra sus acordes de guitarra sincronizados con la reproducción.

**Estado:** fase 1 implementada (2026-12-22), pendiente de aprobación. Falta medir con canciones reales (requiere FFmpeg y las canciones de la sección 7).

## 1. Instrucciones para Claude

- Responde en español. Código, nombres y commits en inglés.
- Trabaja **una fase a la vez**. Al terminar, ejecuta las pruebas, muestra los resultados y espera aprobación antes de seguir.
- No agregues funciones de fases posteriores. La descarga de YouTube con yt-dlp existe solo en la consola (ver sección 3). La letra con acordes (subtítulos de YouTube o archivo `.lrc`/`.srt`/`.vtt`) se agregó a pedido del usuario el 2026-12-28, solo en la consola y para uso personal; los subtítulos se borran junto con el audio. Una ventana WinForms simple (`src/GuitarChords.WinForms`, solo Windows, sin paquetes) se agregó a pedido del usuario el 2026-12-28; no reemplaza la web de la fase 2.
- Verifica versión, mantenimiento y licencia de cada paquete antes de instalarlo.
- Reporta la precisión medida, aunque sea baja. No ajustes las pruebas para que pasen.

## 2. Alcance

**MVP (fases 1 a 3):**
- Pegar un enlace de YouTube y capturar el audio de la pestaña, o subir un MP3/WAV.
- Detectar acordes mayores y menores con sus tiempos.
- Ver el video con el acorde actual resaltado y su diagrama.
- Transponer, sugerir cejilla y ofrecer acordes fáciles.

**Fuera del MVP:** séptimas y otros acordes complejos, letras, cuentas de usuario, app móvil nativa.

## 3. Decisiones

| Tema | Decisión | Motivo |
|---|---|---|
| Uso | Personal y local (**supuesto, por confirmar**) | Si será público o comercial, revisar antes derechos, términos y licencias |
| Audio de YouTube | Captura de pestaña con `getDisplayMedia` | No descarga el archivo ni depende de extractores |
| Alternativa | Subir archivo | Funciona siempre, sin depender de YouTube |
| `yt-dlp` | **Cambio (2026-12-22): usar en la consola, a pedido del usuario.** Solo uso personal; el audio se borra siempre | Los términos de YouTube prohíben descargar sin autorización y la herramienta se rompe cuando YouTube cambia: mantener yt-dlp actualizado. `YoutubeExplode` sigue descartado |
| Reconocimiento inicial | Plantillas + Viterbi | 100 % C#, sin modelo externo |
| Reconocimiento posterior | Modelo ONNX | Mayor precisión; requiere revisar la licencia |
| Conservación | Guardar acordes, borrar audio | Privacidad, espacio y derechos |

## 4. Tecnología

- .NET 10 (LTS)
- Blazor Web App con interactividad de servidor, más JS interop
- ASP.NET Core con `BackgroundService` y una cola `Channel<T>`
- FFmpeg como proceso externo para decodificar (debe estar instalado)
- NWaves para FFT y procesamiento de señal
- SQLite con EF Core
- xUnit
- Microsoft.ML.OnnxRuntime (solo fase 4)

## 5. Arquitectura

```
Enlace  → captura en navegador ─┐
                                ├→ IAudioSource → IChordRecognizer → SQLite
Archivo → subida ───────────────┘                                      ↓
                                 Reproductor + acordes sincronizados + diagramas
```

```
GuitarChords.sln
├── src/
│   ├── GuitarChords.Core    // dominio puro, sin dependencias externas
│   ├── GuitarChords.Audio   // decodificación, cromagrama, tempo, reconocedores
│   ├── GuitarChords.Cli     // consola de la fase 1
│   └── GuitarChords.Web     // Blazor, endpoints, cola, EF Core
└── tests/
    ├── GuitarChords.Core.Tests
    └── GuitarChords.Audio.Tests
```

Contratos orientativos:

```csharp
public enum ChordQuality { None, Major, Minor }

// Root: 0 = C ... 11 = B; null cuando no hay acorde
public readonly record struct Chord(int? Root, ChordQuality Quality);

public sealed record ChordSegment(
    TimeSpan Start, TimeSpan End, Chord Chord, double Confidence);

public sealed record AudioBuffer(float[] Samples, int SampleRate);

public sealed record SongAnalysis(
    IReadOnlyList<ChordSegment> Segments, double? Bpm, string? Key,
    double TuningOffsetCents);

public interface IAudioSource
{
    Task<AudioBuffer> LoadAsync(CancellationToken ct);
}

public interface IChordRecognizer
{
    Task<SongAnalysis> AnalyzeAsync(
        AudioBuffer audio, IProgress<double>? progress, CancellationToken ct);
}
```

## 6. Fases

### Fase 1: motor en consola

Uso esperado:

```bash
dotnet run --project src/GuitarChords.Cli -- cancion.mp3 --json salida.json
```

Tareas:
1. Crear la solución, los proyectos y las pruebas.
2. Decodificar con FFmpeg a mono, 22 050 Hz, float.
3. Calcular el espectro. Valores iniciales: ventana Hann de 8192 muestras y salto de 2048 (unos 93 ms).
4. Estimar el desvío de afinación respecto a A = 440 Hz y corregirlo.
5. Calcular el cromagrama de 12 notas y normalizarlo.
6. Comparar con 24 plantillas (12 mayores y 12 menores) más "sin acorde".
7. Suavizar con Viterbi, favoreciendo que el acorde se mantenga.
8. Detectar tempo y pulsos, y alinear los cambios con ellos.
9. Unir tramos iguales, estimar la tonalidad y escribir los nombres con sostenidos o bemoles según esta.
10. Agregar un comando que compare el resultado con una referencia.

Lista cuando:
- Reconoce los 24 acordes con audio sintético generado en las pruebas.
- Reconoce una progresión sintética G–D–Em–C con cambios a menos de 250 ms de lo esperado.
- Sigue acertando con el audio desafinado 30 cents.
- El silencio produce "sin acorde".
- Informa la precisión sobre canciones reales (sección 7).

### Fase 2: web y YouTube

**2.0 Prueba técnica, antes de construir la interfaz.** Página mínima que incruste un video, capture el audio de la pestaña y lo pase al motor. Si no funciona bien, detenerse, informar y continuar solo con archivos.

Detalles de la captura:
- Requiere HTTPS o `localhost`, y un clic del usuario.
- El usuario debe elegir la pestaña actual y activar "compartir audio". Validar que llegó una pista de audio.
- Pedir `echoCancellation`, `noiseSuppression` y `autoGainControl` desactivados.
- Grabar con `MediaRecorder` y enviar el resultado a un endpoint HTTP, no por SignalR.
- Registrar la relación entre tiempo de grabación y `getCurrentTime()`. Pausas, saltos y anuncios desfasan los acordes: detectarlos y pedir repetir si hace falta.
- Orientado a Chrome y Edge de escritorio. En otros navegadores, ofrecer la subida.

Tareas:
1. Pantalla de inicio: enlace o archivo.
2. Extraer y validar el `VideoId` de los distintos formatos de enlace.
3. Cola de análisis con progreso y cancelación.
4. Guardar resultados por `VideoId`, o por hash si es archivo.
5. Reproductor: IFrame API para YouTube, `<audio>` para archivos.
6. Línea de tiempo con acorde actual y siguiente. Hacer la sincronización en JavaScript, sin una llamada al servidor por cada actualización.
7. Permitir ajustar manualmente el desfase entre audio y acordes.
8. Borrar el audio temporal siempre, también si hay error.
9. Mensajes claros para videos privados, no incrustables, con restricción de edad o en vivo.

Lista cuando:
- Un enlace nuevo se captura, se analiza y muestra acordes sincronizados.
- Un enlace ya analizado abre sin repetir la captura.
- Saltar en el video actualiza el acorde.
- Subir un archivo funciona de principio a fin.
- No quedan audios temporales.

### Fase 3: guitarra

1. Biblioteca de posiciones en afinación estándar (EADGBE): abiertas y con cejilla.
2. Diagramas SVG como componente Blazor: trastes, dedos, cuerdas al aire y silenciadas.
3. Transposición de -11 a +11 semitonos.
4. Sugerencia de cejilla (trastes 0 a 7) que maximice los acordes abiertos, ponderados por duración.
5. Modo fácil y elección entre varias posiciones.
6. Vista cómoda para tocar: diagramas grandes y pantalla adaptable.

Lista cuando:
- Los 24 acordes tienen al menos una posición.
- Una prueba comprueba que las notas de cada posición pertenecen al acorde.
- Con cejilla, la forma mostrada más el traste produce el acorde original.

### Fase 4: precisión

1. Investigar modelos de reconocimiento de acordes y comparar precisión, licencia del código **y de los pesos**, y facilidad de exportar a ONNX. Presentar opciones antes de elegir.
2. Implementar `OnnxChordRecognizer` y verificar que su preprocesamiento coincide con el del modelo original.
3. Agregar 7, maj7, m7 y sus4, con sus posiciones.

Lista cuando supera al motor de la fase 1 en el mismo conjunto de canciones.

### Fase 5: extras

- Corrección manual de acordes, sin perder el resultado original.
- Exportación a PDF y ChordPro.
- Historial y búsqueda de canciones.

## 7. Medición de precisión

- Reunir de 10 a 20 canciones con acordes conocidos, de varios estilos. **Las aporta el usuario.** Mientras tanto, usar audio sintético.
- No subir los audios al repositorio.
- Formato de referencia, una línea por tramo: `inicio fin acorde` (segundos), por ejemplo `0.00 2.35 G`.
- Métrica: porcentaje del tiempo con el acorde correcto. En fases 1 a 3, reducir la referencia a mayor/menor.
- Registrar el resultado de cada versión para comparar.

## 8. Riesgos

| Riesgo | Respuesta |
|---|---|
| Batería, distorsión o mezclas densas confunden al motor | Medir, pasar a ONNX, permitir corrección manual |
| La captura falla o se desfasa | Prueba técnica 2.0, ajuste manual, subida de archivo |
| La captura tarda lo que dura la canción | Guardar resultados e informar del tiempo restante |
| Términos de YouTube | Uso personal; revisión legal antes de publicar |
| Licencia del modelo impide uso comercial | Revisarla antes de integrarlo |

## 9. Pendiente de confirmar

1. ¿Uso personal o también de otras personas? Se asume personal. No bloquea la fase 1.
2. ¿Qué canciones se usarán para medir la precisión?

## 10. Mensaje inicial

> Lee `PLAN-GuitarChords.md` completo. Comprueba que tengo instalados el SDK de .NET 10 y FFmpeg. Después implementa solo la fase 1, ejecuta las pruebas y muéstrame los resultados antes de continuar.
