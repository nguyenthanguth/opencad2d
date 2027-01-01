using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using OpenCAD2D.SheetSets;

namespace OpenCAD2D.Wpf
{
    /// <summary>A row of the Files Tree of ETRANSMIT's Create Transmittal: the drawing, a kind of file, or a file, each with its box.</summary>
    public sealed class EtransmitNode : ObservableObject
    {
        private readonly List<EtransmitNode> _children = new List<EtransmitNode>();
        private readonly EtransmitViewModel _owner;
        private bool _isExpanded = true;

        internal EtransmitNode(EtransmitViewModel owner, string text, int level, CadTransmittalFile file)
        {
            _owner = owner;
            Text = text;
            Level = level;
            File = file;
        }

        /// <summary>Gets the words of the row.</summary>
        public string Text { get; }

        /// <summary>Gets how deep the row is: 0 the drawing, 1 a kind of file, 2 a file.</summary>
        public int Level { get; }

        /// <summary>Gets the space in front of the row.</summary>
        public double Indent => Level * 18.0;

        /// <summary>Gets the file of the row; null for a kind of file.</summary>
        public CadTransmittalFile File { get; }

        /// <summary>Gets whether rows are under it, so that it has an arrow.</summary>
        public bool IsExpandable => _children.Count > 0;

        /// <summary>Gets or sets whether the rows under it are shown.</summary>
        public bool IsExpanded
        {
            get => _isExpanded;
            set
            {
                if (Set(ref _isExpanded, value))
                {
                    _owner.ShowRows();
                }
            }
        }

        internal IReadOnlyList<EtransmitNode> Children => _children;

        /// <summary>Gets the files of the row and of those under it.</summary>
        private IEnumerable<CadTransmittalFile> Files =>
            (File == null ? Enumerable.Empty<CadTransmittalFile>() : new[] { File }).Concat(
                _children.SelectMany(c => c.Files)
            );

        /// <summary>Gets or sets the box: ticked, not, or some of what is under it (null).</summary>
        public bool? IsChecked
        {
            get
            {
                if (File != null && _children.Count == 0)
                {
                    return File.IsIncluded;
                }

                List<CadTransmittalFile> found = Files.Where(f => f.IsFound).ToList();
                return found.All(f => f.IsIncluded) ? true
                    : found.Any(f => f.IsIncluded) ? (bool?)null
                    : false;
            }
            set
            {
                foreach (CadTransmittalFile file in Files.ToList())
                {
                    file.IsIncluded = value == true;
                }

                _owner.Ticked();
            }
        }

        /// <summary>Gets whether the box can be changed: not where no file of the row was found.</summary>
        public bool IsEnabled => Files.Any(f => f.IsFound);

        /// <summary>Gets what the right of the row says: a file's size, or that it is missing.</summary>
        public string SizeText =>
            File == null ? string.Empty
            : File.IsFound ? File.SizeText
            : "Missing";

        /// <summary>Gets whether the file of the row was not found.</summary>
        public bool IsMissing => File != null && !File.IsFound;

        internal void Add(EtransmitNode child) => _children.Add(child);

        internal void Refresh()
        {
            Raise(nameof(IsChecked));

            foreach (EtransmitNode child in _children)
            {
                child.Refresh();
            }
        }
    }

    /// <summary>A row of the Files Table: a file's name, folder, drawing version, size and date.</summary>
    public sealed class EtransmitFileRow : ObservableObject
    {
        private readonly EtransmitViewModel _owner;

        internal EtransmitFileRow(EtransmitViewModel owner, CadTransmittalFile file)
        {
            _owner = owner;
            File = file;
            Folder = file.IsFound ? Path.GetDirectoryName(file.Source) : CadTexts.Get("ui.etransmit.not-found");
            Version = EtransmitViewModel.VersionOf(file.Source);
            Date = file.IsFound
                ? System
                    .IO.File.GetLastWriteTime(CadSettingsFile.LongIfNeeded(file.Source))
                    .ToString("d", CultureInfo.CurrentCulture)
                : string.Empty;
        }

