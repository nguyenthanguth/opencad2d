using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using OpenCAD2D.Lisp;
using OpenCAD2D.Plugins;

namespace OpenCAD2D
{
    /// <summary>The AutoLISP of a document: the interpreter, the lines typed at the command line, the <c>c:</c> commands and <c>load</c>.</summary>
    public sealed partial class CadCommandSession
    {
        private LispInterpreter _lisp;

        /// <summary>Gets the AutoLISP interpreter if it has already been created for this session; null otherwise.</summary>
        internal LispInterpreter LispIfCreated => _lisp;

        // The text of a line of AutoLISP that waits for its closing parenthesis, and the prompt that asks for the rest; null else.
        private string _lispText;
        private string _lispPrompt;

        /// <summary>
        /// Gets the AutoLISP interpreter of this document, made on first use: what a routine defines is seen by this document
        /// alone. <c>load</c> searches <see cref="CadDocument.SupportFolders"/>, read each time the interpreter is asked for,
        /// then the program's <c>Lisps</c> folder (<see cref="CadSupportKind.Lisps"/>), and <c>rtos</c>, <c>angtos</c> and
        /// <c>angtof</c> take the document's LUNITS, LUPREC, AUNITS, AUPREC, ANGBASE, ANGDIR and DIMZIN.
        /// </summary>
        public LispInterpreter Lisp
        {
            get
            {
                if (_lisp == null)
                {
                    _lisp = new LispInterpreter
                    {
                        Variable = LispVariable,
                        EntryGuard = ThrowIfInEventHandler,
                        // On the owner thread, as every built-in that touches the session: the question a window shows
                        // must not wait for the owner while the owner waits for the evaluation.
                        MayLoad = path => (bool)_lisp.OnOwner(() => LoadSecurity.MayLoad(path)),
                        RefuseWritePath = path => (string)_lisp.OnOwner(() => RefuseLispWritePath(path)),
                        LegacyCodeSearch = () => LoadSecurity.LegacyCodeSearch,
                        IsTrusted = path => LoadSecurity.SecureLoad == 0 || LoadSecurity.IsTrusted(path),
                    };
                    LispDrawing.Register(_lisp, this);
                    Registry.LispExportChanged += TakeLispExport;

                    foreach (CadLispExport export in Registry.LispExports)
                    {
                        TakeLispExport(export, true);
                    }
                }

                _lisp.SupportFolders = LispSearchFolders();
                _lisp.EnvironmentStore = _lispEnvironment;
                return _lisp;
            }
        }

        /// <summary>
        /// The folders <c>load</c>, <c>findfile</c> and <c>load_dialog</c> search: the document's support folders, then the
        /// Lisps folder of the program where it exists and the user has not listed it already. It is added here and not to
        /// <see cref="CadDocument.SupportFolders"/>, so that the linetype and hatch pattern lookups do not see it.
        /// </summary>
        private IReadOnlyList<string> LispSearchFolders()
        {
            IReadOnlyList<string> own = Document.SupportFolders;
            IReadOnlyList<string> lisps = Document.SupportRoots.ExistingOf(CadSupportKind.Lisps);

            if (lisps.Count == 0 || own.Any(folder => SameFolder(folder, lisps[0])))
            {
                return own;
            }

            return own.Concat(lisps).ToList();
        }

        private static bool SameFolder(string a, string b)
        {
            try
            {
                return string.Equals(
                    Path.GetFullPath(a).TrimEnd('\\', '/'),
                    Path.GetFullPath(b).TrimEnd('\\', '/'),
                    StringComparison.OrdinalIgnoreCase
                );
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                return false;
            }
        }

        // A function of a tool came or went: the interpreter that is there binds its name, or gives it back.
        private void TakeLispExport(CadLispExport export, bool added)
        {
            if (added)
            {
                _lisp.AddToolFunction(export, args => export.Body(this, args));
            }
            else
            {
                _lisp.RemoveToolFunction(export);
            }
        }

        // Whether a name typed runs a c: command. One a tool gives is there before the interpreter has been asked for.
        private bool IsLispCommand(string name)
        {
            if (_lisp == null)
            {
                foreach (CadLispExport export in Registry.LispExports)
                {
                    if (string.Equals(export.Name, "c:" + name, StringComparison.OrdinalIgnoreCase))
                    {
                        _ = Lisp;
                        break;
                    }
                }
            }

            return _lisp != null && _lisp.IsCommand(name);
        }

