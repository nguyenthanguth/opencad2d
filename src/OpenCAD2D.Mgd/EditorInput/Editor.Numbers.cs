using System;
using System.Globalization;
using System.Linq;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;

namespace OpenCAD2D.EditorInput
{
    // The questions for points, numbers, texts and keywords.
    public sealed partial class Editor
    {
        private static readonly string NotANumber = string.Empty;

        /// <summary>Asks for a point.</summary>
        /// <param name="message">The words asked.</param>
        /// <returns>The answer.</returns>
        /// <exception cref="ArgumentException">Thrown when the message is null.</exception>
        public PromptPointResult GetPoint(string message) => GetPoint(new PromptPointOptions(Words(message)));

        /// <summary>Asks for a point, with keywords, a base point and what else the options say.</summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer.</returns>
        public PromptPointResult GetPoint(PromptPointOptions options)
        {
            var asked = new Asked(this, options);
            Prompting(_promptingForPoint, options, () => new PromptPointOptionsEventArgs(options));
            PromptPointResult result = AskPoint(options, asked, options.UseBasePoint, false);
            Prompted(_promptedForPoint, () => new PromptPointResultEventArgs(result));
            return result;
        }

        /// <summary>Asks for the corner opposite a point, a rectangle following the cursor.</summary>
        /// <param name="message">The words asked.</param>
        /// <param name="basePoint">The first corner, in the current UCS.</param>
        /// <returns>The answer.</returns>
        public PromptPointResult GetCorner(string message, Point3d basePoint) =>
            GetCorner(new PromptCornerOptions(Words(message), basePoint));

        /// <summary>Asks for the corner opposite <see cref="PromptCornerOptions.BasePoint"/>.</summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer.</returns>
        public PromptPointResult GetCorner(PromptCornerOptions options)
        {
            var asked = new Asked(this, options);
            PromptPointOptions point = Listening ? PointOf(options, options.BasePoint, true) : null;
            Prompting(_promptingForCorner, point, () => new PromptPointOptionsEventArgs(point));
            Prompting(_promptingForPoint, point, () => new PromptPointOptionsEventArgs(point));
            PromptPointResult result = AskPoint(options, asked, true, true);
            Prompted(_promptedForPoint, () => new PromptPointResultEventArgs(result));
            Prompted(_promptedForCorner, () => new PromptPointResultEventArgs(result));
            return result;
        }

        /// <summary>Asks for a distance.</summary>
        /// <param name="message">The words asked.</param>
        /// <returns>The answer.</returns>
        public PromptDoubleResult GetDistance(string message) => GetDistance(new PromptDistanceOptions(Words(message)));

        /// <summary>Asks for a distance: a number typed, two points, or one point from a base point.</summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer.</returns>
        public PromptDoubleResult GetDistance(PromptDistanceOptions options)
        {
            var asked = new Asked(this, options);
            Prompting(_promptingForDistance, options, () => new PromptDistanceOptionsEventArgs(options));
            int flags = options.NumberFlags;
            double? baseZ = null;
            GeoPoint2? basePoint = null;

            if (options.UseBasePoint)
            {
                basePoint = WorldOf(options.BasePoint);
                baseZ = Session.Ucs.Origin.Z + options.BasePoint.Z;
            }

            CadPrompt Make()
            {
                CadPrompt prompt = CadPrompt
                    .ForDistance(asked.Text, basePoint, asked.Words, Shown(options, asked))
                    .RefusingNumbers(flags);

                if (options.Keywords.Count > 0)
                {
                    prompt = prompt.SayingKeywords();
                }

                prompt = options.Only2d ? prompt.Planar() : prompt.In3D(baseZ);

                if (options.UseDashedLine)
                {
                    prompt = prompt.WithDashedBand();
                }

                if (
                    !options.AllowNone
                    && !options.AllowArbitraryInput
                    && !options.HasDefaultValue
                    && asked.Fallback == null
                )
                {
                    prompt = prompt.RefusingEmpty();
                }

                return options.AllowArbitraryInput ? prompt.AcceptingText() : prompt;
            }

            PromptDoubleResult result = AskMeasure(
                options,
                asked,
                new Measure
                {
                    Make = Make,
                    BasePoint = options.UseBasePoint ? options.BasePoint : (Point3d?)null,
                    Fallback = options.UseDefaultValue ? options.Fallback : (double?)null,
                    AllowNone = options.AllowNone,
                    Arbitrary = options.AllowArbitraryInput,
                    Flags = flags,
                    // "-0" is 0 (AutoCAD 2021).
                    Value = (prompt, input) => input.Number + 0.0,
                }
            );
            Prompted(_promptedForDistance, () => new PromptDoubleResultEventArgs(result));
            return result;
        }

