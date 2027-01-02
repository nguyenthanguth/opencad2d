using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using OpenCAD2D.SheetSets;

namespace OpenCAD2D
{
    /// <summary>
    /// One thing a publish does, in the order of the list: a sheet plotted to a PDF, printed on a printer, or passed over, with
    /// the settings it is plotted by (<see cref="CadPublishList.Plan"/>). A window's writers carry the steps out.
    /// </summary>
    public sealed class CadPublishStep
    {
        internal CadPublishStep(CadPublishSheet sheet)
        {
            Sheet = sheet;
        }

        /// <summary>Gets the sheet.</summary>
        public CadPublishSheet Sheet { get; }

        /// <summary>Gets how the sheet is plotted: its page setup, as the list's options leave it. Null where the sheet is passed over.</summary>
        public CadPlotSettings Settings { get; internal set; }

        /// <summary>Gets the name of the printer of Windows the sheet is printed on; null for a sheet that goes to a PDF or is passed over.</summary>
        public string Printer { get; internal set; }

        /// <summary>Gets the PDF the sheet is written to; null for a sheet that is printed or passed over. Sheets of one multi-sheet PDF name the same file.</summary>
        public string File { get; internal set; }

        /// <summary>Gets why the sheet is passed over: its status, or that its plot area is empty; null where it is published.</summary>
        public string Skipped { get; internal set; }

        /// <summary>Gets the display box for a Display page setup (the open drawing's live view, else viewport 1's saved view for a layout, or empty).</summary>
        internal DisplayBox Display { get; set; } = DisplayBox.Empty;
    }

    /// <summary>
    /// The sheet list of the Publish dialog and of -PUBLISH, with the options that go with it: the Model and the layouts of
    /// the drawing open and of drawings added from files, in the order they are to be published, each with the page setup it is
    /// plotted by. The list is read from and written to a sheet list file (<see cref="Load"/>, <see cref="Save"/>), and
    /// <see cref="Plan"/> says what a publish does with each sheet. Nothing here draws or writes a plot: a window's writers carry
    /// the plan out, with the PDF writer and the printers it has.
    /// </summary>
    public sealed class CadPublishList
    {
        private const string InvalidNameLetters = "<>/\\\":?*|";
        private static readonly string[] KnownSections =
        {
            "DWF6Version",
            "DWF6MinorVersion",
            "Target",
            "SheetSet Properties", // not translated: a key of the sheet list file (.dsd)
        };

        private readonly List<CadPublishSheet> _sheets = new List<CadPublishSheet>();
        private readonly Dictionary<string, CadDocument> _documents = new Dictionary<string, CadDocument>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly Dictionary<string, CadPublishDrawing> _read = new Dictionary<string, CadPublishDrawing>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly Dictionary<string, CadImportedSetups> _imported = new Dictionary<string, CadImportedSetups>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly object _reading = new object();
        private long _clock;
        private int _reads;
        private List<CadPublishSheet> _ahead;
        private CadDsdFile _kept;
        private CadPublishOptions _options = new CadPublishOptions();
        private Dictionary<CadPublishSheet, DisplayBox> _capturedDisplays;
        private string _plotStyleFolder;

        /// <summary>Makes an empty list for the drawing open.</summary>
        /// <param name="current">The drawing open, plotted as it stands where a sheet is of it; null for none.</param>
        public CadPublishList(CadDocument current)
        {
            Current = current;
        }

        /// <summary>Gets the drawing open, whose sheets are plotted with the edits not saved yet; null for none.</summary>
        public CadDocument Current { get; }

        /// <summary>
        /// Gets or sets the bytes of memory the drawings the list reads from files are held by together, the one asked for last, and
        /// the one a publish wants next, whatever they weigh. Where it is not set they are held by the machine's memory
        /// (<see cref="FreeMemory"/>): a quarter of what they hold and what is still free, so that with 16 GB free some forty
        /// drawings of 200 000 lines stay, and fewer as the memory grows short.
        /// </summary>
        internal long? Budget { get; set; }

        /// <summary>Gets or sets what says the bytes of memory still free.</summary>
        internal Func<long> FreeMemory { get; set; } = CadFreeMemory.Bytes;

        /// <summary>Gets how many times the list has read a drawing from its file.</summary>
        internal int Reads => _reads;

        /// <summary>
        /// Gets or sets the folder the plot style tables are read from for the drawings the list opens itself, so that a sheet of
        /// one plots with the table its page setup names as a sheet of the drawing open does (<see cref="CadDocument.PlotStyleFolder"/>):
        /// that of <see cref="Current"/> until one is set, and none where no drawing is open either, when only the tables the
        /// presenter makes are found. Setting it gives the folder to the drawings already opened as well.
        /// </summary>
        public string PlotStyleFolder
        {
            get => _plotStyleFolder ?? Current?.PlotStyleFolder ?? string.Empty;
            set
            {
                _plotStyleFolder = value;

                foreach (CadDocument opened in _documents.Values)
                {
                    opened.PlotStyleFolder = PlotStyleFolder;
                }

                foreach (CadPublishDrawing read in _read.Values)
                {
                    if (read.Document != null)
                    {
                        read.Document.PlotStyleFolder = PlotStyleFolder;
                    }
                }
            }
        }

        /// <summary>Gets or sets the session of <see cref="Current"/>, whose live views are plotted for Display sheets of the open drawing.</summary>
        internal CadCommandSession Session { get; set; }

        /// <summary>
        /// Reads the live display box of each loaded sheet from <paramref name="session"/> on the calling thread and keeps
        /// those plain values for <see cref="Plan"/>, clearing <see cref="Session"/> so a worker
        /// thread never reads session or UI view state.
        /// </summary>
        internal void SnapshotDisplays(CadCommandSession session)
        {
            _capturedDisplays = ReadDisplays(session);
            Session = null;
        }

        /// <summary>
        /// Captures the plain display box of each loaded sheet on the calling thread (reusing any values already taken by
        /// <see cref="SnapshotDisplays"/>, else reading <see cref="Session"/> once here) for hand-off to a worker thread.
        /// </summary>
        internal IReadOnlyDictionary<CadPublishSheet, DisplayBox> CaptureDisplays() =>
            _capturedDisplays != null
                ? new Dictionary<CadPublishSheet, DisplayBox>(_capturedDisplays)
                : ReadDisplays(Session);

        private Dictionary<CadPublishSheet, DisplayBox> ReadDisplays(CadCommandSession session)
        {
            var displays = new Dictionary<CadPublishSheet, DisplayBox>(_sheets.Count);

            foreach (CadPublishSheet sheet in _sheets)
            {
                // A drawing read from a file is shown by no view: what it plots is noted with the drawing.
                if (sheet.Source == null && sheet.Document != null && sheet.Space != null)
                {
                    displays[sheet] = CadCommands.DisplayOf(session, sheet.Document, sheet.Space);
                }
            }

            return displays;
        }

        /// <summary>Gets the sheets, in the order they are published.</summary>
        public IReadOnlyList<CadPublishSheet> Sheets => _sheets;

