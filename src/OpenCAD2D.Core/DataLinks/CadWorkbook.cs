using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;
using System.Xml.Linq;

namespace OpenCAD2D
{
    /// <summary>
    /// An Excel workbook of the .xlsx kind (Office Open XML), read and written by the presenter's own small code, with no
    /// Excel and no other package: its sheets and named ranges, the values the file holds (a formula gives the value last
    /// worked out and kept with it, no formula is evaluated), shared and inline texts, numbers shown as their formats show
    /// them, dates, and a cell's alignment, fill and font colour. A workbook of the older .xls kind is not read.
    /// </summary>
    public sealed class CadWorkbook
    {
        private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace Pack = "http://schemas.openxmlformats.org/package/2006/relationships";

        private static readonly Regex Grouped = new Regex(
            @"^[-+]?\d{1,3}(,\d{3})+(\.\d+)?$",
            RegexOptions.CultureInvariant
        );
        private static readonly Regex Embedded = new Regex(
            @"[-+]?\d[\d,]*(\.\d+)?([eE][-+]?\d+)?",
            RegexOptions.CultureInvariant
        );

        /// <summary>The shapes a time alone is read in: 13:05, 13:05:30, 1:05 PM, 1:05:30 PM, and minutes and seconds (02:30).</summary>
        private static readonly string[] TimePatterns = { "H:mm", "H:mm:ss", "h:mm tt", "h:mm:ss tt", "mm:ss" }; // not translated: a format or a field code
        private static readonly string[] DatePatterns = DatesOf(
            new[]
            {
                "M/d/yyyy",
                "M-d-yyyy",
                "M/d/yy",
                "yyyy-M-d",
                "yyyy/M/d",
                "MMM-d-yyyy",
                "MMM d, yyyy",
                "MMMM d, yyyy",
                "MMM-d",
                "MMM d",
                "M/d",
                "d/M/yyyy",
                "d-M-yyyy",
                "d.M.yyyy",
                "d/M/yy",
                "d-M-yy",
                "d-MMM-yyyy",
                "d-MMM-yy",
                "d MMM yyyy", // not translated: a format or a field code
                "d MMMM yyyy", // not translated: a format or a field code
                "d-MMM",
                "d MMM",
                "d/M",
                "d-M",
                "d.M",
            }
        );

        /// <summary>Maximum uncompressed bytes accepted from a single XML part of a workbook (64 MB).</summary>
        private const long MaxPartBytes = 64L * 1024L * 1024L;

        private readonly byte[] _bytes;
        private readonly object _styleLock = new object();
        private readonly Dictionary<string, string> _parts = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly List<string> _names = new List<string>();
        private readonly Dictionary<string, string> _ranges = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase
        );
        private bool _date1904;
        private List<string> _strings;
        private List<Look> _looks;

        private CadWorkbook(byte[] bytes)
        {
            _bytes = bytes;
        }

        /// <summary>Gets the names of the sheets, in the order of the workbook's tabs.</summary>
        public IReadOnlyList<string> SheetNames => _names;

        /// <summary>
        /// Gets the named ranges of the workbook, each name with the cells it names as the workbook writes them,
        /// <c>Sheet1!$A$1:$C$5</c>; a name of a formula or of a sheet's own scope is not among them.
        /// </summary>
        public IReadOnlyDictionary<string, string> NamedRanges => _ranges;

