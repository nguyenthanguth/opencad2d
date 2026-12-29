using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace OpenCAD2D
{
    /// <summary>
    /// The formula of a table cell, as AutoCAD 2021 reads one (<c>=Sum(A1:B3)</c>, <c>=A1+B2*2</c>): the arithmetic of
    /// <see cref="CadFieldFormula"/> (numbers, brackets, + - * / ^, sqrt, abs, sin, cos, tan, atan, exp, ln, log, pi), the
    /// references to cells by their column's letters and row's number (<c>B3</c>, <c>$B$3</c>), and the functions
    /// <c>Sum</c>, <c>Average</c> and <c>Count</c> of a range (<c>A1:B3</c>) or of cells and ranges beside each other
    /// (<c>Sum(A1:A3, C1)</c>). A function passes over the cells that are empty or hold words that are no number; an average
    /// of no number is an error, and so is a sum of words alone; a cell of words read by itself (<c>=A2+1</c>) makes the formula an error. The references of a formula copied one cell down move one row down,
    /// those with a <c>$</c> before the column or the row staying where they are.
    /// </summary>
    internal sealed class CadTableFormula
    {
        private static readonly Regex Reference = new Regex(
            @"^(\$?)([A-Za-z]{1,3})(\$?)(\d{1,6})$",
            RegexOptions.ECMAScript
        );

        private static readonly Regex Anywhere = new Regex(
            @"(?<![A-Za-z0-9_$])(\$?)([A-Za-z]{1,3})(\$?)(\d{1,6})(?![A-Za-z0-9_(])",
            RegexOptions.ECMAScript
        );

        // A reference, or a range of two, as Anywhere finds one: groups 1 to 4 are the first cell's $, letters, $ and number, 5 to 8 the second's.
        private static readonly Regex Span = new Regex(
            @"(?<![A-Za-z0-9_$])(\$?)([A-Za-z]{1,3})(\$?)(\d{1,6})(?![A-Za-z0-9_(])(?:\s*:\s*(\$?)([A-Za-z]{1,3})(\$?)(\d{1,6})(?![A-Za-z0-9_(]))?",
            RegexOptions.ECMAScript
        );

        /// <summary>Works a formula out against the cells of a table.</summary>
        /// <param name="formula">The expression, without its <c>=</c>.</param>
        /// <param name="cell">The number a cell holds, by its row and column from nought; null where it holds none (empty, or words that are no number).</param>
        /// <param name="holds">Whether a cell holds anything at all (for Average and Count to leave the empty ones out).</param>
        /// <param name="rows">How many rows the table has: a range is cut to them, the cells beyond holding nothing.</param>
        /// <param name="columns">How many columns the table has.</param>
        /// <param name="value">The value.</param>
        /// <param name="isWhole">Whether the value is whole and every number that made it was.</param>
        /// <param name="real">Whether a cell's number is a real one though it may be whole; where it is given, an average is real too.</param>
        /// <returns>False where the formula is not one, or reads a cell of words.</returns>
        internal static bool TryEvaluate(
            string formula,
            Func<int, int, double?> cell,
            Func<int, int, bool> holds,
            int rows,
            int columns,
            out double value,
            out bool isWhole,
            Func<int, int, bool> real = null
        ) => CadFieldFormula.TryEvaluate(formula, cell, holds, rows, columns, out value, out isWhole, real);

        /// <summary>The row and column, from nought, a reference such as C3 names; false for any other text.</summary>
        /// <param name="text">The reference.</param>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <returns>Whether it is a reference.</returns>
        internal static bool TryReference(string text, out int row, out int column)
        {
            row = column = 0;
            Match match = Reference.Match(text ?? string.Empty);

            if (!match.Success)
            {
                return false;
            }

            column = ColumnOf(match.Groups[2].Value);
            row = int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture) - 1;
            return row >= 0;
        }

        /// <summary>The formula with its references moved, as a cell copied by Paste moves them: each reference not held by a <c>$</c> by the rows and columns given.</summary>
        /// <param name="formula">The formula, from its <c>=</c> or not.</param>
        /// <param name="rows">The rows to move down (up where below nought).</param>
        /// <param name="columns">The columns to move right.</param>
        /// <returns>The formula; a reference moved out of the table (row or column below the first) is left as it was.</returns>
        internal static string Shift(string formula, int rows, int columns) => Anywhere.Replace(formula, m =>
            {
                int column = ColumnOf(m.Groups[2].Value);
                int row = int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture) - 1;

                if (row < 0)
                {
                    return m.Value;
                }

                int newColumn = m.Groups[1].Length > 0 ? column : column + columns;
                int newRow = m.Groups[3].Length > 0 ? row : row + rows;

                if (newColumn < 0 || newRow < 0)
                {
                    return m.Value;
                }

                return m.Groups[1].Value
                    + CadTableEditor.ColumnName(newColumn)
                    + m.Groups[3].Value
                    + (newRow + 1).ToString(CultureInfo.InvariantCulture);
            });

        /// <summary>The cells a formula reads, each reference as a block of one cell and each range as the block between its corners, so that the formulas that depend on a cell can be found.</summary>
        /// <param name="formula">The expression.</param>
        /// <returns>The blocks in the order they stand, each as top row, left column, bottom row and right column from nought; as typed, so not cut to a table.</returns>
        internal static List<int[]> Reads(string formula)
        {
            var found = new List<int[]>();

            foreach (Match m in Span.Matches(formula ?? string.Empty))
            {
                int row = int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture) - 1;

                if (row < 0)
                {
                    continue;
                }

                int column = ColumnOf(m.Groups[2].Value);
                int lastRow = row;
                int lastColumn = column;

                if (m.Groups[8].Success)
                {
                    lastRow = int.Parse(m.Groups[8].Value, CultureInfo.InvariantCulture) - 1;

                    if (lastRow < 0)
                    {
                        continue;
                    }

                    lastColumn = ColumnOf(m.Groups[6].Value);
                }

                found.Add(
                    new[]
                    {
                        Math.Min(row, lastRow),
                        Math.Min(column, lastColumn),
                        Math.Max(row, lastRow),
                        Math.Max(column, lastColumn),
                    }
                );
            }

            return found;
        }

        /// <summary>
        /// The formula with its references moved as AutoCAD 2021 moves them when rows or columns are put in or taken out (checked
        /// in its console, <c>$</c> anchors moving too): a reference past the place goes along, a range across it grows or
        /// shrinks, a range of rows 3 to 5 with a row put in at 4 becoming rows 3 to 6 and with row 4 taken out rows 3 to 4, and
        /// a reference to a cell taken out, or a range with every cell taken out, becomes <c>#ERR</c>, which no formula can work out.
        /// </summary>
        /// <param name="formula">The formula, from its <c>=</c> or not.</param>
        /// <param name="rows">True where rows are put in or taken out, false where columns are.</param>
        /// <param name="at">The first row or column put in at, or taken out, from nought.</param>
        /// <param name="count">How many put in, above nought; how many taken out, below it.</param>
        /// <returns>The formula.</returns>
        internal static string Move(string formula, bool rows, int at, int count) => Span.Replace(formula, m =>
            {
                int row = int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture) - 1;

                if (row < 0)
                {
                    return m.Value;
                }

                int column = ColumnOf(m.Groups[2].Value);
                int first = rows ? row : column;
                int second = first;
                int secondRow = row;
                int secondColumn = column;

                if (m.Groups[8].Success)
                {
                    secondRow = int.Parse(m.Groups[8].Value, CultureInfo.InvariantCulture) - 1;

                    if (secondRow < 0)
                    {
                        return m.Value;
                    }

                    secondColumn = ColumnOf(m.Groups[6].Value);
                    second = rows ? secondRow : secondColumn;
                }

                int low = Math.Min(first, second);
                int high = Math.Max(first, second);
                int newLow = low;
                int newHigh = high;

                if (count > 0)
                {
                    newLow = low >= at ? low + count : low;
                    newHigh = high >= at ? high + count : high;
                }
                else
                {
                    int taken = -count;

                    if (low >= at && high < at + taken)
                    {
                        return "#ERR";
                    }

                    newLow = low < at ? low : Math.Max(at, low - taken);
                    newHigh = high < at ? high : Math.Max(at - 1, high - taken);
                }

                int newFirst = first <= second ? newLow : newHigh;
                int newSecond = first <= second ? newHigh : newLow;
                string result = Cell(
                    m.Groups[1].Value,
                    m.Groups[3].Value,
                    rows ? newFirst : row,
                    rows ? column : newFirst
                );

                if (!m.Groups[8].Success)
                {
                    return result;
                }

                int firstEnd = m.Groups[4].Index + m.Groups[4].Length - m.Index;
                int secondStart = m.Groups[5].Index - m.Index;
                return result
                    + m.Value.Substring(firstEnd, secondStart - firstEnd)
                    + Cell(
                        m.Groups[5].Value,
                        m.Groups[7].Value,
                        rows ? newSecond : secondRow,
                        rows ? secondColumn : newSecond
                    );
            });

        private static string Cell(string columnAnchor, string rowAnchor, int row, int column) =>
            columnAnchor
            + CadTableEditor.ColumnName(column)
            + rowAnchor
            + (row + 1).ToString(CultureInfo.InvariantCulture);

        private static int ColumnOf(string letters)
        {
            int column = 0;

            foreach (char letter in letters.ToUpperInvariant())
            {
                column = column * 26 + (letter - 'A' + 1);
            }

            return column - 1;
        }

        /// <summary>The words a formula that cannot be worked out shows in its cell, as AutoCAD shows an error.</summary>
        internal const string Error = "#####";
    }
}
