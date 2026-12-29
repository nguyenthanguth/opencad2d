using System;
using System.Globalization;
using System.Linq;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Lisp;

// AutoCAD 2021 declares DoIt and GetDefaultValueString as protected members of sealed classes too.
#pragma warning disable CS0628

namespace OpenCAD2D.EditorInput
{
    /// <summary>A question of <see cref="Editor"/>: its message and its keywords.</summary>
    public abstract class PromptOptions
    {
        private string _message;
        private bool _append = true;

        /// <summary>Makes a question.</summary>
        /// <param name="message">The words asked.</param>
        protected PromptOptions(string message) => _message = message;

        /// <summary>
        /// Makes a question of a message that names its keywords in brackets, "Pick [Yes/No]: ", and their global names,
        /// "Yes No". The words before the brackets are the message.
        /// </summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets, split by "/".</param>
        /// <param name="globalKeywords">The global names, split by spaces, in the same order.</param>
        protected PromptOptions(string messageAndKeywords, string globalKeywords) =>
            SetMessageAndKeywords(messageAndKeywords, globalKeywords);

        /// <summary>Gets or sets the words asked; a colon is added to them where they end with none.</summary>
        public string Message
        {
            get => _message;
            set => Change(ref _message, value);
        }

        /// <summary>Gets the keywords the question takes.</summary>
        public KeywordCollection Keywords { get; } = new KeywordCollection();

        /// <summary>Gets or sets whether the keywords are written after the message: true.</summary>
        public bool AppendKeywordsToMessage
        {
            get => _append;
            set => Change(ref _append, value);
        }

        /// <summary>Gets whether it can not be changed: true while a handler of the Prompting events has it.</summary>
        public bool IsReadOnly => Frozen;

        // Set while a handler of a Prompting event has the question (AutoCAD 2021 refuses a change then).
        internal bool Frozen { get; set; }

        // Set where the message is the whole text the command line shows already.
        internal bool IsAsShown { get; set; }

        // A handler reads the question with the whole text the command line shows as its message (AutoCAD 2021).
        internal T Showing<T>(Func<T> handle)
        {
            string message = _message;

            if (!IsAsShown && message != null)
            {
                _message = FormatPrompt();
            }

            Frozen = true;

            try
            {
                return handle();
            }
            finally
            {
                _message = message;
                Frozen = false;
            }
        }

        /// <summary>Replaces the message and the keywords, as the constructor of two texts makes them.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets, split by "/".</param>
        /// <param name="globalKeywords">The global names, split by spaces, in the same order.</param>
        /// <exception cref="ArgumentException">Thrown when the message has no list in brackets, or the lists differ in length.</exception>
        public void SetMessageAndKeywords(string messageAndKeywords, string globalKeywords)
        {
            string text = messageAndKeywords ?? throw new ArgumentNullException(nameof(messageAndKeywords));
            int open = text.LastIndexOf('[');
            int close = open < 0 ? -1 : text.IndexOf(']', open);

            if (close < 0)
            {
                throw new ArgumentException("No bracketed keyword list");
            }

            string[] local = text.Substring(open + 1, close - open - 1).Split('/');
            string[] global = string.IsNullOrEmpty(globalKeywords) ? Array.Empty<string>() : globalKeywords.Split(' ');

            if (global.Length != local.Length)
            {
                throw new ArgumentException("Mismatched number of global and local keywords");
            }

            Message = text.Substring(0, open).TrimEnd(' ');
            Keywords.Clear();

            for (int i = 0; i < local.Length; i++)
            {
                // A keyword of several words is typed by its first: "Big one" is typed "Big".
                Keywords.Add(global[i], local[i].Trim().Split(' ')[0], local[i]);
            }
        }

        /// <summary>Asks the question, as <see cref="Editor.DoPrompt"/> does, at the drawing in front.</summary>
        /// <returns>The answer.</returns>
        protected virtual PromptResult DoIt() => Ask(Application.DocumentManager.MdiActiveDocument.Editor);

