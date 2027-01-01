using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>
    /// How a layout is set up, as <see cref="CadLayouts"/> reads it: the sheet, what is plotted, the scale and the plot style.
    /// A layout of an A3 sheet plotted at 1:50 reads as paper <c>ISO A3</c>, 420 by 297, scale <c>1:50</c>.
    /// </summary>
    public sealed class CadLayoutInfo
    {
        internal CadLayoutInfo(
            string name,
            bool isModel,
            string paper,
            double width,
            double height,
            bool landscape,
            string units,
            string area,
            string scale,
            string plotStyle,
            int viewports
        )
        {
            Name = name;
            IsModel = isModel;
            Paper = paper;
            Width = width;
            Height = height;
            Landscape = landscape;
            Units = units;
            Area = area;
            Scale = scale;
            PlotStyle = plotStyle;
            Viewports = viewports;
        }

        /// <summary>Gets the name of the layout: <c>Model</c> or the name on its tab.</summary>
        public string Name { get; }

        /// <summary>Gets whether it is model space.</summary>
        public bool IsModel { get; }

        /// <summary>Gets the name of the sheet, as <c>ISO A3</c>.</summary>
        public string Paper { get; }

        /// <summary>Gets the width of the sheet as plotted, in millimetres: 420 for A3 on its side.</summary>
        public double Width { get; }

        /// <summary>Gets the height of the sheet as plotted, in millimetres: 297 for A3 on its side.</summary>
        public double Height { get; }

        /// <summary>Gets whether the long side of the sheet runs across.</summary>
        public bool Landscape { get; }

        /// <summary>Gets the unit of the sheet: <c>mm</c>, or <c>in</c> or <c>px</c> for a drawing from another program.</summary>
        public string Units { get; }

        /// <summary>Gets what is plotted: <c>layout</c>, <c>extents</c>, <c>display</c>, <c>limits</c>, <c>window</c> or <c>view</c>.</summary>
        public string Area { get; }

        /// <summary>Gets the scale as <c>1:50</c> or <c>2:1</c> (paper to drawing); null where the plot is fitted to the sheet.</summary>
        public string Scale { get; }

        /// <summary>Gets the plot style table by the name of its file, as <c>monochrome.ctb</c>; empty for none.</summary>
        public string PlotStyle { get; }

        /// <summary>Gets how many viewports the layout shows model space through; the one of the sheet itself is not counted. 0 for model space.</summary>
        public int Viewports { get; }

        /// <summary>Writes the setup as one JSON object, its members in a fixed order: the text the remote channel and the Python package read.</summary>
        /// <returns>The JSON text.</returns>
        public string ToJson() => RemoteJson.Write(ToObject());

        internal JsonObject ToObject() =>
            new JsonObject()
                .Set("name", Name)
                .Set("model", IsModel)
                .Set("paper", Paper)
                .Set("width", Width)
                .Set("height", Height)
                .Set("landscape", Landscape)
                .Set("units", Units)
                .Set("area", Area)
                .Set("scale", Scale)
                .Set("plotStyle", PlotStyle)
                .Set("viewports", (long)Viewports);
    }

    /// <summary>
    /// Makes layouts and sets them up from code: a new layout on a sheet, its page setup (sheet, turn, what is plotted, scale and
    /// plot style) and viewports at a scale, the work of LAYOUT New, the page setup and MVIEW with a scale given. Each call is
    /// one undo step. A script that lays a sheet out, the Python package and the remote channel use it.
    /// </summary>
    public static class CadLayouts
    {
        private static readonly Regex Ratio = new Regex(
            @"^(\d+(?:\.\d+)?)\s*:\s*(\d+(?:\.\d+)?)$",
            RegexOptions.CultureInvariant
        );

        private static readonly Regex Number = new Regex(@"^\d+(?:\.\d+)?$", RegexOptions.CultureInvariant);

        /// <summary>Reads how every layout of a drawing is set up, model space first, then the tabs in their order.</summary>
        /// <param name="document">The drawing.</param>
        /// <returns>One entry for each space.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public static IReadOnlyList<CadLayoutInfo> List(CadDocument document)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            return document.Spaces.Select(space => Describe(document, space)).ToList();
        }

        /// <summary>
        /// Adds a layout and sets its sheet, as LAYOUT New and the page setup do: the sheet of the paper given on its side or turned,
        /// what is plotted the layout itself at 1:1. It is not made the layout shown. One undo step.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="name">The name of the tab: not <c>Model</c>, not one the drawing has (letters of either case the same), without any of <c>&lt; &gt; / \ " : ; ? * | , = `</c>.</param>
        /// <param name="paper">
        /// The sheet, as <c>ISO A3</c>, <c>ISO_A3</c> or <c>A3</c> (see <see cref="CadPaper.Standard"/>), taken as it is, plotted
        /// 1 unit to 1 mm. Null gives the drawing's own: ISO A3, and in an imperial drawing (MEASUREMENT 0) ANSI A, 11 by 8.5
        /// inches, 1 unit to 1 inch, as LAYOUT New does.
        /// </param>
        /// <param name="landscape">True for the long side across, false for the sheet turned.</param>
        /// <returns>How the new layout is set up.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing or the name is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the name does not fit or the sheet is not one the plotter lists.</exception>
        public static CadLayoutInfo Add(CadDocument document, string name, string paper, bool landscape)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            string label = name.Trim();

            if (WhyNotName(document, label) is string why)
            {
                throw new ArgumentException(why);
            }

            CadPaper sheet = paper == null ? DefaultPaper(document) : Paper(paper);
            bool inches = paper == null && CadLayoutWizard.IsImperial(document);
            bool own = !document.IsInGroup;

            // Inside a group of the caller the failure takes back what this call made, and the caller's own edits stay.
            CadGroupMark mark = own ? null : document.MarkGroup();
            document.BeginGroup("LAYOUT");

            try
            {
                CadEditResult added = document.ApplyEdit(
                    "LAYOUT",
                    new[]
                    {
                        // The layout draws its own sheet: no list drawn is drawn again, and model space is not touched.
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "New layout", null, label) // not translated: the name of an edit, read by programs
                        {
                            ChangesLayouts = true,
                        },
                    },
                    s => CadCommands.AddLayout(s.Database, label)
                );

                if (!added.Succeeded)
                {
                    throw new InvalidOperationException(added.Message);
                }

                CadSpace space = Find(document, label);
                CadPlotSettings settings = CadPlotSettings.Read(document, space);
                settings.Paper = sheet;
                settings.Landscape = landscape;
                settings.Area = CadPlotArea.Layout;
                settings.FitToPaper = false;
                settings.PaperUnits = 1.0;
                settings.DrawingUnits = 1.0;

                if (inches)
                {
                    SetInchSheet(settings);
                    settings.Landscape = landscape;
                }

                Written(settings.ApplyTo(document, space));
            }
            catch
            {
                if (own)
                {
                    document.CancelGroup();
                }
                else
                {
                    document.BackTo(mark);

                    if (document.IsInGroup)
                    {
                        document.EndGroup();
                    }
                }

                throw;
            }

            document.EndGroup();
            return Describe(document, Find(document, label));
        }

        /// <summary>The sheet of a layout made with no paper named: ANSI A in an imperial drawing, else ISO A3.</summary>
        internal static CadPaper DefaultPaper(CadDocument document) =>
            CadLayoutWizard.IsImperial(document) ? Paper("ANSI A") : CadPaper.Default;

        // The sheet AutoCAD 2021 gives a new layout of an imperial drawing: ANSI A, 11 by 8.5 inches, its scale in inches.
        internal static void SetInchSheet(CadPlotSettings settings)
        {
            settings.Paper = Paper("ANSI A");
            settings.Landscape = true;
            settings.Area = CadPlotArea.Layout;
            settings.FitToPaper = false;
            settings.PaperUnitsKind = DxfPlotPaperUnit.Inches;
            settings.PaperUnits = 25.4;
            settings.DrawingUnits = 1.0;
        }

        /// <summary>Why a new layout cannot take a name, in the words <see cref="Add"/> refuses it with; null where it can.</summary>
        internal static string WhyNotName(CadDocument document, string name)
        {
            string label = (name ?? string.Empty).Trim();

            if (
                label.Length == 0
                || label.Length > 255
                || label.IndexOfAny(CadCommands.LayoutBadCharacters.ToCharArray()) >= 0
                || label.Any(char.IsControl)
            )
            {
                return CadTexts.Format("error.layouts.a-layout-needs-a-name-of", CadCommands.LayoutBadCharacters, name);
            }

            return document.Spaces.Any(s => string.Equals(s.Name, label, StringComparison.OrdinalIgnoreCase))
                ? CadTexts.Format("error.layouts.the-drawing-has-a-layout-named", label)
                : null;
        }

        /// <summary>
        /// Moves a layout tab before another layout, or to the end when <paramref name="before"/> is null, as dragging a tab or
        /// Move or Copy does. Writes consecutive <see cref="DxfLayout.TabOrder"/> values (1..N; Model stays 0) in one undo step
        /// named <c>TABORDER</c>.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="name">The layout to move; not <c>Model</c>.</param>
        /// <param name="before">The layout to place it before, or null to move it to the end; not <c>Model</c>.</param>
        /// <returns>Every space in its new tab order.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> or <paramref name="name"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when <paramref name="name"/> or <paramref name="before"/> is Model or is not a layout of the drawing.</exception>
        public static IReadOnlyList<CadLayoutInfo> Move(CadDocument document, string name, string before)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            return Move(document, new[] { name }, before);
        }

        /// <summary>
        /// Moves one or more layout tabs before another layout, or to the end when <paramref name="before"/> is null, keeping
        /// the moved tabs in their relative tab order. One undo step named <c>TABORDER</c>; no step when the order is unchanged.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="names">The layouts to move; none may be <c>Model</c>.</param>
        /// <param name="before">The layout to place them before, or null to move them to the end; not <c>Model</c>.</param>
        /// <returns>Every space in its new tab order.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> or <paramref name="names"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when <paramref name="names"/> is empty, names Model, or names a layout the drawing lacks.</exception>
        public static IReadOnlyList<CadLayoutInfo> Move(CadDocument document, IEnumerable<string> names, string before)
        {
            Written(TryMove(document, names, before));
            return List(document);
        }

        /// <summary>Moves one or more layout tabs in one <c>TABORDER</c> undo step, returning refusal on a read-only drawing.</summary>
        internal static CadEditResult TryMove(CadDocument document, IEnumerable<string> names, string before)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (names == null)
            {
                throw new ArgumentNullException(nameof(names));
            }

            List<DxfLayout> all = OrderedLayouts(document);
            List<DxfLayout> moving = ResolveLayouts(document, all, names, "move");
            DxfLayout target = before == null ? null : ResolveTargetLayout(document, before);

            var movingSet = new HashSet<DxfLayout>(moving);
            List<DxfLayout> remaining = all.Where(l => !movingSet.Contains(l)).ToList();
            int insertAt = InsertionIndex(all, remaining, target);
            remaining.InsertRange(insertAt, moving);

            bool unchanged = remaining.Count == all.Count;

            for (int i = 0; unchanged && i < remaining.Count; i++)
            {
                if (!ReferenceEquals(remaining[i], all[i]) || remaining[i].TabOrder != i + 1)
                {
                    unchanged = false;
                }
            }

            if (unchanged)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            return document.ApplyEdit(
                "TABORDER",
                new[]
                {
                    // Only the order of the tabs changes: nothing is drawn again.
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Reorder layouts", null, null) // not translated: the name of an edit, read by programs
                    {
                        ChangesLayouts = true,
                    },
                },
                s => WriteTabOrders(remaining)
            );
        }

        /// <summary>
        /// Copies one or more layouts (named <c>Layout1 (2)</c>, <c>(3)</c>, as AutoCAD's Move or Copy and LAYOUT Copy name them)
        /// and places the copies before <paramref name="before"/>, or at the end when null, in one undo step named <c>LAYOUT</c>.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="names">The layouts to copy; none may be <c>Model</c>.</param>
        /// <param name="before">The layout to place the copies before, or null for the end; not <c>Model</c>.</param>
        /// <returns>The new layouts created, in tab order.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> or <paramref name="names"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when <paramref name="names"/> is empty, names Model, or names a layout the drawing lacks.</exception>
        public static IReadOnlyList<CadLayoutInfo> Copy(CadDocument document, IEnumerable<string> names, string before)
        {
            Written(TryCopy(document, names, before, out List<KeyValuePair<string, string>> copiedPairs));
            return copiedPairs.Select(p => Describe(document, Find(document, p.Value))).ToList();
        }

        /// <summary>Copies one or more layout tabs before <paramref name="before"/> in one <c>LAYOUT</c> undo step, returning source/copy name pairs in tab order.</summary>
        internal static CadEditResult TryCopy(
            CadDocument document,
            IEnumerable<string> names,
            string before,
            out List<KeyValuePair<string, string>> copiedPairs
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (names == null)
            {
                throw new ArgumentNullException(nameof(names));
            }

            List<DxfLayout> all = OrderedLayouts(document);
            List<DxfLayout> sources = ResolveLayouts(document, all, names, "copy");
            DxfLayout target = before == null ? null : ResolveTargetLayout(document, before);
            int insertAt = target == null ? all.Count : all.IndexOf(target);

            if (insertAt < 0)
            {
                insertAt = all.Count;
            }

            var made = new List<KeyValuePair<string, string>>(sources.Count);
            CadEditResult result = document.ApplyEdit(
                "LAYOUT",
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        "Copy layout", // not translated: the name of an edit, read by programs
                        string.Join(", ", sources.Select(l => l.LayoutName)),
                        null
                    )
                    {
                        ChangesLayouts = true,
                    },
                },
                s =>
                {
                    var created = new List<DxfLayout>(sources.Count);

                    foreach (DxfLayout source in sources)
                    {
                        string sourceName = source.LayoutName;
                        string copyName = CadCommands.NextCopyLayoutName(s.Database, sourceName);
                        created.Add(CadCommands.CopyLayout(s.Database, source, copyName));
                        made.Add(new KeyValuePair<string, string>(sourceName, copyName));
                    }

                    var ordered = new List<DxfLayout>(all);
                    ordered.InsertRange(insertAt, created);
                    WriteTabOrders(ordered);
                }
            );
            copiedPairs = result.Succeeded ? made : new List<KeyValuePair<string, string>>();
            return result;
        }

        /// <summary>
        /// Deletes one or more layouts in one undo step named <c>LAYOUT</c>. Layouts not holding <c>*Paper_Space</c> are
        /// removed first so <c>*Paper_Space</c> moves straight to a surviving sheet; when the last remaining sheet goes,
        /// <see cref="CadCommands.RemoveLayout"/> leaves a new replacement <c>LayoutN</c> as <c>LAYOUT Delete</c> does.
        /// </summary>
        internal static CadEditResult DeleteLayouts(CadDocument document, IReadOnlyList<string> names)
        {
            List<DxfLayout> all = OrderedLayouts(document);
            List<DxfLayout> targets = ResolveLayouts(document, all, names, "delete");
            string[] targetNames = targets.Select(l => l.LayoutName).ToArray();

            // Delete non-*Paper_Space layouts first so *Paper_Space hands off directly to a remaining layout.
            List<DxfLayout> ordered = targets
                .OrderBy(l =>
                    string.Equals(
                        l.BlockTableRecord?.Name,
                        DxfBlockTableRecord.PaperSpace,
                        StringComparison.OrdinalIgnoreCase
                    )
                        ? 1
                        : 0
                )
                .ThenBy(l => l.TabOrder)
                .ThenBy(l => l.LayoutName, StringComparer.Ordinal)
                .ToList();
            CadEditRecord[] records = targetNames
                .Select(n => new CadEditRecord(CadEditRecordKind.TableChanged, null, "Delete layout", n, null) // not translated: the name of an edit, read by programs
                {
                    ChangesLayouts = true,
                })
                .ToArray();
            CadEditResult result = document.ApplyEdit("LAYOUT", records, s =>
            {
                foreach (DxfLayout layout in ordered)
                {
                    CadCommands.RemoveLayout(s.Database, layout);
                }

                List<DxfLayout> left = s
                    .Database.Layouts.Where(l =>
                        !l.IsErased && !string.Equals(l.LayoutName, "Model", StringComparison.OrdinalIgnoreCase)
                    )
                    .OrderBy(l => l.TabOrder)
                    .ThenBy(l => l.LayoutName, StringComparer.Ordinal)
                    .ToList();

                if (left.Count > 0)
                {
                    WriteTabOrders(left);
                }
            });

            return result;
        }

        private static List<DxfLayout> OrderedLayouts(CadDocument document) =>
            document.Spaces.Where(s => !s.IsModel && s.Layout != null).Select(s => s.Layout).ToList();

        private static List<DxfLayout> ResolveLayouts(
            CadDocument document,
            List<DxfLayout> all,
            IEnumerable<string> names,
            string verb
        )
        {
            var wanted = new HashSet<DxfLayout>();

            foreach (string name in names)
            {
                CadSpace space = Find(document, name);

                if (space.IsModel || space.Layout == null)
                {
                    throw new ArgumentException("May not " + verb + " Model tab.");
                }

                wanted.Add(space.Layout);
            }

            if (wanted.Count == 0)
            {
                throw new ArgumentException("At least one layout is needed to " + verb + ".");
            }

            return all.Where(wanted.Contains).ToList();
        }

        private static DxfLayout ResolveTargetLayout(CadDocument document, string before)
        {
            CadSpace space = Find(document, before);

            if (space.IsModel || space.Layout == null)
            {
                throw new ArgumentException("A layout cannot be placed before Model.");
            }

            return space.Layout;
        }

        private static int InsertionIndex(List<DxfLayout> all, List<DxfLayout> remaining, DxfLayout target)
        {
            if (target == null)
            {
                return remaining.Count;
            }

            int inRemaining = remaining.IndexOf(target);

            if (inRemaining >= 0)
            {
                return inRemaining;
            }

            int start = all.IndexOf(target);

            if (start >= 0)
            {
                for (int i = start + 1; i < all.Count; i++)
                {
                    int next = remaining.IndexOf(all[i]);

                    if (next >= 0)
                    {
                        return next;
                    }
                }
            }

            return remaining.Count;
        }

        internal static void WriteTabOrders(IReadOnlyList<DxfLayout> layouts)
        {
            for (int i = 0; i < layouts.Count; i++)
            {
                SetTabOrder(layouts[i], i + 1);
            }
        }

        /// <summary>
        /// The indices of an object's groups inside one subclass (after its group 100 marker and before the next one or
        /// the first 1001), skipping groups inside 102 braces; <paramref name="markerIndex"/> is the index of the
        /// marker, or -1 when the subclass is missing.
        /// </summary>
        internal static List<int> SubclassGroups(
            IReadOnlyList<DxfTypedValue> groups,
            string subclass,
            out int markerIndex
        )
        {
            var indices = new List<int>();
            bool braced = false;
            bool inside = false;
            markerIndex = -1;

            for (int i = 0; i < groups.Count; i++)
            {
                DxfTypedValue group = groups[i];

                if (group.TypeCode == 1001)
                {
                    break;
                }

                if (group.TypeCode == 102)
                {
                    braced = group.Value.Trim().StartsWith("{", StringComparison.Ordinal);
                }
                else if (!braced && group.TypeCode == 100)
                {
                    if (inside)
                    {
                        break;
                    }

                    if (string.Equals(group.Value.Trim(), subclass, StringComparison.Ordinal))
                    {
                        inside = true;
                        markerIndex = i;
                    }
                }
                else if (!braced && inside)
                {
                    indices.Add(i);
                }
            }

            return indices;
        }

        /// <summary>
        /// Updates existing DXF groups in <paramref name="layout"/>'s <c>AcDbLayout</c> subclass and inserts any
        /// missing groups right after the last group whose code appears in <paramref name="insertAfterCodes"/>.
        /// </summary>
        internal static void SetLayoutSubclassGroups(
            DxfLayout layout,
            IReadOnlyList<KeyValuePair<int, string>> updates,
            params int[] insertAfterCodes
        ) => SetSubclassGroups(layout, "AcDbLayout", updates, insertAfterCodes);

        /// <summary>
        /// Updates existing DXF groups in <paramref name="target"/>'s <paramref name="subclass"/> and inserts any
        /// missing groups right after the last group whose code appears in <paramref name="insertAfterCodes"/>.
        /// </summary>
        internal static void SetSubclassGroups(
            DxfDBObject target,
            string subclass,
            IReadOnlyList<KeyValuePair<int, string>> updates,
            params int[] insertAfterCodes
        )
        {
            DxfItem item = target?.Item;

            if (item?.File == null || updates == null || updates.Count == 0)
            {
                return;
            }

            DxfFile file = item.File;
            IReadOnlyList<DxfTypedValue> groups = file.GroupsOf(item);
            List<int> indices = SubclassGroups(groups, subclass, out int markerIndex);

            if (markerIndex < 0)
            {
                return;
            }

            var missing = new List<KeyValuePair<int, string>>();

            foreach (KeyValuePair<int, string> pair in updates)
            {
                bool found = false;

                foreach (int i in indices)
                {
                    if (groups[i].TypeCode == pair.Key)
                    {
                        file.SetValueAt(item, i, pair.Value);
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    missing.Add(pair);
                }
            }

            if (missing.Count == 0)
            {
                return;
            }

            groups = file.GroupsOf(item);
            indices = SubclassGroups(groups, subclass, out markerIndex);
            int insertAfter = markerIndex;

            foreach (int i in indices)
            {
                if (Array.IndexOf(insertAfterCodes, groups[i].TypeCode) >= 0)
                {
                    insertAfter = i;
                }
            }

            int start = markerIndex + 1;
            List<DxfTypedValue> tail = file.TailOf(item, start);
            int insertAt = insertAfter >= start ? Math.Min(insertAfter - start + 1, tail.Count) : 0;
            var updated = new List<KeyValuePair<int, string>>(tail.Count + missing.Count);

            for (int i = 0; i < tail.Count; i++)
            {
                updated.Add(new KeyValuePair<int, string>(tail[i].TypeCode, tail[i].Value));
            }

            updated.InsertRange(insertAt, missing);
            file.ReplaceTail(item, start, updated);
        }

        /// <summary>Writes group 71 of a layout's <c>AcDbLayout</c> subclass (its TabOrder), matching <see cref="DxfLayout.TabOrder"/>.</summary>
        internal static void SetTabOrder(DxfLayout layout, int order) =>
            SetLayoutSubclassGroups(
                layout,
                new[] { new KeyValuePair<int, string>(71, order.ToString(CultureInfo.InvariantCulture)) },
                1,
                70
            );

        private const string AnnoAllVisibleApp = "AcadAnnoAV";

        /// <summary>
        /// Gets the per-space <c>ANNOALLVISIBLE</c> flag matching AutoCAD 2021: Model Space reads
        /// <see cref="DxfDatabase.AnnoAllVisible"/> (default <c>true</c>); a Paper Space layout reads XDATA
        /// <c>AcadAnnoAV</c> group <c>1070</c> on its <see cref="DxfLayout"/> (default <c>false</c> when absent).
        /// </summary>
        internal static bool AnnoAllVisibleOf(DxfDatabase database, DxfLayout layout)
        {
            if (layout == null || layout.ModelType)
            {
                return database == null || database.AnnoAllVisible;
            }

            try
            {
                IReadOnlyList<DxfTypedValue> xdata = layout.GetXDataForApplication(AnnoAllVisibleApp);

                if (xdata != null)
                {
                    foreach (DxfTypedValue group in xdata)
                    {
                        if (
                            group.TypeCode == 1070
                            && int.TryParse(
                                group.Value?.Trim(),
                                NumberStyles.Integer,
                                CultureInfo.InvariantCulture,
                                out int flag
                            )
                        )
                        {
                            return flag != 0;
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Fall back to Paper Space default (0).
            }

            return false;
        }

        /// <summary>Gets the per-space <c>ANNOALLVISIBLE</c> flag for <paramref name="space"/> in <paramref name="document"/>.</summary>
        internal static bool AnnoAllVisibleOf(CadDocument document, CadSpace space)
        {
            if (document == null)
            {
                return true;
            }

            if (space == null || space.IsModel)
            {
                return CadCommands.CanWriteDictionaryVariable(document.Database)
                    ? document.Database.AnnoAllVisible
                    : document.FallbackModelAnnoAllVisible;
            }

            DxfLayout layout = space.Layout ?? CadPlotSettings.LayoutOf(document, space);
            return AnnoAllVisibleOf(document.Database, layout);
        }

        /// <summary>
        /// Sets the per-space <c>ANNOALLVISIBLE</c> flag matching AutoCAD 2021: Model Space writes
        /// <see cref="DxfDatabase.AnnoAllVisible"/>; a Paper Space layout writes XDATA <c>AcadAnnoAV</c>
        /// (<c>1070 = 1</c>) when on and removes it when off.
        /// </summary>
        internal static void SetAnnoAllVisible(DxfDatabase database, DxfLayout layout, bool on)
        {
            if (layout == null || layout.ModelType)
            {
                if (database != null && CadCommands.CanWriteDictionaryVariable(database))
                {
                    database.AnnoAllVisible = on;
                }

                return;
            }

            if (on)
            {
                layout.WriteXData(
                    new[] { new DxfTypedValue(1001, AnnoAllVisibleApp), new DxfTypedValue(1070, "1") },
                    false
                );
            }
            else if (layout.GetXDataForApplication(AnnoAllVisibleApp) != null)
            {
                layout.WriteXData(new[] { new DxfTypedValue(1001, AnnoAllVisibleApp) }, false);
            }
        }

        /// <summary>Sets the per-space <c>ANNOALLVISIBLE</c> flag for <paramref name="space"/> in <paramref name="document"/>.</summary>
        internal static void SetAnnoAllVisible(CadDocument document, CadSpace space, bool on)
        {
            if (document == null)
            {
                return;
            }

            if (space == null || space.IsModel)
            {
                if (CadCommands.CanWriteDictionaryVariable(document.Database))
                {
                    document.Database.AnnoAllVisible = on;
                }
                else
                {
                    document.FallbackModelAnnoAllVisible = on;
                }

                return;
            }

            DxfLayout layout = space.Layout ?? CadPlotSettings.LayoutOf(document, space);
            SetAnnoAllVisible(document.Database, layout, on);
        }

        /// <summary>
        /// Gets the per-layout <c>PSLTSCALE</c> flag (bit 1 of group 70 in <c>AcDbLayout</c>), matching AutoCAD 2021;
        /// returns <c>true</c> when the layout or group 70 is absent.
        /// </summary>
        internal static bool PaperSpaceLinetypeScaleOf(DxfLayout layout)
        {
            DxfItem item = layout?.Item;

            if (item?.File == null)
            {
                return true;
            }

            IReadOnlyList<DxfTypedValue> groups = item.File.GroupsOf(item);

            foreach (int i in SubclassGroups(groups, "AcDbLayout", out _))
            {
                if (
                    groups[i].TypeCode == 70
                    && int.TryParse(
                        groups[i].Value.Trim(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int flags
                    )
                )
                {
                    return (flags & 1) != 0;
                }
            }

            return true;
        }

        /// <summary>Sets or clears bit 1 of group 70 in <paramref name="layout"/>'s <c>AcDbLayout</c> subclass (<c>PSLTSCALE</c>).</summary>
        internal static void SetPaperSpaceLinetypeScale(DxfLayout layout, bool on)
        {
            DxfItem item = layout?.Item;

            if (item?.File == null)
            {
                return;
            }

            IReadOnlyList<DxfTypedValue> groups = item.File.GroupsOf(item);
            int flags = 1;

            foreach (int i in SubclassGroups(groups, "AcDbLayout", out _))
            {
                if (
                    groups[i].TypeCode == 70
                    && int.TryParse(
                        groups[i].Value.Trim(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int parsed
                    )
                )
                {
                    flags = parsed;
                    break;
                }
            }

            int next = on ? (flags | 1) : (flags & ~1);
            SetLayoutSubclassGroups(
                layout,
                new[] { new KeyValuePair<int, string>(70, next.ToString(CultureInfo.InvariantCulture)) },
                1
            );
        }

        /// <summary>
        /// Changes the page setup of a layout, as the Page Setup dialog does: only what is given is changed. One undo step.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="layout">The layout, or <c>Model</c>.</param>
        /// <param name="paper">The sheet, as <see cref="Add"/> takes it; null to keep it.</param>
        /// <param name="orientation"><c>landscape</c> or <c>portrait</c>; null to keep it.</param>
        /// <param name="area">What is plotted: <c>layout</c>, <c>extents</c>, <c>display</c> or <c>limits</c>; null to keep it.</param>
        /// <param name="scale">The scale as <c>1:50</c>, <c>2:1</c> or a number of paper millimetres to the drawing unit (<c>0.02</c>), or <c>fit</c>; null to keep it.</param>
        /// <param name="plotStyle">The plot style table by the name of its file, empty for none; null to keep it.</param>
        /// <returns>How the layout is set up now.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing or the layout is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the layout is not in the drawing, or a value is not one of those listed.</exception>
        public static CadLayoutInfo SetPageSetup(
            CadDocument document,
            string layout,
            string paper,
            string orientation,
            string area,
            string scale,
            string plotStyle
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            CadSpace space = Find(document, layout);
            CadPlotSettings settings = CadPlotSettings.Read(document, space);

            if (paper != null)
            {
                settings.Paper = Paper(paper);
            }

            if (orientation != null)
            {
                settings.Landscape = Choice(orientation, "orientation", "landscape", "portrait") == "landscape";
            }

            if (area != null)
            {
                string chosen = Choice(area, "area", "layout", "extents", "display", "limits");
                settings.Area = (CadPlotArea)Enum.Parse(typeof(CadPlotArea), chosen, true);
            }

            if (scale != null)
            {
                if (string.Equals(scale.Trim(), "fit", StringComparison.OrdinalIgnoreCase))
                {
                    settings.FitToPaper = true;
                }
                else
                {
                    ParseScale(scale, out double sheet, out double units);
                    settings.FitToPaper = false;
                    settings.PaperUnits = sheet;
                    settings.DrawingUnits = units;
                }
            }

            if (plotStyle != null)
            {
                settings.StyleSheet = plotStyle;
            }

            Written(settings.ApplyTo(document, space));
            return Describe(document, space);
        }

        /// <summary>
        /// Adds a viewport to a layout that shows model space at a scale, as MVIEW with two corners and the scale of ZOOM nXP:
        /// the frame is the viewport's rectangle on the sheet, the view is centred on a point of model space and shows
        /// <paramref name="scale"/> paper millimetres to the unit, and the layers named are frozen in this viewport only. A frame
        /// 200 wide and 100 high at 1:50 shows 10 000 by 5 000 units. The viewport's annotation scale is the scale asked for where
        /// the drawing lists it, so annotative text of 1:50 shows in a viewport of 1:50 whatever CANNOSCALE is; for a scale the
        /// drawing does not list it is CANNOSCALE. One undo step.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="layout">The layout, not Model.</param>
        /// <param name="frame">The rectangle on the sheet, <c>[x1, y1, x2, y2]</c> in millimetres, any two opposite corners.</param>
        /// <param name="scale">The scale as <c>1:50</c>, <c>2:1</c> or paper millimetres to the unit as <c>0.02</c>; not fit.</param>
        /// <param name="center">The point of model space at the middle of the frame, <c>[x, y]</c>; null for the middle of what model space draws, or the origin where it draws nothing.</param>
        /// <param name="frozenLayers">The layers to freeze in this viewport, or null; each must be in the drawing.</param>
        /// <returns>The handle of the viewport.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing, the layout, the frame or the scale is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the layout is not a sheet of the drawing, the frame has no width or height, the scale is not above nought, the centre is not two finite numbers or a layer is not in the drawing.</exception>
        public static string AddViewport(
            CadDocument document,
            string layout,
            double[] frame,
            string scale,
            double[] center,
            IEnumerable<string> frozenLayers
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (frame == null)
            {
                throw new ArgumentNullException(nameof(frame));
            }

            if (scale == null)
            {
                throw new ArgumentNullException(nameof(scale));
            }

            CadSpace space = Find(document, layout);

            if (space.IsModel || space.Layout == null)
            {
                throw new ArgumentException("Model is not a sheet: a viewport goes on a layout.");
            }

            if (frame.Length != 4 || frame.Any(n => double.IsNaN(n) || double.IsInfinity(n)))
            {
                throw new ArgumentException("A frame is four finite numbers, [x1, y1, x2, y2] in millimetres.");
            }

            var box = new DisplayBox(
                Math.Min(frame[0], frame[2]),
                Math.Min(frame[1], frame[3]),
                Math.Max(frame[0], frame[2]),
                Math.Max(frame[1], frame[3])
            );

            if (
                !(box.Width > Tolerance.DefaultEqualPoint)
                || !(box.Height > Tolerance.DefaultEqualPoint)
                || double.IsInfinity(box.Width)
                || double.IsInfinity(box.Height)
            )
            {
                throw new ArgumentException("The frame of a viewport has a finite width and height.");
            }

            if (string.Equals(scale.Trim(), "fit", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("A viewport has a scale, as 1:50: it is not fitted.");
            }

            ParseScale(scale, out double sheet, out double units);
            double viewHeight = box.Height / (sheet / units);

            if (double.IsNaN(viewHeight) || double.IsInfinity(viewHeight) || !(viewHeight > 0.0))
            {
                throw new ArgumentException("The viewport frame and scale produce a view height that is out of range.");
            }

            if (center != null && (center.Length != 2 || center.Any(n => double.IsNaN(n) || double.IsInfinity(n))))
            {
                throw new ArgumentException("The centre is two finite numbers, [x, y].");
            }

            GeoPoint2 viewCenter = center != null ? new GeoPoint2(center[0], center[1]) : ModelMiddle(document);
            List<string> names = FrozenNames(document, frozenLayers);
            string handle = null;
            bool own = !document.IsInGroup;
            CadGroupMark mark = own ? null : document.MarkGroup();
            document.BeginGroup("MVIEW");

            try
            {
                CadEditResult made = document.ApplyEdit("MVIEW", null, s =>
                {
                    // A layout never shown has no viewport 1 for its sheet yet; AutoCAD gives it one before the first of its own.
                    int before = space.Layout.GetViewports().Count;
                    DxfViewport sheetViewport = space.Layout.Initialize();

                    if (space.Layout.GetViewports().Count > before)
                    {
                        s.Added(space, sheetViewport);
                    }

                    handle = AppendViewport(s, space, box, viewCenter, viewHeight, sheet / units).Handle;
                });

                if (!made.Succeeded)
                {
                    throw new InvalidOperationException(made.Message);
                }

                if (names.Count > 0)
                {
                    Written(CadViewportLayerEditor.SetFrozen(document, new[] { handle }, names, true, "VPLAYER"));
                }
            }
            catch
            {
                if (own)
                {
                    document.CancelGroup();
                }
                else
                {
                    document.BackTo(mark);

                    if (document.IsInGroup)
                    {
                        document.EndGroup();
                    }
                }

                throw;
            }

            document.EndGroup();
            return handle;
        }

        /// <summary>
        /// Reads a scale as paper millimetres to drawing units: <c>1:50</c> is 1 to 50, <c>2:1</c> is 2 to 1, and a plain number
        /// is paper millimetres to one unit (<c>0.02</c> is 1:50).
        /// </summary>
        /// <param name="text">The scale.</param>
        /// <param name="paperUnits">The paper millimetres, above nought.</param>
        /// <param name="drawingUnits">The drawing units they stand for, above nought.</param>
        /// <exception cref="ArgumentNullException">Thrown when the text is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the text is not two numbers above nought with a colon, or one number above nought.</exception>
        public static void ParseScale(string text, out double paperUnits, out double drawingUnits)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            Match ratio = Ratio.Match(text.Trim());
            bool ok;
            paperUnits = 0.0;
            drawingUnits = 1.0;

            if (ratio.Success)
            {
                ok =
                    double.TryParse(
                        ratio.Groups[1].Value,
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out paperUnits
                    )
                    && double.TryParse(
                        ratio.Groups[2].Value,
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out drawingUnits
                    );
            }
            else
            {
                ok =
                    Number.IsMatch(text.Trim())
                    && double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out paperUnits);
            }

            if (!ok || !(paperUnits > 0.0) || !(drawingUnits > 0.0) || double.IsInfinity(paperUnits / drawingUnits))
            {
                throw new ArgumentException(
                    "A scale is two numbers above nought with a colon, as 1:50, or one number of paper millimetres to the unit, as 0.02: "
                        + text
                        + " is not."
                );
            }
        }

        /// <summary>The scale as <c>1:50</c> or <c>2:1</c>; null where it is not a number above nought.</summary>
        /// <param name="scale">Paper millimetres to the drawing unit: 0.02 for 1:50.</param>
        /// <returns>The text, rounded to four decimals.</returns>
        public static string ScaleText(double scale)
        {
            if (!(scale > 0.0) || double.IsInfinity(scale))
            {
                return null;
            }

            double units = 1.0 / scale;

            if (double.IsInfinity(units))
            {
                return null;
            }
            return units >= 1.0
                ? "1:" + Math.Round(units, 4).ToString("0.####", CultureInfo.InvariantCulture)
                : Math.Round(scale, 4).ToString("0.####", CultureInfo.InvariantCulture) + ":1";
        }

        /// <summary>The sheet of a name in the plotter's list: <c>ISO A3</c>, <c>ISO_A3</c> and <c>A3</c> are one, letters of either case the same.</summary>
        /// <param name="name">The name.</param>
        /// <returns>The sheet.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the plotter has no such sheet; the message lists those it has.</exception>
        public static CadPaper Paper(string name)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            string wanted = name.Trim().Replace('_', ' ');
            CadPaper found = CadPaper.Standard.FirstOrDefault(p =>
                string.Equals(p.Name, wanted, StringComparison.OrdinalIgnoreCase)
                || string.Equals(p.Name, "ISO " + wanted, StringComparison.OrdinalIgnoreCase)
            );
            return found
                ?? throw new ArgumentException(
                    "The plotter has no sheet "
                        + name
                        + ": its sheets are "
                        + string.Join(
                            ", ",
                            CadPaper.Standard.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase)
                        )
                        + "."
                );
        }

        private static CadLayoutInfo Describe(CadDocument document, CadSpace space)
        {
            CadPlotSettings settings = CadPlotSettings.Read(document, space);
            CadPaper paper = settings.Paper;
            double longSide = Math.Max(paper.Width, paper.Height);
            double shortSide = Math.Min(paper.Width, paper.Height);
            DxfLayout layout = CadPlotSettings.LayoutOf(document, space);
            string units =
                layout != null && layout.PlotPaperUnits == DxfPlotPaperUnit.Inches ? "in"
                : layout != null && layout.PlotPaperUnits == DxfPlotPaperUnit.Pixels ? "px"
                : "mm";
            int viewports =
                space.IsModel || space.Block == null
                    ? 0
                    : space.Block.OfType<DxfViewport>().Count(v => !v.IsErased && v.Number > 1);
            return new CadLayoutInfo(
                space.Name,
                space.IsModel,
                paper.Name,
                settings.Landscape ? longSide : shortSide,
                settings.Landscape ? shortSide : longSide,
                settings.Landscape,
                units,
                settings.Area.ToString().ToLowerInvariant(),
                settings.FitToPaper ? null : ScaleText(settings.Scale),
                settings.StyleSheet,
                viewports
            );
        }

        /// <summary>
        /// A viewport of a frame on a sheet, showing a view of model space at <paramref name="paperPerUnit"/> paper units to
        /// the unit, appended to the layout on the current layer and given the annotation scale of that scale where the drawing
        /// lists it, else CANNOSCALE.
        /// </summary>
        internal static DxfViewport AppendViewport(
            CadEditScope s,
            CadSpace space,
            DisplayBox box,
            GeoPoint2 viewCenter,
            double viewHeight,
            double paperPerUnit
        )
        {
            var viewport = new DxfViewport();
            CadCommands.CurrentIn(s.Database, viewport);
            s.Append(space, viewport);
            viewport.CenterPoint = new GeoPoint3((box.MinX + box.MaxX) / 2.0, (box.MinY + box.MaxY) / 2.0, 0.0);
            viewport.Width = box.Width;
            viewport.Height = box.Height;
            viewport.ViewCenter = viewCenter;
            viewport.ViewHeight = viewHeight;
            viewport.On = true;

            // The annotation scale is the scale asked for where the drawing lists it (1:50 for a viewport of 1:50, so that
            // the annotative text of 1:50 shows in it), else CANNOSCALE as MVIEW stamps it.
            DxfAnnotationScale initialScale = CadCommands.ScaleNamed(
                s.Database,
                CadAnnotationScale.MatchScaleName(s.Database, paperPerUnit)
            ) ?? CadCommands.ScaleNamed(s.Database, s.Database.Cannoscale);

            if (initialScale != null)
            {
                CadAnnotationScale.SetViewportAnnotationScale(s.Database, viewport, initialScale);
            }

            s.Document.Ucs.CopyModelIconTo(viewport);
            return viewport;
        }

        internal static CadSpace Find(CadDocument document, string layout)
        {
            if (layout == null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            return document.Spaces.FirstOrDefault(s =>
                string.Equals(s.Name, layout.Trim(), StringComparison.OrdinalIgnoreCase)
            )
                ?? throw new ArgumentException(
                    "The drawing has no layout named "
                        + layout
                        + ": it has "
                        + string.Join(", ", document.Spaces.Select(s => s.Name))
                        + "."
                );
        }

        private static string Choice(string text, string what, params string[] allowed)
        {
            string found = allowed.FirstOrDefault(a =>
                string.Equals(a, text.Trim(), StringComparison.OrdinalIgnoreCase)
            );
            return found
                ?? throw new ArgumentException(
                    "The " + what + " is one of " + string.Join(", ", allowed) + ": " + text + " is not."
                );
        }

        internal static void Written(CadEditResult result)
        {
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(result.Message);
            }
        }

        internal static GeoPoint2 ModelMiddle(CadDocument document)
        {
            DisplayBox model = document.GetDisplay(document.ModelSpace).ExtentsBounds;
            return model.IsEmpty
                ? new GeoPoint2(0.0, 0.0)
                : new GeoPoint2((model.MinX + model.MaxX) / 2.0, (model.MinY + model.MaxY) / 2.0);
        }

        private static List<string> FrozenNames(CadDocument document, IEnumerable<string> layers)
        {
            var names = new List<string>();

            if (layers == null)
            {
                return names;
            }

            foreach (string layer in layers)
            {
                DxfLayerTableRecord record = document.Database.LayerTable.Has(layer ?? string.Empty)
                    ? document.Database.LayerTable[layer]
                    : throw new ArgumentException("The drawing has no layer " + layer + ".");

                if (!names.Contains(record.Name))
                {
                    names.Add(record.Name);
                }
            }

            return names;
        }
    }
}