        /// <summary>Asks for an angle.</summary>
        /// <param name="message">The words asked.</param>
        /// <returns>The answer, in radians.</returns>
        public PromptDoubleResult GetAngle(string message) => GetAngle(new PromptAngleOptions(Words(message)));

        /// <summary>Asks for an angle: typed in the drawing's units, or the direction of two points.</summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer, in radians from 0 to a whole turn.</returns>
        public PromptDoubleResult GetAngle(PromptAngleOptions options)
        {
            var asked = new Asked(this, options);
            Prompting(_promptingForAngle, options, () => new PromptAngleOptionsEventArgs(options));
            int flags = options.AllowZero ? 0 : 2;
            GeoPoint2? basePoint = options.UseBasePoint ? WorldOf(options.BasePoint) : (GeoPoint2?)null;

            CadPrompt Make()
            {
                CadPrompt prompt = CadPrompt
                    .ForAngle(asked.Text, basePoint, asked.Words, Shown(options, asked))
                    .RefusingNumbers(flags);

                if (options.Keywords.Count > 0)
                {
                    prompt = prompt.SayingKeywords();
                }

                if (!options.UseAngleBase)
                {
                    prompt = prompt.FromEast();
                }

                if (options.UseDashedLine)
                {
                    prompt = prompt.WithDashedBand();
                }

                if (
                    !options.AllowNone
                    && !options.AllowArbitraryInput
                    && !options.HasDefaultValue
                    && asked.Fallback == null
                )
                {
                    prompt = prompt.RefusingEmpty();
                }

                return options.AllowArbitraryInput ? prompt.AcceptingText() : prompt;
            }

            PromptDoubleResult result = AskMeasure(
                options,
                asked,
                new Measure
                {
                    Make = Make,
                    BasePoint = options.UseBasePoint ? options.BasePoint : (Point3d?)null,
                    Fallback = options.UseDefaultValue ? options.Fallback : (double?)null,
                    AllowNone = options.AllowNone,
                    Arbitrary = options.AllowArbitraryInput,
                    Flags = flags,
                    Value = (prompt, input) => Session.MeasuredAngle(prompt, input.Number, input.Text),
                }
            );
            Prompted(_promptedForAngle, () => new PromptDoubleResultEventArgs(result));
            return result;
        }

        /// <summary>Asks for a text, a word ended by a space or Enter.</summary>
        /// <param name="message">The words asked.</param>
        /// <returns>The answer.</returns>
        public PromptResult GetString(string message) => GetString(new PromptStringOptions(Words(message)));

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
            Prompting(_promptingForString, options, () => new PromptStringOptionsEventArgs(options));
            string fallback = options.UseDefaultValue ? options.Fallback : null;
            CadPrompt prompt = CadPrompt.ForString(asked.Text, fallback);

            if (fallback != null && fallback.Length == 0)
            {
                prompt = prompt.ShowingEmptyDefault();
            }

            prompt = options.AllowSpaces ? prompt.AllowingSpaces() : prompt.EndingAtSpace();

            CadInput input = Ask(asked.Finish(prompt));
            PromptResult result = input.IsEscape
                ? new PromptResult(PromptStatus.Cancel, null)
                : new PromptResult(PromptStatus.OK, input.Kind == CadInputKind.Text ? input.Text : fallback);
            Prompted(_promptedForString, () => new PromptStringResultEventArgs(Told(result)));
            return result;
        }

        /// <summary>Asks for a whole number from -32768 to 32767.</summary>
        /// <param name="message">The words asked.</param>
        /// <returns>The answer.</returns>
        public PromptIntegerResult GetInteger(string message) => GetInteger(new PromptIntegerOptions(Words(message)));

