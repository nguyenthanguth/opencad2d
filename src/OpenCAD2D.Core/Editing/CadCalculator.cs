using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GeometryHelper;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;

namespace OpenCAD2D
{
    /// <summary>
    /// A value of the geometry calculator: a whole number, a real number or a vector (a point) of three coordinates, as
    /// AutoCAD's CAL keeps them.
    /// </summary>
    public readonly struct CadCalcValue
    {
        private CadCalcValue(bool isVector, bool isInteger, double x, double y, double z)
        {
            IsVector = isVector;
            IsInteger = isInteger;
            X = x;
            Y = y;
            Z = z;
        }

        /// <summary>Gets whether the value is a vector.</summary>
        public bool IsVector { get; }

        /// <summary>Gets whether the value is a whole number, as 1+2*3 is.</summary>
        public bool IsInteger { get; }

        /// <summary>Gets the number, or the X of a vector.</summary>
        public double X { get; }

        /// <summary>Gets the Y of a vector; nought for a number.</summary>
        public double Y { get; }

        /// <summary>Gets the Z of a vector; nought for a number.</summary>
        public double Z { get; }

        /// <summary>Gets the number; the X of a vector.</summary>
        public double Number => X;

        /// <summary>Gets the vector as a point; a number gives (number, 0, 0).</summary>
        public GeoPoint3 Point => new GeoPoint3(X, Y, Z);

        /// <summary>Makes a real number.</summary>
        /// <param name="value">The number.</param>
        /// <returns>The value.</returns>
        public static CadCalcValue Real(double value) => new CadCalcValue(false, false, value, 0.0, 0.0);

        /// <summary>Makes a whole number.</summary>
        /// <param name="value">The number.</param>
        /// <returns>The value.</returns>
        public static CadCalcValue Integer(long value) => new CadCalcValue(false, true, value, 0.0, 0.0);

        /// <summary>Makes a vector.</summary>
        /// <param name="x">The X.</param>
        /// <param name="y">The Y.</param>
        /// <param name="z">The Z.</param>
        /// <returns>The value.</returns>
        public static CadCalcValue Vector(double x, double y, double z) => new CadCalcValue(true, false, x, y, z);

        /// <summary>
        /// Writes the value as AutoCAD 2021's CAL writes it on the command line, whatever the drawing's units: a whole number
        /// as 7, a real number to nine significant digits (6, 0.333333333, 53.1301024, 1e+10), a vector as 120,80,0.
        /// </summary>
        /// <returns>The text.</returns>
        public override string ToString()
        {
            if (IsVector)
            {
                return Write(X) + "," + Write(Y) + "," + Write(Z);
            }

            return IsInteger ? ((long)X).ToString(CultureInfo.InvariantCulture) : Write(X);
        }

        /// <summary>Writes the value as QuickCalc puts it into its input, which CAL reads back: 7, 1.41421, [1,2,0].</summary>
        /// <returns>The text.</returns>
        public string ToInput()
        {
            if (IsVector)
            {
                return "[" + Plain(X) + "," + Plain(Y) + "," + Plain(Z) + "]";
            }

            return IsInteger ? ((long)X).ToString(CultureInfo.InvariantCulture) : Plain(X);
        }

        private static string Plain(double value)
        {
            if (value == 0.0)
            {
                return "0";
            }

            double abs = Math.Abs(value);

            if (abs < 1E-9 || abs >= 1E15)
            {
                return value.ToString("R", CultureInfo.InvariantCulture).Replace('E', 'e');
            }

            string text = value.ToString("0.##########", CultureInfo.InvariantCulture);

            if (abs > int.MaxValue && text.IndexOf('.') < 0)
            {
                text += ".0";
            }

            return text;
        }

        /// <summary>
        /// Writes the value as the text AutoCAD types into the prompt a transparent CAL answers: the number, or x,y,z, to every
        /// digit it holds.
        /// </summary>
        /// <returns>The text.</returns>
        public string ToTyped()
        {
            if (IsVector)
            {
                return Typed(X) + "," + Typed(Y) + "," + Typed(Z);
            }

            return IsInteger ? ((long)X).ToString(CultureInfo.InvariantCulture) : Typed(X);
        }

        // Past an exponent of 99 the number is written in digits, as a typed number with such an exponent is refused (CadUnits.TryReal).
        private static string Typed(double value)
        {
            string text = (value == 0.0 ? 0.0 : value).ToString("R", CultureInfo.InvariantCulture);
            return Guard.IsFinite(value) && !CadUnits.TryReal(text, out _)
                ? CadSystemVariable.RoundTripPlain(value)
                : text;
        }

        // The %.9g of C: nine significant digits, the plain form or the one with an exponent, whichever C picks, no trailing zeros.
        private static string Write(double value) =>
            (value == 0.0 ? 0.0 : value).ToString("G9", CultureInfo.InvariantCulture).Replace('E', 'e');
    }

    /// <summary>A mistake in an expression of the geometry calculator, its message in AutoCAD 2021's words.</summary>
    public sealed class CadCalcException : Exception
    {
        /// <summary>Makes the mistake.</summary>
        /// <param name="message">What AutoCAD says: "Division by 0", "Function FOO doesn't exist".</param>
        public CadCalcException(string message)
            : base(message) { }
    }

    /// <summary>What an expression asks for in the drawing, in the order it asks: a point, an object to snap to, a circle or an arc.</summary>
    public enum CadCalcInputKind
    {
        /// <summary>A point, <c>cur</c>: "&gt;&gt; Enter a point:".</summary>
        Point,

        /// <summary>An object, and the object snap of it that gives a point: "&gt;&gt; Select entity for END snap:".</summary>
        Snap,

        /// <summary>A circle, an arc or a polyline segment, whose radius <c>rad</c> gives: "&gt;&gt; Select circle, arc or polyline segment for RAD function:".</summary>
        Radius,

        /// <summary>A circle, an arc or a polyline, whose unit normal <c>nor</c> / <c>nor()</c> gives: "&gt;&gt; Select circle, arc or polyline for NOR function:".</summary>
        Normal,
    }

    /// <summary>One thing an expression of the geometry calculator asks for in the drawing before it can be worked out.</summary>
    public sealed class CadCalcInput
    {
        private readonly string _prompt;

        internal CadCalcInput(
            CadCalcInputKind kind,
            string mode,
            string prompt = null,
            bool mustDifferFromPrevious = false
        )
        {
            Kind = kind;
            Mode = mode;
            _prompt = prompt;
            MustDifferFromPrevious = mustDifferFromPrevious;
        }

        /// <summary>Gets what is asked for.</summary>
        public CadCalcInputKind Kind { get; }

        /// <summary>Gets the object snap of a <see cref="CadCalcInputKind.Snap"/>: END, INS, INT, MID, CEN, NEA, NOD, QUA, PER or TAN; empty for the others.</summary>
        public string Mode { get; }

        /// <summary>Gets whether this snap pick must differ from the preceding snap pick (the second endpoint of <c>vee1</c>).</summary>
        internal bool MustDifferFromPrevious { get; }

        /// <summary>Gets the prompt AutoCAD asks it with, without the colon.</summary>
        public string Prompt =>
            _prompt
            ?? (
                Kind == CadCalcInputKind.Point ? CadTexts.Get("cmd.calculator.enter-a-point")
                : Kind == CadCalcInputKind.Snap ? CadTexts.Format("cmd.calculator.select-entity-for-snap", Mode)
                : Kind == CadCalcInputKind.Normal ? CadTexts.Get("cmd.calculator.select-circle-arc-or-polyline-for")
                : CadTexts.Get("cmd.calculator.select-circle-arc-or-polyline-segment")
            );
    }

    /// <summary>
    /// The geometry calculator of CAL and QuickCalc, as AutoCAD 2021's: numbers (including feet-inches, DMS, radians,
    /// grads, surveyor bearings and cardinal directions <c>E</c>/<c>N</c>/<c>W</c>/<c>S</c>), vectors written Cartesian
    /// <c>[x,y,z]</c> (a missing coordinate nought), polar <c>[r&lt;ang]</c>, cylindrical <c>[r&lt;ang,z]</c> (obeying
    /// <c>ANGBASE</c>/<c>ANGDIR</c>), spherical <c>[r&lt;ang1&lt;ang2]</c>, relative <c>[@...]</c>, WCS <c>[*...]</c>,
    /// relative WCS <c>[@*...]</c> and bare <c>@</c>, operators <c>+ - * / ^ &amp;</c> (cross product) and brackets,
    /// functions <c>sin cos tang asin acos atan</c> (in degrees), <c>ln log exp exp10 sqr sqrt abs round trunc r2d d2r</c>
    /// (<c>abs</c> of a vector is its length), the constant <c>pi</c>, point functions <c>dist(p1,p2)</c>, <c>ang</c>
    /// (1 to 4 arguments), <c>ill(p1,p2,p3,p4)</c>, <c>ilp</c>, <c>vec</c>, <c>vec1</c>, <c>nor</c>, <c>dpl</c>,
    /// <c>dpp</c>, <c>plt</c>, <c>pld</c>, <c>cvunit(value,from,to)</c> (scalars and vectors via the shared
    /// <c>acad.unt</c> unit table), drawing picks (<c>cur</c>, <c>rad</c>, interactive <c>nor</c>/<c>nor()</c>, snaps
    /// <c>end ins int mid cen nea nod qua per tan</c> with optional leading <c>_</c>, and <c>mee</c>, <c>vee</c>,
    /// <c>vee1</c>, <c>dee</c>, <c>ille</c> via <see cref="Inputs"/>), and in a drawing session <c>getvar(name)</c>,
    /// <c>w2u</c>/<c>u2w</c>, <c>rot</c>, <c>xof</c>, <c>yof</c>, <c>zof</c>, <c>xyof</c>, <c>xzof</c>, <c>yzof</c>,
    /// <c>rxof</c>, <c>ryof</c>, <c>rzof</c>, AutoLISP variable reads and top-level <c>x=expr</c> assignment.
    /// </summary>
    /// <remarks>
    /// <c>1+2*3</c> is 7, <c>sqrt(16)+2</c> 6, <c>dist([0,0],[300,400])</c> 500, <c>ang([0,0],[300,400])</c> 53.1301024 and
    /// <c>[100,50]+[20,30]</c> 120,80,0, as CAL writes them (<see cref="CadCalcValue.ToString"/>). A number added to a vector is
    /// refused as AutoCAD refuses it: "Operators '+', '-' require operands of the same type".
    /// </remarks>
    public static class CadCalculator
    {
        private static readonly HashSet<string> RealFunctions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "SIN",
            "COS",
            "TANG",
            "ASIN",
            "ACOS",
            "ATAN",
            "LN",
            "LOG",
            "EXP",
            "EXP10",
            "SQR",
            "SQRT",
            "ABS",
            "ROUND",
            "TRUNC",
            "R2D",
            "D2R",
        };