        /// <summary>
        /// Gets the words as the command line writes them: the message, the keywords in brackets, the default in angle
        /// brackets and a colon, "Height [Alpha/Beta] &lt;2.5000&gt;: ".
        /// </summary>
        /// <returns>The words.</returns>
        protected string FormatPrompt()
        {
            string text = Message.TrimEnd(' ', ':');
            Keyword[] shown = AppendKeywordsToMessage ? Keywords.Shown.ToArray() : Array.Empty<Keyword>();

            if (shown.Length > 0)
            {
                text += (text.Length > 0 ? " [" : "[") + string.Join("/", shown.Select(k => k.DisplayName)) + "]";
            }

            string fallback = HasDefaultValue ? DefaultText() : null;

            if (fallback == null && shown.Length > 0)
            {
                fallback = Keywords.DefaultKeyword?.DisplayName;
            }

            return text + (fallback == null ? string.Empty : " <" + fallback + ">") + ": ";
        }

        /// <summary>Gets the default value as the command line writes it.</summary>
        /// <returns>The text.</returns>
        /// <exception cref="NullReferenceException">Thrown where the question uses no default value, as AutoCAD does.</exception>
        protected virtual string GetDefaultValueString() => throw new NullReferenceException();

        // The default value as it is written, for FormatPrompt and for the editor, which asks with it.
        internal virtual string DefaultText() => GetDefaultValueString();

        internal virtual bool HasDefaultValue => false;

        // Asks itself at an editor: each kind by its own Get call.
        internal virtual PromptResult Ask(Editor editor) =>
            throw new NotSupportedException("The question cannot be asked by itself.");

        internal static CadCommandSession Active => Application.DocumentManager.MdiActiveDocument.Session;

        // Every property of a question is set through here.
        private protected void Change<T>(ref T field, T value)
        {
            if (Frozen)
            {
                throw new InvalidOperationException("Operation is not valid due to the current state of the object.");
            }

            field = value;
        }

        // AutoCAD 2021 writes a distance as LUNITS has it, and a number with no unit as decimals.
        private protected static string Length(double value, bool decimals)
        {
            GeometryHelper.Dxf.DxfDatabase database = Active.Document.Database;
            int dimzin = database.Dimzin;
            return LispUnits.Rtos(value, decimals ? 2 : database.Lunits, database.Luprec, dimzin);
        }

        private protected static string AngleText(double value)
        {
            GeometryHelper.Dxf.DxfDatabase database = Active.Document.Database;
            return LispUnits.Angtos(
                value,
                database.Aunits,
                database.Auprec,
                database.Dimzin,
                database.Angbase,
                database.Angdir
            );
        }
    }

    /// <summary>A question whose answer the user types or picks.</summary>
    public abstract class PromptEditorOptions : PromptOptions
    {
        /// <summary>Makes a question.</summary>
        /// <param name="message">The words asked.</param>
        protected PromptEditorOptions(string message)
            : base(message) { }