        /// <summary>Asks for a whole number.</summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer.</returns>
        public PromptIntegerResult GetInteger(PromptIntegerOptions options)
        {
            var asked = new Asked(this, options);
            Prompting(_promptingForInteger, options, () => new PromptIntegerOptionsEventArgs(options));
            bool keywords = options.Keywords.Count > 0;
            bool limited = options.LowerLimit != int.MinValue || options.UpperLimit != int.MaxValue;

            string Between(int lower, int upper) =>
                string.Format(CultureInfo.InvariantCulture, "Requires an integer between {0} and {1}", lower, upper)
                + (keywords ? ", or option keyword." : ".");

            // The limits said are those of the question, the lower raised to what AllowNegative and AllowZero leave.
            int said = options.AllowNegative ? options.LowerLimit : Math.Max(options.LowerLimit, 0);

            if (!options.AllowZero && said == 0)
            {
                said = 1;
            }

            string range = Between(said, options.UpperLimit);
            string wanted =
                !options.AllowNegative && !options.AllowZero ? "a positive nonzero integer"
                : !options.AllowNegative ? "a positive integer"
                : !options.AllowZero ? "a nonzero integer"
                : "an integer value";
            string notANumber = limited ? range : "Requires " + wanted + (keywords ? " or option keyword." : ".");

            string Read(string typed, out int value)
            {
                value = 0;
                string digits = typed.StartsWith('+') || typed.StartsWith('-') ? typed.Substring(1) : typed;

                if (digits.Length == 0 || !digits.All(c => c >= '0' && c <= '9'))
                {
                    return NotANumber;
                }

                bool parsed = int.TryParse(
                    typed,
                    NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture,
                    out value
                );

                // An answer is of 16 bits; AutoCAD 2021 refuses "-0" so too.
                if (!parsed || value < short.MinValue || value > short.MaxValue || (value == 0 && typed[0] == '-'))
                {
                    // Any text answers a question that takes any, a number too long among them.
                    return options.AllowArbitraryInput ? NotANumber
                        : limited ? range
                        : Between(short.MinValue, short.MaxValue);
                }

                // Where any text answers, a number out of the limits is such a text (AutoCAD 2021).
                if (value < options.LowerLimit || value > options.UpperLimit)
                {
                    return options.AllowArbitraryInput ? NotANumber : range;
                }

                string refusal = CadPrompt.NumberRefusal(options.NumberFlags, value);
                return refusal != null && limited ? range : refusal;
            }

            (PromptStatus status, string text, int number) = AskNumber(
                options,
                asked,
                options.UseDefaultValue,
                options.Fallback,
                notANumber,
                Read
            );
            var result = new PromptIntegerResult(status, text, number);
            Prompted(_promptedForInteger, () => new PromptIntegerResultEventArgs(result));
            return result;
        }

        /// <summary>Asks for a number.</summary>
        /// <param name="message">The words asked.</param>
        /// <returns>The answer.</returns>
        public PromptDoubleResult GetDouble(string message) => GetDouble(new PromptDoubleOptions(Words(message)));

        /// <summary>Asks for a number: decimal, with an exponent, or a fraction as 1-1/2.</summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer.</returns>
        public PromptDoubleResult GetDouble(PromptDoubleOptions options)
        {
            var asked = new Asked(this, options);
            Prompting(_promptingForDouble, options, () => new PromptDoubleOptionsEventArgs(options));

            string Read(string typed, out double value)
            {
                if (!CadUnits.TryLength(typed, 2, out value))
                {
                    return NotANumber;
                }

                value += 0.0;
                return CadPrompt.NumberRefusal(options.NumberFlags, value);
            }

            (PromptStatus status, string text, double number) = AskNumber(
                options,
                asked,
                options.UseDefaultValue,
                options.Fallback,
                "Requires numeric value" + (options.Keywords.Count > 0 ? " or option keyword." : "."),
                Read
            );
            var result = new PromptDoubleResult(status, text, number);
            Prompted(_promptedForDouble, () => new PromptDoubleResultEventArgs(result));
            return result;
        }

