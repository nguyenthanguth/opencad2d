using System;
using System.Linq;
using OpenCAD2D.Geometry;

namespace OpenCAD2D.EditorInput
{
    /// <summary>A question of <see cref="Editor"/>: its message and its keywords.</summary>
    public abstract class PromptOptions
    {
        /// <summary>Makes a question.</summary>
        /// <param name="message">The words asked.</param>
        protected PromptOptions(string message) => Message = message;

        /// <summary>
        /// Makes a question of a message that names its keywords in brackets, "Pick [Yes/No]: ", and their global names,
        /// "Yes No". The words before the brackets are the message.
        /// </summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets, split by "/".</param>
        /// <param name="globalKeywords">The global names, split by spaces, in the same order.</param>
        protected PromptOptions(string messageAndKeywords, string globalKeywords) =>
            SetMessageAndKeywords(messageAndKeywords, globalKeywords);

        /// <summary>Gets or sets the words asked; a colon is added to them where they end with none.</summary>
        public string Message { get; set; }

        /// <summary>Gets the keywords the question takes.</summary>
        public KeywordCollection Keywords { get; } = new KeywordCollection();

        /// <summary>Gets or sets whether the keywords are written after the message: true.</summary>
        public bool AppendKeywordsToMessage { get; set; } = true;

        /// <summary>Gets whether it can not be changed: false.</summary>
        public bool IsReadOnly => false;

        /// <summary>Replaces the message and the keywords, as the constructor of two texts makes them.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets, split by "/".</param>
        /// <param name="globalKeywords">The global names, split by spaces, in the same order.</param>
        /// <exception cref="ArgumentException">Thrown when the message has no list in brackets.</exception>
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
            string[] global = (globalKeywords ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Keywords.Clear();

            for (int i = 0; i < local.Length; i++)
            {
                Keywords.Add(i < global.Length ? global[i] : local[i], local[i]);
            }

            Message = text.Substring(0, open).TrimEnd(' ');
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
        /// <summary>Makes a question for the corner opposite a point.</summary>
        /// <param name="message">The words asked.</param>
        /// <param name="basePoint">The first corner, in the current UCS.</param>
        public PromptCornerOptions(string message, Point3d basePoint)
            : base(message) => BasePoint = basePoint;

        /// <summary>Makes a question for the corner opposite a point, the message naming its keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets, split by "/".</param>
        /// <param name="globalKeywords">The global names, split by spaces.</param>
        /// <param name="basePoint">The first corner, in the current UCS.</param>
        public PromptCornerOptions(string messageAndKeywords, string globalKeywords, Point3d basePoint)
            : base(messageAndKeywords, globalKeywords) => BasePoint = basePoint;

        // For PromptPointOptions, which has no base point until UseBasePoint is set.
        private protected PromptCornerOptions(string message)
            : base(message) { }

        private protected PromptCornerOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Gets or sets the point measured from, in the current UCS.</summary>
        public Point3d BasePoint { get; set; }

        /// <summary>Gets or sets whether Enter with nothing answers it.</summary>
        public bool AllowNone { get; set; }

        /// <summary>Gets or sets whether any other text answers it, with the status Keyword.</summary>
        public bool AllowArbitraryInput { get; set; }

        /// <summary>Gets or sets whether a point outside the limits is refused.</summary>
        public bool LimitsChecked { get; set; }

        /// <summary>Gets or sets whether the line from the base point is dashed.</summary>
        public bool UseDashedLine { get; set; }
    }

    /// <summary>A question for a point, <see cref="Editor.GetPoint(PromptPointOptions)"/>.</summary>
    public class PromptPointOptions : PromptCornerOptions
    {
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
        public bool UseBasePoint { get; set; }
    }

    /// <summary>A question for a text, <see cref="Editor.GetString(PromptStringOptions)"/>; it takes no keyword.</summary>
    public sealed class PromptStringOptions : PromptEditorOptions
    {
        /// <summary>Makes a question for a text.</summary>
        /// <param name="message">The words asked.</param>
        public PromptStringOptions(string message)
            : base(message) { }

        /// <summary>Gets or sets whether a space typed is part of the text.</summary>
        public bool AllowSpaces { get; set; }

        /// <summary>Gets or sets the text Enter gives.</summary>
        public string DefaultValue { get; set; } = string.Empty;

        /// <summary>Gets or sets whether <see cref="DefaultValue"/> is written and taken by Enter.</summary>
        public bool UseDefaultValue { get; set; }
    }

    /// <summary>A question for a number.</summary>
    public class PromptNumericalOptions : PromptEditorOptions
    {
        private protected PromptNumericalOptions(string message)
            : base(message) { }

        private protected PromptNumericalOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Gets or sets whether Enter with nothing answers it.</summary>
        public bool AllowNone { get; set; }

        /// <summary>Gets or sets whether 0 is taken: true.</summary>
        public bool AllowZero { get; set; } = true;

        /// <summary>Gets or sets whether a number below 0 is taken: true.</summary>
        public bool AllowNegative { get; set; } = true;

        /// <summary>Gets or sets whether any other text answers it, with the status Keyword.</summary>
        public bool AllowArbitraryInput { get; set; }

        /// <summary>Gets or sets whether the default is written and taken by Enter.</summary>
        public bool UseDefaultValue { get; set; }
    }

    /// <summary>A question for a whole number, <see cref="Editor.GetInteger(PromptIntegerOptions)"/>.</summary>
    public sealed class PromptIntegerOptions : PromptNumericalOptions
    {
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
            LowerLimit = lowerLimit;
            UpperLimit = upperLimit;
        }

        /// <summary>Gets or sets the number Enter gives.</summary>
        public int DefaultValue { get; set; }

        /// <summary>Gets or sets the least number taken: -32768.</summary>
        public int LowerLimit { get; set; } = short.MinValue;

        /// <summary>Gets or sets the most taken: 32767.</summary>
        public int UpperLimit { get; set; } = short.MaxValue;
    }

    /// <summary>A question for a number, <see cref="Editor.GetDouble(PromptDoubleOptions)"/>.</summary>
    public sealed class PromptDoubleOptions : PromptNumericalOptions
    {
        /// <summary>Makes a question for a number.</summary>
        /// <param name="message">The words asked.</param>
        public PromptDoubleOptions(string message)
            : base(message) { }

        /// <summary>Makes a question for a number, the message naming its keywords.</summary>
        /// <param name="messageAndKeywords">The message with the keywords typed in brackets, split by "/".</param>
        /// <param name="globalKeywords">The global names, split by spaces.</param>
        public PromptDoubleOptions(string messageAndKeywords, string globalKeywords)
            : base(messageAndKeywords, globalKeywords) { }

        /// <summary>Gets or sets the number Enter gives.</summary>
        public double DefaultValue { get; set; }
    }

    /// <summary>A question for one of its keywords, <see cref="Editor.GetKeywords(PromptKeywordOptions)"/>.</summary>
    public sealed class PromptKeywordOptions : PromptEditorOptions
    {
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
        public bool AllowNone { get; set; }

        /// <summary>Gets or sets whether any other text answers it.</summary>
        public bool AllowArbitraryInput { get; set; }
    }
}
