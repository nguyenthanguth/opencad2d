using System;
using System.Collections.Generic;

namespace OpenCAD2D
{
    // The step of a figure of many equations: the same least change as SolveWeightedStep gives, found by rotations that pass
    // over the zeros. A chain of 500 lines has 2,500 equations in 2,000 unknowns, each in two or four of them.
    internal static partial class CadConstraintSolver
    {
        // Figures of fewer equations are solved by SolveWeightedStep.
        private const int SparseFrom = 150;

        // One row of a sparse matrix, its columns ascending from Start on.
        private sealed class SparseRow
        {
            public int[] Columns;
            public double[] Values;
            public int Start;
            public int End;
        }

        // min ||W^(1/2) dx|| with J dx = r: B = J W^(-1/2), B' = Q R by Givens rotations, one unknown's row at a time, then
        // R' z = r and y = Q z. An equation that says nothing beside those before it is left out, as SolveWeightedStep leaves
        // out what it cannot tell from rounding.
        private static double[] SolveSparseStep(JacobianRow[] j, double[] r, double[] w, List<int> vars, int n)
        {
            int m = j.Length;
            var invSqrtW = new double[n];

            for (int k = 0; k < n; k++)
            {
                invSqrtW[k] = 1.0 / Math.Sqrt(w[vars[k]]);
            }

            var equationsOf = new List<int>[n];

            for (int k = 0; k < n; k++)
            {
                equationsOf[k] = new List<int>();
            }

            var norm = new double[m];

            for (int p = 0; p < m; p++)
            {
                double sumSq = 0.0;

                for (int i = 0; i < j[p].Columns.Length; i++)
                {
                    int k = j[p].Columns[i];
                    double value = j[p].Values[i] * invSqrtW[k];
                    sumSq += value * value;

                    if (value != 0.0)
                    {
                        equationsOf[k].Add(p);
                    }
                }

                norm[p] = Math.Sqrt(sumSq);
            }

            int[] order = Narrow(j, equationsOf, m);
            var rank = new int[m];

            for (int i = 0; i < m; i++)
            {
                rank[order[i]] = i;
            }

            var size = new double[m];

            for (int i = 0; i < m; i++)
            {
                size[i] = norm[order[i]];
            }

            var slots = new SparseRow[n];

            for (int k = 0; k < n; k++)
            {
                var columns = new int[equationsOf[k].Count];
                var values = new double[columns.Length];
                int count = 0;

                foreach (int p in equationsOf[k])
                {
                    if (norm[p] <= 1E-300)
                    {
                        continue;
                    }

                    columns[count] = rank[p];
                    values[count] = j[p].Values[Array.IndexOf(j[p].Columns, k)] * invSqrtW[k];
                    count++;
                }

                Array.Sort(columns, values, 0, count);
                slots[k] = new SparseRow
                {
                    Columns = columns,
                    Values = values,
                    End = count,
                };
            }

            var pivot = new int[m];

            for (int i = 0; i < m; i++)
            {
                pivot[i] = -1;
            }

            var turns = new List<(int Upper, int Lower, double C, double S)>();

            void Insert(int slot)
            {
                SparseRow row = slots[slot];

                while (row.Start < row.End)
                {
                    int column = row.Columns[row.Start];

                    if (Math.Abs(row.Values[row.Start]) <= 1E-14 * size[column])
                    {
                        row.Start++;
                        continue;
                    }

                    if (pivot[column] < 0)
                    {
                        pivot[column] = slot;
                        return;
                    }

                    Rotate(slots, pivot[column], slot, turns);
                    row = slots[slot];
                }
            }

            var entering = new List<int>();

            for (int k = 0; k < n; k++)
            {
                if (slots[k].End > 0)
                {
                    entering.Add(k);
                }
            }

            entering.Sort(
                (a, b) =>
                {
                    int by = slots[a].Columns[0].CompareTo(slots[b].Columns[0]);
                    by = by != 0 ? by : invSqrtW[b].CompareTo(invSqrtW[a]);
                    return by != 0 ? by : a.CompareTo(b);
                }
            );

            foreach (int k in entering)
            {
                Insert(k);
            }

            var z = new double[m];
            var left = new double[m];

            for (int i = 0; i < m; i++)
            {
                left[i] = r[order[i]];
            }

            var solution = new double[n];
            bool any = false;

            for (int i = 0; i < m; i++)
            {
                int slot = pivot[i];

                if (slot < 0)
                {
                    continue;
                }

                SparseRow row = slots[slot];
                double diagonal = row.Values[row.Start];

                // A pivot that stayed a speck: its equation follows from those before it, the rest of its row goes on down.
                if (Math.Abs(diagonal) <= 1E-13 * size[i])
                {
                    pivot[i] = -1;
                    row.Start++;
                    Insert(slot);
                    continue;
                }

                z[i] = left[i] / diagonal;

                for (int t = row.Start + 1; t < row.End; t++)
                {
                    left[row.Columns[t]] -= row.Values[t] * z[i];
                }

                solution[slot] = z[i];
                any = true;
            }

            if (!any)
            {
                return null;
            }

            // The rotations made while the pivots were read turn only rows below them, which hold nothing of the solution yet.
            for (int t = turns.Count - 1; t >= 0; t--)
            {
                (int upper, int lower, double c, double s) = turns[t];
                double a = solution[upper];
                double b = solution[lower];
                solution[upper] = c * a - s * b;
                solution[lower] = s * a + c * b;
            }

            for (int k = 0; k < n; k++)
            {
                solution[k] *= invSqrtW[k];
            }

            return solution;
        }