        /// <summary>Asks for one of some keywords.</summary>
        /// <param name="message">The words asked.</param>
        /// <param name="globalKeywords">The keywords.</param>
        /// <returns>The answer: the status OK and the keyword.</returns>
        public PromptResult GetKeywords(string message, params string[] globalKeywords)
        {
            var options = new PromptKeywordOptions(Words(message));

            foreach (string keyword in globalKeywords)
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
            Prompting(_promptingForKeyword, options, () => new PromptKeywordOptionsEventArgs(options));
            CadPrompt prompt = options.AllowArbitraryInput
                ? CadPrompt.ForKeywordOrText(asked.Text, asked.Words, asked.DefaultWord)
                : CadPrompt.ForKeyword(asked.Text, asked.Words, asked.DefaultWord);

            if (!options.AllowNone && !options.AllowArbitraryInput && asked.Fallback == null)
            {
                prompt = prompt.RefusingEmpty();
            }

            CadInput input = Ask(asked.Finish(prompt));
            PromptResult result =
                input.IsEscape ? new PromptResult(PromptStatus.Cancel, null)
                : input.Kind == CadInputKind.Keyword ? new PromptResult(PromptStatus.OK, asked.Global(input.Text))
                : input.Kind == CadInputKind.Text ? new PromptResult(PromptStatus.OK, input.Text)
                : asked.Fallback != null ? new PromptResult(PromptStatus.OK, asked.Fallback)
                : new PromptResult(options.AllowNone ? PromptStatus.None : PromptStatus.OK, null);
            Prompted(_promptedForKeyword, () => new PromptStringResultEventArgs(Told(result)));
            return result;
        }

        private static string Words(string message) =>
            message ?? throw new ArgumentException("Value does not fall within the expected range.");

        // What the events of texts and keywords say: the status Keyword where there is a word (AutoCAD 2021).
        private static PromptResult Told(PromptResult result) =>
            result.Status == PromptStatus.OK && result.StringResult.Length > 0
                ? new PromptResult(PromptStatus.Keyword, result.StringResult)
                : result;

        private GeoPoint2 WorldOf(Point3d point) => Session.Ucs.ToWorld(new GeoPoint2(point.X, point.Y));

        // A point typed as @dx,dy is measured from the base point, as at AutoLISP's getpoint; LASTPOINT stays as it was.
        private CadInput AskFrom(Point3d? basePoint, CadPrompt prompt)
        {
            GeoPoint3 last = Session.LastPoint3;

            if (basePoint.HasValue)
            {
                GeoPoint2 world = WorldOf(basePoint.Value);
                double z = Session.Ucs.Origin.Z + basePoint.Value.Z;
                Document.OnOwner(() => Session.SetLastPoint(new GeoPoint3(world.X, world.Y, z)));
            }

            CadInput input = Ask(prompt);
            Document.OnOwner(() => Session.SetLastPoint(last));
            return input;
        }

