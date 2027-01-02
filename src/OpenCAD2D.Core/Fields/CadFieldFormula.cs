using System;
using System.Globalization;

namespace OpenCAD2D
{
    /// <summary>
    /// The formula of an AcExpr field, as AutoCAD 2021 works one out (checked in its console): numbers, brackets, + - * / ^ and
    /// the functions sqrt, abs, sin, cos, tan, atan, exp, ln, log and the constant pi, the angles in degrees. A result of whole
    /// numbers that is whole is a whole number (<c>2*3+1</c> is 7); any other is a real (<c>(3+4)/2</c> is 3.5).
    /// </summary>
    internal sealed class CadFieldFormula
    {
        private readonly string _text;
        private readonly Func<int, int, double?> _cell;
        private readonly Func<int, int, bool> _holds;
        private readonly int _rows;
        private readonly int _columns;

        /// <summary>How deep brackets, signs and powers may nest in a formula.</summary>
        private const int MaxDepth = 256;

        private int _at;
        private int _depth;
        private bool _real;

        // Says whether a cell's number is a real one though it may be whole, such as 20.0; null where only the value says.
        private Func<int, int, bool> _realCell;

        private CadFieldFormula(
            string text,
            Func<int, int, double?> cell = null,
            Func<int, int, bool> holds = null,
            int rows = 0,
            int columns = 0
        )
        {
            _text = text ?? string.Empty;
            _cell = cell;
            _holds = holds;
            _rows = rows;
            _columns = columns;
        }

        /// <summary>Works a formula out.</summary>
        /// <param name="formula">The formula.</param>
        /// <param name="value">The value.</param>
        /// <param name="isWhole">Whether every number in it is whole and so is the value.</param>
        /// <returns>False where the formula is not one.</returns>
        internal static bool TryEvaluate(string formula, out double value, out bool isWhole) =>
            TryEvaluate(formula, null, null, 0, 0, out value, out isWhole);

        /// <summary>Works a formula out, optionally resolving table cell references and aggregates (<c>Sum</c>, <c>Average</c>, <c>Count</c>).</summary>
        internal static bool TryEvaluate(
            string formula,
            Func<int, int, double?> cell,
            Func<int, int, bool> holds,
            int rows,
            int columns,
            out double value,
            out bool isWhole,
            Func<int, int, bool> real = null
        )
        {
            var reader = new CadFieldFormula(formula, cell, holds, rows, columns) { _realCell = real };

            try
            {
                value = reader.Sum();
                reader.Skip();
                bool ok = reader._at >= reader._text.Length && !double.IsNaN(value) && !double.IsInfinity(value);
                isWhole = ok && !reader._real && Math.Abs(value - Math.Round(value)) < 1E-9;
                return ok;
            }
            catch (FormatException)
            {
                value = 0.0;
                isWhole = false;
                return false;
            }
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
            double total = Product();

            while (true)
            {
                if (Take('+'))
                {
                    total += Product();
                }
                else if (Take('-'))
                {
                    total -= Product();
                }
                else
                {
                    return total;
                }
            }
        }

        private double Product()
        {
            double total = Power();

            while (true)
            {
                if (Take('*'))
                {
                    total *= Power();
                }
                else if (Take('/'))
                {
                    double divisor = Power();

                    if (divisor == 0.0)
                    {
                        throw new FormatException(CadTexts.Get("cmd.field-formula.a-formula-divides-by-nought"));
                    }

                    // AutoCAD 2021 always evaluates division in AcExpr as a real (Double), e.g. 8/2 -> 4.000000.
                    _real = true;
                    total /= divisor;
                }
                else
                {
                    return total;
                }
            }
        }

        private double Power()
        {
            int depth = _depth;
            Nest();

            try
            {
                double value = Unary();

                while (Take('^'))
                {
                    Nest();
                    _real = true;
                    value = Math.Pow(value, Unary());
                }

                return value;
            }
            finally
            {
                _depth = depth;
            }
        }

