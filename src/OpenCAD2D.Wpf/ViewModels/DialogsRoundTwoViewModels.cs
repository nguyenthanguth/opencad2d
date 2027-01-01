using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// AutoCAD 2021's Rename dialog: the Named Objects list, the Items of the kind picked, Old Name, and Rename To with the
    /// name typed. Rename To renames the item in the list at once; OK hands every rename to RENAME, which makes them as one
    /// step of undo. A name refused is said in <see cref="Message"/> and nothing is listed.
    /// </summary>
    public sealed class RenameViewModel : ObservableObject
    {
        private const string BadCharacters = "<>/\\\":;?*|,=`";
        private readonly CadRenameRequest _request;
        private readonly Dictionary<string, ObservableCollection<string>> _items =
            new Dictionary<string, ObservableCollection<string>>();
        private string _kind;
        private string _item;
        private string _newName = string.Empty;
        private string _oldName;
        private string _message = string.Empty;

        /// <summary>Makes the dialog over RENAME's request.</summary>
        /// <param name="request">The request.</param>
        public RenameViewModel(CadRenameRequest request)
        {
            _request = request ?? throw new ArgumentNullException(nameof(request));

            foreach (string kind in request.Kinds)
            {
                _items[kind] = new ObservableCollection<string>(request.NamesOf(kind));
            }

            _kind = request.Kinds.FirstOrDefault();
        }

        /// <summary>Gets the kinds of named objects.</summary>
        public IReadOnlyList<string> Kinds => _request.Kinds;

        /// <summary>Gets or sets the kind picked in Named Objects; its items are listed.</summary>
        public string Kind
        {
            get => _kind;
            set
            {
                if (Set(ref _kind, value))
                {
                    Item = null;
                    Raise(nameof(Items));
                }
            }
        }

        /// <summary>Gets the names of the kind picked, with the renames made in the dialog.</summary>
        public IReadOnlyList<string> Items =>
            _kind != null && _items.TryGetValue(_kind, out ObservableCollection<string> items)
                ? items
                : (IReadOnlyList<string>)Array.Empty<string>();

        /// <summary>Gets or sets the item picked; its name is the Old Name, and Rename To starts from it.</summary>
        public string Item
        {
            get => _item;
            set
            {
                if (Set(ref _item, value))
                {
                    _oldName = null;
                    Raise(nameof(OldName));
                    NewName = value ?? string.Empty;
                    Message = string.Empty;
                }
            }
        }

        /// <summary>
        /// Gets or sets the Old Name: the name of the item picked, or a name typed, which may hold the wildcards * and ? to
        /// rename every item it matches, as AutoCAD's Rename takes them.
        /// </summary>
        public string OldName
        {
            get => _oldName ?? _item ?? string.Empty;
            set
            {
                _oldName = value ?? string.Empty;
                Raise(nameof(OldName));
            }
        }

        /// <summary>Gets or sets the name typed beside Rename To.</summary>
        public string NewName
        {
            get => _newName;
            set => Set(ref _newName, value ?? string.Empty);
        }

        /// <summary>Gets the line saying why the last Rename To was refused; empty where it was not.</summary>
        public string Message
        {
            get => _message;
            private set => Set(ref _message, value);
        }

        /// <summary>Gets the renames made so far, in order.</summary>
        public IReadOnlyList<CadRename> Renames => _request.Renames.ToList();

        /// <summary>
        /// Rename To: the item picked takes the name typed in the list, the rename kept for OK; refused for no item, an empty
        /// name, one with any of &lt; &gt; / \ " : ; ? * | , = ` in it, or the name of another item of the kind. An Old Name
        /// with * or ? renames every item it matches: the letters each wildcard matched take the place of the wildcards of
        /// the new name in turn, so that Old Name S-* and Rename To A-* rename S-BEAM to A-BEAM, and *A* to *B* renames WALLS
        /// to WBLLS; refused, nothing renamed, where it matches nothing or any new name would be refused.
        /// </summary>
        /// <returns>Whether it was renamed.</returns>
        public bool RenameTo()
        {
            string wanted = _newName.Trim();

            if (_kind != null && OldName.IndexOfAny(new[] { '*', '?' }) >= 0)
            {
                return RenameMatching(OldName.Trim(), wanted);
            }

            if (_oldName != null && _kind != null)
            {
                string trimmedOld = _oldName.Trim();
                string typed = _items[_kind]
                    .FirstOrDefault(n => string.Equals(n, trimmedOld, StringComparison.OrdinalIgnoreCase));

                if (typed == null)
                {
                    Message =
                        trimmedOld.Length == 0
                            ? CadTexts.Get("ui.dialogs-round-two.pick-an-item-to-rename")
                            : CadTexts.Format("ui.dialogs-round-two.cannot-find", trimmedOld);
                    return false;
                }

                _item = typed;
            }

            if (_item == null)
            {
                Message = CadTexts.Get("ui.dialogs-round-two.pick-an-item-to-rename");
                return false;
            }

            if (IsInvalidName(_kind, wanted))
            {
                Message = CadTexts.Get("ui.dialogs-round-two.invalid-name");
                return false;
            }

            string reserved = ReservedExistingName(_kind, wanted);

            if (reserved != null)
            {
                Message = CadTexts.Format("ui.dialogs-round-two.already-exists", reserved);
                return false;
            }

            ObservableCollection<string> items = _items[_kind];

            if (string.Equals(wanted, _item, StringComparison.Ordinal))
            {
                Message = string.Empty;
                return false;
            }

            string other = items.FirstOrDefault(n =>
                string.Equals(n, wanted, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(n, _item, StringComparison.OrdinalIgnoreCase)
            );

            if (other != null)
            {
                Message = CadTexts.Format("ui.dialogs-round-two.already-exists", other);
                return false;
            }

            _request.Renames.Add(new CadRename(_kind, _item, wanted));
            Place(items, _item, wanted);
            _item = wanted;
            _oldName = null;
            Raise(nameof(Item));
            Raise(nameof(OldName));
            Raise(nameof(Renames));
            Message = string.Empty;
            return true;
        }

        /// <summary>Rename To with a wildcard Old Name: every item it matches renamed, or none.</summary>
        private bool RenameMatching(string pattern, string wanted)
        {
            ObservableCollection<string> items = _items[_kind];
            var match = new Regex(
                "^"
                    + string.Concat(
                        pattern.Select(ch =>
                            ch == '*' ? "(.*?)"
                            : ch == '?' ? "(.)"
                            : Regex.Escape(ch.ToString())
                        )
                    )
                    + "$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline
            );
            var renames = new List<KeyValuePair<string, string>>();

            foreach (string item in items)
            {
                Match found = match.Match(item);

                if (!found.Success)
                {
                    continue;
                }

                var name = new StringBuilder();
                int group = 1;

                foreach (char ch in wanted)
                {
                    if (ch == '*' || ch == '?')
                    {
                        name.Append(group < found.Groups.Count ? found.Groups[group].Value : string.Empty);
                        group++;
                    }
                    else
                    {
                        name.Append(ch);
                    }
                }

                renames.Add(new KeyValuePair<string, string>(item, name.ToString().Trim()));
            }

            if (renames.Count == 0)
            {
                Message = CadTexts.Format("ui.dialogs-round-two.no-item-matches", pattern);
                return false;
            }

            if (wanted.Length == 0 || renames.Any(r => IsInvalidName(_kind, r.Value)))
            {
                Message = CadTexts.Get("ui.dialogs-round-two.invalid-name");
                return false;
            }

            var renamed = new HashSet<string>(renames.Select(r => r.Key), StringComparer.OrdinalIgnoreCase);
            var taken = new HashSet<string>(items.Where(n => !renamed.Contains(n)), StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, string> rename in renames)
            {
                string reserved = ReservedExistingName(_kind, rename.Value);

                if (reserved != null)
                {
                    Message = CadTexts.Format("ui.dialogs-round-two.already-exists", reserved);
                    return false;
                }

                if (!taken.Add(rename.Value))
                {
                    Message = CadTexts.Format(
                        "ui.dialogs-round-two.already-exists",
                        (
                            items.FirstOrDefault(n =>
                                string.Equals(n, rename.Value, StringComparison.OrdinalIgnoreCase)
                            ) ?? rename.Value
                        )
                    );
                    return false;
                }
            }

            List<KeyValuePair<string, string>> changed = renames
                .Where(r => !string.Equals(r.Key, r.Value, StringComparison.Ordinal))
                .ToList();

            foreach (KeyValuePair<string, string> rename in OrderChainedRenames(changed, items))
            {
                _request.Renames.Add(new CadRename(_kind, rename.Key, rename.Value));
                Place(items, rename.Key, rename.Value);
            }

            _item = null;
            Raise(nameof(Item));
            Raise(nameof(Renames));
            Message = string.Empty;
            return true;
        }

        private static bool IsInvalidName(string kind, string name) =>
            name.Length == 0
            || name.IndexOfAny(BadCharacters.ToCharArray()) >= 0
            || (
                kind == "Linetypes"
                && (
                    string.Equals(name, "ByLayer", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, "ByBlock", StringComparison.OrdinalIgnoreCase)
                )
            );

        private static string ReservedExistingName(string kind, string name)
        {
            if (kind == "Layers" && string.Equals(name, "0", StringComparison.OrdinalIgnoreCase))
            {
                return "0";
            }

            if (kind == "Linetypes" && string.Equals(name, "Continuous", StringComparison.OrdinalIgnoreCase))
            {
                return "Continuous";
            }

            if (
                (kind == "Multileader styles" || kind == "Table styles")
                && string.Equals(name, "Standard", StringComparison.OrdinalIgnoreCase)
            )
            {
                return "Standard";
            }

            return null;
        }

        /// <summary>
        /// Orders wildcard renames so that chained targets (e.g. A -&gt; AA, AA -&gt; AAA) run in safe sequential order
        /// (AA -&gt; AAA before A -&gt; AA), breaking any cycle through a fresh temporary name.
        /// </summary>
        private static List<KeyValuePair<string, string>> OrderChainedRenames(
            List<KeyValuePair<string, string>> changed,
            IEnumerable<string> existing
        )
        {
            var ordered = new List<KeyValuePair<string, string>>(changed.Count);
            var pending = new List<KeyValuePair<string, string>>(changed);
            var occupied = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
            int tempIndex = 0;

            while (pending.Count > 0)
            {
                int ready = -1;

                for (int i = 0; i < pending.Count; i++)
                {
                    KeyValuePair<string, string> pair = pending[i];
                    bool sameIgnoringCase = string.Equals(pair.Key, pair.Value, StringComparison.OrdinalIgnoreCase);

                    if (sameIgnoringCase || !occupied.Contains(pair.Value))
                    {
                        ready = i;
                        break;
                    }
                }

                if (ready >= 0)
                {
                    KeyValuePair<string, string> step = pending[ready];
                    pending.RemoveAt(ready);
                    ordered.Add(step);
                    occupied.Remove(step.Key);
                    occupied.Add(step.Value);
                    continue;
                }

                KeyValuePair<string, string> first = pending[0];
                string temp;

                do
                {
                    temp = "__RENAME_TMP_" + (++tempIndex).ToString(CultureInfo.InvariantCulture);
                } while (
                    occupied.Contains(temp)
                    || pending.Any(p => string.Equals(p.Value, temp, StringComparison.OrdinalIgnoreCase))
                );

                ordered.Add(new KeyValuePair<string, string>(first.Key, temp));
                occupied.Remove(first.Key);
                occupied.Add(temp);
                pending[0] = new KeyValuePair<string, string>(temp, first.Value);
            }

            return ordered;
        }

        /// <summary>Moves an item of the list to its new name's place, the list kept in the order of its letters.</summary>
        private static void Place(ObservableCollection<string> items, string old, string wanted)
        {
            int at = items.IndexOf(old);
            items.RemoveAt(at);
            int to = 0;

            while (
                to < items.Count
                && (
                    string.Compare(items[to], wanted, StringComparison.OrdinalIgnoreCase) < 0
                    || (
                        string.Compare(items[to], wanted, StringComparison.OrdinalIgnoreCase) == 0
                        && string.CompareOrdinal(items[to], wanted) < 0
                    )
                )
            )
            {
                to++;
            }

            items.Insert(to, wanted);
        }

        /// <summary>OK: the renames are made once the dialog closes.</summary>
        public void Accept() => _request.IsAccepted = true;
    }

    /// <summary>A line of the Lineweights list: the lineweight, the words it is listed by and the pixels its sample is drawn.</summary>
    public sealed class LineweightItem
    {
        internal LineweightItem(DxfLineWeight weight, string text, double pixels)
        {
            Weight = weight;
            Text = text;
            Pixels = pixels;
        }

        /// <summary>Gets the lineweight.</summary>
        public DxfLineWeight Weight { get; }

        /// <summary>Gets the words it is listed by: ByLayer, ByBlock, Default, "0.25 mm" or "0.010"".</summary>
        public string Text { get; }

        /// <summary>Gets how thick its sample is drawn, in pixels; nought for ByLayer, ByBlock and Default, which have none.</summary>
        public double Pixels { get; }
    }

    /// <summary>
    /// AutoCAD 2021's Lineweight Settings dialog: the Lineweights list, whose line picked is the lineweight of new objects
    /// (CELWEIGHT); Units for Listing (LWUNITS), Display Lineweight (LWDISPLAY), Default (LWDEFAULT) and Adjust Display
    /// Scale, and the Current Lineweight line.
    /// </summary>
    public sealed class LineweightSettingsViewModel : ObservableObject
    {
        private DxfLineWeight _current;
        private bool _inches;
        private bool _display;
        private int _default;
        private double _scale;
        private IReadOnlyList<LineweightItem> _items;

        /// <summary>Makes the dialog over the settings it shows.</summary>
        /// <param name="current">The lineweight of new objects, CELWEIGHT.</param>
        /// <param name="display">Whether lineweights are drawn, LWDISPLAY.</param>
        /// <param name="inches">Whether they are listed in inches, LWUNITS 0.</param>
        /// <param name="defaultWeight">The Default lineweight in hundredths of a millimetre, LWDEFAULT.</param>
        /// <param name="scale">The display scale, 0.5 to 2.</param>
        public LineweightSettingsViewModel(
            DxfLineWeight current,
            bool display,
            bool inches,
            int defaultWeight,
            double scale
        )
        {
            _current = current;
            _display = display;
            _inches = inches;
            _default = GlobalSettings.Lineweights.Contains(defaultWeight) ? defaultWeight : 25;
            _scale = Math.Max(0.5, Math.Min(2.0, scale));
            _items = MakeItems();
        }

        /// <summary>
        /// Gets whether the dialog only picks a width, as a tool's Lineweight dialog does: the list alone, with none of the
        /// window's settings.
        /// </summary>
        public bool PicksOnly { get; private set; }

        /// <summary>Gets the words of the title bar.</summary>
        public string Title =>
            PicksOnly
                ? CadTexts.Get("ui.dialogs-round-two.title.lineweight")
                : CadTexts.Get("ui.dialogs-round-two.title.lineweight-settings");

        /// <summary>Makes the dialog only pick a width, ByLayer and ByBlock listed or not.</summary>
        internal void PickOnly(bool offersByLayerAndByBlock)
        {
            PicksOnly = true;

            if (!offersByLayerAndByBlock)
            {
                _items = _items
                    .Where(i => i.Weight != DxfLineWeight.ByLayer && i.Weight != DxfLineWeight.ByBlock)
                    .ToList();
            }
        }

        /// <summary>Gets the Lineweights list: ByLayer, ByBlock, Default, then AutoCAD's 24 widths.</summary>
        public IReadOnlyList<LineweightItem> Items => _items;

        /// <summary>Gets or sets the line picked, the lineweight of new objects.</summary>
        public LineweightItem Selected
        {
            get => _items.FirstOrDefault(i => i.Weight == _current);
            set
            {
                if (value != null && value.Weight != _current)
                {
                    _current = value.Weight;
                    Raise(nameof(Selected));
                    Raise(nameof(CurrentText));
                }
            }
        }

        /// <summary>Gets the lineweight of new objects picked.</summary>
        public DxfLineWeight Current => _current;

        /// <summary>Gets or sets whether the widths are listed in inches; false lists them in millimetres.</summary>
        public bool IsInches
        {
            get => _inches;
            set
            {
                if (Set(ref _inches, value))
                {
                    Raise(nameof(IsMillimetres));
                    _items = MakeItems();
                    Raise(nameof(Items));
                    Raise(nameof(Selected));
                    Raise(nameof(DefaultItems));
                    Raise(nameof(DefaultText));
                    Raise(nameof(CurrentText));
                }
            }
        }

        /// <summary>Gets or sets whether the widths are listed in millimetres, the other choice of Units for Listing.</summary>
        public bool IsMillimetres
        {
            get => !_inches;
            set => IsInches = !value;
        }

        /// <summary>Gets or sets Display Lineweight.</summary>
        public bool DisplayLineweight
        {
            get => _display;
            set => Set(ref _display, value);
        }

        /// <summary>Gets the widths Default offers, in the units listed.</summary>
        public IReadOnlyList<string> DefaultItems => GlobalSettings.Lineweights.Select(Width).ToList();

        /// <summary>Gets or sets the Default width as listed.</summary>
        public string DefaultText
        {
            get => Width(_default);
            set
            {
                int found = GlobalSettings.Lineweights.FirstOrDefault(w => Width(w) == value);

                if (value != null && Width(found) == value && found != _default)
                {
                    _default = found;
                    Raise(nameof(DefaultText));
                    _items = MakeItems();
                    Raise(nameof(Items));
                    Raise(nameof(Selected));
                }
            }
        }

        /// <summary>Gets the Default width, in hundredths of a millimetre.</summary>
        public int DefaultWeight => _default;

        /// <summary>Gets or sets where the Adjust Display Scale slider stands, 0 (Min) to 10 (Max), 5 in the middle a scale of 1.</summary>
        public double ScalePosition
        {
            get => Math.Round(5.0 + 5.0 * Math.Log(_scale, 2.0), 6);
            set
            {
                double scale = Math.Pow(2.0, (Math.Max(0.0, Math.Min(10.0, value)) - 5.0) / 5.0);

                if (Set(ref _scale, Math.Round(scale, 6), nameof(Scale)))
                {
                    Raise(nameof(ScalePosition));
                    _items = MakeItems();
                    Raise(nameof(Items));
                    Raise(nameof(Selected));
                }
            }
        }

        /// <summary>Gets the display scale, 0.5 to 2.</summary>
        public double Scale => _scale;

        /// <summary>Gets the Current Lineweight line.</summary>
        public string CurrentText => CadTexts.Format("ui.dialogs-round-two.current-lineweight", Named(_current));

        private IReadOnlyList<LineweightItem> MakeItems()
        {
            var items = new List<LineweightItem>
            {
                new LineweightItem(DxfLineWeight.ByLayer, "ByLayer", 0.0),
                new LineweightItem(DxfLineWeight.ByBlock, "ByBlock", 0.0),
                new LineweightItem(
                    DxfLineWeight.ByLineWeightDefault,
                    CadTexts.Get("ui.dialogs-round-two.default"),
                    0.0
                ),
            };

            foreach (int width in GlobalSettings.Lineweights)
            {
                items.Add(
                    new LineweightItem(
                        (DxfLineWeight)width,
                        Width(width),
                        Math.Max(1.0, width / 100.0 * 96.0 / 25.4 * _scale)
                    )
                );
            }

            return items;
        }

        private string Named(DxfLineWeight weight)
        {
            switch (weight)
            {
                case DxfLineWeight.ByLayer:
                    return "ByLayer";
                case DxfLineWeight.ByBlock:
                    return "ByBlock";
                case DxfLineWeight.ByLineWeightDefault:
                    return CadTexts.Get("ui.dialogs-round-two.default");
                default:
                    return (int)weight >= 0 ? Width((int)weight) : "ByLayer";
            }
        }

        /// <summary>A width as listed: "0.25 mm", or in inches as AutoCAD lists them, "0.010"".</summary>
        private string Width(int hundredths) =>
            _inches
                ? (hundredths / 2540.0).ToString("0.000", CultureInfo.InvariantCulture) + "\""
                : (hundredths / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + " mm";
    }

    /// <summary>
    /// AutoCAD 2021's Check Spelling dialog over SPELL's <see cref="CadSpellCheck"/>: Where to check with its Select objects
    /// button, Start, Not in dictionary, Suggestions with the replacement typed, Ignore, Ignore All, Change, Change All, Add to
    /// Dictionary, the main and custom dictionaries, and Close.
    /// </summary>
    public sealed class CheckSpellingViewModel : ObservableObject
    {
        private string _replacement = string.Empty;
        private string _suggestion;
        private string _dictionaryFile = string.Empty;
        private string _message = string.Empty;

        /// <summary>Makes the dialog over SPELL's check.</summary>
        /// <param name="check">The check.</param>
        public CheckSpellingViewModel(CadSpellCheck check)
        {
            Check = check ?? throw new ArgumentNullException(nameof(check));
            _dictionaryFile = check.CustomDictionary ?? string.Empty;
        }

        /// <summary>Gets the check.</summary>
        public CadSpellCheck Check { get; }

        /// <summary>Gets the places Where to check offers.</summary>
        public IReadOnlyList<string> Places => CadSpellCheck.Places;

        /// <summary>Gets or sets where to check.</summary>
        public string Where
        {
            get => Check.Where;
            set
            {
                Check.Where = value;
                Raise(nameof(Where));
                Raise(nameof(CanSelectObjects));
            }
        }

        /// <summary>Gets whether the Select objects button is on: where to check is the objects selected.</summary>
        public bool CanSelectObjects => Check.Where == CadSpellCheck.SelectedObjects;

        /// <summary>Gets the main dictionary, the one the app holds.</summary>
        public IReadOnlyList<string> MainDictionaries { get; } =
            new[] { CadTexts.Get("ui.dialogs-round-two.english-built-in") };

        /// <summary>Gets the word not in the dictionary.</summary>
        public string Word => Check.Word;

        /// <summary>Gets the text it is in.</summary>
        public string Context => Check.Context;

        /// <summary>Gets the words nearest it.</summary>
        public IReadOnlyList<string> Suggestions => Check.Suggestions;

        /// <summary>Gets or sets the suggestion picked; it becomes the replacement.</summary>
        public string Suggestion
        {
            get => _suggestion;
            set
            {
                if (Set(ref _suggestion, value) && value != null)
                {
                    Replacement = value;
                }
            }
        }

        /// <summary>Gets or sets the replacement typed above the suggestions.</summary>
        public string Replacement
        {
            get => _replacement;
            set => Set(ref _replacement, value ?? string.Empty);
        }

        /// <summary>Gets whether a word waits, so that the answer buttons are on.</summary>
        public bool IsChecking => Check.IsChecking;

        /// <summary>Gets the line under the buttons: the check's status, or a dictionary refused.</summary>
        public string Status => _message.Length > 0 ? _message : Check.Status;

        /// <summary>Gets or sets the custom dictionary file typed.</summary>
        public string DictionaryFile
        {
            get => _dictionaryFile;
            set => Set(ref _dictionaryFile, value ?? string.Empty);
        }

        /// <summary>Reads the custom dictionary file typed; none for an empty name.</summary>
        /// <returns>Whether it was read.</returns>
        public bool LoadDictionary()
        {
            string path = _dictionaryFile.Trim().Trim('"');

            if (path.Length == 0 || string.Equals(path, Check.CustomDictionary, StringComparison.OrdinalIgnoreCase))
            {
                return path.Length > 0;
            }

            _message = Check.LoadDictionary(path) ?? string.Empty;
            Raise(nameof(Status));
            return _message.Length == 0;
        }

        /// <summary>Start: the check from the first text where to check says.</summary>
        public void Start()
        {
            _message = string.Empty;
            LoadDictionary();
            Check.Start();
            Refresh();
        }

        /// <summary>Ignore.</summary>
        public void Ignore()
        {
            Check.Ignore();
            Refresh();
        }

        /// <summary>Ignore All.</summary>
        public void IgnoreAll()
        {
            Check.IgnoreAll();
            Refresh();
        }

        /// <summary>Change: the word changed to the replacement, or the first suggestion where none is typed.</summary>
        public void Change()
        {
            Check.Change(_replacement);
            Refresh();
        }

        /// <summary>Change All.</summary>
        public void ChangeAll()
        {
            Check.ChangeAll(_replacement);
            Refresh();
        }

        /// <summary>Add to Dictionary.</summary>
        public void AddToDictionary()
        {
            Check.AddToDictionary();
            Refresh();
        }

        /// <summary>Gets whether Undo is on: an answer since Start can be taken back.</summary>
        public bool CanUndo => Check.CanUndo;

        /// <summary>Undo: the last answer taken back, its word asked again.</summary>
        public void Undo()
        {
            Check.Undo();
            Refresh();
        }

        /// <summary>
        /// Gets or sets how the window shows Check Spelling Settings over a copy of the settings: true when OK was pressed, the
        /// copy then taken.
        /// </summary>
        public Func<CheckSpellingSettingsViewModel, bool> AskSettings { get; set; }

        /// <summary>Settings...: Check Spelling Settings; its settings count from the next Start.</summary>
        public void OpenSettings()
        {
            var settings = new CheckSpellingSettingsViewModel(Check.Settings);

            if (AskSettings != null && AskSettings(settings))
            {
                Check.Settings = settings.Settings;
            }
        }

        /// <summary>Select objects: the dialog closes to have them picked, and comes back checking them.</summary>
        public void SelectObjects()
        {
            LoadDictionary();
            Check.IsSelecting = true;
        }

        private void Refresh()
        {
            _suggestion = null;
            _replacement = Check.Suggestions.Count > 0 ? Check.Suggestions[0] : string.Empty;
            Raise(nameof(Word));
            Raise(nameof(Context));
            Raise(nameof(Suggestions));
            Raise(nameof(Suggestion));
            Raise(nameof(Replacement));
            Raise(nameof(IsChecking));
            Raise(nameof(Status));
            Raise(nameof(CanUndo));
        }
    }

    /// <summary>
    /// AutoCAD 2021's Boundary Creation dialog over BOUNDARY's request: Pick Points, Island detection, Boundary retention with
    /// its object type, and the boundary set: Current viewport, every object shown, or Existing set, the objects New picked.
    /// </summary>
    public sealed class BoundaryCreationViewModel : ObservableObject
    {
        /// <summary>The boundary set of every object shown.</summary>
        // not translated: compared by value; what is shown is the text of the language files
        public const string CurrentViewport = "Current viewport";

        /// <summary>The boundary set of the objects New picked.</summary>
        // not translated: compared by value; what is shown is the text of the language files
        public const string ExistingSet = "Existing set";

        private static readonly string CurrentViewportText = CadTexts.Get("ui.dialogs-round-two.current-viewport");

        private static readonly string ExistingSetText = CadTexts.Get("ui.dialogs-round-two.existing-set");

        private readonly CadBoundaryRequest _request;
        private bool _islands;
        private string _objectType;
        private string _boundarySet;
        private bool _selecting;

        /// <summary>Makes the dialog over the request.</summary>
        /// <param name="request">The request.</param>
        public BoundaryCreationViewModel(CadBoundaryRequest request)
        {
            _request = request ?? throw new ArgumentNullException(nameof(request));
            _islands = request.IslandDetection;
            _objectType = request.IsRegion
                ? CadTexts.Get("ui.dialogs-round-two.region")
                : CadTexts.Get("ui.dialogs-round-two.polyline");
            BoundarySets =
                request.ExistingSet != null
                    ? new[] { ExistingSetText, CurrentViewportText }
                    : new[] { CurrentViewportText };
            _boundarySet =
                request.UsesExistingSet && request.ExistingSet != null ? ExistingSetText : CurrentViewportText;
        }

        /// <summary>Gets or sets the boundary set picked in the list.</summary>
        public string BoundarySet
        {
            get => _boundarySet;
            set => Set(ref _boundarySet, BoundarySets.Contains(value) ? value : CurrentViewport);
        }

        /// <summary>Gets whether the dialog closed with New, the objects of the set to be selected.</summary>
        public bool IsSelectingSet => _selecting;

        /// <summary>New: the settings kept, the dialog to close and the objects of the set asked, the dialog then shown again.</summary>
        public void NewSet()
        {
            _selecting = true;
            Keep();
            _request.IsSelectingSet = true;
        }

        private void Keep()
        {
            _request.IslandDetection = _islands;
            _request.IsRegion = _objectType == "Region";
            _request.UsesExistingSet = _boundarySet == ExistingSet;
        }

        /// <summary>Gets the object types: Polyline and Region.</summary>
        public IReadOnlyList<string> ObjectTypes { get; } =
            new[] { CadTexts.Get("ui.dialogs-round-two.polyline"), CadTexts.Get("ui.dialogs-round-two.region") };

        /// <summary>Gets or sets the object type.</summary>
        public string ObjectType
        {
            get => _objectType;
            set =>
                Set(
                    ref _objectType,
                    value == "Region"
                        ? CadTexts.Get("ui.dialogs-round-two.region")
                        : CadTexts.Get("ui.dialogs-round-two.polyline")
                );
        }

        /// <summary>Gets or sets Island detection.</summary>
        public bool IslandDetection
        {
            get => _islands;
            set => Set(ref _islands, value);
        }

        /// <summary>Gets the boundary sets offered: Existing set once New has picked objects, and Current viewport.</summary>
        public IReadOnlyList<string> BoundarySets { get; }

        /// <summary>Pick Points: the settings kept and the points asked once the dialog closes.</summary>
        public void PickPoints()
        {
            Keep();
            _request.IsPicking = true;
        }
    }
}
