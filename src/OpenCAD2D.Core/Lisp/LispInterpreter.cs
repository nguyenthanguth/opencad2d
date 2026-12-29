using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// An AutoLISP interpreter that answers as AutoCAD 2021 does: the same values printed the same way, the same error
    /// messages, <c>defun</c> and <c>c:</c> commands, <c>*error*</c>, <c>load</c>. A tree walker with dynamic scoping: a
    /// symbol has one value cell, a function's arguments and locals are bound by saving what the cell held and putting it
    /// back when the function returns, and the special forms (<c>if</c>, <c>setq</c>, <c>defun</c>) are values of their
    /// symbols like any other function. Integers are 32 bits and wrap, as in AutoCAD.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each document has an interpreter of its own, and nothing it defines is seen by another. Each call of
    /// <see cref="Run"/>, <see cref="RunCommand"/> or <see cref="Load"/> is evaluated on a new background thread with a stack
    /// of 256 MB while the caller waits, so that a routine that recurses deeply cannot take the host down: user functions
    /// nested past 20 000 deep give the hard error <c>internal stack limit reached (simulated)</c>, which neither
    /// <c>*error*</c> nor <c>vl-catch-all-apply</c> sees. The two threads never run together: the evaluating thread hands
    /// the caller's thread whatever touches a document, and a routine that waits for the user (the get functions of a
    /// <see cref="CadCommandSession"/>) gives control back to the caller until it is answered. A call made while an
    /// evaluation goes on or waits is refused with <c>Can't reenter LISP.</c>.
    /// </para>
    /// <para>
    /// A function of a later stage (<c>command</c>, <c>ssget</c>, <c>vla-</c>, <c>vlax-</c>) is not defined, and calling it
    /// gives <c>no function definition: NAME</c>, as AutoCAD does for a function it does not have.
    /// </para>
    /// </remarks>
    public sealed partial class LispInterpreter
    {
        private const int MaxDepth = 20000;
        private const int StackSize = 256 * 1024 * 1024;

        private readonly Dictionary<string, LispSymbol> _symbols = new Dictionary<string, LispSymbol>(
            StringComparer.Ordinal
        );
        private readonly Dictionary<LispSymbol, object> _defined = new Dictionary<LispSymbol, object>();
        private readonly StringBuilder _output = new StringBuilder();
        private readonly LispSymbol _true;
        private readonly LispSymbol _empty;
        private readonly LispSymbol _quote;
        private readonly LispSymbol _quoteLower;
        private readonly LispSymbol _lambda;
        private readonly LispSymbol _error;
        private LispBuiltin _quoteFunction;
        private IReadOnlyList<string> _supportFolders = Array.Empty<string>();
        private readonly List<string> _loadedFiles = new List<string>();
        private readonly Dictionary<string, List<string>> _fileCommands = new Dictionary<string, List<string>>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly List<string> _failedFiles = new List<string>();
        private List<string> _defining;
        private int _depth;

        /// <summary>Makes an interpreter with the functions of the core language and nothing defined by a program.</summary>
        public LispInterpreter()
        {
            _true = Intern("T");
            _true.Value = _true;
            _empty = new LispSymbol("");
            _quote = Intern("QUOTE");
            _quoteLower = new LispSymbol("quote");
            _lambda = Intern("LAMBDA");
            _error = Intern("*ERROR*");
            Intern("PI").Value = Math.PI;

            RegisterSpecialForms();
            RegisterLists();
            RegisterNumbers();
            RegisterStrings();
            RegisterOutput();
            RegisterErrors();
            RegisterMisc();
            RegisterUnits();
            RegisterNamespaces();
            RegisterRegistry();
            RegisterCom();
            RegisterEnvironment();
            RegisterAutoCadOnly();
            RegisterAutoload();
            RegisterMenus();
            DefineToolFunctions();
            LispApplication.Register(this);
        }

        /// <summary>
        /// Wires in the functions that read the drawing's unit settings (<c>rtos</c>, <c>angtos</c>, <c>distof</c>,
        /// <c>angtof</c>); implemented where those functions are.
        /// </summary>
        partial void RegisterUnits();

        /// <summary>
        /// The folders <c>load</c> searches for a file given without a folder, in order: the support file search path. Empty
        /// by default, and null is taken as empty. The folder of the drawing is not searched, as in AutoCAD.
        /// </summary>
        public IReadOnlyList<string> SupportFolders
        {
            get => _supportFolders;
            set => _supportFolders = value ?? Array.Empty<string>();
        }

        /// <summary>
        /// Says whether a file found for <c>load</c> may be loaded (<see cref="CadLoadSecurity.MayLoad(string)"/>); it gets the file's full
        /// path. Null, as it is until set, lets every file load. A file it refuses is the error <c>File load canceled: name</c>
        /// where the name given had a folder, and is passed over in a search where it had none.
        /// </summary>
        internal Func<string, bool> MayLoad { get; set; }

        /// <summary>
        /// Says whether a file path may be written, renamed or deleted by AutoLISP (<c>open</c> in write/append mode,
        /// <c>vl-file-copy</c>, <c>vl-file-rename</c>, <c>vl-file-delete</c>). Returns null when allowed, or the refusal
        /// message to raise as a <see cref="LispException"/> when refused (for example when targeting the open drawing
        /// during a dry run).
        /// </summary>
        internal Func<string, string> RefuseWritePath { get; set; }

        /// <summary>
        /// Says whether a search for a file of code looks in the current folder and the folder of the drawing too
        /// (<see cref="CadLoadSecurity.LegacyCodeSearch"/>). Null, as it is until set, is no.
        /// </summary>
        internal Func<bool> LegacyCodeSearch { get; set; }

        /// <summary>
        /// Gets the files this interpreter has loaded, as full paths in the order they were first loaded: the files of
        /// <see cref="Load"/> and of <c>(load)</c> that were read to their end, which includes the startup files and what
        /// one file loads from another. A file whose load failed, from a missing file to an error inside it, is not in the
        /// list, and a file loaded twice is listed once. Empty until a file has been loaded.
        /// </summary>
        public IReadOnlyList<string> LoadedFiles => _loadedFiles.AsReadOnly();

        /// <summary>
        /// Gets the commands a file defined with <c>defun c:name</c> while it loaded, without <c>C:</c>, in the order they were
        /// defined, each once: those bound for the first time and those bound again. A file that defined none, or that was never
        /// loaded, has an empty list; one that failed half way lists the commands it defined before the error
        /// (<see cref="FailedFiles"/>). A file loaded again drops the commands it no longer defines: they are unbound, unless
        /// another file defines them. A command defined by a file this one loaded counts for that file, not for this one.
        /// </summary>
        /// <param name="path">The file's full path, in either case.</param>
        /// <returns>The names.</returns>
        internal IReadOnlyList<string> CommandsOf(string path) =>
            path != null && _fileCommands.TryGetValue(path, out List<string> names)
                ? names.AsReadOnly()
                : (IReadOnlyList<string>)Array.Empty<string>();

        /// <summary>
        /// Forgets a loaded file as far as AutoLISP can: it leaves <see cref="LoadedFiles"/> and the <c>c:</c> commands it defined
        /// are unbound, so that typing one is an unknown command. A command another loaded file defined as well stays, and so
        /// does every other function the file defined, as in AutoCAD, which cannot unload a file.
        /// </summary>
        /// <param name="path">The file's full path, in either case.</param>
        /// <returns>True when the file was loaded, or had failed half way after defining a command.</returns>
        internal bool UnloadFile(string path)
        {
            int index =
                path == null
                    ? -1
                    : _loadedFiles.FindIndex(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase));

            string file = null;

            if (index >= 0)
            {
                file = _loadedFiles[index];
                _loadedFiles.RemoveAt(index);
            }
            else if (path != null)
            {
                file = _failedFiles.Find(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase));
            }

            if (file == null)
            {
                return false;
            }

            _failedFiles.Remove(file);

            if (_fileCommands.TryGetValue(file, out List<string> names))
            {
                _fileCommands.Remove(file);
                UnbindCommands(names);
            }

            return true;
        }

        /// <summary>
        /// Gets the files whose load failed after they had defined a command with <c>defun c:name</c>, as full paths in the order
        /// they failed: they are not in <see cref="LoadedFiles"/>, yet the commands they defined before the error stay bound, and
        /// <see cref="CommandsOf"/> lists them, so that a window can show the file and <see cref="UnloadFile"/> can take them away.
        /// A file that loads to its end later, or is unloaded, leaves the list.
        /// </summary>
        internal IReadOnlyList<string> FailedFiles => _failedFiles.AsReadOnly();

        /// <summary>Unbinds the <c>c:</c> commands named, except those another file's list still holds.</summary>
        private void UnbindCommands(IEnumerable<string> names)
        {
            foreach (string name in names)
            {
                if (_fileCommands.Values.Any(other => other.Contains(name)))
                {
                    continue;
                }

                if (_symbols.TryGetValue("C:" + name, out LispSymbol symbol))
                {
                    symbol.Value = null;
                    _defined.Remove(symbol);
                }
            }
        }

        /// <summary>
        /// Reads a setting of the drawing by its name (<c>LUNITS</c>, <c>LUPREC</c>, <c>AUNITS</c>, <c>AUPREC</c>,
        /// <c>DIMZIN</c>), the way <c>rtos</c> and <c>angtos</c> take their defaults. When it is null, or gives null for a name,
        /// the defaults of a blank drawing apply: 2, 4, 0, 0 and 0.
        /// </summary>
        public Func<string, object> Variable { get; set; }

        /// <summary>
        /// Called with the member's name (<c>Lisp.Run</c>) before <see cref="Run"/>, <see cref="RunCommand"/> and <see cref="Load"/>
        /// evaluate anything, so that the document's command line can refuse a call made from the handler of one of its events
        /// (by throwing); null for none. It is not called for the callbacks of reactors, which the command line runs itself.
        /// </summary>
        internal Action<string> EntryGuard { get; set; }

        /// <summary>
        /// Reads and evaluates every form of the text, one after the other, and stops at the first error.
        /// </summary>
        /// <param name="text">AutoLISP text: one expression typed at the command line, or several.</param>
        /// <returns>The value of the last form and the command-line text it made.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the text is null.</exception>
        public LispResult Run(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            EntryGuard?.Invoke("Lisp.Run");
            return RunText(text, echo: true);
        }

        /// <summary>Runs forms as <see cref="Run(string)"/> does, the value written after the output only where asked.</summary>
        internal LispResult RunText(string text, bool echo) =>
            Execute(
                () =>
                {
                    var reader = new LispReader(text, Intern, _quote);
                    object last = null;

                    while (reader.TryRead(out object form))
                    {
                        last = Eval(form);
                    }

                    return last;
                },
                echo
            );

        /// <summary>
        /// Runs the command <c>C:NAME</c> with no arguments, as the command line does when its name is typed. A function that
        /// takes arguments gives <c>too few arguments</c>.
        /// </summary>
        /// <param name="name">The name without <c>C:</c>, in either case.</param>
        /// <returns>The value and the command-line text, as for <see cref="Run"/>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        public LispResult RunCommand(string name)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            EntryGuard?.Invoke("Lisp.RunCommand");
            return Execute(() => Eval(new LispCons(Intern("C:" + name.ToUpperInvariant()), null)));
        }

        /// <summary>
        /// Loads a file as <c>(load path)</c> does: a rooted name is that file, any other (a bare name, or one with a relative
        /// folder such as <c>Sub/x</c> or <c>./x.lsp</c>) is looked for in the <see cref="SupportFolders"/> in order, and
        /// <c>.lsp</c> is added to a name with no extension. The forms are read and
        /// evaluated one at a time, so an error leaves what ran before it.
        /// </summary>
        /// <param name="path">The file name as the program writes it.</param>
        /// <param name="onFailure">What to return when the file is not found; null for none, which makes it an error: <c>LOAD failed: "name"</c>.</param>
        /// <returns>The value of the last form in the file, and what the forms wrote; the value is not written after it, as
        /// <c>(load)</c> typed at the command line writes it, since the caller (APPLOAD, the startup files) writes its own
        /// line. A <c>.fas</c> or <c>.vlx</c> file is refused.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        public LispResult Load(string path, object onFailure = null)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            EntryGuard?.Invoke("Lisp.Load");
            return Execute(() => LoadFile(path, onFailure != null, onFailure), echo: false);
        }

        /// <summary>Reads the first form of the text, as <c>(read text)</c> does.</summary>
        /// <param name="text">The text.</param>
        /// <returns>The form: a list, a symbol, a number, a string; null for nil or for text with nothing in it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the text is null.</exception>
        /// <exception cref="LispException">Thrown for a reader error: <c>malformed list on input</c>, <c>extra right paren on input</c>, and the others of AutoCAD.</exception>
        public object Read(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            new LispReader(text, Intern, _quote).TryRead(out object form);
            return form;
        }

        /// <summary>Gets the value of a symbol.</summary>
        /// <param name="name">The name, in either case.</param>
        /// <returns>The value: an int, a double, a string, a <see cref="LispSymbol"/>, a <see cref="LispCons"/> list, a <see cref="LispFunction"/>; null for nil or a symbol with no value.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        public object GetValue(string name)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            return _symbols.TryGetValue(name.ToUpperInvariant(), out LispSymbol symbol) ? symbol.Value : null;
        }

        /// <summary>Sets the value of a symbol, making the symbol if there is none of that name.</summary>
        /// <param name="name">The name, in either case.</param>
        /// <param name="value">The value, of the kinds <see cref="GetValue"/> gives; null for nil.</param>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        public void SetValue(string name, object value)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            Intern(name.ToUpperInvariant()).Value = value;
        }

        /// <summary>Tells whether <c>C:NAME</c> is a command: bound by <c>defun</c> or <c>defun-q</c>, which a <c>setq</c> of a lambda to <c>c:name</c> is not.</summary>
        /// <param name="name">The name without <c>C:</c>, in either case.</param>
        /// <returns>True when typing the name at the command line runs a function.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        public bool IsCommand(string name)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            return _symbols.TryGetValue("C:" + name.ToUpperInvariant(), out LispSymbol symbol) && IsDefined(symbol);
        }

        /// <summary>The names of the commands the program defined, without <c>C:</c>, sorted by ordinal comparison.</summary>
        public IReadOnlyList<string> CommandNames
        {
            get
            {
                var names = new List<string>();

                foreach (LispSymbol symbol in _defined.Keys)
                {
                    if (symbol.Name.StartsWith("C:", StringComparison.Ordinal) && IsDefined(symbol))
                    {
                        names.Add(symbol.Name.Substring(2));
                    }
                }

                names.Sort(StringComparer.Ordinal);
                return names;
            }
        }

        /// <summary>Writes a value as <c>prin1</c> (quoted) or <c>princ</c> does.</summary>
        /// <param name="value">The value: nil is null.</param>
        /// <param name="quoted">True for <c>prin1</c>, which writes a string in quotes with its escapes; false for <c>princ</c>, which writes it as it is.</param>
        /// <returns>The text: <c>1.0</c>, <c>"a\nb"</c>, <c>(1 . 2)</c>, <c>#&lt;SUBR @000001d38254e2a0 CAR&gt;</c>.</returns>
        public static string Print(object value, bool quoted) => LispPrinter.Print(value, quoted);

        /// <summary>
        /// Counts the parentheses still open in text typed so far, to tell the command line whether to wait for more with its
        /// <c>(_&gt;</c> prompt. Parentheses in strings and comments are not counted.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <param name="inString">True when the text ends inside a string, which the prompt shows as <c>("_&gt;</c>.</param>
        /// <returns>The number of <c>(</c> still open, or a negative number once a <c>)</c> had no <c>(</c>.</returns>
        public static int OpenParens(string text, out bool inString)
        {
            inString = false;
            int depth = 0;

            if (text == null)
            {
                return 0;
            }

            int i = 0;

            while (i < text.Length)
            {
                char c = text[i];

                if (inString)
                {
                    if (c == '\\')
                    {
                        i++;
                    }
                    else if (c == '"')
                    {
                        inString = false;
                    }
                }
                else if (c == '"')
                {
                    inString = true;
                }
                else if (c == ';')
                {
                    i = LispReader.SkipComment(text, i) - 1;
                }
                else if (c == '(')
                {
                    depth++;
                }
                else if (c == ')')
                {
                    depth--;

                    if (depth < 0)
                    {
                        return -1;
                    }
                }

                i++;
            }

            return depth;
        }

        #region Symbols and definitions

        /// <summary>Gets the symbol of an upper-case name, making it when there is none.</summary>
        /// <param name="name">The name, already in upper case.</param>
        /// <returns>The symbol.</returns>
        internal LispSymbol Intern(string name)
        {
            if (!_symbols.TryGetValue(name, out LispSymbol symbol))
            {
                symbol = new LispSymbol(name);
                _symbols.Add(name, symbol);
            }

            return symbol;
        }

        private bool IsDefined(LispSymbol symbol) =>
            symbol.Value != null
            && _defined.TryGetValue(symbol, out object made)
            && ReferenceEquals(made, symbol.Value);

        /// <summary>Defines an ordinary built-in function.</summary>
        /// <param name="name">The name, in upper case.</param>
        /// <param name="min">The fewest arguments it takes.</param>
        /// <param name="max">The most it takes, or -1 for any number.</param>
        /// <param name="implementation">The body, given the evaluated arguments.</param>
        /// <returns>The function.</returns>
        internal LispBuiltin Define(string name, int min, int max, Func<object[], object> implementation)
        {
            var function = new LispBuiltin(name, min, max, implementation);
            Intern(name).Value = function;
            return function;
        }

        /// <summary>Defines a special form: a built-in that gets its arguments as they were written.</summary>
        /// <param name="name">The name, in upper case.</param>
        /// <param name="special">The body, given the list of the arguments.</param>
        /// <returns>The function.</returns>
        internal LispBuiltin DefineSpecial(string name, Func<object, object> special)
        {
            var function = new LispBuiltin(name, special);
            Intern(name).Value = function;
            return function;
        }

        /// <summary>Tells the symbol <c>T</c> from nil by a condition.</summary>
        /// <param name="condition">The condition.</param>
        /// <returns><c>T</c> when it holds, nil when not.</returns>
        internal object Bool(bool condition) => condition ? _true : null;

        #endregion

        #region Evaluation

        private static void CheckStack() => LispPrinter.CheckStack();

        /// <summary>Evaluates a form: a symbol gives its value, a list is a call, anything else is itself.</summary>
        /// <param name="form">The form.</param>
        /// <returns>Its value.</returns>
        internal object Eval(object form)
        {
            if (form is LispSymbol symbol)
            {
                return symbol.Value;
            }

            return form is LispCons call ? EvalCall(call) : form;
        }

        private object EvalCall(LispCons call)
        {
            CheckStack();
            object head = call.Car;
            object function;

            if (head is LispSymbol named)
            {
                function = named.Value;
            }
            else if (head is LispCons)
            {
                function = Eval(head);
            }
            else
            {
                function = head;
            }

            if (function is LispBuiltin builtin)
            {
                if (builtin.Special != null)
                {
                    return CallSpecial(builtin, call.Cdr);
                }

                if (builtin.OneByOne != null)
                {
                    // command is run by its own name alone: (setq f command) (f) is refused (AutoCAD 2021, c56).
                    if (!(head is LispSymbol own && own.Name == builtin.Name))
                    {
                        throw new LispException("cannot apply special form: " + builtin.Name);
                    }

                    return CallOneByOne(builtin, call.Cdr);
                }

                object[] values = EvalArguments(call.Cdr);
                CheckArity(builtin, values.Length);
                return CallBuiltin(builtin, values);
            }

            object[] arguments = EvalArguments(call.Cdr);
            LispFunction callable = function as LispFunction ?? (function is LispCons ? AsFunction(function) : null);

            if (callable == null)
            {
                if (function == null)
                {
                    throw new LispException("no function definition: " + (head is LispSymbol s ? s.Name : "nil"));
                }

                throw new LispException("bad function: " + Print(function, true));
            }

            return Apply(callable, arguments);
        }

        // A built-in that fails with an exception of .NET gives the routine an error of its own, internal error: and the
        // message, as the top level reported it: the variables of the functions it went out of are then given back like those
        // of any other error, and vl-catch-all-apply and *error* see it.
        private static object CallBuiltin(LispBuiltin builtin, object[] arguments)
        {
            try
            {
                return builtin.Implementation(arguments);
            }
            // Esc stopped a work the built-in asked for, as the solve of many constraints after an entmod.
            catch (OperationCanceledException)
            {
                throw new LispException("Function cancelled");
            }
            catch (Exception exception) when (IsForeign(exception))
            {
                throw new LispException("internal error: " + exception.Message);
            }
        }

        private static object CallSpecial(LispBuiltin builtin, object forms)
        {
            try
            {
                return builtin.Special(forms);
            }
            catch (OperationCanceledException)
            {
                throw new LispException("Function cancelled");
            }
            catch (Exception exception) when (IsForeign(exception))
            {
                throw new LispException("internal error: " + exception.Message);
            }
        }

        private static bool IsForeign(Exception exception) =>
            !(exception is LispException) && !(exception is ThreadAbortException);

        private object CallOneByOne(LispBuiltin builtin, object forms)
        {
            try
            {
                return builtin.OneByOne(Length(forms), Evaluated(forms));
            }
            catch (Exception exception) when (IsForeign(exception))
            {
                throw new LispException("internal error: " + exception.Message);
            }
        }

        // The values of the forms of a list, each evaluated when it is read.
        private IEnumerable<object> Evaluated(object list)
        {
            for (object cell = list; cell is LispCons c; cell = c.Cdr)
            {
                yield return Eval(c.Car);
            }
        }

        private object[] EvalArguments(object list)
        {
            int count = Length(list);

            if (count == 0)
            {
                return Array.Empty<object>();
            }

            var values = new object[count];
            int i = 0;

            for (object cell = list; cell is LispCons c; cell = c.Cdr)
            {
                values[i++] = Eval(c.Car);
            }

            return values;
        }

        private static void CheckArity(LispBuiltin builtin, int count)
        {
            if (count < builtin.Min)
            {
                throw new LispException("too few arguments");
            }

            if (builtin.Max >= 0 && count > builtin.Max)
            {
                throw new LispException("too many arguments");
            }
        }

        /// <summary>Calls a function with arguments already evaluated.</summary>
        /// <param name="function">The function.</param>
        /// <param name="arguments">The arguments.</param>
        /// <returns>What it returns.</returns>
        internal object Apply(LispFunction function, object[] arguments)
        {
            if (function is LispLambda lambda)
            {
                return CallLambda(lambda, arguments);
            }

            var builtin = (LispBuiltin)function;

            if (builtin.Special != null)
            {
                // AutoCAD evaluates the arguments and hands the values to a special form as its forms (so
                // (apply (quote setq) (quote (zz 1))) is a syntax error); quote gives back the whole form.
                if (ReferenceEquals(builtin, _quoteFunction))
                {
                    return new LispCons(_quoteLower, ListOf(arguments));
                }

                var values = new object[arguments.Length];

                for (int i = 0; i < values.Length; i++)
                {
                    values[i] = Eval(arguments[i]);
                }

                return CallSpecial(builtin, ListOf(values));
            }

            CheckArity(builtin, arguments.Length);
            return CallBuiltin(builtin, arguments);
        }

        private object CallLambda(LispLambda function, object[] arguments)
        {
            LispSymbol[] parameters = function.Parameters;

            if (arguments.Length < parameters.Length)
            {
                throw new LispException("too few arguments");
            }

            if (arguments.Length > parameters.Length)
            {
                throw new LispException("too many arguments");
            }

            if (_interrupted)
            {
                CheckAbort();
            }

            if (++_depth > MaxDepth)
            {
                throw new LispException("internal stack limit reached (simulated)", isHard: true);
            }

            LispSymbol[] bound = function.Bound;
            var saved = new object[bound.Length];

            // The error filter below notes the bindings as an error goes out, and does not catch it: the values are given
            // back only after *error* has run, so that it sees the locals of the function that failed.
            try
            {
                for (int i = 0; i < bound.Length; i++)
                {
                    saved[i] = bound[i].Value;
                }

                for (int i = 0; i < bound.Length; i++)
                {
                    bound[i].Value = i < arguments.Length ? arguments[i] : null;
                }

                object result = null;
                object cell = function.Body;

                for (; cell is LispCons c; cell = c.Cdr)
                {
                    result = Eval(c.Car);
                }

                if (cell != null)
                {
                    throw TypeError("consp", cell);
                }

                for (int i = bound.Length - 1; i >= 0; i--)
                {
                    bound[i].Value = saved[i];
                }

                _depth--;
                return result;
            }
            catch (LispException error) when (error.Record(bound, saved))
            {
                throw;
            }
        }

        /// <summary>Gives the variables back the values they had, innermost call first.</summary>
        /// <param name="frames">The bindings an error went out of.</param>
        internal static void Restore(List<LispFrame> frames)
        {
            foreach (LispFrame frame in frames)
            {
                for (int i = frame.Symbols.Length - 1; i >= 0; i--)
                {
                    frame.Symbols[i].Value = frame.Values[i];
                }
            }
        }

        /// <summary>
        /// Makes a function of a value used as one: a function, the wrapper <c>(function (lambda ...))</c> gives, a list
        /// <c>(lambda (args) ...)</c>, or a list <c>((args) ...)</c> as <c>defun-q</c> makes.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <returns>The function, or null when the value is not one.</returns>
        /// <exception cref="LispException">Thrown for <c>syntax error</c> when the list is made like a function but its arguments are not.</exception>
        internal LispFunction AsFunction(object value)
        {
            if (value is LispFunction function)
            {
                return function;
            }

            if (!(value is LispCons cons))
            {
                return null;
            }

            if (ReferenceEquals(cons.Car, _quoteLower))
            {
                return cons.Cdr is LispCons wrapped ? wrapped.Car as LispFunction : null;
            }

            if (ReferenceEquals(cons.Car, _lambda))
            {
                return MakeLambda("-lambda-", cons.Cdr, allowEmptyBody: true);
            }

            if (cons.Car == null || cons.Car is LispCons)
            {
                return MakeLambda("-lambda-", cons, allowEmptyBody: true);
            }

            return null;
        }

        /// <summary>
        /// Makes a function from the list that follows <c>lambda</c> or a name in a definition: the argument list, then the
        /// body.
        /// </summary>
        /// <param name="name">The name the function carries: <c>-lambda-</c> or that of the <c>defun</c>.</param>
        /// <param name="definition">The argument list <c>(a b / c)</c> and the forms.</param>
        /// <param name="allowEmptyBody">True for a lambda, which may have no body; a <c>defun</c> may not.</param>
        /// <returns>The function.</returns>
        /// <exception cref="LispException">Thrown for <c>syntax error</c>.</exception>
        internal LispLambda MakeLambda(string name, object definition, bool allowEmptyBody)
        {
            if (
                !(definition is LispCons head)
                || !ParseParameters(head.Car, out LispSymbol[] parameters, out LispSymbol[] locals)
            )
            {
                throw new LispException("syntax error");
            }

            if (!allowEmptyBody && head.Cdr == null)
            {
                throw new LispException("syntax error");
            }

            ValidateProperList(head.Cdr);
            return new LispLambda(name, parameters, locals, head.Cdr);
        }

        private static void ValidateProperList(object list) => Length(list);

        /// <summary>
        /// Reads the argument list of a function: symbols, then <c>/</c> and the local variables. A name twice among the
        /// arguments is refused; a local named like an argument is the argument.
        /// </summary>
        /// <param name="list">The list.</param>
        /// <param name="parameters">The arguments.</param>
        /// <param name="locals">The locals that are not also arguments.</param>
        /// <returns>False when it is not a list of symbols.</returns>
        private static bool ParseParameters(object list, out LispSymbol[] parameters, out LispSymbol[] locals)
        {
            var arguments = new List<LispSymbol>();
            var variables = new List<LispSymbol>();
            bool afterSlash = false;
            parameters = null;
            locals = null;

            object cell = list;

            for (; cell is LispCons c; cell = c.Cdr)
            {
                if (!(c.Car is LispSymbol symbol))
                {
                    return false;
                }

                if (symbol.Name == "/")
                {
                    if (afterSlash)
                    {
                        return false;
                    }

                    afterSlash = true;
                }
                else if (!afterSlash)
                {
                    if (arguments.Contains(symbol))
                    {
                        return false;
                    }

                    arguments.Add(symbol);
                }
                else if (!arguments.Contains(symbol) && !variables.Contains(symbol))
                {
                    variables.Add(symbol);
                }
            }

            if (cell != null)
            {
                return false;
            }

            parameters = arguments.ToArray();
            locals = variables.ToArray();
            return true;
        }

        #endregion

        #region Lists

        /// <summary>Makes a list of the items.</summary>
        /// <param name="items">The items.</param>
        /// <returns>The list; nil for no items.</returns>
        internal static object ListOf(IList<object> items)
        {
            object list = null;

            for (int i = items.Count - 1; i >= 0; i--)
            {
                list = new LispCons(items[i], list);
            }

            return list;
        }

        /// <summary>Takes the items of a list.</summary>
        /// <param name="list">A list or nil.</param>
        /// <returns>The items.</returns>
        /// <exception cref="LispException">Thrown for <c>bad list</c> when the list ends in something that is not nil.</exception>
        internal static List<object> ItemsOf(object list)
        {
            var items = new List<object>();
            object cell = list;

            while (cell is LispCons c)
            {
                items.Add(c.Car);
                cell = c.Cdr;
            }

            if (cell != null)
            {
                throw new LispException("bad list: " + Print(cell, true));
            }

            return items;
        }

        #endregion

        #region Top level

        /// <summary>
        /// Runs a piece of work as one top-level evaluation: on a thread of its own with a large stack that takes turns with
        /// the caller (see <c>LispInterpreter.Host.cs</c>), with the output collected, an error reported the way AutoCAD does,
        /// and the value of the work written after what it wrote.
        /// </summary>
        private LispResult Execute(Func<object> work, bool echo = true) => Evaluate(() => Complete(work, echo));

        /// <summary>The body of one top-level evaluation, which runs on the worker thread.</summary>
        private LispResult Complete(Func<object> work, bool echo)
        {
            _output.Clear();
            _chunkStart = 0;
            _depth = 0;
            _errorModes.Clear();
            _handlingError = false;
            LispApplication.ApplyPending(this);

            // What the files vl-load-all brought here wrote, and what their reactors wrote, stays on a line of its own before what
            // this evaluation writes, as each drawing of AutoCAD shows what is loaded into it.
            if (_output.Length > 0 && _output[_output.Length - 1] != '\n')
            {
                _output.Append('\n');
            }

            _depth = 0;
            _errorModes.Clear();
            _handlingError = false;
            object value = null;
            bool failed = false;
            string error = null;

            try
            {
                value = work();

                if (echo && (!(value is LispSymbol symbol) || symbol.Name.Length != 0))
                {
                    _output.Append(LispPrinter.Print(value, true, display: true));
                }
            }
            catch (LispException exception)
            {
                failed = true;
                error = exception.Message;
                value = null;
                Report(exception);
            }
            catch (Exception exception) when (!(exception is ThreadAbortException))
            {
                failed = true;
                error = "internal error: " + exception.Message;
                value = null;
                _output.Append("; error: ").Append(error);
            }

            string text = _output.ToString(_chunkStart, _output.Length - _chunkStart);
            return new LispResult(value, text, failed, error);
        }

        /// <summary>
        /// Writes what AutoCAD writes for an error that reached the top level: <c>*error*</c> is called with the message when
        /// it is a function and writes what it likes; with no <c>*error*</c> the line is <c>; error: message</c>; and the
        /// hard error is two lines that nothing sees. The variables are given back last.
        /// </summary>
        private void Report(LispException exception)
        {
            _depth = 0;

            if (exception.IsHard)
            {
                WriteHardError();
                Restore(exception.Frames);
                return;
            }

            if (exception.IsQuiet)
            {
                // vl-exit-with-error and vl-exit-with-value: the evaluation ends with nothing written, *error* not called.
                Restore(exception.Frames);
                return;
            }

            object handler = _error.Value;

            if (ReferenceEquals(handler, _defaultHandler))
            {
                handler = null;
            }
            bool mayCommand = _errorModes.Count > 0 && _errorModes[_errorModes.Count - 1];

            if (handler == null && mayCommand)
            {
                // AutoCAD 2021 (probe g5d): with no *error* and *push-error-using-command* in force, the message is lost.
                _output.Append(Print("INTERNAL error in FAIL\nmessage lost, reset to top", true));
            }
            else if (handler == null)
            {
                _output.Append("; error: ").Append(exception.Message);
            }
            else
            {
                LispFunction function = null;

                try
                {
                    function = AsFunction(handler);
                }
                catch (LispException)
                {
                    // A handler that is a list made like a function but not one: it is not a function.
                }

                if (function == null)
                {
                    _output.Append("bad function: ").Append(Print(handler, true));
                }
                else
                {
                    bool wasHandling = _handlingError;
                    bool couldCommand = _handlerMayCommand;
                    _handlingError = true;
                    _handlerMayCommand = mayCommand;

                    try
                    {
                        Apply(function, new object[] { exception.Message });
                    }
                    catch (LispException inner)
                    {
                        if (inner.IsQuiet)
                        {
                            // The handler ended itself quietly: nothing is written.
                        }
                        else if (inner.IsHard)
                        {
                            WriteHardError();
                        }
                        else
                        {
                            _output.Append(inner.Message);
                        }

                        Restore(inner.Frames);
                    }
                    finally
                    {
                        _handlingError = wasHandling;
                        _handlerMayCommand = couldCommand;
                    }
                }
            }

            _depth = 0;
            Restore(exception.Frames);
        }

        private void WriteHardError()
        {
            // An evaluation aborted by its host (a document closing) ends with nothing written.
            if (_aborting)
            {
                return;
            }

            WriteFreshLine();

            _output.Append("Hard error occurred ***\ninternal stack limit reached (simulated)");
        }

        /// <summary>Writes text to the command-line output of the evaluation in progress.</summary>
        /// <param name="text">The text.</param>
        internal void Write(string text) => _output.Append(text);

        #endregion

        #region Load

        private object LoadFile(string name, bool hasFallback, object fallback) =>
            LoadFile(name, hasFallback, fallback, out _);

        private object LoadFile(string name, bool hasFallback, object fallback, out string loaded)
        {
            loaded = null;
            string extension = ExtensionOf(name);
            string path = FindFile(name, out string canceled);

            // The check comes before the refusal of compiled files: an untrusted .fas is cancelled, a trusted one is not supported.
            if (canceled != null)
            {
                throw new LispException("File load canceled: " + canceled);
            }

            if (extension == ".fas" || extension == ".vlx")
            {
                if (hasFallback)
                {
                    return fallback;
                }

                throw new LispException("LOAD failed: " + Print(name, true) + " (compiled AutoLISP is not supported)");
            }

            string text = path == null ? null : ReadText(path);

            if (text == null)
            {
                if (hasFallback)
                {
                    return fallback;
                }

                throw new LispException("LOAD failed: " + Print(name, true));
            }

            var reader = new LispReader(text, Intern, _quote);
            object last = null;

            // The c: commands this file defines are recorded as it loads, so that Unload can take them away again. A file that
            // fails half way keeps the ones it defined before the error, as they stay bound: it is then in FailedFiles.
            var defined = new List<string>();
            List<string> outer = _defining;
            string full = Path.GetFullPath(path);
            bool completed = false;
            _defining = defined;

            try
            {
                while (reader.TryRead(out object form))
                {
                    last = Eval(form);
                }

                completed = true;
            }
            finally
            {
                _defining = outer;
                bool wasLoaded = _loadedFiles.Exists(f => string.Equals(f, full, StringComparison.OrdinalIgnoreCase));
                _fileCommands.TryGetValue(full, out List<string> before);

                if (completed || wasLoaded || defined.Count > 0)
                {
                    _fileCommands[full] = defined;
                }
                else
                {
                    _fileCommands.Remove(full);
                }

                // What the file defined last time and does not define now is no command of it any more.
                if (before != null)
                {
                    UnbindCommands(before.Where(name => !defined.Contains(name)).ToList());
                }

                _failedFiles.RemoveAll(f => string.Equals(f, full, StringComparison.OrdinalIgnoreCase));

                if (!completed && !wasLoaded && defined.Count > 0)
                {
                    _failedFiles.Add(full);
                }
            }

            if (!_loadedFiles.Exists(f => string.Equals(f, full, StringComparison.OrdinalIgnoreCase)))
            {
                _loadedFiles.Add(full);
            }

            loaded = full;
            return last;
        }

        private static string ExtensionOf(string name)
        {
            try
            {
                return Path.GetExtension(name).ToLowerInvariant();
            }
            catch (ArgumentException)
            {
                return "";
            }
        }

        /// <summary>
        /// Finds the file <c>load</c> reads and has <see cref="MayLoad"/> agree to it. A rooted name is that file. Any other,
        /// with a relative folder (<c>Sub/x</c>, <c>./x.lsp</c>) or without, is looked for in the folders of
        /// <see cref="LoadFolders"/> in order, as AutoCAD 2021 does; a file found there that is refused is passed over for the
        /// next, except under a name with a folder and an extension, which AutoCAD cancels at once.
        /// </summary>
        /// <param name="name">The name as given to <c>load</c>.</param>
        /// <param name="canceled">The name for the error <c>File load canceled:</c> when the file the name points at exists and is refused: the name as given for a rooted one, the full path with forward slashes for a relative one. Null otherwise.</param>
        /// <returns>The file, or null where there is none to load.</returns>
        private string FindFile(string name, out string canceled)
        {
            canceled = null;

            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            try
            {
                string withExtension = Path.HasExtension(name) ? name : name + ".lsp";

                if (Path.IsPathRooted(name))
                {
                    string resolved = Resolve(withExtension);

                    if (!Answered(resolved) || !File.Exists(resolved))
                    {
                        return null;
                    }

                    string full = Path.GetFullPath(resolved);

                    if (MayLoad != null && !MayLoad(full))
                    {
                        canceled = name;
                        return null;
                    }

                    return full;
                }

                bool hasFolder = name.IndexOfAny(Separators) >= 0;
                string silent = null;

                foreach (string folder in LoadFolders())
                {
                    if (string.IsNullOrEmpty(folder))
                    {
                        continue;
                    }

                    string candidate = Path.Combine(folder, withExtension);

                    // Said once, whatever the number of folders on the server.
                    if (silent == null)
                    {
                        silent = CadShareProbe.Shared.Silence(candidate);

                        if (silent != null)
                        {
                            Write("\n" + silent);
                        }
                    }

                    if (!CadShareProbe.Shared.Answers(candidate) || !File.Exists(candidate))
                    {
                        continue;
                    }

                    string found = Path.GetFullPath(candidate);

                    if (MayLoad == null || MayLoad(found))
                    {
                        return candidate;
                    }

                    if (hasFolder && Path.HasExtension(name))
                    {
                        canceled = found.Replace('\\', '/');
                        return null;
                    }
                }
            }
            catch (Exception exception) when (IoFailure(exception)) { }

            return null;
        }

        /// <summary>The folders <c>load</c> looks in for a name that is not rooted: the support folders, and before them the current folder and the drawing's where <see cref="LegacyCodeSearch"/> says so.</summary>
        private IEnumerable<string> LoadFolders()
        {
            if (LegacyCodeSearch != null && LegacyCodeSearch())
            {
                yield return CurrentFolder?.Invoke();
                yield return DrawingFolder?.Invoke();
            }

            foreach (string folder in _supportFolders)
            {
                yield return folder;
            }
        }

        /// <summary>Reads a file using <see cref="LispTextEncoding.DecodeDetected"/> (UTF-8/UTF-16 BOM, valid UTF-8, or ANSI).</summary>
        /// <param name="path">The file.</param>
        /// <returns>The text, or null when the file cannot be read.</returns>
        private static string ReadText(string path)
        {
            byte[] bytes;

            try
            {
                bytes = File.ReadAllBytes(path);
            }
            catch (Exception exception) when (IoFailure(exception))
            {
                return null;
            }

            return LispTextEncoding.DecodeForLoad(bytes);
        }

        #endregion
    }
}