        /// <summary>Gets the file.</summary>
        public CadTransmittalFile File { get; }

        /// <summary>Gets the file's name.</summary>
        public string Name => File.Name;

        /// <summary>Gets the folder the file is in.</summary>
        public string Folder { get; }

        /// <summary>Gets the version of a DWG, as 2018; empty for other files.</summary>
        public string Version { get; }

        /// <summary>Gets the size.</summary>
        public string SizeText => File.SizeText;

        /// <summary>Gets when the file was last written.</summary>
        public string Date { get; }

        /// <summary>Gets whether the file was not found.</summary>
        public bool IsMissing => !File.IsFound;

        /// <summary>Gets whether the box can be changed.</summary>
        public bool IsEnabled => File.IsFound;

        /// <summary>Gets or sets the box.</summary>
        public bool IsIncluded
        {
            get => File.IsIncluded;
            set
            {
                File.IsIncluded = value;
                _owner.Ticked();
            }
        }

        internal void Refresh() => Raise(nameof(IsIncluded));
    }

    /// <summary>
    /// ETRANSMIT's Create Transmittal: the files of the drawing by the current transmittal setup, as a tree and a table,
    /// the setup chosen, the notes and the report. OK settles where the package goes; it is written once the dialog closes.
    /// </summary>
    public sealed class EtransmitViewModel : ObservableObject
    {
        private readonly CadDocument _document;
        private readonly string _plotStyleFolder;
        private readonly List<string> _added = new List<string>();
        private EtransmitNode _root;
        private string _notes = string.Empty;
        private string _notice = string.Empty;

        /// <summary>Makes the dialog over a drawing that is saved.</summary>
        /// <param name="document">The drawing.</param>
        /// <param name="setups">The transmittal setups.</param>
        /// <param name="plotStyleFolder">The plot style folder; null for the drawing's own.</param>
        /// <exception cref="ArgumentNullException">Thrown when the drawing or the setups are null.</exception>
        public EtransmitViewModel(CadDocument document, CadTransmittalSetups setups, string plotStyleFolder)
        {
            _document = document ?? throw new ArgumentNullException(nameof(document));
            Setups = setups ?? throw new ArgumentNullException(nameof(setups));
            _plotStyleFolder = plotStyleFolder;
            Gather();
        }

        /// <summary>Gets the transmittal setups.</summary>
        public CadTransmittalSetups Setups { get; }

        /// <summary>Gets the names of the setups.</summary>
        public IReadOnlyList<string> SetupNames => Setups.All.Select(s => s.Name).ToList();

        /// <summary>Gets or sets the name of the current setup; the files are listed again by it.</summary>
        public string SelectedSetup
        {
            get => Setups.Current.Name;
            set
            {
                CadTransmittalSetup setup = Setups.Find(value);

                if (setup != null && setup != Setups.Current)
                {
                    Setups.Current = setup;
                    Gather();
                    Raise(nameof(SelectedSetup));
                }
            }
        }

        /// <summary>Gets the transmittal the list was made by.</summary>
        public CadTransmittal Transmittal { get; private set; }

        /// <summary>Gets the files.</summary>
        public IReadOnlyList<CadTransmittalFile> Files { get; private set; }

        /// <summary>Gets the rows of the Files Tree that are shown.</summary>
        public ObservableCollection<EtransmitNode> Rows { get; } = new ObservableCollection<EtransmitNode>();

        /// <summary>Gets the rows of the Files Table.</summary>
        public ObservableCollection<EtransmitFileRow> FileRows { get; } = new ObservableCollection<EtransmitFileRow>();

        /// <summary>Gets or sets the notes that go in the report.</summary>
        public string Notes
        {
            get => _notes;
            set => Set(ref _notes, value ?? string.Empty);
        }

