using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// A row of the Publish dialog's sheet list: the sheet's name (edited in place), the page setup it is plotted with (a list
    /// of the drawing's page setups, with Import… for one of another drawing) and its status.
    /// </summary>
    public sealed class PublishSheetRow : ObservableObject
    {
        /// <summary>The last entry of a Page Setup list, which asks for a page setup of another drawing.</summary>
        public const string ImportChoice = "Import…";

        private readonly PublishViewModel _owner;

        internal PublishSheetRow(PublishViewModel owner, CadPublishSheet sheet)
        {
            _owner = owner;
            Sheet = sheet;
        }

        /// <summary>Gets the sheet.</summary>
        public CadPublishSheet Sheet { get; }

        /// <summary>
        /// Gets or sets the name in the list. A name AutoCAD refuses (one with <c>&lt; &gt; / \ " : ? * |</c>, or one another
        /// sheet has) is not taken, and the dialog says why.
        /// </summary>
        public string Name
        {
            get => Sheet.Name;
            set
            {
                string refused = value == null ? null : _owner.List.Rename(Sheet, value);
                _owner.Say(refused);
                Raise(nameof(Name));
            }
        }

        /// <summary>Gets the layout the sheet is of: <c>Model</c> or the layout's name.</summary>
        public string LayoutName => Sheet.LayoutName;

        /// <summary>Gets the words of the layout's own page setup, as the list shows it: <c>&lt;Default: None&gt;</c>, or <c>&lt;Default: A4 sheet&gt;</c> where the layout is set to a page setup of that name.</summary>
        public string DefaultText =>
            CadTexts.Join(
                "<",
                CadTexts.Format(
                    "ui.publish.default-setup",
                    _owner.List.CurrentSetupOf(Sheet) is string name && name.Length > 0
                        ? name
                        : CadTexts.Get("ui.common.none")
                ),
                ">"
            );

        /// <summary>Gets the page setups to choose from: the layout's own, those of the sheet's drawing by name, the one imported where there is one, and Import….</summary>
        public IReadOnlyList<string> PageSetupChoices
        {
            get
            {
                var choices = new List<string> { DefaultText };
                choices.AddRange(_owner.List.PageSetupNames(Sheet));

                if (Sheet.PageSetupFile.Length > 0)
                {
                    choices.Add(ImportedText);
                }

                choices.Add(ImportChoice);
                return choices;
            }
        }

        private string ImportedText => CadTexts.Format("ui.publish.imported", Sheet.PageSetup);

        /// <summary>
        /// Gets or sets the page setup shown: the layout's own, a page setup of the drawing, or the one imported. Choosing
        /// Import… asks the drawing to take one from.
        /// </summary>
        public string PageSetupChoice
        {
            get =>
                Sheet.PageSetup.Length == 0 ? DefaultText
                : Sheet.PageSetupFile.Length > 0 ? ImportedText
                : Sheet.PageSetup;
            set
            {
                if (value == null || value == PageSetupChoice)
                {
                    return;
                }

                if (value == ImportChoice)
                {
                    _owner.ImportPageSetup(this);
                }
                else
                {
                    _owner.Say(_owner.List.SetPageSetup(Sheet, value == DefaultText ? string.Empty : value));
                }

                Refresh();
            }
        }

        /// <summary>Gets how far the sheet is ready: <c>Loaded</c>, or why it is not.</summary>
        public string Status => Sheet.Status;

        internal void Refresh()
        {
            Raise(nameof(Name));
            Raise(nameof(PageSetupChoices));
            Raise(nameof(PageSetupChoice));
            Raise(nameof(Status));
        }

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>The page setups of another drawing, listed for Import Page Setups for Publishing: the drawing and its page setups, one chosen.</summary>
    public sealed class PublishImportChoiceViewModel : ObservableObject
    {
        private string _selected;

        /// <summary>Makes the choice over the page setups of a drawing; the first is chosen.</summary>
        /// <param name="fileName">The drawing the page setups come from, as shown over the list.</param>
        /// <param name="names">The page setups the drawing has.</param>
        /// <exception cref="ArgumentNullException">Thrown when the file name or the names are null.</exception>
        public PublishImportChoiceViewModel(string fileName, IEnumerable<string> names)
        {
            FileName = fileName ?? throw new ArgumentNullException(nameof(fileName));
            Names = (names ?? throw new ArgumentNullException(nameof(names))).ToList();
            _selected = Names.FirstOrDefault();
        }

        /// <summary>Gets the title: <c>Import Page Setups for Publishing</c>.</summary>
        public string Title => CadTexts.Get("ui.publish.title.import-page-setups-for-publishing");

        /// <summary>Gets the drawing the page setups come from.</summary>
        public string FileName { get; }

        /// <summary>Gets the page setups the drawing has.</summary>
        public IReadOnlyList<string> Names { get; }

        /// <summary>Gets or sets the page setup chosen.</summary>
        public string Selected
        {
            get => _selected;
            set
            {
                if (Set(ref _selected, value))
                {
                    Raise(nameof(CanOk));
                }
            }
        }

        /// <summary>Gets whether OK is offered: a page setup is chosen.</summary>
        public bool CanOk => Selected != null;
    }

    /// <summary>
    /// AutoCAD 2021's Publish dialog: the list of sheets (Sheet Name, Page Setup, Status) filled from the drawing open, Add Sheets
    /// for other drawing files, Remove, Remove All, Move Up and Move Down, Load List and Save List for a sheet list file (.dsd),
    /// what is included when sheets are added (Model, Layouts), where they go (the plotter named in the page setup, or PDF), a PDF
    /// of a page for each sheet or a PDF each, the number of copies, the output folder and the file's name, Publish in
    /// background (a box that does nothing here) and Open in viewer when done. The dialog works on a <see cref="CadPublishList"/>;
    /// Publish checks it (<see cref="Accept"/>) and the window's writers carry it out.
    /// </summary>
    public sealed class PublishViewModel : ObservableObject
    {
        /// <summary>The Publish to entry that sends each sheet to the plotter its page setup names.</summary>
        public static readonly string PlotterEntry = CadTexts.Get("ui.publish.plotter-named-in-page-setup");

        /// <summary>The Publish to entry that writes PDF.</summary>
        public const string PdfEntry = "PDF";

        private readonly List<PublishSheetRow> _chosen = new List<PublishSheetRow>();
        private string _notice = string.Empty;
        private string _copiesText;
        private string _outputFolder;
        private string _fileName;
        private string _message = string.Empty;

        /// <summary>Makes the dialog over a sheet list.</summary>
        /// <param name="list">The list and its options; the dialog edits it.</param>
        /// <exception cref="ArgumentNullException">Thrown when the list is null.</exception>
        public PublishViewModel(CadPublishList list)
        {
            List = list ?? throw new ArgumentNullException(nameof(list));
            _copiesText = list.Options.Copies.ToString(CultureInfo.InvariantCulture);
            _outputFolder = list.Options.OutputFolder ?? string.Empty;
            _fileName = list.Options.FileName ?? string.Empty;
            Rows = new ObservableCollection<PublishSheetRow>();
            Reload();
        }

        /// <summary>Gets the sheet list the dialog edits.</summary>
        public CadPublishList List { get; }

        /// <summary>Gets the options of the list.</summary>
        public CadPublishOptions Options => List.Options;

        /// <summary>Gets the title: <c>Publish</c>.</summary>
        public string Title => CadTexts.Get("ui.publish.title.publish");

        /// <summary>Gets the page of the guide the Help button opens.</summary>
        public string HelpUrl => PlotHelp.Publish;

        /// <summary>Gets the rows of the sheet list, in the order the sheets are published.</summary>
        public ObservableCollection<PublishSheetRow> Rows { get; }

        /// <summary>Gets or sets the row selected, the first where several are; null for none. Setting it selects that row alone.</summary>
        public PublishSheetRow Selected
        {
            get => _chosen.Count == 0 ? null : _chosen[0];
            set
            {
                if (value == null ? _chosen.Count > 0 : _chosen.Count != 1 || !ReferenceEquals(_chosen[0], value))
                {
                    Select(value == null ? new PublishSheetRow[0] : new[] { value });
                }
            }
        }

        /// <summary>Gets the rows selected, in the order of the list.</summary>
        public IReadOnlyList<PublishSheetRow> SelectedRows => _chosen.ToList();

        /// <summary>Selects rows of the list, as Ctrl and Shift with a click do; any order.</summary>
        /// <param name="rows">The rows; none for no selection.</param>
        /// <exception cref="ArgumentNullException">Thrown when the rows are null.</exception>
        public void Select(IEnumerable<PublishSheetRow> rows)
        {
            var wanted = new HashSet<PublishSheetRow>(rows ?? throw new ArgumentNullException(nameof(rows)));
            List<PublishSheetRow> next = Rows.Where(wanted.Contains).ToList();

            if (next.SequenceEqual(_chosen))
            {
                return;
            }

            _chosen.Clear();
            _chosen.AddRange(next);
            Raise(nameof(Selected));
            Raise(nameof(SelectedRows));
            RaiseSelection();
        }

        /// <summary>Gets whether a sheet is selected, so that Remove is offered.</summary>
        public bool CanRemove => _chosen.Count > 0;

        /// <summary>Gets whether a sheet is selected, so that Copy Selected Sheets is offered.</summary>
        public bool CanCopy => _chosen.Count > 0;

        /// <summary>Gets whether a selected sheet has one not selected above it, to move past.</summary>
        public bool CanMoveUp => _chosen.Any(r => Rows.IndexOf(r) > 0 && !_chosen.Contains(Rows[Rows.IndexOf(r) - 1]));

        /// <summary>Gets whether a selected sheet has one not selected below it, to move past.</summary>
        public bool CanMoveDown =>
            _chosen.Any(r => Rows.IndexOf(r) < Rows.Count - 1 && !_chosen.Contains(Rows[Rows.IndexOf(r) + 1]));

        /// <summary>Gets or sets how the window puts the name of a row ready to be typed over, after Copy Selected Sheets.</summary>
        public Action<PublishSheetRow> EditName { get; set; }

        /// <summary>
        /// Copy Selected Sheets: copies the sheets selected (<see cref="CadPublishList.Copy"/>), selects the copies, puts the
        /// name of the first ready to edit and says how many, <c>2 sheets copied, 6 sheets listed</c>.
        /// </summary>
        /// <returns>The number of sheets copied.</returns>
        public int CopySelected()
        {
            IReadOnlyList<CadPublishSheet> copies = List.Copy(_chosen.Select(r => r.Sheet).ToList());

            if (copies.Count == 0)
            {
                return 0;
            }

            Reload();
            Say(null);
            _notice = CadTexts.Format(
                "ui.publish.copied-listed",
                CadTexts.Plural("ui.publish.sheets", copies.Count),
                CadTexts.Plural("ui.publish.sheets", Rows.Count)
            );
            Raise(nameof(Message));
            Select(Rows.Where(r => copies.Contains(r.Sheet)).ToList());
            EditName?.Invoke(Selected);
            return copies.Count;
        }

        /// <summary>Gets whether the list has a sheet, so that Remove All and Save List are offered.</summary>
        public bool HasSheets => Rows.Count > 0;

        /// <summary>Gets the words under the list: what was refused or went wrong, or how many sheets are listed.</summary>
        public string Message =>
            _message.Length > 0 ? _message
            : _notice.Length > 0 ? _notice
            : CadTexts.Format("ui.publish.listed", CadTexts.Plural("ui.publish.sheets", Rows.Count));

        /// <summary>Gets whether the last thing told is a refusal, which the dialog shows in its warning colour.</summary>
        public bool HasProblem => _message.Length > 0;

        /// <summary>Gets what the Publish to list offers: the plotter named in the page setup, and PDF.</summary>
        public IReadOnlyList<string> PublishToItems { get; } = new[] { PlotterEntry, PdfEntry };

        /// <summary>Gets or sets where the sheets go, one of <see cref="PublishToItems"/>.</summary>
        public string PublishTo
        {
            get => Options.PublishTo == CadPublishTo.Pdf ? PdfEntry : PlotterEntry;
            set
            {
                if (value == null)
                {
                    return;
                }

                Options.PublishTo = value == PdfEntry ? CadPublishTo.Pdf : CadPublishTo.PlotterNamedInPageSetup;
                Raise(nameof(PublishTo));
                Raise(nameof(IsPdf));
                Raise(nameof(IsMultiSheetEnabled));
                Raise(nameof(IsCopiesEnabled));
                Raise(nameof(IsFileNameEnabled));
            }
        }

        /// <summary>Gets whether the sheets are written as PDF.</summary>
        public bool IsPdf => Options.PublishTo == CadPublishTo.Pdf;

        /// <summary>Gets whether the choice of one file or a file each is offered: only a PDF has it.</summary>
        public bool IsMultiSheetEnabled => IsPdf;

        /// <summary>Gets whether the number of copies is offered: only a sheet printed has copies.</summary>
        public bool IsCopiesEnabled => !IsPdf;

        /// <summary>Gets whether the name of the multi-sheet file is offered.</summary>
        public bool IsFileNameEnabled => IsPdf && Options.MultiSheet;

        /// <summary>Gets or sets whether the PDF is one file of a page for each sheet.</summary>
        public bool IsMultiSheet
        {
            get => Options.MultiSheet;
            set
            {
                if (Options.MultiSheet != value)
                {
                    Options.MultiSheet = value;
                    Raise(nameof(IsMultiSheet));
                    Raise(nameof(IsSingleSheet));
                    Raise(nameof(IsFileNameEnabled));
                }
            }
        }

        /// <summary>Gets or sets whether the PDF is a file for each sheet.</summary>
        public bool IsSingleSheet
        {
            get => !Options.MultiSheet;
            set => IsMultiSheet = !value;
        }

        /// <summary>Gets or sets the number of copies as typed; a number from 1 to 99 is taken, anything else is told when Publish is pressed.</summary>
        public string CopiesText
        {
            get => _copiesText;
            set
            {
                if (Set(ref _copiesText, value ?? string.Empty) && TryCopies(out int copies))
                {
                    Options.Copies = copies;
                }
            }
        }

        /// <summary>Gets or sets the folder the PDFs are written to as typed; empty for the first drawing's folder.</summary>
        public string OutputFolder
        {
            get => _outputFolder;
            set
            {
                if (Set(ref _outputFolder, value ?? string.Empty))
                {
                    Options.OutputFolder = _outputFolder.Trim();
                    Raise(nameof(FileNameHint));
                }
            }
        }

        /// <summary>Gets or sets the name of the multi-sheet PDF as typed; empty for the first drawing's name.</summary>
        public string FileName
        {
            get => _fileName;
            set
            {
                if (Set(ref _fileName, value ?? string.Empty))
                {
                    Options.FileName = _fileName.Trim();
                    Raise(nameof(FileNameHint));
                }
            }
        }

        /// <summary>Gets the file the multi-sheet PDF would be written to now, as the list works it out.</summary>
        public string FileNameHint => List.MultiSheetFile();

        /// <summary>Gets or sets whether Add Sheets lists the Model of a drawing.</summary>
        public bool IncludeModel
        {
            get => Options.IncludeModel;
            set
            {
                Options.IncludeModel = value;
                Raise(nameof(IncludeModel));
            }
        }

        /// <summary>Gets or sets whether Add Sheets lists the layouts of a drawing.</summary>
        public bool IncludeLayouts
        {
            get => Options.IncludeLayouts;
            set
            {
                Options.IncludeLayouts = value;
                Raise(nameof(IncludeLayouts));
            }
        }

        /// <summary>Gets or sets Publish in background. The box is kept and does nothing here: a publish runs at once.</summary>
        public bool PublishInBackground
        {
            get => Options.PublishInBackground;
            set
            {
                Options.PublishInBackground = value;
                Raise(nameof(PublishInBackground));
            }
        }

        /// <summary>Gets or sets whether each PDF is opened in a viewer when it is written.</summary>
        public bool OpenInViewer
        {
            get => Options.OpenInViewer;
            set
            {
                Options.OpenInViewer = value;
                Raise(nameof(OpenInViewer));
            }
        }

        /// <summary>Gets or sets how the window asks the drawing files Add Sheets lists, as its Select Drawings dialog: the paths chosen, or null where it was cancelled.</summary>
        public Func<IReadOnlyList<string>> AskSheetFiles { get; set; }

        /// <summary>Gets or sets how the window asks the sheet list file Load List reads, as its Load List of Sheets dialog: the path, or null where it was cancelled.</summary>
        public Func<string> AskLoadList { get; set; }

        /// <summary>
        /// Gets or sets how the window asks where Save List writes, as its Save List As dialog: given the file offered, the path
        /// chosen, or null where it was cancelled.
        /// </summary>
        public Func<string, string> AskSaveList { get; set; }

        /// <summary>Gets or sets how the window asks whether a list loaded replaces the sheets listed or is added to them: true to append, false to replace, null to cancel.</summary>
        public Func<bool?> AskAppend { get; set; }

        /// <summary>Gets or sets how the window asks the folder the PDFs go to, given the folder now; the path chosen, or null where it was cancelled.</summary>
        public Func<string, string> AskOutputFolder { get; set; }

        /// <summary>Gets or sets how the window asks the drawing Import… takes a page setup from: the path, or null where it was cancelled.</summary>
        public Func<string> AskPageSetupFile { get; set; }

        /// <summary>Gets or sets how the window shows Import Page Setups for Publishing: true where OK was pressed.</summary>
        public Func<PublishImportChoiceViewModel, bool> ShowImportChoice { get; set; }

        private static string Count(int n, string what) =>
            n.ToString(CultureInfo.InvariantCulture) + " " + what + (n == 1 ? string.Empty : "s");

        internal void Say(string problem)
        {
            if (!string.IsNullOrEmpty(problem) || _message.Length > 0)
            {
                _message = problem ?? string.Empty;
                Raise(nameof(Message));
                Raise(nameof(HasProblem));
            }
        }

        private bool TryCopies(out int copies) =>
            int.TryParse(_copiesText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out copies)
            && copies >= 1
            && copies <= 99;

        /// <summary>Makes the rows again from the list, keeping selected the sheets that are still there.</summary>
        private void Reload()
        {
            var keep = new HashSet<CadPublishSheet>(_chosen.Select(r => r.Sheet));
            _notice = string.Empty;
            _chosen.Clear();
            Rows.Clear();

            foreach (CadPublishSheet sheet in List.Sheets)
            {
                Rows.Add(new PublishSheetRow(this, sheet));
            }

            _chosen.AddRange(Rows.Where(r => keep.Contains(r.Sheet)));
            Raise(nameof(Selected));
            Raise(nameof(SelectedRows));
            RaiseSelection();
        }

        private void RaiseSelection()
        {
            Raise(nameof(CanRemove));
            Raise(nameof(CanCopy));
            Raise(nameof(CanMoveUp));
            Raise(nameof(CanMoveDown));
            Raise(nameof(HasSheets));
            Raise(nameof(Message));
            Raise(nameof(FileNameHint));
        }

        /// <summary>
        /// Add Sheets: asks the drawing files and adds their Model and layouts as <see cref="CadPublishOptions.IncludeModel"/> and
        /// <see cref="CadPublishOptions.IncludeLayouts"/> say. A drawing that cannot be read is told, and the others are
        /// still added.
        /// </summary>
        /// <returns>The number of sheets added.</returns>
        public int AddSheets()
        {
            IReadOnlyList<string> files = AskSheetFiles?.Invoke();

            if (files == null || files.Count == 0)
            {
                return 0;
            }

            var problems = new List<string>();
            int added = 0;

            foreach (string file in files)
            {
                added += List.AddDrawing(file, out string problem).Count;

                if (problem != null)
                {
                    problems.Add(Path.GetFileName(file) + ": " + problem);
                }
            }

            Reload();
            Say(problems.Count == 0 ? null : string.Join(" ", problems));
            return added;
        }

        /// <summary>Remove: takes the selected sheets out of the list; the sheet after the first of them, or the last, is selected.</summary>
        public void Remove()
        {
            if (_chosen.Count == 0)
            {
                return;
            }

            int at = Rows.IndexOf(_chosen[0]);

            foreach (PublishSheetRow row in _chosen)
            {
                List.Remove(row.Sheet);
            }

            Reload();
            Selected = Rows.Count == 0 ? null : Rows[Math.Min(at, Rows.Count - 1)];
        }

        /// <summary>Remove All: empties the list.</summary>
        public void RemoveAll()
        {
            List.RemoveAll();
            Reload();
        }

        /// <summary>Move Up: moves each selected sheet one place earlier; those at the top already, together, stay.</summary>
        public void MoveUp() => Move(List.MoveUp, _chosen.Select(r => r.Sheet).ToList(), 0);

        /// <summary>Move Down: moves each selected sheet one place later; those at the bottom already, together, stay.</summary>
        public void MoveDown() =>
            Move(List.MoveDown, _chosen.Select(r => r.Sheet).Reverse().ToList(), List.Sheets.Count - 1);

        // The sheets are taken from the end they move to; one that has reached it stays, and is the end for the next.
        private void Move(Func<CadPublishSheet, bool> move, IReadOnlyList<CadPublishSheet> sheets, int end)
        {
            bool moved = false;

            foreach (CadPublishSheet sheet in sheets)
            {
                if (ReferenceEquals(List.Sheets[end], sheet))
                {
                    end += end == 0 ? 1 : -1;
                }
                else
                {
                    moved |= move(sheet);
                }
            }

            if (moved)
            {
                Reload();
            }
        }

        /// <summary>
        /// Load List: asks the sheet list file and whether it replaces the sheets listed or is added to them, and loads it,
        /// with the options it holds. A file that cannot be read is told as AutoCAD does, "Error reading list file."
        /// </summary>
        /// <returns>True where a list was loaded.</returns>
        public bool LoadList()
        {
            string file = AskLoadList?.Invoke();

            if (file == null)
            {
                return false;
            }

            bool append = false;

            if (List.Sheets.Count > 0)
            {
                bool? answer = AskAppend?.Invoke();

                if (answer == null && AskAppend != null)
                {
                    return false;
                }

                append = answer == true;
            }

            try
            {
                IReadOnlyList<string> notes = List.Load(file, append);
                _copiesText = Options.Copies.ToString(CultureInfo.InvariantCulture);
                _outputFolder = Options.OutputFolder ?? string.Empty;
                _fileName = Options.FileName ?? string.Empty;
                Reload();

                foreach (
                    string name in new[]
                    {
                        nameof(PublishTo),
                        nameof(IsPdf),
                        nameof(IsMultiSheet),
                        nameof(IsSingleSheet),
                        nameof(IsMultiSheetEnabled),
                        nameof(IsCopiesEnabled),
                        nameof(IsFileNameEnabled),
                        nameof(CopiesText),
                        nameof(OutputFolder),
                        nameof(FileName),
                        nameof(OpenInViewer),
                    }
                )
                {
                    Raise(name);
                }

                Say(notes.Count == 0 ? null : string.Join(" ", notes));
                return true;
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is FormatException
                    || exception is UnauthorizedAccessException
                )
            {
                GeometryHelperLog.Warn("PublishViewModel: the sheet list " + file + " could not be read.", exception);
                Say(CadTexts.Get("ui.publish.error-reading-list-file"));
                return false;
            }
        }

        /// <summary>Save List: asks the file, offered as the first drawing's name, and writes the sheets and options to it.</summary>
        /// <returns>True where the list was written.</returns>
        public bool SaveList()
        {
            string first = List.Sheets.Select(s => s.DrawingFile).FirstOrDefault(f => f.Length > 0);
            string offered =
                first == null ? Path.Combine(List.OutputFolder(), "Publish.dsd") : Path.ChangeExtension(first, ".dsd");
            string file = AskSaveList?.Invoke(offered);

            if (file == null)
            {
                return false;
            }

            try
            {
                List.Save(file.EndsWith(".dsd", StringComparison.OrdinalIgnoreCase) ? file : file + ".dsd");
                Say(null);
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelperLog.Warn(
                    "PublishViewModel: the sheet list " + file + " could not be written.",
                    exception
                );
                Say(CadTexts.Get("ui.publish.error-writing-list"));
                return false;
            }
        }

        /// <summary>Browse for the output folder: asks it and sets it.</summary>
        public void BrowseOutputFolder()
        {
            string folder = AskOutputFolder?.Invoke(List.OutputFolder());

            if (!string.IsNullOrEmpty(folder))
            {
                OutputFolder = folder;
            }
        }

        /// <summary>
        /// Import… in a sheet's Page Setup list: asks the drawing, lists its page setups in Import Page Setups for Publishing
        /// and sets the sheet to the one chosen. A drawing with none, or one that cannot be read, is told.
        /// </summary>
        /// <param name="row">The sheet.</param>
        internal void ImportPageSetup(PublishSheetRow row)
        {
            string file = AskPageSetupFile?.Invoke();

            if (file == null)
            {
                return;
            }

            IReadOnlyList<string> names = List.ImportablePageSetups(row.Sheet, file, out string problem);

            if (problem != null)
            {
                Say(problem);
                return;
            }

            if (names.Count == 0)
            {
                Say(CadTexts.Format("ui.publish.the-drawing-has-no-page-setups", Path.GetFileName(file)));
                return;
            }

            var choice = new PublishImportChoiceViewModel(file, names);

            if (names.Count > 1 && (ShowImportChoice == null || !ShowImportChoice(choice) || !choice.CanOk))
            {
                return;
            }

            Say(List.SetPageSetup(row.Sheet, choice.Selected, file));
        }

        /// <summary>
        /// Publish: checks what the dialog holds before it is carried out: when publishing to a plotter, the number of copies
        /// is a number from 1 to 99, and at least one sheet can be published.
        /// </summary>
        /// <returns>True where the list may be published; else <see cref="Message"/> says what is wrong.</returns>
        public bool Accept()
        {
            if (IsCopiesEnabled && !TryCopies(out _))
            {
                Say(CadTexts.Get("ui.publish.the-number-of-copies-must-be"));
                return false;
            }

            if (!List.Sheets.Any(s => s.IsLoaded))
            {
                Say(CadCommands.NoPlottableSheets);
                return false;
            }

            Say(null);
            return true;
        }
    }
}
