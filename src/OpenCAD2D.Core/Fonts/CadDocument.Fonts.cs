using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>What <see cref="CadDocument.FontMissing"/> says: a font a text style names that is not found, and what it is drawn in.</summary>
    public sealed class CadFontMissingEventArgs : EventArgs
    {
        /// <summary>Makes the arguments.</summary>
        /// <param name="message">The line to show: "Font romans.shx not found: using OpenCAD2D ISO."</param>
        public CadFontMissingEventArgs(string message)
        {
            Message = message ?? string.Empty;
        }

        /// <summary>
        /// Gets the line to show on the command line: "Missing SHX files: romans.shx drawn in OpenCAD2D ISO." the first
        /// time, "Font No Such Face not found: using Arial." for a font met after it.
        /// </summary>
        public string Message { get; }
    }

    /// <summary>The fonts a document's text is drawn in.</summary>
    public sealed partial class CadDocument
    {
        private readonly object _fontLock = new object();
        private CadFonts _fonts = new CadFonts(null, null, null);
        private bool _missingListed;
        private int _fontReads;

        /// <summary>
        /// Raised the first time a font a text style names is not found and is replaced, as the spaces are drawn. The first time
        /// for the fonts set, it says in one line every SHX font and big font the drawing's text styles name that is not found,
        /// and what each is drawn in, as AutoCAD lists its missing SHX files on opening a drawing (<see cref="FindMissingFonts"/>);
        /// a font not in that line is said once on its own when it is met.
        /// </summary>
        public event EventHandler<CadFontMissingEventArgs> FontMissing;

        /// <summary>
        /// Gets or sets the fonts the text is drawn in: off until set, every style then drawn as the canvas draws it, an SHX
        /// font in the canvas's own font. Set to fonts other than those it has, every space is drawn again, as REGEN does, and
        /// the fonts missing are said again; fonts set as the same are kept, so that a font not found is not said again. The
        /// words of a dimension in an SHX font are measured, as its picture is laid out, in the fonts of the document the
        /// dimension is in, and in no other document's; a TrueType font is measured from the Fonts folder of Windows whatever
        /// the fonts.
        /// </summary>
        /// <exception cref="ArgumentNullException">Thrown when the value is null.</exception>
        public CadFonts Fonts
        {
            get
            {
                lock (_fontLock)
                {
                    return _fonts;
                }
            }
            set
            {
                if (value == null)
                {
                    throw new ArgumentNullException(nameof(value));
                }

                bool changed;

                lock (_fontLock)
                {
                    _fontReads++;
                    changed = !value.IsSetAs(_fonts);

                    if (changed)
                    {
                        _fonts = value;
                        _missingListed = false;
                    }
                }

                if (changed)
                {
                    Regen();
                }
            }
        }

        /// <summary>
        /// Lets the drawing measure words in the fonts of a search path for as long as the scope lives
        /// (<see cref="GeometryHelper.Dxf.DxfDatabase.BorrowFonts(string)"/>): each font of the path is read once, not once a text measured, and the
        /// drawing's own path is put back when the scope is disposed. The database keeps a set of fonts by the path as it is spelled,
        /// so the path is given a trailing semicolon (no folder, as the library passes it over) for each time <see cref="Fonts"/>
        /// has been set, as Apply in Global settings sets it: a font added to a folder is read from then on, as it was when
        /// every measure read the files anew, and no sooner. A path of no folder borrows none.
        /// <para>Where <see cref="Fonts"/> has a replacement, a font name of no extension is measured as an SHX font's alone:
        /// a style of txt with no txt.shx found is drawn in the replacement, so the library must not measure it in the
        /// txt.ttf AutoCAD puts into the Fonts folder of Windows ("ABCDEFGHIJ" 10 high is 96.7 wide there, 61.5 in OpenCAD2D
        /// ISO).</para>
        /// </summary>
        /// <param name="path">The folders of the fonts, separated by semicolons, in the order they are looked in.</param>
        /// <returns>The scope; dispose it to put back what the drawing measured in before.</returns>
        internal IDisposable BorrowFonts(string path) => BorrowFonts(Database, path);

        /// <summary>
        /// As <see cref="BorrowFonts(string)"/> for another drawing, as one an external reference names, which is measured in the
        /// fonts of this document.
        /// </summary>
        /// <param name="database">The drawing whose words are measured in the fonts.</param>
        /// <param name="path">The folders of the fonts, separated by semicolons, in the order they are looked in.</param>
        /// <returns>The scope; dispose it to put back what the drawing measured in before.</returns>
        internal IDisposable BorrowFonts(DxfDatabase database, string path)
        {
            int reads;

            lock (_fontLock)
            {
                reads = _fontReads;
            }

            return database.BorrowFonts(
                path.Trim().Length == 0 ? path : path + new string(';', reads),
                bareNamesAreShx: Fonts.Replacement.Length > 0
            );
        }

        /// <summary>The folder of the drawing's file, looked in first for its fonts; null for a drawing of no file.</summary>
        internal string FontFolder =>
            _hasPath && !string.IsNullOrEmpty(FileName) ? Path.GetDirectoryName(FileName) : null;

        /// <summary>
        /// Gets the SHX fonts and big fonts the drawing's text styles name that <see cref="Fonts"/> does not find, each with what
        /// it is drawn in, in the order of their names: the list AutoCAD shows as Missing SHX files. A style of a TrueType font
        /// is left out, as AutoCAD leaves it out. Each can be given a font of its own by <see cref="CadFonts.WithSubstitution"/>,
        /// or left to the replacement font.
        /// </summary>
        /// <returns>The fonts not found; empty where every one is found or fonts are off.</returns>
        public IReadOnlyList<CadMissingFont> FindMissingFonts() => Fonts.Missing(Database, FontFolder, false);

        /// <summary>
        /// Gets the TrueType families and files the drawing names that <see cref="Fonts"/> does not find: those of its text
        /// styles and those its MTEXTs switch to with a font code (<c>\fGulim|b0|i0|c129|p50;</c>), which <see cref="FindMissingFonts"/>
        /// leaves out. Each is drawn in the canvas's drawing font, the letters it lacks in another font the machine has. A
        /// name is listed once whatever its case, and the list is in the order of the names.
        /// </summary>
        /// <returns>The names as the drawing writes them; empty where every one is found or fonts are off.</returns>
        public IReadOnlyList<string> FindMissingTrueTypeFonts() => Fonts.MissingTrueType(Database, FontFolder);

        /// <summary>
        /// Says a font not found, as the display builder meets it: the first time for the fonts set, the list of every SHX font
        /// the styles name that is not found, then what of the line is not in it.
        /// </summary>
        internal void SayFontMissing(string message)
        {
            IReadOnlyList<CadMissingFont> listed = null;
            CadFonts fonts;

            lock (_fontLock)
            {
                fonts = _fonts;

                if (!_missingListed)
                {
                    _missingListed = true;
                    listed = fonts.Missing(Database, FontFolder, true);
                }
            }

            if (listed != null && listed.Count > 0)
            {
                FontMissing?.Invoke(
                    this,
                    new CadFontMissingEventArgs(
                        CadTexts.Format(
                            "cmd.document.missing-shx-files",
                            string.Join("; ", listed.Select(f => f.ToString()))
                        )
                    )
                );

                foreach (CadMissingFont font in listed)
                {
                    message = RemoveMissingLine(message, font);
                }

                message = string.Join(" ", message.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            }

            if (message.Length > 0)
            {
                FontMissing?.Invoke(this, new CadFontMissingEventArgs(message));
            }
        }

        private static string RemoveMissingLine(string message, CadMissingFont font)
        {
            message = RemoveIgnoreCase(message, font.Line);

            if (!font.IsShx)
            {
                return message;
            }

            string prefix = font.IsBigFont ? "Big font " : "Font "; // not translated: what plugins and Remote read, or the name of an edit

            if (
                !font.Line.StartsWith(prefix, StringComparison.Ordinal)
                || font.Line.Length < prefix.Length + font.Name.Length
            )
            {
                return message;
            }

            string suffix = font.Line.Substring(prefix.Length + font.Name.Length);
            string alternate = font.Name.EndsWith(".shx", StringComparison.OrdinalIgnoreCase)
                ? font.Name.Substring(0, font.Name.Length - 4)
                : font.Name + ".shx";
            return RemoveIgnoreCase(message, prefix + alternate + suffix);
        }

        private static string RemoveIgnoreCase(string text, string target)
        {
            if (target.Length == 0)
            {
                return text;
            }

            int index = text.IndexOf(target, StringComparison.OrdinalIgnoreCase);

            while (index >= 0)
            {
                text = text.Remove(index, target.Length);
                index = text.IndexOf(target, index, StringComparison.OrdinalIgnoreCase);
            }

            return text;
        }
    }
}