        /// <summary>Gets or sets where the sheets go and how, the options that the list file keeps and the dialog sets.</summary>
        /// <exception cref="ArgumentNullException">Thrown when the options set are null.</exception>
        public CadPublishOptions Options
        {
            get => _options;
            set => _options = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Gets or sets the plot stamp every sheet is given, as AutoCAD's Include plot stamp; null for none.</summary>
        public CadPlotStamp PlotStamp { get; set; }

        /// <summary>Gets or sets whether the text of SHX fonts is written as words too, as PDFSHX 1 does.</summary>
        public bool PdfShx { get; set; }

        /// <summary>Gets or sets the PLOTTRANSPARENCYOVERRIDE mode (0 never, 1 obey each sheet's setting, 2 always).</summary>
        public int PlotTransparencyOverride { get; set; } = 1;

        /// <summary>
        /// Gets or sets the name of the sheet set the sheets are of, as the list a sheet set builds says; null for a list that is
        /// of no sheet set. A list file saved from a sheet set's list says <c>IsSheetSet=TRUE</c> and <c>SheetSet Name=</c> this.
        /// </summary>
        public string SheetSetName { get; set; }

        /// <summary>Gets or sets the file of the sheet set the sheets are of; null for a list of no sheet set.</summary>
        internal string SheetSetFile { get; set; }

        /// <summary>
        /// Adds the Model and the layouts of the drawing open, as the Publish dialog lists them when it opens: Model first and
        /// the layouts in the order of their tabs, each as the drawing's name and the space's joined by a hyphen
        /// (<c>plan-level2-Model</c>, <c>plan-level2-Layout1</c>), by <see cref="CadPublishOptions.IncludeModel"/> and
        /// <see cref="CadPublishOptions.IncludeLayouts"/>. A sheet the list has already is not added again.
        /// </summary>
        /// <returns>The sheets added, in order; empty where there is no drawing open or all were listed.</returns>
        public IReadOnlyList<CadPublishSheet> AddCurrentDrawing() =>
            Current == null ? new CadPublishSheet[0] : AddSheetsOf(Current);

        /// <summary>
        /// Adds the sheets of a drawing open in the window, as it stands, those the list has already left out; sheets added from
        /// its file later are of it too.
        /// </summary>
        internal void AddOpenDrawing(CadDocument document)
        {
            if (document.HasFile && !ReferenceEquals(document, Current))
            {
                _documents[Path.GetFullPath(document.FileName)] = document;
            }

            AddSheetsOf(document);
        }

        /// <summary>
        /// Adds the sheets of a drawing file, as Add Sheets does: the drawing read with the readers of the presenter (a DWG or
        /// a DXF), its Model and layouts listed by <see cref="CadPublishOptions.IncludeModel"/> and
        /// <see cref="CadPublishOptions.IncludeLayouts"/>. The drawing that is open is used as it stands, not read again.
        /// </summary>
        /// <param name="path">The drawing's file.</param>
        /// <param name="problem">Why nothing was added: <c>Drawing not found</c> or <c>Drawing failed to load: …</c>; null where the drawing was read.</param>
        /// <returns>The sheets added, in order; empty where the drawing was not read or all its sheets were listed.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        public IReadOnlyList<CadPublishSheet> AddDrawing(string path, out string problem)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            if (!Find(path, out CadDocument open, out CadPublishDrawing read, out _, out problem))
            {
                return new CadPublishSheet[0];
            }

            return open != null ? AddSheetsOf(open) : AddSheetsOf(read);
        }

        /// <summary>
        /// Adds one layout (or the Model) of a drawing file under a name of the caller's, as a sheet set's sheet is listed. The
        /// sheet is added whatever happens to the drawing: where the file is not there, cannot be read or has no such layout, its
        /// <see cref="CadPublishSheet.Status"/> says so and <see cref="Plan"/> passes it over. The drawing that is open is used as
        /// it stands, any other is read from its file, once for all its sheets.
        /// </summary>
        /// <param name="path">The drawing's file.</param>
        /// <param name="layoutName">The layout's name, or <c>Model</c>.</param>
        /// <param name="name">The name in the list (<c>A-101 Ground floor plan</c>); another sheet's name already in the list makes it <c>A-101 Ground floor plan (2)</c>.</param>
        /// <returns>The sheet, last in the list.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        public CadPublishSheet AddLayout(string path, string layoutName, string name)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            if (layoutName == null)
            {
                throw new ArgumentNullException(nameof(layoutName));
            }

            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            string full = path;

            try
            {
                full = Path.GetFullPath(path);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                // A path that is no path is kept as it is: the sheet is then a drawing not found.
            }

            var sheet = new CadPublishSheet(UniqueName(name), full, layoutName);
            Resolve(sheet, full);
            _sheets.Add(sheet);
            return sheet;
        }

        /// <summary>
        /// Adds a sheet of a space of a drawing, whether the drawing has a file or not, under a name of the caller's and with a
        /// change to its settings. The same space may be added more than once, each time plotted its own way (a window, a sheet
        /// or a scale of its own): three frames of one model space are three sheets.
        /// </summary>
        /// <param name="document">The drawing, plotted as it stands.</param>
        /// <param name="space">The space of that drawing.</param>
        /// <param name="name">The name in the list; another sheet's name already in the list makes it <c>name (2)</c>.</param>
        /// <param name="adjust">What is changed in the settings the page setup gives, each time <see cref="Plan"/> reads them; null for none.</param>
        /// <returns>The sheet, last in the list.</returns>
        internal CadPublishSheet AddSheet(
            CadDocument document,
            CadSpace space,
            string name,
            Action<CadPlotSettings> adjust
        )
        {
            var sheet = new CadPublishSheet(
                UniqueName(name),
                document.HasFile ? document.FileName : string.Empty,
                space.Name
            )
            {
                Document = document,
                Space = space,
                Status = CadPublishSheet.Loaded,
                Adjust = adjust,
            };
            _sheets.Add(sheet);
            return sheet;
        }

        /// <summary>The drawing of a file as the list holds it (the open one, or one read), null where it is not there or cannot be read.</summary>
        internal CadDocument DrawingOf(string path) =>
            Find(path, out CadDocument open, out CadPublishDrawing read, out _, out _) ? open ?? read.Open() : null;