        /// <summary>Gets the line under the list: <c>6 files, 1.5 MB. 1 not found</c>, or what went wrong.</summary>
        public string FooterText
        {
            get
            {
                if (_notice.Length > 0)
                {
                    return _notice;
                }

                List<CadTransmittalFile> sent = Files.Where(f => f.IsIncluded).ToList();
                int missing = Files.Count(f => !f.IsFound);
                string listed = CadTexts.Plural(
                    "ui.etransmit.files-size",
                    sent.Count,
                    CadTransmittalFile.SizeOf(sent.Sum(f => f.Size))
                );
                return missing == 0
                    ? listed
                    : CadTexts.Format(
                        "ui.etransmit.footer-not-found",
                        listed,
                        missing.ToString(CultureInfo.InvariantCulture)
                    );
            }
        }

        /// <summary>Gets the path OK settled on; null until then.</summary>
        public string PackagePath { get; private set; }

        /// <summary>Gets or sets how a package's name is asked for: given the path offered, the path or null.</summary>
        public Func<string, string> AskPackagePath { get; set; }

        /// <summary>Gets or sets how the report is shown.</summary>
        public Action<string> ShowReport { get; set; }

        /// <summary>Lists the files again after Transmittal Setups, which may have changed the names and the current setup.</summary>
        public void SetupsChanged()
        {
            Gather();
            Raise(nameof(SetupNames));
            Raise(nameof(SelectedSetup));
        }

        /// <summary>Lists the files again, keeping the files added and the boxes cleared.</summary>
        public void Gather()
        {
            var cleared = new HashSet<string>(
                (Files ?? Array.Empty<CadTransmittalFile>())
                    .Where(f => f.IsFound && !f.IsIncluded)
                    .Select(f => f.Source),
                StringComparer.OrdinalIgnoreCase
            );
            _notice = string.Empty;

            try
            {
                Transmittal = CadTransmittal.ForDrawing(_document, Setups.Current, _plotStyleFolder);

                foreach (string path in _added)
                {
                    Transmittal.AddFile(path);
                }

                Files = Transmittal.Gather(null);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                GeometryHelperLog.Warn("ETRANSMIT: the files were not listed.", e);
                _notice = CadTexts.Format("ui.etransmit.the-files-cannot-be-listed", e.Message);
                Files = Array.Empty<CadTransmittalFile>();
            }

            foreach (CadTransmittalFile file in Files.Where(f => f.IsFound && cleared.Contains(f.Source)))
            {
                file.IsIncluded = false;
            }

            Build();
        }

        /// <summary>Adds files to the transmittal (Add File...).</summary>
        /// <param name="paths">The files.</param>
        /// <exception cref="ArgumentNullException">Thrown when the paths are null.</exception>
        public void AddFiles(IEnumerable<string> paths)
        {
            _added.AddRange(paths ?? throw new ArgumentNullException(nameof(paths)));
            Gather();
        }

        /// <summary>Makes the report as it would be written and shows it.</summary>
        /// <returns>The text.</returns>
        public string ViewReport()
        {
            string report = string.Empty;

            if (Transmittal != null && Files.Count > 0)
            {
                Transmittal.Notes = _notes;
                report = Transmittal.Report(Files, Transmittal.PackagePath());
                ShowReport?.Invoke(report);
            }

            return report;
        }

        /// <summary>OK: settles where the package goes, asking where the setup says to.</summary>
        /// <returns>True when a path was settled, in <see cref="PackagePath"/>.</returns>
        public bool Accept()
        {
            if (Transmittal == null || Files.Count == 0)
            {
                return false;
            }

            Transmittal.Notes = _notes;
            string path = Transmittal.PackagePath();

            if (Transmittal.Setup.NameRule == CadTransmittalNameRule.Prompt && AskPackagePath != null)
            {
                path = AskPackagePath(path);

                if (path != null && Transmittal.Setup.PackageType == CadTransmittalPackageType.Folder)
                {
                    path = Transmittal.FolderPicked(path);
                }
            }

            PackagePath = path;
            return !string.IsNullOrWhiteSpace(path);
        }

