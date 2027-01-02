using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OpenCAD2D
{
    /// <summary>
    /// One of the ten languages the app's window can be shown in: its tag, its name in itself, and which form of a sentence
    /// a count takes (CLDR's cardinal rules for whole numbers). English is the source and what everything falls back to.
    /// </summary>
    internal sealed class CadLanguage
    {
        private readonly Func<long, string> _plural;

        private CadLanguage(string tag, string name, Func<long, string> plural)
        {
            Tag = tag;
            Name = name;
            _plural = plural;
        }

        /// <summary>The tag, as the settings keep it and the file of its words is named: <c>en</c>, <c>zh-CN</c>.</summary>
        public string Tag { get; }

        /// <summary>The name of the language in itself: <c>Deutsch</c>.</summary>
        public string Name { get; }

        /// <summary>The ten, in the order they are listed.</summary>
        public static IReadOnlyList<CadLanguage> All { get; } =
            new[]
            {
                new CadLanguage("en", "English", OneOrOther),
                new CadLanguage("zh-CN", "简体中文", Other),
                new CadLanguage("es", "Español", n => n == 1 ? "one" : Millions(n)),
                new CadLanguage("pt-BR", "Português (Brasil)", n => n == 0 || n == 1 ? "one" : Millions(n)), // not translated: a language's name in its own words
                new CadLanguage("fr", "Français", n => n == 0 || n == 1 ? "one" : Millions(n)),
                new CadLanguage("de", "Deutsch", OneOrOther),
                new CadLanguage("ja", "日本語", Other),
                new CadLanguage("ko", "한국어", Other),
                new CadLanguage("ru", "Русский", Russian),
                new CadLanguage("vi", "Tiếng Việt", Other), // not translated: a language's name in its own words
            };

        /// <summary>English, the source.</summary>
        public static CadLanguage English => All[0];

        /// <summary>Gets the language of a tag, whatever its case, or null where it is none of the ten.</summary>
        public static CadLanguage Find(string tag) =>
            All.FirstOrDefault(l => string.Equals(l.Tag, tag, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Gets the language a first start takes for the language Windows speaks: es-MX gives es, pt-PT gives pt-BR, zh-SG
        /// gives zh-CN; Chinese in the traditional characters (zh-TW, zh-HK, zh-Hant) and every other language give English.
        /// </summary>
        public static CadLanguage ForWindows(CultureInfo windows)
        {
            string[] parts = (windows?.Name ?? string.Empty).Split('-');
            string language = parts[0].ToLowerInvariant();

            if (language == "zh")
            {
                bool Has(params string[] any) =>
                    parts.Skip(1).Any(p => any.Contains(p, StringComparer.OrdinalIgnoreCase));
                bool traditional = Has("Hant") || (!Has("Hans") && Has("TW", "HK", "MO", "CHT"));
                return traditional ? English : Find("zh-CN");
            }

            return Find(language == "pt" ? "pt-BR" : language) ?? English;
        }

        /// <summary>
        /// Gets which form a count takes here: <c>one</c>, <c>few</c>, <c>many</c> or <c>other</c>. Russian says 1, 21 and
        /// 31 with <c>one</c>, 2 to 4 with <c>few</c>, 5 to 20 with <c>many</c>.
        /// </summary>
        public string PluralForm(long count) => _plural(count == long.MinValue ? long.MaxValue : Math.Abs(count));

        private static string Other(long n) => "other";

        private static string OneOrOther(long n) => n == 1 ? "one" : "other";

        // Spanish, French and Portuguese say "1 000 000 de objetos": a form of its own for whole millions.
        private static string Millions(long n) => n != 0 && n % 1000000 == 0 ? "many" : "other";

        private static string Russian(long n)
        {
            long units = n % 10;
            long tens = n % 100;
            return units == 1 && tens != 11 ? "one"
                : units >= 2 && units <= 4 && (tens < 12 || tens > 14) ? "few"
                : "many";
        }
    }
}
