using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Geometry;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Geometry;

namespace OpenCAD2D.EditorInput
{
    /// <summary>
    /// The command line of a drawing, as a tool uses it: the <c>Get</c> calls ask a question and return when the user has
    /// answered it, with AutoCAD 2021's prompts and refusals.
    /// </summary>
    public sealed partial class Editor
    {
        internal Editor(Document document) => Document = document;

        /// <summary>Gets the drawing.</summary>
        public Document Document { get; }

        private CadCommandSession Session => Document.Session;

        /// <summary>Writes a message on the command line; "\n" starts a line, and the text goes on where the last one ended.</summary>
        /// <param name="message">The message, written as it is.</param>
        public void WriteMessage(string message) =>
            Document.OnOwner(() => Session.WriteCode((message ?? string.Empty).Replace("\r\n", "\n")));

        /// <summary>Writes a message with values put in it, as <see cref="string.Format(string, object[])"/> does.</summary>
        /// <param name="message">The message, with "{0}" where a value goes.</param>
        /// <param name="parameter">The values.</param>
        public void WriteMessage(string message, params object[] parameter) =>
            WriteMessage(string.Format(CultureInfo.CurrentCulture, message, parameter));

        /// <summary>Asks for a point.</summary>
        /// <param name="message">The words asked.</param>
        /// <returns>The answer.</returns>
        public PromptPointResult GetPoint(string message) => GetPoint(new PromptPointOptions(message));

        /// <summary>Asks for a point, with keywords, a base point and what else the options say.</summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer.</returns>
        public PromptPointResult GetPoint(PromptPointOptions options)
        {
            var asked = new Asked(this, options);
            GeoPoint2? basePoint = null;
            GeoPoint3 last = Session.LastPoint3;

            if (options.UseBasePoint)
            {
                GeoPoint2 world = Session.Ucs.ToWorld(new GeoPoint2(options.BasePoint.X, options.BasePoint.Y));
                basePoint = world;
                double z = Session.Ucs.Origin.Z + options.BasePoint.Z;

                // A point typed as @dx,dy is measured from the base point, as at AutoLISP's getpoint.
                Document.OnOwner(() => Session.SetLastPoint(new GeoPoint3(world.X, world.Y, z)));
            }

            CadPrompt prompt = CadPrompt
                .ForPoint(asked.Text, basePoint, asked.Words, asked.DefaultWord, options.AllowArbitraryInput)
                .MeasuringFromLastPoint();

            if (basePoint.HasValue)
            {
                prompt = prompt.FromZ(Session.Ucs.Origin.Z + options.BasePoint.Z);

                if (options.UseDashedLine)
                {
                    prompt = prompt.WithDashedBand();
                }
            }

            if (options.Keywords.Count > 0)
            {
                prompt = prompt.Refusing("Point or option keyword required.");
            }

            if (options.LimitsChecked)
            {
                prompt = prompt.CheckingLimits();
            }

            if (!options.AllowNone && !options.AllowArbitraryInput && asked.Fallback == null)
            {
                prompt = prompt.RefusingEmpty();
            }

            CadInput input = Ask(asked.Finish(prompt));

            // LASTPOINT stays as it was, the base point and the answer alike (AutoCAD 2021).
            Document.OnOwner(() => Session.SetLastPoint(last));

            var none = default(Point3d);

            if (input.IsEscape)
            {
                return new PromptPointResult(PromptStatus.Cancel, null, none);
            }

            if (input.IsPoint)
            {
                GeoPoint3 at = Session.Ucs.ToUcs(
                    new GeoPoint3(input.Point.X, input.Point.Y, CadCommands.PointElevation(Session, input))
                );
                return new PromptPointResult(PromptStatus.OK, null, new Point3d(at.X, at.Y, at.Z));
            }

            if (input.Kind == CadInputKind.Keyword)
            {
                return new PromptPointResult(PromptStatus.Keyword, asked.Global(input.Text), none);
            }

            if (input.Kind == CadInputKind.Text)
            {
                return new PromptPointResult(PromptStatus.Keyword, input.Text, none);
            }

            if (asked.Fallback != null)
            {
                return new PromptPointResult(PromptStatus.Keyword, asked.Fallback, none);
            }

            return new PromptPointResult(options.AllowNone ? PromptStatus.None : PromptStatus.Keyword, null, none);
        }