        /// <summary>The version of a DWG as the year AutoCAD calls it, 2018; empty for another file and one that cannot be read.</summary>
        internal static string VersionOf(string path)
        {
            if (path == null || !CadDrawingFile.IsDwgName(path))
            {
                return string.Empty;
            }

            try
            {
                string code = CadDrawingFile.ReadDwgVersion(path);
                return EtransmitSetupViewModel
                    .Versions.FirstOrDefault(v => v.Key == code)
                    .Value?.Split(' ')[1]
                    .Split('/')[0]
                    ?? string.Empty;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return string.Empty;
            }
        }

        internal void Ticked()
        {
            _root?.Refresh();

            foreach (EtransmitFileRow row in FileRows)
            {
                row.Refresh();
            }

            Raise(nameof(FooterText));
        }

        private void Build()
        {
            _root = null;
            FileRows.Clear();
            CadTransmittalFile drawing = Files.FirstOrDefault(f =>
                f.IsFound && string.Equals(f.Source, _document.FileName, StringComparison.OrdinalIgnoreCase)
            );

            if (drawing != null)
            {
                _root = new EtransmitNode(
                    this,
                    CadTexts.Format("ui.etransmit.current-drawing", drawing.Name),
                    0,
                    drawing
                );

                void Kind(string heading, CadTransmittalFileKind kind)
                {
                    var group = new EtransmitNode(this, heading, 1, null);

                    foreach (CadTransmittalFile file in Files.Where(f => f.Kind == kind && f != drawing))
                    {
                        group.Add(new EtransmitNode(this, file.Name, 2, file));
                    }

                    if (group.IsExpandable)
                    {
                        _root.Add(group);
                    }
                }

                Kind(CadTexts.Get("ui.etransmit.external-references"), CadTransmittalFileKind.ExternalReference);
                Kind(CadTexts.Get("ui.etransmit.image-attachments"), CadTransmittalFileKind.Image);
                Kind(CadTexts.Get("ui.etransmit.pdf-underlays"), CadTransmittalFileKind.PdfUnderlay);
                Kind(CadTexts.Get("ui.etransmit.data-links"), CadTransmittalFileKind.DataLink);
                Kind(CadTexts.Get("ui.etransmit.plot-style-tables"), CadTransmittalFileKind.PlotStyleTable);
                Kind(CadTexts.Get("ui.etransmit.fonts"), CadTransmittalFileKind.Font);
                Kind(CadTexts.Get("ui.etransmit.user-added-files"), CadTransmittalFileKind.Other);
            }

            foreach (CadTransmittalFile file in Files)
            {
                FileRows.Add(new EtransmitFileRow(this, file));
            }

            ShowRows();
            Raise(nameof(FooterText));
        }

        internal void ShowRows()
        {
            Rows.Clear();

            void Show(EtransmitNode node)
            {
                Rows.Add(node);

                if (node.IsExpanded)
                {
                    foreach (EtransmitNode child in node.Children)
                    {
                        Show(child);
                    }
                }
            }

            if (_root != null)
            {
                Show(_root);
            }
        }
    }

