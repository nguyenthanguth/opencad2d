using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The style commands: STYLE (the Text Style dialog, else -STYLE's prompts), -STYLE typed in AutoCAD's words, and DIMSTYLE
    /// (the Dimension Style Manager).
    /// </summary>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> StyleDialog(CadCommandContext c)
        {
            if (c.Session.Request("STYLE"))
            {
                yield break;
            }

            foreach (CadPrompt prompt in StyleTyped(c))
            {
                yield return prompt;
            }
        }

        private static IEnumerable<CadPrompt> DimStyleDialog(CadCommandContext c)
        {
            if (!c.Session.Request("DIMSTYLE"))
            {
                c.Write(
                    "Current dimension style:  "
                        + (CadDimStyleEditor.Current(c.Database) ?? "none")
                        + ". The Dimension Style Manager is shown by the window."
                );
            }

            yield break;
        }

        /// <summary>
        /// -STYLE: "Enter name of text style or [?]", then the font ("Specify font name or font filename (for SHX)", as AutoCAD 2021's
        /// console words it for TrueType fonts too), height, width factor (shown as 1.0000), obliquing angle, backwards, upside down
        /// and, for an SHX font, "Vertical?"; an existing style with a TrueType font is said so, "Existing style. Full font name =
        /// Arial". The style made or changed is current. The whole run is one undo step. A new style starts from the defaults (txt, 0
        /// high, 1 wide), not from the current style; the height prompt offers Annotative, which asks "Create annotative text style" and
        /// for Yes "Match text orientation to layout?" and then the height again.
        /// </summary>
        private static IEnumerable<CadPrompt> StyleTyped(CadCommandContext c)
        {
            string current = CadTextStyleEditor.Current(c.Database);
            yield return CadPrompt.ForString("Enter name of text style or [?]", current);
            string name =
                c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text.Trim() : current;

            if (name == "?")
            {
                yield return CadPrompt.ForString("Enter text style(s) to list", "*");
                string pattern =
                    c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text.Trim() : "*";
                ListStyles(c, pattern, current);
                yield break;
            }

            bool exists = c.Database.TextStyleTable.Has(name);
            string fullFontName = exists ? FullFontName(c.Database.TextStyleTable[name].Font) : string.Empty;
            c.Write(
                exists
                    ? (fullFontName.Length > 0 ? "Existing style. Full font name = " + fullFontName : "Existing style.")
                    : "New style."
            );
            // A new style starts from the defaults, txt 0 high and 1 wide, and not from the current style, as AutoCAD's does.
            CadTextStyleSettings settings = exists
                ? CadTextStyleSettings.Of(c.Database.TextStyleTable[name])
                : new CadTextStyleSettings();
            string[] yesNo = { "Yes", "No" };
            string font =
                settings.Font.TypeFace.Length > 0
                    ? settings.Font.TypeFace
                    : settings.FileName
                        + (settings.BigFontFileName.Length > 0 ? "," + settings.BigFontFileName : string.Empty);
            yield return CadPrompt.ForString("Specify font name or font filename (for SHX)", font);

            if (c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0)
            {
                if (!Font(c, settings, c.Input.Text.Trim(), out string fontError))
                {
                    c.Write(fontError);
                    yield break;
                }
            }

            // Annotative asks whether the style is, and whether its text matches the orientation of the layout (stored in
            // AcadAnnoPO extended data), and the height is asked again.
            while (true)
            {
                yield return CadPrompt
                    .ForDistance("Specify height of text", null, new[] { "Annotative" }, Length(settings.Height))
                    .RefusingNumbers(4);

                if (c.Input.Is("Annotative"))
                {
                    yield return CadPrompt
                        .ForKeyword("Create annotative text style", yesNo, "Yes")
                        .Refusing("Yes or No, please.");
                    settings.Annotative = !c.Input.Is("No");

                    if (settings.Annotative)
                    {
                        yield return CadPrompt
                            .ForKeyword(
                                "Match text orientation to layout?",
                                yesNo,
                                settings.MatchOrientation ? "Yes" : "No"
                            )
                            .Refusing("Yes or No, please.");
                        settings.MatchOrientation =
                            c.Input.Is("Yes") || (settings.MatchOrientation && !c.Input.Is("No"));
                    }
                    else
                    {
                        settings.MatchOrientation = false;
                    }

                    continue;
                }

                if (c.Input.Kind == CadInputKind.Number)
                {
                    settings.Height = c.Input.Number;
                }

                break;
            }

            yield return CadPrompt
                .ForDistance(
                    "Specify width factor",
                    null,
                    null,
                    settings.WidthFactor.ToString("0.0000", CultureInfo.InvariantCulture)
                )
                .Refusing("Requires numeric value.")
                .PositiveOnly();

            if (c.Input.Kind == CadInputKind.Number)
            {
                settings.WidthFactor = c.Input.Number;
            }

            while (true)
            {
                yield return CadPrompt
                    .ForAngle("Specify obliquing angle", null, null, Number(settings.ObliqueAngle * 180.0 / Math.PI))
                    .Plain();

                if (c.Input.Kind == CadInputKind.Number)
                {
                    double degrees = c.Input.Number * 180.0 / Math.PI;

                    if (Math.Abs(degrees) > 85.0 + 1E-9)
                    {
                        c.Write("Obliquing angle too large.");
                        continue;
                    }

                    settings.ObliqueAngle = c.Input.Number;
                }

                break;
            }

            yield return CadPrompt
                .ForKeyword("Display text backwards?", yesNo, settings.Backwards ? "Yes" : "No")
                .Refusing("Yes or No, please.");
            settings.Backwards = c.Input.Is("Yes") || (settings.Backwards && !c.Input.Is("No"));
            yield return CadPrompt
                .ForKeyword("Display text upside-down?", yesNo, settings.UpsideDown ? "Yes" : "No")
                .Refusing("Yes or No, please.");
            settings.UpsideDown = c.Input.Is("Yes") || (settings.UpsideDown && !c.Input.Is("No"));

            if (settings.Font.TypeFace.Length == 0)
            {
                yield return CadPrompt
                    .ForKeyword("Vertical?", yesNo, settings.Vertical ? "Yes" : "No")
                    .Refusing("Yes or No, please.");
                settings.Vertical = c.Input.Is("Yes") || (settings.Vertical && !c.Input.Is("No"));
            }

            DxfTextStyleTableRecord existing = exists ? c.Database.TextStyleTable[name] : null;

            if (existing != null && existing.IsShapeFile)
            {
                c.Write("The style " + existing.Name + " is of shapes, and cannot be current.");
                yield break;
            }

            string wrong = CadTextStyleEditor.Check(settings, existing);

            if (wrong != null)
            {
                c.Write(wrong);
                yield break;
            }

            c.OpenUndoStep();
            CadEditResult result = exists
                ? CadEditResult.Done(Array.Empty<CadEditRecord>())
                : CadTextStyleEditor.Add(c.Document, name, current);
            result = result.Succeeded ? CadTextStyleEditor.Apply(c.Document, name, settings) : result;
            result = result.Succeeded ? CadTextStyleEditor.SetCurrent(c.Document, name) : result;
            c.Write(
                result.Succeeded
                    ? "\"" + c.Database.TextStyleTable[name].Name + "\" is now the current text style."
                    : result.Message
            );
        }

        // The SHX files AutoCAD 2021 installs, which a font typed with no extension names before any TrueType family does (the
        // TrueType files of the same names, romans__.ttf and txt____.ttf, are another thing): named here, no file of them is read.
        private static readonly string[] AutoCadShxFonts =
        {
            "txt",
            "monotxt",
            "simplex",
            "complex",
            "italic",
            "italicc",
            "italict",
            "romans",
            "romanc",
            "romand",
            "romant",
            "scripts",
            "scriptc",
            "greeks",
            "greekc",
            "gothice",
            "gothicg",
            "gothici",
            "symap",
            "symath",
            "symeteo",
            "symusic",
            "syastro",
            "iso",
            "isocp",
            "isocp2",
            "isocp3",
            "isoct",
            "isoct2",
            "isoct3",
            "amgdt",
            "whgtxt",
            "whgdtxt",
            "whtgtxt",
            "whtmtxt",
            "ltypeshp",
            "bigfont",
            "extfont",
            "extfont2",
        };

        /// <summary>
        /// Takes a font typed, as AutoCAD 2021's -STYLE does: optional comma-separated SHX + BigFont
        /// (<c>txt.shx,bigfont.shx</c> or <c>txt,bigfont</c>), a known SHX file (AutoCAD's own, built-in <c>opencad2d</c>,
        /// or located on the drawing's font folders), an installed TrueType family (including <c>Bold</c>, <c>Italic</c>
        /// and <c>Bold Italic</c> suffixes) or an existing TrueType file (<c>.ttf</c>, <c>.ttc</c>, <c>.otf</c>);
        /// unknown fonts are refused with AutoCAD's error message without creating or altering the style.
        /// </summary>
        private static bool Font(CadCommandContext c, CadTextStyleSettings settings, string typed, out string error)
        {
            if (CadTrueTypeFonts.HasInvalidPathChars(typed))
            {
                error = "Font not available.";
                return false;
            }

            int comma = typed.IndexOf(',');

            if (comma >= 0)
            {
                if (typed.IndexOf(',', comma + 1) >= 0)
                {
                    error = "Font not available.";
                    return false;
                }

                string primaryTyped = typed.Substring(0, comma).Trim();
                string bigTyped = typed.Substring(comma + 1).Trim();
                string resolvedPrimary;

                if (primaryTyped.Length == 0)
                {
                    if (!TryDefaultPrimaryShx(settings, out resolvedPrimary, out error))
                    {
                        return false;
                    }
                }
                else
                {
                    if (
                        !TryResolveSingleFont(
                            c,
                            primaryTyped,
                            out resolvedPrimary,
                            out DxfFontDescriptor primaryTtf,
                            out error
                        )
                    )
                    {
                        return false;
                    }

                    if (primaryTtf.TypeFace.Length > 0)
                    {
                        settings.FileName = resolvedPrimary;
                        settings.BigFontFileName = string.Empty;
                        settings.Font = primaryTtf;
                        settings.Vertical = false;
                        return true;
                    }
                }

                if (bigTyped.Length == 0)
                {
                    settings.FileName = resolvedPrimary;
                    settings.BigFontFileName = string.Empty;
                    settings.Font = default;
                    error = null;
                    return true;
                }

                if (!TryResolveBigFont(c, bigTyped, out string resolvedBig, out error))
                {
                    return false;
                }

                settings.FileName = resolvedPrimary;
                settings.BigFontFileName = resolvedBig;
                settings.Font = default;
                error = null;
                return true;
            }

            if (TryResolveStandaloneBigFont(c, typed, out string standaloneBig))
            {
                if (!TryDefaultPrimaryShx(settings, out string defaultPrimary, out error))
                {
                    return false;
                }

                settings.FileName = defaultPrimary;
                settings.BigFontFileName = standaloneBig;
                settings.Font = default;
                error = null;
                return true;
            }

            if (!TryResolveSingleFont(c, typed, out string fileName, out DxfFontDescriptor font, out error))
            {
                return false;
            }

            settings.FileName = fileName;
            settings.BigFontFileName = string.Empty;
            settings.Font = font;

            if (font.TypeFace.Length > 0)
            {
                settings.Vertical = false;
            }

            return true;
        }

        private static bool TryDefaultPrimaryShx(
            CadTextStyleSettings settings,
            out string primaryFileName,
            out string error
        )
        {
            if (settings.Font.TypeFace.Length > 0 || string.IsNullOrWhiteSpace(settings.FileName))
            {
                primaryFileName = null;
                error = "Font not available.";
                return false;
            }

            string currentFile = settings.FileName.Trim();
            primaryFileName =
                CadTrueTypeFonts.SafeExtension(currentFile) == ".shx" ? currentFile : currentFile + ".shx";
            error = null;
            return true;
        }

        private static bool TryResolveStandaloneBigFont(CadCommandContext c, string typed, out string bigFileName)
        {
            bigFileName = null;
            string ext = CadTrueTypeFonts.SafeExtension(typed);

            if (ext.Length > 0 && ext != ".shx")
            {
                return false;
            }

            string candidate = ext == ".shx" ? typed : typed + ".shx";
            string located = c.Document.Fonts.Locate(candidate, c.Document.FontFolder);
            bool isBig;

            if (located != null)
            {
                ShxFont loaded = CadFonts.Load(located);
                isBig = loaded != null && loaded.Kind == ShxFontKind.BigFont;
            }
            else
            {
                isBig = CadFonts.IsKnownBigFont(candidate);
            }

            if (!isBig)
            {
                return false;
            }

            bigFileName = candidate;
            return true;
        }

        private static bool IsKnownAutoCadShx(string bareName) =>
            Array.Exists(AutoCadShxFonts, n => string.Equals(n, bareName, StringComparison.OrdinalIgnoreCase))
            && !CadFonts.IsKnownBigFont(bareName);

        private static bool TryResolveBigFont(
            CadCommandContext c,
            string typed,
            out string bigFileName,
            out string error
        )
        {
            bigFileName = null;

            if (CadTrueTypeFonts.HasInvalidPathChars(typed))
            {
                error = "Font not available.";
                return false;
            }

            string ext = CadTrueTypeFonts.SafeExtension(typed);

            if (ext.Length > 0 && ext != ".shx")
            {
                error = typed + " is a normal font, not a bigfont.";
                return false;
            }

            string candidate = ext == ".shx" ? typed : typed + ".shx";
            string located = c.Document.Fonts.Locate(candidate, c.Document.FontFolder);
            bool isBig;

            if (located != null)
            {
                ShxFont loaded = CadFonts.Load(located);
                isBig = loaded != null && loaded.Kind == ShxFontKind.BigFont;
            }
            else
            {
                isBig = CadFonts.IsKnownBigFont(candidate);
            }

            if (!isBig)
            {
                error = typed + " is a normal font, not a bigfont.";
                return false;
            }

            bigFileName = candidate;
            error = null;
            return true;
        }

        private static bool TryResolveSingleFont(
            CadCommandContext c,
            string typed,
            out string fileName,
            out DxfFontDescriptor font,
            out string error
        )
        {
            fileName = null;
            font = default;
            string extension = CadTrueTypeFonts.SafeExtension(typed);

            if (extension == ".shx")
            {
                string bare = typed.Substring(0, typed.Length - 4);
                bool knownShx =
                    bare.Length > 0
                    && (
                        CadFonts.IsBuiltIn(typed)
                        || IsKnownAutoCadShx(bare)
                        || c.Document.Fonts.Locate(typed, c.Document.FontFolder) != null
                    );

                if (!knownShx)
                {
                    error = "Font not available.";
                    return false;
                }

                fileName = typed;
                error = null;
                return true;
            }

            if (CadTrueTypeFonts.IsTrueTypeExtension(extension))
            {
                string stem = CadTrueTypeFonts.SafeFileNameWithoutExtension(typed);

                if (string.IsNullOrWhiteSpace(stem))
                {
                    error = "Font not available.";
                    return false;
                }

                bool bold = false;
                bool italic = false;

                if (!CadTrueTypeFonts.TryFaceOf(typed, out string family, out bold, out italic))
                {
                    if (c.Document.Fonts.Locate(typed, c.Document.FontFolder) == null)
                    {
                        error = "Font file doesn't exist.";
                        return false;
                    }

                    family = stem;
                }

                fileName = typed;
                font = new DxfFontDescriptor(family, bold, italic, 0, 34);
                error = null;
                return true;
            }

            bool knownBareShx =
                CadFonts.IsBuiltIn(typed)
                || IsKnownAutoCadShx(typed)
                || c.Document.Fonts.Locate(typed + ".shx", c.Document.FontFolder) != null;

            if (knownBareShx)
            {
                fileName = typed + ".shx";
                error = null;
                return true;
            }

            if (
                CadTrueTypeFonts.TryResolveName(
                    typed,
                    out string installedFamily,
                    out bool ttfBold,
                    out bool ttfItalic,
                    out string ttfFile
                )
            )
            {
                fileName = ttfFile;
                font = new DxfFontDescriptor(installedFamily, ttfBold, ttfItalic, 0, 34);
                error = null;
                return true;
            }

            error = "Font not available.";
            return false;
        }

        /// <summary>Formats a TrueType style's full font name (e.g. <c>Arial Bold Italic</c>), or empty for an SHX style.</summary>
        private static string FullFontName(DxfFontDescriptor font)
        {
            if (string.IsNullOrEmpty(font.TypeFace))
            {
                return string.Empty;
            }

            if (font.Bold && font.Italic)
            {
                return font.TypeFace + " Bold Italic";
            }

            if (font.Bold)
            {
                return font.TypeFace + " Bold";
            }

            if (font.Italic)
            {
                return font.TypeFace + " Italic";
            }

            return font.TypeFace;
        }

        /// <summary>STYLE ? and -TEXT/-MTEXT Style ?: each matching style as AutoCAD 2021 lists it, sorted by name.</summary>
        private static void ListStyles(CadCommandContext c, string pattern, string current = null)
        {
            var matched = new List<DxfTextStyleTableRecord>();

            foreach (DxfTextStyleTableRecord style in CadTextStyleEditor.Styles(c.Database))
            {
                if (CadWildcard.IsMatch(style.Name, pattern, true))
                {
                    matched.Add(style);
                }
            }

            matched.Sort((a, b) => CompareRegAppNames(a.Name, b.Name));

            c.Write("Text styles:");

            foreach (DxfTextStyleTableRecord style in matched)
            {
                string fullFont = FullFontName(style.Font);
                string fontPart =
                    fullFont.Length > 0
                        ? "Font typeface: " + fullFont
                        : "Font files: "
                            + style.FileName
                            + (style.BigFontFileName.Length > 0 ? "," + style.BigFontFileName : string.Empty);
                var generation = new List<string>();

                if ((style.FlagBits & 2) != 0)
                {
                    generation.Add("Backwards");
                }

                if ((style.FlagBits & 4) != 0)
                {
                    generation.Add("Upside-down");
                }

                if (style.IsVertical)
                {
                    generation.Add("Vertical");
                }

                string quotedName = ("\"" + style.Name + "\"").PadRight(12);
                c.Write("Style name: " + quotedName + "  " + fontPart);
                c.Write(
                    "   Height: "
                        + style.TextSize.ToString("0.0000", CultureInfo.InvariantCulture)
                        + "  Width factor: "
                        + style.XScale.ToString("0.0000", CultureInfo.InvariantCulture)
                        + "  Obliquing angle: "
                        + Number(style.ObliquingAngle * 180.0 / Math.PI)
                );
                c.Write("   Generation: " + (generation.Count == 0 ? "Normal" : string.Join(" ", generation)));
            }

            if (matched.Count == 0)
            {
                c.Write("  No matching text styles found.");
            }

            c.Write("Current text style: \"" + (current ?? CadTextStyleEditor.Current(c.Database)) + "\"");
        }
    }
}