        /// <summary>Asks for a text, a word ended by a space or Enter.</summary>
        /// <param name="message">The words asked.</param>
        /// <returns>The answer.</returns>
        public PromptResult GetString(string message) => GetString(new PromptStringOptions(message));

        /// <summary>Asks for a text.</summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the question has keywords.</exception>
        public PromptResult GetString(PromptStringOptions options)
        {
            if (options.Keywords.Count > 0)
            {
                throw new InvalidOperationException("Keywords are not allowed.");
            }

            var asked = new Asked(this, options);
            string fallback = options.UseDefaultValue ? options.DefaultValue ?? string.Empty : null;
            CadPrompt prompt = CadPrompt.ForString(asked.Text, fallback);

            if (fallback != null && fallback.Length == 0)
            {
                prompt = prompt.ShowingEmptyDefault();
            }

            prompt = options.AllowSpaces ? prompt.AllowingSpaces() : prompt.EndingAtSpace();

            CadInput input = Ask(asked.Finish(prompt));

            if (input.IsEscape)
            {
                return new PromptResult(PromptStatus.Cancel, null);
            }

            return new PromptResult(PromptStatus.OK, input.Kind == CadInputKind.Text ? input.Text : fallback);
        }

        /// <summary>Asks for a whole number from -32768 to 32767.</summary>
        /// <param name="message">The words asked.</param>
        /// <returns>The answer.</returns>
        public PromptIntegerResult GetInteger(string message) => GetInteger(new PromptIntegerOptions(message));

        /// <summary>Asks for a whole number.</summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer.</returns>
        public PromptIntegerResult GetInteger(PromptIntegerOptions options)
        {
            string range = string.Format(
                CultureInfo.InvariantCulture,
                "Requires an integer between {0} and {1}.",
                options.LowerLimit,
                options.UpperLimit
            );
            bool limited = options.LowerLimit != short.MinValue || options.UpperLimit != short.MaxValue;
            string fallback = options.UseDefaultValue
                ? options.DefaultValue.ToString(CultureInfo.InvariantCulture)
                : null;

            string Read(string typed, out int value)
            {
                value = 0;
                string digits = typed.StartsWith('+') || typed.StartsWith('-') ? typed.Substring(1) : typed;

                if (digits.Length == 0 || !digits.All(c => c >= '0' && c <= '9'))
                {
                    return NotANumber;
                }

                if (
                    !int.TryParse(typed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value)
                    || value < options.LowerLimit
                    || value > options.UpperLimit
                )
                {
                    return range;
                }

                return Refusal(options, value);
            }

            (PromptStatus status, string text, int number) = AskNumber(
                options,
                fallback,
                options.DefaultValue,
                "Requires an integer value",
                limited ? range : null,
                Read
            );
            return new PromptIntegerResult(status, text, number);
        }

        /// <summary>Asks for a number.</summary>
        /// <param name="message">The words asked.</param>
        /// <returns>The answer.</returns>
        public PromptDoubleResult GetDouble(string message) => GetDouble(new PromptDoubleOptions(message));

        /// <summary>Asks for a number: decimal, with an exponent, or a fraction as 1-1/2.</summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer.</returns>
        public PromptDoubleResult GetDouble(PromptDoubleOptions options)
        {
            string fallback = options.UseDefaultValue
                ? CadCommandContext.FormatLength(Session.Document.Database, options.DefaultValue)
                : null;

            string Read(string typed, out double value) =>
                CadUnits.TryLength(typed, 2, out value) ? Refusal(options, value) : NotANumber;

            (PromptStatus status, string text, double number) = AskNumber(
                options,
                fallback,
                options.DefaultValue,
                "Requires numeric value",
                null,
                Read
            );
            return new PromptDoubleResult(status, text, number);
        }