    /// <summary>Modify Transmittal Setup: a copy of a setup's values, put back by OK.</summary>
    public sealed class EtransmitSetupViewModel : ObservableObject
    {
        internal static readonly KeyValuePair<string, string>[] Versions =
        {
            new KeyValuePair<string, string>("AC1032", "AutoCAD 2018/LT 2018 Drawing Format"), // not translated: a name of a setup or of a file format
            new KeyValuePair<string, string>("AC1027", "AutoCAD 2013/LT 2013 Drawing Format"), // not translated: a name of a setup or of a file format
            new KeyValuePair<string, string>("AC1024", "AutoCAD 2010/LT 2010 Drawing Format"), // not translated: a name of a setup or of a file format
            new KeyValuePair<string, string>("AC1021", "AutoCAD 2007/LT 2007 Drawing Format"), // not translated: a name of a setup or of a file format
            new KeyValuePair<string, string>("AC1018", "AutoCAD 2004/LT 2004 Drawing Format"), // not translated: a name of a setup or of a file format
            new KeyValuePair<string, string>("AC1015", "AutoCAD 2000/LT2000 Drawing Format"), // not translated: a name of a setup or of a file format
        };

        /// <summary>Makes the dialog's values from a setup.</summary>
        /// <param name="setup">The setup; a copy is changed.</param>
        /// <param name="drawingPath">The drawing, whose folder and name the empty boxes show.</param>
        /// <exception cref="ArgumentNullException">Thrown when the setup is null.</exception>
        public EtransmitSetupViewModel(CadTransmittalSetup setup, string drawingPath)
        {
            Setup = (setup ?? throw new ArgumentNullException(nameof(setup))).Clone();
            DrawingPath = drawingPath ?? string.Empty;
        }

        /// <summary>Gets the values.</summary>
        public CadTransmittalSetup Setup { get; }

        private string DrawingPath { get; }

        /// <summary>Gets the title, naming the setup.</summary>
        public string Title => CadTexts.Format("ui.etransmit.title.modify-transmittal-setup", Setup.Name);

        /// <summary>Gets the package types.</summary>
        public IReadOnlyList<string> PackageTypes { get; } =
            new[] { "Zip (*.zip)", CadTexts.Get("ui.etransmit.folder-set-of-files") };

        /// <summary>Gets or sets which package type is chosen.</summary>
        public int PackageTypeIndex
        {
            get => (int)Setup.PackageType;
            set
            {
                Setup.PackageType = (CadTransmittalPackageType)Math.Max(0, value);
                Raise(nameof(PackageTypeIndex));
                Raise(nameof(NameShown));
            }
        }

        /// <summary>Gets the file formats.</summary>
        public IReadOnlyList<string> Formats { get; } =
            new[] { CadTexts.Get("ui.etransmit.keep-existing-drawing-file-formats") }
                .Concat(Versions.Select(v => v.Value))
                .ToList();

        /// <summary>Gets or sets which format is chosen.</summary>
        public int FormatIndex
        {
            get => Array.FindIndex(Versions, v => v.Key == Setup.FileVersion) + 1;
            set => Setup.FileVersion = value > 0 && value <= Versions.Length ? Versions[value - 1].Key : string.Empty;
        }

        /// <summary>Gets or sets the folder of the package; the drawing's folder is shown where the setup has none.</summary>
        public string Folder
        {
            get => Setup.Folder.Length > 0 ? Setup.Folder : DrawingFolder;
            set
            {
                Setup.Folder = string.Equals(value, DrawingFolder, StringComparison.OrdinalIgnoreCase) ? "" : value;
                Raise(nameof(Folder));
            }
        }

        /// <summary>Gets or sets the root of the organized folder structure.</summary>
        public string RootFolder
        {
            get => Setup.RootFolder.Length > 0 ? Setup.RootFolder : DrawingFolder;
            set
            {
                Setup.RootFolder = string.Equals(value, DrawingFolder, StringComparison.OrdinalIgnoreCase) ? "" : value;
                Raise(nameof(RootFolder));
            }
        }

        private string DrawingFolder =>
            DrawingPath.Length == 0 ? string.Empty : Path.GetDirectoryName(DrawingPath) ?? string.Empty;

        /// <summary>Gets the ways the package is named.</summary>
        public IReadOnlyList<string> NameRules { get; } =
            new[]
            {
                CadTexts.Get("ui.etransmit.prompt-for-a-filename"),
                CadTexts.Get("ui.etransmit.overwrite-if-necessary"),
                CadTexts.Get("ui.etransmit.increment-file-name-if-necessary"),
            };

