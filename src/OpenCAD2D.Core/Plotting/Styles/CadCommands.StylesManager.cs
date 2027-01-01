using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>What the command hands the window's Plot Styles dialog: the folder of plot style tables and the kind of table New… makes.</summary>
    public sealed class CadStylesManagerRequest
    {
        /// <summary>Makes the request.</summary>
        /// <param name="folder">The folder of plot style tables.</param>
        /// <param name="newIsNamed">Whether New… makes a named table (.stb), as in a drawing that plots by name.</param>
        /// <exception cref="ArgumentNullException">Thrown when the folder is null.</exception>
        public CadStylesManagerRequest(string folder, bool newIsNamed)
        {
            Folder = folder ?? throw new ArgumentNullException(nameof(folder));
            NewIsNamed = newIsNamed;
        }

        /// <summary>Gets the folder of plot style tables; empty where the document has none.</summary>
        public string Folder { get; }

        /// <summary>Gets whether New… makes a named table (.stb).</summary>
        public bool NewIsNamed { get; }
    }

    /// <summary>
    /// STYLESMANAGER, AutoCAD's Plot Styles folder, and the plot-style conversion commands CONVERTCTB and CONVERTPSTYLES.
    /// </summary>
    internal static partial class CadCommands
    {
        internal static void AddPlotStyleCommandsTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("CONVERTCTB", ConvertCtb));
            registry.Add(new CadCommand("CONVERTPSTYLES", ConvertPstyles));
            registry.Add(new CadCommand("PLOTSTYLE", PlotStyleDialog, true));
            registry.Add(new CadCommand("-PLOTSTYLE", PlotStyleTyped));
            registry.AddVariable(CurrentPlotStyleVariable());
        }

        private static IEnumerable<CadPrompt> StylesManager(CadCommandContext c) =>
            !string.IsNullOrWhiteSpace(c.Document.PlotStyleFolder)
            && c.Session.Request(
                "STYLESMANAGER",
                c.Document,
                new CadStylesManagerRequest(c.Document.PlotStyleFolder, !c.Document.Database.PlotStyleMode)
            )
                ? Array.Empty<CadPrompt>()
                : StylesManagerTyped(c);

        /// <summary>The tables the document's folder holds, one to a line, .ctb then .stb; the built-in ones where it has no folder.</summary>
        private static IEnumerable<CadPrompt> StylesManagerTyped(CadCommandContext c)
        {
            string folder = c.Document.PlotStyleFolder;
            c.Write(
                string.IsNullOrWhiteSpace(folder)
                    ? CadTexts.Get("cmd.styles-manager.plot-style-tables-built-in")
                    : CadTexts.Format("cmd.styles-manager.plot-style-tables-in", folder)
            );
            string silent = CadShareProbe.Shared.Silence(folder);

            if (silent != null)
            {
                c.Write(silent);
            }

            foreach (bool named in new[] { false, true })
            {
                foreach (string name in CadPlotStyleFolder.Names(folder, named))
                {
                    c.Write(name);
                }
            }

            yield break;
        }

        /// <summary>
        /// CONVERTCTB: converts a colour-dependent plot style table (.ctb) into a named plot style table (.stb) carrying an
        /// <c>aci_table</c> colour-mapping table for <c>CONVERTPSTYLES</c>.
        /// </summary>
        private static IEnumerable<CadPrompt> ConvertCtb(CadCommandContext c)
        {
            yield return CadPrompt
                .ForString(CadTexts.Get("cmd.styles-manager.enter-plot-style-table-to-convert"))
                .AllowingSpaces();

            if (c.Input.Kind != CadInputKind.Text)
            {
                yield break;
            }

            string typed = c.Input.Text.Trim().Trim('"');

            if (typed.Length == 0)
            {
                yield break;
            }

            if (
                !TryLoadPlotStyleTable(
                    c,
                    typed,
                    CadPlotStyleSheet.ColorDependentExtension,
                    out CadPlotStyleSheet source,
                    out string resolvedPath,
                    out string error
                )
            )
            {
                c.Write(error);
                yield break;
            }

            if (source.IsNamed)
            {
                string fileName = Path.GetFileName(resolvedPath ?? source.FileName);
                c.Write(CadTexts.Format("cmd.styles-manager.is-not-a-color-dependent-plot", fileName));
                yield break;
            }

            string defaultDir = DefaultPlotStyleDirectory(c, resolvedPath);
            string baseName =
                Path.GetFileNameWithoutExtension(resolvedPath ?? source.FileName) + CadPlotStyleSheet.NamedExtension;
            string offered = string.IsNullOrEmpty(defaultDir) ? baseName : Path.Combine(defaultDir, baseName);

            yield return CadPrompt
                .ForString(CadTexts.Get("cmd.styles-manager.save-converted-plot-style-table-as"), offered)
                .AllowingSpaces();

            if (c.Input.Kind != CadInputKind.Text && !c.Input.IsNone)
            {
                yield break;
            }

            string rawOut =
                c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0
                    ? c.Input.Text.Trim().Trim('"')
                    : offered;

            string outPath;

            try
            {
                if (string.IsNullOrEmpty(Path.GetExtension(rawOut)))
                {
                    rawOut += CadPlotStyleSheet.NamedExtension;
                }

                if (
                    !string.Equals(
                        Path.GetExtension(rawOut),
                        CadPlotStyleSheet.NamedExtension,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    c.Write(CadTexts.Get("cmd.styles-manager.a-named-plot-style-table-must"));
                    yield break;
                }

                outPath =
                    Path.IsPathRooted(rawOut) || string.IsNullOrEmpty(defaultDir)
                        ? Path.GetFullPath(rawOut)
                        : Path.GetFullPath(Path.Combine(defaultDir, rawOut));
                CadPlotStyleSheet converted = source.ConvertToNamed();
                converted.Save(outPath);
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                c.Write(exception.Message);
                yield break;
            }

            c.Write(CadTexts.Format("cmd.styles-manager.the-plot-style-table-has-been", Path.GetFileName(outPath)));
        }

        /// <summary>
        /// CONVERTPSTYLES: converts the current drawing between colour-dependent (<c>$PSTYLEMODE = 1</c>) and named
        /// (<c>$PSTYLEMODE = 0</c>) plot style modes.
        /// </summary>
        private static IEnumerable<CadPrompt> ConvertPstyles(CadCommandContext c)
        {
            if (CadDrawingFile.IsBefore(c.Database, "AC1015"))
            {
                c.Write(CadTexts.Get("cmd.styles-manager.convertpstyles-requires-a-drawing-of-r2000"));
                yield break;
            }

            if (c.Database.PlotStyleNameDictionary == null)
            {
                c.Write(CadTexts.Get("cmd.styles-manager.convertpstyles-requires-an-acad-plotstylename-dictionary"));
                yield break;
            }

            // Named plot style mode (STB) -> Color Dependent mode (CTB): converts directly without asking for a file.
            if (!c.Database.PlotStyleMode)
            {
                CadEditResult stbToCtb = c.Apply(
                    new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "$PSTYLEMODE", "0", "1") },
                    s => ConvertNamedToColorDependent(s.Database)
                );

                if (stbToCtb.Succeeded)
                {
                    c.Write(CadTexts.Get("cmd.styles-manager.drawing-converted-from-named-plot-style"));
                }
                else if (!string.IsNullOrEmpty(stbToCtb.Message))
                {
                    c.Write(stbToCtb.Message);
                }

                yield break;
            }

            // Color Dependent mode (CTB) -> Named plot style mode (STB): requires a colour-mapped .stb file.
            yield return CadPrompt.ForString(CadTexts.Get("cmd.common.enter-file-name")).AllowingSpaces();

            if (c.Input.Kind != CadInputKind.Text)
            {
                yield break;
            }

            string typed = c.Input.Text.Trim().Trim('"');

            if (typed.Length == 0)
            {
                yield break;
            }

            if (
                !TryLoadPlotStyleTable(
                    c,
                    typed,
                    CadPlotStyleSheet.NamedExtension,
                    out CadPlotStyleSheet sheet,
                    out string resolvedPath,
                    out string error
                )
            )
            {
                c.Write(error);
                yield break;
            }

            string fileName = Path.GetFileName(resolvedPath ?? sheet.FileName);

            if (!sheet.IsNamed)
            {
                c.Write(CadTexts.Format("cmd.styles-manager.is-not-a-named-plot-style", fileName));
                yield break;
            }

            if (!sheet.HasColorMapping)
            {
                c.Write(CadTexts.Format("cmd.styles-manager.does-not-contain-a-color-mapping", fileName));
                yield break;
            }

            CadEditResult ctbToStb = c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "$PSTYLEMODE", "1", "0") },
                s => ConvertColorDependentToNamed(s.Database, sheet, fileName)
            );

            if (ctbToStb.Succeeded)
            {
                c.Write(CadTexts.Get("cmd.styles-manager.drawing-converted-from-color-dependent-mode"));
            }
            else if (!string.IsNullOrEmpty(ctbToStb.Message))
            {
                c.Write(ctbToStb.Message);
            }
        }

        private static void ConvertNamedToColorDependent(DxfDatabase db)
        {
            DxfDBDictionary dict = db.PlotStyleNameDictionary;
            string normalName = CadLayerEditor.FindPlotStyle(db, CadPlotStyleSheet.NormalName);

            // Clear viewport layer plot style overrides while still in STB mode.
            foreach (DxfViewport viewport in AllPaperViewports(db))
            {
                foreach (DxfLayerTableRecord layer in db.LayerTable)
                {
                    if (!layer.IsErased && !layer.IsDependent)
                    {
                        layer.GetViewportOverrides(viewport).RemovePlotStyleOverride();
                    }
                }
            }

            // Reset every layer's group 390 to Normal before switching $PSTYLEMODE to 1.
            if (normalName != null)
            {
                foreach (DxfLayerTableRecord layer in db.LayerTable)
                {
                    if (
                        !layer.IsErased
                        && !layer.IsDependent
                        && !string.Equals(layer.PlotStyleName, normalName, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        layer.PlotStyleName = normalName;
                    }
                }
            }

            // Clear entity plot style groups (380 and 390) across all non-xref block definitions.
            foreach (DxfEntity entity in AllOwnedEntities(db))
            {
                CadPropertyEditor.WritePlotStyle(entity, null, null);
            }

            // Remove non-Normal plot style placeholders from ACAD_PLOTSTYLENAME that are no longer referenced by
            // untouched xref-dependent layers, their viewport overrides, or entities in xref/overlay blocks.
            if (dict != null)
            {
                HashSet<string> keptHandles = ReferencedXrefPlotStyleHandles(db, dict);
                string[] extras = dict.Select(e => e.Key)
                    .Where(k =>
                        !string.Equals(k, CadPlotStyleSheet.NormalName, StringComparison.OrdinalIgnoreCase)
                        && !keptHandles.Contains(dict.GetAt(k)?.Handle ?? string.Empty)
                    )
                    .ToArray();

                foreach (string key in extras)
                {
                    dict.Remove(key);
                }
            }

            // Detach .stb plot style tables from all layouts and named page setups.
            foreach (DxfPlotSettings plotSettings in AllPlotSettings(db))
            {
                if (
                    !string.IsNullOrEmpty(plotSettings.CurrentStyleSheet)
                    && plotSettings.CurrentStyleSheet.EndsWith(
                        CadPlotStyleSheet.NamedExtension,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    plotSettings.CurrentStyleSheet = string.Empty;
                }
            }

            db.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "1"));
        }

        private static void ConvertColorDependentToNamed(DxfDatabase db, CadPlotStyleSheet sheet, string stbFileName)
        {
            db.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));

            DxfDBDictionary dict = db.PlotStyleNameDictionary;
            string normalName = EnsurePlotStylePlaceholder(
                db,
                dict,
                CadPlotStyleSheet.NormalName,
                out string normalHandle
            );

            // Register all styles from the mapped .stb in ACAD_PLOTSTYLENAME so CHPROP, LAYER and Properties see them.
            foreach (CadPlotStyle style in sheet.Styles)
            {
                string displayName = StyleDisplayName(style, style.Name);
                EnsurePlotStylePlaceholder(db, dict, displayName, out _);
            }

            // Resolve each ACI colour (1..255) once to its canonical dictionary name and placeholder handle.
            var aciNames = new string[CadPlotStyleSheet.ColorCount + 1];
            var aciHandles = new string[CadPlotStyleSheet.ColorCount + 1];

            for (int aci = 1; aci <= CadPlotStyleSheet.ColorCount; aci++)
            {
                string raw = sheet.MappedStyleForColorIndex(aci);
                CadPlotStyle style = sheet.StyleNamed(raw);
                string displayName = StyleDisplayName(style, raw);
                aciNames[aci] = EnsurePlotStylePlaceholder(db, dict, displayName, out string handle);
                aciHandles[aci] = handle;
            }

            // Map every non-xref layer by its ACI colour (true-colour layers map to Normal).
            foreach (DxfLayerTableRecord layer in db.LayerTable)
            {
                if (layer.IsErased || layer.IsDependent)
                {
                    continue;
                }

                string target = layer.TrueColor.HasValue ? normalName : aciNames[layer.ColorIndex];
                layer.PlotStyleName = target;
            }

            // Map every entity in Model, layouts and user blocks: ByLayer stays ByLayer, ByBlock becomes ByBlock,
            // explicit ACI takes its mapped style handle, and true-colour entities take Normal.
            foreach (DxfEntity entity in AllOwnedEntities(db))
            {
                DxfColor color = entity.Color;

                if (color.IsByLayer)
                {
                    CadPropertyEditor.WritePlotStyle(entity, null, null);
                }
                else if (color.IsByBlock)
                {
                    CadPropertyEditor.WritePlotStyle(entity, "1", null);
                }
                else if (color.IsByAci && color.ColorIndex >= 1 && color.ColorIndex <= CadPlotStyleSheet.ColorCount)
                {
                    CadPropertyEditor.WritePlotStyle(entity, null, aciHandles[color.ColorIndex]);
                }
                else
                {
                    CadPropertyEditor.WritePlotStyle(entity, null, normalHandle);
                }
            }

            // Attach the converted .stb stylesheet to all layouts and named page setups.
            foreach (DxfPlotSettings plotSettings in AllPlotSettings(db))
            {
                plotSettings.CurrentStyleSheet = stbFileName;
            }
        }

        internal static string StyleDisplayName(CadPlotStyle style, string fallback)
        {
            if (style != null && !string.IsNullOrWhiteSpace(style.LocalizedName))
            {
                return style.LocalizedName.Trim();
            }

            if (style != null && !string.IsNullOrWhiteSpace(style.Name))
            {
                return style.Name.Trim();
            }

            return string.IsNullOrWhiteSpace(fallback) ? CadPlotStyleSheet.NormalName : fallback.Trim();
        }

        internal static string EnsurePlotStylePlaceholder(
            DxfDatabase db,
            DxfDBDictionary dict,
            string wanted,
            out string handle
        )
        {
            string existing = CadLayerEditor.FindPlotStyle(db, wanted);

            if (existing != null)
            {
                handle = dict.GetAt(existing)?.Handle;
                return existing;
            }

            DxfItem made = dict.Add(wanted, "ACDBPLACEHOLDER", _ => { });
            handle = made.Handle;
            return wanted;
        }

        private static HashSet<string> ReferencedXrefPlotStyleHandles(DxfDatabase db, DxfDBDictionary dict)
        {
            var handles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void KeepName(string styleName)
            {
                if (string.IsNullOrEmpty(styleName))
                {
                    return;
                }

                string found = CadLayerEditor.FindPlotStyle(db, styleName);
                string handle = found != null ? dict.GetAt(found)?.Handle : null;

                if (!string.IsNullOrEmpty(handle))
                {
                    handles.Add(handle);
                }
            }

            List<DxfViewport> viewports = null;

            foreach (DxfLayerTableRecord layer in db.LayerTable)
            {
                if (layer.IsErased || !layer.IsDependent)
                {
                    continue;
                }

                string raw = layer.Item?.File.ValueOf(layer.Item, 390)?.Trim();

                if (!string.IsNullOrEmpty(raw))
                {
                    handles.Add(raw);
                }

                KeepName(layer.PlotStyleName);
                viewports = viewports ?? AllPaperViewports(db).ToList();

                foreach (DxfViewport viewport in viewports)
                {
                    KeepName(layer.GetViewportOverrides(viewport).PlotStyleName);
                }
            }

            foreach (DxfBlockTableRecord block in db.BlockTable)
            {
                if (block.IsErased || (!block.IsFromExternalReference && !block.IsFromOverlayReference))
                {
                    continue;
                }

                foreach (DxfEntity entity in block)
                {
                    if (entity.IsErased)
                    {
                        continue;
                    }

                    string raw = entity.Item?.File.CommonValueOf(entity.Item, 390)?.Trim();

                    if (!string.IsNullOrEmpty(raw))
                    {
                        handles.Add(raw);
                    }
                }
            }

            return handles;
        }

        private static IEnumerable<DxfEntity> AllOwnedEntities(DxfDatabase db)
        {
            foreach (DxfBlockTableRecord block in db.BlockTable)
            {
                if (block.IsErased || block.IsFromExternalReference || block.IsFromOverlayReference)
                {
                    continue;
                }

                foreach (DxfEntity entity in block)
                {
                    if (!entity.IsErased)
                    {
                        yield return entity;
                    }
                }
            }
        }

        private static IEnumerable<DxfViewport> AllPaperViewports(DxfDatabase db)
        {
            foreach (DxfBlockTableRecord block in db.BlockTable)
            {
                if (
                    block.IsErased
                    || block.IsFromExternalReference
                    || block.IsFromOverlayReference
                    || !block.IsLayout
                    || string.Equals(block.Name, DxfBlockTableRecord.ModelSpace, StringComparison.OrdinalIgnoreCase)
                )
                {
                    continue;
                }

                foreach (DxfEntity entity in block)
                {
                    if (!entity.IsErased && entity is DxfViewport viewport)
                    {
                        yield return viewport;
                    }
                }
            }
        }

        private static IEnumerable<DxfPlotSettings> AllPlotSettings(DxfDatabase db)
        {
            if (db.LayoutDictionary != null)
            {
                foreach (DxfDBDictionaryEntry entry in db.LayoutDictionary)
                {
                    if (entry.Value is DxfLayout layout && !layout.IsErased)
                    {
                        yield return layout;
                    }
                }
            }

            if (db.PlotSettingsDictionary != null)
            {
                foreach (DxfDBDictionaryEntry entry in db.PlotSettingsDictionary)
                {
                    if (entry.Value is DxfPlotSettings settings && !settings.IsErased)
                    {
                        yield return settings;
                    }
                }
            }
        }

        private static string DefaultPlotStyleDirectory(CadCommandContext c, string resolvedPath)
        {
            if (!string.IsNullOrEmpty(resolvedPath))
            {
                return Path.GetDirectoryName(Path.GetFullPath(resolvedPath));
            }

            if (!string.IsNullOrWhiteSpace(c.Document.PlotStyleFolder))
            {
                return c.Document.PlotStyleFolder;
            }

            if (c.Document.HasFile && !string.IsNullOrEmpty(c.Document.FileName))
            {
                return Path.GetDirectoryName(Path.GetFullPath(c.Document.FileName));
            }

            return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        private static bool TryLoadPlotStyleTable(
            CadCommandContext c,
            string typed,
            string defaultExtension,
            out CadPlotStyleSheet sheet,
            out string resolvedPath,
            out string error
        )
        {
            sheet = null;
            resolvedPath = null;
            error = null;

            try
            {
                string withExt = string.IsNullOrEmpty(Path.GetExtension(typed)) ? typed + defaultExtension : typed;
                var candidates = new List<string>();

                if (Path.IsPathRooted(typed))
                {
                    candidates.Add(typed);

                    if (!string.Equals(withExt, typed, StringComparison.Ordinal))
                    {
                        candidates.Add(withExt);
                    }
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(c.Document.PlotStyleFolder))
                    {
                        candidates.Add(Path.Combine(c.Document.PlotStyleFolder, typed));
                        candidates.Add(Path.Combine(c.Document.PlotStyleFolder, withExt));
                    }

                    if (c.Document.HasFile && !string.IsNullOrEmpty(c.Document.FileName))
                    {
                        string docDir = Path.GetDirectoryName(Path.GetFullPath(c.Document.FileName));

                        if (!string.IsNullOrEmpty(docDir))
                        {
                            candidates.Add(Path.Combine(docDir, typed));
                            candidates.Add(Path.Combine(docDir, withExt));
                        }
                    }

                    candidates.Add(Path.GetFullPath(typed));
                    candidates.Add(Path.GetFullPath(withExt));
                }

                foreach (string candidate in candidates)
                {
                    if (CadShareProbe.Shared.Answers(candidate, CadShareProbe.CommandWait) && File.Exists(candidate))
                    {
                        resolvedPath = Path.GetFullPath(candidate);
                        sheet = CadPlotStyleSheet.Load(resolvedPath);
                        return true;
                    }
                }

                if (!Path.IsPathRooted(typed))
                {
                    CadPlotStyleSheet builtIn = CadPlotStyleFolder.Load(c.Document.PlotStyleFolder, withExt);

                    if (builtIn != null)
                    {
                        sheet = builtIn;
                        return true;
                    }
                }
            }
            catch (Exception exception)
                when (exception is InvalidDataException
                    || exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                error = exception.Message;
                return false;
            }

            error = CadTexts.Format("cmd.common.file-not-found", typed);
            return false;
        }
    }
}
