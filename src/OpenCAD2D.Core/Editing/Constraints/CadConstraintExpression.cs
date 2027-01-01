using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenCAD2D
{
    /// <summary>
    /// The expressions of parameters, as AutoCAD 2021's Parameters Manager takes them: numbers, the names of other parameters,
    /// the operators + - * / ^ (left-to-right, unary tighter than ^) and % (the remainder), brackets, and the functions sin,
    /// cos, tan, asin, acos, atan (angles in degrees), sinh, cosh, tanh, asinh, acosh, atanh, sqrt, abs, sign, exp, exp10,
    /// ln, log (base 10), d2r, r2d, floor, ceil, trunc, round (halves up), min, max, pow (arguments separated by comma or
    /// semicolon) and the constants pi and e. "d1*2+3" with d1 at 10 comes to 23.
    /// </summary>
    internal static class CadConstraintExpression
    {
        /// <summary>Works an expression out.</summary>
        /// <param name="expression">The expression.</param>
        /// <param name="lookup">The value of a name, or null for one that is none.</param>
        /// <param name="value">Gives the value.</param>
        /// <param name="error">Gives why not, where it cannot be worked out; null otherwise.</param>
        /// <returns>True where it came to a number.</returns>
        internal static bool TryEvaluate(
            string expression,
            Func<string, double?> lookup,
            out double value,
            out string error
        )
        {
            value = 0.0;
            error = null;

            if (string.IsNullOrWhiteSpace(expression))
            {
                error = CadTexts.Get("error.constraint-expression.the-expression-is-empty");
                return false;
            }

            var parser = new Parser(expression, lookup);

            try
            {
                value = parser.Run();

                if (double.IsNaN(value) || double.IsInfinity(value))
                {
                    error = CadTexts.Get("error.constraint-expression.the-expression-does-not-come-to");
                    return false;
                }

                return true;
            }
            catch (FormatException exception)
            {
                error = exception.Message;
                return false;
            }
        }

        /// <summary>The names an expression reads, in the order they first stand; empty where it does not parse.</summary>
        internal static List<string> NamesIn(string expression)
        {
            var names = new List<string>();

            if (string.IsNullOrWhiteSpace(expression))
            {
                return names;
            }

            var parser = new Parser(
                expression,
                name =>
                {
                    if (!names.Exists(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
                    {
                        names.Add(name);
                    }

                    return 1.0;
                },
                true
            );

            try
            {
                parser.Run();
            }
            catch (FormatException)
            {
                return new List<string>();
            }

            return names;
        }

        /// <summary>Whether a text can be the name of a parameter: a letter or an underscore, then letters, digits and underscores; not a function or the constant.</summary>
        internal static bool IsName(string text)
        {
            if (string.IsNullOrEmpty(text) || !(char.IsLetter(text[0]) || text[0] == '_'))
            {
                return false;
            }

            foreach (char c in text)
            {
                if (!(char.IsLetterOrDigit(c) || c == '_'))
                {
                    return false;
                }
            }

            return !IsReserved(text);
        }

        private static bool IsReserved(string text)
        {
            switch (text.ToLowerInvariant())
            {
                case "pi":
                case "sin":
                case "cos":
                case "tan":
                case "asin":
                case "acos":
                case "atan":
                case "sinh":
                case "cosh":
                case "tanh":
                case "asinh":
                case "acosh":
                case "atanh":
                case "sqrt":
                case "abs":
                case "sign":
                case "exp":
                case "exp10":
                case "ln":
                case "log":
                case "d2r":
                case "r2d":
                case "floor":
                case "ceil":
                case "trunc":
                case "round":
                case "min":
                case "max":
                case "pow":
                    return true;
                default:
                    return false;
            }
        }

        private sealed class Parser
        {
            private const int MaxDepth = 128;

            private readonly string _text;
            private readonly Func<string, double?> _lookup;
            private readonly bool _collectOnly;
            private int _at;
            private int _depth;

            internal Parser(string text, Func<string, double?> lookup, bool collectOnly = false)
            {
                _text = text;
                _lookup = lookup;
                _collectOnly = collectOnly;
            }

            private void Enter()
            {
                if (++_depth > MaxDepth)
                {
                    throw new FormatException(
                        CadTexts.Get("cmd.constraint-expression.the-expression-is-nested-too-deeply")
                    );
                }
            }

            internal double Run()
            {
                double value = Sum();
                Skip();

                if (_at < _text.Length)
                {
                    throw new FormatException(
                        CadTexts.Format("cmd.constraint-expression.unexpected-in-the-expression", _text[_at])
                    );
                }

                return value;
            }

            private void Skip()
            {
                while (_at < _text.Length && char.IsWhiteSpace(_text[_at]))
                {
                    _at++;
                }
            }

            private bool Take(char c)
            {
                Skip();

                if (_at < _text.Length && _text[_at] == c)
                {
                    _at++;
                    return true;
                }

                return false;
            }

            private double Sum()
            {
                Enter();

                try
                {
                    double value = Product();

                    while (true)
                    {
                        if (Take('+'))
                        {
                            value += Product();
                        }
                        else if (Take('-'))
                        {
                            value -= Product();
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

            private double Product()
            {
                double value = Power();

                while (true)
                {
                    if (Take('*'))
                    {
                        value *= Power();
                    }
                    else if (Take('/'))
                    {
                        double by = Power();

                        if (by == 0.0)
                        {
                            if (_collectOnly)
                            {
                                continue;
                            }

                            throw new FormatException(
                                CadTexts.Get("cmd.constraint-expression.the-expression-divides-by-zero")
                            );
                        }

                        value /= by;
                    }
                    else if (Take('%'))
                    {
                        double by = Power();

                        if (by == 0.0)
                        {
                            if (_collectOnly)
                            {
                                continue;
                            }

                            throw new FormatException(
                                CadTexts.Get("cmd.constraint-expression.the-expression-divides-by-zero")
                            );
                        }

                        value %= by;
                    }
                    else
                    {
                        return value;
                    }
                }
            }

            private double Power()
            {
                Enter();

                try
                {
                    double value = Unary();

                    // AutoCAD 2021 evaluates ^ left to right (2^3^2 = 64) with unary sign binding tighter (-2^2 = 4).
                    int steps = 0;

                    while (Take('^'))
                    {
                        if (++steps > MaxDepth)
                        {
                            throw new FormatException(
                                CadTexts.Get("cmd.constraint-expression.the-expression-is-too-deeply-nested")
                            );
                        }

                        value = Math.Pow(value, Unary());
                    }

                    return value;
                }
                finally
                {
                    _depth--;
                }
            }

            private double Unary()
            {
                Enter();

                try
                {
                    if (Take('-'))
                    {
                        return -Unary();
                    }

                    if (Take('+'))
                    {
                        return Unary();
                    }

                    return Atom();
                }
                finally
                {
                    _depth--;
                }
            }

            private double Atom()
            {
                Skip();

                if (_at >= _text.Length)
                {
                    throw new FormatException(CadTexts.Get("cmd.constraint-expression.the-expression-ends-too-soon"));
                }

                char c = _text[_at];

                if (c == '(')
                {
                    _at++;
                    double inside = Sum();

                    if (!Take(')'))
                    {
                        throw new FormatException(
                            CadTexts.Get("cmd.constraint-expression.a-bracket-of-the-expression-is")
                        );
                    }

                    return inside;
                }

                if (char.IsDigit(c) || c == '.')
                {
                    int start = _at;

                    while (_at < _text.Length && (char.IsDigit(_text[_at]) || _text[_at] == '.'))
                    {
                        _at++;
                    }

                    if (
                        _at < _text.Length
                        && (_text[_at] == 'e' || _text[_at] == 'E')
                        && _at + 1 < _text.Length
                        && (char.IsDigit(_text[_at + 1]) || _text[_at + 1] == '-' || _text[_at + 1] == '+')
                    )
                    {
                        _at += 2;

                        while (_at < _text.Length && char.IsDigit(_text[_at]))
                        {
                            _at++;
                        }
                    }

                    if (
                        !double.TryParse(
                            _text.Substring(start, _at - start),
                            NumberStyles.Float,
                            CultureInfo.InvariantCulture,
                            out double number
                        )
                        || double.IsNaN(number)
                        || double.IsInfinity(number)
                    )
                    {
                        throw new FormatException(
                            CadTexts.Format(
                                "cmd.constraint-expression.is-not-a-number",
                                _text.Substring(start, _at - start)
                            )
                        );
                    }

                    return number;
                }

                if (char.IsLetter(c) || c == '_')
                {
                    int start = _at;

                    while (_at < _text.Length && (char.IsLetterOrDigit(_text[_at]) || _text[_at] == '_'))
                    {
                        _at++;
                    }

                    string name = _text.Substring(start, _at - start);
                    Skip();

                    if (_at < _text.Length && _text[_at] == '(' && IsReserved(name))
                    {
                        _at++;
                        var arguments = new List<double> { Sum() };

                        while (Take(',') || Take(';'))
                        {
                            arguments.Add(Sum());
                        }

                        if (!Take(')'))
                        {
                            throw new FormatException(
                                CadTexts.Get("cmd.constraint-expression.a-bracket-of-the-expression-is")
                            );
                        }

                        return Call(name.ToLowerInvariant(), arguments);
                    }

                    if (string.Equals(name, "pi", StringComparison.OrdinalIgnoreCase))
                    {
                        return Math.PI;
                    }

                    double? found = _lookup?.Invoke(name);

                    if (!found.HasValue)
                    {
                        if (string.Equals(name, "e", StringComparison.OrdinalIgnoreCase))
                        {
                            return Math.E;
                        }

                        throw new FormatException(
                            CadTexts.Format("cmd.constraint-expression.is-not-a-parameter", name)
                        );
                    }

                    return found.Value;
                }

                throw new FormatException(CadTexts.Format("cmd.constraint-expression.unexpected-in-the-expression", c));
            }

            private static double Call(string name, List<double> a)
            {
                const double Rad = Math.PI / 180.0;
                bool two = a.Count == 2;

                switch (name)
                {
                    case "sin" when a.Count == 1:
                        return Math.Sin(a[0] * Rad);
                    case "cos" when a.Count == 1:
                        return Math.Cos(a[0] * Rad);
                    case "tan" when a.Count == 1:
                        return Math.Tan(a[0] * Rad);
                    case "asin" when a.Count == 1:
                        return Math.Asin(a[0]) / Rad;
                    case "acos" when a.Count == 1:
                        return Math.Acos(a[0]) / Rad;
                    case "atan" when a.Count == 1:
                        return Math.Atan(a[0]) / Rad;
                    case "sinh" when a.Count == 1:
                        return Math.Sinh(a[0]);
                    case "cosh" when a.Count == 1:
                        return Math.Cosh(a[0]);
                    case "tanh" when a.Count == 1:
                        return Math.Tanh(a[0]);
                    case "asinh" when a.Count == 1:
                    {
                        double x = a[0];
                        double abs = Math.Abs(x);
                        double y =
                            abs > 1E8 ? Math.Log(abs) + Math.Log(2.0) : Math.Log(abs + Math.Sqrt(abs * abs + 1.0));
                        return x < 0.0 ? -y : y;
                    }
                    case "acosh" when a.Count == 1:
                        return a[0] < 1.0 ? double.NaN : Math.Log(a[0] + Math.Sqrt(a[0] * a[0] - 1.0));
                    case "atanh" when a.Count == 1:
                        return Math.Abs(a[0]) >= 1.0 ? double.NaN : 0.5 * Math.Log((1.0 + a[0]) / (1.0 - a[0]));
                    case "sqrt" when a.Count == 1:
                        return Math.Sqrt(a[0]);
                    case "abs" when a.Count == 1:
                        return Math.Abs(a[0]);
                    case "sign" when a.Count == 1:
                        return double.IsNaN(a[0]) ? double.NaN : Math.Sign(a[0]);
                    case "exp" when a.Count == 1:
                        return Math.Exp(a[0]);
                    case "exp10" when a.Count == 1:
                        return Math.Pow(10.0, a[0]);
                    case "ln" when a.Count == 1:
                        return Math.Log(a[0]);
                    case "log" when a.Count == 1:
                        return Math.Log10(a[0]);
                    case "d2r" when a.Count == 1:
                        return a[0] * Rad;
                    case "r2d" when a.Count == 1:
                        return a[0] / Rad;
                    case "floor" when a.Count == 1:
                        return Math.Floor(a[0]);
                    case "ceil" when a.Count == 1:
                        return Math.Ceiling(a[0]);
                    case "trunc" when a.Count == 1:
                        return Math.Truncate(a[0]);
                    case "round" when a.Count == 1:
                        return Math.Floor(a[0] + 0.5);
                    case "min" when two:
                        return Math.Min(a[0], a[1]);
                    case "max" when two:
                        return Math.Max(a[0], a[1]);
                    case "pow" when two:
                        return Math.Pow(a[0], a[1]);
                    default:
                        throw new FormatException(
                            CadTexts.Format("cmd.constraint-expression.the-function-is-not-given-the", name)
                        );
                }
            }
        }
    }
}