        /// <summary>Opens a workbook.</summary>
        /// <param name="path">The .xlsx file.</param>
        /// <returns>The workbook.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="IOException">Thrown when the file cannot be read.</exception>
        /// <exception cref="InvalidDataException">Thrown when the file is no .xlsx workbook: not a zip, or without the parts of one.</exception>
        public static CadWorkbook Open(string path)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            byte[] bytes;

            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var copy = new MemoryStream())
            {
                stream.CopyTo(copy);
                bytes = copy.ToArray();
            }

            var book = new CadWorkbook(bytes);
            book.Load();
            return book;
        }

        /// <summary>
        /// Reads a sheet.
        /// </summary>
        /// <param name="name">The sheet's name, letters of either case alike.</param>
        /// <returns>The sheet, its first cell the workbook's A1.</returns>
        /// <exception cref="ArgumentException">Thrown when the workbook has no such sheet.</exception>
        /// <exception cref="InvalidDataException">Thrown when the sheet's part is missing or is no XML.</exception>
        public CadSheet ReadSheet(string name)
        {
            string sheet = _names.FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));

            if (sheet == null || !_parts.TryGetValue(sheet, out string part))
            {
                throw new ArgumentException("The workbook has no sheet \"" + name + "\".", nameof(name));
            }

            using (var archive = new ZipArchive(new MemoryStream(_bytes), ZipArchiveMode.Read))
            {
                EnsureStyles(archive);
                XDocument document = Part(archive, part);
                var cells = new CadSheet(sheet);

                foreach (XElement cell in document.Descendants(Main + "c"))
                {
                    if (!TryRef((string)cell.Attribute("r"), out int row, out int column))
                    {
                        continue;
                    }

                    CadSheetCell value = ValueOf(cell);

                    if (value != null)
                    {
                        cells.Set(row, column, value);
                    }
                }

                return cells;
            }
        }

        /// <summary>
        /// Writes a new workbook of one sheet, as a data extraction writes its .xlsx file: texts as inline strings, numbers and
        /// booleans as values, a date as its number under the date format of the workbook's own styles.
        /// </summary>
        /// <param name="path">The file; one there is written over.</param>
        /// <param name="sheetName">The sheet's name, up to 31 letters without <c>[ ] : * ? / \</c>.</param>
        /// <param name="sheet">The cells.</param>
        /// <exception cref="ArgumentNullException">Thrown when the path or the sheet is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the sheet's name is not one a workbook takes.</exception>
        public static void Write(string path, string sheetName, CadSheet sheet)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            if (sheet == null)
            {
                throw new ArgumentNullException(nameof(sheet));
            }

            if (
                string.IsNullOrWhiteSpace(sheetName)
                || sheetName.Length > 31
                || sheetName.IndexOfAny(new[] { '[', ']', ':', '*', '?', '/', '\\' }) >= 0
            )
            {
                throw new ArgumentException(
                    "A sheet's name is up to 31 letters without [ ] : * ? / \\",
                    nameof(sheetName)
                );
            }

            // Built in a temporary file beside it and put in its place when whole, so that a text no XML holds (a control
            // character) or a full disk never leaves the user's file cut off.
            CadSettingsFile.Replacing(path, temp => WriteNew(temp, sheetName, sheet));
        }

        private static void WriteNew(string path, string sheetName, CadSheet sheet)
        {
            using (var file = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
            {
                Put(
                    archive,
                    "[Content_Types].xml",
                    new XDocument(
                        new XElement(
                            XNamespace.Get("http://schemas.openxmlformats.org/package/2006/content-types") + "Types",
                            Content(
                                "Default",
                                "Extension",
                                "rels",
                                "application/vnd.openxmlformats-package.relationships+xml"
                            ),
                            Content("Default", "Extension", "xml", "application/xml"),
                            Content(
                                "Override",
                                "PartName",
                                "/xl/workbook.xml",
                                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"
                            ),
                            Content(
                                "Override",
                                "PartName",
                                "/xl/worksheets/sheet1.xml",
                                "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"
                            ),
                            Content(
                                "Override",
                                "PartName",
                                "/xl/styles.xml",
                                "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"
                            )
                        )
                    )
                );
                Put(
                    archive,
                    "_rels/.rels",
                    new XDocument(
                        new XElement(
                            Pack + "Relationships",
                            new XElement(
                                Pack + "Relationship",
                                new XAttribute("Id", "rId1"),
                                new XAttribute(
                                    "Type",
                                    "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"
                                ),
                                new XAttribute("Target", "xl/workbook.xml")
                            )
                        )
                    )
                );
                Put(
                    archive,
                    "xl/workbook.xml",
                    new XDocument(
                        new XElement(
                            Main + "workbook",
                            new XAttribute(XNamespace.Xmlns + "r", Rel.NamespaceName),
                            new XElement(
                                Main + "sheets",
                                new XElement(
                                    Main + "sheet",
                                    new XAttribute("name", sheetName),
                                    new XAttribute("sheetId", "1"),
                                    new XAttribute(Rel + "id", "rId1")
                                )
                            )
                        )
                    )
                );
                Put(
                    archive,
                    "xl/_rels/workbook.xml.rels",
                    new XDocument(
                        new XElement(
                            Pack + "Relationships",
                            new XElement(
                                Pack + "Relationship",
                                new XAttribute("Id", "rId1"),
                                new XAttribute(
                                    "Type",
                                    "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"
                                ),
                                new XAttribute("Target", "worksheets/sheet1.xml")
                            ),
                            new XElement(
                                Pack + "Relationship",
                                new XAttribute("Id", "rId2"),
                                new XAttribute(
                                    "Type",
                                    "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles"
                                ),
                                new XAttribute("Target", "styles.xml")
                            )
                        )
                    )
                );
                Put(
                    archive,
                    "xl/styles.xml",
                    new XDocument(
                        new XElement(
                            Main + "styleSheet",
                            new XElement(
                                Main + "fonts",
                                new XAttribute("count", "1"),
                                new XElement(
                                    Main + "font",
                                    new XElement(Main + "sz", new XAttribute("val", "11")),
                                    new XElement(Main + "name", new XAttribute("val", "Calibri"))
                                )
                            ),
                            new XElement(
                                Main + "fills",
                                new XAttribute("count", "2"),
                                new XElement(
                                    Main + "fill",
                                    new XElement(Main + "patternFill", new XAttribute("patternType", "none"))
                                ),
                                new XElement(
                                    Main + "fill",
                                    new XElement(Main + "patternFill", new XAttribute("patternType", "gray125"))
                                )
                            ),
                            new XElement(
                                Main + "borders",
                                new XAttribute("count", "1"),
                                new XElement(
                                    Main + "border",
                                    new XElement(Main + "left"),
                                    new XElement(Main + "right"),
                                    new XElement(Main + "top"),
                                    new XElement(Main + "bottom"),
                                    new XElement(Main + "diagonal")
                                )
                            ),
                            new XElement(
                                Main + "cellStyleXfs",
                                new XAttribute("count", "1"),
                                new XElement(
                                    Main + "xf",
                                    new XAttribute("numFmtId", "0"),
                                    new XAttribute("fontId", "0"),
                                    new XAttribute("fillId", "0"),
                                    new XAttribute("borderId", "0")
                                )
                            ),
                            new XElement(
                                Main + "cellXfs",
                                new XAttribute("count", "2"),
                                new XElement(
                                    Main + "xf",
                                    new XAttribute("numFmtId", "0"),
                                    new XAttribute("fontId", "0"),
                                    new XAttribute("fillId", "0"),
                                    new XAttribute("borderId", "0"),
                                    new XAttribute("xfId", "0")
                                ),
                                new XElement(
                                    Main + "xf",
                                    new XAttribute("numFmtId", "22"),
                                    new XAttribute("fontId", "0"),
                                    new XAttribute("fillId", "0"),
                                    new XAttribute("borderId", "0"),
                                    new XAttribute("xfId", "0"),
                                    new XAttribute("applyNumberFormat", "1")
                                )
                            )
                        )
                    )
                );

                var data = new XElement(Main + "sheetData");

                for (int r = 0; r < sheet.RowCount; r++)
                {
                    var row = new XElement(
                        Main + "row",
                        new XAttribute("r", (r + 1).ToString(CultureInfo.InvariantCulture))
                    );

                    for (int c = 0; c < sheet.ColumnCount; c++)
                    {
                        XElement cell = CellOf(sheet[r, c], r, c);

                        if (cell != null)
                        {
                            row.Add(cell);
                        }
                    }

                    data.Add(row);
                }

                Put(archive, "xl/worksheets/sheet1.xml", new XDocument(new XElement(Main + "worksheet", data)));
            }
        }

        /// <summary>
        /// Writes cells into a sheet of a workbook, as AutoCAD writes a data link's cells back to its source: each cell of
        /// <paramref name="values"/> that differs from what the sheet shows put at its place from the first cell given; every
        /// other part of the workbook, its styles, its other sheets and its formulas, kept as it was. A cell that shows the same
        /// words, or holds the same number, date or boolean, is not written (12.35 over 12.345 shown in the format 0.00 leaves
        /// 12.345). A cell that holds a number, a date, a time or a boolean keeps its kind and its format where the new words
        /// read as one (10% over 25% leaves 0.1 in the percent format, 05/01/2024 over a date shown dd/mm/yyyy leaves the 5th of
        /// January), else the words are written as an inline string; a number given for a cell of words is written as a number
        /// unless the cell's format is text (@). A cell that holds a formula is left as it is.
        /// </summary>
        /// <param name="path">The workbook's file.</param>
        /// <param name="sheetName">The sheet.</param>
        /// <param name="topRow">The row of the first cell, from nought.</param>
        /// <param name="leftColumn">The column of the first cell, from nought.</param>
        /// <param name="values">The cells.</param>
        /// <returns>The number of cells written.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path, the sheet's name or the values are null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the target range is negative or exceeds Excel's row or column limits.</exception>
        /// <exception cref="ArgumentException">Thrown when the workbook has no such sheet.</exception>
        /// <exception cref="IOException">Thrown when the file cannot be written, as one open in Excel cannot.</exception>
        public static int WriteBack(string path, string sheetName, int topRow, int leftColumn, CadSheet values)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            if (sheetName == null)
            {
                throw new ArgumentNullException(nameof(sheetName));
            }

            if (values == null)
            {
                throw new ArgumentNullException(nameof(values));
            }

            if (
                topRow < 0
                || topRow >= CadSheetRange.MostRows
                || (long)topRow + values.RowCount > CadSheetRange.MostRows
            )
            {
                throw new ArgumentOutOfRangeException(
                    nameof(topRow),
                    topRow,
                    "Row index is outside the valid Excel sheet range."
                );
            }

            if (
                leftColumn < 0
                || leftColumn >= CadSheetRange.MostColumns
                || (long)leftColumn + values.ColumnCount > CadSheetRange.MostColumns
            )
            {
                throw new ArgumentOutOfRangeException(
                    nameof(leftColumn),
                    leftColumn,
                    "Column index is outside the valid Excel sheet range."
                );
            }

            CadWorkbook book = Open(path);
            string sheet = book._names.FirstOrDefault(n =>
                string.Equals(n, sheetName, StringComparison.OrdinalIgnoreCase)
            );

            if (sheet == null || !book._parts.TryGetValue(sheet, out string part))
            {
                throw new ArgumentException("The workbook has no sheet \"" + sheetName + "\".", nameof(sheetName));
            }

            int written = 0;
            CadSheet current = book.ReadSheet(sheet);

            // The sheet is put back into a copy and the copy replaces the workbook (the file a link leads to, where it is one), so
            // that a fault while it is written never leaves the user's workbook without its sheet.
            string target = CadSettingsFile.ResolveLink(Path.GetFullPath(path));
            string temp = CadSettingsFile.TempName(target);

            try
            {
                File.Copy(target, temp);

                using (var file = new FileStream(temp, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                using (var archive = new ZipArchive(file, ZipArchiveMode.Update))
                {
                    XDocument document = Part(archive, part);
                    XElement data = document.Root?.Element(Main + "sheetData");

                    if (data == null)
                    {
                        data = new XElement(Main + "sheetData");
                        document.Root?.Add(data);
                    }

                    for (int r = 0; r < values.RowCount; r++)
                    {
                        for (int c = 0; c < values.ColumnCount; c++)
                        {
                            CadSheetCell held = current[topRow + r, leftColumn + c];

                            if (Same(values[r, c], held))
                            {
                                continue;
                            }

                            XElement cell = FindCell(data, topRow + r, leftColumn + c, true);

                            if (cell.Element(Main + "f") != null)
                            {
                                continue;
                            }

                            CadSheetCell value = Typed(values[r, c], held, book.LookOf(cell)?.Code, book._date1904);

                            string reference =
                                CadSheetRange.ColumnName(leftColumn + c)
                                + (topRow + r + 1).ToString(CultureInfo.InvariantCulture);
                            XAttribute style = cell.Attribute("s");
                            XElement fresh =
                                value.Kind == CadSheetCellKind.Empty
                                    ? new XElement(Main + "c")
                                    : CellOf(value, topRow + r, leftColumn + c, book._date1904)
                                        ?? new XElement(Main + "c");
                            cell.RemoveAll();
                            cell.SetAttributeValue("r", reference);

                            if (style != null)
                            {
                                cell.SetAttributeValue("s", style.Value);
                            }

                            foreach (
                                XAttribute attribute in fresh.Attributes().Where(a => a.Name != "r" && a.Name != "s")
                            )
                            {
                                cell.SetAttributeValue(attribute.Name, attribute.Value);
                            }

                            cell.Add(fresh.Elements());
                            written++;
                        }
                    }

                    GetEntry(archive, part)?.Delete();
                    Put(archive, part, document);
                }

                CadSettingsFile.Replace(temp, target);
            }
            finally
            {
                CadSettingsFile.Discard(temp);
            }

            return written;
        }

        private void Load()
        {
            try
            {
                using (var archive = new ZipArchive(new MemoryStream(_bytes), ZipArchiveMode.Read))
                {
                    XDocument book = Part(archive, "xl/workbook.xml");
                    XDocument rels = Part(archive, "xl/_rels/workbook.xml.rels");
                    var targets = new Dictionary<string, string>(StringComparer.Ordinal);

                    foreach (XElement rel in rels.Descendants(Pack + "Relationship"))
                    {
                        string relId = (string)rel.Attribute("Id");
                        string relTarget = (string)rel.Attribute("Target");

                        if (relId != null && relTarget != null && !targets.ContainsKey(relId))
                        {
                            targets[relId] = relTarget;
                        }
                    }

                    _date1904 =
                        string.Equals(
                            (string)book.Descendants(Main + "workbookPr").FirstOrDefault()?.Attribute("date1904"),
                            "1",
                            StringComparison.Ordinal
                        )
                        || string.Equals(
                            (string)book.Descendants(Main + "workbookPr").FirstOrDefault()?.Attribute("date1904"),
                            "true",
                            StringComparison.OrdinalIgnoreCase
                        );

                    foreach (XElement sheet in book.Descendants(Main + "sheet"))
                    {
                        string name = (string)sheet.Attribute("name");
                        string id = (string)sheet.Attribute(Rel + "id");

                        if (
                            name != null
                            && id != null
                            && targets.TryGetValue(id, out string target)
                            && !_parts.ContainsKey(name)
                        )
                        {
                            _names.Add(name);
                            _parts[name] = NormalizePartPath(target);
                        }
                    }

                    foreach (XElement defined in book.Descendants(Main + "definedName"))
                    {
                        string name = (string)defined.Attribute("name");
                        string reference = defined.Value.Trim();

                        if (
                            name != null
                            && defined.Attribute("localSheetId") == null
                            && !name.StartsWith("_xlnm", StringComparison.OrdinalIgnoreCase)
                            && TryParseDefinedRange(reference, out string owner, out _)
                            && _names.Any(n => string.Equals(n, owner, StringComparison.OrdinalIgnoreCase))
                            && !_ranges.ContainsKey(name)
                        )
                        {
                            _ranges[name] = reference;
                        }
                    }
                }
            }
            catch (Exception exception)
                when (exception is InvalidDataException
                    || exception is System.Xml.XmlException
                    || exception is NullReferenceException
                )
            {
                throw new InvalidDataException(CadTexts.Get("cmd.workbook.the-file-is-not-an-excel"), exception);
            }

            if (_names.Count == 0)
            {
                throw new InvalidDataException(CadTexts.Get("cmd.workbook.the-file-is-not-an-excel-2"));
            }
        }

        /// <summary>Parses a workbook defined-name range such as <c>'Bob''s Sheet'!$A$1:$C$5</c> into sheet name and cell range.</summary>
        internal static bool TryParseDefinedRange(string reference, out string sheet, out string range)
        {
            sheet = string.Empty;
            range = string.Empty;

            if (string.IsNullOrWhiteSpace(reference))
            {
                return false;
            }

            string text = reference.Trim();
            int bang = text.LastIndexOf('!');

            if (bang <= 0 || bang >= text.Length - 1)
            {
                return false;
            }

            string rawSheet = text.Substring(0, bang).Trim();
            string rawRange = text.Substring(bang + 1).Trim();

            if (!CadSheetRange.TryParse(rawRange, out _))
            {
                return false;
            }

            if (rawSheet.Length >= 2 && rawSheet[0] == '\'' && rawSheet[rawSheet.Length - 1] == '\'')
            {
                var unquoted = new StringBuilder(rawSheet.Length - 2);

                for (int i = 1; i < rawSheet.Length - 1; i++)
                {
                    if (rawSheet[i] == '\'')
                    {
                        if (i + 1 < rawSheet.Length - 1 && rawSheet[i + 1] == '\'')
                        {
                            unquoted.Append('\'');
                            i++;
                        }
                        else
                        {
                            return false;
                        }
                    }
                    else
                    {
                        unquoted.Append(rawSheet[i]);
                    }
                }

                sheet = unquoted.ToString();
            }
            else
            {
                if (rawSheet.IndexOfAny(new[] { '(', ')', ',', '+', '-', '*', '/', '=', ':', '\'', '"' }) >= 0)
                {
                    return false;
                }

                sheet = rawSheet;
            }

            range = rawRange;
            return sheet.Length > 0;
        }

        /// <summary>Parses XML text with DTD processing prohibited, throwing <see cref="InvalidDataException"/> on malformed XML or DTDs.</summary>
        internal static XDocument ParseXml(string xml)
        {
            try
            {
                using (var stringReader = new StringReader(xml))
                using (XmlReader reader = XmlReader.Create(stringReader, SafeXmlSettings()))
                {
                    return XDocument.Load(reader);
                }
            }
            catch (XmlException exception)
            {
                throw new InvalidDataException(CadTexts.Get("cmd.workbook.the-xml-content-is-not-valid"), exception);
            }
        }

        private static XmlReaderSettings SafeXmlSettings() =>
            new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersFromEntities = 0,
            };

        private static ZipArchiveEntry GetEntry(ZipArchive archive, string name) =>
            archive.GetEntry(name)
            ?? archive.Entries.FirstOrDefault(e => string.Equals(e.FullName, name, StringComparison.OrdinalIgnoreCase));

        private static string NormalizePartPath(string target)
        {
            string slash = (target ?? string.Empty).Replace('\\', '/');
            string combined = slash.StartsWith("/", StringComparison.Ordinal) ? slash.Substring(1) : "xl/" + slash;
            var segments = new List<string>();

            foreach (string part in combined.Split('/'))
            {
                if (part.Length == 0 || part == ".")
                {
                    continue;
                }

                if (part == "..")
                {
                    if (segments.Count > 0)
                    {
                        segments.RemoveAt(segments.Count - 1);
                    }
                }
                else
                {
                    segments.Add(part);
                }
            }

            return string.Join("/", segments);
        }

        private static XDocument Part(ZipArchive archive, string name)
        {
            ZipArchiveEntry entry = GetEntry(archive, name);

            if (entry == null)
            {
                throw new InvalidDataException(CadTexts.Format("cmd.workbook.the-workbook-has-no-part", name));
            }

            return LoadEntry(entry);
        }

        private static XDocument LoadEntry(ZipArchiveEntry entry)
        {
            if (entry.Length > MaxPartBytes)
            {
                throw new InvalidDataException(
                    CadTexts.Format("cmd.workbook.the-workbook-part-exceeds-the-size", entry.FullName)
                );
            }

            try
            {
                using (Stream raw = entry.Open())
                using (var bounded = new BoundedReadStream(raw, MaxPartBytes))
                using (XmlReader reader = XmlReader.Create(bounded, SafeXmlSettings()))
                {
                    return XDocument.Load(reader);
                }
            }
            catch (XmlException exception)
            {
                throw new InvalidDataException(
                    CadTexts.Format("cmd.workbook.the-workbook-part-is-not-valid", entry.FullName),
                    exception
                );
            }
        }

        private static void Put(ZipArchive archive, string name, XDocument document)
        {
            ZipArchiveEntry entry = archive.CreateEntry(name);

            using (Stream stream = entry.Open())
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                document.Save(writer, SaveOptions.DisableFormatting);
            }
        }

        private static XElement Content(string kind, string key, string value, string type) =>
            new XElement(
                XNamespace.Get("http://schemas.openxmlformats.org/package/2006/content-types") + kind,
                new XAttribute(key, value),
                new XAttribute("ContentType", type)
            );

        /// <summary>The element of a cell for the sheet it is written into; null for an empty cell.</summary>
        private static XElement CellOf(CadSheetCell cell, int row, int column, bool date1904 = false)
        {
            if (cell.Kind == CadSheetCellKind.Empty)
            {
                return null;
            }

            string reference = CadSheetRange.ColumnName(column) + (row + 1).ToString(CultureInfo.InvariantCulture);
            var element = new XElement(Main + "c", new XAttribute("r", reference));

            switch (cell.Kind)
            {
                case CadSheetCellKind.Number:
                    if (double.IsNaN(cell.Number) || double.IsInfinity(cell.Number))
                    {
                        element.Add(new XAttribute("t", "e"), new XElement(Main + "v", "#NUM!"));
                    }
                    else
                    {
                        element.Add(new XElement(Main + "v", cell.Number.ToString("R", CultureInfo.InvariantCulture)));
                    }

                    break;
                case CadSheetCellKind.Date:
                    double serial = date1904 ? cell.Number - 1462.0 : cell.Number;

                    if (double.IsNaN(serial) || double.IsInfinity(serial))
                    {
                        element.Add(new XAttribute("t", "e"), new XElement(Main + "v", "#NUM!"));
                    }
                    else
                    {
                        element.Add(
                            new XAttribute("s", "1"),
                            new XElement(Main + "v", serial.ToString("R", CultureInfo.InvariantCulture))
                        );
                    }

                    break;
                case CadSheetCellKind.Boolean:
                    element.Add(new XAttribute("t", "b"), new XElement(Main + "v", cell.Number != 0.0 ? "1" : "0"));
                    break;
                default:
                    element.Add(
                        new XAttribute("t", "inlineStr"),
                        new XElement(
                            Main + "is",
                            new XElement(Main + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), cell.Text)
                        )
                    );
                    break;
            }

            return element;
        }

        /// <summary>The cell element of a place, the row and the cell made in their order where the sheet has none; null where absent and not asked for.</summary>
        private static XElement FindCell(XElement data, int row, int column, bool make)
        {
            string number = (row + 1).ToString(CultureInfo.InvariantCulture);
            XElement line = data.Elements(Main + "row").FirstOrDefault(r => (string)r.Attribute("r") == number);

            if (line == null)
            {
                if (!make)
                {
                    return null;
                }

                line = new XElement(Main + "row", new XAttribute("r", number));
                XElement after = data.Elements(Main + "row").LastOrDefault(r => RowOf(r) < row + 1);

                if (after == null)
                {
                    data.AddFirst(line);
                }
                else
                {
                    after.AddAfterSelf(line);
                }
            }

            foreach (XElement cell in line.Elements(Main + "c"))
            {
                if (TryRef((string)cell.Attribute("r"), out _, out int at) && at == column)
                {
                    return cell;
                }
            }

            if (!make)
            {
                return null;
            }

            XElement made = new XElement(Main + "c", new XAttribute("r", CadSheetRange.ColumnName(column) + number));
            XElement before = line.Elements(Main + "c")
                .LastOrDefault(c => TryRef((string)c.Attribute("r"), out _, out int at) && at < column);

            if (before == null)
            {
                line.AddFirst(made);
            }
            else
            {
                before.AddAfterSelf(made);
            }

            return made;
        }

        private static int RowOf(XElement row) =>
            int.TryParse((string)row.Attribute("r"), NumberStyles.None, CultureInfo.InvariantCulture, out int number)
                ? number
                : 0;

        /// <summary>
        /// A cell's place, <c>B3</c> as row 2 and column 1; false for a place beyond Excel's sheet, which is 1 048 576 rows by
        /// 16 384 columns (XFD), so that a crafted file cannot ask for billions of rows.
        /// </summary>
        private static bool TryRef(string reference, out int row, out int column) =>
            CadSheetRange.TryEnd(reference, out row, out column) && row >= 0;

        private static string PlainText(XElement container) =>
            container == null
                ? string.Empty
                : string.Concat(
                    container.Descendants(Main + "t").Where(t => t.Parent?.Name != Main + "rPh").Select(t => t.Value)
                );

        private void EnsureStyles(ZipArchive archive)
        {
            if (Volatile.Read(ref _strings) != null)
            {
                return;
            }

            lock (_styleLock)
            {
                if (_strings != null)
                {
                    return;
                }

                var strings = new List<string>();
                var looks = new List<Look>();
                ZipArchiveEntry shared = GetEntry(archive, "xl/sharedStrings.xml");

                if (shared != null)
                {
                    foreach (XElement item in LoadEntry(shared).Descendants(Main + "si"))
                    {
                        strings.Add(PlainText(item));
                    }
                }

                ZipArchiveEntry styles = GetEntry(archive, "xl/styles.xml");

                if (styles != null)
                {
                    XDocument sheet = LoadEntry(styles);
                    var codes = new Dictionary<int, string>();

                    foreach (XElement format in sheet.Descendants(Main + "numFmt"))
                    {
                        if (
                            int.TryParse(
                                (string)format.Attribute("numFmtId"),
                                NumberStyles.None,
                                CultureInfo.InvariantCulture,
                                out int id
                            )
                        )
                        {
                            codes[id] = (string)format.Attribute("formatCode");
                        }
                    }

                    List<XElement> fonts = sheet.Root?.Element(Main + "fonts")?.Elements(Main + "font").ToList()
                        ?? new List<XElement>();
                    List<XElement> fills = sheet.Root?.Element(Main + "fills")?.Elements(Main + "fill").ToList()
                        ?? new List<XElement>();

                    foreach (
                        XElement xf in sheet.Root?.Element(Main + "cellXfs")?.Elements(Main + "xf")
                            ?? Enumerable.Empty<XElement>()
                    )
                    {
                        int.TryParse(
                            (string)xf.Attribute("numFmtId"),
                            NumberStyles.None,
                            CultureInfo.InvariantCulture,
                            out int formatId
                        );
                        int.TryParse(
                            (string)xf.Attribute("fontId"),
                            NumberStyles.None,
                            CultureInfo.InvariantCulture,
                            out int fontId
                        );
                        int.TryParse(
                            (string)xf.Attribute("fillId"),
                            NumberStyles.None,
                            CultureInfo.InvariantCulture,
                            out int fillId
                        );
                        string code = codes.TryGetValue(formatId, out string custom)
                            ? custom
                            : CadNumberFormat.CodeOf(formatId);
                        string horizontal = (string)xf.Element(Main + "alignment")?.Attribute("horizontal");
                        XElement fill =
                            fillId >= 2 && fillId < fills.Count ? fills[fillId].Element(Main + "patternFill") : null;
                        bool solid = string.Equals(
                            (string)fill?.Attribute("patternType"),
                            "solid",
                            StringComparison.OrdinalIgnoreCase
                        );
                        looks.Add(
                            new Look
                            {
                                Code = code,
                                IsDate = CadNumberFormat.IsDate(code),
                                Alignment =
                                    horizontal == "left" ? 1
                                    : horizontal == "center" || horizontal == "centerContinuous" ? 2
                                    : horizontal == "right" ? 3
                                    : 0,
                                Fill = solid ? Rgb((string)fill.Element(Main + "fgColor")?.Attribute("rgb")) : null,
                                FontColor =
                                    fontId < fonts.Count
                                        ? Rgb((string)fonts[fontId].Element(Main + "color")?.Attribute("rgb"))
                                        : null,
                            }
                        );
                    }
                }

                _looks = looks;
                Volatile.Write(ref _strings, strings);
            }
        }

        private static int? Rgb(string argb)
        {
            return
                argb != null
                && argb.Length >= 6
                && int.TryParse(
                    argb.Substring(argb.Length - 6),
                    NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture,
                    out int rgb
                )
                ? rgb
                : (int?)null;
        }

        /// <summary>The look the style of a cell element gives; null for a cell with no style the workbook knows.</summary>
        private Look LookOf(XElement element) =>
            int.TryParse((string)element.Attribute("s"), NumberStyles.None, CultureInfo.InvariantCulture, out int index)
            && index < _looks.Count
                ? _looks[index]
                : null;

        /// <summary>
        /// Whether a value being written is what the cell holds already: the words it shows are the words the workbook shows for
        /// the cell (12.35 over 12.345 in the format 0.00, 0.333333333333 over 1/3), or a number, a date or a boolean of the same
        /// kind has the same value. Such a cell is not written, so that it keeps its type, its format and its formula's result.
        /// </summary>
        private static bool Same(CadSheetCell value, CadSheetCell held)
        {
            if (value.Kind == CadSheetCellKind.Empty || held.Kind == CadSheetCellKind.Empty)
            {
                return value.Kind == held.Kind;
            }

            if (string.Equals(value.Text, held.Text, StringComparison.Ordinal))
            {
                return true;
            }

            return value.Kind == held.Kind && value.Kind != CadSheetCellKind.Text && value.Number.Equals(held.Number);
        }

        /// <summary>
        /// What to write over a cell that changed. A number typed stays a number unless the cell's format is text (@), as Excel
        /// stores a number typed over words. In a cell that holds a number, a date, a time or a boolean the new words stay one
        /// where they read as one (12.5 or 10% or 1,250 or the words its own format makes of a number, 5 January 2024 typed
        /// day first or month first as the cell's format shows it, 12:45 as a part of a day, TRUE), so that a formula that uses
        /// the cell goes on working; words that do not read so are written as words.
        /// </summary>
        private static CadSheetCell Typed(CadSheetCell value, CadSheetCell held, string code, bool date1904)
        {
            string text = value.Text.Trim();

            switch (held.Kind)
            {
                case CadSheetCellKind.Text:
                    return value.Kind == CadSheetCellKind.Number && !IsTextFormat(code)
                        ? value
                        : CadSheetCell.OfText(value.Text);
                case CadSheetCellKind.Number:
                    return value.Kind == CadSheetCellKind.Number ? value
                        : TryNumber(text, code, date1904, out double number)
                            ? new CadSheetCell(CadSheetCellKind.Number, value.Text, number)
                        : CadSheetCell.OfText(value.Text);
                case CadSheetCellKind.Date:
                    return value.Kind == CadSheetCellKind.Date ? value
                        : TryDate(text, code, held.Number, date1904, out double days)
                            ? new CadSheetCell(CadSheetCellKind.Date, value.Text, days)
                        : CadSheetCell.OfText(value.Text);
                case CadSheetCellKind.Boolean:
                    return value.Kind == CadSheetCellKind.Boolean ? value
                        : string.Equals(text, "TRUE", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(text, "FALSE", StringComparison.OrdinalIgnoreCase)
                            ? new CadSheetCell(
                                CadSheetCellKind.Boolean,
                                text.ToUpperInvariant(),
                                string.Equals(text, "TRUE", StringComparison.OrdinalIgnoreCase) ? 1.0 : 0.0
                            )
                        : CadSheetCell.OfText(value.Text);
                default:
                    return value;
            }
        }

        /// <summary>The date shapes with a time after each: none, 13:05, 13:05:30, 1:05 PM and 1:05:30 PM.</summary>
        private static string[] DatesOf(string[] dates) =>
            dates
                .SelectMany(d => new[] { d, d + " H:mm", d + " H:mm:ss", d + " h:mm tt", d + " h:mm:ss tt" }) // not translated: a format or a field code
                .ToArray();

        private static bool IsTextFormat(string code) => code != null && code.Trim() == "@";

        /// <summary>
        /// Reads words as the date or the time of a cell: tried month first and day first, in the shapes a sheet shows
        /// (5/1/2024, 05-01-2024, 5-Jan, 5 Jan 2024, with a time after), and accepted only where the cell's own format shows
        /// the date as typed, so that 05/01/2024 in the format dd/mm/yyyy is 5 January and not 1 May. A format with no year
        /// takes the year the cell holds; a format of a time alone takes the words as a part of a day.
        /// </summary>
        /// <param name="text">The words.</param>
        /// <param name="code">The number format code of the cell.</param>
        /// <param name="held">The value the cell holds, as the days since 30 December 1899.</param>
        /// <param name="date1904">Whether the workbook counts its dates from 1904.</param>
        /// <param name="days">The days since 30 December 1899 (1900 system whatever the workbook counts from), where true.</param>
        private static bool TryDate(string text, string code, double held, bool date1904, out double days)
        {
            days = 0.0;
            string shape =
                string.IsNullOrEmpty(code) || code.Equals("General", StringComparison.OrdinalIgnoreCase)
                    ? "m/d/yyyy"
                    : code;
            string letters = LettersOf(shape);
            bool timeOnly =
                letters.IndexOf('d') < 0
                && letters.IndexOf('y') < 0
                && letters.IndexOf("mmm", StringComparison.Ordinal) < 0;
            bool noYear = letters.IndexOf('y') < 0;
            double offset = date1904 ? 1462.0 : 0.0;
            DateTime heldDay = new DateTime(1899, 12, 30).AddDays(Math.Floor(Math.Min(Math.Max(held, 0.0), 2958465.0)));

            foreach (string pattern in timeOnly ? TimePatterns : DatePatterns)
            {
                if (
                    !DateTime.TryParseExact(
                        text,
                        pattern,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AllowWhiteSpaces,
                        out DateTime moment
                    )
                )
                {
                    continue;
                }

                double candidate;

                if (timeOnly)
                {
                    candidate = moment.TimeOfDay.TotalDays;
                }
                else
                {
                    try
                    {
                        DateTime day = noYear
                            ? new DateTime(heldDay.Year, moment.Month, moment.Day).Add(moment.TimeOfDay)
                            : moment;
                        candidate = (day - new DateTime(1899, 12, 30)).TotalDays;
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                        continue;
                    }
                }

                if (
                    string.Equals(
                        CadNumberFormat.Format(timeOnly ? candidate : candidate - offset, shape, date1904),
                        text,
                        StringComparison.Ordinal
                    )
                )
                {
                    days = candidate + (timeOnly ? offset : 0.0);
                    return true;
                }
            }

            return false;
        }

        /// <summary>The letters of a number format outside quotes, brackets and escapes, in lower case: what shows a day, a month, a year or a time.</summary>
        private static string LettersOf(string code)
        {
            var letters = new StringBuilder();
            bool quoted = false;

            for (int i = 0; i < code.Length; i++)
            {
                char ch = code[i];

                if (ch == '"')
                {
                    quoted = !quoted;
                }
                else if (!quoted && (ch == '\\' || ch == '_'))
                {
                    i++;
                }
                else if (!quoted && ch == '[')
                {
                    int close = code.IndexOf(']', i + 1);
                    i = close < 0 ? code.Length : close;
                }
                else if (!quoted && char.IsLetter(ch))
                {
                    letters.Append(char.ToLowerInvariant(ch));
                }
            }

            return letters.ToString();
        }

        /// <summary>
        /// Reads words as the number of a cell: plain (12.5), a percentage (10% is 0.1), grouped by thousands (1,250), or the
        /// number inside the words the cell's own format makes of it (7.5 for 7.5 mm), accepted only where the format shows it
        /// as typed.
        /// </summary>
        private static bool TryNumber(string text, string code, bool date1904, out double number)
        {
            bool percent = text.EndsWith("%", StringComparison.Ordinal);
            string body = percent ? text.Substring(0, text.Length - 1).TrimEnd() : text;

            if (
                (
                    double.TryParse(body, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                    || (
                        Grouped.IsMatch(body)
                        && double.TryParse(
                            body.Replace(",", string.Empty),
                            NumberStyles.Float,
                            CultureInfo.InvariantCulture,
                            out number
                        )
                    )
                )
                && !double.IsNaN(number)
                && !double.IsInfinity(number)
            )
            {
                number = percent ? number / 100.0 : number;
                return true;
            }

            Match inside = Embedded.Match(text);

            if (
                inside.Success
                && double.TryParse(
                    inside.Value.Replace(",", string.Empty),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out number
                )
                && string.Equals(CadNumberFormat.Format(number, code, date1904), text, StringComparison.Ordinal)
            )
            {
                return true;
            }

            number = 0.0;
            return false;
        }

        /// <summary>The value of a cell element with the look its style gives; null for a cell with no value and no look.</summary>
        private CadSheetCell ValueOf(XElement element)
        {
            string type = (string)element.Attribute("t");
            string raw = (string)element.Element(Main + "v");
            Look look = LookOf(element);
            CadSheetCell cell;

            if (type == "inlineStr")
            {
                cell = CadSheetCell.OfText(PlainText(element.Element(Main + "is")));
            }
            else if (raw == null)
            {
                cell = CadSheetCell.Empty;
            }
            else if (type == "s")
            {
                cell =
                    int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out int at)
                    && at < _strings.Count
                        ? CadSheetCell.OfText(_strings[at])
                        : CadSheetCell.Empty;
            }
            else if (type == "str" || type == "e")
            {
                cell = CadSheetCell.OfText(raw);
            }
            else if (type == "b")
            {
                cell = new CadSheetCell(
                    CadSheetCellKind.Boolean,
                    raw == "1" ? "TRUE" : "FALSE",
                    raw == "1" ? 1.0 : 0.0
                );
            }
            else if (
                type == "d"
                && DateTime.TryParse(
                    raw,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out DateTime moment
                )
            )
            {
                DateTime utcOrLocal = moment.Kind == DateTimeKind.Local ? moment.ToUniversalTime() : moment;
                DateTime origin =
                    utcOrLocal >= new DateTime(1900, 1, 1, 0, 0, 0, utcOrLocal.Kind)
                    && utcOrLocal < new DateTime(1900, 3, 1, 0, 0, 0, utcOrLocal.Kind)
                        ? new DateTime(1899, 12, 31, 0, 0, 0, utcOrLocal.Kind)
                        : new DateTime(1899, 12, 30, 0, 0, 0, utcOrLocal.Kind);
                double days = (utcOrLocal - origin).TotalDays;
                string code =
                    look != null
                    && !string.IsNullOrEmpty(look.Code)
                    && !look.Code.Equals("General", StringComparison.OrdinalIgnoreCase)
                        ? look.Code
                        : "m/d/yyyy";
                cell = new CadSheetCell(CadSheetCellKind.Date, CadNumberFormat.Format(days, code, false), days);
            }
            else if (
                double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                && !double.IsNaN(number)
                && !double.IsInfinity(number)
            )
            {
                bool date = look != null && look.IsDate;
                double stored = date && _date1904 ? number + 1462.0 : number;
                cell = new CadSheetCell(
                    date ? CadSheetCellKind.Date : CadSheetCellKind.Number,
                    CadNumberFormat.Format(number, look?.Code, _date1904),
                    stored
                );
            }
            else
            {
                cell = CadSheetCell.OfText(raw);
            }

            if (look == null || (look.Alignment == 0 && look.Fill == null && look.FontColor == null))
            {
                return cell.Kind == CadSheetCellKind.Empty ? null : cell;
            }

            return new CadSheetCell(cell.Kind, cell.Text, cell.Number)
            {
                Alignment = look.Alignment,
                Fill = look.Fill,
                FontColor = look.FontColor,
            };
        }

        /// <summary>What a cell style of the workbook says: the number format, its alignment, fill and font colour.</summary>
        private sealed class Look
        {
            internal string Code;
            internal bool IsDate;
            internal int Alignment;
            internal int? Fill;
            internal int? FontColor;
        }

        /// <summary>Read-only stream wrapper that aborts when decompressed bytes exceed a configured cap.</summary>
        private sealed class BoundedReadStream : Stream
        {
            private readonly Stream _inner;
            private readonly long _limit;
            private long _read;

            internal BoundedReadStream(Stream inner, long limit)
            {
                _inner = inner;
                _limit = limit;
            }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position
            {
                get => _read;
                set => throw new NotSupportedException();
            }

            public override void Flush() { }

            public override int Read(byte[] buffer, int offset, int count)
            {
                int n = _inner.Read(buffer, offset, count);
                _read += n;

                if (_read > _limit)
                {
                    throw new InvalidDataException(CadTexts.Get("cmd.workbook.the-workbook-part-exceeds-the-maximum"));
                }

                return n;
            }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