        /// <summary>Gets or sets which way is chosen.</summary>
        public int NameRuleIndex
        {
            get => (int)Setup.NameRule;
            set => Setup.NameRule = (CadTransmittalNameRule)Math.Max(0, value);
        }

        /// <summary>Gets the name the package will have.</summary>
        public string NameShown =>
            (DrawingPath.Length == 0 ? "Drawing" : Path.GetFileNameWithoutExtension(DrawingPath))
            + " - "
            + Setup.Name
            + (Setup.PackageType == CadTransmittalPackageType.Zip ? ".zip" : string.Empty);

        /// <summary>Gets or sets "Use organized folder structure".</summary>
        public bool IsOrganized
        {
            get => Setup.PathOption == CadTransmittalPathOption.OrganizedFolders;
            set => Choose(value, CadTransmittalPathOption.OrganizedFolders);
        }

        /// <summary>Gets or sets "Place all files in one folder".</summary>
        public bool IsOneFolder
        {
            get => Setup.PathOption == CadTransmittalPathOption.OneFolder;
            set => Choose(value, CadTransmittalPathOption.OneFolder);
        }

        /// <summary>Gets or sets "Keep files and folders as is".</summary>
        public bool IsAsIs
        {
            get => Setup.PathOption == CadTransmittalPathOption.KeepAsIs;
            set => Choose(value, CadTransmittalPathOption.KeepAsIs);
        }

        /// <summary>Gets or sets "Set default plotter to 'None'".</summary>
        public bool PlotterNone
        {
            get => Setup.PlotterNone;
            set => Setup.PlotterNone = value;
        }

        /// <summary>Gets or sets "Bind external references".</summary>
        public bool Bind
        {
            get => Setup.BindExternalReferences;
            set
            {
                Setup.BindExternalReferences = value;
                Raise(nameof(Bind));
            }
        }

        /// <summary>Gets or sets Bind, of the two ways to bind.</summary>
        public bool IsBind
        {
            get => !Setup.BindAsInsert;
            set => Setup.BindAsInsert = !value;
        }

        /// <summary>Gets or sets Insert, of the two ways to bind.</summary>
        public bool IsInsert
        {
            get => Setup.BindAsInsert;
            set => Setup.BindAsInsert = value;
        }

        /// <summary>Gets or sets "Purge drawings".</summary>
        public bool Purge
        {
            get => Setup.Purge;
            set => Setup.Purge = value;
        }

        /// <summary>Gets or sets "Include fonts".</summary>
        public bool IncludeFonts
        {
            get => Setup.IncludeFonts;
            set => Setup.IncludeFonts = value;
        }

        /// <summary>Gets or sets "Include unloaded file references".</summary>
        public bool IncludeUnloaded
        {
            get => Setup.IncludeUnloaded;
            set => Setup.IncludeUnloaded = value;
        }

        /// <summary>Gets or sets the description.</summary>
        public string Description
        {
            get => Setup.Description;
            set => Setup.Description = value;
        }

        private void Choose(bool chosen, CadTransmittalPathOption option)
        {
            if (chosen)
            {
                Setup.PathOption = option;
                Raise(nameof(IsOrganized));
                Raise(nameof(IsOneFolder));
                Raise(nameof(IsAsIs));
            }
        }
    }

    /// <summary>Transmittal Setups: New, Rename, Modify and Delete over the setups; Standard is neither renamed nor deleted.</summary>
    public sealed class EtransmitSetupsViewModel : ObservableObject
    {
        private string _selected;

        /// <summary>Makes the dialog over the setups.</summary>
        /// <param name="setups">The setups; they are changed at once.</param>
        /// <param name="drawingPath">The drawing.</param>
        /// <exception cref="ArgumentNullException">Thrown when the setups are null.</exception>
        public EtransmitSetupsViewModel(CadTransmittalSetups setups, string drawingPath)
        {
            Setups = setups ?? throw new ArgumentNullException(nameof(setups));
            DrawingPath = drawingPath;
            _selected = setups.Current.Name;
            Fill();
        }