        private string RefuseLispWritePath(string path)
        {
            if (!Document.IsDryRun || !Document.HasFile || string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            string full;

            try
            {
                full = Path.GetFullPath(path);
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                return null;
            }

            if (CadPaths.CompareFiles(Document.FileName, full) == CadFileComparison.Different)
            {
                return null;
            }

            Document.RefuseIfDryRun(out string refused);
            return refused;
        }

        private LispEnvironment _lispEnvironment = new LispEnvironment();

        /// <summary>
        /// Gets or sets where <c>setenv</c> and <c>setcfg</c> of this session's routines keep their values. A session of the
        /// library has a store of its own in memory; the window gives all its sessions one shared store, which it loads from the
        /// Global settings and saves back at each change, so that what a routine sets is there in the next drawing and the next
        /// run, as AutoCAD keeps it in the registry.
        /// </summary>
        /// <exception cref="ArgumentNullException">Thrown when set to null.</exception>
        internal LispEnvironment LispEnvironment
        {
            get => _lispEnvironment;
            set => _lispEnvironment = value ?? throw new ArgumentNullException(nameof(value));
        }

        private CadLoadSecurity _loadSecurity = new CadLoadSecurity { SecureLoad = 0 };

        /// <summary>
        /// Gets or sets the gate every file of code this session loads goes through: SECURELOAD, TRUSTEDPATHS and
        /// LEGACYCODESEARCH, which the variables of those names read and set. A session of the library has an instance of its
        /// own at SECURELOAD 0, so what it loads is as it was before the gate; the window gives all its sessions one shared
        /// instance made from the Global settings. <c>load</c> and what is built on it (APPLOAD, the startup files) ask it for
        /// each file, and <c>findfile</c> and <c>load_dialog</c> ask it where to look.
        /// </summary>
        /// <exception cref="ArgumentNullException">Thrown when set to null.</exception>
        public CadLoadSecurity LoadSecurity
        {
            get => _loadSecurity;
            set => _loadSecurity = value ?? throw new ArgumentNullException(nameof(value));
        }

        private object LispVariable(string name)
        {
            switch (name)
            {
                case "LUNITS":
                    return Document.Database.Lunits;
                case "LUPREC":
                    return Document.Database.Luprec;
                case "AUNITS":
                    return Document.Database.Aunits;
                case "AUPREC":
                    return Document.Database.Auprec;
                case "ANGBASE":
                    return Document.Database.Angbase;
                case "ANGDIR":
                    return Document.Database.Angdir ? 1 : 0;
                case "DIMZIN":
                    return Document.Database.Dimzin;
                case "UNITMODE":
                    return Document.Database.Unitmode;
                default:
                    return null;
            }
        }

        /// <summary>
        /// Gets whether text typed at the command line is AutoLISP: a line of it waits for more, or the text starts with
        /// <c>(</c>, a form, or <c>!</c>, the value of a variable. A bare word or number at the Command prompt is a command.
        /// While a routine waits for an answer, or for a command it started, nothing is AutoLISP: AutoCAD does not run LISP
        /// inside LISP, and the text goes to the prompt as typed.
        /// </summary>
        /// <param name="line">The text typed.</param>
        /// <returns>True when <see cref="Feed(string)"/> takes it as AutoLISP.</returns>
        public bool IsLispInput(string line)
        {
            if (IsLispWaiting)
            {
                return false;
            }

            if (_lispText != null)
            {
                return true;
            }

            string typed = line?.TrimStart();
            return !string.IsNullOrEmpty(typed) && (typed[0] == '(' || typed[0] == '!');
        }

        /// <summary>Gets the names of the commands AutoLISP routines defined with <c>defun c:name</c>, without <c>c:</c>, sorted by ordinal comparison; empty where no AutoLISP has run.</summary>
        public IReadOnlyList<string> LispCommandNames =>
            _lisp != null ? _lisp.CommandNames : (IReadOnlyList<string>)Array.Empty<string>();

        /// <summary>Gets the AutoLISP files loaded into this document, as full paths in the order they were first loaded (<see cref="LispInterpreter.LoadedFiles"/>): by <see cref="LoadLisp"/>, by <c>(load)</c> and by the startup files; empty where no AutoLISP has run.</summary>
        public IReadOnlyList<string> LoadedLispFiles =>
            _lisp != null ? _lisp.LoadedFiles : (IReadOnlyList<string>)Array.Empty<string>();

        /// <summary>Gets the commands a loaded AutoLISP file defined, without <c>c:</c>, in the order it defined them (<see cref="LispInterpreter.CommandsOf"/>); empty for a file that defined none or was not loaded.</summary>
        /// <param name="path">The file's full path.</param>
        internal IReadOnlyList<string> LispCommandsOf(string path) =>
            _lisp != null ? _lisp.CommandsOf(path) : Array.Empty<string>();

        /// <summary>Gets the files whose load failed after they had defined a command (<see cref="LispInterpreter.FailedFiles"/>), as full paths in the order they failed; their commands stay bound, and <see cref="LispCommandsOf"/> lists them.</summary>
        internal IReadOnlyList<string> FailedLispFiles =>
            _lisp != null ? _lisp.FailedFiles : (IReadOnlyList<string>)Array.Empty<string>();

        /// <summary>Unloads an AutoLISP file as far as AutoLISP can (<see cref="LispInterpreter.UnloadFile"/>): it leaves <see cref="LoadedLispFiles"/> and its <c>c:</c> commands are unbound.</summary>
        /// <param name="path">The file's full path.</param>
        /// <returns>True when the file was loaded.</returns>
        internal bool UnloadLisp(string path) => _lisp != null && _lisp.UnloadFile(path);

        /// <summary>
        /// Loads an AutoLISP file as APPLOAD does: the lines the file wrote, then <c>name.lsp successfully loaded.</c>, or the
        /// <c>; error:</c> line an error gave, which leaves what the file ran before it.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <returns>False where the load failed.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        public bool LoadLisp(string path)
        {
            ThrowIfInEventHandler(nameof(LoadLisp));

            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            // Where the file waits for the user the line comes when it is done; a load asked while a routine waits is refused.
            LispResult result = RunHosted(
                () =>
                {
                    RaiseLispStarts("(load \"" + path.Replace("\\", "\\\\") + "\")"); // not translated: AutoLISP, or what an entsel routine is asked
                    Document.EnsureReferenceStyles();
                    return Lisp.Load(path);
                },
                done =>
                {
                    if (!done.Failed)
                    {
                        Write(CadTexts.Format("cmd.lisp.successfully-loaded", Path.GetFileName(path)));
                    }

                    RaiseLispEnds(done);
                }
            );

            Changed();
            return !result.Failed;
        }

        /// <summary>
        /// Writes what AutoLISP wrote, a line of the history for each line of it, a blank one where it wrote nothing between two
        /// new lines; nothing where it wrote nothing. The text a command of the routine left on its last line, the Command
        /// prompt or the prompt it asks, starts the first line (<c>Command: done7</c>, <c>Specify next point or [Undo]: nil</c>).
        /// A line the routine left open, text with no new line after it, is continued: what it writes next goes on the same line
        /// (<c>Type: abc</c> from a <c>princ</c> of each key a <c>grread</c> loop reads), and the next command's echo and the next
        /// get function's prompt and answer do (<see cref="WriteOnOpenLine"/>).
        /// </summary>
        internal void WriteLisp(string output)
        {
            string open = _lispPrefix;
            _lispPrefix = null;

            if (string.IsNullOrEmpty(output))
            {
                return;
            }

            string[] lines = output.Split('\n');
            bool prompted = false;

            if (open != null)
            {
                lines[0] = CadTexts.Join(open, lines[0]);
                prompted = HasLispCommand && open == Prompt.Text + " ";
            }

            // The line the routine left open goes on with the first line; a prompt the session held has taken its place.
            int from = open == null && ContinueOpenLine(lines[0]) ? 1 : 0;

            // A new line that ends the text ends the prompt's line, with no blank line after it (AutoCAD 2021, c56).
            int count =
                prompted && lines.Length > 1 && lines[lines.Length - 1].Length == 0 ? lines.Length - 1 : lines.Length;

            for (int i = from; i < count; i++)
            {
                Write(lines[i]);
            }

            if (prompted)
            {
                _shownPrompt = Prompt;
            }

            // The last piece has no new line after it: the line stays open for what is written next.
            _openLine = Quiet || lines[lines.Length - 1].Length == 0 ? -1 : _history.Count - 1;
        }

        /// <summary>
        /// Writes what waits to open the routine's next text, the Command prompt or the prompt of its command, as a line a get
        /// function's prompt goes on (<c>Specify first point: PA: 30,1</c>, <c>Command: P1: 7,7</c>).
        /// </summary>
        private void WriteHeldPrompt()
        {
            string held = _lispPrefix;
            _lispPrefix = null;
            bool prompted = HasLispCommand && held == Prompt.Text + " ";
            Write(held);

            if (!Quiet)
            {
                _openLine = _history.Count - 1;

                if (prompted)
                {
                    _shownPrompt = Prompt;
                }
            }
        }

        // The history line a routine's text left open, with no new line after it, so that what is written next goes on it, as in
        // AutoCAD's console (Aq: x, Type: abc, A_.LINE); -1 for none. It is the last line while open, so any line written after it
        // closes it, and the start of an evaluation forgets it.
        private int _openLine = -1;

        // The first line of the history that was added to or taken back after it was written, int.MaxValue for none: a window
        // that shows the history has the shorter line, or the line taken back, and takes what the history has now
        // (TakeHistoryExtension).
        private int _extendedFrom = int.MaxValue;

        /// <summary>
        /// Takes lines back out of the history, as the echo and prompt lines of a command are that CMDECHO 0 hides, and tells a
        /// window that follows the history, which may have copied them already, to take them back too (<see cref="TakeHistoryExtension"/>).
        /// </summary>
        /// <param name="index">The index of the first line.</param>
        /// <param name="count">How many.</param>
        private void TakeBackHistory(int index, int count)
        {
            _extendedFrom = Math.Min(_extendedFrom, index);
            _history.RemoveRange(index, count);
        }

        /// <summary>Gets whether the owner thread is actively running LISP work right now (false while waiting for user input).</summary>
        internal bool IsPumpingLisp => _lisp != null && _lisp.IsPumping;

        /// <summary>Whether the last line of the history is one a routine left open.</summary>
        private bool HasOpenLine => _openLine >= 0 && _openLine == _history.Count - 1;

        /// <summary>Adds text to the line a routine left open, and closes it where <paramref name="closes"/>; false where no line is open.</summary>
        private bool ContinueOpenLine(string text, bool closes = false)
        {
            if (!HasOpenLine)
            {
                _openLine = -1;
                return false;
            }

            if (text.Length > 0)
            {
                _history[_openLine] = CadTexts.Keep(CadTexts.Join(_history[_openLine], text));
                _extendedFrom = Math.Min(_extendedFrom, _openLine);
            }

            if (closes)
            {
                _openLine = -1;
            }

            return true;
        }

        /// <summary>
        /// Writes a line as <see cref="Write"/> does, but on the line a routine left open where there is one, which AutoCAD does
        /// for the echo of a command (<c>A_.LINE</c>) and for the answer to a get function's prompt (<c>Aq: x</c>): the line is
        /// then closed.
        /// </summary>
        /// <param name="line">The text of the line.</param>
        private void WriteOnOpenLine(string line)
        {
            if (!Quiet && ContinueOpenLine(line ?? string.Empty, closes: true))
            {
                return;
            }

            Write(line);
        }

        /// <summary>
        /// Writes a line as <see cref="Write"/> does, but on the line of the echo of the command a routine started with
        /// <c>command</c> where its echo is written, as AutoCAD does for the names U writes (<c>_.U CIRCLE</c>, AutoCAD 2021, L9
        /// rows M1-b u6 and u7).
        /// </summary>
        /// <param name="line">The text of the line.</param>
        internal void WriteOnEchoLine(string line)
        {
            if (RunsForLisp && CommandEchoOn && !PromptsMuted && !Quiet && _history.Count > 0)
            {
                _history[_history.Count - 1] = CadTexts.Keep(CadTexts.Join(_history[_history.Count - 1], " ", line));
                _extendedFrom = Math.Min(_extendedFrom, _history.Count - 1);
                return;
            }

            Write(line);
        }

        /// <summary>
        /// Tells a window that follows the history which lines it already has were made longer or taken back since, once: the
        /// first of them. A line of the history is made longer where the text of a routine is continued (<see cref="WriteLisp"/>),
        /// and lines are taken back where CMDECHO 0 hides the echo of a command that was written.
        /// </summary>
        /// <param name="index">The index of the first line made longer or taken back.</param>
        /// <returns>False where no line was.</returns>
        internal bool TakeHistoryExtension(out int index)
        {
            index = _extendedFrom;
            _extendedFrom = int.MaxValue;
            return index != int.MaxValue;
        }

        /// <summary>
        /// Runs the function of a <c>defun c:name</c> when its name is typed: the session keeps the evaluation, and where the
        /// routine waits for the user its prompts are asked as commands of their own, until the routine ends. The command is
        /// the one Enter runs again, and the undo step of what the routine changes outside a command is named after it.
        /// </summary>
        private void StartLispCommand(string name)
        {
            LastCommandName = name.ToUpperInvariant();
            _lispStep = false;
            _lispStepName = LastCommandName;
            _routineName = LastCommandName;
            _routineCommands = 0;
            _lispAnswers = false;
            _lispPrefix = null;
            RaiseLispStarts("(C:" + name.ToUpperInvariant() + ")");
            Document.EnsureReferenceStyles();
            LispContinue(Lisp.RunCommand(name), done =>
            {
                if (_routineCommands == 0)
                {
                    _namesNextStep = name.ToUpperInvariant();
                }

                _routineName = null;
                LastOutcome = CadCommandOutcome.Completed;
                RaiseLispEnds(done);
            });
            Changed();
        }

        /// <summary>
        /// Takes a line of AutoLISP typed at the command line: a form, or <c>!</c> and the symbol or form whose value is
        /// written. With a parenthesis or a string left open the line waits for the rest under the prompt <c>(_&gt;</c>, each
        /// parenthesis open one more <c>(</c> and a string open a <c>"</c>. At the Command prompt the value is written after the
        /// output; at the prompt of a command it answers the prompt too: a list of two or three numbers as a point, a number
        /// or a string as typed; nil and the rest ask again.
        /// </summary>
        private bool FeedLisp(string text)
        {
            bool continuing = _lispText != null;
            string asked = continuing ? _lispPrompt : (Prompt == null ? CommandWord : Prompt.Text);
            string source = continuing ? _lispText + "\n" + text : text.TrimStart();
            string echo = CadTexts.Join(asked, " ", continuing ? text.TrimEnd() : text.Trim());
            int open = LispInterpreter.OpenParens(source, out bool inString);
            Write(echo);

            if (open > 0 || inString)
            {
                _lispText = source;
                _lispPrompt = new string('(', open) + (inString ? "\"" : string.Empty) + "_>";
                Changed();
                return true;
            }

            _lispText = null;
            _lispPrompt = null;
            _lispStep = false;
            _lispStepName = null;
            _lispPrefix = null;

            // A form typed at the prompt of a command: its value answers that command, unless the form ran commands of its own.
            bool atPrompt = Prompt != null;
            CadCommand interrupted = Current;
            _lispAnswers = atPrompt;
            _lispTyped = atPrompt;
            RaiseLispStarts(source);
            Document.EnsureReferenceStyles();
            LispResult result = Lisp.Run(source[0] == '!' ? source.Substring(1) : source);
            _lispTyped = false;

            // A routine that waits for the user is asked as a command of its own; the line is over when it is.
            LispContinue(result, RaiseLispEnds);

            if (result.IsWaiting)
            {
                return true;
            }

            Changed();

            if (!atPrompt || Prompt == null || !ReferenceEquals(Current, interrupted))
            {
                return !result.Failed;
            }

            // At the prompt of a command the value answers it, with no echo of its own: the line above was the echo.
            bool took = !result.Failed && FeedLispAnswer(result.Value);
            FlushDeferredLispNoticesAfterPrompt();
            return took;
        }

        /// <summary>
        /// Feeds the value of an AutoLISP form typed at a prompt back to that prompt: a selection set or entity name at a
        /// selection/entity prompt (as AutoCAD 2021 feeds <c>(ssget)</c> or <c>(entlast)</c> back into <c>Select objects:</c>),
        /// otherwise text/numbers/points through <see cref="LispAnswer"/>.
        /// </summary>
        private bool FeedLispAnswer(object value)
        {
            if (value is LispSelectionSet set)
            {
                List<string> live = LiveHandles(set);

                // AutoCAD 2021 (offset_order.log): a selection set at a single-object prompt takes its last entity.
                if (Prompt?.Kind == CadPromptKind.Entity && live.Count > 1)
                {
                    live = new List<string> { live[live.Count - 1] };
                }

                return FeedLispSelection(live);
            }

            if (value is LispEntityName name)
            {
                return FeedLispSelection(new[] { name.Handle });
            }

            string answer = LispAnswer(value);
            return answer != null && Refeed(answer);
        }

        // Whether the selection being fed is the value of a form typed at the prompt: AutoCAD 2021 leaves the objects of
        // another space out of it, as out of what (command) gives.
        private bool _fedValue;

        /// <summary>Feeds a selection set or entity name returned by an AutoLISP form without duplicating the prompt line already echoed.</summary>
        private bool FeedLispSelection(IEnumerable<string> handles)
        {
            string promptText = Prompt?.Text;
            int mark = _history.Count;
            bool took;
            _fedValue = true;

            try
            {
                took = FeedSelection(handles);
            }
            finally
            {
                _fedValue = false;
            }

            if (promptText != null && _history.Count > mark && _history[mark] == promptText)
            {
                TakeBackHistory(mark, 1);
            }

            return took;
        }

        /// <summary>The text a prompt is answered with by a value of AutoLISP: <c>x,y</c> or <c>x,y,z</c> for a list of two or three numbers, a number as it is, a string as it is; null for nil and the rest.</summary>
        private static string LispAnswer(object value)
        {
            if (value is string text)
            {
                return text;
            }

            if (value is int || value is double)
            {
                return LispNumber(value);
            }

            var parts = new List<string>();
            object cell = value;

            while (cell is LispCons item)
            {
                if (!(item.Car is int || item.Car is double))
                {
                    return null;
                }

                parts.Add(LispCoordinate(item.Car));
                cell = item.Cdr;
            }

            return cell == null && (parts.Count == 2 || parts.Count == 3) ? string.Join(",", parts) : null;
        }

        private static string LispNumber(object number) =>
            number is int whole
                ? whole.ToString(CultureInfo.InvariantCulture)
                : ((double)number).ToString("R", CultureInfo.InvariantCulture);

        /// <summary>
        /// A coordinate of a point a routine gave, in digits where its exponent is past 99: a point is not typed text in AutoCAD, so
        /// <c>(command "_.LINE" '(0 0) '(1e100 0))</c> draws, where the text 1E+100 is refused as typed text is.
        /// </summary>
        private static string LispCoordinate(object number) =>
            number is double real && Guard.IsFinite(real) && !CadUnits.TryReal(LispNumber(real), out _)
                ? CadSystemVariable.RoundTripPlain(real)
                : LispNumber(number);

        /// <summary>Enter with a line of AutoLISP waiting: the new line is part of its text, which a string keeps; the prompt is written again.</summary>
        private void EnterLisp()
        {
            _lispText += "\n";
            Write(_lispPrompt);
            Changed();
        }

        /// <summary>
        /// Esc with a line of AutoLISP waiting: the text is dropped, <c>*Cancel*</c> written after its prompt, and the error
        /// <c>Function cancelled</c> reported as AutoCAD 2021 reports it: the <c>*error*</c> function is called with it where
        /// the routine defined one, else <c>; error: Function cancelled</c> is written.
        /// </summary>
        private void CancelLisp()
        {
            Write(CadTexts.Join(_lispPrompt, " ", CadTexts.Get("cmd.common.cancel")));
            _lispText = null;
            _lispPrompt = null;

            if (!Lisp.HasErrorHandler)
            {
                Write(CadTexts.Get("cmd.lisp.error-function-cancelled"));
            }
            else
            {
                RunHosted(() => Lisp.Run("(progn (*error* \"Function cancelled\") (princ))")); // not translated: AutoLISP, or what an entsel routine is asked
            }

            Changed();
        }
    }
}
