using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// Template and SAveas of LAYOUT and -LAYOUT, as AutoCAD 2021's console asks and answers them (probed with layouts made
    /// in a side database and saved as DXF): Template reads the layouts of a template file in, SAveas writes one to a template.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>The types of LAYOUT Template's Select Template From File dialog, as AutoCAD 2021 lists them.</summary>
        private static readonly string[] TemplateOpenTypes =
        {
            CadTexts.Get("cmd.layout-templates.drawing-template-dwt"),
            "Drawing (*.dwg)",
            "DXF (*.dxf)",
        };

        /// <summary>The types of LAYOUT SAveas's Create Drawing File dialog: a template first, then the DWG and the DXF versions written.</summary>
        private static readonly string[] TemplateSaveTypes = new[] { CadExportJob.Template, CadExportJob.Dwg }
            .Concat(CadExportJob.DxfSaveTypes)
            .ToArray();

        /// <summary>
        /// The layout LAYOUT offers for Set, Rename, Copy, Delete and SAveas: the one shown, or the last active paper layout
        /// where Model is shown (falling back to the default layout tab), matching AutoCAD 2021.
        /// </summary>
        private static string OfferedLayout(CadCommandContext c) =>
            c.Document.CurrentSpace.IsModel ? c.Document.DefaultPaperSpace()?.Name : c.Document.CurrentSpace.Name;

        /// <summary>
        /// LAYOUT Template: "Enter file name:", then "Enter layout name(s) or [?]:". A name with no extension takes .dwt, a file
        /// not there is "&lt;name&gt;": Can't find file.; ? lists "Layout(s) in drawing:" and its layouts and asks again; the
        /// names are parted by commas, may hold wild cards, and a name no layout of the file has is passed over, "The specified
        /// layout(s) were not found in &lt;file&gt;." where none is found and the question asked again; Enter ends the command.
        /// Each layout found comes with its sheet and its entities, in the order of the file's tabs, as the last tabs of the
        /// drawing, named as it is where the drawing has no layout of the name, else Layout3-Plan: the first number N the
        /// drawing has no layout starting with LayoutN. Its layers, linetypes, styles and blocks come with it where the drawing
        /// has none of the name. The layout shown does not change. Nothing is said of the making; the whole is one undo step.
        /// With FILEDIA 1 and a window, the file is chosen in its Select Template From File dialog and the layouts in its
        /// Insert Layout(s) dialog (<see cref="CadInsertLayoutRequest"/>), several at once, the first picked to start with;
        /// Cancel in either brings nothing in.
        /// </summary>
        private static IEnumerable<CadPrompt> LayoutTemplate(CadCommandContext c)
        {
            var job = new CadExportJob(
                CadTexts.Get("cmd.layout-templates.select-template-from-file"),
                TemplateOpenTypes,
                TemplateOpenTypes[0],
                c.Document.HasFile ? c.Document.DrawingFolder + Path.DirectorySeparatorChar : null
            )
            {
                Opens = true,
            };
            bool dialogs = c.Session.FileDialogs && c.Session.Request("LAYOUT", c.Document, job);
            string file;

            if (dialogs)
            {
                if (job.FileName == null)
                {
                    yield break;
                }

                file = job.FileName;
            }
            else
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.common.enter-file-name"));
                string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

                if (typed.Length == 0)
                {
                    yield break;
                }

                file = ResolveTemplate(c, typed);

                if (file == null)
                {
                    string leaf = SafeLeafName(WithDefaultExtension(typed, ".dwt", ".dwt", ".dwg", ".dxf"));
                    c.Write(CadTexts.Format("cmd.common.file-not-found", leaf));
                    yield break;
                }
            }

            DxfDatabase source;

            try
            {
                source = CadDrawingFile.Open(file);
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is FormatException
                    || exception is NotSupportedException
                )
            {
                c.Write(CadTexts.Format("cmd.common.cannot-read", file, exception.Message));
                yield break;
            }

            List<DxfLayout> sheets = source
                .Layouts.Where(l =>
                    !string.Equals(l.LayoutName, "Model", StringComparison.OrdinalIgnoreCase)
                    && l.BlockTableRecord != null
                )
                .ToList();
            List<DxfLayout> chosen = null;
            var request = new CadInsertLayoutRequest(file, sheets.Select(l => l.LayoutName).ToList());

            if (dialogs && c.Session.Request("LAYOUT", c.Document, request))
            {
                chosen = request.IsAccepted
                    ? sheets.Where(l => request.Picked.Contains(l.LayoutName, StringComparer.Ordinal)).ToList()
                    : new List<DxfLayout>();

                if (chosen.Count == 0)
                {
                    yield break;
                }
            }

            while (chosen == null)
            {
                yield return CadPrompt.ForString(
                    CadTexts.Prompt("cmd.layout-templates.enter-layout-name-s-or", "[?]", null)
                );
                string names = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

                if (names.Length == 0)
                {
                    yield break;
                }

                if (names == "?")
                {
                    c.Write(CadTexts.Get("cmd.layout-templates.layout-s-in-drawing"));

                    foreach (DxfLayout sheet in sheets)
                    {
                        c.Write(sheet.LayoutName);
                    }

                    continue;
                }

                List<DxfLayout> found = sheets.Where(l => CadWildcard.IsMatch(l.LayoutName, names, true)).ToList();

                if (found.Count > 0)
                {
                    chosen = found;
                    break;
                }

                c.Write(CadTexts.Format("cmd.layout-templates.the-specified-layout-s-were-not", file));
            }

            var leftOut = new List<string>();
            CadEditResult imported = c.Apply(
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        "Layout template", // not translated: the name of an edit, read by programs
                        null,
                        string.Join(",", chosen.Select(l => l.LayoutName))
                    ),
                },
                s =>
                {
                    var taken = new List<string>(LayoutNames(s.Database));
                    // The write may run more than once: what is said is that of the last run.
                    leftOut.Clear();

                    foreach (DxfLayout sheet in chosen)
                    {
                        string name = TemplateLayoutName(taken, sheet.LayoutName);
                        taken.Add(name);
                        s.Database.CopyWarnings = Array.Empty<string>();
                        ImportLayout(s.Database, source, sheet, name);
                        leftOut.AddRange(s.Database.CopyWarnings.Except(leftOut));
                    }
                }
            );

            if (imported.Succeeded)
            {
                SayLeftOut(c, leftOut);

                foreach (DxfLayout sheet in chosen)
                {
                    SayNotCopied(c, source, sheet.BlockTableRecord, sheet.BlockTableRecord);
                }
            }
        }

        /// <summary>The file a template is typed as: as typed, else from the drawing's folder, a name with no drawing extension given .dwt; null where there is none.</summary>
        private static string ResolveTemplate(CadCommandContext c, string typed)
        {
            if (!IsUsablePathText(typed))
            {
                return null;
            }

            string name = WithDefaultExtension(typed, ".dwt", ".dwt", ".dwg", ".dxf");

            try
            {
                if (FileThere(c, name))
                {
                    return Path.GetFullPath(name);
                }

                string folder = c.Document.DrawingFolder;

                if (!Path.IsPathRooted(name) && !string.IsNullOrEmpty(folder))
                {
                    string inFolder = Path.Combine(folder, name);
                    return FileThere(c, inFolder) ? Path.GetFullPath(inFolder) : null;
                }
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                return null;
            }

            return null;
        }

        /// <summary>Whether typed path text has no characters forbidden in Windows paths (such as &lt; &gt; | " * ?), avoiding unguarded Path exceptions on .NET Framework 4.8.</summary>
        private static bool IsUsablePathText(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            if (path.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            {
                return false;
            }

            for (int i = 0; i < path.Length; i++)
            {
                char ch = path[i];

                if (ch == '<' || ch == '>' || ch == '|' || ch == '"' || ch == '*' || ch == '?')
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Appends <paramref name="defaultExtension"/> unless <paramref name="path"/> already ends with one of <paramref name="knownExtensions"/> (keeps dotted stems like plan.v2 intact).</summary>
        private static string WithDefaultExtension(
            string path,
            string defaultExtension,
            params string[] knownExtensions
        )
        {
            foreach (string known in knownExtensions)
            {
                if (path.EndsWith(known, StringComparison.OrdinalIgnoreCase))
                {
                    return path;
                }
            }

            return path + defaultExtension;
        }

        /// <summary>Gets the file name portion of a path safely, returning the input itself when Path.GetFileName rejects it.</summary>
        private static string SafeLeafName(string path)
        {
            try
            {
                return Path.GetFileName(path);
            }
            catch (ArgumentException)
            {
                return path;
            }
        }

        /// <summary>The names of the drawing's layouts.</summary>
        internal static IEnumerable<string> LayoutNames(DxfDatabase database) =>
            database.Layouts.Select(l => l.LayoutName);

        /// <summary>
        /// The name a layout of a template takes: its own where no layout of the drawing has it, else <c>Layout3-Plan</c>, N the
        /// first number from 1 that no layout's name starts with LayoutN (the next a separator or the end) as AutoCAD 2021 numbers
        /// them: with Layout1, Layout2 and Plan there, a second Plan is Layout3-Plan, and the next Layout1 Layout4-Layout1.
        /// </summary>
        internal static string TemplateLayoutName(IReadOnlyList<string> taken, string wanted)
        {
            if (!taken.Any(n => string.Equals(n, wanted, StringComparison.OrdinalIgnoreCase)))
            {
                return wanted;
            }

            for (int number = 1; ; number++)
            {
                string stem = "Layout" + number.ToString(CultureInfo.InvariantCulture);

                if (
                    !taken.Any(n =>
                        n.StartsWith(stem, StringComparison.OrdinalIgnoreCase)
                        && (n.Length == stem.Length || !char.IsDigit(n[stem.Length]))
                    )
                )
                {
                    return stem + "-" + wanted;
                }
            }
        }

        /// <summary>A layout of the name made of one of another drawing: its page settings, and a copy of every entity of its block, its viewports among them, with the layers, styles and blocks they name.</summary>
        internal static void ImportLayout(DxfDatabase database, DxfDatabase source, DxfLayout from, string name)
        {
            var layout = new DxfLayout { LayoutName = name };
            layout.AddToLayoutDictionary(database, null);
            CopySheet(source, database, from, layout);
        }

        /// <summary>
        /// Copies the page settings and the entities of a layout into a new one: the sheet's own viewport (number 1) is made again,
        /// as a layout of the drawing makes it, not cloned, since a viewport appended to a layout is numbered from 2 and the copy
        /// would show model space across its sheet; the other viewports and entities are cloned. The layers frozen in a viewport
        /// come with it. In a copy within the drawing each viewport, the sheet's own too, takes the overrides of colour,
        /// linetype, lineweight and plot style its original has, not those of transparency; a layout of another drawing takes
        /// no override, as AutoCAD 2021's LAYOUT Copy and Template do.
        /// </summary>
        private static void CopySheet(DxfDatabase source, DxfDatabase target, DxfLayout from, DxfLayout layout)
        {
            layout.CopyFrom(from);
            CadPlotSettings.CopyTransparency(from, layout);
            DxfViewport sheet = from
                .BlockTableRecord.OfType<DxfViewport>()
                .FirstOrDefault(v => !v.IsErased && v.Number == 1);

            DxfViewport made = null;

            if (sheet != null)
            {
                made = layout.Initialize();
                made.UcsIconVisible = sheet.UcsIconVisible;
                made.UcsIconAtOrigin = sheet.UcsIconAtOrigin;
            }

            var entities = from
                .BlockTableRecord.Where(e => !e.IsErased && !(e is DxfViewport v && v.Number == 1))
                .ToList();

            if (entities.Count > 0)
            {
                IReadOnlyList<DxfEntity> copies = source.WblockCloneObjects(entities, layout.BlockTableRecord);

                for (int i = 0; i < entities.Count && i < copies.Count; i++)
                {
                    if (entities[i] is DxfViewport original && copies[i] is DxfViewport copy)
                    {
                        CarryFrozen(target, original, copy);
                    }
                }

                if (ReferenceEquals(source, target))
                {
                    CarryOverrides(source, entities, copies);
                    CadArrays.ReassociateCopies(target, layout.BlockTableRecord, entities, copies);
                }
            }

            // After the entities, whose clone brings the layers they are on into another drawing.
            if (made != null)
            {
                CarryFrozen(target, sheet, made);

                if (ReferenceEquals(source, target))
                {
                    CarryOverrides(source, new[] { sheet }, new[] { made });
                }
            }
        }

        /// <summary>
        /// Freezes in a viewport copied the layers frozen in its original, those the drawing of the copy has by name: the clone
        /// of a viewport into another drawing does not name them.
        /// </summary>
        private static void CarryFrozen(DxfDatabase target, DxfViewport original, DxfViewport copy)
        {
            var frozen = original
                .GetFrozenLayers()
                .Where(l => target.LayerTable.Has(l.Name))
                .Select(l => target.LayerTable[l.Name])
                .ToList();
            copy.ThawAllLayersInViewport();

            if (frozen.Count > 0)
            {
                copy.FreezeLayersInViewport(frozen);
            }
        }

        /// <summary>
        /// Gives each viewport cloned the overrides of layers its original has: the colour, linetype, lineweight and plot style
        /// a layer keeps for a viewport by the viewport's handle, which the clone, given a handle of its own, would otherwise
        /// show without. The transparency is left behind, as AutoCAD 2021's LAYOUT Copy leaves it.
        /// </summary>
        /// <param name="database">The drawing the originals and the copies are in.</param>
        /// <param name="originals">The entities cloned.</param>
        /// <param name="copies">Their clones, in the same order.</param>
        private static void CarryOverrides(
            DxfDatabase database,
            IReadOnlyList<DxfEntity> originals,
            IReadOnlyList<DxfEntity> copies
        )
        {
            List<DxfLayerTableRecord> layers = database.LayerTable.ToList();

            for (int i = 0; i < originals.Count && i < copies.Count; i++)
            {
                if (!(originals[i] is DxfViewport original) || !(copies[i] is DxfViewport copy))
                {
                    continue;
                }

                foreach (DxfLayerTableRecord layer in layers)
                {
                    if (!layer.HasViewportOverrides(original))
                    {
                        continue;
                    }

                    DxfLayerViewportProperties was = layer.GetViewportOverrides(original);
                    DxfLayerViewportProperties now = layer.GetViewportOverrides(copy);

                    if (was.IsColorOverridden)
                    {
                        now.Color = was.Color;
                    }

                    if (was.IsLinetypeOverridden)
                    {
                        now.Linetype = was.Linetype;
                    }

                    if (was.IsLineWeightOverridden)
                    {
                        now.LineWeight = was.LineWeight;
                    }

                    if (was.IsPlotStyleOverridden && !database.PlotStyleMode)
                    {
                        now.PlotStyleName = was.PlotStyleName;
                    }
                }
            }
        }

        /// <summary>
        /// LAYOUT SAveas: "Enter layout to save to template &lt;Layout1&gt;:", then "Enter name of output file:", and the file
        /// written, with nothing said. Model is refused, "May not save Model tab.", a name that is no layout's, Layout "x" does not
        /// exist. The template is the drawing with the one layout kept and no entity in model space, as AutoCAD 2021 writes it,
        /// its layers, linetypes, styles and blocks as they are. A name with no extension takes .dwt; .dwt and .dwg are written as
        /// a DWG of AutoCAD 2018, .dxf as a DXF after the questions DXFOUT asks of its settings; a file of the name is replaced.
        /// With FILEDIA 1 and a window, the file is chosen in its Create Drawing File dialog (a DXF type giving the version, no
        /// questions asked), and a .dwt shows Template Options (<see cref="CadTemplateOptionsRequest"/>): the description is
        /// written into the DWG's template section and MEASUREMENT set as chosen; Cancel writes nothing.
        /// </summary>
        private static IEnumerable<CadPrompt> LayoutSaveAs(CadCommandContext c)
        {
            if (c.Document.RefuseIfDryRun(out string dryRun))
            {
                c.Write(dryRun);
                yield break;
            }

            string offered = OfferedLayout(c);
            yield return CadPrompt.ForString(
                CadTexts.Get("cmd.layout-templates.enter-layout-to-save-to-template"),
                offered
            );
            string typed = Typed(c, offered);
            CadSpace space = FindLayout(c, typed);

            if (space == null || space.IsModel)
            {
                c.Write(
                    space == null
                        ? CadTexts.Format("cmd.layout-templates.layout-does-not-exist", typed)
                        : CadTexts.Get("cmd.layout-templates.may-not-save-model-tab")
                );
                yield break;
            }

            var choice = new SaveChoice { Version = DxfDefault(c.Document.SaveVersion ?? c.Document.Database.Version) };
            var job = new CadExportJob(
                CadTexts.Get("cmd.layout-templates.create-drawing-file"),
                TemplateSaveTypes,
                TemplateSaveTypes[0],
                Path.Combine(c.Document.HasFile ? c.Document.DrawingFolder : string.Empty, space.Name + ".dwt")
            );
            bool dialogs = c.Session.FileDialogs && c.Session.Request("LAYOUT", c.Document, job);
            string file;

            if (dialogs)
            {
                if (job.FileName == null)
                {
                    yield break;
                }

                file = job.FileName;
                choice.Version = CadExportJob.DxfVersionOfType(job.FileType) ?? choice.Version;
            }
            else
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.layout-templates.enter-name-of-output-file"));
                file = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

                if (file.Length == 0)
                {
                    yield break;
                }
            }

            if (!IsUsablePathText(file))
            {
                c.Write(CadTexts.Format("cmd.layout-templates.cannot-write-invalid-file-name", file));
                yield break;
            }

            string extension;

            try
            {
                extension = Path.GetExtension(file);
            }
            catch (ArgumentException)
            {
                c.Write(CadTexts.Format("cmd.layout-templates.cannot-write-invalid-file-name", file));
                yield break;
            }

            if (extension.Length == 0)
            {
                file += ".dwt";
                extension = ".dwt";
            }

            bool dxf = string.Equals(extension, ".dxf", StringComparison.OrdinalIgnoreCase);

            if (
                !dxf
                && !string.Equals(extension, ".dwt", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(extension, ".dwg", StringComparison.OrdinalIgnoreCase)
            )
            {
                c.Write(CadTexts.Format("cmd.layout-templates.a-template-is-saved-as-dwt", extension));
                yield break;
            }

            if (dxf && !dialogs)
            {
                foreach (CadPrompt prompt in DxfSettings(c, choice))
                {
                    yield return prompt;
                }

                if (choice.Version == null)
                {
                    yield break;
                }
            }

            string resolved = c.Document.HasFile ? CadDataSource.Resolve(file, c.Document.DrawingFolder) : file;

            if (resolved == null || !TryFullPath(resolved, out _))
            {
                c.Write(CadTexts.Format("cmd.layout-templates.cannot-write-invalid-file-name", file));
                yield break;
            }

            file = resolved;

            // A .dwt chosen in the dialog: Template Options, its description and measurement; Cancel writes nothing.
            CadTemplateOptionsRequest options = null;

            if (dialogs && string.Equals(extension, ".dwt", StringComparison.OrdinalIgnoreCase))
            {
                options = new CadTemplateOptionsRequest(
                    file,
                    c.Document.Database.Measurement == DxfMeasurementValue.Metric
                );

                if (c.Session.Request("LAYOUT", c.Document, options) && !options.IsAccepted)
                {
                    yield break;
                }
            }

            try
            {
                DxfDatabase template;

                using (c.Document.MinimizedForOutput())
                {
                    template = TemplateOf(c.Document.Database, space.Layout.LayoutName);
                }

                if (options != null && options.IsAccepted)
                {
                    template.Measurement = options.IsMetric ? DxfMeasurementValue.Metric : DxfMeasurementValue.English;
                }

                if (dxf)
                {
                    foreach (string sentence in template.Save(Path.GetFullPath(file), choice.Version))
                    {
                        c.Write(sentence);
                    }
                }
                else
                {
                    byte[] bytes = DwgWriter.ToDwg(
                        template,
                        DwgWriter.DefaultVersion,
                        out IDictionary<string, int> left,
                        null,
                        options != null && options.IsAccepted ? options.Description : null
                    );
                    CadSettingsFile.ReplacingBytes(Path.GetFullPath(file), bytes);

                    if (left.Count > 0)
                    {
                        c.Write(
                            CadTexts.Format(
                                "cmd.layout-templates.left-out-of-the-dwg",
                                string.Join(
                                    ", ",
                                    left.OrderBy(p => p.Key, StringComparer.Ordinal)
                                        .Select(p => p.Key + " " + p.Value.ToString(CultureInfo.InvariantCulture))
                                )
                            )
                        );
                    }
                }
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                c.Write(CadTexts.Format("cmd.common.cannot-save", file, exception.Message));
            }
        }

        /// <summary>A copy of a drawing with one layout kept and nothing in model space, as the template of that layout: the drawing as it is, read again, the other layouts and their blocks taken out and every entity of model space erased, unless <paramref name="keepModelSpace"/> keeps them (a new sheet of a sheet set is made so, as AutoCAD makes it).</summary>
        internal static DxfDatabase TemplateOf(DxfDatabase database, string layoutName, bool keepModelSpace = false)
        {
            DxfDatabase copy = CadDrawingFile.StateOf(database);

            // The one that holds *Paper_Space last: deleted, it takes the place of the layout that follows it, which is the one kept.
            foreach (
                DxfLayout other in copy
                    .Layouts.Where(l =>
                        !string.Equals(l.LayoutName, "Model", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(l.LayoutName, layoutName, StringComparison.Ordinal)
                    )
                    .OrderBy(l =>
                        string.Equals(
                            l.BlockTableRecord?.Name,
                            DxfBlockTableRecord.PaperSpace,
                            StringComparison.OrdinalIgnoreCase
                        )
                            ? 1
                            : 0
                    )
                    .ToList()
            )
            {
                RemoveLayout(copy, other);
            }

            if (!keepModelSpace)
            {
                foreach (DxfEntity entity in copy.ModelSpace)
                {
                    entity.Erase();
                }
            }

            return copy;
        }
    }
}