        private PromptPointResult AskPoint(PromptCornerOptions options, Asked asked, bool fromBase, bool corner)
        {
            GeoPoint2? basePoint = fromBase ? WorldOf(options.BasePoint) : (GeoPoint2?)null;
            CadPrompt prompt = CadPrompt
                .ForPoint(asked.Text, basePoint, asked.Words, asked.DefaultWord, options.AllowArbitraryInput)
                .MeasuringFromLastPoint();

            if (fromBase)
            {
                prompt = prompt.FromZ(Session.Ucs.Origin.Z + options.BasePoint.Z);

                if (options.UseDashedLine)
                {
                    prompt = prompt.WithDashedBand();
                }
            }

            if (corner)
            {
                prompt = prompt.AsCorner();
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

            CadInput input = AskFrom(fromBase ? options.BasePoint : (Point3d?)null, asked.Finish(prompt));
            var none = default(Point3d);

            if (input.IsEscape)
            {
                return new PromptPointResult(PromptStatus.Cancel, null, none);
            }

            if (input.IsPoint)
            {
                return new PromptPointResult(PromptStatus.OK, null, PointAnswered(input));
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

        private Point3d PointAnswered(CadInput input)
        {
            GeoPoint3 at = Session.Ucs.ToUcs(
                new GeoPoint3(input.Point.X, input.Point.Y, CadCommands.PointElevation(Session, input))
            );
            return new Point3d(at.X, at.Y, at.Z);
        }

        // What is written in angle brackets: the value Enter gives, else the default keyword.
        private static string Shown(PromptOptions options, Asked asked) =>
            options.HasDefaultValue ? options.DefaultText() : asked.DefaultWord;

        // How a distance or an angle is asked.
        private sealed class Measure
        {
            public Func<CadPrompt> Make;
            public Point3d? BasePoint;
            public double? Fallback;
            public bool AllowNone;
            public bool Arbitrary;
            public int Flags;
            public Func<CadPrompt, CadInput, double> Value;
        }

        // Asked until it is taken; each time is a question for a point too, as AutoCAD's events say.
        private PromptDoubleResult AskMeasure(PromptOptions options, Asked asked, Measure how)
        {
            while (true)
            {
                PromptPointOptions point = Listening
                    ? PointOf(options, how.BasePoint ?? default, how.BasePoint.HasValue)
                    : null;
                Prompting(_promptingForPoint, point, () => new PromptPointOptionsEventArgs(point));
                CadPrompt prompt = asked.Finish(how.Make());
                CadInput input = AskFrom(how.BasePoint, prompt);
                Prompted(_promptedForPoint, () => new PromptPointResultEventArgs(PointTold(asked, input)));
                string refusal;

                if (input.IsEscape)
                {
                    return new PromptDoubleResult(PromptStatus.Cancel, null, 0.0);
                }

                if (input.Kind == CadInputKind.Keyword)
                {
                    return new PromptDoubleResult(PromptStatus.Keyword, asked.Global(input.Text), 0.0);
                }

                if (input.Kind == CadInputKind.Number)
                {
                    double value = how.Value(prompt, input);
                    refusal = CadPrompt.NumberRefusal(how.Flags, value);

                    if (refusal == null)
                    {
                        return new PromptDoubleResult(PromptStatus.OK, null, value);
                    }
                }
                else if (input.Kind == CadInputKind.Text && how.Arbitrary)
                {
                    return new PromptDoubleResult(PromptStatus.Keyword, input.Text, 0.0);
                }
                else if (input.IsNone && how.Fallback.HasValue)
                {
                    return new PromptDoubleResult(PromptStatus.OK, null, how.Fallback.Value);
                }
                else if (input.IsNone && asked.Fallback != null)
                {
                    return new PromptDoubleResult(PromptStatus.Keyword, asked.Fallback, 0.0);
                }
                else if (input.IsNone && (how.AllowNone || how.Arbitrary))
                {
                    PromptStatus status = how.AllowNone ? PromptStatus.None : PromptStatus.Keyword;
                    return new PromptDoubleResult(status, null, 0.0);
                }
                else
                {
                    refusal = CadCommandSession.Refused(prompt);
                }

                Document.OnOwner(() => Session.Write(refusal));
            }
        }

        private PromptPointResult PointTold(Asked asked, CadInput input)
        {
            if (input.IsEscape)
            {
                return new PromptPointResult(PromptStatus.Cancel, null, default);
            }

            if (input.IsPoint)
            {
                return new PromptPointResult(PromptStatus.OK, null, PointAnswered(input));
            }

            return input.Kind == CadInputKind.Keyword
                ? new PromptPointResult(PromptStatus.Keyword, asked.Global(input.Text), default)
                : new PromptPointResult(PromptStatus.Keyword, input.Text, default);
        }

        private delegate string Reader<T>(string typed, out T value);

        // Asks a number until it is answered: what is typed is read here, as the command line has no prompt for one of them.
        private (PromptStatus, string, T) AskNumber<T>(
            PromptNumericalOptions options,
            Asked asked,
            bool useFallback,
            T fallbackValue,
            string notANumber,
            Reader<T> read
        )
        {
            string shown = Shown(options, asked);

            while (true)
            {
                CadInput input = Ask(asked.Finish(CadPrompt.ForKeywordOrText(asked.Text, asked.Words, shown)));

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
                    if (useFallback)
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

                    refusal = notANumber;
                }
                else
                {
                    refusal = read(typed, out T value);

                    if (refusal == null)
                    {
                        return (PromptStatus.OK, null, value);
                    }

                    if (ReferenceEquals(refusal, NotANumber))
                    {
                        if (options.AllowArbitraryInput)
                        {
                            return (PromptStatus.Keyword, typed, default);
                        }

                        refusal = notANumber;
                    }
                }

                Document.OnOwner(() => Session.Write(refusal));
            }
        }
    }
}