        /// <summary>Asks for one of some keywords.</summary>
        /// <param name="message">The words asked.</param>
        /// <param name="globalKeywords">The keywords.</param>
        /// <returns>The answer: the status OK and the keyword.</returns>
        public PromptResult GetKeywords(string message, params string[] globalKeywords)
        {
            var options = new PromptKeywordOptions(message);

            foreach (string keyword in globalKeywords ?? Array.Empty<string>())
            {
                options.Keywords.Add(keyword);
            }

            return GetKeywords(options);
        }

        /// <summary>Asks for one of the keywords of the question.</summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer: the status OK and the global name of the keyword.</returns>
        public PromptResult GetKeywords(PromptKeywordOptions options)
        {
            var asked = new Asked(this, options);
            CadPrompt prompt = options.AllowArbitraryInput
                ? CadPrompt.ForKeywordOrText(asked.Text, asked.Words, asked.DefaultWord)
                : CadPrompt.ForKeyword(asked.Text, asked.Words, asked.DefaultWord);

            if (!options.AllowNone && !options.AllowArbitraryInput && asked.Fallback == null)
            {
                prompt = prompt.RefusingEmpty();
            }

            CadInput input = Ask(asked.Finish(prompt));

            if (input.IsEscape)
            {
                return new PromptResult(PromptStatus.Cancel, null);
            }

            if (input.Kind == CadInputKind.Keyword)
            {
                return new PromptResult(PromptStatus.OK, asked.Global(input.Text));
            }

            if (input.Kind == CadInputKind.Text)
            {
                return new PromptResult(PromptStatus.OK, input.Text);
            }

            if (asked.Fallback != null)
            {
                return new PromptResult(PromptStatus.OK, asked.Fallback);
            }

            return new PromptResult(options.AllowNone ? PromptStatus.None : PromptStatus.OK, null);
        }

        private const string NotANumber = "";

        // The words for a number that AllowZero or AllowNegative refuses, null where it is taken.
        private static string Refusal(PromptNumericalOptions options, double value) =>
            CadPrompt.NumberRefusal((options.AllowZero ? 0 : 2) | (options.AllowNegative ? 0 : 4), value);

        private delegate string Reader<T>(string typed, out T value);

        // Asks a number until it is answered: what is typed is read here, as the command line has no prompt for one of them.
        private (PromptStatus, string, T) AskNumber<T>(
            PromptNumericalOptions options,
            string fallback,
            T fallbackValue,
            string requires,
            string requiresRange,
            Reader<T> read
        )
        {
            var asked = new Asked(this, options);
            string notANumber = requires + (options.Keywords.Count > 0 ? " or option keyword." : ".");

            while (true)
            {
                CadInput input = Ask(
                    asked.Finish(CadPrompt.ForKeywordOrText(asked.Text, asked.Words, fallback ?? asked.DefaultWord))
                );

                if (input.IsEscape)
                {
                    return (PromptStatus.Cancel, null, default);
                }

                if (input.Kind == CadInputKind.Keyword)
                {
                    return (PromptStatus.Keyword, asked.Global(input.Text), default);
                }

                string typed = (input.Text ?? string.Empty).Trim();
                string refusal;

                if (input.IsNone || typed.Length == 0)
                {
                    if (fallback != null)
                    {
                        return (PromptStatus.OK, null, fallbackValue);
                    }

                    if (asked.Fallback != null)
                    {
                        return (PromptStatus.Keyword, asked.Fallback, default);
                    }

                    if (options.AllowNone || options.AllowArbitraryInput)
                    {
                        return (options.AllowNone ? PromptStatus.None : PromptStatus.Keyword, null, default);
                    }

                    refusal = requiresRange ?? notANumber;
                }
                else
                {
                    refusal = read(typed, out T value);

                    if (refusal == null)
                    {
                        return (PromptStatus.OK, null, value);
                    }

                    if (refusal == NotANumber)
                    {
                        if (options.AllowArbitraryInput)
                        {
                            return (PromptStatus.Keyword, typed, default);
                        }

                        // Limits of the question's own are what AutoCAD 2021 says for a word too.
                        refusal = requiresRange ?? notANumber;
                    }
                }

                Document.OnOwner(() => Session.Write(refusal));
            }
        }