        // Turns the lower row's first number into the upper row, whose first column is the same.
        private static void Rotate(SparseRow[] slots, int upper, int lower, List<(int, int, double, double)> turns)
        {
            SparseRow a = slots[upper];
            SparseRow b = slots[lower];
            double x = a.Values[a.Start];
            double y = b.Values[b.Start];
            double large = Math.Max(Math.Abs(x), Math.Abs(y));
            double h = large * Math.Sqrt(x / large * (x / large) + y / large * (y / large));
            double c = x / h;
            double s = y / h;
            int most = a.End - a.Start + b.End - b.Start;
            var columnsA = new int[most];
            var valuesA = new double[most];
            var columnsB = new int[most];
            var valuesB = new double[most];
            int count = 0;
            int countB = 0;
            int i = a.Start;
            int k = b.Start;

            while (i < a.End || k < b.End)
            {
                int column = k >= b.End || (i < a.End && a.Columns[i] <= b.Columns[k]) ? a.Columns[i] : b.Columns[k];
                double va = i < a.End && a.Columns[i] == column ? a.Values[i++] : 0.0;
                double vb = k < b.End && b.Columns[k] == column ? b.Values[k++] : 0.0;
                columnsA[count] = column;
                valuesA[count] = c * va + s * vb;
                count++;
                double down = c * vb - s * va;

                if (down != 0.0 && column != a.Columns[a.Start])
                {
                    columnsB[countB] = column;
                    valuesB[countB] = down;
                    countB++;
                }
            }

            slots[upper] = new SparseRow
            {
                Columns = columnsA,
                Values = valuesA,
                End = count,
            };
            slots[lower] = new SparseRow
            {
                Columns = columnsB,
                Values = valuesB,
                End = countB,
            };
            turns.Add((upper, lower, c, s));
        }

        // The equations in an order in which those that share an unknown stand near one another (reverse Cuthill-McKee), so
        // that the rows stay short: a chain's equations in the order of the chain.
        private static int[] Narrow(JacobianRow[] j, List<int>[] equationsOf, int m)
        {
            var degree = new int[m];

            for (int p = 0; p < m; p++)
            {
                foreach (int k in j[p].Columns)
                {
                    degree[p] += equationsOf[k].Count;
                }
            }

            int ByDegree(int a, int b) => degree[a] != degree[b] ? degree[a].CompareTo(degree[b]) : a.CompareTo(b);

            var starts = new int[m];

            for (int p = 0; p < m; p++)
            {
                starts[p] = p;
            }

            Array.Sort(starts, ByDegree);
            var seen = new bool[m];
            var taken = new bool[equationsOf.Length];
            var order = new List<int>(m);
            var next = new List<int>();

            foreach (int start in starts)
            {
                if (seen[start])
                {
                    continue;
                }

                seen[start] = true;
                order.Add(start);

                for (int at = order.Count - 1; at < order.Count; at++)
                {
                    next.Clear();

                    foreach (int k in j[order[at]].Columns)
                    {
                        if (taken[k])
                        {
                            continue;
                        }

                        taken[k] = true;

                        foreach (int p in equationsOf[k])
                        {
                            if (!seen[p])
                            {
                                seen[p] = true;
                                next.Add(p);
                            }
                        }
                    }

                    next.Sort(ByDegree);
                    order.AddRange(next);
                }
            }

            order.Reverse();
            return order.ToArray();
        }
    }
}
