using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>
    /// A file of the Recent Documents list, as the application menu and the start screen show it: its path, when it was last
    /// opened and whether it is pinned.
    /// </summary>
    public sealed class GlobalRecentFile
    {
        /// <summary>Makes a file of the list.</summary>
        /// <param name="path">The full path of the file.</param>
        /// <param name="opened">When it was last opened, in UTC.</param>
        /// <param name="isPinned">Whether it is pinned, kept at the top of the list whatever its date.</param>
        /// <exception cref="ArgumentException">Thrown when the path is empty.</exception>
        public GlobalRecentFile(string path, DateTime opened, bool isPinned)
        {
            Path = string.IsNullOrWhiteSpace(path)
                ? throw new ArgumentException("A recent file needs a path.", nameof(path))
                : path.Trim();
            Opened = opened.Kind == DateTimeKind.Utc ? opened : opened.ToUniversalTime();
            IsPinned = isPinned;
        }

        /// <summary>Gets the full path of the file.</summary>
        public string Path { get; }

        /// <summary>Gets when the file was last opened, in UTC.</summary>
        public DateTime Opened { get; }

        /// <summary>Gets whether the file is pinned.</summary>
        public bool IsPinned { get; }

        /// <inheritdoc/>
        public override string ToString() => Path;
    }

    /// <summary>
    /// A block marked as a favorite of the Blocks palette: the drawing it is in and its name, <c>D:\Library\Doors.dwg</c> and
    /// <c>DOOR_900</c>. It is no copy: the drawing is read again when the block is shown or inserted.
    /// </summary>
    public sealed class GlobalFavoriteBlock
    {
        /// <summary>Makes a favorite block.</summary>
        /// <param name="path">The full path of the drawing.</param>
        /// <param name="block">The name of the block.</param>
        /// <exception cref="ArgumentException">Thrown when the path or the name is empty.</exception>
        public GlobalFavoriteBlock(string path, string block)
        {
            Path = string.IsNullOrWhiteSpace(path)
                ? throw new ArgumentException("A favorite block needs the drawing it is in.", nameof(path))
                : path.Trim();
            Block = string.IsNullOrWhiteSpace(block)
                ? throw new ArgumentException("A favorite block needs a name.", nameof(block))
                : block.Trim();
        }

        /// <summary>Gets the full path of the drawing the block is in.</summary>
        public string Path { get; }

        /// <summary>Gets the name of the block.</summary>
        public string Block { get; }

        /// <summary>Gets whether this is the block of a drawing, letters of either case alike.</summary>
        internal bool Is(string path, string block) =>
            string.Equals(Path, path?.Trim(), StringComparison.OrdinalIgnoreCase)
            && string.Equals(Block, block?.Trim(), StringComparison.OrdinalIgnoreCase);

        /// <inheritdoc/>
        public override string ToString() => Block + " (" + Path + ")";
    }

    /// <summary>
    /// A command name typed wrongly and the command typed next, with how many times that has happened: once it has happened
    /// <see cref="GlobalSettings.AutoCorrectAfter"/> times, the command line offers the command first when the misspelling is
    /// typed again, as AutoCAD's AutoCorrect does. LIEN typed three times, each followed by LINE, has LINE offered for LIEN.
    /// </summary>
    public sealed class GlobalAutoCorrection
    {
        /// <summary>Makes a correction.</summary>
        /// <param name="typed">The misspelling, as LIEN.</param>
        /// <param name="command">The command typed after it, as LINE.</param>
        /// <param name="count">How many times the misspelling was followed by the command, at least 1.</param>
        /// <exception cref="ArgumentException">Thrown when the misspelling or the command is empty, or the count below 1.</exception>
        public GlobalAutoCorrection(string typed, string command, int count)
        {
            Typed = string.IsNullOrWhiteSpace(typed)
                ? throw new ArgumentException("A correction needs the name typed.", nameof(typed))
                : typed.Trim().ToUpperInvariant();
            Command = string.IsNullOrWhiteSpace(command)
                ? throw new ArgumentException("A correction needs a command.", nameof(command))
                : command.Trim().ToUpperInvariant();
            Count =
                count >= 1
                    ? count
                    : throw new ArgumentException("A correction is counted at least once.", nameof(count));
        }

        /// <summary>Gets the misspelling, in capitals.</summary>
        public string Typed { get; }

        /// <summary>Gets the command typed after it, in capitals.</summary>
        public string Command { get; }

        /// <summary>Gets how many times the misspelling was followed by the command.</summary>
        public int Count { get; }

        /// <summary>
        /// Gets whether it has happened often enough to be offered at the default of <see cref="GlobalSettings.AutoCorrectAfter"/>
        /// times; the settings offer it after their own <see cref="GlobalSettings.AutoCorrectMistypes"/>.
        /// </summary>
        public bool IsRemembered => Count >= GlobalSettings.AutoCorrectAfter;
    }

    /// <summary>A kind of named object of Search Content, as the Content type list of Input Search Options has it: its name and whether it is searched.</summary>
    public sealed class GlobalContentType
    {
        /// <summary>Makes a kind of the list.</summary>
        /// <param name="name">The name, one of <see cref="GlobalSettings.ContentTypeNames"/>: Block, Layer, Hatch, Visual Style, Text Style or Dim Style.</param>
        /// <param name="isSearched">Whether Search Content lists the drawing's objects of the kind.</param>
        /// <exception cref="ArgumentException">Thrown when the name is not one of the six.</exception>
        public GlobalContentType(string name, bool isSearched)
        {
            Name = GlobalSettings.ContentTypeNames.Contains(name)
                ? name
                : throw new ArgumentException(
                    "The content types are " + string.Join(", ", GlobalSettings.ContentTypeNames) + ".",
                    nameof(name)
                );
            IsSearched = isSearched;
        }

        /// <summary>Gets the name, as Layer.</summary>
        public string Name { get; }

        /// <summary>Gets whether Search Content lists the kind.</summary>
        public bool IsSearched { get; }

        /// <inheritdoc/>
        public override string ToString() => Name + (IsSearched ? string.Empty : " (not searched)");
    }

    /// <summary>
    /// The settings of the command line's input (its right-click menu's Input Settings) and what the app remembers between
    /// sessions: how often each command was used, the misspellings corrected and the recent files.
    /// </summary>
    public sealed partial class GlobalSettings
    {
        /// <summary>How many times a misspelling has to be followed by one command before AutoCorrect offers it: 3, as AutoCAD.</summary>
        public const int AutoCorrectAfter = 3;

        /// <summary>The default number of recent files the lists show, the pinned ones first: 9, as AutoCAD's "Number of recently-used files" (<see cref="RecentFilesCount"/> and <see cref="RecentFilesInMenu"/> set it).</summary>
        public const int RecentFilesShown = 9;

        // Misspellings not yet remembered are kept up to this many, the oldest dropped first.
        private const int PendingCorrectionsKept = 100;

        private int _autoCompleteDelay = 300;
        private int _autoCorrectMistypes = AutoCorrectAfter;
        private int _commandLineHistoryLines = 3;
        private int _commandHistoryLinesKept = CommandHistoryLinesKeptDefault;
        private GlobalContentType[] _contentTypes = ContentTypeNames
            .Select(n => new GlobalContentType(n, true))
            .ToArray();
        private SortedDictionary<string, int> _uses = new SortedDictionary<string, int>(
            StringComparer.OrdinalIgnoreCase
        );
        private List<GlobalAutoCorrection> _corrections = new List<GlobalAutoCorrection>();
        private List<GlobalRecentFile> _recent = new List<GlobalRecentFile>();
        private List<string> _recentCommands = new List<string>();
        private List<string> _recentSheetSets = new List<string>();
        private List<CadPaper> _pixelSizes = new List<CadPaper>();

        // ---- Input settings

        /// <summary>Gets or sets whether the command line lists the commands and variables that match what is typed: on by default.</summary>
        public bool AutoComplete { get; set; } = true;

        /// <summary>Gets or sets whether a misspelling corrected <see cref="AutoCorrectAfter"/> times is offered its command: on by default.</summary>
        public bool AutoCorrect { get; set; } = true;

        /// <summary>
        /// Gets or sets whether clicking the command line's close cross asks for confirmation before hiding the command
        /// line (UI-07): on by default; cleared when the user ticks "Do not show this message again" and chooses Yes.
        /// </summary>
        public bool AskBeforeHidingCommandLine { get; set; } = true;

        /// <summary>Gets or sets whether the list holds system variables as well as commands: on by default.</summary>
        public bool SearchSystemVariables { get; set; } = true;

        /// <summary>
        /// Gets or sets whether the list holds the drawing's named objects too, below the commands and variables: its blocks,
        /// layers, hatch patterns, text styles and dimension styles, as AutoCAD 2021's Search Content: on by default.
        /// </summary>
        public bool SearchContent { get; set; } = true;

        /// <summary>Gets or sets whether the list holds names with the letters inside them, below those that begin with them: on by default.</summary>
        public bool MidStringSearch { get; set; } = true;

        /// <summary>
        /// Gets or sets whether the list puts the commands that begin with the letters in the order of their names, as AutoCAD
        /// 2021's Alphabetically of Input Search Options; false by default, According to frequency of usage, the commands used
        /// most first.
        /// </summary>
        public bool SortAlphabetically { get; set; }

        /// <summary>
        /// Gets or sets whether the system variables are listed apart, below every command, under a header of their own that
        /// Tab expands, as AutoCAD 2021's Separate commands and system variables of Input Search Options: off by default.
        /// </summary>
        public bool SeparateSystemVariables { get; set; }

        /// <summary>
        /// Gets or sets after how many mistypes followed by one command AutoCorrect offers it, as Remember corrections after
        /// <c>n</c> mistypes of AutoCAD 2021's Input Search Options: 3 by default (<see cref="AutoCorrectAfter"/>), 1 to 50, as
        /// that dialog takes.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int AutoCorrectMistypes
        {
            get => _autoCorrectMistypes;
            set => _autoCorrectMistypes = (int)Range(value, 1, 50, nameof(AutoCorrectMistypes));
        }

        /// <summary>Gets the most lines of history <see cref="CommandLineHistoryLines"/> keeps: 50.</summary>
        public const int CommandLineHistoryLinesMost = 50;

        /// <summary>
        /// Gets or sets how many lines of the history the command line shows above its input, as the height of AutoCAD 2021's
        /// command line, which the user drags by its top edge: 3 by default, 0 for the input alone, at most
        /// <see cref="CommandLineHistoryLinesMost"/>. A value outside that is brought to the nearest end, since a drag gives
        /// any number; the window then shows no more than half the drawing area holds, and keeps this number.
        /// </summary>
        public int CommandLineHistoryLines
        {
            get => _commandLineHistoryLines;
            set => _commandLineHistoryLines = Math.Max(0, Math.Min(CommandLineHistoryLinesMost, value));
        }

        /// <summary>Gets the lines of command history <see cref="CommandHistoryLinesKept"/> keeps by default: 400, as AutoCAD 2021 keeps (COPYHIST after 6 000 lines written gave the last 400).</summary>
        public const int CommandHistoryLinesKeptDefault = 400;

        /// <summary>Gets the fewest lines <see cref="CommandHistoryLinesKept"/> keeps: 50, as many as the command line shows at most.</summary>
        public const int CommandHistoryLinesKeptLeast = 50;

        /// <summary>Gets the most lines <see cref="CommandHistoryLinesKept"/> keeps: 100 000.</summary>
        public const int CommandHistoryLinesKeptMost = 100000;

        /// <summary>
        /// Gets or sets how many lines of command history are kept in memory, the one history the command line, the text window
        /// and Copy History share: 400 by default, as AutoCAD 2021 keeps (it has no setting for it, so the range is this
        /// presenter's: 50 to 100 000). Past it the oldest lines go, as the new ones come. A value outside the range is brought to
        /// the nearest end.
        /// </summary>
        public int CommandHistoryLinesKept
        {
            get => _commandHistoryLinesKept;
            set =>
                _commandHistoryLinesKept = Math.Max(
                    CommandHistoryLinesKeptLeast,
                    Math.Min(CommandHistoryLinesKeptMost, value)
                );
        }

        /// <summary>
        /// Gets or sets the kinds of named objects Search Content lists, in the order it lists them, each with whether it is
        /// searched, as the Content type list of AutoCAD 2021's Input Search Options: Block, Layer, Hatch, Visual Style, Text
        /// Style and Dim Style, every one searched, by default. The drawings of the app have no visual styles, so that Visual
        /// Style finds nothing.
        /// </summary>
        /// <value>Set, the six kinds of <see cref="ContentTypeNames"/>, each once, in any order.</value>
        /// <exception cref="ArgumentNullException">Thrown when the value set is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the value set is not the six kinds, each once.</exception>
        public IReadOnlyList<GlobalContentType> ContentTypes
        {
            get => _contentTypes;
            set
            {
                if (value == null)
                {
                    throw new ArgumentNullException(nameof(value));
                }

                GlobalContentType[] given = value.ToArray();

                if (
                    given.Length != ContentTypeNames.Count
                    || given.Any(t => t == null)
                    || !ContentTypeNames.All(n => given.Count(t => t.Name == n) == 1)
                )
                {
                    throw new ArgumentException(
                        "The content types are " + string.Join(", ", ContentTypeNames) + ", each once.",
                        nameof(value)
                    );
                }

                _contentTypes = given;
            }
        }

        /// <summary>The kinds of named objects of Search Content, in AutoCAD 2021's order: Block, Layer, Hatch, Visual Style, Text Style, Dim Style.</summary>
        public static readonly IReadOnlyList<string> ContentTypeNames = new[]
        {
            "Block",
            "Layer",
            "Hatch",
            "Visual Style", // not translated: a value the settings file keeps
            "Text Style", // not translated: a value the settings file keeps
            "Dim Style", // not translated: a value the settings file keeps
        };

        /// <summary>
        /// Gets or sets AutoCAD's INPUTSEARCHOPTIONFLAGS, 0 to 31, the switches of Input Search Options as one number: 1
        /// AutoComplete, 2 AutoCorrect, 4 Search system variables, 8 Search content, 16 Mid-string search; 31, every one on,
        /// by default, as AutoCAD 2021's console reads it.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int InputSearchFlags
        {
            get =>
                (AutoComplete ? 1 : 0)
                | (AutoCorrect ? 2 : 0)
                | (SearchSystemVariables ? 4 : 0)
                | (SearchContent ? 8 : 0)
                | (MidStringSearch ? 16 : 0);
            set
            {
                int flags = (int)Range(value, 0, 31, nameof(InputSearchFlags));
                AutoComplete = (flags & 1) != 0;
                AutoCorrect = (flags & 2) != 0;
                SearchSystemVariables = (flags & 4) != 0;
                SearchContent = (flags & 8) != 0;
                MidStringSearch = (flags & 16) != 0;
            }
        }

        /// <summary>
        /// Gets or sets how long the command line waits after a key before it lists what matches, in milliseconds, 100 to
        /// 10 000: 300 by default, as AutoCAD's INPUTSEARCHDELAY.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int AutoCompleteDelay
        {
            get => _autoCompleteDelay;
            set => _autoCompleteDelay = (int)Range(value, 100, 10000, nameof(AutoCompleteDelay));
        }

        // ---- Remembered between sessions

        /// <summary>Gets how many times each command was used, by name in capitals; a command never used is not listed.</summary>
        public IReadOnlyDictionary<string, int> CommandUses => _uses;

        /// <summary>Gets the misspellings followed by a command, in the order they were first seen.</summary>
        public IReadOnlyList<GlobalAutoCorrection> AutoCorrections => _corrections;

        /// <summary>
        /// Gets the recent files: the pinned ones first in the order they were pinned, then the others by the date they were
        /// opened, newest first, the newest of them kept: as many as the larger of <see cref="RecentFilesCount"/> and
        /// <see cref="RecentFilesInMenu"/> say (<see cref="RecentFilesShown"/>, 9, by default). The start screen lists the first
        /// <see cref="RecentFilesCount"/> of these and the application menu the first <see cref="RecentFilesInMenu"/>, and every pinned file where more are pinned.
        /// </summary>
        public IReadOnlyList<GlobalRecentFile> RecentFiles => _recent;

        /// <summary>
        /// Gets the commands run last, the newest first, each once, <see cref="RecentCommandsKept"/> at most, by name in
        /// capitals: the command line menu's Recent Commands, kept from one session to the next as AutoCAD keeps them.
        /// </summary>
        public IReadOnlyList<string> RecentCommands => _recentCommands;

        /// <summary>How many commands Recent Commands keeps: 20, as AutoCAD's.</summary>
        public const int RecentCommandsKept = 20;

        /// <summary>
        /// Gets the sheet set data files (.dst) the Sheet Set Manager opened last, the newest first, each once (the path
        /// compared with its letter case ignored), <see cref="RecentSheetSetsKept"/> at most, as the sheet set control's Recent list shows
        /// them, kept from one session to the next.
        /// </summary>
        public IReadOnlyList<string> RecentSheetSets => _recentSheetSets;

        /// <summary>How many sheet sets Recent keeps: 10.</summary>
        public const int RecentSheetSetsKept = 10;

        /// <summary>
        /// Gets the sizes of an image made with Custom… of a raster device's Paper size list, the newest first, each once,
        /// <see cref="CustomPixelSizesKept"/> at most: "2480 x 1754 Pixels (Custom)", listed after the sizes built in and
        /// kept from one session to the next.
        /// </summary>
        public IReadOnlyList<CadPaper> CustomPixelSizes => _pixelSizes;

        /// <summary>How many sizes of an image of the user's own <see cref="CustomPixelSizes"/> keeps: 10.</summary>
        public const int CustomPixelSizesKept = 10;

        /// <summary>Puts a size of an image first in <see cref="CustomPixelSizes"/>, once, the oldest past <see cref="CustomPixelSizesKept"/> dropped; a size built in is not kept.</summary>
        /// <param name="size">The size, as <see cref="CadPaper.Pixels"/> makes it.</param>
        /// <exception cref="ArgumentNullException">Thrown when the size is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the size is not in pixels.</exception>
        public void NoteCustomPixelSize(CadPaper size)
        {
            if (size == null)
            {
                throw new ArgumentNullException(nameof(size));
            }

            if (!size.IsPixels || size.IsCustomChoice)
            {
                throw new ArgumentException("A size of an image in pixels is kept.", nameof(size));
            }

            if (CadPaper.PixelSizes.Any(p => p.IsSameAs(size)))
            {
                return;
            }

            _pixelSizes.RemoveAll(p => p.IsSameAs(size));
            _pixelSizes.Insert(0, size);

            if (_pixelSizes.Count > CustomPixelSizesKept)
            {
                _pixelSizes.RemoveRange(CustomPixelSizesKept, _pixelSizes.Count - CustomPixelSizesKept);
            }
        }

        /// <summary>Puts a command first in <see cref="RecentCommands"/>, once, the oldest past <see cref="RecentCommandsKept"/> dropped.</summary>
        /// <param name="name">The command's name, as LINE.</param>
        public void NoteRecentCommand(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            string key = name.Trim().ToUpperInvariant();
            _recentCommands.Remove(key);
            _recentCommands.Insert(0, key);

            if (_recentCommands.Count > RecentCommandsKept)
            {
                _recentCommands.RemoveRange(RecentCommandsKept, _recentCommands.Count - RecentCommandsKept);
            }
        }

        /// <summary>Puts a sheet set data file first in <see cref="RecentSheetSets"/>, once, the oldest past <see cref="RecentSheetSetsKept"/> dropped.</summary>
        /// <param name="path">The full path of the .dst.</param>
        public void NoteRecentSheetSet(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            path = path.Trim();
            _recentSheetSets.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
            _recentSheetSets.Insert(0, path);

            if (_recentSheetSets.Count > RecentSheetSetsKept)
            {
                _recentSheetSets.RemoveRange(RecentSheetSetsKept, _recentSheetSets.Count - RecentSheetSetsKept);
            }
        }

        /// <summary>Counts a use of a command.</summary>
        /// <param name="name">The command's name, as LINE.</param>
        public void CountCommandUse(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            string key = name.Trim().ToUpperInvariant();
            _uses[key] = _uses.TryGetValue(key, out int count) && count < int.MaxValue ? count + 1 : Math.Max(count, 1);
        }

        /// <summary>
        /// Notes that a misspelling was followed by a command. The third time LIEN is followed by LINE, LINE is remembered for
        /// LIEN. A name typed and then typed again the same is no misspelling, and is not noted.
        /// </summary>
        /// <param name="typed">The misspelling.</param>
        /// <param name="command">The command typed after it.</param>
        /// <returns>True when the command is remembered for the misspelling from now on.</returns>
        public bool NoteCorrection(string typed, string command)
        {
            if (
                string.IsNullOrWhiteSpace(typed)
                || string.IsNullOrWhiteSpace(command)
                || string.Equals(typed.Trim(), command.Trim(), StringComparison.OrdinalIgnoreCase)
            )
            {
                return false;
            }

            var noted = new GlobalAutoCorrection(typed, command, 1);
            int index = _corrections.FindIndex(c => c.Typed == noted.Typed && c.Command == noted.Command);

            if (index >= 0)
            {
                GlobalAutoCorrection old = _corrections[index];
                _corrections[index] = new GlobalAutoCorrection(
                    old.Typed,
                    old.Command,
                    old.Count == int.MaxValue ? old.Count : old.Count + 1
                );
                return _corrections[index].Count >= _autoCorrectMistypes;
            }

            _corrections.Add(noted);

            while (_corrections.Count(c => c.Count < _autoCorrectMistypes) > PendingCorrectionsKept)
            {
                _corrections.RemoveAt(_corrections.FindIndex(c => c.Count < _autoCorrectMistypes));
            }

            return noted.Count >= _autoCorrectMistypes;
        }

        /// <summary>Gets the command remembered for a misspelling; where several are, the one that followed it most, then the first by name.</summary>
        /// <param name="typed">The name typed.</param>
        /// <returns>The command in capitals, or null.</returns>
        public string CorrectionOf(string typed)
        {
            string key = (typed ?? string.Empty).Trim().ToUpperInvariant();
            return _corrections
                .Where(c => c.Count >= _autoCorrectMistypes && c.Typed == key)
                .OrderByDescending(c => c.Count)
                .ThenBy(c => c.Command, StringComparer.Ordinal)
                .Select(c => c.Command)
                .FirstOrDefault();
        }

        /// <summary>
        /// Notes that a file was opened: it goes to the top of the files not pinned, or keeps its place where it is pinned, its
        /// date the one given. Past the larger of <see cref="RecentFilesCount"/> and <see cref="RecentFilesInMenu"/> files not pinned, the oldest are dropped. A file noted at the
        /// very instant of another not pinned (files opened within one tick of the clock) is given one tick more for each file
        /// in its way, so that the file noted last stands above them, as the order opened.
        /// </summary>
        /// <param name="path">The full path of the file.</param>
        /// <param name="opened">When it was opened.</param>
        public void NoteFileOpened(string path, DateTime opened)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            int index = IndexOfRecent(path);
            bool pinned = index >= 0 && _recent[index].IsPinned;
            var file = new GlobalRecentFile(path, opened, pinned);

            while (
                !pinned
                && file.Opened < DateTime.MaxValue
                && _recent.Where((f, i) => i != index && !f.IsPinned).Any(f => f.Opened == file.Opened)
            )
            {
                file = new GlobalRecentFile(path, file.Opened.AddTicks(1), false);
            }

            if (index >= 0)
            {
                _recent[index] = file;
            }
            else
            {
                _recent.Add(file);
            }

            OrderRecent();
        }

        /// <summary>
        /// Pins a recent file, putting it after the files pinned before it, or unpins it, putting it back among the others by
        /// its date.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <param name="pinned">Whether to pin it.</param>
        /// <returns>False where the file is not in the list or is already so.</returns>
        public bool SetFilePinned(string path, bool pinned)
        {
            int index = IndexOfRecent(path);

            if (index < 0 || _recent[index].IsPinned == pinned)
            {
                return false;
            }

            GlobalRecentFile old = _recent[index];
            _recent.RemoveAt(index);
            int lastPinned = _recent.FindLastIndex(f => f.IsPinned);
            _recent.Insert(pinned ? lastPinned + 1 : _recent.Count, new GlobalRecentFile(old.Path, old.Opened, pinned));
            OrderRecent();
            return true;
        }

        /// <summary>Takes a file off the recent files, pinned or not, as a file chosen there and no longer found is.</summary>
        /// <param name="path">The path of the file.</param>
        /// <returns>False where the file is not in the list.</returns>
        public bool RemoveRecentFile(string path)
        {
            int index = IndexOfRecent(path);

            if (index < 0)
            {
                return false;
            }

            _recent.RemoveAt(index);
            return true;
        }

        /// <summary>
        /// Takes the records of other settings: the command uses, the misspellings, the recent files and the recent commands,
        /// as Global settings' Reset keeps them while putting every setting back to its default.
        /// </summary>
        /// <param name="other">The settings whose records are taken.</param>
        /// <exception cref="ArgumentNullException">Thrown when the settings are null.</exception>
        public void CopyRecordsFrom(GlobalSettings other)
        {
            (other ?? throw new ArgumentNullException(nameof(other))).CopyRecordsInto(this);
        }

        private void CopyRecordsInto(GlobalSettings copy)
        {
            // The workspaces are the user's own, as the records are; an entry is never changed once made.
            copy._workspaces = new List<CadSavedWorkspace>(_workspaces);
            copy.WorkspaceCurrent = WorkspaceCurrent;
            copy.WorkspaceMine = WorkspaceMine;
            copy.WorkspaceAutoSave = WorkspaceAutoSave;
            copy.WorkspaceLabel = WorkspaceLabel;
            copy.MenuBar = MenuBar;
            copy._uses = new SortedDictionary<string, int>(_uses, StringComparer.OrdinalIgnoreCase);
            copy._corrections = new List<GlobalAutoCorrection>(_corrections);
            copy._recent = new List<GlobalRecentFile>(_recent);
            copy._recentCommands = new List<string>(_recentCommands);
            copy._recentSheetSets = new List<string>(_recentSheetSets);
            copy._pixelSizes = new List<CadPaper>(_pixelSizes);
            copy._lastUpdateCheck = _lastUpdateCheck;
            copy._skippedUpdateVersion = _skippedUpdateVersion;
            copy._favoriteBlocks = new List<GlobalFavoriteBlock>(_favoriteBlocks);
            copy._favoriteFolders = new List<string>(_favoriteFolders);
        }

        private List<GlobalFavoriteBlock> _favoriteBlocks = new List<GlobalFavoriteBlock>();
        private List<string> _favoriteFolders = new List<string>();

        /// <summary>
        /// Gets the favorite blocks of the Blocks palette, in the order they were added. The app keeps them as it keeps the
        /// recent files: Global settings' Reset to defaults and Import do not touch them.
        /// </summary>
        public IReadOnlyList<GlobalFavoriteBlock> FavoriteBlocks => _favoriteBlocks.AsReadOnly();

        /// <summary>Gets the favorite folders of drawings of the Blocks palette, in the order they were added; kept as <see cref="FavoriteBlocks"/> are.</summary>
        public IReadOnlyList<string> FavoriteFolders => _favoriteFolders.AsReadOnly();

        /// <summary>Gets whether a block of a drawing is a favorite, letters of either case alike.</summary>
        /// <param name="path">The full path of the drawing.</param>
        /// <param name="block">The name of the block.</param>
        /// <returns>Whether it is listed.</returns>
        public bool IsFavoriteBlock(string path, string block) => _favoriteBlocks.Any(f => f.Is(path, block));

        /// <summary>Lists a block of a drawing as a favorite, last; one listed already stays where it is.</summary>
        /// <param name="path">The full path of the drawing.</param>
        /// <param name="block">The name of the block.</param>
        /// <exception cref="ArgumentException">Thrown when the path or the name is empty.</exception>
        public void AddFavoriteBlock(string path, string block)
        {
            var favorite = new GlobalFavoriteBlock(path, block);

            if (!IsFavoriteBlock(favorite.Path, favorite.Block))
            {
                _favoriteBlocks.Add(favorite);
            }
        }

        /// <summary>Takes a block of a drawing off the favorites.</summary>
        /// <param name="path">The full path of the drawing.</param>
        /// <param name="block">The name of the block.</param>
        /// <returns>Whether it was listed.</returns>
        public bool RemoveFavoriteBlock(string path, string block) =>
            _favoriteBlocks.RemoveAll(f => f.Is(path, block)) > 0;

        /// <summary>Gets whether a folder is a favorite, letters of either case alike.</summary>
        /// <param name="folder">The full path of the folder.</param>
        /// <returns>Whether it is listed.</returns>
        public bool IsFavoriteFolder(string folder) =>
            _favoriteFolders.Contains(folder?.Trim(), StringComparer.OrdinalIgnoreCase);

        /// <summary>Lists a folder of drawings as a favorite, last; one listed already stays where it is.</summary>
        /// <param name="folder">The full path of the folder.</param>
        /// <exception cref="ArgumentException">Thrown when the path is empty.</exception>
        public void AddFavoriteFolder(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                throw new ArgumentException("A favorite folder needs a path.", nameof(folder));
            }

            if (!IsFavoriteFolder(folder))
            {
                _favoriteFolders.Add(folder.Trim());
            }
        }

        /// <summary>Takes a folder off the favorites.</summary>
        /// <param name="folder">The full path of the folder.</param>
        /// <returns>Whether it was listed.</returns>
        public bool RemoveFavoriteFolder(string folder) =>
            _favoriteFolders.RemoveAll(f => string.Equals(f, folder?.Trim(), StringComparison.OrdinalIgnoreCase)) > 0;

        private void WriteFavorites(JsonText w)
        {
            w.OpenList("favoriteBlocks");

            foreach (GlobalFavoriteBlock favorite in _favoriteBlocks)
            {
                w.Open(null);
                w.Value("path", favorite.Path);
                w.Value("block", favorite.Block);
                w.Close();
            }

            w.CloseList();
            w.OpenList("favoriteFolders");

            foreach (string folder in _favoriteFolders)
            {
                w.Value(null, folder);
            }

            w.CloseList();
        }

        private void ReadFavorites(JsonObject root, string path)
        {
            if (root.Get("favoriteBlocks") is JsonArray blocks)
            {
                foreach (object entry in blocks)
                {
                    var item = entry as JsonObject;

                    if (
                        item != null
                        && TryScalarText(item.Get("path"), out string file)
                        && TryScalarText(item.Get("block"), out string block)
                        && !string.IsNullOrWhiteSpace(file)
                        && !string.IsNullOrWhiteSpace(block)
                    )
                    {
                        AddFavoriteBlock(file, block);
                    }
                    else
                    {
                        GeometryHelperLog.Warn(
                            "GlobalSettings: a favorite block of " + path + " is not valid; it is left out."
                        );
                    }
                }
            }

            if (root.Get("favoriteFolders") is JsonArray folders)
            {
                foreach (object entry in folders)
                {
                    if (TryScalarText(entry, out string folder) && !string.IsNullOrWhiteSpace(folder))
                    {
                        AddFavoriteFolder(folder);
                    }
                }
            }
        }

        private int IndexOfRecent(string path)
        {
            string key = (path ?? string.Empty).Trim();
            return _recent.FindIndex(f => string.Equals(f.Path, key, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>The pinned files first in their order, then the others newest first, ties by path; the oldest beyond the count dropped.</summary>
        private void OrderRecent()
        {
            List<GlobalRecentFile> pinned = _recent.Where(f => f.IsPinned).ToList();
            IEnumerable<GlobalRecentFile> others = _recent
                .Where(f => !f.IsPinned)
                .OrderByDescending(f => f.Opened)
                .ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(f => f.Path, StringComparer.Ordinal)
                .Take(RecentFilesKept);
            _recent = pinned.Concat(others).ToList();
        }

        private void WriteInputAndRecords(JsonText w)
        {
            WriteFavorites(w);
            w.Open("input");
            w.Value("autoComplete", AutoComplete);
            w.Value("autoCorrect", AutoCorrect);
            w.Value("searchSystemVariables", SearchSystemVariables);
            w.Value("searchContent", SearchContent);
            w.Value("midStringSearch", MidStringSearch);
            w.Value("historyLines", _commandLineHistoryLines);
            w.Value("historyKept", _commandHistoryLinesKept);
            w.Value("delayMilliseconds", _autoCompleteDelay);
            w.Value("sortAlphabetically", SortAlphabetically);
            w.Value("separateSystemVariables", SeparateSystemVariables);
            w.Value("autoCorrectMistypes", _autoCorrectMistypes);
            w.Value("askBeforeHidingCommandLine", AskBeforeHidingCommandLine);
            w.Close();
            w.OpenList("contentTypes");

            foreach (GlobalContentType type in _contentTypes)
            {
                w.Open(null);
                w.Value("name", type.Name);
                w.Value("search", type.IsSearched);
                w.Close();
            }

            w.CloseList();
            w.Open("commandUses");

            foreach (KeyValuePair<string, int> use in _uses)
            {
                w.Value(use.Key, use.Value);
            }

            w.Close();
            w.OpenList("autoCorrections");

            foreach (GlobalAutoCorrection correction in _corrections)
            {
                w.Open(null);
                w.Value("typed", correction.Typed);
                w.Value("command", correction.Command);
                w.Value("count", correction.Count);
                w.Close();
            }

            w.CloseList();
            w.OpenList("recentFiles");

            foreach (GlobalRecentFile file in _recent)
            {
                w.Open(null);
                w.Value("path", file.Path);
                w.Value("opened", file.Opened.ToString("o", CultureInfo.InvariantCulture));
                w.Value("pinned", file.IsPinned);
                w.Close();
            }

            w.CloseList();
            w.OpenList("recentCommands");

            foreach (string command in _recentCommands)
            {
                w.Value(null, command);
            }

            w.CloseList();
            w.OpenList("recentSheetSets");

            foreach (string recent in _recentSheetSets)
            {
                w.Value(null, recent);
            }

            w.CloseList();
            w.OpenList("customPixelSizes");

            foreach (CadPaper size in _pixelSizes)
            {
                w.Value(
                    null,
                    ((int)size.Width).ToString(CultureInfo.InvariantCulture)
                        + "x"
                        + ((int)size.Height).ToString(CultureInfo.InvariantCulture)
                );
            }

            w.CloseList();
        }

        /// <summary>Reads the command uses, the misspellings, the recent files and the recent commands; an entry that does not read is left out with a Warn.</summary>
        private void ReadRecords(JsonObject root, string path)
        {
            if (root.ContainsKey("commandUses"))
            {
                if (root.Get("commandUses") is JsonObject uses)
                {
                    foreach (KeyValuePair<string, object> use in uses.Members)
                    {
                        string name = use.Key;

                        if (TryReadPositiveInt(use.Value, out int count) && name.Trim().Length > 0)
                        {
                            _uses[name.Trim().ToUpperInvariant()] = count;
                        }
                        else
                        {
                            GeometryHelperLog.Warn(
                                "GlobalSettings: the use count of "
                                    + name
                                    + " in "
                                    + path
                                    + " is not valid; it is left out."
                            );
                        }
                    }
                }
                else
                {
                    GeometryHelperLog.Warn("GlobalSettings: commandUses in " + path + " is not valid; it is left out.");
                }
            }

            if (root.Get("autoCorrections") is JsonArray corrections)
            {
                foreach (object entry in corrections)
                {
                    try
                    {
                        if (!(entry is JsonObject item))
                        {
                            throw new ArgumentException("A correction must be an object.");
                        }

                        if (!TryReadInt(item.Get("count"), out int count))
                        {
                            throw new FormatException(CadTexts.Get("cmd.global-settings.a-whole-count-is-needed"));
                        }

                        var correction = new GlobalAutoCorrection(
                            TryScalarText(item.Get("typed"), out string typed) ? typed : null,
                            TryScalarText(item.Get("command"), out string command) ? command : null,
                            count
                        );

                        if (string.Equals(correction.Typed, correction.Command, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        int existing = _corrections.FindIndex(c =>
                            c.Typed == correction.Typed && c.Command == correction.Command
                        );

                        if (existing >= 0)
                        {
                            long total = (long)_corrections[existing].Count + correction.Count;
                            _corrections[existing] = new GlobalAutoCorrection(
                                correction.Typed,
                                correction.Command,
                                (int)Math.Min(int.MaxValue, total)
                            );
                        }
                        else
                        {
                            _corrections.Add(correction);
                        }
                    }
                    catch (Exception exception)
                        when (exception is ArgumentException
                            || exception is FormatException
                            || exception is OverflowException
                        )
                    {
                        GeometryHelperLog.Warn(
                            "GlobalSettings: a correction of "
                                + path
                                + " is not valid ("
                                + exception.Message.Split('\n')[0].Trim()
                                + "); it is left out."
                        );
                    }
                }
            }

            if (root.Get("recentFiles") is JsonArray recentFiles)
            {
                foreach (object entry in recentFiles)
                {
                    try
                    {
                        if (!(entry is JsonObject item))
                        {
                            throw new ArgumentException("A recent file must be an object.");
                        }

                        object pinnedRaw = item.Get("pinned");
                        bool isPinned = pinnedRaw is bool pinnedBool
                            ? pinnedBool
                            : TryScalarText(pinnedRaw, out string pinnedText)
                                && string.Equals(pinnedText, "true", StringComparison.OrdinalIgnoreCase);
                        var file = new GlobalRecentFile(
                            TryScalarText(item.Get("path"), out string filePath) ? filePath : null,
                            DateTime.Parse(
                                TryScalarText(item.Get("opened"), out string openedText) ? openedText : string.Empty,
                                CultureInfo.InvariantCulture,
                                DateTimeStyles.RoundtripKind
                            ),
                            isPinned
                        );

                        if (IndexOfRecent(file.Path) < 0)
                        {
                            _recent.Add(file);
                        }
                    }
                    catch (Exception exception) when (exception is ArgumentException || exception is FormatException)
                    {
                        GeometryHelperLog.Warn(
                            "GlobalSettings: a recent file of "
                                + path
                                + " is not valid ("
                                + exception.Message.Split('\n')[0].Trim()
                                + "); it is left out."
                        );
                    }
                }
            }

            OrderRecent();
            ReadFavorites(root, path);

            // The content types of Input Search Options: the list read whole, or left at its default with a Warn.
            if (root.ContainsKey("contentTypes"))
            {
                try
                {
                    if (!(root.Get("contentTypes") is JsonArray contentTypes))
                    {
                        throw new ArgumentException("contentTypes must be a list.");
                    }

                    ContentTypes = contentTypes
                        .Select(entry =>
                        {
                            if (!(entry is JsonObject item))
                            {
                                throw new ArgumentException("A content type must be an object.");
                            }

                            object searchRaw = item.Get("search");
                            bool isSearched = searchRaw is bool s
                                ? s
                                : !(
                                    TryScalarText(searchRaw, out string searchText)
                                    && string.Equals(searchText, "false", StringComparison.OrdinalIgnoreCase)
                                );
                            return new GlobalContentType(
                                TryScalarText(item.Get("name"), out string typeName) ? typeName : null,
                                isSearched
                            );
                        })
                        .ToList();
                }
                catch (ArgumentException exception)
                {
                    GeometryHelperLog.Warn(
                        "GlobalSettings: the content types of "
                            + path
                            + " are not valid ("
                            + exception.Message.Split('\n')[0].Trim()
                            + "); the default is kept."
                    );
                }
            }

            if (root.Get("recentCommands") is JsonArray recentCommands)
            {
                foreach (string raw in ScalarItems(recentCommands))
                {
                    string command = raw.Trim().ToUpperInvariant();

                    if (
                        command.Length > 0
                        && !_recentCommands.Contains(command)
                        && _recentCommands.Count < RecentCommandsKept
                    )
                    {
                        _recentCommands.Add(command);
                    }
                }
            }

            if (root.Get("recentSheetSets") is JsonArray recentSheetSets)
            {
                foreach (string raw in ScalarItems(recentSheetSets))
                {
                    string entry = raw.Trim();

                    if (
                        entry.Length > 0
                        && !_recentSheetSets.Exists(p => string.Equals(p, entry, StringComparison.OrdinalIgnoreCase))
                        && _recentSheetSets.Count < RecentSheetSetsKept
                    )
                    {
                        _recentSheetSets.Add(entry);
                    }
                }
            }

            if (root.Get("customPixelSizes") is JsonArray customPixelSizes)
            {
                foreach (object entry in customPixelSizes)
                {
                    string raw = TryScalarText(entry, out string scalar) ? scalar : null;
                    string[] sides = raw?.Split('x');

                    if (
                        sides != null
                        && sides.Length == 2
                        && int.TryParse(sides[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int width)
                        && int.TryParse(sides[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int height)
                        && width >= CadPaper.MinPixels
                        && width <= CadPaper.MaxPixels
                        && height >= CadPaper.MinPixels
                        && height <= CadPaper.MaxPixels
                    )
                    {
                        CadPaper size = CadPaper.Pixels(width, height);

                        if (
                            CadPaper.PixelSizes.Contains(size)
                            || _pixelSizes.Any(p => p.IsSameAs(size))
                            || _pixelSizes.Count >= CustomPixelSizesKept
                        )
                        {
                            continue;
                        }

                        _pixelSizes.Add(size);
                    }
                    else
                    {
                        GeometryHelperLog.Warn(
                            "GlobalSettings: the image size "
                                + (raw ?? "null")
                                + " of "
                                + path
                                + " is not valid; it is left out."
                        );
                    }
                }
            }
        }

        private static bool TryReadInt(object value, out int result)
        {
            switch (value)
            {
                case long l when l >= int.MinValue && l <= int.MaxValue:
                    result = (int)l;
                    return true;
                case int i:
                    result = i;
                    return true;
                case double d when d == Math.Floor(d) && d >= int.MinValue && d <= int.MaxValue:
                    result = (int)d;
                    return true;
                case string s:
                    return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out result);
                default:
                    result = 0;
                    return false;
            }
        }

        private static bool TryReadPositiveInt(object value, out int result) =>
            TryReadInt(value, out result) && result > 0;
    }
}
