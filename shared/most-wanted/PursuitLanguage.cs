using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;

internal static class UiText
{
    internal static readonly string[] Codes = { "tr", "en", "es" };
    internal static readonly string[] Names = { "Türkçe", "English", "Español" };
    private static readonly Lazy<Dictionary<string, string[]>> Catalog = new Lazy<Dictionary<string, string[]>>(ReadCatalog);
    internal static CultureInfo Culture
    {
        get
        {
            string language = PursuitSettings.Language;
            return CultureInfo.GetCultureInfo(language == "en" ? "en-US" : language == "es" ? "es-ES" : "tr-TR");
        }
    }

    internal static void ApplyCulture()
    {
        Thread.CurrentThread.CurrentCulture = Culture;
        Thread.CurrentThread.CurrentUICulture = Culture;
    }

    internal static string Get(string source)
    {
        int index = Array.IndexOf(Codes, PursuitSettings.Language);
        string[] values;
        return index > 0 && source != null && Catalog.Value.TryGetValue(source, out values) ?
            values[index - 1] : source;
    }

    private static Dictionary<string, string[]> ReadCatalog()
    {
        var entries = new Dictionary<string, string[]>(StringComparer.Ordinal);
        using (var stream = typeof(UiText).Assembly.GetManifestResourceStream("pursuit-languages.txt"))
        {
            if (stream == null) return entries;
            using (var reader = new StreamReader(stream))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var fields = line.Split('|');
                    if (fields.Length != 3) continue;
                    entries[Unescape(fields[0])] = new[] { Unescape(fields[1]), Unescape(fields[2]) };
                }
            }
        }
        return entries;
    }

    private static string Unescape(string value)
    {
        return value.Replace("\\r", "\r").Replace("\\n", "\n").Replace("\\\"", "\"");
    }
}