        /// <summary>Makes a question of a message that names its keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets, split by "/".</param>
        /// <param name="globalKeywords">The global names, split by spaces.</param>
        protected PromptEditorOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }
    }

    /// <summary>A question for a point, from a base point.</summary>
    public class PromptCornerOptions : PromptEditorOptions
    {
        private Point3d _base;
        private bool _none;
        private bool _arbitrary;
        private bool _limits = true;
        private bool _dashed;

        /// <summary>Makes a question for the corner opposite a point.</summary>
        /// <param name="message">The words asked.</param>
        /// <param name="basePoint">The first corner, in the current UCS.</param>
        public PromptCornerOptions(string message, Point3d basePoint)
            : base(message) => _base = basePoint;

        /// <summary>Makes a question for the corner opposite a point, the message naming its keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets, split by "/".</param>
        /// <param name="globalKeywords">The global names, split by spaces.</param>
        /// <param name="basePoint">The first corner, in the current UCS.</param>
        public PromptCornerOptions(string messageAndKeywords, string globalKeywords, Point3d basePoint)
            : base(messageAndKeywords, globalKeywords) => _base = basePoint;

        // For PromptPointOptions, which has no base point until UseBasePoint is set.
        private protected PromptCornerOptions(string message)
            : base(message) { }

        private protected PromptCornerOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Gets or sets the point measured from, in the current UCS.</summary>
        public Point3d BasePoint
        {
            get => _base;
            set => Change(ref _base, value);
        }

        /// <summary>Gets or sets whether Enter with nothing answers it.</summary>
        public bool AllowNone
        {
            get => _none;
            set => Change(ref _none, value);
        }

        /// <summary>Gets or sets whether any other text answers it, with the status Keyword.</summary>
        public bool AllowArbitraryInput
        {
            get => _arbitrary;
            set => Change(ref _arbitrary, value);
        }

        /// <summary>Gets or sets whether a point outside the limits is refused while LIMCHECK is on: true.</summary>
        public bool LimitsChecked
        {
            get => _limits;
            set => Change(ref _limits, value);
        }

        /// <summary>Gets or sets whether the line from the base point is dashed.</summary>
        public bool UseDashedLine
        {
            get => _dashed;
            set => Change(ref _dashed, value);
        }

        /// <summary>Asks the question at the drawing in front.</summary>
        /// <returns>The answer.</returns>
        protected override PromptResult DoIt() => base.DoIt();

        internal override PromptResult Ask(Editor editor) => editor.GetCorner(this);
    }

    /// <summary>A question for a point, <see cref="Editor.GetPoint(PromptPointOptions)"/>.</summary>
    public class PromptPointOptions : PromptCornerOptions
    {
        private bool _useBase;

        /// <summary>Makes a question for a point.</summary>
        /// <param name="message">The words asked.</param>
        public PromptPointOptions(string message)
            : base(message) { }

        /// <summary>Makes a question for a point, the message naming its keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets, split by "/".</param>
        /// <param name="globalKeywords">The global names, split by spaces.</param>
        public PromptPointOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Gets or sets whether a line is drawn from <see cref="PromptCornerOptions.BasePoint"/> and measured from.</summary>
        public bool UseBasePoint
        {
            get => _useBase;
            set => Change(ref _useBase, value);
        }

        /// <summary>Asks the question at the drawing in front.</summary>
        /// <returns>The answer.</returns>
        protected override PromptResult DoIt() => base.DoIt();

        internal override PromptResult Ask(Editor editor) => editor.GetPoint(this);
    }

    /// <summary>A question for a text, <see cref="Editor.GetString(PromptStringOptions)"/>; it takes no keyword.</summary>
    public sealed class PromptStringOptions : PromptEditorOptions
    {
        private bool _spaces;
        private string _fallback;
        private bool _useFallback;

        /// <summary>Makes a question for a text.</summary>
        /// <param name="message">The words asked.</param>
        public PromptStringOptions(string message)
            : base(message) { }

        /// <summary>Gets or sets whether a space typed is part of the text.</summary>
        public bool AllowSpaces
        {
            get => _spaces;
            set => Change(ref _spaces, value);
        }

        /// <summary>Gets or sets the text Enter gives; setting it sets <see cref="UseDefaultValue"/>.</summary>
        /// <exception cref="NullReferenceException">Thrown when read before it is set, as AutoCAD does.</exception>
        public string DefaultValue
        {
            get => _fallback ?? throw new NullReferenceException();
            set
            {
                Change(ref _fallback, value);
                _useFallback = true;
            }
        }

        /// <summary>Gets or sets whether <see cref="DefaultValue"/> is written and taken by Enter.</summary>
        public bool UseDefaultValue
        {
            get => _useFallback;
            set => Change(ref _useFallback, value);
        }

        internal override bool HasDefaultValue => _useFallback;

        // The value Enter gives, where the default is used and was never set too.
        internal string Fallback => _fallback ?? string.Empty;

        /// <summary>Gets the default value as the command line writes it.</summary>
        /// <returns>The text.</returns>
        protected override string GetDefaultValueString() =>
            _useFallback ? _fallback ?? string.Empty : base.GetDefaultValueString();

        /// <summary>Asks the question at the drawing in front.</summary>
        /// <returns>The answer.</returns>
        protected new PromptResult DoIt() => base.DoIt();

        internal override PromptResult Ask(Editor editor) => editor.GetString(this);
    }

    /// <summary>A question for a number.</summary>
    public class PromptNumericalOptions : PromptEditorOptions
    {
        private bool _none;
        private bool _zero = true;
        private bool _negative = true;
        private bool _arbitrary;
        private bool _useFallback;

        private protected PromptNumericalOptions(string message)
            : base(message) { }

        private protected PromptNumericalOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Gets or sets whether Enter with nothing answers it.</summary>
        public bool AllowNone
        {
            get => _none;
            set => Change(ref _none, value);
        }

        /// <summary>Gets or sets whether 0 is taken: true.</summary>
        public bool AllowZero
        {
            get => _zero;
            set => Change(ref _zero, value);
        }

        /// <summary>Gets or sets whether a number below 0 is taken: true.</summary>
        public bool AllowNegative
        {
            get => _negative;
            set => Change(ref _negative, value);
        }

        /// <summary>Gets or sets whether any other text answers it, with the status Keyword.</summary>
        public bool AllowArbitraryInput
        {
            get => _arbitrary;
            set => Change(ref _arbitrary, value);
        }

        /// <summary>Gets or sets whether the default is written and taken by Enter.</summary>
        public bool UseDefaultValue
        {
            get => _useFallback;
            set => Change(ref _useFallback, value);
        }

        internal override bool HasDefaultValue => _useFallback;

        // initget's bits 2 (no zero) and 4 (no negative number).
        internal int NumberFlags => (_zero ? 0 : 2) | (_negative ? 0 : 4);

        private protected void SetDefault<T>(ref T? field, T value)
            where T : struct
        {
            Change(ref field, value);
            _useFallback = true;
        }
    }

    /// <summary>A question for a distance, <see cref="Editor.GetDistance(PromptDistanceOptions)"/>.</summary>
    public sealed class PromptDistanceOptions : PromptNumericalOptions
    {
        private Point3d _base;
        private double? _fallback;
        private bool _only2d;
        private bool _useBase;
        private bool _dashed;

        /// <summary>Makes a question for a distance.</summary>
        /// <param name="message">The words asked.</param>
        public PromptDistanceOptions(string message)
            : base(message) { }

        /// <summary>Makes a question for a distance, the message naming its keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets, split by "/".</param>
        /// <param name="globalKeywords">The global names, split by spaces.</param>
        public PromptDistanceOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Gets or sets the point measured from, in the current UCS.</summary>
        public Point3d BasePoint
        {
            get => _base;
            set => Change(ref _base, value);
        }

        /// <summary>Gets or sets the distance Enter gives; setting it sets <see cref="PromptNumericalOptions.UseDefaultValue"/>.</summary>
        /// <exception cref="NullReferenceException">Thrown when read before it is set, as AutoCAD does.</exception>
        public double DefaultValue
        {
            get => _fallback ?? throw new NullReferenceException();
            set => SetDefault(ref _fallback, value);
        }

        /// <summary>Gets or sets whether the distance is measured in the plane, a point typed with a height refused.</summary>
        public bool Only2d
        {
            get => _only2d;
            set => Change(ref _only2d, value);
        }

        /// <summary>Gets or sets whether the distance is measured from <see cref="BasePoint"/>.</summary>
        public bool UseBasePoint
        {
            get => _useBase;
            set => Change(ref _useBase, value);
        }

        /// <summary>Gets or sets whether the line from the base point is dashed.</summary>
        public bool UseDashedLine
        {
            get => _dashed;
            set => Change(ref _dashed, value);
        }

        // The value Enter gives, where the default is used and was never set too.
        internal double Fallback => _fallback ?? 0.0;

        /// <summary>Gets the default value as the command line writes it, in the drawing's LUNITS.</summary>
        /// <returns>The text.</returns>
        protected new string GetDefaultValueString() => DefaultText();

        internal override string DefaultText() =>
            UseDefaultValue ? Length(_fallback ?? 0.0, false) : base.GetDefaultValueString();

        /// <summary>Asks the question at the drawing in front.</summary>
        /// <returns>The answer.</returns>
        protected new PromptResult DoIt() => base.DoIt();

        internal override PromptResult Ask(Editor editor) => editor.GetDistance(this);
    }

    /// <summary>A question for an angle, <see cref="Editor.GetAngle(PromptAngleOptions)"/>.</summary>
    public sealed class PromptAngleOptions : PromptEditorOptions
    {
        private bool _arbitrary;
        private bool _none;
        private bool _zero = true;
        private Point3d _base;
        private double? _fallback;
        private bool _angleBase = true;
        private bool _useBase;
        private bool _dashed;
        private bool _useFallback;

        /// <summary>Makes a question for an angle.</summary>
        /// <param name="message">The words asked.</param>
        public PromptAngleOptions(string message)
            : base(message) { }

        /// <summary>Makes a question for an angle, the message naming its keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets, split by "/".</param>
        /// <param name="globalKeywords">The global names, split by spaces.</param>
        public PromptAngleOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Gets or sets whether any other text answers it, with the status Keyword.</summary>
        public bool AllowArbitraryInput
        {
            get => _arbitrary;
            set => Change(ref _arbitrary, value);
        }

        /// <summary>Gets or sets whether Enter with nothing answers it.</summary>
        public bool AllowNone
        {
            get => _none;
            set => Change(ref _none, value);
        }

        /// <summary>Gets or sets whether an angle of 0 is taken: true.</summary>
        public bool AllowZero
        {
            get => _zero;
            set => Change(ref _zero, value);
        }

        /// <summary>Gets or sets the point the direction is measured from, in the current UCS.</summary>
        public Point3d BasePoint
        {
            get => _base;
            set => Change(ref _base, value);
        }

        /// <summary>
        /// Gets or sets the angle Enter gives, in radians from the X axis; setting it sets <see cref="UseDefaultValue"/>.
        /// </summary>
        /// <exception cref="NullReferenceException">Thrown when read before it is set, as AutoCAD does.</exception>
        public double DefaultValue
        {
            get => _fallback ?? throw new NullReferenceException();
            set
            {
                Change(ref _fallback, value);
                _useFallback = true;
            }
        }

        /// <summary>
        /// Gets or sets whether the answer is measured from ANGBASE, as AutoLISP's <c>getangle</c> (true, the default); false
        /// gives the direction from the X axis, as <c>getorient</c>.
        /// </summary>
        public bool UseAngleBase
        {
            get => _angleBase;
            set => Change(ref _angleBase, value);
        }

        /// <summary>Gets or sets whether the direction is measured from <see cref="BasePoint"/>.</summary>
        public bool UseBasePoint
        {
            get => _useBase;
            set => Change(ref _useBase, value);
        }

        /// <summary>Gets or sets whether the line from the base point is dashed.</summary>
        public bool UseDashedLine
        {
            get => _dashed;
            set => Change(ref _dashed, value);
        }

        /// <summary>Gets or sets whether the default is written and taken by Enter.</summary>
        public bool UseDefaultValue
        {
            get => _useFallback;
            set => Change(ref _useFallback, value);
        }

        internal override bool HasDefaultValue => _useFallback;

        // The value Enter gives, where the default is used and was never set too.
        internal double Fallback => _fallback ?? 0.0;

        /// <summary>Gets the default value as the command line writes it, in the drawing's AUNITS.</summary>
        /// <returns>The text.</returns>
        protected new string GetDefaultValueString() => DefaultText();

        internal override string DefaultText() =>
            _useFallback ? AngleText(_fallback ?? 0.0) : base.GetDefaultValueString();

        /// <summary>Asks the question at the drawing in front.</summary>
        /// <returns>The answer.</returns>
        protected new PromptResult DoIt() => base.DoIt();

        internal override PromptResult Ask(Editor editor) => editor.GetAngle(this);
    }

    /// <summary>A question for a whole number, <see cref="Editor.GetInteger(PromptIntegerOptions)"/>.</summary>
    public sealed class PromptIntegerOptions : PromptNumericalOptions
    {
        private int? _fallback;
        private int _lower = int.MinValue;
        private int _upper = int.MaxValue;

        /// <summary>Makes a question for a whole number from -32768 to 32767.</summary>
        /// <param name="message">The words asked.</param>
        public PromptIntegerOptions(string message)
            : base(message) { }

        /// <summary>Makes a question for a whole number, the message naming its keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets, split by "/".</param>
        /// <param name="globalKeywords">The global names, split by spaces.</param>
        public PromptIntegerOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Makes a question for a whole number within limits, the message naming its keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets, split by "/".</param>
        /// <param name="globalKeywords">The global names, split by spaces.</param>
        /// <param name="lowerLimit">The least taken.</param>
        /// <param name="upperLimit">The most taken.</param>
        public PromptIntegerOptions(string messageAndKeywords, string globalKeywords, int lowerLimit, int upperLimit)
            : base(messageAndKeywords, globalKeywords)
        {
            _lower = lowerLimit;
            _upper = upperLimit;
        }

        /// <summary>Gets or sets the number Enter gives; setting it sets <see cref="PromptNumericalOptions.UseDefaultValue"/>.</summary>
        /// <exception cref="NullReferenceException">Thrown when read before it is set, as AutoCAD does.</exception>
        public int DefaultValue
        {
            get => _fallback ?? throw new NullReferenceException();
            set => SetDefault(ref _fallback, value);
        }

        /// <summary>Gets or sets the least number taken; an answer is of 16 bits whatever this says.</summary>
        public int LowerLimit
        {
            get => _lower;
            set => Change(ref _lower, value);
        }

        /// <summary>Gets or sets the most taken; an answer is of 16 bits whatever this says.</summary>
        public int UpperLimit
        {
            get => _upper;
            set => Change(ref _upper, value);
        }

        // The value Enter gives, where the default is used and was never set too.
        internal int Fallback => _fallback ?? 0;

        /// <summary>Gets the default value as the command line writes it.</summary>
        /// <returns>The text.</returns>
        protected override string GetDefaultValueString() =>
            UseDefaultValue ? (_fallback ?? 0).ToString(CultureInfo.InvariantCulture) : base.GetDefaultValueString();

        /// <summary>Asks the question at the drawing in front.</summary>
        /// <returns>The answer.</returns>
        protected new PromptResult DoIt() => base.DoIt();

        internal override PromptResult Ask(Editor editor) => editor.GetInteger(this);
    }

    /// <summary>A question for a number, <see cref="Editor.GetDouble(PromptDoubleOptions)"/>.</summary>
    public sealed class PromptDoubleOptions : PromptNumericalOptions
    {
        private double? _fallback;

        /// <summary>Makes a question for a number.</summary>
        /// <param name="message">The words asked.</param>
        public PromptDoubleOptions(string message)
            : base(message) { }

        /// <summary>Makes a question for a number, the message naming its keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets, split by "/".</param>
        /// <param name="globalKeywords">The global names, split by spaces.</param>
        public PromptDoubleOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Gets or sets the number Enter gives; setting it sets <see cref="PromptNumericalOptions.UseDefaultValue"/>.</summary>
        /// <exception cref="NullReferenceException">Thrown when read before it is set, as AutoCAD does.</exception>
        public double DefaultValue
        {
            get => _fallback ?? throw new NullReferenceException();
            set => SetDefault(ref _fallback, value);
        }

        // The value Enter gives, where the default is used and was never set too.
        internal double Fallback => _fallback ?? 0.0;

        /// <summary>Gets the default value as the command line writes it: decimals, whatever LUNITS.</summary>
        /// <returns>The text.</returns>
        protected new string GetDefaultValueString() => DefaultText();

        internal override string DefaultText() =>
            UseDefaultValue ? Length(_fallback ?? 0.0, true) : base.GetDefaultValueString();

        /// <summary>Asks the question at the drawing in front.</summary>
        /// <returns>The answer.</returns>
        protected new PromptResult DoIt() => base.DoIt();

        internal override PromptResult Ask(Editor editor) => editor.GetDouble(this);
    }

    /// <summary>A question for one of its keywords, <see cref="Editor.GetKeywords(PromptKeywordOptions)"/>.</summary>
    public sealed class PromptKeywordOptions : PromptEditorOptions
    {
        private bool _none;
        private bool _arbitrary;

        /// <summary>Makes a question for a keyword.</summary>
        /// <param name="message">The words asked.</param>
        public PromptKeywordOptions(string message)
            : base(message) { }

        /// <summary>Makes a question for a keyword, the message naming them.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets, split by "/".</param>
        /// <param name="globalKeywords">The global names, split by spaces.</param>
        public PromptKeywordOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Gets or sets whether Enter with nothing answers it.</summary>
        public bool AllowNone
        {
            get => _none;
            set => Change(ref _none, value);
        }

        /// <summary>Gets or sets whether any other text answers it.</summary>
        public bool AllowArbitraryInput
        {
            get => _arbitrary;
            set => Change(ref _arbitrary, value);
        }

        /// <summary>Asks the question at the drawing in front.</summary>
        /// <returns>The answer.</returns>
        protected new PromptResult DoIt() => base.DoIt();

        internal override PromptResult Ask(Editor editor) => editor.GetKeywords(this);
    }
}