        private double Unary()
        {
            Nest();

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

        /// <summary>Counts one more level of brackets, signs or powers; a formula nested deeper than <see cref="MaxDepth"/> is no formula, not a stack overflow.</summary>
        private void Nest()
        {
            if (++_depth > MaxDepth)
            {
                throw new FormatException(CadTexts.Get("cmd.field-formula.a-formula-is-nested-too-deep"));
            }
        }

        private double Atom()
        {
            Skip();

            if (Take('('))
            {
                double inside = Sum();

                if (!Take(')'))
                {
                    throw new FormatException(CadTexts.Get("cmd.field-formula.a-bracket-of-a-formula-is"));
                }

                return inside;
            }

            int start = _at;

            if (_at < _text.Length && (char.IsLetter(_text[_at]) || (_cell != null && _text[_at] == '$')))
            {
                while (_at < _text.Length && (char.IsLetterOrDigit(_text[_at]) || (_cell != null && _text[_at] == '$')))
                {
                    _at++;
                }

                string word = _text.Substring(start, _at - start);
                string name = word.ToLowerInvariant();
                int save = _at;

                if (!Take('('))
                {
                    _at = save;

                    if (name == "pi")
                    {
                        _real = true;
                        return Math.PI;
                    }

                    if (_cell != null && CadTableFormula.TryReference(word, out int row, out int column))
                    {
                        double? cellValue = _cell(row, column);

                        if (!cellValue.HasValue)
                        {
                            if (_holds(row, column))
                            {
                                throw new FormatException(
                                    CadTexts.Get("cmd.field-formula.a-formula-reads-words-that-are")
                                );
                            }

                            return 0.0;
                        }

                        if (Math.Abs(cellValue.Value - Math.Round(cellValue.Value)) > 1E-9 || IsReal(row, column))
                        {
                            _real = true;
                        }

                        return cellValue.Value;
                    }

                    throw new FormatException(
                        _cell != null
                            ? CadTexts.Format("cmd.field-formula.a-formula-names-which-is-not", word)
                            : CadTexts.Format("cmd.field-formula.a-formula-names-which-is-not-2", name)
                    );
                }

                if (_cell != null && (name == "sum" || name == "average" || name == "count"))
                {
                    return Aggregate(name);
                }

                double argument = Sum();

                if (!Take(')'))
                {
                    throw new FormatException(CadTexts.Get("cmd.field-formula.a-bracket-of-a-formula-is"));
                }

                _real = true;
                return Function(name, argument);
            }

            while (_at < _text.Length && (char.IsDigit(_text[_at]) || _text[_at] == '.'))
            {
                _at++;
            }

            int mantissaEnd = _at;
            _at = ExponentEnd(_text, _at);

            if (
                _at == start
                || !double.TryParse(
                    _text.Substring(start, _at - start),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out double number
                )
                || double.IsInfinity(number)
            )
            {
                throw new FormatException(CadTexts.Get("cmd.field-formula.a-formula-expects-a-number"));
            }

            if (_at > mantissaEnd || _text.IndexOf('.', start, _at - start) >= 0)
            {
                _real = true;
            }

            return number;
        }

        /// <summary>
        /// Where the exponent of a number written in scientific form ends, <c>e</c> or <c>E</c>, a sign if any, and at least one digit:
        /// <c>3e9</c> and <c>1.5E-3</c>. The place itself where no exponent starts there, so <c>2e</c> and <c>1e+</c> leave the <c>e</c>
        /// to be read as what it is, a name that is no number.
        /// </summary>
        /// <param name="text">The formula.</param>
        /// <param name="at">Where the digits of the number end.</param>
        /// <returns>The place after the exponent, or <paramref name="at"/>.</returns>
        internal static int ExponentEnd(string text, int at)
        {
            if (at == 0 || at >= text.Length || (text[at] != 'e' && text[at] != 'E'))
            {
                return at;
            }

            int end = at + 1;

            if (end < text.Length && (text[end] == '+' || text[end] == '-'))
            {
                end++;
            }

            int digits = end;

            while (end < text.Length && text[end] >= '0' && text[end] <= '9')
            {
                end++;
            }

            return end > digits ? end : at;
        }

        /// <summary>Sum, Average or Count over the ranges and cells between the brackets just opened.</summary>
        private double Aggregate(string name)
        {
            double sum = 0.0;
            int count = 0;
            bool any = false;
            bool words = false;

            do
            {
                Skip();
                int start = _at;

                while (_at < _text.Length && (char.IsLetterOrDigit(_text[_at]) || _text[_at] == '$'))
                {
                    _at++;
                }

                if (!CadTableFormula.TryReference(_text.Substring(start, _at - start), out int row, out int column))
                {
                    throw new FormatException(CadTexts.Get("cmd.field-formula.a-formula-names-a-cell-or"));
                }

                int lastRow = row;
                int lastColumn = column;

                if (Take(':'))
                {
                    Skip();
                    int second = _at;

                    while (_at < _text.Length && (char.IsLetterOrDigit(_text[_at]) || _text[_at] == '$'))
                    {
                        _at++;
                    }

                    if (
                        !CadTableFormula.TryReference(
                            _text.Substring(second, _at - second),
                            out lastRow,
                            out lastColumn
                        )
                    )
                    {
                        throw new FormatException(CadTexts.Get("cmd.field-formula.a-range-of-cells-ends-at"));
                    }
                }

                // Cells beyond the table are empty, so a range typed far past it is cut to the table before it is walked.
                int bottom = Math.Min(Math.Max(row, lastRow), _rows - 1);
                int right = Math.Min(Math.Max(column, lastColumn), _columns - 1);

                for (int r = Math.Min(row, lastRow); r <= bottom; r++)
                {
                    for (int c = Math.Min(column, lastColumn); c <= right; c++)
                    {
                        double? number = _cell(r, c);

                        if (number.HasValue)
                        {
                            if (
                                name != "count"
                                && (Math.Abs(number.Value - Math.Round(number.Value)) > 1E-9 || IsReal(r, c))
                            )
                            {
                                _real = true;
                            }

                            sum += number.Value;
                            count++;
                            any = true;
                        }
                        else
                        {
                            words |= _holds(r, c);
                        }
                    }
                }
            } while (Take(','));

            if (!Take(')'))
            {
                throw new FormatException(CadTexts.Get("cmd.field-formula.a-bracket-of-a-formula-is"));
            }

            switch (name)
            {
                case "count":
                    return count;
                case "average":
                    if (!any)
                    {
                        throw new FormatException(CadTexts.Get("cmd.field-formula.a-formula-takes-the-average-of"));
                    }

                    double mean = sum / count;

                    // AutoCAD 2021's average is a real number whatever it reads.
                    if (_realCell != null || Math.Abs(mean - Math.Round(mean)) > 1E-9)
                    {
                        _real = true;
                    }

                    return mean;
                default:
                    // AutoCAD 2021 takes a sum of no number for an error, which a tool's formula is told; a formula of
                    // the app's own over cells that are all empty stays 0.
                    return any || !words && _realCell == null
                        ? sum
                        : throw new FormatException(CadTexts.Get("cmd.field-formula.a-formula-adds-up-no-number"));
            }
        }

        private bool IsReal(int row, int column) => _realCell != null && _realCell(row, column);

        private static double Function(string name, double x)
        {
            switch (name)
            {
                case "sqrt":
                    return Math.Sqrt(x);
                case "sqr":
                    return x * x;
                case "abs":
                    return Math.Abs(x);
                case "round":
                    return Math.Floor(x + 0.5);
                case "trunc":
                    return Math.Truncate(x);
                case "sin":
                    return Math.Sin(x * Math.PI / 180.0);
                case "cos":
                    return Math.Cos(x * Math.PI / 180.0);
                case "tan":
                    return Math.Tan(x * Math.PI / 180.0);
                case "asin":
                    return Math.Asin(x) * 180.0 / Math.PI;
                case "acos":
                    return Math.Acos(x) * 180.0 / Math.PI;
                case "atan":
                    return Math.Atan(x) * 180.0 / Math.PI;
                case "d2r":
                    return x * Math.PI / 180.0;
                case "r2d":
                    return x * 180.0 / Math.PI;
                case "exp":
                    return Math.Exp(x);
                case "exp10":
                    return Math.Pow(10.0, x);
                case "ln":
                    return Math.Log(x);
                case "log":
                    return Math.Log10(x);
                default:
                    throw new FormatException(
                        CadTexts.Format("cmd.field-formula.a-formula-names-which-is-not-2", name)
                    );
            }
        }
    }
}
