using System.Text.RegularExpressions;
using GuitarChords.Core;

namespace GuitarChords.Pdf;

/// <summary>Spanish wording for key names and for the library's notes (shared by the PDF and the Windows app).</summary>
public static class SpanishText
{
    /// <summary>"G major" → "G mayor"; a known note → its Spanish wording; anything else unchanged.</summary>
    public static string Translate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "desconocida";
        if (MusicalKey.TryParse(text, out var key))
            return $"{NoteNames.Name(key.Tonic, key.PrefersFlats)} {(key.Mode == KeyMode.Major ? "mayor" : "menor")}";

        string languages = text.Contains("Subtitles exist in: ")
            ? text[(text.IndexOf("Subtitles exist in: ", StringComparison.Ordinal) + 20)..].Split('.')[0]
            : "";
        string extra = languages.Length > 0 ? $" Hay subtítulos en: {languages}. Elige el idioma en «Idioma de la letra»." : "";

        if (text.StartsWith("This video has no subtitles")) return "este video no tiene subtítulos.";
        if (text.StartsWith("The video does not say")) return "el video no indica en qué idioma se canta." + extra;
        if (text.StartsWith("No captions in '")) return "no hay subtítulos en el idioma elegido." + extra;
        if (text.StartsWith("No captions in the language")) return "no hay subtítulos en el idioma de la canción (solo traducciones)." + extra;
        if (text.StartsWith("The captions contain no lyrics")) return "los subtítulos no tienen letra (solo marcas como [Música]).";
        if (text.StartsWith("The captions could not be downloaded")) return "no se pudieron descargar los subtítulos.";

        // Notes about lyrics without times or partly timed.
        if (text.StartsWith("The lyrics come from the video description"))
        {
            string why = text.Contains("do not match")
                ? "no coincide con lo que se oye en los subtítulos automáticos (quizá es otra versión u otro idioma)"
                : text.Contains("could not be downloaded")
                    ? "no se pudieron descargar los subtítulos automáticos que le darían los tiempos"
                    : "el video no tiene subtítulos automáticos que le den los tiempos";
            return "la letra viene de la descripción del video, que no dice en qué momento se canta cada línea, y " + why +
                   ". Por eso los acordes no se pudieron poner sobre la letra: aparecen después de la letra, en orden.";
        }
        if (text.StartsWith("The lyrics file has no times"))
            return "el archivo de letra no tiene tiempos, así que los acordes no se pudieron poner sobre la letra: " +
                   "aparecen después de la letra, en orden.";
        if (text.StartsWith("The lyrics have no times"))
            return "la letra no tiene tiempos, así que los acordes no se pudieron poner sobre la letra.";
        if (text.Contains("lines were not recognized in the automatic captions") &&
            Regex.Match(text, @"^(\d+) of (\d+)") is { Success: true } m)
            return $"{m.Groups[1].Value} de {m.Groups[2].Value} líneas de la letra de la descripción no se reconocieron en los " +
                   "subtítulos automáticos; la posición de sus acordes es aproximada.";
        return text;
    }

    /// <summary>The same text with its first letter in upper case (for sentences that start a paragraph).</summary>
    public static string Capitalize(string text) =>
        text.Length == 0 ? text : char.ToUpper(text[0], System.Globalization.CultureInfo.CurrentCulture) + text[1..];

    /// <summary>Section labels of the lyrics sheet.</summary>
    public static string Label(string label) => label switch
    {
        "Intro" => "Intro",
        "Instrumental" => "Instrumental",
        "Outro" => "Final",
        _ => label,
    };
}
