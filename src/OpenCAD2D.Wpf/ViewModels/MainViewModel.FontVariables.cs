using System;
using System.IO;
using System.Linq;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// FONTALT and FONTMAP, as AutoCAD 2021's: the Options' Replacement font and Font mapping file, kept with the settings and
    /// given to every open drawing as they change; a font or a file that is not found is refused.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private void AddFontVariables(CadCommandRegistry registry)
        {
            // U puts FONTALT back and leaves FONTMAP, as AutoCAD 2021's console does.
            registry.AddVariable(
                CadSystemVariable
                    .Text("FONTALT", () => _settings.ReplacementFont, SetReplacementFont)
                    .KeptIn(CadVariableStorage.App)
                    .AllowingSpaces()
            );
            registry.AddVariable(
                CadSystemVariable
                    .Text("FONTMAP", () => _settings.FontMapFile, SetFontMap)
                    .KeptIn(CadVariableStorage.App)
                    .AllowingSpaces()
                    .WithoutUndo()
            );
        }

        /// <summary>FONTALT: none, or a font that is there, with after a comma a big font that is.</summary>
        private bool SetReplacementFont(string value)
        {
            string font = value.Trim();
            CadFonts fonts = _settings.ToFonts();

            if (
                font.Length > 0
                && !font.Split(',')
                    .Select(half => half.Trim())
                    .All(half =>
                        CadFonts.IsBuiltIn(half)
                        || fonts.Locate(half, null) != null
                        || SkiaCanvasRenderer.HasFamily(half)
                    )
            )
            {
                return false;
            }

            ChangeFonts(s => s.ReplacementFont = font);
            return true;
        }

        /// <summary>FONTMAP: none, or a font mapping file that is there, given by its path or by a name in the font folders.</summary>
        private bool SetFontMap(string value)
        {
            string path = value.Trim();

            if (path.Length > 0)
            {
                path =
                    File.Exists(path) && Path.IsPathRooted(path) ? path
                    : path.EndsWith(".fmp", StringComparison.OrdinalIgnoreCase)
                    && path.IndexOfAny(Path.GetInvalidPathChars()) < 0
                        ? _settings.ToFonts().Locate(path, null)
                    : null;

                if (path == null)
                {
                    return false;
                }
            }

            ChangeFonts(s => s.FontMapFile = path);
            return true;
        }

        private void ChangeFonts(Action<GlobalSettings> change)
        {
            ChangeSettings(change);

            foreach (KnownFile file in _files.Values.Where(f => f.Document != null))
            {
                file.Document.Fonts = FontsOf(file.Document);
            }
        }
    }
}
