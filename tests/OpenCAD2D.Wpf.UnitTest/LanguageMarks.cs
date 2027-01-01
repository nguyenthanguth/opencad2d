using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The made-up language of app-languages.md, D14: every English text of the language files between marks. A text shown
    /// without them was not taken from a key, whatever place of the code it was written in, which the guards that read the
    /// source do not all know. A later bundle walks its windows with <see cref="Unmarked"/> and adds what may stay as it is
    /// to <see cref="Allowed"/>, each with its reason.
    /// </summary>
    internal static class LanguageMarks
    {
        /// <summary>The language the marks are loaded into.</summary>
        public static CadLanguage Language => CadLanguage.Find("vi");

        private static readonly Regex Marked = new Regex("⟦[^⟦⟧]*⟧", RegexOptions.CultureInvariant);
        private static readonly Regex Word = new Regex(@"\p{L}{2}", RegexOptions.CultureInvariant);

        // What may be shown as it is, by a pattern of the whole text, and why.
        private static readonly (string Pattern, string Why)[] Allowed =
        {
            (
                @"^(GRID|SNAP|DYN|ORTHO|POLAR|ISODRAFT|OTRACK|OSNAP|LWT|TPY|SC|QP|MODEL|PAPER)$",
                "a toggle of the status bar, by AutoCAD's name"
            ),
            (@"^(ByLayer|ByBlock|ByColor)$", "a value of a property"),
            (@"^[A-Z-]{3,}$|^ZOOM (Extents|Previous|Window)$", "a command, alone or with its keyword"),
            (
                @"^(InfoCenter|QuickCalc|SteeringWheels|eTransmit|AutoScale|Drafting & Annotation)$",
                "a name of AutoCAD's"
            ),
            (@"^(BulbOn|LockOpen)$", "the name of an icon"),
            (@"^(WALLS|ISO-25|Continuous|0)$", "a layer, a style or a linetype of the drawing"),
            (@"^[A-Za-z]:\\|^opencad2d$|^ac\$$", "a path, a font's file or a file's extension"),
            (
                @"^OpenCAD2D +room\.dxf$|^OpenCAD2D PDF$|^AutoCAD 2018 (Drawing|DXF).*$",
                "a file, a device or a file format by name"
            ),
            (@"^\[-\]\[Top\]\[2D Wireframe\]$", "the viewport's controls, as AutoCAD writes them"),
            (@"^(Inches|Millimeters)$", "a unit the engine names: C93 and after"),
            (@"^2D Wireframe$", "a visual style, by the name a drawing keeps"),
            (@"^(ZOOM|zoom) [\d.]+X$", "a command and its option"),
            (@"^OpenCAD2D( ISO)?$", "the app's name"),
            (
                @"^(Express Tools|DesignCenter|Design Center|Start|Model|Layout\d+)$",
                "a name of AutoCAD's, or of a layout of the drawing"
            ),
            (@"^(Drawing\d+(\.dwg)?|sample\.dxf|room\.dxf)$", "a file's name"),
            (@"^(Inter|Segoe UI|Arial|Standard|acadiso|acad)$", "a font or a style of the drawing"),
            (@"^(Ctrl|Shift|Alt)\+.+$|^F\d+$|^Esc$|^Enter$", "a key"),
            (@"^(X|Y|Z|W|XY|TL|BR|aA|B|I|U|O)$", "a mark of one or two letters"),
            (@"^(OpenCAD2D|AutoCAD)?\s*<<Unnamed Profile>>$", "the profile, as AutoCAD names it"),
            (
                @"^(DXF|DWG|DXX|PDF|DWF|DWFx|PNG|JPG|BMP|SVG|STL|CSV|EPS|OLE|UCS|CUI|SHX|mm|px|min)$",
                "a format or a unit"
            ),
            (
                @"^(English|简体中文|Español|Português \(Brasil\)|Français|Deutsch|日本語|한국어|Русский|Tiếng Việt)$",
                "a language by its own name"
            ),
        };

        private static readonly List<byte[]> Real = new List<byte[]>();

        private static byte[] File(string tag)
        {
            using (
                Stream stream = typeof(CadTexts).Assembly.GetManifestResourceStream(
                    "OpenCAD2D.Languages." + tag + ".json"
                )
            )
            {
                var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                return bytes.ToArray();
            }
        }

        /// <summary>Loads the marks into <see cref="Language"/>; <see cref="Unload"/> puts its own words back.</summary>
        public static void Load()
        {
            string Json(string words) =>
                "\""
                + words
                    .Replace("\\", "\\\\")
                    .Replace("\"", "\\\"")
                    .Replace("\n", "\\n")
                    .Replace("\r", "\\r")
                    .Replace("\t", "\\t")
                + "\"";
            var table = CadTexts.ReadTable(File("en"), null);
            var file = table.Select(p => Json(p.Key) + ":" + Json("⟦" + p.Value + "⟧"));
            CadTexts.Add(Language.Tag, new UTF8Encoding(false).GetBytes("{" + string.Join(",", file) + "}"));
        }

        public static void Unload()
        {
            CadUiLanguage.Use(CadLanguage.English);
            CadTexts.Add(Language.Tag, File(Language.Tag));
        }

        private static bool Passes(string text)
        {
            string left = text;

            // Marks inside marks: a text that holds another.
            for (string next = Marked.Replace(left, " "); next != left; next = Marked.Replace(left, " "))
            {
                left = next;
            }

            left = left.Trim(' ', '\n', '\r', '\t', '…', '.', ':', '▾', '▴', '(', ')', '·', '|', '-');
            return !Word.IsMatch(left) || Allowed.Any(a => Regex.IsMatch(left, a.Pattern));
        }

        /// <summary>
        /// Gets the texts of an element and all under it, in the tree of what is drawn and in the tree of what is held, that
        /// have words outside the marks and are not allowed to: its words, headers, tooltips and names for screen readers.
        /// <paramref name="skip"/> leaves out an element and what is under it, as a palette of a later bundle.
        /// </summary>
        public static IEnumerable<string> Unmarked(DependencyObject root, Func<DependencyObject, bool> skip = null)
        {
            var seen = new HashSet<object>();
            var left = new Queue<DependencyObject>();
            var found = new SortedSet<string>(StringComparer.Ordinal);
            left.Enqueue(root);

            void Take(object value, string what, DependencyObject of)
            {
                switch (value)
                {
                    case string text when !Passes(text):
                        found.Add(of.GetType().Name + " " + what + ": " + text.Replace("\n", "\\n"));
                        break;
                    case DependencyObject child:
                        left.Enqueue(child);
                        break;
                }
            }

            while (left.Count > 0)
            {
                DependencyObject element = left.Dequeue();

                if (
                    !seen.Add(element)
                    || element is UIElement { Visibility: Visibility.Collapsed }
                    || skip?.Invoke(element) == true
                )
                {
                    continue;
                }

                if (element is Visual)
                {
                    for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
                    {
                        left.Enqueue(VisualTreeHelper.GetChild(element, i));
                    }
                }

                foreach (object child in LogicalTreeHelper.GetChildren(element))
                {
                    if (child is DependencyObject held)
                    {
                        left.Enqueue(held);
                    }
                }

                switch (element)
                {
                    case TextBlock block:
                        Take(
                            block.Inlines.Count > 1
                                ? new TextRange(block.ContentStart, block.ContentEnd).Text
                                : block.Text,
                            "text",
                            element
                        );
                        break;
                    case HeaderedContentControl headed:
                        Take(headed.Header, "header", element);
                        Take(headed.Content, "content", element);
                        break;
                    case HeaderedItemsControl menu:
                        Take(menu.Header, "header", element);
                        break;
                    case ContentControl content:
                        // What has a template of its own is drawn by it, and the template's own words are walked.
                        if (!(content.Content is string && content.ContentTemplate != null))
                        {
                            Take(content.Content, "content", element);
                        }

                        break;
                    case AccessText access:
                        Take(access.Text.Replace("_", string.Empty), "text", element);
                        break;
                }

                if (element is FrameworkElement framework)
                {
                    Take(framework.ToolTip, "tooltip", element);
                    Take(AutomationProperties.GetName(framework), "name", element);
                }
            }

            return found;
        }
    }
}
