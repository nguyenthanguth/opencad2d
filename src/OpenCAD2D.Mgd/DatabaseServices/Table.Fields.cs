using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    // Formulas in cells, the direction the rows run and the pieces of a broken table.
    public partial class Table
    {
        // The formulas written to a table in no drawing, which holds no field: they are made as it is appended.
        private readonly HashSet<string> _formulas = new HashSet<string>(StringComparer.Ordinal);

        // Words from "=" written as words of a cell are a formula, as AutoCAD 2021; written as a value they stay words.
        private static bool IsFormula(string words) => words != null && words.Length > 1 && words[0] == '=';

        private CadDocument Fields => Home.Document ?? CadDocument.From(Home.Drawing);

        // Makes the formula of a cell and works it out, or keeps it for a table in no drawing.
        private void PutFormula(int row, int column, string formula)
        {
            if (Home == null)
            {
                PutContent(row, column, t => t.SetTextString(row, column, formula));
                _formulas.Add(formula);
                return;
            }

            PutContent(row, column, t => OverBlock(t, row, column, () => t.SetFormula(row, column, 0, formula)));
            Evaluate(Data);
        }

        private void Evaluate(DxfTable table)
        {
            CadDocument document = Fields;
            Home.OnOwner(() =>
            {
                Home.Changing(table);
                Refusals.Run(() =>
                    CadTableEditor.UpdateFields(
                        document,
                        table,
                        CadFieldContexts.Demand,
                        document.FieldVariable,
                        tool: true
                    )
                );
            });
        }

        // The formulas a table was given while it was in no drawing, row by row.
        private void PutKeptFormulas()
        {
            if (_formulas.Count == 0)
            {
                return;
            }

            DxfTable table = Data;
            var cells = new List<(int Row, int Column, string Formula)>();

            for (int r = 0, rows = table.NumRows, columns = table.NumColumns; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    if (table.TextString(r, c) is { } words && _formulas.Contains(words))
                    {
                        cells.Add((r, c, words));
                    }
                }
            }

            _formulas.Clear();

            if (cells.Count == 0)
            {
                return;
            }

            Home.OnOwner(() =>
            {
                Home.Changing(table);
                Refusals.Run(() =>
                {
                    foreach ((int row, int column, string formula) in cells)
                    {
                        table.SetFormula(row, column, 0, formula);
                    }
                });
            });
            Evaluate(table);
        }

        // Puts rows or columns in or takes them out (a count below nought) and moves the references of the formulas with
        // them, as AutoCAD 2021: =Sum(A2:A6) with row 3 taken out reads A2:A5.
        private void Shift(Action<DxfTable> change, bool rows, int at, int count)
        {
            Edit(t =>
            {
                change(t);
                CadTableEditor.MoveFormulas(t, rows, at, count);
            });

            if (Home == null)
            {
                MoveKeptCells(rows, at, count);
            }

            if (_formulas.Count > 0)
            {
                MoveKeptFormulas(rows, at, count);
            }
            else if (Home != null && Data.GetFieldCells().Count > 0)
            {
                Evaluate(Data);
            }
        }

        // The same for a table in no drawing, whose formulas are still the words of their cells.
        private void MoveKeptFormulas(bool rows, int at, int count)
        {
            DxfTable table = Data;
            var moved = new List<(int Row, int Column, string Formula)>();

            for (int r = 0, height = table.NumRows, width = table.NumColumns; r < height; r++)
            {
                for (int c = 0; c < width; c++)
                {
                    if (table.TextString(r, c) is { } words && _formulas.Contains(words))
                    {
                        moved.Add((r, c, CadTableFormula.Move(words, rows, at, count)));
                    }
                }
            }

            _formulas.Clear();

            foreach ((int row, int column, string formula) in moved)
            {
                PutFormula(row, column, formula);
            }
        }

        private string FormulaAt(int row, int column)
        {
            if (!In(row, column))
            {
                return null;
            }

            if (Home != null)
            {
                return Wrapping.Made(() => Data.GetFormula(row, column, 0));
            }

            return Data.TextString(row, column) is { } words && _formulas.Contains(words) ? words : null;
        }

        /// <summary>
        /// Gets the formula of a cell without its "=", in parentheses as AutoCAD 2021 gives it: <c>(Sum(A3:A6))</c>; empty
        /// where the cell has none.
        /// </summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <returns>The formula.</returns>
        [Obsolete("Use Cells[row, column].Contents[0].Formula.")]
        public virtual string GetFormula(int row, int column, int contentIndex)
        {
            First(contentIndex);
            string formula = FormulaAt(row, column);

            if (string.IsNullOrEmpty(formula))
            {
                return string.Empty;
            }

            string expression = formula.TrimStart('=');
            return expression.StartsWith('(') && expression.EndsWith(')') ? expression : "(" + expression + ")";
        }

        /// <summary>Whether a cell holds a formula.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <returns>True where it does.</returns>
        [Obsolete("Use Cells[row, column].Contents[0].HasFormula.")]
        public virtual bool HasFormula(int row, int column, int contentIndex)
        {
            First(contentIndex);
            return !string.IsNullOrEmpty(FormulaAt(row, column));
        }

        /// <summary>
        /// Gives a cell a formula, from its "=", and works it out: <c>=Sum(A3:A6)</c> over 30, 40, 50 and 60 shows 180. Words
        /// with no "=" are words, and empty words take the formula and the content out, as AutoCAD 2021.
        /// </summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <param name="formula">The formula.</param>
        [Obsolete("Use Cells[row, column].Contents[0].Formula.")]
        public virtual void SetFormula(int row, int column, int contentIndex, string formula)
        {
            First(contentIndex);
            PutWords(row, column, formula);
        }

        // ---- The way the rows run ----

        /// <summary>
        /// Gets or sets which way the rows run: NotSet downwards, LeftToRight upwards. Set, the table stays where it is seen
        /// and its position goes to the edge the rows now start at, as AutoCAD 2021: a table 40 high at (5, 7) turned
        /// upwards is at (5, -33).
        /// </summary>
        /// <exception cref="Runtime.Exception">eInvalidInput for another direction.</exception>
        public virtual FlowDirection FlowDirection
        {
            get => Flow(Data.FlowDirection);
            set
            {
                DxfFlowDirection flow = Flow(value);
                bool turned = flow != Data.FlowDirection;
                Vector3d up = PlacedNormal.GetNormal().CrossProduct(Direction);
                double height = Height;
                Edit(t => t.FlowDirection = flow);

                if (turned && height > 0.0)
                {
                    PlacedAt += up * (flow == DxfFlowDirection.BottomToTop ? -height : height);
                }
            }
        }

        // AutoCAD 2021 says NotSet for rows running down and LeftToRight for rows running up, and refuses the other names.
        internal static FlowDirection Flow(DxfFlowDirection flow) =>
            flow == DxfFlowDirection.BottomToTop ? FlowDirection.LeftToRight : FlowDirection.NotSet;

        internal static DxfFlowDirection Flow(FlowDirection flow) =>
            flow switch
            {
                FlowDirection.NotSet => DxfFlowDirection.TopToBottom,
                FlowDirection.LeftToRight => DxfFlowDirection.BottomToTop,
                _ => throw new Exception(ErrorStatus.InvalidInput),
            };

        // ---- A table broken into pieces ----

        /// <summary>Gets or sets whether the table is broken into pieces.</summary>
        public virtual bool BreakEnabled
        {
            get => Data.BreakEnabled;
            set => Edit(t => t.BreakEnabled = value);
        }

        /// <summary>Gets or sets where the next piece goes: Right, DownOrUp or Left.</summary>
        public virtual TableBreakFlowDirection BreakFlowDirection
        {
            get => (TableBreakFlowDirection)(int)Data.BreakFlowDirection;
            set => Edit(t => t.BreakFlowDirection = (DxfTableBreakFlowDirection)(int)value);
        }

        /// <summary>Gets or sets how the table is broken.</summary>
        public virtual TableBreakOptions BreakOptions
        {
            get
            {
                DxfTable t = Data;
                return (t.BreakEnabled ? TableBreakOptions.EnableBreaking : TableBreakOptions.None)
                    | (t.RepeatTopLabels ? TableBreakOptions.RepeatTopLabels : TableBreakOptions.None)
                    | (t.RepeatBottomLabels ? TableBreakOptions.RepeatBottomLabels : TableBreakOptions.None)
                    | (t.AllowManualPositions ? TableBreakOptions.AllowManualPositions : TableBreakOptions.None)
                    | (t.AllowManualHeights ? TableBreakOptions.AllowManualHeights : TableBreakOptions.None);
            }
            set =>
                Edit(t =>
                {
                    t.BreakEnabled = (value & TableBreakOptions.EnableBreaking) != 0;
                    t.RepeatTopLabels = (value & TableBreakOptions.RepeatTopLabels) != 0;
                    t.RepeatBottomLabels = (value & TableBreakOptions.RepeatBottomLabels) != 0;
                    t.AllowManualPositions = (value & TableBreakOptions.AllowManualPositions) != 0;
                    t.AllowManualHeights = (value & TableBreakOptions.AllowManualHeights) != 0;
                });
        }

        /// <summary>Gets the height a piece breaks at; 0 for a table not broken.</summary>
        /// <param name="index">The piece, from 0.</param>
        /// <returns>The height.</returns>
        public virtual double GetBreakHeight(int index) =>
            Wrapping.Made(() => Data.BreakEnabled || index < 0 ? Data.GetBreakHeight(index) : 0.0);

        /// <summary>Sets the height a piece breaks at.</summary>
        /// <param name="index">The piece, from 0, below the number of rows.</param>
        /// <param name="height">The height, 0 or more; 0 is no limit.</param>
        public virtual void SetBreakHeight(int index, double height) => Edit(t => t.SetBreakHeight(index, height));

        /// <summary>
        /// Gets where a piece was put from the table's position; (0, 0, 0) for a piece that stands where the breaks put it,
        /// as AutoCAD 2021.
        /// </summary>
        /// <param name="index">The piece, from 0.</param>
        /// <returns>The way to it.</returns>
        public virtual Vector3d GetBreakOffset(int index) =>
            Wrapping.Made(() =>
            {
                var none = new Vector3d(0, 0, 0);

                if (index < 0)
                {
                    return Wrapping.From(Data.GetBreakOffset(index));
                }

                if (!Data.BreakEnabled || !Data.AllowManualPositions)
                {
                    return none;
                }

                try
                {
                    return Wrapping.From(Data.GetBreakOffset(index));
                }
                catch (ArgumentOutOfRangeException)
                {
                    // A piece the table does not have.
                    return none;
                }
            });

        /// <summary>Puts a piece where it is asked for, from the table's position.</summary>
        /// <param name="index">The piece, from 1.</param>
        /// <param name="offset">The way to it.</param>
        public virtual void SetBreakOffset(int index, Vector3d offset) =>
            Edit(t => t.SetBreakOffset(index, Wrapping.To(offset)));

        /// <summary>Gets the space between the pieces.</summary>
        /// <returns>The space.</returns>
        public virtual double GetBreakSpacing() => Wrapping.Made(() => Data.BreakSpacing);

        /// <summary>Sets the space between the pieces.</summary>
        /// <param name="spacing">0 or more.</param>
        public virtual void SetBreakSpacing(double spacing) => Edit(t => t.BreakSpacing = spacing);
    }
}
