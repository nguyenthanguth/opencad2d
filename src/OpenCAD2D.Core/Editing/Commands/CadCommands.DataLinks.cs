using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>What DATALINK gives the Data Link Manager: the drawing whose links it lists, makes, changes and deletes.</summary>
    public sealed class CadDataLinkManagerRequest
    {
        /// <summary>Makes the request of a document.</summary>
        /// <param name="document">The document.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public CadDataLinkManagerRequest(CadDocument document)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
        }

        /// <summary>Gets the document.</summary>
        public CadDocument Document { get; }
    }

    /// <summary>
    /// What DATAEXTRACTION gives the Data Extraction wizard: the settings it fills, the .dxe file they are saved in, and what was
    /// pressed. Select objects in the wizard closes it with <see cref="IsSelecting"/> set; the command asks "Select objects:" and
    /// shows it again with the objects in <see cref="CadExtractionSettings.SelectedHandles"/>. A test fills it with no window.
    /// </summary>
    public sealed class CadDataExtractionRequest
    {
        /// <summary>Makes the request of a document.</summary>
        /// <param name="document">The document.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public CadDataExtractionRequest(CadDocument document)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            string folder = CadDataLinks.FolderOf(document)
                ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            DxeFile = Path.Combine(folder, Path.GetFileNameWithoutExtension(document.Title ?? "Drawing") + ".dxe");
        }

        /// <summary>Gets the document.</summary>
        public CadDocument Document { get; }

        /// <summary>Gets or sets the settings the wizard collects; new ones as it opens.</summary>
        public CadExtractionSettings Settings { get; set; } = new CadExtractionSettings();

        /// <summary>Gets or sets the .dxe file the settings are saved in, offered as the drawing's name in its folder.</summary>
        public string DxeFile { get; set; }

        /// <summary>Gets or sets whether the wizard closed for the objects to be selected in the drawing.</summary>
        public bool IsSelecting { get; set; }

        /// <summary>Gets or sets the page the wizard opens at, from nought (Begin) to 7 (Finish); the page it was closed at for the objects to be selected, so that it is shown again there.</summary>
        public int Page { get; set; }

        /// <summary>Gets or sets what was pressed: Finish is OK, Cancel is Cancel.</summary>
        public CadDialogAction Action { get; set; }
    }

    /// <summary>
    /// DATALINK, DATALINKUPDATE, DATAEXTRACTION and -DATAEXTRACTION, as AutoCAD 2021's: the Data Link Manager, the update and
    /// the write of data links, and the Data Extraction wizard or its command line; and a table made from a data link, which
    /// TABLE's dialog and -TABLE's data Link option make.
    /// </summary>
    internal static partial class CadCommands
    {
        private static void AddDataLinksTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("DATALINK", DataLinkManager));
            registry.Add(new CadCommand("DATALINKUPDATE", DataLinkUpdate));
            registry.Add(new CadCommand("DATAEXTRACTION", DataExtraction));
            registry.Add(new CadCommand("-DATAEXTRACTION", DataExtractionTyped));
        }

        /// <summary>DATALINK: the window's Data Link Manager; with no window the links of the drawing are listed as DATALINKUPDATE's ? lists them.</summary>
        private static IEnumerable<CadPrompt> DataLinkManager(CadCommandContext c)
        {
            if (!c.Session.Request("DATALINK", c.Document, new CadDataLinkManagerRequest(c.Document)))
            {
                ListDataLinks(c);
                c.Write(CadTexts.Get("cmd.data-links.the-data-link-manager-dialog-is"));
            }

            yield break;
        }

        private static void ListDataLinks(CadCommandContext c)
        {
            c.Write(CadTexts.Get("cmd.data-links.data-links-in-drawing"));
            c.Write("----------------------");

            foreach (CadDataLinkInfo link in CadDataLinks.List(c.Document))
            {
                c.Write(link.Name);
            }
        }

        /// <summary>
        /// DATALINKUPDATE: "Select an option [Update data link/Write data link] &lt;Update&gt;:", then "Select objects or [Data
        /// link/all data linKs]:", the tables picked, or "Enter data link name or [?]:" for one link, or all of them. "n data
        /// link(s) updated successfully." (or "written out successfully", "could not be updated", "could not be written out",
        /// "do not allow their data to be written out") ends it; one undo step. A drawing with no link says "No data links exist
        /// in the current drawing. To create a data link, use the DATALINK command."
        /// </summary>
        private static IEnumerable<CadPrompt> DataLinkUpdate(CadCommandContext c)
        {
            if (CadDataLinks.List(c.Document).Count == 0)
            {
                c.Write(CadTexts.Get("cmd.data-links.no-data-links-exist-in-the"));
                c.Write(CadTexts.Get("cmd.data-links.to-create-a-data-link-use"));
                yield break;
            }

            string option = c.Remembered("datalinkupdate.write", 0.0) > 0.5 ? "Write" : "Update";
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.data-links.select-an-option"),
                new[] { "Update data link", "Write data link" },
                option
            );

            if (c.Input.Kind != CadInputKind.Keyword && !c.Input.IsNone)
            {
                yield break;
            }

            bool write =
                c.Input.Kind == CadInputKind.Keyword
                    && c.Input.Text.StartsWith("Write", StringComparison.OrdinalIgnoreCase)
                || c.Input.IsNone && option == "Write";

            if (write && c.Document.RefuseIfDryRun(out string dryRun))
            {
                c.Write(dryRun);
                yield break;
            }

            c.Remember("datalinkupdate.write", write ? 1.0 : 0.0);
            var links = new List<DxfDataLink>();
            int objects = 0;
            int notLinked = 0;

            while (true)
            {
                yield return CadPrompt.ForSelection(
                    CadTexts.Get("cmd.common.select-objects"),
                    new[] { "Data link", "all data linKs" }
                );

                if (c.Input.Is("Data link"))
                {
                    DxfDataLink named = null;

                    while (named == null)
                    {
                        yield return CadPrompt.ForKeywordOrText(
                            CadTexts.Get("cmd.data-links.enter-data-link-name-or"),
                            new[] { "?" },
                            null
                        );

                        if (c.Input.Is("?"))
                        {
                            ListDataLinks(c);
                            continue;
                        }

                        string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

                        if (typed.Length == 0)
                        {
                            break;
                        }

                        named = CadDataLinks.Find(c.Document, typed);

                        if (named == null)
                        {
                            c.Write(CadTexts.Line("cmd.data-links.data-link-does-not-exist", typed));
                        }
                    }

                    if (named != null)
                    {
                        links.Add(named);
                    }

                    break;
                }

                if (c.Input.Is("all data linKs"))
                {
                    links.AddRange(CadDataLinks.List(c.Document).Select(l => l.Link));
                    break;
                }

                if (c.Input.Kind == CadInputKind.Selection)
                {
                    IReadOnlyList<string> picked = c.Input.Handles ?? Array.Empty<string>();
                    IReadOnlyList<string> eligible = write ? picked : c.Unlocked(picked);

                    foreach (string handle in eligible)
                    {
                        objects++;

                        if (c.Document.FindEntity(handle) is DxfTable table && table.GetDataLink().Count > 0)
                        {
                            links.AddRange(table.GetDataLink());
                        }
                        else
                        {
                            notLinked++;
                        }
                    }

                    c.Write(
                        CadTexts.Line("cmd.data-links.object-s-found", objects.ToString(CultureInfo.InvariantCulture))
                    );
                }

                break;
            }

            var chosen = links
                .GroupBy(l => l.Handle, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(l => l.Name, StringComparer.Ordinal)
                .ToList();

            if (chosen.Count == 0)
            {
                if (notLinked > 0)
                {
                    c.Write(
                        CadTexts.Format(
                            "cmd.data-links.object-s-could-not-be-updated",
                            notLinked.ToString(CultureInfo.InvariantCulture)
                        )
                    );
                }

                yield break;
            }

            c.OpenUndoStep();
            CadDataLinkRun run = write
                ? CadDataLinks.Write(c.Document, chosen)
                : CadDataLinks.Update(c.Document, chosen);
            c.CloseUndoStep();

            foreach (string message in run.Messages)
            {
                c.Write(message);
            }

            if (!run.Edit.Succeeded)
            {
                c.Write(run.Edit.Message ?? CadTexts.Get("cmd.data-links.the-data-links-could-not-be"));
            }

            string n(int count) => count.ToString(CultureInfo.InvariantCulture);

            if (write)
            {
                if (run.NotAllowed > 0)
                {
                    c.Write(CadTexts.Format("cmd.data-links.data-link-s-do-not-allow", n(run.NotAllowed)));
                }

                if (run.Failed > 0)
                {
                    c.Write(CadTexts.Format("cmd.data-links.data-link-s-could-not-be", n(run.Failed)));
                }

                if (run.Succeeded > 0)
                {
                    c.Write(CadTexts.Format("cmd.data-links.data-link-s-written-out-successfully", n(run.Succeeded)));
                }
            }
            else
            {
                if (run.Failed > 0 || !run.Edit.Succeeded)
                {
                    c.Write(
                        CadTexts.Format(
                            "cmd.data-links.data-link-s-could-not-be-2",
                            n(run.Edit.Succeeded ? run.Failed : chosen.Count)
                        )
                    );
                }

                if (run.Succeeded > 0)
                {
                    c.Write(CadTexts.Format("cmd.data-links.data-link-s-updated-successfully", n(run.Succeeded)));
                }
            }

            if (notLinked > 0)
            {
                c.Write(CadTexts.Format("cmd.data-links.object-s-could-not-be-updated", n(notLinked)));
            }
        }

        /// <summary>
        /// A table made from a data link, as the Insert Table dialog's From a data link makes it: the link's data read, the
        /// insertion point asked, and a table of the data's size made in the style, its cells linked, one undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> TableFromDataLink(CadCommandContext c, string styleName, string linkName)
        {
            DxfDataLink link = CadDataLinks.Find(c.Document, linkName);

            if (link == null)
            {
                c.Write(CadTexts.Get("cmd.data-links.data-link-not-found"));
                yield break;
            }

            CadSheet data;

            try
            {
                data = CadDataLinks.SheetOf(link, CadDataLinks.FolderOf(c.Document));
            }
            catch (CadDataSourceException exception)
            {
                c.Write(exception.Message);
                yield break;
            }

            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-insertion-point"));

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            string handle = link.Handle;
            MakeDataTable(
                c,
                styleName,
                c.Input.Point,
                data,
                0,
                database => CadDataLinks.Linked(database, handle),
                false
            );
        }

        /// <summary>
        /// Makes a table of the cells given, in a style, at a corner: as many rows and columns as the cells, the columns as wide
        /// as their longest words need (within 20 and 100), the cells from a row linked to the data link the function gives; the
        /// first row merged across the table where it is a title. One undo step. Gives the table's handle, or null where it was
        /// not made.
        /// </summary>
        internal static string MakeDataTable(
            CadCommandContext c,
            string styleName,
            GeoPoint2 corner,
            CadSheet cells,
            int linkTop,
            Func<DxfDatabase, DxfDataLink> link,
            bool mergeTitle
        )
        {
            c.Document.EnsureNamedObjectsDictionary();
            c.OpenUndoStep();
            string handle = null;
            CadEditResult result = c.Apply(null, s =>
            {
                CadTableStyleEditor.EnsureStandard(s.Database);
                DxfTableStyle style = CadTableStyleEditor.Find(s.Database, styleName)
                    ?? CadTableStyleEditor.Find(s.Database, "Standard");
                DxfTableStyle layoutStyle = style ?? CadTableStyleEditor.StandardApart(s.Database);
                int rows = Math.Max(1, cells.RowCount);
                int columns = Math.Max(1, cells.ColumnCount);

                if (
                    !TableLayout(
                        layoutStyle,
                        corner,
                        null,
                        columns,
                        63.5,
                        Math.Max(1, rows - 2),
                        1,
                        out GeoPoint2 top,
                        out _,
                        out double[] heights
                    )
                )
                {
                    throw new InvalidOperationException(CadTexts.Get("cmd.data-links.the-table-has-no-size"));
                }

                var table = new DxfTable(P3(top), rows, columns, heights[heights.Length - 1], 63.5);
                s.Append(c.Space, Current(c, table));

                if (style != null)
                {
                    table.TableStyle = style;
                }

                for (int r = 0; r < Math.Min(2, rows); r++)
                {
                    table.SetRowHeight(r, heights[r]);
                }

                double letter = layoutStyle.TextHeight(DxfRowType.DataRow) * 0.8;

                for (int column = 0; column < columns; column++)
                {
                    int longest = 1;

                    for (int r = 0; r < rows; r++)
                    {
                        if (!(mergeTitle && r == 0))
                        {
                            longest = Math.Max(longest, Longest(cells[r, column].Text));
                        }
                    }

                    table.SetColumnWidth(
                        column,
                        Math.Max(20.0, Math.Min(100.0, longest * letter + 2.0 * layoutStyle.HorizontalCellMargin))
                    );
                }

                if (mergeTitle && columns > 1)
                {
                    table.MergeCells(new DxfCellRange(0, 0, 0, columns - 1));
                }

                for (int column = 0; column < (mergeTitle ? 1 : 0); column++)
                {
                    if (cells[0, column].Kind != CadSheetCellKind.Empty)
                    {
                        table.SetTextString(0, column, cells[0, column].Text);
                    }
                }

                DxfDataLink made = link?.Invoke(s.Database);
                var rest = new CadSheet(string.Empty);

                for (int r = linkTop; r < rows; r++)
                {
                    for (int column = 0; column < columns; column++)
                    {
                        rest.Set(r - linkTop, column, cells[r, column]);
                    }
                }

                rest.Size(rows - linkTop, columns);

                if (made != null)
                {
                    CadDataLinks.Place(s.Document, table, made, linkTop, 0, 0, 0, rest);
                    CadDataLinks.MarkUpdated(made, DxfUpdateDirection.SourceToData, 0, string.Empty);
                }
                else
                {
                    for (int r = linkTop; r < rows; r++)
                    {
                        for (int column = 0; column < columns; column++)
                        {
                            if (cells[r, column].Kind != CadSheetCellKind.Empty)
                            {
                                table.SetTextString(r, column, cells[r, column].Text);
                            }
                        }
                    }

                    CadTableEditor.Redraw(table, s.Document);
                }

                handle = table.Handle;
            });
            c.CloseUndoStep();

            if (!result.Succeeded && string.IsNullOrEmpty(result.Message))
            {
                c.Write(CadTexts.Get("cmd.data-links.the-table-could-not-be-made"));
            }

            return result.Succeeded ? handle : null;
        }

        /// <summary>The longest line of a text, in letters.</summary>
        private static int Longest(string text) => (text ?? string.Empty).Split('\n').Max(line => line.Length);

        #region Data extraction

        /// <summary>
        /// DATAEXTRACTION: the window's Data Extraction wizard, shown again after its Select objects button has had the objects
        /// picked; Finish saves the settings to their .dxe file, writes the file output, and asks the insertion point of the
        /// table. With no window, -DATAEXTRACTION's questions.
        /// </summary>
        private static IEnumerable<CadPrompt> DataExtraction(CadCommandContext c)
        {
            var request = new CadDataExtractionRequest(c.Document);

            while (true)
            {
                request.IsSelecting = false;

                if (!c.Session.Request("DATAEXTRACTION", c.Document, request))
                {
                    foreach (CadPrompt prompt in DataExtractionTyped(c))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (!request.IsSelecting)
                {
                    break;
                }

                yield return CadPrompt.ForSelection(CadTexts.Get("cmd.common.select-objects"));

                if (c.Input.Kind == CadInputKind.Selection)
                {
                    request.Settings.SelectedHandles = (c.Input.Handles ?? Array.Empty<string>()).ToList();
                }
            }

            if (request.Action != CadDialogAction.Ok)
            {
                yield break;
            }

            foreach (CadPrompt prompt in FinishExtraction(c, request.Settings, request.DxeFile))
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// -DATAEXTRACTION: a data extraction file to read or [New], what to extract from (the drawing or objects selected),
        /// the object types and the properties (their names separated by commas, or All, or ? for the list), whether identical
        /// rows are combined and the Count and Name columns shown, a column to sort by, whether the table is inserted and its
        /// title, a file to write (.xlsx, .csv or .txt) and the name of the .dxe file the settings are saved in.
        /// </summary>
        private static IEnumerable<CadPrompt> DataExtractionTyped(CadCommandContext c)
        {
            var settings = new CadExtractionSettings();
            string folder = Prefix(c.Document);
            string title = Path.GetFileNameWithoutExtension(c.Document.Title ?? "Drawing");
            string loaded = null;

            while (true)
            {
                yield return CadPrompt.ForKeywordOrText(
                    CadTexts.Get("cmd.data-links.enter-name-of-an-existing-data"),
                    new[] { "New" },
                    "New"
                );

                if (c.Input.Kind != CadInputKind.Text)
                {
                    if (c.Input.Kind == CadInputKind.Keyword || c.Input.IsNone)
                    {
                        break;
                    }

                    yield break;
                }

                string path = ExtractPath(c.Document, c.Input.Text.Trim().Trim('"'), ".dxe");

                if (!FileThere(c, path))
                {
                    c.Write(CadTexts.Line("cmd.common.file-not-found", Path.GetFileName(path)));
                    continue;
                }

                try
                {
                    settings = CadExtractionSettings.Load(path);
                    loaded = path;
                }
                catch (Exception exception)
                    when (exception is InvalidDataException
                        || exception is IOException
                        || exception is UnauthorizedAccessException
                    )
                {
                    c.Write(CadTexts.Line("cmd.data-links.cannot-read", path, exception.Message));
                    continue;
                }

                break;
            }

            if (loaded == null)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.data-links.extract-from"),
                    new[] { "Drawing", "Selection" },
                    "Drawing"
                );

                if (c.Input.Is("Selection"))
                {
                    yield return CadPrompt.ForSelection(CadTexts.Get("cmd.common.select-objects"));
                    settings.SelectedHandles = (c.Input.Handles ?? Array.Empty<string>()).ToList();
                }
            }

            IReadOnlyList<CadExtractionType> types = CadExtraction.Types(c.Document, settings, out _);

            while (true)
            {
                yield return CadPrompt.ForKeywordOrText(
                    CadTexts.Get("cmd.data-links.enter-the-object-types-to-extract"),
                    new[] { "All", "?" },
                    settings.SelectedTypes == null ? "All" : string.Join(",", settings.SelectedTypes)
                );

                if (c.Input.Is("All"))
                {
                    settings.SelectedTypes = null;
                    break;
                }

                if (c.Input.Is("?"))
                {
                    foreach (CadExtractionType type in types)
                    {
                        c.Write("  " + type.Name + " (" + type.Count.ToString(CultureInfo.InvariantCulture) + ")");
                    }

                    continue;
                }

                if (c.Input.Kind != CadInputKind.Text)
                {
                    break;
                }

                var chosen = new List<string>();
                string unknown = null;

                foreach (string word in c.Input.Text.Split(',').Select(w => w.Trim()).Where(w => w.Length > 0))
                {
                    CadExtractionType found = types.FirstOrDefault(t =>
                        string.Equals(t.Name, word, StringComparison.OrdinalIgnoreCase)
                    );

                    if (found == null)
                    {
                        unknown = word;
                        break;
                    }

                    chosen.Add(found.Name);
                }

                if (unknown != null)
                {
                    c.Write(CadTexts.Line("cmd.data-links.object-type-not-found", unknown));
                    continue;
                }

                settings.SelectedTypes = chosen;
                break;
            }

            IReadOnlyList<CadExtractionProperty> properties = CadExtraction.Properties(c.Document, settings);

            while (true)
            {
                yield return CadPrompt.ForKeywordOrText(
                    CadTexts.Get("cmd.data-links.enter-the-properties-to-extract-separated"),
                    new[] { "All", "?" },
                    settings.SelectedProperties == null ? "All" : string.Join(",", settings.SelectedProperties)
                );

                if (c.Input.Is("All"))
                {
                    settings.SelectedProperties = null;
                    break;
                }

                if (c.Input.Is("?"))
                {
                    foreach (CadExtractionProperty property in properties)
                    {
                        c.Write("  " + property.Key);
                    }

                    continue;
                }

                if (c.Input.Kind != CadInputKind.Text)
                {
                    break;
                }

                var chosen = new List<string>();
                string unknown = null;

                foreach (string word in c.Input.Text.Split(',').Select(w => w.Trim()).Where(w => w.Length > 0))
                {
                    CadExtractionProperty found = properties.FirstOrDefault(p =>
                        string.Equals(p.Key, word, StringComparison.OrdinalIgnoreCase)
                    )
                        ?? properties.FirstOrDefault(p =>
                            string.Equals(p.Name, word, StringComparison.OrdinalIgnoreCase)
                        );

                    if (found == null)
                    {
                        unknown = word;
                        break;
                    }

                    chosen.Add(found.Key);
                }

                if (unknown != null)
                {
                    c.Write(CadTexts.Line("cmd.data-links.property-not-found", unknown));
                    continue;
                }

                settings.SelectedProperties = chosen;
                break;
            }

            string Yes(bool on) => on ? "Yes" : "No";
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.data-links.combine-identical-rows"),
                new[] { "Yes", "No" },
                Yes(settings.CombineIdenticalRows)
            );
            settings.CombineIdenticalRows = c.Input.Is("Yes") || (c.Input.IsNone && settings.CombineIdenticalRows);
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.data-links.show-count-column"),
                new[] { "Yes", "No" },
                Yes(settings.ShowCount)
            );
            settings.ShowCount = c.Input.Is("Yes") || (c.Input.IsNone && settings.ShowCount);
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.data-links.show-name-column"),
                new[] { "Yes", "No" },
                Yes(settings.ShowName)
            );
            settings.ShowName = c.Input.Is("Yes") || (c.Input.IsNone && settings.ShowName);

            while (true)
            {
                yield return CadPrompt.ForKeywordOrText(
                    CadTexts.Get("cmd.data-links.enter-the-column-to-sort-by"),
                    new[] { "None" },
                    "None"
                );

                if (c.Input.Kind != CadInputKind.Text)
                {
                    break;
                }

                string word = c.Input.Text.Trim();
                string key =
                    string.Equals(word, "Count", StringComparison.OrdinalIgnoreCase) ? "Count"
                    : string.Equals(word, "Name", StringComparison.OrdinalIgnoreCase) ? "Name"
                    : (
                        properties.FirstOrDefault(p => string.Equals(p.Key, word, StringComparison.OrdinalIgnoreCase))
                        ?? properties.FirstOrDefault(p =>
                            string.Equals(p.Name, word, StringComparison.OrdinalIgnoreCase)
                        )
                    )?.Key;

                if (key == null)
                {
                    c.Write(CadTexts.Line("cmd.data-links.column-not-found", word));
                    continue;
                }

                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.data-links.sort-in-descending-order"),
                    new[] { "Yes", "No" },
                    "No"
                );
                settings.Sorts.Clear();
                settings.Sorts.Add(new CadExtractionSort(key, c.Input.Is("Yes")));
                break;
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.data-links.insert-data-extraction-table-into-drawing"),
                new[] { "Yes", "No" },
                Yes(settings.InsertTable)
            );
            settings.InsertTable = c.Input.Is("Yes") || (c.Input.IsNone && settings.InsertTable);

            if (settings.InsertTable)
            {
                yield return CadPrompt
                    .ForString(CadTexts.Get("cmd.data-links.enter-a-title-for-the-table"), settings.Title)
                    .AllowingSpaces();
                settings.Title = Typed(c, settings.Title ?? string.Empty);
            }

            yield return CadPrompt.ForKeywordOrText(
                CadTexts.Get("cmd.data-links.enter-an-output-file-name-xlsx"),
                new[] { "None" },
                "None"
            );

            if (c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0)
            {
                settings.OutputToFile = true;
                settings.OutputFile = ExtractPath(c.Document, c.Input.Text.Trim().Trim('"'), ".xlsx");
            }

            string offered = loaded ?? ExtractPath(c.Document, title, ".dxe");

            while (true)
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.data-links.enter-a-name-for-the-data"), offered);
                string typed = Typed(c, offered).Trim('"');

                if (typed.Length == 0 || typed.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-file-name"));
                    continue;
                }

                offered = ExtractPath(c.Document, typed, ".dxe");
                break;
            }

            foreach (CadPrompt prompt in FinishExtraction(c, settings, offered))
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// Finishes a data extraction: the settings saved to the .dxe file, the extraction run, the file written where one is
        /// asked for, and the table inserted at the point asked, its cells linked to the extraction's data link. "n objects
        /// extracted." is said; a file that cannot be written is said and stops nothing else.
        /// </summary>
        private static IEnumerable<CadPrompt> FinishExtraction(
            CadCommandContext c,
            CadExtractionSettings settings,
            string dxe
        )
        {
            string file = (dxe ?? string.Empty).Trim().Trim('"');

            if (file.Length == 0)
            {
                c.Write(CadTexts.Get("cmd.data-links.enter-a-name-for-the-data-2"));
                yield break;
            }

            file = ExtractPath(c.Document, file, ".dxe");

            try
            {
                settings.Save(file);
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                c.Write(CadTexts.Format("cmd.data-links.error-writing-file", file));
                yield break;
            }

            CadExtractionResult result;

            using (c.LongWork(CadTexts.Get("cmd.data-links.extracting-data")))
            {
                result = CadExtraction.Run(c.Document, settings);
            }

            foreach (string missing in result.MissingFiles)
            {
                c.Write(CadTexts.Line("cmd.data-links.the-drawing-could-not-be-opened", missing));
            }

            c.Write(
                CadTexts.Format(
                    "cmd.data-links.objects-extracted",
                    result.Objects.ToString(CultureInfo.InvariantCulture)
                )
            );

            if (settings.OutputToFile && (settings.OutputFile ?? string.Empty).Trim().Length > 0)
            {
                try
                {
                    CadExtraction.WriteFile(settings.OutputFile, result.Sheet);
                }
                catch (Exception exception)
                    when (exception is IOException
                        || exception is UnauthorizedAccessException
                        || exception is NotSupportedException
                        || exception is ArgumentException
                    )
                {
                    c.Write(
                        exception is NotSupportedException
                            ? exception.Message
                            : CadTexts.Format("cmd.data-links.error-writing-file", settings.OutputFile)
                    );
                }
            }

            if (!settings.InsertTable)
            {
                yield break;
            }

            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-insertion-point"));

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            CadSheet cells = CadExtraction.TableCells(settings.Title, result.Sheet);
            string folder = CadDataLinks.FolderOf(c.Document);
            string style = string.IsNullOrWhiteSpace(settings.TableStyle)
                ? CadTableStyleEditor.Current(c.Database)
                : settings.TableStyle;
            bool linked = CadDataLinks.CanHold(c.Document);
            string made = MakeDataTable(
                c,
                style,
                c.Input.Point,
                cells,
                1,
                linked
                    ? (Func<DxfDatabase, DxfDataLink>)(database => CadExtraction.LinkFor(database, file, folder))
                    : null,
                true
            );

            if (made != null && !linked)
            {
                c.Write(CadTexts.Get("cmd.data-links.the-drawings-format-has-no-data"));
            }
        }

        #endregion
    }
}