        // The object snaps a name picks an object for: end snaps its ends, tan the point a line from the last point touches.
        private static readonly HashSet<string> SnapNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "END",
            "INS",
            "INT",
            "MID",
            "CEN",
            "NEA",
            "NOD",
            "QUA",
            "PER",
            "TAN",
        };

        // The functions of points, which take their arguments in brackets.
        private static readonly HashSet<string> PointFunctions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "DIST",
            "ANG",
            "ILL",
            "ILP",
            "VEC",
            "VEC1",
            "NOR",
            "DPL",
            "DPP",
            "PLT",
            "PLD",
            "CVUNIT",
        };

        // The names of the functions and constants that take the place of a variable's name, which getvar refuses: getvar(pi) is
        // asked for a name, as getvar(1) is.
        private static readonly HashSet<string> KnownNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "PI",
            "CUR",
            "RAD",
            "MEE",
            "VEE",
            "VEE1",
            "DEE",
            "ILLE",
            "GETVAR",
            "ROT",
        };

        // w2u, u2w and the functions that take a vector apart, each as AutoCAD spells it in its messages.
        private static readonly Dictionary<string, string> VectorFunctions = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase
        )
        {
            { "W2U", "W2U" },
            { "U2W", "U2W" },
            { "XOF", "Xof" },
            { "YOF", "Yof" },
            { "ZOF", "Zof" },
            { "XYOF", "XYof" },
            { "XZOF", "XZof" },
            { "YZOF", "YZof" },
            { "RXOF", "rXof" },
            { "RYOF", "rYof" },
            { "RZOF", "rZof" },
        };

        /// <summary>Counts the points an expression picks in the drawing: each <c>cur</c> in it, as CAL asks one "&gt;&gt; Enter a point:" for each.</summary>
        /// <param name="expression">The expression.</param>
        /// <returns>How many.</returns>
        public static int PointsPicked(string expression)
        {
            int count = 0;

            foreach (CadCalcInput input in Inputs(expression))
            {
                if (input.Kind == CadCalcInputKind.Point)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// Lists what an expression asks for in the drawing, in the order CAL asks it: <c>dist(end,end)</c> two object snaps,
        /// <c>cur</c> a point, <c>rad</c> a radius, <c>vee</c> two END snaps. An expression that is wrong from some place on lists
        /// what comes before it.
        /// </summary>
        /// <param name="expression">The expression.</param>
        /// <returns>The inputs.</returns>
        public static IReadOnlyList<CadCalcInput> Inputs(string expression)
        {
            var record = new List<CadCalcInput>();

            try
            {
                var parser = new Parser(expression ?? string.Empty, null, record, null);
                parser.TopExpression(out _);
            }
            catch (CadCalcException)
            {
                // What was found before the mistake is what CAL asks first.
            }

            return record;
        }

        /// <summary>Evaluates an expression whose points <c>cur</c> are given.</summary>
        /// <param name="expression">The expression.</param>
        /// <param name="picked">The points <c>cur</c> takes, in the order the expression names them; null where it names none.</param>
        /// <returns>The value.</returns>
        /// <exception cref="CadCalcException">Thrown when the expression is wrong, in AutoCAD's words.</exception>
        public static CadCalcValue Evaluate(string expression, IReadOnlyList<GeoPoint3> picked = null)
        {
            var answers = new List<CadCalcValue>();

            if (picked != null)
            {
                foreach (GeoPoint3 point in picked)
                {
                    answers.Add(CadCalcValue.Vector(point.X, point.Y, point.Z));
                }
            }

            return Evaluate(expression, answers);
        }

        /// <summary>Evaluates an expression whose inputs are given.</summary>
        /// <param name="expression">The expression.</param>
        /// <param name="answers">What <see cref="Inputs"/> lists, in that order: a vector for a point or an object snap, a number for a radius.</param>
        /// <returns>The value.</returns>
        /// <exception cref="CadCalcException">Thrown when the expression is wrong, in AutoCAD's words.</exception>
        public static CadCalcValue Evaluate(string expression, IReadOnlyList<CadCalcValue> answers) =>
            Evaluate(expression, answers, null);

        /// <summary>
        /// Evaluates an expression whose inputs are given, in a drawing: <c>getvar</c> reads the system variables the session
        /// knows, and <c>w2u</c> and <c>u2w</c> change points between the world coordinate system and the session's current
        /// user coordinate system.
        /// </summary>
        /// <param name="expression">The expression.</param>
        /// <param name="answers">What <see cref="Inputs"/> lists, in that order: a vector for a point or an object snap, a number for a radius.</param>
        /// <param name="session">The command line of the drawing; null for none, as the other overload: no variable is known and the user system is the world one.</param>
        /// <returns>The value.</returns>
        /// <exception cref="CadCalcException">Thrown when the expression is wrong, in AutoCAD's words.</exception>
        public static CadCalcValue Evaluate(
            string expression,
            IReadOnlyList<CadCalcValue> answers,
            CadCommandSession session
        )
        {
            var parser = new Parser(expression ?? string.Empty, answers, null, session);
            CadCalcValue value = parser.TopExpression(out string assignTarget);
            parser.SkipSpaces();

            if (!parser.AtEnd)
            {
                char c = parser.Current;
                throw new CadCalcException(
                    c == ')' || c == '(' || c == '.' || c == '@' || c == '=' || char.IsLetterOrDigit(c)
                        ? CadTexts.Get("error.calculator.wrong-syntax-of-expression")
                        : CadTexts.Format("error.calculator.illegal-character", c)
                );
            }

            if (assignTarget != null && session != null)
            {
                session.Lisp.SetValue(assignTarget, ToLispValue(value));
            }

            return value;
        }

        /// <summary>Converts a calculator value into an AutoLISP value: int, double, or 3D point list.</summary>
        internal static object ToLispValue(CadCalcValue value)
        {
            if (value.IsVector)
            {
                return LispInterpreter.ListOf(new object[] { value.X, value.Y, value.Z });
            }

            return value.IsInteger ? (object)(int)(long)value.X : value.Number;
        }

        /// <summary>Converts a world point into the active UCS, cleaning floating-point noise near zero.</summary>
        internal static GeoPoint3 ToUcs(CadUcs ucs, GeoPoint3 world)
        {
            if (ucs == null || ucs.IsWorld)
            {
                return world;
            }

            GeoPoint3 point = ucs.ToUcs(world);
            double scale = (world - GeoPoint3.Origin).Length + (ucs.Origin - GeoPoint3.Origin).Length;
            return CleanCoordinateNoise(point, scale);
        }

        private static GeoPoint3 ToWorld(CadUcs ucs, GeoPoint3 local)
        {
            if (ucs == null || ucs.IsWorld)
            {
                return local;
            }

            GeoPoint3 point = ucs.ToWorld(local);
            double scale = (local - GeoPoint3.Origin).Length + (ucs.Origin - GeoPoint3.Origin).Length;
            return CleanCoordinateNoise(point, scale);
        }

        private static GeoPoint3 CleanCoordinateNoise(GeoPoint3 point, double scale)
        {
            double snap = 1E-14 * scale;
            return new GeoPoint3(
                Math.Abs(point.X) < snap ? 0.0 : point.X,
                Math.Abs(point.Y) < snap ? 0.0 : point.Y,
                Math.Abs(point.Z) < snap ? 0.0 : point.Z
            );
        }

        private sealed class Parser
        {
            private const string GetVarForm = "GETVAR(AutoCAD_system_variable)";
            private const string RotForm = "ROT(p,origin,angle) or ROT(p,p1ax,p2ax,angle)"; // not translated: the syntax of a function
            private const string AngForm = "ANG(v), ANG(p1,p2), ANG(apex,p1,p2), ANG(apex,p1,p2,p)";
            private const string NorForm = "NOR, NOR(v), NOR(p1,p2), NOR(p1,p2,p3)"; // not translated: the syntax of a function
            private const string CvUnitForm = "CVUNIT(value,from_units,to_units)";
            private static readonly string IntRangeError = CadTexts.Get(
                "cmd.calculator.integer-numbers-must-be-between-2147483647"
            );
            private const int MaxDepth = 128;

            private readonly string _text;
            private readonly IReadOnlyList<CadCalcValue> _answers;
            private readonly List<CadCalcInput> _record;
            private readonly CadCommandSession _session;
            private int _at;
            private int _next;
            private int _depth;

            private void Enter()
            {
                if (++_depth > MaxDepth)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.expression-is-too-complex"));
                }
            }

            public Parser(
                string text,
                IReadOnlyList<CadCalcValue> answers,
                List<CadCalcInput> record,
                CadCommandSession session
            )
            {
                _text = text;
                _session = session;
                _answers = answers;
                _record = record;
            }

            public bool AtEnd => _at >= _text.Length;

            public char Current => _text[_at];

            // Listing the inputs works the expression through with a stand-in for each, no sum done.
            private bool IsListing => _record != null;

            public void SkipSpaces()
            {
                while (!AtEnd && char.IsWhiteSpace(Current))
                {
                    _at++;
                }
            }

            private bool Take(char c)
            {
                SkipSpaces();

                if (!AtEnd && Current == c)
                {
                    _at++;
                    return true;
                }

                return false;
            }

            public CadCalcValue TopExpression(out string assignTarget)
            {
                assignTarget = null;
                SkipSpaces();
                int mark = _at;

                if (!AtEnd && (char.IsLetter(Current) || Current == '_'))
                {
                    int start = _at;

                    while (!AtEnd && IsIdentChar(Current))
                    {
                        _at++;
                    }

                    string upper = _text.Substring(start, _at - start).ToUpperInvariant();
                    SkipSpaces();

                    if (!AtEnd && Current == '=' && !IsKnownFunction(upper) && !IsReservedConstantOrDirection(upper))
                    {
                        _at++;
                        assignTarget = upper;
                        return Expression();
                    }

                    _at = mark;
                }

                return Expression();
            }

            public CadCalcValue Expression()
            {
                Enter();

                try
                {
                    CadCalcValue value = Term();

                    while (true)
                    {
                        if (Take('+'))
                        {
                            CadCalcValue right = Term();
                            value = IsListing ? value : Add(value, right, 1.0);
                        }
                        else if (Take('-'))
                        {
                            CadCalcValue right = Term();
                            value = IsListing ? value : Add(value, right, -1.0);
                        }
                        else
                        {
                            return value;
                        }
                    }
                }
                finally
                {
                    _depth--;
                }
            }

            private CadCalcValue Term()
            {
                CadCalcValue value = Power();

                while (true)
                {
                    if (Take('*'))
                    {
                        CadCalcValue right = Power();
                        value = IsListing ? value : Multiply(value, right);
                    }
                    else if (Take('/'))
                    {
                        CadCalcValue right = Power();
                        value = IsListing ? value : Divide(value, right);
                    }
                    else if (Take('&'))
                    {
                        CadCalcValue right = Power();
                        value = IsListing ? value : CrossProduct(value, right);
                    }
                    else
                    {
                        return value;
                    }
                }
            }

            // ^ takes its operands from the left, as AutoCAD's does: 2^3^2 is 64.
            private CadCalcValue Power()
            {
                CadCalcValue value = Unary();

                while (Take('^'))
                {
                    CadCalcValue exponent = Unary();

                    if (IsListing)
                    {
                        continue;
                    }

                    if (value.IsVector || exponent.IsVector)
                    {
                        throw new CadCalcException(
                            CadTexts.Get("error.calculator.power-operator-requires-real-operands")
                        );
                    }

                    if (value.Number == 0.0)
                    {
                        value = CadCalcValue.Real(0.0);
                        continue;
                    }

                    if (value.Number < 0.0 && Math.Truncate(exponent.Number) != exponent.Number)
                    {
                        throw new CadCalcException(
                            CadTexts.Get("error.calculator.negative-numbers-cannot-be-raised-to")
                        );
                    }

                    value = Checked(Math.Pow(value.Number, exponent.Number));
                }

                return value;
            }

            private CadCalcValue Unary()
            {
                if (Take('-'))
                {
                    SkipSpaces();

                    if (!AtEnd && (Current == '+' || Current == '-'))
                    {
                        throw new CadCalcException(CadTexts.Get("error.calculator.wrong-syntax-of-expression"));
                    }

                    CadCalcValue value = Primary();
                    return value.IsVector ? CadCalcValue.Vector(-value.X, -value.Y, -value.Z)
                        : value.IsInteger ? Whole(-value.X)
                        : CadCalcValue.Real(-value.X);
                }

                if (Take('+'))
                {
                    SkipSpaces();

                    if (!AtEnd && (Current == '+' || Current == '-'))
                    {
                        throw new CadCalcException(CadTexts.Get("error.calculator.wrong-syntax-of-expression"));
                    }

                    return Primary();
                }

                return Primary();
            }

            private CadCalcValue Primary()
            {
                SkipSpaces();

                if (AtEnd)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.unexpected-end-of-expression"));
                }

                char c = Current;

                if (c == '(')
                {
                    _at++;
                    CadCalcValue value = Expression();

                    if (!Take(')'))
                    {
                        throw new CadCalcException(CadTexts.Get("error.calculator.right-parenthesis-missing"));
                    }

                    return value;
                }

                if (c == ')')
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.wrong-syntax-of-expression"));
                }

                if (c == '[')
                {
                    _at++;
                    return VectorOf();
                }

                if (c == '@')
                {
                    _at++;
                    return LastPointUcs();
                }

                if (char.IsDigit(c) || c == '.')
                {
                    return NumberOf();
                }

                if (char.IsLetter(c) || c == '_')
                {
                    if ((c == 'N' || c == 'n' || c == 'S' || c == 's') && TrySurveyorBearing(out double bearing))
                    {
                        return Checked(bearing);
                    }

                    return Named();
                }

                throw new CadCalcException(CadTexts.Format("error.calculator.illegal-character", c));
            }

            private CadCalcValue LastPointUcs()
            {
                if (_session == null)
                {
                    return CadCalcValue.Vector(0.0, 0.0, 0.0);
                }

                GeoPoint3 ucs = ToUcs(_session.Ucs, _session.LastPoint3);
                return CadCalcValue.Vector(ucs.X, ucs.Y, ucs.Z);
            }

            private double VectorComponent()
            {
                CadCalcValue part = Expression();

                if (part.IsVector)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.vector-components-must-be-real-numbers"));
                }

                return part.Number;
            }

            private void PolarXY(double radius, double angleDeg, out double x, out double y)
            {
                double radians = angleDeg * (Math.PI / 180.0);

                if (_session != null)
                {
                    double angbase = _session.Document.Database.Angbase;
                    bool angdir = _session.Document.Database.Angdir;

                    if (angbase != 0.0 || angdir)
                    {
                        radians = CadUnits.ToDirection(radians, angbase, angdir);
                    }
                }

                x = radius * Math.Cos(radians);
                y = radius * Math.Sin(radians);
            }

            private CadCalcValue FinishVector(double x, double y, double z, bool relative, bool world)
            {
                if (IsListing)
                {
                    return CadCalcValue.Vector(x, y, z);
                }

                if (world && _session != null && !_session.Ucs.IsWorld)
                {
                    CadUcs ucs = _session.Ucs;

                    if (relative)
                    {
                        var delta = new GeoVector3(x, y, z);
                        GeoPoint3 p = CleanCoordinateNoise(
                            new GeoPoint3(
                                delta.DotProduct(ucs.XAxis),
                                delta.DotProduct(ucs.YAxis),
                                delta.DotProduct(ucs.ZAxis)
                            ),
                            delta.Length
                        );
                        x = p.X;
                        y = p.Y;
                        z = p.Z;
                    }
                    else
                    {
                        GeoPoint3 p = ToUcs(ucs, new GeoPoint3(x, y, z));
                        x = p.X;
                        y = p.Y;
                        z = p.Z;
                    }
                }

                if (relative)
                {
                    CadCalcValue last = LastPointUcs();
                    x += last.X;
                    y += last.Y;
                    z += last.Z;
                }

                return Checked3(x, y, z);
            }

            private CadCalcValue VectorOf()
            {
                bool relative = Take('@');
                bool world = Take('*');

                if (Take(']'))
                {
                    return FinishVector(0.0, 0.0, 0.0, relative, world);
                }

                double first = 0.0;
                SkipSpaces();

                if (!AtEnd && Current != ',' && Current != '<' && Current != ']')
                {
                    first = VectorComponent();
                }

                if (Take(']'))
                {
                    return FinishVector(first, 0.0, 0.0, relative, world);
                }

                if (Take('<'))
                {
                    double ang1 = 0.0;
                    SkipSpaces();

                    if (!AtEnd && Current != ',' && Current != '<' && Current != ']')
                    {
                        ang1 = VectorComponent();
                    }

                    if (Take(']'))
                    {
                        PolarXY(first, ang1, out double px, out double py);
                        return FinishVector(px, py, 0.0, relative, world);
                    }

                    if (Take(','))
                    {
                        double z = 0.0;
                        SkipSpaces();

                        if (!AtEnd && Current != ']')
                        {
                            z = VectorComponent();
                        }

                        if (!Take(']'))
                        {
                            throw new CadCalcException(
                                CadTexts.Get("error.calculator.wrong-syntax-of-vector-maybe-missing")
                            );
                        }

                        PolarXY(first, ang1, out double px, out double py);
                        return FinishVector(px, py, z, relative, world);
                    }

                    if (Take('<'))
                    {
                        double ang2 = 0.0;
                        SkipSpaces();

                        if (!AtEnd && Current != ']')
                        {
                            ang2 = VectorComponent();
                        }

                        if (!Take(']'))
                        {
                            throw new CadCalcException(
                                CadTexts.Get("error.calculator.wrong-syntax-of-vector-maybe-missing")
                            );
                        }

                        double a1 = ang1 * (Math.PI / 180.0);
                        double a2 = ang2 * (Math.PI / 180.0);
                        double cos2 = Math.Cos(a2);
                        return FinishVector(
                            first * cos2 * Math.Cos(a1),
                            first * cos2 * Math.Sin(a1),
                            first * Math.Sin(a2),
                            relative,
                            world
                        );
                    }

                    throw new CadCalcException(CadTexts.Get("error.calculator.wrong-syntax-of-vector-maybe-missing-2"));
                }

                if (!Take(','))
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.wrong-syntax-of-vector-maybe-missing-2"));
                }

                double second = 0.0;
                SkipSpaces();

                if (!AtEnd && Current != ',' && Current != ']' && Current != '<')
                {
                    second = VectorComponent();
                }

                if (Take(']'))
                {
                    return FinishVector(first, second, 0.0, relative, world);
                }

                if (Take('<'))
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.wrong-syntax-of-point-vector"));
                }

                if (!Take(','))
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.wrong-syntax-of-vector-maybe-missing-2"));
                }

                double third = 0.0;
                SkipSpaces();

                if (!AtEnd && Current != ']')
                {
                    third = VectorComponent();
                }

                if (!Take(']'))
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.wrong-syntax-of-vector-maybe-missing"));
                }

                return FinishVector(first, second, third, relative, world);
            }

            private static bool IsIdentChar(char c) => char.IsLetterOrDigit(c) || c == '_';

            private bool TryReadUnsignedSimpleNumber(out double value)
            {
                value = 0.0;
                int start = _at;
                bool hasDot = false;
                bool hasDigit = false;

                while (!AtEnd && (char.IsDigit(Current) || (Current == '.' && !hasDot)))
                {
                    if (Current == '.')
                    {
                        hasDot = true;
                    }
                    else
                    {
                        hasDigit = true;
                    }

                    _at++;
                }

                if (!hasDigit)
                {
                    _at = start;
                    return false;
                }

                string slice = _text.Substring(start, _at - start);

                if (
                    !double.TryParse(slice, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                    || double.IsNaN(value)
                    || double.IsInfinity(value)
                )
                {
                    _at = start;
                    return false;
                }

                return true;
            }

            private double ReadMinutesSeconds()
            {
                double extra = 0.0;
                int mark = _at;

                if (TryReadUnsignedSimpleNumber(out double first))
                {
                    if (!AtEnd && Current == '\'')
                    {
                        _at++;
                        extra += first / 60.0;
                        int secMark = _at;

                        if (TryReadUnsignedSimpleNumber(out double sec) && !AtEnd && Current == '"')
                        {
                            _at++;
                            extra += sec / 3600.0;
                        }
                        else
                        {
                            _at = secMark;
                        }
                    }
                    else if (!AtEnd && Current == '"')
                    {
                        _at++;
                        extra += first / 3600.0;
                    }
                    else
                    {
                        _at = mark;
                    }
                }

                return extra;
            }

            private bool TrySurveyorBearing(out double degrees)
            {
                degrees = 0.0;
                int mark = _at;
                bool north = char.ToUpperInvariant(_text[_at++]) == 'N';

                while (!AtEnd && (Current == ' ' || Current == '\t'))
                {
                    _at++;
                }

                if (!TryReadUnsignedSimpleNumber(out double offset))
                {
                    _at = mark;
                    return false;
                }

                if (!AtEnd && (Current == 'd' || Current == 'D'))
                {
                    _at++;
                    offset += ReadMinutesSeconds();
                }

                while (!AtEnd && (Current == ' ' || Current == '\t'))
                {
                    _at++;
                }

                if (AtEnd || (Current != 'E' && Current != 'e' && Current != 'W' && Current != 'w'))
                {
                    _at = mark;
                    return false;
                }

                bool east = char.ToUpperInvariant(_text[_at++]) == 'E';

                if (!AtEnd && IsIdentChar(Current))
                {
                    _at = mark;
                    return false;
                }

                double angle = north
                    ? (east ? 90.0 - offset : 90.0 + offset)
                    : (east ? 270.0 + offset : 270.0 - offset);
                angle %= 360.0;

                if (angle < 0.0)
                {
                    angle += 360.0;
                }

                if (angle >= 360.0)
                {
                    angle = 0.0;
                }

                degrees = angle;
                return true;
            }

            private bool TryReadInchesAfterFeet(out double inches)
            {
                inches = 0.0;
                int mark = _at;

                if (!AtEnd && (Current == '-' || Current == ' '))
                {
                    _at++;
                }

                if (AtEnd || Current == ' ' || Current == '\t' || Current == '-')
                {
                    _at = mark;
                    return false;
                }

                int bodyStart = _at;

                while (!AtEnd)
                {
                    char ch = Current;

                    if (ch == '"')
                    {
                        string body = _text.Substring(bodyStart, _at - bodyStart).Trim();

                        if (
                            body.Length > 0
                            && (
                                CadUnits.TryUnsignedDecimal(body, out inches)
                                || CadUnits.TryUnsignedFraction(body, out inches)
                            )
                        )
                        {
                            _at++;
                            return true;
                        }

                        _at = mark;
                        return false;
                    }

                    if (!(char.IsDigit(ch) || ch == '.' || ch == '/' || ch == '-' || ch == ' ' || ch == '\t'))
                    {
                        _at = mark;
                        return false;
                    }

                    _at++;
                }

                _at = mark;
                return false;
            }

            private static double ParseRealText(string text)
            {
                if (
                    !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                    || double.IsNaN(value)
                    || double.IsInfinity(value)
                )
                {
                    throw new CadCalcException(
                        CadTexts.Format("error.calculator.wrong-real-number", text.ToUpperInvariant())
                    );
                }

                return value;
            }

            private CadCalcValue NumberOf()
            {
                int start = _at;
                bool real = false;

                while (!AtEnd && (char.IsDigit(Current) || (Current == '.' && !real)))
                {
                    real |= Current == '.';
                    _at++;
                }

                if (!AtEnd && (Current == 'e' || Current == 'E'))
                {
                    _at++;

                    if (!AtEnd && (Current == '+' || Current == '-'))
                    {
                        _at++;
                    }

                    if (AtEnd || !char.IsDigit(Current))
                    {
                        throw new CadCalcException(CadTexts.Get("error.calculator.wrong-real-number-exponent"));
                    }

                    real = true;

                    while (!AtEnd && char.IsDigit(Current))
                    {
                        _at++;
                    }
                }

                string text = _text.Substring(start, _at - start);

                // Unit suffixes on numbers: feet ('), inches ("), degrees/minutes/seconds (d), radians (r), grads (g).
                if (!AtEnd && Current == '\'')
                {
                    _at++;
                    double feet = ParseRealText(text);
                    return TryReadInchesAfterFeet(out double inches)
                        ? Checked(feet * 12.0 + inches)
                        : Checked(feet * 12.0);
                }

                if (!AtEnd && Current == '"')
                {
                    _at++;
                    return Checked(ParseRealText(text));
                }

                if (!AtEnd && (Current == 'd' || Current == 'D'))
                {
                    int next = _at + 1;

                    if (next >= _text.Length || !char.IsLetter(_text[next]))
                    {
                        _at++;
                        double deg = ParseRealText(text);
                        return Checked(deg + ReadMinutesSeconds());
                    }
                }

                if (!AtEnd && (Current == 'r' || Current == 'R'))
                {
                    int next = _at + 1;

                    if (next >= _text.Length || !IsIdentChar(_text[next]))
                    {
                        _at++;
                        return Checked(ParseRealText(text) * (180.0 / Math.PI));
                    }
                }

                if (!AtEnd && (Current == 'g' || Current == 'G'))
                {
                    int next = _at + 1;

                    if (next >= _text.Length || !IsIdentChar(_text[next]))
                    {
                        _at++;
                        return Checked(ParseRealText(text) * 0.9);
                    }
                }

                if (
                    !real
                    && long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long whole)
                    && whole <= int.MaxValue
                )
                {
                    return CadCalcValue.Integer(whole);
                }

                if (!real)
                {
                    throw new CadCalcException(IntRangeError);
                }

                return CadCalcValue.Real(ParseRealText(text));
            }

            private static string SnapNameOf(string upper)
            {
                if (SnapNames.Contains(upper))
                {
                    return upper;
                }

                if (upper.Length > 1 && upper[0] == '_')
                {
                    string stripped = upper.Substring(1);

                    if (SnapNames.Contains(stripped))
                    {
                        return stripped;
                    }
                }

                return null;
            }

            private static bool IsReservedConstantOrDirection(string upper) =>
                upper == "PI" || upper == "E" || upper == "N" || upper == "W" || upper == "S";

            private static bool IsKnownFunction(string upper) =>
                RealFunctions.Contains(upper)
                || PointFunctions.Contains(upper)
                || VectorFunctions.ContainsKey(upper)
                || SnapNameOf(upper) != null
                || upper == "GETVAR"
                || upper == "ROT"
                || upper == "CUR"
                || upper == "RAD"
                || IsPairFunction(upper);

            private CadCalcValue Named()
            {
                int start = _at;

                while (!AtEnd && (char.IsLetterOrDigit(Current) || Current == '_'))
                {
                    _at++;
                }

                string name = _text.Substring(start, _at - start);
                string upper = name.ToUpperInvariant();

                // Constants and cardinal directions never take an argument list: pi(1) and E(1) leave '(' -> Wrong syntax.
                switch (upper)
                {
                    case "PI":
                        return CadCalcValue.Real(Math.PI);
                    case "E":
                        return CadCalcValue.Real(0.0);
                    case "N":
                        return CadCalcValue.Real(90.0);
                    case "W":
                        return CadCalcValue.Real(180.0);
                    case "S":
                        return CadCalcValue.Real(270.0);
                }

                if (!IsKnownFunction(upper) || !Take('('))
                {
                    return Bare(name, upper);
                }

                if (upper == "GETVAR")
                {
                    return GetVar();
                }

                if (SnapNameOf(upper) is string snapArg)
                {
                    throw new CadCalcException(
                        CadTexts.Format("error.calculator.function-takes-no-arguments", snapArg)
                    );
                }

                if (upper == "CUR" || upper == "RAD" || IsPairFunction(upper))
                {
                    throw new CadCalcException(
                        CadTexts.Format("error.calculator.function-takes-no-arguments-2", upper)
                    );
                }

                if (upper == "CVUNIT")
                {
                    return ConvertUnits();
                }

                var args = new List<CadCalcValue>();

                if (!Take(')'))
                {
                    do
                    {
                        args.Add(Expression());
                    } while (Take(','));

                    if (!Take(')'))
                    {
                        throw new CadCalcException(CadTexts.Get("error.calculator.right-parenthesis-missing"));
                    }
                }

                if (upper == "NOR" && args.Count == 0)
                {
                    return Pick(new CadCalcInput(CadCalcInputKind.Normal, string.Empty));
                }

                if (IsListing)
                {
                    return CadCalcValue.Real(1.0);
                }

                return upper == "ROT" || VectorFunctions.ContainsKey(upper)
                    ? Transform(upper, args)
                    : Call(upper, args);
            }

            private static bool IsPairFunction(string name) =>
                name == "MEE" || name == "VEE" || name == "VEE1" || name == "DEE" || name == "ILLE";

            // A name with no brackets: a constant, or what is picked in the drawing.
            private CadCalcValue Bare(string name, string upper)
            {
                switch (upper)
                {
                    case "PI":
                        return CadCalcValue.Real(Math.PI);
                    case "CUR":
                        return Pick(new CadCalcInput(CadCalcInputKind.Point, string.Empty));
                    case "RAD":
                        return Pick(new CadCalcInput(CadCalcInputKind.Radius, string.Empty));
                    case "NOR":
                        return Pick(new CadCalcInput(CadCalcInputKind.Normal, string.Empty));
                    case "MEE":
                    case "VEE":
                    case "VEE1":
                    case "DEE":
                        CadCalcValue a = Pick(
                            new CadCalcInput(
                                CadCalcInputKind.Snap,
                                "END",
                                CadTexts.Format("cmd.calculator.select-one-endpoint-for", upper)
                            )
                        );
                        CadCalcValue b = Pick(
                            new CadCalcInput(
                                CadCalcInputKind.Snap,
                                "END",
                                CadTexts.Format("cmd.calculator.select-another-endpoint-for", upper),
                                mustDifferFromPrevious: upper == "VEE1"
                            )
                        );

                        if (IsListing)
                        {
                            return a;
                        }

                        if (upper == "VEE1" && Length(Between(a, b)) < 1E-12)
                        {
                            throw new CadCalcException(
                                CadTexts.Get("error.calculator.the-two-picked-endpoints-must-be")
                            );
                        }

                        return upper == "MEE"
                                ? Checked3(a.X * 0.5 + b.X * 0.5, a.Y * 0.5 + b.Y * 0.5, a.Z * 0.5 + b.Z * 0.5)
                            : upper == "DEE" ? Checked(Length(Between(a, b)))
                            : Unit(upper == "VEE1", Between(a, b));
                    case "ILLE":
                        var four = new List<CadCalcValue>
                        {
                            Pick(
                                new CadCalcInput(
                                    CadCalcInputKind.Snap,
                                    "END",
                                    CadTexts.Get("cmd.calculator.select-one-endpoint-for-ille-first")
                                )
                            ),
                            Pick(
                                new CadCalcInput(
                                    CadCalcInputKind.Snap,
                                    "END",
                                    CadTexts.Get("cmd.calculator.select-another-endpoint-for-ille-first")
                                )
                            ),
                            Pick(
                                new CadCalcInput(
                                    CadCalcInputKind.Snap,
                                    "END",
                                    CadTexts.Get("cmd.calculator.select-one-endpoint-for-ille-second")
                                )
                            ),
                            Pick(
                                new CadCalcInput(
                                    CadCalcInputKind.Snap,
                                    "END",
                                    CadTexts.Get("cmd.calculator.select-another-endpoint-for-ille-second")
                                )
                            ),
                        };

                        return IsListing ? four[0] : Intersection(four);
                    default:
                        if (SnapNameOf(upper) is string snapBare)
                        {
                            return Pick(new CadCalcInput(CadCalcInputKind.Snap, snapBare));
                        }

                        if (upper == "GETVAR")
                        {
                            throw new CadCalcException(CadTexts.Format("cmd.calculator.use", GetVarForm));
                        }

                        if (upper == "ROT")
                        {
                            throw new CadCalcException(CadTexts.Format("cmd.calculator.use", RotForm));
                        }

                        if (VectorFunctions.TryGetValue(upper, out string spelled))
                        {
                            throw new CadCalcException(
                                CadTexts.Format("error.calculator.function-requires-one-argument", spelled)
                            );
                        }

                        if (PointForm(upper) is string pointForm)
                        {
                            throw new CadCalcException(CadTexts.Format("cmd.calculator.use", pointForm));
                        }

                        if (RealFunctions.Contains(upper))
                        {
                            throw new CadCalcException(
                                CadTexts.Format("error.calculator.function-requires-one-argument", upper)
                            );
                        }

                        if (IsListing)
                        {
                            return CadCalcValue.Real(1.0);
                        }

                        object lispValue = _session?.LispIfCreated?.GetValue(upper);

                        if (lispValue == null)
                        {
                            throw new CadCalcException(
                                CadTexts.Format("error.calculator.autolisp-variable-has-no-value", upper)
                            );
                        }

                        if (lispValue is int whole)
                        {
                            return CadCalcValue.Integer(whole);
                        }

                        if (lispValue is double real)
                        {
                            return Checked(real);
                        }

                        if (LispDrawing.PointOf(lispValue) is GeoPoint3 pt)
                        {
                            return Checked3(pt.X, pt.Y, pt.Z);
                        }

                        throw new CadCalcException(
                            CadTexts.Format("error.calculator.value-of-autolisp-variable-must-be", upper)
                        );
                }
            }

            private static string PointForm(string upper)
            {
                switch (upper)
                {
                    case "DIST":
                        return "DIST(p1,p2)";
                    case "ANG":
                        return AngForm;
                    case "ILL":
                        return "ILL(p1,p2,p3,p4)";
                    case "ILP":
                        return "ILP(p1,p2,p3,p4,p5)";
                    case "VEC":
                        return "VEC(FromPt,ToPt)";
                    case "VEC1":
                        return "VEC1(FromPt,ToPt)";
                    case "NOR":
                        return NorForm;
                    case "DPL":
                        return "DPL(p,p1,p2)";
                    case "DPP":
                        return "DPP(p,p1,p2,p3)";
                    case "PLT":
                        return "PLT(p1,p2,t)";
                    case "PLD":
                        return "PLD(p1,p2,dist)";
                    case "CVUNIT":
                        return CvUnitForm;
                    default:
                        return null;
                }
            }

            // getvar(name): the name is read as it stands, not worked out, up to the bracket that ends it; a number or a point of
            // the session's variables, as AutoCAD's CAL takes one.
            private CadCalcValue GetVar()
            {
                SkipSpaces();
                int start = _at;

                while (!AtEnd && Current != ')' && Current != ',' && Current != '(' && !char.IsWhiteSpace(Current))
                {
                    _at++;
                }

                string token = _text.Substring(start, _at - start);
                string upper = token.ToUpperInvariant();

                if (
                    token.Length == 0
                    || !(char.IsLetter(token[0]) || token[0] == '"' || token[0] == '_')
                    || RealFunctions.Contains(upper)
                    || PointFunctions.Contains(upper)
                    || SnapNameOf(upper) != null
                    || KnownNames.Contains(upper)
                    || VectorFunctions.ContainsKey(upper)
                )
                {
                    throw new CadCalcException(CadTexts.Format("cmd.calculator.use", GetVarForm));
                }

                if (!Take(')'))
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.right-parenthesis-missing"));
                }

                if (IsListing)
                {
                    return CadCalcValue.Real(1.0);
                }

                CadSystemVariable variable = _session?.Registry.FindVariable(token);

                if (variable == null)
                {
                    throw new CadCalcException(
                        CadTexts.Format("error.calculator.unknown-autocad-system-variable", upper)
                    );
                }

                double[] numbers = variable.GetNumbers(_session);

                if (numbers == null)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.only-real-integer-or-point-autocad"));
                }

                return variable.Kind == CadVariableKind.Point ? CadCalcValue.Vector(numbers[0], numbers[1], numbers[2])
                    : variable.Kind == CadVariableKind.Integer ? CadCalcValue.Integer((long)numbers[0])
                    : Checked(numbers[0]);
            }

            // w2u, u2w, rot and the functions that take a vector apart.
            private CadCalcValue Transform(string name, List<CadCalcValue> args)
            {
                if (name == "ROT")
                {
                    return Rotate(args);
                }

                string spelled = VectorFunctions[name];

                if (args.Count != 1)
                {
                    throw new CadCalcException(
                        CadTexts.Format("error.calculator.function-requires-one-argument", spelled)
                    );
                }

                CadCalcValue arg = args[0];
                bool alone = name == "XOF" || name == "YOF" || name == "ZOF";

                if (!arg.IsVector && !alone)
                {
                    throw new CadCalcException(
                        CadTexts.Format("error.calculator.function-requires-vector-argument", spelled)
                    );
                }

                switch (name)
                {
                    case "W2U":
                    case "U2W":
                        if (_session == null || _session.Ucs.IsWorld)
                        {
                            return arg;
                        }

                        GeoPoint3 transformed =
                            name == "W2U" ? ToUcs(_session.Ucs, arg.Point) : ToWorld(_session.Ucs, arg.Point);
                        return CadCalcValue.Vector(transformed.X, transformed.Y, transformed.Z);
                    case "XOF":
                        return CadCalcValue.Vector(arg.X, 0.0, 0.0);
                    case "YOF":
                        return CadCalcValue.Vector(0.0, arg.IsVector ? arg.Y : arg.X, 0.0);
                    case "ZOF":
                        return CadCalcValue.Vector(0.0, 0.0, arg.IsVector ? arg.Z : arg.X);
                    case "XYOF":
                        return CadCalcValue.Vector(arg.X, arg.Y, 0.0);
                    case "XZOF":
                        return CadCalcValue.Vector(arg.X, 0.0, arg.Z);
                    case "YZOF":
                        return CadCalcValue.Vector(0.0, arg.Y, arg.Z);
                    case "RXOF":
                        return CadCalcValue.Real(arg.X);
                    case "RYOF":
                        return CadCalcValue.Real(arg.Y);
                    default:
                        return CadCalcValue.Real(arg.Z);
                }
            }

            // rot(p,origin,angle) turns a point about the line through the origin parallel to the Z axis; rot(p,p1ax,p2ax,angle)
            // about the line through two points; the angle in degrees, anticlockwise looking from the end of the axis.
            private static CadCalcValue Rotate(List<CadCalcValue> args)
            {
                bool three = args.Count == 3;
                Wrong(
                    (!three && args.Count != 4)
                        || args.GetRange(0, args.Count - 1).Exists(a => !a.IsVector)
                        || args[args.Count - 1].IsVector,
                    RotForm
                );
                CadCalcValue p = args[0];
                CadCalcValue origin = args[1];
                CadCalcValue axis = three ? CadCalcValue.Vector(0.0, 0.0, 1.0) : Between(origin, args[2]);
                double length = Length(axis);

                if (length < 1E-12)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.the-points-p1ax-and-p2ax-in"));
                }

                CadCalcValue k = CadCalcValue.Vector(axis.X / length, axis.Y / length, axis.Z / length);
                CadCalcValue v = Between(origin, p);

                if (Length(Cross(k, v)) < 1E-12 * Math.Max(1.0, Length(v)))
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.the-point-to-be-rotated-lies"));
                }

                SinCosDeg(args[args.Count - 1].Number, out double sin, out double cos);
                CadCalcValue turned = Cross(k, v);
                double along = Dot(k, v) * (1.0 - cos);
                return Checked3(
                    origin.X + v.X * cos + turned.X * sin + k.X * along,
                    origin.Y + v.Y * cos + turned.Y * sin + k.Y * along,
                    origin.Z + v.Z * cos + turned.Z * sin + k.Z * along
                );
            }

            private static CadCalcValue Checked3(double x, double y, double z)
            {
                Checked(x);
                Checked(y);
                Checked(z);
                return CadCalcValue.Vector(x, y, z);
            }

            // The answer to the next input; while listing, the input is noted and a stand-in given.
            private CadCalcValue Pick(CadCalcInput input)
            {
                if (IsListing)
                {
                    _record.Add(input);
                    return input.Kind == CadCalcInputKind.Radius
                        ? CadCalcValue.Real(1.0)
                        : CadCalcValue.Vector(1.0, 2.0, 3.0);
                }

                if (_answers == null || _next >= _answers.Count)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.no-object-picked"));
                }

                return _answers[_next++];
            }

            // cvunit(value,from_units,to_units): the units are unquoted words from acad.unt (shared via LispUnitTable).
            private CadCalcValue ConvertUnits()
            {
                CadCalcValue value = Expression();

                if (!Take(','))
                {
                    throw new CadCalcException(CadTexts.Format("cmd.calculator.use", CvUnitForm));
                }

                string from = Word();

                if (!Take(','))
                {
                    throw new CadCalcException(CadTexts.Format("cmd.calculator.use", CvUnitForm));
                }

                string to = Word();

                if (!Take(')'))
                {
                    throw new CadCalcException(CadTexts.Format("cmd.calculator.use", CvUnitForm));
                }

                ValidateUnitWord(from);
                ValidateUnitWord(to);

                if (IsListing)
                {
                    return value;
                }

                if (value.IsVector)
                {
                    if (
                        !LispUnitTable.TryConvert(value.X, from, to, out double rx)
                        || !LispUnitTable.TryConvert(value.Y, from, to, out double ry)
                        || !LispUnitTable.TryConvert(value.Z, from, to, out double rz)
                    )
                    {
                        throw new CadCalcException(CadTexts.Get("error.calculator.cvunit-failed-to-convert-units"));
                    }

                    return Checked3(rx, ry, rz);
                }

                if (!LispUnitTable.TryConvert(value.Number, from, to, out double converted))
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.cvunit-failed-to-convert-units"));
                }

                return Checked(converted);
            }

            private static void ValidateUnitWord(string unit)
            {
                if (unit.Length == 0)
                {
                    throw new CadCalcException(CadTexts.Format("cmd.calculator.use", CvUnitForm));
                }

                string upper = unit.ToUpperInvariant();

                if (IsKnownFunction(upper) || IsReservedConstantOrDirection(upper))
                {
                    throw new CadCalcException(CadTexts.Format("cmd.calculator.use", CvUnitForm));
                }

                if (
                    unit.StartsWith("sq ", StringComparison.OrdinalIgnoreCase)
                    || unit.StartsWith("cu ", StringComparison.OrdinalIgnoreCase)
                )
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.sq-ft-cu-ft-sq-in"));
                }
            }

            private string Word()
            {
                SkipSpaces();
                int start = _at;

                while (!AtEnd && Current != ',' && Current != ')')
                {
                    _at++;
                }

                return _text.Substring(start, _at - start).Trim();
            }

            private static CadCalcValue Call(string name, List<CadCalcValue> args)
            {
                if (RealFunctions.Contains(name))
                {
                    if (args.Count != 1)
                    {
                        throw new CadCalcException(
                            CadTexts.Format("error.calculator.function-requires-one-argument", name)
                        );
                    }

                    if (args[0].IsVector)
                    {
                        if (name == "ABS")
                        {
                            return Checked(Length(args[0]));
                        }

                        throw new CadCalcException(
                            CadTexts.Format("error.calculator.function-requires-real-argument", name)
                        );
                    }

                    return Real(name, args[0]);
                }

                switch (name)
                {
                    case "DIST":
                        Wrong(
                            args.Count != 2 || args.Exists(a => !a.IsVector),
                            CadTexts.Get("error.calculator.dist-p1-p2")
                        );
                        return Checked(args[0].Point.DistanceTo(args[1].Point));
                    case "ANG":
                        return Angle(args);
                    case "ILL":
                        Wrong(
                            args.Count != 4 || args.Exists(a => !a.IsVector),
                            CadTexts.Get("error.calculator.ill-p1-p2-p3-p4")
                        );
                        return Intersection(args);
                    case "ILP":
                        Wrong(
                            args.Count != 5 || args.Exists(a => !a.IsVector),
                            CadTexts.Get("error.calculator.ilp-p1-p2-p3-p4-p5")
                        );
                        return LinePlane(args);
                    case "VEC":
                    case "VEC1":
                        Wrong(
                            args.Count != 2 || args.Exists(a => !a.IsVector),
                            CadTexts.Format("error.calculator.frompt-topt", name)
                        );
                        return Unit(name == "VEC1", Between(args[0], args[1]));
                    case "NOR":
                        return Normal(args);
                    case "DPL":
                        Wrong(
                            args.Count != 3 || args.Exists(a => !a.IsVector),
                            CadTexts.Get("error.calculator.dpl-p-p1-p2")
                        );
                        return DistanceToLine(args);
                    case "DPP":
                        Wrong(
                            args.Count != 4 || args.Exists(a => !a.IsVector),
                            CadTexts.Get("error.calculator.dpp-p-p1-p2-p3")
                        );
                        return DistanceToPlane(args);
                    case "PLT":
                        Wrong(
                            args.Count != 3 || !args[0].IsVector || !args[1].IsVector || args[2].IsVector,
                            CadTexts.Get("error.calculator.plt-p1-p2-t")
                        );
                        CadCalcValue span = Between(args[0], args[1]);
                        double t = args[2].Number;
                        return Checked3(args[0].X + t * span.X, args[0].Y + t * span.Y, args[0].Z + t * span.Z);
                    case "PLD":
                        Wrong(
                            args.Count != 3 || !args[0].IsVector || !args[1].IsVector || args[2].IsVector,
                            CadTexts.Get("error.calculator.pld-p1-p2-dist")
                        );
                        return Along(args[0], args[1], args[2].Number);
                    default:
                        throw new CadCalcException(CadTexts.Format("error.calculator.function-doesnt-exist", name));
                }
            }

            private static void Wrong(bool wrong, string form)
            {
                if (wrong)
                {
                    throw new CadCalcException(CadTexts.Format("cmd.calculator.use", form));
                }
            }

            private static CadCalcValue Between(CadCalcValue a, CadCalcValue b) =>
                Checked3(b.X - a.X, b.Y - a.Y, b.Z - a.Z);

            private static double Length(CadCalcValue v)
            {
                double m = Math.Max(Math.Abs(v.X), Math.Max(Math.Abs(v.Y), Math.Abs(v.Z)));

                if (m == 0.0)
                {
                    return 0.0;
                }

                double sx = v.X / m;
                double sy = v.Y / m;
                double sz = v.Z / m;
                return m * Math.Sqrt(sx * sx + sy * sy + sz * sz);
            }

            private static CadCalcValue Unit(bool unit, CadCalcValue v)
            {
                if (!unit)
                {
                    return Checked3(v.X, v.Y, v.Z);
                }

                double length = Length(v);

                if (length < 1E-12 || double.IsInfinity(length))
                {
                    return CadCalcValue.Vector(0.0, 0.0, 0.0);
                }

                return Checked3(v.X / length, v.Y / length, v.Z / length);
            }

            // The point a distance from the first point along the way to the second (PLD).
            private static CadCalcValue Along(CadCalcValue a, CadCalcValue b, double distance)
            {
                CadCalcValue way = Between(a, b);
                double length = Length(way);

                if (length < 1E-12)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.the-points-p1-and-p2-in"));
                }

                return Checked3(
                    a.X + (way.X / length) * distance,
                    a.Y + (way.Y / length) * distance,
                    a.Z + (way.Z / length) * distance
                );
            }

            private static CadCalcValue Cross(CadCalcValue a, CadCalcValue b) =>
                CadCalcValue.Vector(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

            private static double Dot(CadCalcValue a, CadCalcValue b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

            // nor(v) and nor(p1,p2): the unit vector at a right angle to a 2D vector, to the left of it; nor(p1,p2,p3): the unit
            // normal of the plane through three points.
            private static CadCalcValue Normal(List<CadCalcValue> args)
            {
                Wrong(args.Count < 1 || args.Count > 3 || args.Exists(a => !a.IsVector), NorForm);

                if (args.Count == 1 || args.Count == 2)
                {
                    CadCalcValue v = args.Count == 1 ? args[0] : Between(args[0], args[1]);
                    double length = Hypot2(v.X, v.Y);

                    if (length < 1E-12)
                    {
                        throw new CadCalcException(
                            args.Count == 1
                                ? CadTexts.Get("error.calculator.the-2d-vector-for-nor-v")
                                : CadTexts.Get("error.calculator.the-two-2d-points-defining-line")
                        );
                    }

                    return Checked3(-v.Y / length, v.X / length, 0.0);
                }

                CadCalcValue normal = Cross(Between(args[0], args[1]), Between(args[0], args[2]));

                if (Length(normal) < 1E-12)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.the-points-in-nor-p1-p2"));
                }

                return Unit(true, normal);
            }

            private static double Hypot2(double x, double y)
            {
                double m = Math.Max(Math.Abs(x), Math.Abs(y));

                if (m == 0.0)
                {
                    return 0.0;
                }

                double sx = x / m;
                double sy = y / m;
                return m * Math.Sqrt(sx * sx + sy * sy);
            }

            private static CadCalcValue DistanceToLine(List<CadCalcValue> args)
            {
                CadCalcValue way = Between(args[1], args[2]);
                double length = Length(way);

                if (length < 1E-12)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.the-two-points-defining-line-in"));
                }

                return Checked(Length(Cross(Between(args[1], args[0]), way)) / length);
            }

            private static CadCalcValue DistanceToPlane(List<CadCalcValue> args)
            {
                CadCalcValue normal = Cross(Between(args[1], args[2]), Between(args[1], args[3]));
                double length = Length(normal);

                if (length < 1E-12)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.the-three-points-defining-the-plane"));
                }

                return Checked(Math.Abs(Dot(Between(args[1], args[0]), normal)) / length);
            }

            private static CadCalcValue LinePlane(List<CadCalcValue> args)
            {
                CadCalcValue normal = Cross(Between(args[2], args[3]), Between(args[2], args[4]));
                double normalLength = Length(normal);

                if (normalLength < 1E-12)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.the-three-points-defining-the-plane"));
                }

                CadCalcValue way = Between(args[0], args[1]);
                double wayLength = Length(way);

                if (wayLength < 1E-12)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.the-two-points-defining-line-in-2"));
                }

                double along = Dot(way, normal);

                if (Math.Abs(along) < 1E-12 * wayLength * normalLength)
                {
                    double dist = Math.Abs(Dot(Between(args[0], args[2]), normal)) / normalLength;
                    double scale = Math.Max(1.0, Math.Max(Length(args[0]), Length(args[2])));
                    throw new CadCalcException(
                        dist <= 1E-12 * scale
                            ? CadTexts.Get("error.calculator.the-line-lies-on-the-plane")
                            : CadTexts.Get("error.calculator.the-line-is-parallel-to-the")
                    );
                }

                double t = Dot(Between(args[0], args[2]), normal) / along;
                return Checked3(args[0].X + t * way.X, args[0].Y + t * way.Y, args[0].Z + t * way.Z);
            }

            // ang(v), ang(p1,p2): the angle of a 2D line from the X axis; ang(apex,p1,p2): the 2D XY anticlockwise angle
            // (0..360) from (apex,p1) to (apex,p2); ang(apex,p1,p2,p): the 3D angle counted anticlockwise about p.
            private static CadCalcValue Angle(List<CadCalcValue> args)
            {
                Wrong(args.Count < 1 || args.Count > 4 || args.Exists(a => !a.IsVector), AngForm);

                if (args.Count == 3)
                {
                    double ax = args[1].X - args[0].X;
                    double ay = args[1].Y - args[0].Y;
                    double bx = args[2].X - args[0].X;
                    double by = args[2].Y - args[0].Y;
                    double cx = args[2].X - args[1].X;
                    double cy = args[2].Y - args[1].Y;
                    double aLen = Hypot2(ax, ay);
                    double bLen = Hypot2(bx, by);
                    double cLen = Hypot2(cx, cy);

                    if (aLen < 1E-12 || bLen < 1E-12 || cLen < 1E-12)
                    {
                        throw new CadCalcException(CadTexts.Get("error.calculator.the-2d-points-in-ang-apex"));
                    }

                    double uax = ax / aLen;
                    double uay = ay / aLen;
                    double ubx = bx / bLen;
                    double uby = by / bLen;
                    double cross2 = uax * uby - uay * ubx;
                    double dot2 = uax * ubx + uay * uby;
                    double deg = Math.Atan2(cross2, dot2) * 180.0 / Math.PI;

                    if (Math.Abs(cross2) < 1E-15 && dot2 > 0.0)
                    {
                        deg = 0.0;
                    }
                    else if (deg < 0.0)
                    {
                        deg += 360.0;
                    }

                    if (deg >= 360.0)
                    {
                        deg = 0.0;
                    }

                    return Checked(deg);
                }

                if (args.Count == 4)
                {
                    CadCalcValue a = Between(args[0], args[1]);
                    CadCalcValue b = Between(args[0], args[2]);
                    CadCalcValue w = Between(args[0], args[3]);

                    if (
                        Length(a) < 1E-12
                        || Length(b) < 1E-12
                        || Length(Between(args[1], args[2])) < 1E-12
                        || Length(w) < 1E-12
                        || Length(Between(args[1], args[3])) < 1E-12
                        || Length(Between(args[2], args[3])) < 1E-12
                    )
                    {
                        throw new CadCalcException(CadTexts.Get("error.calculator.points-in-ang-apex-p1-p2"));
                    }

                    double cos = Dot(a, b);
                    CadCalcValue cross = Cross(a, b);
                    double crossLen = Length(cross);
                    double aLen = Length(a);
                    double bLen = Length(b);
                    double wLen = Length(w);

                    if (
                        double.IsNaN(cos)
                        || double.IsInfinity(cos)
                        || double.IsNaN(crossLen)
                        || double.IsInfinity(crossLen)
                    )
                    {
                        CadCalcValue ua = Unit(true, a);
                        CadCalcValue ub = Unit(true, b);
                        cos = Dot(ua, ub);
                        cross = Cross(ua, ub);
                        crossLen = Length(cross);
                        aLen = 1.0;
                        bLen = 1.0;
                        w = Unit(true, w);
                        wLen = 1.0;
                    }

                    double theta = Math.Atan2(crossLen, cos) * 180.0 / Math.PI;
                    double orient = Dot(cross, w);

                    if (crossLen > 1E-12 * aLen * bLen && Math.Abs(orient) <= 1E-12 * crossLen * wLen)
                    {
                        throw new CadCalcException(CadTexts.Get("error.calculator.point-p-in-ang-apex-p1"));
                    }

                    double degrees = orient < 0.0 ? 360.0 - theta : theta;
                    return Checked(degrees);
                }

                double dx;
                double dy;

                if (args.Count == 1)
                {
                    dx = args[0].X;
                    dy = args[0].Y;

                    if (Math.Abs(dx) < 1E-12 && Math.Abs(dy) < 1E-12)
                    {
                        throw new CadCalcException(CadTexts.Get("error.calculator.the-2d-vector-in-ang-v"));
                    }
                }
                else
                {
                    dx = args[1].X - args[0].X;
                    dy = args[1].Y - args[0].Y;

                    if (Math.Abs(dx) < 1E-12 && Math.Abs(dy) < 1E-12)
                    {
                        throw new CadCalcException(CadTexts.Get("error.calculator.the-2d-points-in-ang-p1"));
                    }
                }

                double angle = Math.Atan2(dy, dx) * 180.0 / Math.PI;
                return CadCalcValue.Real(angle < 0.0 ? angle + 360.0 : angle);
            }

            private static CadCalcValue Intersection(List<CadCalcValue> args)
            {
                CadCalcValue a = args[0];
                CadCalcValue b = args[1];
                CadCalcValue c = args[2];
                CadCalcValue d = args[3];
                CadCalcValue r = Between(a, b);
                CadCalcValue s = Between(c, d);
                double rLen = Length(r);
                double sLen = Length(s);

                if (rLen < 1E-12 || sLen < 1E-12)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.the-two-points-defining-line-in-3"));
                }

                CadCalcValue rUnit = Checked3(r.X / rLen, r.Y / rLen, r.Z / rLen);
                CadCalcValue sUnit = Checked3(s.X / sLen, s.Y / sLen, s.Z / sLen);
                CadCalcValue n = Cross(rUnit, sUnit);
                double nLen = Length(n);

                if (nLen < 1E-12)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.the-two-lines-in-function-ill"));
                }

                CadCalcValue w = Between(a, c);
                CadCalcValue nUnit = Checked3(n.X / nLen, n.Y / nLen, n.Z / nLen);
                double skew = Math.Abs(Dot(w, nUnit));
                double scale = Math.Max(1.0, Math.Max(rLen, Math.Max(sLen, Length(w))));

                if (skew > 1E-9 * scale)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.the-two-lines-in-function-ill"));
                }

                double t = Dot(Cross(w, sUnit), nUnit) / nLen;
                return Checked3(a.X + t * rUnit.X, a.Y + t * rUnit.Y, a.Z + t * rUnit.Z);
            }

            private static void SinCosDeg(double degrees, out double sin, out double cos)
            {
                double rem = degrees % 360.0;

                if (rem < 0.0)
                {
                    rem += 360.0;
                }

                if (rem == 0.0 || rem == 360.0)
                {
                    sin = 0.0;
                    cos = 1.0;
                }
                else if (rem == 90.0)
                {
                    sin = 1.0;
                    cos = 0.0;
                }
                else if (rem == 180.0)
                {
                    sin = 0.0;
                    cos = -1.0;
                }
                else if (rem == 270.0)
                {
                    sin = -1.0;
                    cos = 0.0;
                }
                else
                {
                    double rad = degrees * (Math.PI / 180.0);
                    sin = Math.Sin(rad);
                    cos = Math.Cos(rad);
                }
            }

            private static CadCalcValue Real(string name, CadCalcValue arg)
            {
                double x = arg.Number;
                const double ToRadians = Math.PI / 180.0;

                switch (name)
                {
                    case "SIN":
                        SinCosDeg(x, out double s, out _);
                        return Checked(s);
                    case "COS":
                        SinCosDeg(x, out _, out double c);
                        return Checked(c);
                    case "TANG":
                        if (Math.Abs(Math.IEEERemainder(x - 90.0, 180.0)) < 1E-12)
                        {
                            throw new CadCalcException(
                                CadTexts.Get("error.calculator.function-tang-does-not-accept-arguments")
                            );
                        }

                        SinCosDeg(x, out double ts, out double tc);
                        return Checked(ts == 0.0 ? 0.0 : ts / tc);
                    case "ASIN":
                    case "ACOS":
                        if (x < -1.1 || x > 1.1)
                        {
                            throw new CadCalcException(CadTexts.Get("error.calculator.argument-to-asin-acos-must-be"));
                        }

                        double clamped =
                            x > 1.0 ? 1.0
                            : x < -1.0 ? -1.0
                            : x;
                        return Checked((name == "ASIN" ? Math.Asin(clamped) : Math.Acos(clamped)) / ToRadians);
                    case "ATAN":
                        return Checked(Math.Atan(x) / ToRadians);
                    case "LN":
                    case "LOG":
                        if (x <= 0.0)
                        {
                            throw new CadCalcException(
                                CadTexts.Format("error.calculator.function-requires-positive-argument", name)
                            );
                        }

                        return Checked(name == "LN" ? Math.Log(x) : Math.Log10(x));
                    case "EXP":
                        return Checked(Math.Exp(x));
                    case "EXP10":
                        return Checked(Math.Pow(10.0, x));
                    case "SQR":
                        return Checked(x * x);
                    case "SQRT":
                        if (x < 0.0)
                        {
                            throw new CadCalcException(
                                CadTexts.Get("error.calculator.argument-to-sqrt-cannot-be-negative")
                            );
                        }

                        return Checked(Math.Sqrt(x));
                    case "ABS":
                        return Checked(Math.Abs(x));
                    case "ROUND":
                        double rounded = Math.Floor(x + 0.5);

                        if (rounded > int.MaxValue || rounded < int.MinValue)
                        {
                            throw new CadCalcException(
                                CadTexts.Get("error.calculator.argument-to-round-and-trunc-must")
                            );
                        }

                        return CadCalcValue.Integer((long)rounded);
                    case "TRUNC":
                        if (x > int.MaxValue || x < int.MinValue)
                        {
                            throw new CadCalcException(
                                CadTexts.Get("error.calculator.argument-to-round-and-trunc-must")
                            );
                        }

                        double truncated = x < 0.0 ? Math.Ceiling(x) : Math.Floor(x);
                        return CadCalcValue.Integer((long)truncated);
                    case "R2D":
                        return Checked(x / ToRadians);
                    default:
                        return Checked(x * ToRadians);
                }
            }

            private static double Sum(double a, double b, double sign)
            {
                double sum = a + sign * b;
                double scale = Math.Max(Math.Abs(a), Math.Abs(b));
                double mag = Math.Abs(sum);

                if (scale == 0.0 || double.IsNaN(sum) || double.IsInfinity(sum) || mag <= 1E-16 || mag > 0.5 * scale)
                {
                    return sum;
                }

                if (mag < 1E-15 * scale)
                {
                    return 0.0;
                }

                int power = 14 - (int)Math.Floor(Math.Log10(scale));

                if (power >= -308 && power <= 308)
                {
                    double rounded;

                    if (power >= 0)
                    {
                        double factor = Math.Pow(10.0, power);
                        rounded = Math.Round(sum * factor, MidpointRounding.AwayFromZero) / factor;
                    }
                    else
                    {
                        double step = Math.Pow(10.0, -power);
                        rounded = Math.Round(sum / step, MidpointRounding.AwayFromZero) * step;
                    }

                    if (Math.Abs(rounded - sum) <= 1E-16 * scale)
                    {
                        return rounded;
                    }
                }

                return sum;
            }

            private static CadCalcValue Add(CadCalcValue a, CadCalcValue b, double sign)
            {
                if (a.IsVector != b.IsVector)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.operators-require-operands-of-the-same"));
                }

                if (a.IsVector)
                {
                    return Checked3(Sum(a.X, b.X, sign), Sum(a.Y, b.Y, sign), Sum(a.Z, b.Z, sign));
                }

                if (a.IsInteger && b.IsInteger)
                {
                    return Whole(a.X + sign * b.X);
                }

                return Checked(Sum(a.X, b.X, sign));
            }

            private static CadCalcValue Multiply(CadCalcValue a, CadCalcValue b)
            {
                if (a.IsVector && b.IsVector)
                {
                    return Checked(a.X * b.X + a.Y * b.Y + a.Z * b.Z);
                }

                if (a.IsVector || b.IsVector)
                {
                    CadCalcValue v = a.IsVector ? a : b;
                    double k = a.IsVector ? b.Number : a.Number;
                    return Checked3(v.X * k, v.Y * k, v.Z * k);
                }

                return a.IsInteger && b.IsInteger ? Whole(a.X * b.X) : Checked(a.X * b.X);
            }

            private static CadCalcValue Divide(CadCalcValue a, CadCalcValue b)
            {
                if (b.IsVector)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.operator-requires-real-real-or-vector"));
                }

                if (b.Number == 0.0)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.division-by-0"));
                }

                if (a.IsVector)
                {
                    return Checked3(a.X / b.Number, a.Y / b.Number, a.Z / b.Number);
                }

                return Checked(a.X / b.Number);
            }

            private static CadCalcValue CrossProduct(CadCalcValue a, CadCalcValue b)
            {
                if (!a.IsVector || !b.IsVector)
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.operator-requires-vector-operands"));
                }

                CadCalcValue c = Cross(a, b);
                return Checked3(c.X, c.Y, c.Z);
            }

            private static CadCalcValue Whole(double value)
            {
                if (value > int.MaxValue || value < int.MinValue)
                {
                    throw new CadCalcException(IntRangeError);
                }

                return CadCalcValue.Integer((long)value);
            }

            private static CadCalcValue Checked(double value)
            {
                if (double.IsNaN(value) || double.IsInfinity(value))
                {
                    throw new CadCalcException(CadTexts.Get("error.calculator.numeric-overflow"));
                }

                return CadCalcValue.Real(value);
            }
        }
    }
}