        private CadInput Ask(CadPrompt prompt)
        {
            CadCodeRun run = CadCodeRun.Current;

            if (run == null)
            {
                Document.VerifyThread();
                return CadCodeRun.AskOutside(Session, prompt);
            }

            if (!ReferenceEquals(run.Session, Session))
            {
                throw new InvalidOperationException("A command asks its questions in its own drawing.");
            }

            return run.Ask(prompt);
        }

        // A question's message and keywords as the command line takes them. The lines before the last of the message are
        // written once; the colon at its end is the command line's to write.
        private sealed class Asked
        {
            private readonly PromptOptions _options;
            private readonly Editor _editor;
            private readonly string[] _hidden;
            private string[] _before;

            internal Asked(Editor editor, PromptOptions options)
            {
                _editor = editor;
                _options = options ?? throw new ArgumentNullException(nameof(options));
                string message = (options.Message ?? string.Empty).Replace("\r\n", "\n");
                int end = message.LastIndexOf('\n');
                _before = end > 0 ? message.Substring(0, end).Split('\n') : Array.Empty<string>();
                Text = message.Substring(end + 1).TrimEnd(' ', ':');

                List<Keyword> shown = options.Keywords.Shown.ToList();
                bool listed = options.AppendKeywordsToMessage && shown.Count > 0;

                // The keywords are the prompt's, which the window offers to click, where what is written is what is typed.
                bool plain = listed && shown.All(k => k.DisplayName == k.LocalName);
                Words = plain ? shown.Select(k => k.LocalName).ToArray() : Array.Empty<string>();

                if (listed && !plain)
                {
                    Text += " [" + string.Join("/", shown.Select(k => k.DisplayName)) + "]";
                }

                // A default keyword is written only with the list, and taken by Enter either way (AutoCAD 2021).
                Keyword fallback = options.Keywords.DefaultKeyword;
                Fallback = fallback?.GlobalName;
                DefaultWord = listed ? fallback?.LocalName : null;

                // Typed but not written: what is left out of the list, and the global names after "_".
                _hidden = options
                    .Keywords.Typed.Where(k => !Words.Contains(k.LocalName))
                    .Select(k => k.LocalName)
                    .Concat(options.Keywords.Typed.Select(k => "_" + k.GlobalName))
                    .ToArray();
            }

            internal string Text { get; }

            internal IReadOnlyList<string> Words { get; }

            internal string DefaultWord { get; }

            /// <summary>Gets the global name of the keyword Enter takes; null for none.</summary>
            internal string Fallback { get; }

            internal CadPrompt Finish(CadPrompt prompt)
            {
                foreach (string line in _before)
                {
                    _editor.Document.OnOwner(() => _editor.Session.Write(line));
                }

                _before = Array.Empty<string>();

                if (prompt.Kind == CadPromptKind.Point || prompt.Kind == CadPromptKind.Keyword)
                {
                    prompt = prompt.WithoutOr();
                }

                if (_hidden.Length > 0)
                {
                    prompt = prompt.Hiding(_hidden);
                }

                if (_options.Keywords.Count == 0 || prompt.Kind == CadPromptKind.String)
                {
                    return prompt;
                }

                // Matched as AutoCAD matches initget's keywords: a short form that no other keyword shares, "b" for "BEta".
                string[] typed = _options
                    .Keywords.Typed.Select(k => k.LocalName)
                    .Concat(_options.Keywords.Typed.Select(k => "_" + k.GlobalName))
                    .ToArray();
                return prompt.Abbreviating(typed, Array.Empty<string>()).WithInitgetKeywords();
            }

            // The global name of the keyword the command line matched.
            internal string Global(string matched) =>
                _options
                    .Keywords.Typed.FirstOrDefault(k =>
                        string.Equals(k.LocalName, matched, StringComparison.OrdinalIgnoreCase)
                        || string.Equals("_" + k.GlobalName, matched, StringComparison.OrdinalIgnoreCase)
                    )
                    ?.GlobalName
                ?? matched;
        }
    }
}
