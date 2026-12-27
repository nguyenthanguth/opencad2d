using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Input;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>A standards file of the Configure Standards list.</summary>
    public sealed class StandardsFileRowViewModel
    {
        internal StandardsFileRowViewModel(int number, string path, bool found)
        {
            Number = number;
            Path = path;
            Found = found;
        }

        /// <summary>Gets the file's place in the list, from 1: where two files differ the lower wins.</summary>
        public int Number { get; }

        /// <summary>Gets the path as the drawing keeps it.</summary>
        public string Path { get; }

        /// <summary>Gets whether the file is there; a file not found is written in the warning colour.</summary>
        public bool Found { get; }

        /// <summary>Gets the file's name without its folder and extension.</summary>
        public string Title => System.IO.Path.GetFileNameWithoutExtension(Path);

        /// <summary>Gives the row in words, as a screen reader names it.</summary>
        /// <returns>The words.</returns>
        public override string ToString() =>
            Number.ToString(CultureInfo.InvariantCulture) + ", " + Title + (Found ? string.Empty : ", file not found");
    }

    /// <summary>A line of the description beside a list: a muted label and its value.</summary>
    public sealed class StandardsFactViewModel
    {
        internal StandardsFactViewModel(string label, string value)
        {
            Label = label;
            Value = value;
        }

        /// <summary>Gets the label.</summary>
        public string Label { get; }

        /// <summary>Gets the value.</summary>
        public string Value { get; }

        /// <summary>Gives the row in words, as a screen reader names it.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => Label + ": " + Value;
    }

    /// <summary>A plug-in of the Plug-ins tab: one of the five kinds CHECKSTANDARDS checks, ticked to check it.</summary>
    public sealed class StandardsPluginViewModel : ObservableObject
    {
        private bool _on;

        internal StandardsPluginViewModel(CadDwsKind kind, string name, string purpose, bool on)
        {
            Kind = kind;
            Name = name;
            Purpose = purpose;
            _on = on;
        }

        /// <summary>Gets the kind.</summary>
        public CadDwsKind Kind { get; }

        /// <summary>Gets the name, as AutoCAD's: Dimension Styles, Layers, Linetypes, Text Styles.</summary>
        public string Name { get; }

        /// <summary>Gets what it checks, in a sentence.</summary>
        public string Purpose { get; }

        /// <summary>Gets or sets whether CHECKSTANDARDS checks the kind.</summary>
        public bool IsOn
        {
            get => _on;
            set => Set(ref _on, value);
        }

        /// <summary>Gives the row in words, as a screen reader names it.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => Name;
    }

    /// <summary>
    /// STANDARDS, the Configure Standards dialog: the Standards tab with the drawing's standards files, added, removed and moved,
    /// and the description of the one chosen; the Plug-ins tab with the kinds that are checked. Driven with no window; the window
    /// sets <see cref="PickFiles"/> and closes on <see cref="Closed"/>.
    /// </summary>
    public sealed class ConfigureStandardsViewModel : ObservableObject
    {
        private readonly CadStandardsConfigureRequest _request;
        private int _selected = -1;
        private int _tab;
        private StandardsPluginViewModel _plugin;

        /// <summary>Makes the dialog over its request, the plug-ins ticked as the settings keep them.</summary>
        /// <param name="request">The request.</param>
        /// <param name="settings">The user's settings.</param>
        /// <param name="version">The app's version, which a plug-in's description gives.</param>
        /// <exception cref="ArgumentNullException">Thrown when the request or the settings are null.</exception>
        public ConfigureStandardsViewModel(
            CadStandardsConfigureRequest request,
            GlobalSettings settings,
            string version = ""
        )
        {
            _request = request ?? throw new ArgumentNullException(nameof(request));

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            Version = version;
            Plugins = new[]
            {
                new StandardsPluginViewModel(
                    CadDwsKind.DimensionStyle,
                    "Dimension Styles",
                    "Checks that each dimension style of the drawing is in a standards file, and that its variables are those given there.",
                    settings.StandardsCheckDimensionStyles
                ),
                new StandardsPluginViewModel(
                    CadDwsKind.Layer,
                    "Layers",
                    "Checks that each layer of the drawing is in a standards file, and that its color, linetype, lineweight and plot style are those given there.",
                    settings.StandardsCheckLayers
                ),
                new StandardsPluginViewModel(
                    CadDwsKind.Linetype,
                    "Linetypes",
                    "Checks that each linetype of the drawing is in a standards file, and that its description and pattern are those given there.",
                    settings.StandardsCheckLinetypes
                ),
                new StandardsPluginViewModel(
                    CadDwsKind.MultileaderStyle,
                    "Multileader Styles",
                    "Checks that each multileader style of the drawing is in a standards file, and that its properties are those given there.",
                    settings.StandardsCheckMultileaderStyles
                ),
                new StandardsPluginViewModel(
                    CadDwsKind.TextStyle,
                    "Text Styles",
                    "Checks that each text style of the drawing is in a standards file, and that its fonts, height, width factor, oblique angle and effects are those given there.",
                    settings.StandardsCheckTextStyles
                ),
            };

            foreach (StandardsPluginViewModel plugin in Plugins)
            {
                plugin.PropertyChanged += (s, e) =>
                {
                    Raise(nameof(CanCheck));
                    Commands();
                };
            }

            _plugin = Plugins[1];
            Files = new ObservableCollection<StandardsFileRowViewModel>();
            AddCommand = new DelegateCommand(_ => Add());
            RemoveCommand = new DelegateCommand(_ => Remove(), _ => Selected >= 0);
            UpCommand = new DelegateCommand(_ => Move(-1), _ => Selected > 0);
            DownCommand = new DelegateCommand(_ => Move(1), _ => Selected >= 0 && Selected < Files.Count - 1);
            CheckCommand = new DelegateCommand(_ => Close(true, true), _ => CanCheck);
            OkCommand = new DelegateCommand(_ => Close(true, false));
            CancelCommand = new DelegateCommand(_ => Close(false, false));
            SettingsCommand = new DelegateCommand(_ => ShowSettings?.Invoke());
            Fill(_request.Paths.Count > 0 ? 0 : -1);
        }

        /// <summary>Gets the request.</summary>
        public CadStandardsConfigureRequest Request => _request;

        /// <summary>Gets the app's version.</summary>
        public string Version { get; }

        /// <summary>Gets the standards files listed.</summary>
        public ObservableCollection<StandardsFileRowViewModel> Files { get; }

        /// <summary>Gets the five plug-ins.</summary>
        public IReadOnlyList<StandardsPluginViewModel> Plugins { get; }

        /// <summary>Gets or sets the tab shown: 0 Standards, 1 Plug-ins.</summary>
        public int Tab
        {
            get => _tab;
            set
            {
                if (Set(ref _tab, value))
                {
                    Raise(nameof(IsStandardsTab));
                    Raise(nameof(IsPluginsTab));
                }
            }
        }

        /// <summary>Gets or sets whether the Standards tab is shown.</summary>
        public bool IsStandardsTab
        {
            get => _tab == 0;
            set
            {
                if (value)
                {
                    Tab = 0;
                }
            }
        }

        /// <summary>Gets or sets whether the Plug-ins tab is shown.</summary>
        public bool IsPluginsTab
        {
            get => _tab == 1;
            set
            {
                if (value)
                {
                    Tab = 1;
                }
            }
        }

        /// <summary>Gets or sets the position of the file chosen; -1 for none.</summary>
        public int Selected
        {
            get => _selected;
            set
            {
                if (Set(ref _selected, value))
                {
                    Raise(nameof(FileTitle));
                    Raise(nameof(FileFacts));
                    Commands();
                }
            }
        }

        /// <summary>Gets the name of the file chosen, with its extension; empty for none.</summary>
        public string FileTitle =>
            _selected < 0 || _selected >= Files.Count ? string.Empty : Path.GetFileName(Files[_selected].Path);

        /// <summary>Gets what the description tells of the file chosen: where it is, when it was saved, its format and what it holds.</summary>
        public IReadOnlyList<StandardsFactViewModel> FileFacts => Facts();

        /// <summary>Gets or sets the plug-in chosen, whose description the Plug-ins tab shows.</summary>
        public StandardsPluginViewModel Plugin
        {
            get => _plugin;
            set
            {
                if (value != null && Set(ref _plugin, value))
                {
                    Raise(nameof(PluginFacts));
                }
            }
        }

        /// <summary>Gets what the description tells of the plug-in chosen: its purpose, version and publisher.</summary>
        public IReadOnlyList<StandardsFactViewModel> PluginFacts =>
            new[]
            {
                new StandardsFactViewModel("Purpose", _plugin.Purpose),
                new StandardsFactViewModel("Version", "OpenCAD2D " + Version),
                new StandardsFactViewModel("Publisher", "OpenCAD2D"),
            };

        /// <summary>Gets whether Check Standards can run: a file listed and a plug-in ticked.</summary>
        public bool CanCheck => Files.Count > 0 && Plugins.Any(p => p.IsOn);

        /// <summary>Gets what the last change said where it was refused; empty otherwise.</summary>
        public string Message => _request.Message ?? string.Empty;

        /// <summary>Gets or sets how the window asks for .dws files; null or none chosen adds none.</summary>
        public Func<IReadOnlyList<string>> PickFiles { get; set; }

        /// <summary>Gets or sets how the window shows CAD Standards Settings.</summary>
        public Action ShowSettings { get; set; }

        /// <summary>Raised when the dialog closes: true for OK or Check Standards.</summary>
        public event Action<bool> Closed;

        /// <summary>Add Standards File (F3).</summary>
        public ICommand AddCommand { get; }

        /// <summary>Remove Standards File (Del).</summary>
        public ICommand RemoveCommand { get; }

        /// <summary>Move Up.</summary>
        public ICommand UpCommand { get; }

        /// <summary>Move Down.</summary>
        public ICommand DownCommand { get; }

        /// <summary>Check Standards: OK, then CHECKSTANDARDS.</summary>
        public ICommand CheckCommand { get; }

        /// <summary>OK.</summary>
        public ICommand OkCommand { get; }

        /// <summary>Cancel.</summary>
        public ICommand CancelCommand { get; }

        /// <summary>Settings.</summary>
        public ICommand SettingsCommand { get; }

        /// <summary>Writes the plug-ins ticked into settings, on OK.</summary>
        /// <param name="settings">The settings.</param>
        /// <exception cref="ArgumentNullException">Thrown when the settings are null.</exception>
        public void SavePlugins(GlobalSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            settings.StandardsCheckDimensionStyles = Plugins[0].IsOn;
            settings.StandardsCheckLayers = Plugins[1].IsOn;
            settings.StandardsCheckLinetypes = Plugins[2].IsOn;
            settings.StandardsCheckMultileaderStyles = Plugins[3].IsOn;
            settings.StandardsCheckTextStyles = Plugins[4].IsOn;
        }

        private void Add()
        {
            IReadOnlyList<string> picked = PickFiles?.Invoke();

            if (picked == null || picked.Count == 0)
            {
                return;
            }

            int before = _request.Paths.Count;
            _request.Add(picked);
            Fill(_request.Paths.Count > before ? before : _selected);
        }

        private void Remove()
        {
            int at = _selected;
            _request.Remove(at);
            Fill(Math.Min(at, _request.Paths.Count - 1));
        }

        private void Move(int step) => Fill(_request.Move(_selected, step));

        private void Close(bool ok, bool check)
        {
            _request.Action = ok ? CadDialogAction.Ok : CadDialogAction.Cancel;
            _request.CheckNext = check;
            Closed?.Invoke(ok);
        }

        private void Fill(int selected)
        {
            Files.Clear();

            for (int i = 0; i < _request.Paths.Count; i++)
            {
                string path = _request.Paths[i];
                Files.Add(
                    new StandardsFileRowViewModel(
                        i + 1,
                        path,
                        CadDwsCheck.Resolve(_request.Document, path, false) != null
                    )
                );
            }

            _selected = -2;
            Selected = selected;
            Raise(nameof(Message));
            Raise(nameof(CanCheck));
            Commands();
        }

        private void Commands()
        {
            (RemoveCommand as DelegateCommand)?.RaiseCanExecuteChanged();
            (UpCommand as DelegateCommand)?.RaiseCanExecuteChanged();
            (DownCommand as DelegateCommand)?.RaiseCanExecuteChanged();
            (CheckCommand as DelegateCommand)?.RaiseCanExecuteChanged();
        }

        private IReadOnlyList<StandardsFactViewModel> Facts()
        {
            var facts = new List<StandardsFactViewModel>();

            if (_selected < 0 || _selected >= Files.Count)
            {
                return facts;
            }

            string path = Files[_selected].Path;
            string full = CadDwsCheck.Resolve(_request.Document, path, false);
            facts.Add(new StandardsFactViewModel("File", full ?? path));

            if (full == null)
            {
                facts.Add(new StandardsFactViewModel(string.Empty, "File not found"));
                return facts;
            }

            try
            {
                facts.Add(
                    new StandardsFactViewModel(
                        "Last saved",
                        File.GetLastWriteTime(full).ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture)
                    )
                );
                DxfDatabase database = CadDrawingFile.Open(full);
                facts.Add(new StandardsFactViewModel("Format", FormatName(database.Version)));
                facts.Add(
                    new StandardsFactViewModel(
                        "Holds",
                        Count(database.LayerTable.Count(), "layer")
                            + ", "
                            + Count(database.TextStyleTable.Count(s => !s.IsShapeFile), "text style")
                            + ", "
                            + Count(CadDimStyleEditor.Styles(database).Count, "dimension style")
                            + ", "
                            + Count(database.LinetypeTable.Count(), "linetype")
                    )
                );
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is FormatException
                    || exception is InvalidDataException
                )
            {
                facts.Add(new StandardsFactViewModel(string.Empty, "The file was not read: " + exception.Message));
            }

            return facts;
        }

        private static string Count(int count, string noun) =>
            count.ToString(CultureInfo.InvariantCulture) + " " + noun + (count == 1 ? string.Empty : "s");

        private static string FormatName(string version)
        {
            string year =
                version == "AC1032" ? "2018"
                : version == "AC1027" ? "2013"
                : version == "AC1024" ? "2010"
                : version == "AC1021" ? "2007"
                : version == "AC1018" ? "2004"
                : version == "AC1015" ? "2000"
                : null;
            return year == null ? "Drawing standards" : "AutoCAD " + year + " drawing standards";
        }
    }

    /// <summary>A row of the Replace with list.</summary>
    public sealed class StandardsReplacementRowViewModel
    {
        internal StandardsReplacementRowViewModel(CadDwsReplacement replacement, bool recommended)
        {
            Replacement = replacement;
            IsRecommended = recommended;
        }

        /// <summary>Gets the replacement.</summary>
        public CadDwsReplacement Replacement { get; }

        /// <summary>Gets whether it is the recommended fix, which the list ticks.</summary>
        public bool IsRecommended { get; }

        /// <summary>Gets the name.</summary>
        public string Name => Replacement.Name;

        /// <summary>Gets the standards file's name.</summary>
        public string File => Replacement.FileTitle;

        /// <summary>Gives the row in words, as a screen reader names it.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => Name + ", " + File + (IsRecommended ? ", recommended" : string.Empty);
    }

    /// <summary>
    /// CHECKSTANDARDS, the Check Standards dialog and its Check Complete: the problem shown, the replacements with the
    /// recommended one ticked and chosen, the preview of what a fix changes, Fix (F4), Next (F5) and Mark this problem as
    /// ignored; and the totals once every problem is passed. Driven with no window.
    /// </summary>
    public sealed class CheckStandardsViewModel : ObservableObject
    {
        private readonly CadCheckStandardsRequest _request;
        private StandardsReplacementRowViewModel _chosen;
        private bool _ignore;

        /// <summary>Makes the dialog over its request and starts the check, asked as the settings say.</summary>
        /// <param name="request">The request.</param>
        /// <param name="settings">The user's settings.</param>
        /// <exception cref="ArgumentNullException">Thrown when the request or the settings are null.</exception>
        public CheckStandardsViewModel(CadCheckStandardsRequest request, GlobalSettings settings)
        {
            _request = request ?? throw new ArgumentNullException(nameof(request));

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            Settings = settings;
            Replacements = new ObservableCollection<StandardsReplacementRowViewModel>();
            Preview = new ObservableCollection<CadDwsDifference>();
            FixCommand = new DelegateCommand(_ => Fix(), _ => CanFix);
            NextCommand = new DelegateCommand(_ => Next(), _ => !IsComplete);
            CloseCommand = new DelegateCommand(_ => Closed?.Invoke());
            AgainCommand = new DelegateCommand(_ => Start());
            SettingsCommand = new DelegateCommand(_ => ShowSettings?.Invoke());
            Start();
        }

        private GlobalSettings Settings { get; }

        /// <summary>Gets the request.</summary>
        public CadCheckStandardsRequest Request => _request;

        /// <summary>Gets whether every problem has been passed, which shows Check Complete.</summary>
        public bool IsComplete => _request.IsComplete;

        /// <summary>Gets the object of the problem, as <c>Layer 'Walls'</c>.</summary>
        public string ProblemTitle =>
            _request.Problem == null
                ? string.Empty
                : KindWords(_request.Problem.Kind) + " '" + _request.Problem.Name + "'";

        /// <summary>Gets what is wrong and where the check stands: <c>Name is non-standard. Problem 3 of 7.</c>.</summary>
        public string ProblemText
        {
            get
            {
                CadDwsProblem problem = _request.Problem;
                return problem == null
                    ? string.Empty
                    : (problem.IsNameProblem ? "Name is non-standard." : "Properties are non-standard.")
                        + (problem.IsIgnored ? " Ignored by: " + problem.IgnoredBy + "." : string.Empty)
                        + " Problem "
                        + (_request.Index + 1).ToString(CultureInfo.InvariantCulture)
                        + " of "
                        + _request.Count.ToString(CultureInfo.InvariantCulture)
                        + ".";
            }
        }

        /// <summary>Gets the heading of the replacements' second column: Layer, Linetype, Text style or Dimension style.</summary>
        public string KindHeading => _request.Problem == null ? string.Empty : KindWords(_request.Problem.Kind);

        /// <summary>Gets the replacements.</summary>
        public ObservableCollection<StandardsReplacementRowViewModel> Replacements { get; }

        /// <summary>Gets or sets the replacement chosen; the recommended one when a problem is shown, else none.</summary>
        public StandardsReplacementRowViewModel Chosen
        {
            get => _chosen;
            set
            {
                if (Set(ref _chosen, value))
                {
                    FillPreview();
                    Raise(nameof(CanFix));
                    (FixCommand as DelegateCommand)?.RaiseCanExecuteChanged();
                }
            }
        }

        /// <summary>Gets the properties as they are and as the chosen replacement has them.</summary>
        public ObservableCollection<CadDwsDifference> Preview { get; }

        /// <summary>Gets or sets Mark this problem as ignored.</summary>
        public bool Ignore
        {
            get => _ignore;
            set => Set(ref _ignore, value);
        }

        /// <summary>Gets whether Fix is on: a replacement is chosen.</summary>
        public bool CanFix => _chosen != null && !IsComplete;

        /// <summary>Gets what the last fix said where it was refused.</summary>
        public string Message => _request.Message ?? string.Empty;

        /// <summary>Gets the first line of Check Complete.</summary>
        public string CompleteTitle =>
            "The check of " + Path.GetFileName(_request.Document.FileName ?? "the drawing") + " is complete.";

        /// <summary>Gets the second line of Check Complete.</summary>
        public string CompleteDetail
        {
            get
            {
                int files = _request.Report?.Files.Count ?? 0;
                int plugins = _request.Options.Kinds?.Count ?? 4;
                return files.ToString(CultureInfo.InvariantCulture)
                    + (files == 1 ? " standards file, " : " standards files, ")
                    + plugins.ToString(CultureInfo.InvariantCulture)
                    + (plugins == 1 ? " plug-in." : " plug-ins.")
                    + " The changes are one step of Undo.";
            }
        }

        /// <summary>Gets the totals of Check Complete: found, fixed automatically, fixed by hand, ignored, left as they are, each with the names.</summary>
        public IReadOnlyList<StandardsTotalViewModel> Totals =>
            _request.Found == 0
                ? new[] { new StandardsTotalViewModel("Problems found", 0, Array.Empty<string>(), true) }
                : new[]
                {
                    new StandardsTotalViewModel("Problems found", _request.Found, Array.Empty<string>(), true),
                    new StandardsTotalViewModel(
                        "Fixed automatically",
                        _request.FixedAutomatically.Count,
                        _request.FixedAutomatically,
                        false
                    ),
                    new StandardsTotalViewModel(
                        "Fixed by hand",
                        _request.FixedByHand.Count,
                        _request.FixedByHand,
                        false
                    ),
                    new StandardsTotalViewModel(
                        "Ignored in this check",
                        _request.IgnoredInCheck.Count,
                        _request.IgnoredInCheck,
                        false
                    ),
                    new StandardsTotalViewModel("Left as they are", _request.Left.Count, _request.Left, false),
                };

        /// <summary>Fix (F4).</summary>
        public ICommand FixCommand { get; }

        /// <summary>Next (F5).</summary>
        public ICommand NextCommand { get; }

        /// <summary>Close.</summary>
        public ICommand CloseCommand { get; }

        /// <summary>Check Again.</summary>
        public ICommand AgainCommand { get; }

        /// <summary>Settings.</summary>
        public ICommand SettingsCommand { get; }

        /// <summary>Gets or sets how the window shows CAD Standards Settings.</summary>
        public Action ShowSettings { get; set; }

        /// <summary>Raised when the dialog closes.</summary>
        public event Action Closed;

        /// <summary>Raised when the check moves on: to the next problem, to Check Complete or back.</summary>
        public event Action Moved;

        /// <summary>Starts the check anew, asked as the settings say now.</summary>
        public void Start()
        {
            var kinds = new List<CadDwsKind>();

            if (Settings.StandardsCheckDimensionStyles)
            {
                kinds.Add(CadDwsKind.DimensionStyle);
            }

            if (Settings.StandardsCheckLayers)
            {
                kinds.Add(CadDwsKind.Layer);
            }

            if (Settings.StandardsCheckLinetypes)
            {
                kinds.Add(CadDwsKind.Linetype);
            }

            if (Settings.StandardsCheckMultileaderStyles)
            {
                kinds.Add(CadDwsKind.MultileaderStyle);
            }

            if (Settings.StandardsCheckTextStyles)
            {
                kinds.Add(CadDwsKind.TextStyle);
            }

            _request.Options.Kinds = kinds;
            _request.Options.ShowIgnored = Settings.StandardsShowIgnored;
            _request.FixAutomatically = Settings.StandardsAutoFix;
            _request.PreferredFile =
                Settings.StandardsPreferredFile.Length == 0 ? null : Settings.StandardsPreferredFile;
            _request.Start();
            Show();
        }

        /// <summary>Goes to the first problem of a kind and name, as the alert's Fix does.</summary>
        /// <param name="kind">The kind.</param>
        /// <param name="name">The name.</param>
        public void GoTo(CadDwsKind kind, string name)
        {
            while (
                !IsComplete
                && (
                    _request.Problem.Kind != kind
                    || !string.Equals(_request.Problem.Name, name, StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                _request.Next(_request.Problem.IsIgnored);
            }

            if (IsComplete)
            {
                _request.Start();
            }

            Show();
        }

        private void Fix()
        {
            if (_chosen == null)
            {
                return;
            }

            if (_request.Fix(_chosen.Replacement))
            {
                Show();
            }
            else
            {
                Raise(nameof(Message));
            }
        }

        private void Next()
        {
            _request.Next(_ignore);
            Show();
        }

        private void Show()
        {
            CadDwsProblem problem = _request.Problem;
            Replacements.Clear();
            _chosen = null;

            if (problem != null)
            {
                for (int i = 0; i < problem.Replacements.Count; i++)
                {
                    Replacements.Add(
                        new StandardsReplacementRowViewModel(problem.Replacements[i], i == problem.RecommendedIndex)
                    );
                }

                _chosen = problem.RecommendedIndex < 0 ? null : Replacements[problem.RecommendedIndex];
            }

            _ignore = problem?.IsIgnored ?? false;
            FillPreview();

            foreach (
                string name in new[]
                {
                    nameof(Chosen),
                    nameof(Ignore),
                    nameof(IsComplete),
                    nameof(ProblemTitle),
                    nameof(ProblemText),
                    nameof(KindHeading),
                    nameof(CanFix),
                    nameof(Message),
                    nameof(CompleteDetail),
                    nameof(Totals),
                }
            )
            {
                Raise(name);
            }

            (FixCommand as DelegateCommand)?.RaiseCanExecuteChanged();
            (NextCommand as DelegateCommand)?.RaiseCanExecuteChanged();
            Moved?.Invoke();
        }

        private void FillPreview()
        {
            Preview.Clear();
            CadDwsProblem problem = _request.Problem;

            if (problem == null || _chosen == null)
            {
                return;
            }

            foreach (CadDwsDifference difference in problem.Differences(_chosen.Replacement))
            {
                Preview.Add(difference);
            }
        }

        private static string KindWords(CadDwsKind kind)
        {
            switch (kind)
            {
                case CadDwsKind.Layer:
                    return "Layer";
                case CadDwsKind.Linetype:
                    return "Linetype";
                case CadDwsKind.TextStyle:
                    return "Text style";
                case CadDwsKind.MultileaderStyle:
                    return "Multileader style";
                default:
                    return "Dimension style";
            }
        }
    }

    /// <summary>A row of Check Complete's table.</summary>
    public sealed class StandardsTotalViewModel
    {
        internal StandardsTotalViewModel(string label, int count, IReadOnlyList<string> names, bool bold)
        {
            Label = label;
            Count = count;
            Names = string.Join(", ", names);
            IsBold = bold;
        }

        /// <summary>Gets the label.</summary>
        public string Label { get; }

        /// <summary>Gets the number.</summary>
        public int Count { get; }

        /// <summary>Gets the names, cut with "…" where they do not fit.</summary>
        public string Names { get; }

        /// <summary>Gets whether the row is the one in bold, Problems found.</summary>
        public bool IsBold { get; }

        /// <summary>Gives the row in words, as a screen reader names it.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => Label + " " + Count.ToString(CultureInfo.InvariantCulture) + " " + Names;
    }

    /// <summary>
    /// CAD Standards Settings: the notification, whether what has a standard's name is fixed unasked, whether ignored problems
    /// show, and the preferred standards file. OK writes them into the settings.
    /// </summary>
    public sealed class StandardsSettingsViewModel : ObservableObject
    {
        private int _notification;

        /// <summary>Makes the dialog from the settings, the files those the drawing has.</summary>
        /// <param name="settings">The user's settings.</param>
        /// <param name="files">The drawing's standards files.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        public StandardsSettingsViewModel(GlobalSettings settings, IReadOnlyList<string> files)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (files == null)
            {
                throw new ArgumentNullException(nameof(files));
            }

            _notification = settings.StandardsNotification;
            AutoFix = settings.StandardsAutoFix;
            ShowIgnored = settings.StandardsShowIgnored;
            Files = new[] { "None" }.Concat(files.Select(Path.GetFileName)).ToList();
            string preferred = Path.GetFileName(settings.StandardsPreferredFile);

            if (preferred.Length > 0 && !Files.Contains(preferred, StringComparer.OrdinalIgnoreCase))
            {
                Files = Files.Concat(new[] { preferred }).ToList();
            }

            Preferred = preferred.Length == 0 ? "None" : Files.First(f => Same(f, preferred));
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>Gets or sets Disable standards notifications.</summary>
        public bool IsDisabled
        {
            get => _notification == 0;
            set => Choose(0, value);
        }

        /// <summary>Gets or sets Display alert upon standards violation.</summary>
        public bool IsAlert
        {
            get => _notification == 1;
            set => Choose(1, value);
        }

        /// <summary>Gets or sets Display standards status bar icon.</summary>
        public bool IsIcon
        {
            get => _notification == 2;
            set => Choose(2, value);
        }

        /// <summary>Gets or sets Automatically fix non-standard properties.</summary>
        public bool AutoFix { get; set; }

        /// <summary>Gets or sets Show ignored problems.</summary>
        public bool ShowIgnored { get; set; }

        /// <summary>Gets None and the names of the standards files.</summary>
        public IReadOnlyList<string> Files { get; }

        /// <summary>Gets or sets the preferred standards file, or None.</summary>
        public string Preferred { get; set; }

        /// <summary>Writes the choices into settings.</summary>
        /// <param name="settings">The settings.</param>
        /// <exception cref="ArgumentNullException">Thrown when the settings are null.</exception>
        public void Save(GlobalSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            settings.StandardsNotification = _notification;
            settings.StandardsAutoFix = AutoFix;
            settings.StandardsShowIgnored = ShowIgnored;
            settings.StandardsPreferredFile = Preferred == "None" ? string.Empty : Preferred;
        }

        private void Choose(int value, bool on)
        {
            if (on && _notification != value)
            {
                _notification = value;
                Raise(nameof(IsDisabled));
                Raise(nameof(IsAlert));
                Raise(nameof(IsIcon));
            }
        }
    }

    /// <summary>The alert of a standards violation: what was made, Fix…, Don't Fix and Do not show this alert again.</summary>
    public sealed class StandardsAlertViewModel : ObservableObject
    {
        /// <summary>Makes the alert of violations, the first named.</summary>
        /// <param name="problems">The new violations.</param>
        /// <exception cref="ArgumentException">Thrown when there are none.</exception>
        public StandardsAlertViewModel(IReadOnlyList<CadDwsProblem> problems)
        {
            if (problems == null || problems.Count == 0)
            {
                throw new ArgumentException("An alert needs a violation.", nameof(problems));
            }

            Problem = problems[0];
            string what = Words(Problem);
            Headline = Problem.IsNameProblem
                ? what + " is not in the standards files of this drawing."
                : what + " is not as the standards files of this drawing have it.";
            Detail =
                problems.Count == 1
                    ? "Fix opens Check Standards at this problem. The object stays as it is until then."
                    : "Fix opens Check Standards at this problem; "
                        + problems.Count.ToString(CultureInfo.InvariantCulture)
                        + " objects are not standards compliant.";
        }

        /// <summary>Gets the problem Fix opens at.</summary>
        public CadDwsProblem Problem { get; }

        /// <summary>Gets the bold line.</summary>
        public string Headline { get; }

        /// <summary>Gets the second line.</summary>
        public string Detail { get; }

        /// <summary>Gets or sets Do not show this alert again, which sets STANDARDSVIOLATION to 0.</summary>
        public bool DontShowAgain { get; set; }

        internal static string Words(CadDwsProblem problem)
        {
            string kind =
                problem.Kind == CadDwsKind.Layer ? "Layer"
                : problem.Kind == CadDwsKind.Linetype ? "Linetype"
                : problem.Kind == CadDwsKind.TextStyle ? "Text style"
                : problem.Kind == CadDwsKind.MultileaderStyle ? "Multileader style"
                : "Dimension style";
            return kind + " " + problem.Name;
        }
    }

    /// <summary>The balloon above the status bar: a standards violation, or standards files that are not found.</summary>
    public sealed class StandardsNoticeViewModel
    {
        internal StandardsNoticeViewModel(string title, string detail, string action, ICommand run, ICommand close)
        {
            Title = title;
            Detail = detail;
            ActionText = action;
            RunCommand = run;
            CloseCommand = close;
        }

        /// <summary>Gets the bold line: Standards Violation, or Missing Standards File.</summary>
        public string Title { get; }

        /// <summary>Gets the words under it.</summary>
        public string Detail { get; }

        /// <summary>Gets the link's words: Run Check Standards…, or Run Configure Standards…</summary>
        public string ActionText { get; }

        /// <summary>Gets the command of the link.</summary>
        public ICommand RunCommand { get; }

        /// <summary>Gets the command of the x.</summary>
        public ICommand CloseCommand { get; }
    }
}