        private CadTransmittalSetups Setups { get; }

        private string DrawingPath { get; }

        /// <summary>Gets the names.</summary>
        public ObservableCollection<string> Names { get; } = new ObservableCollection<string>();

        /// <summary>Gets or sets the setup selected.</summary>
        public string Selected
        {
            get => _selected;
            set
            {
                if (Set(ref _selected, value))
                {
                    Raise(nameof(CanChange));
                }
            }
        }

        /// <summary>Gets whether the setup selected can be renamed and deleted.</summary>
        public bool CanChange => Setups.Find(_selected) is CadTransmittalSetup s && !CadTransmittalSetups.IsStandard(s);

        /// <summary>Gets or sets how a new setup's name is asked: what is asked, giving the name or null.</summary>
        public Func<StyleNameViewModel, string> AskName { get; set; }

        /// <summary>Gets or sets how Modify Transmittal Setup is shown: true for OK.</summary>
        public Func<EtransmitSetupViewModel, bool> ShowModify { get; set; }

        /// <summary>Gets or sets how Delete asks, given the name of the setup: true to delete it.</summary>
        public Func<string, bool> ConfirmDelete { get; set; }

        /// <summary>New...: a setup made from another, then modified.</summary>
        public void New()
        {
            var ask = new StyleNameViewModel(
                CadTexts.Get("ui.etransmit.title.new-transmittal-setup"),
                "Copy of " + _selected, // not translated: a name of a setup or of a file format
                name => Setups.Find(name) != null,
                Names.ToList(),
                _selected
            )
            {
                UseFor = string.Empty,
            };
            string name = AskName?.Invoke(ask);

            if (string.IsNullOrWhiteSpace(name) || Setups.Find(name) != null)
            {
                return;
            }

            CadTransmittalSetup setup = (Setups.Find(ask.StartWith) ?? Setups.Current).Clone();
            setup.Name = name;
            setup.Description = string.Empty;
            Setups.Put(setup);
            Fill();
            Selected = setup.Name;
            Modify();
        }

        /// <summary>Rename: a new name for the setup selected.</summary>
        public void Rename()
        {
            if (!CanChange)
            {
                return;
            }

            string old = _selected;
            var ask = new StyleNameViewModel(CadTexts.Get("ui.etransmit.title.rename-transmittal-setup"), old, name =>
                !string.Equals(name, old, StringComparison.OrdinalIgnoreCase) && Setups.Find(name) != null
            );
            string typed = AskName?.Invoke(ask);

            if (Setups.Rename(old, typed))
            {
                Fill();
                Selected = Setups.Find(typed).Name;
            }
        }

        /// <summary>Modify...: the values of the setup selected.</summary>
        public void Modify()
        {
            CadTransmittalSetup setup = Setups.Find(_selected);

            if (setup == null)
            {
                return;
            }

            var model = new EtransmitSetupViewModel(setup, DrawingPath);

            if (ShowModify?.Invoke(model) == true)
            {
                Setups.Put(model.Setup);
            }
        }

        /// <summary>Delete: the setup selected goes, once <see cref="ConfirmDelete"/> says so.</summary>
        public void Delete()
        {
            if (CanChange && ConfirmDelete?.Invoke(_selected) != false && Setups.Remove(_selected))
            {
                Fill();
                Selected = Setups.Current.Name;
            }
        }

        private void Fill()
        {
            string keep = _selected;
            Names.Clear();

            foreach (CadTransmittalSetup setup in Setups.All)
            {
                Names.Add(setup.Name);
            }

            _selected = keep;
            Raise(nameof(Selected));
            Raise(nameof(CanChange));
        }
    }
}