        /// <summary>
        /// The name of the layout of a drawing file that has a handle, or where none has a name; null where neither is there
        /// or the drawing cannot be read. A sheet set's sheet may name a layout renamed since.
        /// </summary>
        internal string LayoutNameOf(string path, string handle, string name)
        {
            if (!Find(path, out CadDocument open, out CadPublishDrawing read, out _, out _))
            {
                return null;
            }

            if (open != null)
            {
                return CadSheetSetDrawings.Find(open.Database, handle, name, out _)?.LayoutName;
            }

            (string Handle, string Name) found = string.IsNullOrEmpty(handle)
                ? default
                : read.Layouts.FirstOrDefault(l => string.Equals(l.Handle, handle, StringComparison.OrdinalIgnoreCase));

            return found.Name
                ?? read.Layouts.FirstOrDefault(l =>
                    string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)
                ).Name;
        }

        private IReadOnlyList<CadPublishSheet> AddSheetsOf(CadDocument document)
        {
            var added = new List<CadPublishSheet>();
            string file = document.HasFile ? document.FileName : string.Empty;
            string drawing = Path.GetFileNameWithoutExtension(document.Title);

            foreach (CadSpace space in document.Spaces)
            {
                if (space.IsModel ? !_options.IncludeModel : !_options.IncludeLayouts)
                {
                    continue;
                }

                if (
                    _sheets.Any(s =>
                        string.Equals(s.DrawingFile, file, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(s.LayoutName, space.Name, StringComparison.OrdinalIgnoreCase)
                        && s.Source == null
                        && ReferenceEquals(s.Held, document)
                    )
                )
                {
                    continue;
                }

                var sheet = new CadPublishSheet(UniqueName(drawing + "-" + space.Name), file, space.Name)
                {
                    Document = document,
                    Space = space,
                    Status = CadPublishSheet.Loaded,
                };
                _sheets.Add(sheet);
                added.Add(sheet);
            }

            return added;
        }

        private IReadOnlyList<CadPublishSheet> AddSheetsOf(CadPublishDrawing read)
        {
            var added = new List<CadPublishSheet>();
            string drawing = Path.GetFileNameWithoutExtension(read.Title);

            foreach (CadPublishDrawing.Space space in read.Spaces)
            {
                if (space.IsModel ? !_options.IncludeModel : !_options.IncludeLayouts)
                {
                    continue;
                }

                if (
                    _sheets.Any(s =>
                        ReferenceEquals(s.Source, read)
                        && string.Equals(s.LayoutName, space.Name, StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    continue;
                }

                var sheet = new CadPublishSheet(UniqueName(drawing + "-" + space.Name), read.Path, space.Name)
                {
                    Status = CadPublishSheet.Loaded,
                };
                sheet.Take(read);
                _sheets.Add(sheet);
                added.Add(sheet);
            }

            return added;
        }

        /// <summary>
        /// Finds the drawing of a file: the one open (<paramref name="open"/>), or the one the list read or reads here
        /// (<paramref name="read"/>). False, with the status and the words for it, where the file is not there or cannot be read.
        /// </summary>
        private bool Find(
            string path,
            out CadDocument open,
            out CadPublishDrawing read,
            out string status,
            out string problem
        )
        {
            open = null;
            read = null;
            problem = null;
            status = CadPublishSheet.Loaded;
            string full;

            try
            {
                full = Path.GetFullPath(path);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                status = CadPublishSheet.DrawingNotFound;
                problem = status;
                return false;
            }

            if (Current != null && Current.HasFile && SamePath(Current.FileName, full))
            {
                open = Current;
                return true;
            }

            if (_documents.TryGetValue(full, out open) || _read.TryGetValue(full, out read))
            {
                return true;
            }

            if (!CadShareProbe.Shared.FileExists(full))
            {
                status = CadPublishSheet.DrawingNotFound;
                problem = status;
                return false;
            }

            lock (_reading)
            {
                // Read meanwhile by another thread, as a tool's handler on the window's: a drawing is never read twice at once.
                if (_read.TryGetValue(full, out read))
                {
                    return true;
                }

                MakeRoom(CadPublishDrawing.WeightOf(full), null);
                CadDocument opened = ReadFile(full, out problem);

                if (opened == null)
                {
                    status = CadPublishSheet.DrawingFailedToLoad;
                    return false;
                }

                read = new CadPublishDrawing(this, full, opened) { Used = ++_clock };
                _read[full] = read;
                return true;
            }
        }

        private CadDocument ReadFile(string full, out string problem)
        {
            problem = null;
            _reads++;

            try
            {
                CadDocument opened = CadDocument.Open(full);
                opened.PlotStyleFolder = PlotStyleFolder;
                return opened;
            }
            catch (Exception exception)
                when (exception is FormatException
                    || exception is NotSupportedException
                    || exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is InvalidOperationException
                )
            {
                GeometryHelperLog.Warn("CadPublishList: " + full + " could not be read.", exception);
                problem = CadPublishSheet.DrawingFailedToLoad + ": " + exception.Message;
                return null;
            }
        }

        /// <summary>The drawing of a file the list read, read again where it was let go; null where it cannot be read any more.</summary>
        internal CadDocument Open(CadPublishDrawing read)
        {
            lock (_reading)
            {
                read.Used = ++_clock;

                if (read.Document == null)
                {
                    MakeRoom(read.Weight, read);

                    if (CadShareProbe.Shared.FileExists(read.Path))
                    {
                        read.Document = ReadFile(read.Path, out _);
                    }
                }

                return read.Document;
            }
        }

        /// <summary>
        /// Says the order the drawings of sheets are to be asked for in, until what is returned is disposed: while there is
        /// no room for all, those wanted last are let go first. A telling inside another, as of a publish a tool's handler
        /// starts, gives the order back to the one outside.
        /// </summary>
        internal IDisposable Ahead(IEnumerable<CadPublishSheet> sheets)
        {
            lock (_reading)
            {
                var ordered = new Ordered(this, _ahead);
                _ahead = sheets.ToList();
                return ordered;
            }
        }

        /// <summary>Says the order told by <see cref="Ahead"/> has come to a sheet: those before it are done with.</summary>
        internal void Reached(CadPublishSheet sheet)
        {
            lock (_reading)
            {
                int at = _ahead?.IndexOf(sheet) ?? -1;

                if (at > 0)
                {
                    _ahead.RemoveRange(0, at);
                }
            }
        }

        // Lets drawings go until what is about to be read has room in the budget: those no sheet ahead wants, the one asked
        // for last first, then the one wanted latest. With no order told, the one asked for last goes first: the drawings
        // first read stay, and a list published in its order reads again only those there was no room for.
        private void MakeRoom(long incoming, CadPublishDrawing keep)
        {
            // Where each drawing is next wanted in the order told, and how long the one about to be read is.
            var next = new Dictionary<CadPublishDrawing, int>();
            int until = -1;

            for (int i = 0; i < (_ahead?.Count ?? 0); i++)
            {
                CadPublishDrawing source = _ahead[i].Source;

                if (source != null && !next.ContainsKey(source))
                {
                    next.Add(source, i);
                }

                // One wanted again before the last sheet of the one about to be read is one its sheets take turns with.
                if (source != null && source == keep)
                {
                    until = i;
                }
            }

            var held = _read
                .Values.Where(d => d.Document != null && d != keep)
                .Select(d => (Drawing: d, Next: next.TryGetValue(d, out int at) ? at : int.MaxValue))
                .OrderByDescending(h => h.Next)
                .ThenByDescending(h => h.Drawing.Used)
                .ThenBy(h => h.Drawing.Path, StringComparer.Ordinal)
                .ToList();

            foreach ((CadPublishDrawing drawing, _) in held)
            {
                drawing.Measure();
            }

            long total = held.Sum(h => h.Drawing.Weight);
            // The rest of the memory is for the PDF being made and whatever else runs.
            long budget = Budget ?? ((FreeMemory() + total) / 4);
            long gone = 0;

            for (int i = 0; i < held.Count; i++)
            {
                (CadPublishDrawing drawing, int wanted) = held[i];

                // The last looked at is the one wanted soonest: of two drawings that take turns it stays whatever it
                // weighs, so that neither is read for every sheet.
                if (total + incoming <= budget || (i == held.Count - 1 && wanted < until))
                {
                    break;
                }

                total -= drawing.Weight;
                gone += drawing.Weight;
                LetGo(drawing);
            }

            // Much let go is collected now: left to the runtime, it is still there as the next is read. Beside the reading
            // and not before it, so that the window does not stand still for it.
            if (gone > 0 && gone >= Math.Min(budget / 4, 32L * 1024 * 1024))
            {
                GC.Collect(2, GCCollectionMode.Forced, false);
            }
        }

        // What a publish asks of the drawing's sheets is noted first, so that planning it need not read the drawing again.
        private void LetGo(CadPublishDrawing drawing)
        {
            CadDocument document = drawing.Document;

            if (document == null)
            {
                return;
            }

            // Out of the held ones first: a file read while its sheets are looked at must not let it go again.
            drawing.Document = null;

            foreach (CadPublishSheet sheet in _sheets)
            {
                if (ReferenceEquals(sheet.Source, drawing) && sheet.Facts == null && sheet.HasSpace)
                {
                    sheet.Facts = Note(sheet, document);
                }
            }
        }

        private CadSheetFacts Note(CadPublishSheet sheet, CadDocument document)
        {
            string status = sheet.Status;

            try
            {
                CadSpace space = CadPublishSheet.SpaceOf(document, sheet.LayoutName);
                CadPlotSettings settings = SettingsOf(sheet, document, space);
                var facts = new CadSheetFacts
                {
                    Settings = settings,
                    Status = sheet.Status,
                    Display = CadCommands.DisplayOf(null, document, space),
                };
                facts.Empty = settings != null && CadPlotPage.Compute(document, space, settings, facts.Display).IsEmpty;
                return facts;
            }
            catch (Exception exception)
                when (exception is InvalidOperationException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                // Nothing noted: the plan reads the drawing again, and meets the fault where it is told of.
                GeometryHelperLog.Warn("CadPublishList: " + sheet.Name + " could not be looked at.", exception);
                return null;
            }
            finally
            {
                sheet.Status = status;
            }
        }

        // A drawing whose file was written or taken away since it was read is read as it is now, with its sheets, whether it
        // is held or not: what is published does not depend on what the list had room for.
        private void ReadChanged()
        {
            var changed = _sheets.Select(s => s.Source).Where(d => d != null).Distinct().Where(d => d.Changed).ToList();

            foreach (CadPublishDrawing drawing in changed)
            {
                Forget(drawing);
            }
        }

        private void Forget(CadPublishDrawing drawing)
        {
            _read.Remove(drawing.Path);
            _imported.Remove(drawing.Path);

            foreach (CadPublishSheet sheet in _sheets)
            {
                if (ReferenceEquals(sheet.Source, drawing))
                {
                    sheet.Document = null;
                    sheet.Space = null;
                    Resolve(sheet, sheet.DrawingFile);
                }
            }
        }

        /// <summary>
        /// Reads again the file of a drawing open in the window, saved since the list read it: its sheets are of the drawing as
        /// the file holds it now. A file the list did not read, and one it holds as the open drawing itself, is left as it is.
        /// </summary>
        /// <param name="saved">The drawing open, just saved.</param>
        internal void Reread(CadDocument saved)
        {
            string path = Path.GetFullPath(saved.FileName);

            if (_read.TryGetValue(path, out CadPublishDrawing read) && !_documents.ContainsKey(path))
            {
                Forget(read);
            }
        }

        private static bool SamePath(string a, string b) =>
            string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

        /// <summary>A name no sheet has, letters of either case the same: the name given, or with <c> (2)</c>, <c> (3)</c> after it.</summary>
        private string UniqueName(string name, CadPublishSheet except = null)
        {
            string tried = name;

            for (int n = 2; _sheets.Any(s => !ReferenceEquals(s, except) && NameIs(s, tried)); n++)
            {
                tried = name + " (" + n.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
            }

            return tried;
        }

        private static bool NameIs(CadPublishSheet sheet, string name) =>
            string.Equals(sheet.Name, name, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Copy Selected Sheets: copies sheets of the list, each copy just below its original under the name AutoCAD gives it,
        /// <c>plan-Layout1-Copy(1)</c>, then <c>-Copy(2)</c> and on where that is taken. A copy is of the same space, plotted
        /// by the page setup its original has, and is then set on its own.
        /// </summary>
        /// <param name="sheets">The sheets to copy, in any order; one not in the list is passed over.</param>
        /// <returns>The copies, in the order of their originals in the list.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the sheets are null.</exception>
        public IReadOnlyList<CadPublishSheet> Copy(IEnumerable<CadPublishSheet> sheets)
        {
            var chosen = new HashSet<CadPublishSheet>(sheets ?? throw new ArgumentNullException(nameof(sheets)));
            var copies = new List<CadPublishSheet>();

            foreach (CadPublishSheet original in _sheets.Where(chosen.Contains).ToList())
            {
                int number = 1;
                string name;

                do
                {
                    name =
                        original.Name
                        + "-Copy("
                        + number++.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + ")";
                } while (_sheets.Any(s => NameIs(s, name)));

                var copy = new CadPublishSheet(name, original.DrawingFile, original.LayoutName)
                {
                    Status = original.Status,
                    PageSetup = original.PageSetup,
                    PageSetupFile = original.PageSetupFile,
                    Adjust = original.Adjust,
                };
                copy.TakeAs(original);
                _sheets.Insert(_sheets.IndexOf(original) + 1, copy);
                copies.Add(copy);
            }

            return copies;
        }

        /// <summary>Removes a sheet from the list.</summary>
        /// <param name="sheet">The sheet.</param>
        /// <returns>True where it was in the list.</returns>
        public bool Remove(CadPublishSheet sheet) => sheet != null && _sheets.Remove(sheet);

        /// <summary>Removes every sheet from the list.</summary>
        public void RemoveAll() => _sheets.Clear();

        /// <summary>Moves a sheet one place earlier, so that it is published sooner.</summary>
        /// <param name="sheet">The sheet.</param>
        /// <returns>True where it moved; false for the first sheet and for one not in the list.</returns>
        public bool MoveUp(CadPublishSheet sheet) => Move(sheet, -1);

        /// <summary>Moves a sheet one place later.</summary>
        /// <param name="sheet">The sheet.</param>
        /// <returns>True where it moved; false for the last sheet and for one not in the list.</returns>
        public bool MoveDown(CadPublishSheet sheet) => Move(sheet, 1);

        private bool Move(CadPublishSheet sheet, int by)
        {
            int at = sheet == null ? -1 : _sheets.IndexOf(sheet);

            if (at < 0 || at + by < 0 || at + by >= _sheets.Count)
            {
                return false;
            }

            _sheets.RemoveAt(at);
            _sheets.Insert(at + by, sheet);
            return true;
        }

        /// <summary>
        /// Renames a sheet, as AutoCAD's Rename Sheet: the name has none of <c>&lt; &gt; / \ " : ? * |</c> and no other sheet has
        /// it, letters of either case the same.
        /// </summary>
        /// <param name="sheet">The sheet.</param>
        /// <param name="name">The new name; its ends are trimmed.</param>
        /// <returns>Why it was refused; null where the sheet was renamed.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the sheet or the name is null.</exception>
        public string Rename(CadPublishSheet sheet, string name)
        {
            if (sheet == null)
            {
                throw new ArgumentNullException(nameof(sheet));
            }

            string trimmed = (name ?? throw new ArgumentNullException(nameof(name))).Trim();

            if (trimmed.Length == 0)
            {
                return CadTexts.Get("cmd.publish-list.enter-a-name-for-the-sheet");
            }

            if (trimmed.IndexOfAny(InvalidNameLetters.ToCharArray()) >= 0)
            {
                return CadTexts.Format(
                    "cmd.publish-list.invalid-characters-in-sheet-name-the",
                    trimmed,
                    InvalidNameLetters
                );
            }

            if (_sheets.Any(s => !ReferenceEquals(s, sheet) && NameIs(s, trimmed)))
            {
                return CadTexts.Format("cmd.publish-list.this-sheet-name-already-exists", trimmed);
            }

            sheet.Name = trimmed;
            return null;
        }

        /// <summary>Gets the page setups of the drawing a sheet is of that its space can use (those of model space for Model, the others for a layout), by name, for the sheet's Page Setup list.</summary>
        /// <param name="sheet">The sheet.</param>
        /// <returns>The names; empty where the drawing was not read or has none.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the sheet is null.</exception>
        public IReadOnlyList<string> PageSetupNames(CadPublishSheet sheet)
        {
            if (sheet == null)
            {
                throw new ArgumentNullException(nameof(sheet));
            }

            if (sheet.Source != null)
            {
                return sheet.Source.Setups.Names(sheet.IsModel);
            }

            return sheet.Document == null
                ? new string[0]
                : CadPlotSettings.PageSetupNames(sheet.Document.Database, sheet.IsModel);
        }

        /// <summary>The name of the page setup the sheet's layout is set to, as the dialog's Default says it; empty where it is set to none or the drawing was not read.</summary>
        internal string CurrentSetupOf(CadPublishSheet sheet)
        {
            if (sheet.Source != null)
            {
                return sheet.HasSpace ? sheet.Source.CurrentSetup(sheet.LayoutName) : string.Empty;
            }

            return sheet.Document == null || sheet.Space == null
                ? string.Empty
                : CadPlotSettings.CurrentPageSetupName(sheet.Document, sheet.Space);
        }

        /// <summary>
        /// Gets every page setup of another drawing, model and paper space alike, as 2.2.0 did; the drawing is kept so that a
        /// sheet set to one of them (<see cref="SetPageSetup"/>) plots by it. A sheet takes only those of its kind: the overload
        /// with the sheet lists those.
        /// </summary>
        /// <param name="file">The drawing's file.</param>
        /// <param name="problem">Why none were listed: <c>Drawing not found</c> or <c>Drawing failed to load: …</c>; null where the drawing was read.</param>
        /// <returns>The names in ordinal order; empty where the drawing has none or was not read.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the file is null.</exception>
        public IReadOnlyList<string> ImportablePageSetups(string file, out string problem)
        {
            CadImportedSetups setups = ImportedFrom(file ?? throw new ArgumentNullException(nameof(file)), out problem);
            return setups == null ? new string[0] : setups.Names();
        }

        /// <summary>
        /// Gets the page setups of another drawing, as Import Page Setups for Publishing lists them; the drawing is kept so that
        /// a sheet set to one of them (<see cref="SetPageSetup"/>) plots by it.
        /// </summary>
        /// <param name="sheet">The sheet the page setup is for: only those of its kind are listed.</param>
        /// <param name="file">The drawing's file.</param>
        /// <param name="problem">Why none were listed: <c>Drawing not found</c> or <c>Drawing failed to load: …</c>; null where the drawing was read.</param>
        /// <returns>The names in ordinal order; empty where the drawing has none or was not read.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the sheet or the file is null.</exception>
        public IReadOnlyList<string> ImportablePageSetups(CadPublishSheet sheet, string file, out string problem)
        {
            if (sheet == null)
            {
                throw new ArgumentNullException(nameof(sheet));
            }
            CadImportedSetups setups = ImportedFrom(file ?? throw new ArgumentNullException(nameof(file)), out problem);
            return setups == null ? new string[0] : setups.Names(sheet.IsModel);
        }

        private CadImportedSetups ImportedFrom(string file, out string problem)
        {
            problem = null;
            string full;

            try
            {
                full = Path.GetFullPath(file);
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                problem = CadPublishSheet.DrawingNotFound;
                return null;
            }

            if (_imported.TryGetValue(full, out CadImportedSetups known))
            {
                return known;
            }

            if (!Find(full, out CadDocument open, out CadPublishDrawing read, out _, out problem))
            {
                return null;
            }

            CadImportedSetups setups = open != null ? CadImportedSetups.Of(open.Database) : read.Setups;
            _imported[full] = setups;
            return setups;
        }

        /// <summary>
        /// Sets the page setup a sheet is plotted with, as the sheet's Page Setup list: none for the layout's own, the name of
        /// a page setup of the sheet's drawing, or a page setup of another drawing.
        /// </summary>
        /// <param name="sheet">The sheet.</param>
        /// <param name="name">The page setup's name; empty for the sheet's own.</param>
        /// <param name="file">The drawing the page setup is imported from; empty for one of the sheet's own drawing.</param>
        /// <returns>Why it was refused (<c>Page setup not found</c>, <c>Drawing not found</c>, <c>Drawing failed to load: …</c>, or AutoCAD's <c>Cannot use paper space setup in model space.</c> and <c>Cannot use model tab setup in paper space.</c> for a page setup of the other kind); null where it was set.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the sheet is null.</exception>
        public string SetPageSetup(CadPublishSheet sheet, string name, string file = "")
        {
            if (sheet == null)
            {
                throw new ArgumentNullException(nameof(sheet));
            }

            name = name?.Trim() ?? string.Empty;
            file = file ?? string.Empty;

            if (name.Length == 0)
            {
                sheet.PageSetup = string.Empty;
                sheet.PageSetupFile = string.Empty;
                sheet.Facts = null;
                RefreshStatus(sheet);
                return null;
            }

            CadImportedSetups source;

            if (file.Length == 0)
            {
                source =
                    sheet.Source != null ? sheet.Source.Setups
                    : sheet.Document != null ? CadImportedSetups.Of(sheet.Document.Database)
                    : null;
            }
            else
            {
                source = ImportedFrom(file, out string problem);

                if (source == null)
                {
                    return problem;
                }

                file = Path.GetFullPath(file);
            }

            string found = source
                ?.Names()
                .FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));

            if (found == null)
            {
                return CadPublishSheet.PageSetupNotFound;
            }

            // A page setup is kept to the kind of space it was made in, as the Page Setup Manager keeps it.
            string kind = CadPlotSettings.PageSetupRefusedIn(source.IsModel(found), sheet.IsModel);

            if (kind != null)
            {
                return kind;
            }

            sheet.PageSetup = found;
            sheet.PageSetupFile = file;
            sheet.Facts = null;
            RefreshStatus(sheet);
            return null;
        }

        private void RefreshStatus(CadPublishSheet sheet)
        {
            if (sheet.HasSpace)
            {
                sheet.Status = CadPublishSheet.Loaded;
            }
        }

        /// <summary>
        /// Gets how a sheet is plotted by the page setup it is set to: the layout's own, a page setup of its drawing, or one
        /// imported from another drawing, read as the Plot dialog reads a page setup. The plotter is left as the setup names it.
        /// </summary>
        /// <param name="sheet">The sheet.</param>
        /// <returns>The settings, a new object; null where the sheet is not loaded or its page setup is not there (its status says which).</returns>
        /// <exception cref="ArgumentNullException">Thrown when the sheet is null.</exception>
        public CadPlotSettings SettingsOf(CadPublishSheet sheet)
        {
            if (sheet == null)
            {
                throw new ArgumentNullException(nameof(sheet));
            }

            if (!sheet.HasSpace)
            {
                return null;
            }

            CadDocument document = sheet.Document;
            CadSpace space = sheet.Source == null ? sheet.Space : CadPublishSheet.SpaceOf(document, sheet.LayoutName);
            return document == null || space == null ? null : SettingsOf(sheet, document, space);
        }

        // As SettingsOf, the drawing and the space given: what is noted of a drawing about to be let go reads it by these.
        private CadPlotSettings SettingsOf(CadPublishSheet sheet, CadDocument document, CadSpace space)
        {
            if (sheet.PageSetup.Length == 0)
            {
                RefreshStatus(sheet);
                return CadPlotSettings.Read(document, space);
            }

            string problem = null;
            CadImportedSetups source =
                sheet.PageSetupFile.Length == 0
                    ? CadImportedSetups.Of(document.Database)
                    : ImportedFrom(sheet.PageSetupFile, out problem);

            if (source == null)
            {
                sheet.Status = problem ?? CadPublishSheet.PageSetupNotFound;
                return null;
            }

            if (source.Names().Any(n => string.Equals(n, sheet.PageSetup, StringComparison.OrdinalIgnoreCase)))
            {
                string refused = CadPlotSettings.PageSetupRefusedIn(source.IsModel(sheet.PageSetup), space.IsModel);

                if (refused != null)
                {
                    sheet.Status = refused;
                    return null;
                }
            }

            CadPlotSettings settings =
                sheet.PageSetupFile.Length == 0
                    ? CadPlotSettings.ReadPageSetup(document, space, sheet.PageSetup)
                    : source.Read(sheet.PageSetup, space.IsModel);

            if (settings == null)
            {
                sheet.Status = CadPublishSheet.PageSetupNotFound;
            }
            else
            {
                RefreshStatus(sheet);
            }

            return settings;
        }

        /// <summary>
        /// Gets the folder the PDFs are written to: <see cref="CadPublishOptions.OutputFolder"/>, else the folder of the first
        /// sheet whose drawing has a file, else Documents.
        /// </summary>
        /// <returns>The folder.</returns>
        public string OutputFolder()
        {
            if (IsValidPath(_options.OutputFolder))
            {
                return _options.OutputFolder;
            }

            foreach (CadPublishSheet sheet in _sheets)
            {
                if (sheet.DrawingFile.Length > 0 && IsValidPath(sheet.DrawingFile))
                {
                    try
                    {
                        return Path.GetDirectoryName(sheet.DrawingFile) ?? string.Empty;
                    }
                    catch (Exception e)
                        when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException) { }
                }
            }

            return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        private static bool IsValidPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            {
                return false;
            }

            try
            {
                Path.GetFullPath(path);
                return true;
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                return false;
            }
        }

        /// <summary>
        /// Gets the multi-sheet PDF: <see cref="CadPublishOptions.FileName"/> in the output folder, <c>.pdf</c> added; with no name
        /// the name of the first drawing listed, so that sheets of plan-level2.dxf make <c>plan-level2.pdf</c>.
        /// </summary>
        /// <returns>The path.</returns>
        public string MultiSheetFile()
        {
            string name = _options.FileName?.Trim() ?? string.Empty;

            if (name.Length == 0)
            {
                CadPublishSheet first = _sheets.FirstOrDefault(s => s.HasDrawing);
                name = first == null ? "Publish" : SafeBaseName(first.Title);
            }

            string path;

            try
            {
                path =
                    IsValidPath(name) && Path.IsPathRooted(name)
                        ? name
                        : Path.Combine(OutputFolder(), IsValidPath(name) ? name : SafeFileName(name));
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                path = Path.Combine(OutputFolder(), SafeFileName(name));
            }

            return path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? path : path + ".pdf";
        }

        private static string SafeBaseName(string title)
        {
            try
            {
                string stem = Path.GetFileNameWithoutExtension(title);
                return string.IsNullOrWhiteSpace(stem) ? "Publish" : stem;
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                string safe = SafeFileName(title ?? string.Empty);
                return string.IsNullOrWhiteSpace(safe) ? "Publish" : safe;
            }
        }

        /// <summary>Gets the PDF of one sheet where each sheet has a file: its name in the output folder, <c>plan-level2-Layout1.pdf</c>.</summary>
        /// <param name="sheet">The sheet.</param>
        /// <returns>The path.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the sheet is null.</exception>
        public string SheetFile(CadPublishSheet sheet)
        {
            string name = SafeFileName((sheet ?? throw new ArgumentNullException(nameof(sheet))).Name);
            return Path.Combine(OutputFolder(), name + ".pdf");
        }

        // Sheets a:b and a_b make one file name, and are a file each all the same: the later one is "a_b (2).pdf".
        private static string Untaken(string file, HashSet<string> taken)
        {
            string tried = file;

            for (int n = 2; !taken.Add(tried); n++)
            {
                tried = file.Substring(0, file.Length - ".pdf".Length) + " (" + n + ").pdf"; // not translated: a key of the sheet list file (.dsd)
            }

            return tried;
        }

        /// <summary>Replaces characters invalid in a file name with underscores.</summary>
        internal static string SafeFileName(string name)
        {
            foreach (char bad in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(bad, '_');
            }

            return name;
        }

        /// <summary>
        /// Points the sheets of a drawing that has a viewport maximized (VPMAX) at a copy of it, for a publish that runs on a worker
        /// thread: the copy is made here, on the calling thread, as the drawing's text under a short
        /// <see cref="CadDocument.MinimizedForOutput"/> (the layout as it was before VPMAX), and the hold is let go at once, so
        /// that the worker never touches the live drawing and no hold stays open while edits of the window or of Remote go on. A
        /// drawing with no viewport maximized is left as it is. Disposing puts the sheets back on the live drawings.
        /// </summary>
        /// <returns>What puts the sheets back.</returns>
        internal IDisposable UsingMinimizedCopies()
        {
            var copies = new Dictionary<CadDocument, CadDocument>();
            var swapped = new List<Swap>();

            foreach (CadPublishSheet sheet in _sheets)
            {
                // A drawing the list read is no one else's: nothing changes it while the worker plots it.
                CadDocument live = sheet.Source != null ? null : sheet.Document;

                if (live == null || sheet.Space == null || !live.HasMaximizedLayout)
                {
                    continue;
                }

                if (!copies.TryGetValue(live, out CadDocument copy))
                {
                    using (live.MinimizedForOutput())
                    {
                        copy = CadDocument.From(CadDrawingFile.StateOf(live.Database), live.FileName);
                    }

                    copy.PlotStyleFolder = live.PlotStyleFolder;
                    copies[live] = copy;
                }

                CadSpace space = copy.Spaces.FirstOrDefault(s =>
                    string.Equals(s.Name, sheet.Space.Name, StringComparison.OrdinalIgnoreCase)
                );

                if (space != null)
                {
                    swapped.Add(new Swap(sheet, live, sheet.Space));
                    sheet.Document = copy;
                    sheet.Space = space;
                }
            }

            return new SheetsOnCopies(swapped);
        }

        /// <summary>Gives the order of <see cref="Ahead"/> back to what it was.</summary>
        private sealed class Ordered : IDisposable
        {
            private readonly CadPublishList _list;
            private readonly List<CadPublishSheet> _outer;

            internal Ordered(CadPublishList list, List<CadPublishSheet> outer)
            {
                _list = list;
                _outer = outer;
            }

            public void Dispose()
            {
                lock (_list._reading)
                {
                    _list._ahead = _outer;
                }
            }
        }

        /// <summary>A sheet and the live drawing and space it was pointed away from.</summary>
        private sealed class Swap
        {
            internal Swap(CadPublishSheet sheet, CadDocument document, CadSpace space)
            {
                Sheet = sheet;
                Document = document;
                Space = space;
            }

            internal CadPublishSheet Sheet { get; }

            internal CadDocument Document { get; }

            internal CadSpace Space { get; }
        }

        /// <summary>The sheets pointed at copies, and the way back to the live drawings.</summary>
        private sealed class SheetsOnCopies : IDisposable
        {
            private readonly List<Swap> _swapped;

            internal SheetsOnCopies(List<Swap> swapped)
            {
                _swapped = swapped;
            }

            public void Dispose()
            {
                foreach (Swap swap in _swapped)
                {
                    swap.Sheet.Document = swap.Document;
                    swap.Sheet.Space = swap.Space;
                }

                _swapped.Clear();
            }
        }

        /// <summary>
        /// Says what a publish does with each sheet, in the order of the list. A sheet not loaded, or whose plot area is empty,
        /// is passed over (<see cref="CadPublishStep.Skipped"/>). With <see cref="CadPublishTo.Pdf"/> every other sheet is
        /// plotted by its page setup to a PDF: one file for all (<see cref="MultiSheetFile"/>), or a file each
        /// (<see cref="SheetFile"/>). With <see cref="CadPublishTo.PlotterNamedInPageSetup"/> a sheet whose page setup names a
        /// printer in <paramref name="printers"/> is printed there, and any other is written as a PDF of its own. The list's plot
        /// stamp and SHX text go on every sheet.
        /// </summary>
        /// <param name="printers">The names of the printers of Windows this computer has, letters of either case the same; null for none.</param>
        /// <returns>The steps, one for each sheet.</returns>
        public IReadOnlyList<CadPublishStep> Plan(IEnumerable<string> printers) => PlanWithDisplays(printers, null);

        /// <summary>
        /// Plans a publish using pre-captured plain display boxes when supplied so a worker thread never touches
        /// <see cref="Session"/> or UI view state.
        /// </summary>
        internal IReadOnlyList<CadPublishStep> PlanWithDisplays(
            IEnumerable<string> printers,
            IReadOnlyDictionary<CadPublishSheet, DisplayBox> displays
        )
        {
            ReadChanged();
            var known = new List<string>(printers ?? new string[0]);
            bool toPlotter = _options.PublishTo == CadPublishTo.PlotterNamedInPageSetup;
            string multi = !toPlotter && _options.MultiSheet ? MultiSheetFile() : null;
            var steps = new List<CadPublishStep>();
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Twice over: the sheets planned are wanted again when they are drawn.
            using IDisposable order = Ahead(_sheets.Concat(_sheets));

            foreach (CadPublishSheet sheet in _sheets)
            {
                Reached(sheet);
                var step = new CadPublishStep(sheet);
                steps.Add(step);
                // Of a drawing let go, what was noted while it was held: the publish reads it again to draw it.
                CadSheetFacts facts = sheet.Source != null && sheet.Source.Document == null ? sheet.Facts : null;
                CadPlotSettings settings;

                if (facts != null)
                {
                    settings = facts.Settings?.Clone();
                    sheet.Status = facts.Status;
                }
                else
                {
                    settings = SettingsOf(sheet);

                    if (settings == null && sheet.HasSpace && sheet.Status == CadPublishSheet.Loaded)
                    {
                        sheet.Status = CadPublishSheet.DrawingFailedToLoad;
                    }
                }

                if (settings == null)
                {
                    step.Skipped = sheet.Status;
                    continue;
                }

                sheet.Adjust?.Invoke(settings);

                settings.PlotStamp = PlotStamp?.Clone();
                settings.PdfShx = PdfShx;
                settings.PlotTransparencyOverride = PlotTransparencyOverride;
                settings.PdfHyperlinks |= _options.IncludeHyperlinks;
                string printer = toPlotter
                    ? known.FirstOrDefault(p =>
                        string.Equals(p, settings.SavedPlotter, StringComparison.OrdinalIgnoreCase)
                    )
                    : null;

                if (printer != null)
                {
                    settings.UsePrinter(printer);
                    step.Printer = printer;
                }
                else
                {
                    settings.UseDevice(CadPlotSettings.PdfDevice);
                    step.File = multi ?? Untaken(SheetFile(sheet), files);
                }

                DisplayBox display =
                    facts != null ? facts.Display
                    : displays != null && displays.TryGetValue(sheet, out DisplayBox captured) ? captured
                    : displays == null
                    && _capturedDisplays != null
                    && _capturedDisplays.TryGetValue(sheet, out DisplayBox snapshotted)
                        ? snapshotted
                    : CadCommands.DisplayOf(displays == null ? Session : null, sheet.Document, sheet.Space);

                if (
                    facts != null
                        ? facts.Empty
                        : CadPlotPage.Compute(sheet.Document, sheet.Space, settings, display).IsEmpty
                )
                {
                    step.Skipped = CadTexts.Get("cmd.publish-list.nothing-to-plot-the-plot-area");
                    step.Printer = null;
                    step.File = null;
                    continue;
                }

                step.Settings = settings;
                step.Display = display;
            }

            return steps;
        }

        /// <summary>
        /// Loads the sheets and the options of a sheet list file (.dsd), as Load List does. A sheet whose drawing is not there,
        /// or has no such layout or page setup, stays in the list with that as its status. Paths of a relative kind are taken
        /// from the folder of the list. A list that names DWF or DWFx is set to PDF, which says so in the notes.
        /// </summary>
        /// <param name="path">The list's file.</param>
        /// <param name="append">True to add the sheets after those listed; false to replace them.</param>
        /// <returns>What was not as the file asked, a line each; empty where all was.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="IOException">Thrown when the file cannot be read.</exception>
        /// <exception cref="FormatException">Thrown when the file is no sheet list.</exception>
        public IReadOnlyList<string> Load(string path, bool append)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            return LoadRead(
                CadDsdFile.Read(path),
                Path.GetDirectoryName(Path.GetFullPath(path)) ?? string.Empty,
                append
            );
        }

        /// <summary>Loads a list already read, its relative paths taken from a folder.</summary>
        internal IReadOnlyList<string> LoadRead(CadDsdFile dsd, string folder, bool append)
        {
            var notes = new List<string>();

            if (!append)
            {
                _sheets.Clear();
            }

            foreach (CadDsdSection section in dsd.Sections)
            {
                if (!section.Name.StartsWith("DWF6Sheet:", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string layout = section.Get("Layout");
                string drawing = Unquote(section.Get("DWG") ?? section.Get("OriginalSheetPath"));
                string setup = section.Get("Setup") ?? string.Empty;
                int bar = setup.IndexOf('|');
                string setupFile = bar < 0 ? string.Empty : Unquote(setup.Substring(bar + 1));
                string setupName = bar < 0 ? setup : setup.Substring(0, bar);
                var sheet = new CadPublishSheet(
                    UniqueName(section.Name.Substring("DWF6Sheet:".Length).Trim()),
                    Absolute(drawing, folder),
                    string.IsNullOrWhiteSpace(layout) ? CadPublishSheet.ModelName : layout.Trim()
                )
                {
                    PageSetup = setupName.Trim(),
                    PageSetupFile = setupFile.Length == 0 ? string.Empty : Absolute(setupFile, folder),
                };
                Resolve(sheet, drawing);
                _sheets.Add(sheet);

                if (!sheet.IsLoaded)
                {
                    notes.Add(sheet.Name + ": " + sheet.Status);
                }
            }

            ReadTarget(dsd, folder, notes);
            _kept = dsd;
            return notes;
        }

        private void Resolve(CadPublishSheet sheet, string written)
        {
            CadDocument open = null;
            CadPublishDrawing read = null;

            if (written == "<Unsaved Drawing>" && Current != null && !Current.HasFile)
            {
                open = Current;
            }
            else
            {
                Find(sheet.DrawingFile, out open, out read, out _, out _);
            }

            if (open == null && read == null)
            {
                sheet.Status = CadShareProbe.Shared.FileExists(sheet.DrawingFile)
                    ? CadPublishSheet.DrawingFailedToLoad
                    : CadPublishSheet.DrawingNotFound;
                return;
            }

            if (read != null)
            {
                sheet.Take(read);
            }
            else
            {
                sheet.Document = open;
                sheet.Space = CadPublishSheet.SpaceOf(open, sheet.LayoutName);
            }

            sheet.Status = sheet.HasSpace ? CadPublishSheet.Loaded : CadPublishSheet.LayoutNotFound;

            if (sheet.HasSpace && sheet.PageSetup.Length > 0)
            {
                string refused = SetPageSetup(sheet, sheet.PageSetup, sheet.PageSetupFile);
                sheet.Status = refused ?? CadPublishSheet.Loaded;
            }
        }

        private void ReadTarget(CadDsdFile dsd, string folder, List<string> notes)
        {
            CadDsdSection target = dsd.Find("Target");

            if (
                target != null
                && int.TryParse(
                    target.Get("Type"),
                    System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out int type
                )
            )
            {
                // AutoCAD's SheetType: 0 single DWF, 1 multi DWF, 2 original device, 3 single DWFx, 4 multi DWFx, 5 single PDF, 6 multi PDF.
                _options.PublishTo = type == 2 ? CadPublishTo.PlotterNamedInPageSetup : CadPublishTo.Pdf;

                if (type != 2)
                {
                    _options.MultiSheet = type == 1 || type == 4 || type == 6;
                }

                if (type == 0 || type == 1 || type == 3 || type == 4)
                {
                    notes.Add(CadTexts.Get("cmd.publish-list.dwf-and-dwfx-files-have-no"));
                }

                string file = Absolute(Unquote(target.Get("DWF")), folder);

                if (_options.MultiSheet && file.Length > 0 && type != 2)
                {
                    try
                    {
                        _options.FileName = Path.ChangeExtension(file, ".pdf");
                    }
                    catch (Exception e)
                        when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
                    {
                        _options.FileName = string.Empty;
                        notes.Add(CadTexts.Format("cmd.publish-list.target-output-file-path-is-not", file));
                    }
                }
                else
                {
                    _options.FileName = string.Empty;
                }

                string outDir = Unquote(target.Get("OUT"));

                if (outDir.Length == 0)
                {
                    _options.OutputFolder = string.Empty;
                }
                else
                {
                    string resolved = Absolute(outDir, folder);

                    if (IsValidPath(resolved))
                    {
                        _options.OutputFolder = resolved;
                    }
                    else
                    {
                        _options.OutputFolder = string.Empty;
                        notes.Add(CadTexts.Format("cmd.publish-list.target-output-folder-path-is-not", outDir));
                    }
                }
            }

            CadDsdSection properties = dsd.Find("SheetSet Properties"); // not translated: a key of the sheet list file (.dsd)

            if (properties != null)
            {
                if (
                    int.TryParse(
                        properties.Get("NoOfCopies"),
                        System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out int copies
                    )
                    && copies >= 1
                    && copies <= 99
                )
                {
                    _options.Copies = copies;
                }

                string view = properties.Get("ViewFile");

                if (view != null)
                {
                    _options.OpenInViewer = IsDsdTrue(view);
                }

                string stamp = properties.Get("PlotStampOn");

                if (stamp != null)
                {
                    if (IsDsdTrue(stamp))
                    {
                        if (PlotStamp == null)
                        {
                            PlotStamp = Session?.PlotStamp != null ? Session.PlotStamp.Clone() : new CadPlotStamp();
                        }

                        PlotStamp.On = true;
                    }
                    else
                    {
                        PlotStamp = null;
                    }
                }
            }
        }

        private static bool IsDsdTrue(string value)
        {
            string trimmed = (value ?? string.Empty).Trim();
            return string.Equals(trimmed, "TRUE", StringComparison.OrdinalIgnoreCase) || trimmed == "1";
        }

        private static string Unquote(string value) => (value ?? string.Empty).Trim().Trim('"');

        private static string Absolute(string path, string folder)
        {
            if (path.Length == 0 || path.StartsWith("<", StringComparison.Ordinal))
            {
                return path;
            }

            try
            {
                return Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(folder, path));
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                return path;
            }
        }

        /// <summary>
        /// Saves the sheets and the options to a sheet list file (.dsd), as Save List does, replacing a file of the name. Where
        /// the list was loaded from a file, what that file held besides is written back as it was.
        /// </summary>
        /// <param name="path">The list's file.</param>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="IOException">Thrown when the file cannot be written.</exception>
        public void Save(string path)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            CadDsdFile dsd = ToDsd();
            dsd.Write(path);
            _kept = dsd;
        }

        /// <summary>The sheet list file of the sheets and the options, as <see cref="Save"/> writes it.</summary>
        internal CadDsdFile ToDsd()
        {
            var dsd = new CadDsdFile();
            AddSection(dsd, _kept?.Find("DWF6Version"), "DWF6Version", "Ver", "1");
            AddSection(dsd, _kept?.Find("DWF6MinorVersion"), "DWF6MinorVersion", "MinorVer", "1");

            foreach (CadPublishSheet sheet in _sheets)
            {
                string drawing = sheet.DrawingFile.Length > 0 ? sheet.DrawingFile : "<Unsaved Drawing>";
                var section = new CadDsdSection("DWF6Sheet:" + sheet.Name);
                section.Set("DWG", drawing);
                section.Set("Layout", sheet.LayoutName);
                section.Set(
                    "Setup",
                    sheet.PageSetup.Length == 0 ? string.Empty
                        : sheet.PageSetupFile.Length == 0 ? sheet.PageSetup
                        : sheet.PageSetup + "|" + sheet.PageSetupFile
                );
                section.Set("OriginalSheetPath", drawing);
                section.Set("Has Plot Port", "0"); // not translated: a key of the sheet list file (.dsd)
                section.Set("Has3DDWF", "0");
                dsd.Sections.Add(section);
            }

            CadDsdSection target = Copy(_kept?.Find("Target"), "Target");
            bool toPlotter = _options.PublishTo == CadPublishTo.PlotterNamedInPageSetup;
            string rawFolder = OutputFolder();
            string folder = rawFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (folder.EndsWith(":", StringComparison.Ordinal))
            {
                folder += Path.DirectorySeparatorChar;
            }

            target.Set(
                "Type",
                toPlotter ? "2"
                    : _options.MultiSheet ? "6"
                    : "5"
            );
            target.Set(
                "DWF",
                toPlotter || !_options.MultiSheet
                    ? (folder.Length == 0 ? "plot.pdf" : Path.Combine(folder, "plot.pdf"))
                    : MultiSheetFile()
            );
            target.Set(
                "OUT",
                folder.Length == 0 ? string.Empty
                    : folder.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) ? folder
                    : folder + Path.DirectorySeparatorChar
            );
            // A password a list read said is not written again, as AutoCAD 2021 writes none.
            target.Set("PWD", string.Empty);
            dsd.Sections.Add(target);

            if (_kept != null)
            {
                foreach (CadDsdSection other in _kept.Sections)
                {
                    bool own =
                        other.Name.StartsWith("DWF6Sheet:", StringComparison.OrdinalIgnoreCase)
                        || KnownSections.Any(n => string.Equals(n, other.Name, StringComparison.OrdinalIgnoreCase));

                    if (!own)
                    {
                        dsd.Sections.Add(other);
                    }
                }
            }

            CadDsdSection properties = Copy(_kept?.Find("SheetSet Properties"), "SheetSet Properties"); // not translated: a key of the sheet list file (.dsd)

            if (properties.Pairs.Count == 0)
            {
                foreach (
                    string line in new[]
                    {
                        "IsSheetSet=FALSE",
                        "IsHomogeneous=FALSE",
                        "SheetSet Name=", // not translated: a key of the sheet list file (.dsd)
                        "NoOfCopies=1",
                        "PlotStampOn=FALSE",
                        "ViewFile=FALSE",
                        "JobID=0",
                        "SelectionSetName=",
                        "AcadProfile=",
                        "CategoryName=",
                        "LogFilePath=",
                        "IncludeLayer=TRUE",
                        "LineMerge=FALSE",
                        "CurrentPrecision=",
                        "PromptForDwfName=FALSE",
                        "PwdProtectPublishedDWF=FALSE",
                        "PromptForPwd=FALSE",
                        "RepublishingMarkups=FALSE",
                        "PublishSheetSetMetadata=FALSE",
                        "PublishSheetMetadata=FALSE",
                        "3DDWFOptions=0 0",
                    }
                )
                {
                    int equals = line.IndexOf('=');
                    properties.Set(line.Substring(0, equals), line.Substring(equals + 1));
                }
            }

            if (SheetSetName != null)
            {
                properties.Set("IsSheetSet", "TRUE");
                properties.Set("SheetSet Name", SheetSetName); // not translated: a key of the sheet list file (.dsd)
            }

            properties.Set("NoOfCopies", _options.Copies.ToString(System.Globalization.CultureInfo.InvariantCulture));
            properties.Set("ViewFile", _options.OpenInViewer ? "TRUE" : "FALSE");
            properties.Set("PlotStampOn", PlotStamp != null ? "TRUE" : "FALSE");
            dsd.Sections.Add(properties);
            return dsd;
        }

        private static void AddSection(CadDsdFile dsd, CadDsdSection kept, string name, string key, string value)
        {
            CadDsdSection section = Copy(kept, name);

            if (section.Pairs.Count == 0)
            {
                section.Set(key, value);
            }

            dsd.Sections.Add(section);
        }

        private static CadDsdSection Copy(CadDsdSection from, string name)
        {
            var copy = new CadDsdSection(name);

            if (from != null)
            {
                foreach (KeyValuePair<string, string> pair in from.Pairs)
                {
                    copy.Add(pair.Key, pair.Value);
                }
            }

            return copy;
        }
    }
}
