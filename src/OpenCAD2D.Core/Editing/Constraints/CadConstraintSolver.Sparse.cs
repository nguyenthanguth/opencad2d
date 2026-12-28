using System;
using System.Collections.Generic;

namespace OpenCAD2D
{
    // The step of a figure of many equations. With weights from 1 to 1E30 (what an edit placed) the rounding of
    // SolveWeightedStep's Gram-Schmidt is part of what an edit does: a line moved that shares a point with one held by GCFIX
    // leaves the others where they are, as AutoCAD 2021 does, which the exact least change does not. So a figure of 150
    // equations is solved with the same numbers as one of 149, as long as that costs little: first the same Gram-Schmidt on
    // rows that keep only the unknowns they are written in (a chain of 500 lines has 2,500 equations in 2,000 unknowns, each
    // in two or four of them), then, where those fill up (lines from one point, rings), SolveWeightedStep itself, and only past
    // that an exact step.
    internal static partial class CadConstraintSolver
    {
        // Figures of fewer equations are solved by SolveWeightedStep.
        private const int SparseFrom = 150;

        // The numbers the sparse Gram-Schmidt may pass over in one step before its rows count as full. Where
        // SolveWeightedStep can take the figure after all, a thousand an equation (a chain beside a fixed line passes over
        // more than a hundred), for a filled row costs more here than there; past DenseWork a million, a hundredth of a
        // second.
        private const long SharedPerEquation = 1000;
        private const long SharedWork = 1_000_000;

        // Equations, squared, times unknowns up to which SolveWeightedStep takes a figure whose rows fill up: a step of 450
        // equations in 600 unknowns takes about a quarter of a second.
        private const double DenseWork = 1.5E8;

        // A sum of numbers, or a sparse matrix's row, its columns ascending.
        private sealed class SparseRow
        {
            public int[] Columns;
            public double[] Values;
        }

        // The same step as SolveWeightedStep, down to the last bit: only the noughts are passed over, and a sum or a difference
        // with one of them changes nothing. Null with filled set where the rows fill up past the budget.
        private static double[] SolveSharedStep(
            JacobianRow[] j,
            double[] r,
            double[] w,
            List<int> vars,
            int n,
            long budget,
            out bool filled
        )
        {
            filled = false;
            int m = j.Length;
            var invSqrtW = new double[n];

            for (int k = 0; k < n; k++)
            {
                invSqrtW[k] = 1.0 / Math.Sqrt(w[vars[k]]);
            }

            var rows = new SparseRow[m];
            var origNorm = new double[m];
            var norm = new double[m];
            var rowsWith = new List<int>[n];
            var work = new double[n];
            var held = new bool[n];

            for (int k = 0; k < n; k++)
            {
                rowsWith[k] = new List<int>();
            }

            for (int p = 0; p < m; p++)
            {
                int count = 0;
                var columns = new int[j[p].Columns.Length];

                for (int i = 0; i < j[p].Columns.Length; i++)
                {
                    int k = j[p].Columns[i];
                    double value = j[p].Values[i] * invSqrtW[k];

                    if (value != 0.0)
                    {
                        columns[count++] = k;
                        work[k] = value;
                    }
                }

                Array.Sort(columns, 0, count);
                var row = new SparseRow { Columns = new int[count], Values = new double[count] };

                for (int i = 0; i < count; i++)
                {
                    int k = columns[i];
                    row.Columns[i] = k;
                    row.Values[i] = work[k];
                    work[k] = 0.0;
                    rowsWith[k].Add(p);
                }

                rows[p] = row;
                origNorm[p] = norm[p] = Norm(row.Values);
            }

            var used = new bool[m];
            var taken = new List<SparseRow>();
            var factors = new List<(int Rank, double Dot)>[m];
            var y = new List<double>();
            var seen = new int[m];
            var near = new List<int>();
            var union = new int[n];
            var unionValues = new double[n];
            long passed = 0;

            // The rows that can still be taken, the longest first and of equal ones the first: as SolveWeightedStep looks
            // for them, without going through all of them at every step.
            var longest = new SortedSet<(double Norm, int Row)>(
                Comparer<(double Norm, int Row)>.Create(
                    (a, b) => a.Norm != b.Norm ? b.Norm.CompareTo(a.Norm) : a.Row.CompareTo(b.Row)
                )
            );

            bool Takes(int p) => origNorm[p] > 1E-300 && norm[p] > 0.0 && norm[p] > 1E-13 * origNorm[p];

            for (int p = 0; p < m; p++)
            {
                factors[p] = new List<(int, double)>();

                if (Takes(p))
                {
                    longest.Add((norm[p], p));
                }
            }

            CadProgressMeter stop = CadProgressMeter.Current;

            for (int step = 0; step < m; step++)
            {
                stop?.ThrowIfCancelled();

                if (longest.Count == 0)
                {
                    break;
                }

                (double bestNorm, int best) = longest.Min;
                longest.Remove((bestNorm, best));
                used[best] = true;
                int rank = taken.Count;
                int[] at = rows[best].Columns;
                var q = new double[at.Length];

                for (int i = 0; i < at.Length; i++)
                {
                    q[i] = rows[best].Values[i] / bestNorm;
                }

                taken.Add(new SparseRow { Columns = at, Values = q });
                double rhs = r[best];

                foreach ((int previous, double dot) in factors[best])
                {
                    rhs -= dot * y[previous];
                }

                y.Add(rhs / bestNorm);

                // Only the rows written in one of the unknowns of q are turned from it: the others have nothing along it.
                near.Clear();

                foreach (int k in at)
                {
                    foreach (int p in rowsWith[k])
                    {
                        if (!used[p] && seen[p] != step + 1)
                        {
                            seen[p] = step + 1;
                            near.Add(p);
                        }
                    }
                }

                foreach (int p in near)
                {
                    SparseRow row = rows[p];
                    passed += row.Columns.Length + at.Length;

                    for (int i = 0; i < row.Columns.Length; i++)
                    {
                        work[row.Columns[i]] = row.Values[i];
                        held[row.Columns[i]] = true;
                    }

                    double totalDot = 0.0;

                    for (int pass = 0; pass < 2; pass++)
                    {
                        double dot = 0.0;

                        for (int i = 0; i < at.Length; i++)
                        {
                            dot += work[at[i]] * q[i];
                        }

                        totalDot += dot;

                        for (int i = 0; i < at.Length; i++)
                        {
                            work[at[i]] -= dot * q[i];
                        }
                    }

                    if (totalDot != 0.0)
                    {
                        // The unknowns of the row and of q together.
                        int count = 0;
                        int a = 0;
                        int b = 0;

                        while (a < row.Columns.Length || b < at.Length)
                        {
                            int ca = a < row.Columns.Length ? row.Columns[a] : int.MaxValue;
                            int cb = b < at.Length ? at[b] : int.MaxValue;
                            int column = Math.Min(ca, cb);

                            if (!held[column])
                            {
                                rowsWith[column].Add(p);
                            }

                            a += ca == column ? 1 : 0;
                            b += cb == column ? 1 : 0;
                            union[count] = column;
                            unionValues[count] = work[column];
                            count++;
                        }

                        var left = new SparseRow { Columns = new int[count], Values = new double[count] };
                        Array.Copy(union, left.Columns, count);
                        Array.Copy(unionValues, left.Values, count);
                        rows[p] = left;

                        if (Takes(p))
                        {
                            longest.Remove((norm[p], p));
                        }

                        norm[p] = Norm(left.Values);

                        if (Takes(p))
                        {
                            longest.Add((norm[p], p));
                        }

                        factors[p].Add((rank, totalDot));
                    }

                    foreach (int k in row.Columns)
                    {
                        work[k] = 0.0;
                        held[k] = false;
                    }

                    foreach (int k in at)
                    {
                        work[k] = 0.0;
                    }
                }

                if (passed > budget)
                {
                    filled = true;
                    return null;
                }
            }

            if (taken.Count == 0)
            {
                return null;
            }

            var dx = new double[n];

            for (int i = 0; i < taken.Count; i++)
            {
                double yi = y[i];
                SparseRow q = taken[i];

                for (int t = 0; t < q.Columns.Length; t++)
                {
                    dx[q.Columns[t]] += yi * q.Values[t];
                }
            }

            for (int k = 0; k < n; k++)
            {
                dx[k] *= invSqrtW[k];
            }

            return dx;
        }

        // The step of a figure too large for either way above, the least change worked out as it is: min ||W^(1/2) dx|| with
        // J dx = r, in two parts. First each equation is solved for one of its unknowns, the lightest it
        // is written in, which leaves every unknown a sum of the others that stay free; an equation that says nothing beside
        // those before it leaves nothing and is left out. Then the free unknowns are taken by least squares, a row a number.
        // The weights run from 1 to 1E30 (what an edit placed): rotating J W^(-1/2) itself lost the light numbers in the
        // rounding of the heavy ones, and on 100 figures of 55 to 115 lines it moved 13 of them 7 to 8 times too far.
        private static double[] SolveEliminationStep(JacobianRow[] j, double[] r, double[] w, List<int> vars, int n)
        {
            var weights = new double[n];

            for (int k = 0; k < n; k++)
            {
                weights[k] = w[vars[k]];
            }

            SparseRow[] sums = Eliminate(j, r, weights, out double[] constants);

            if (sums == null)
            {
                return null;
            }

            var at = new int[n];
            var free = new List<int>();

            for (int k = 0; k < n; k++)
            {
                if (sums[k] == null)
                {
                    at[k] = free.Count;
                    free.Add(k);
                }
            }

            double[] taken = LeastSquares(sums, constants, weights, at, free.Count);
            var solution = new double[n];

            for (int k = 0; k < n; k++)
            {
                if (sums[k] == null)
                {
                    solution[k] = taken[at[k]];
                    continue;
                }

                double value = constants[k];

                for (int i = 0; i < sums[k].Columns.Length; i++)
                {
                    value += sums[k].Values[i] * taken[at[sums[k].Columns[i]]];
                }

                solution[k] = value;
            }

            return solution;
        }

        // Solves J dx = r for one unknown an equation: dx[k] = constants[k] + sums[k] . dx over the free unknowns, sums[k] null
        // for a free one. Null where no equation is written in anything.
        private static SparseRow[] Eliminate(JacobianRow[] j, double[] r, double[] w, out double[] constants)
        {
            int n = w.Length;
            var sums = new SparseRow[n];
            var usedBy = new List<int>[n];
            var value = new double[n];
            var seen = new bool[n];
            var touched = new List<int>();
            constants = new double[n];
            bool any = false;

            void Put(int column, double number)
            {
                if (!seen[column])
                {
                    seen[column] = true;
                    touched.Add(column);
                }

                value[column] += number;
            }

            CadProgressMeter stop = CadProgressMeter.Current;

            for (int p = 0; p < j.Length; p++)
            {
                stop?.ThrowIfCancelled();
                double right = r[p];
                double size = 0.0;

                for (int i = 0; i < j[p].Columns.Length; i++)
                {
                    int column = j[p].Columns[i];
                    double number = j[p].Values[i];

                    if (sums[column] == null)
                    {
                        size = Math.Max(size, Math.Abs(number));
                        Put(column, number);
                        continue;
                    }

                    right -= number * constants[column];

                    for (int t = 0; t < sums[column].Columns.Length; t++)
                    {
                        double part = number * sums[column].Values[t];
                        size = Math.Max(size, Math.Abs(part));
                        Put(sums[column].Columns[t], part);
                    }
                }

                touched.Sort();
                double largest = 0.0;

                foreach (int column in touched)
                {
                    largest = Math.Max(largest, Math.Abs(value[column]));
                }

                // What is left of an equation that follows from those before it is the rounding of the derivatives.
                int pivot = -1;

                if (largest > 1E-9 * size)
                {
                    foreach (int column in touched)
                    {
                        double number = Math.Abs(value[column]);

                        if (
                            number >= 0.1 * largest
                            && (
                                pivot < 0
                                || w[column] < w[pivot]
                                || (w[column] == w[pivot] && number > Math.Abs(value[pivot]))
                            )
                        )
                        {
                            pivot = column;
                        }
                    }
                }

                if (pivot >= 0)
                {
                    var columns = new List<int>(touched.Count - 1);
                    var values = new List<double>(touched.Count - 1);

                    foreach (int column in touched)
                    {
                        if (column != pivot && Math.Abs(value[column]) > 1E-12 * size)
                        {
                            columns.Add(column);
                            values.Add(-value[column] / value[pivot]);
                        }
                    }

                    var sum = new SparseRow { Columns = columns.ToArray(), Values = values.ToArray() };
                    double constant = right / value[pivot];

                    // The sums already written in the pivot take its sum in its place.
                    if (usedBy[pivot] != null)
                    {
                        foreach (int user in usedBy[pivot])
                        {
                            Substitute(sums, constants, user, pivot, sum, constant, usedBy);
                        }

                        usedBy[pivot] = null;
                    }

                    sums[pivot] = sum;
                    constants[pivot] = constant;
                    any = true;

                    foreach (int column in sum.Columns)
                    {
                        (usedBy[column] ?? (usedBy[column] = new List<int>())).Add(pivot);
                    }
                }

                foreach (int column in touched)
                {
                    value[column] = 0.0;
                    seen[column] = false;
                }

                touched.Clear();
            }

            return any ? sums : null;
        }

        // Puts the sum of an unknown in the place of that unknown in the sum of another.
        private static void Substitute(
            SparseRow[] sums,
            double[] constants,
            int user,
            int gone,
            SparseRow by,
            double constant,
            List<int>[] usedBy
        )
        {
            SparseRow into = sums[user];
            int found = Array.BinarySearch(into.Columns, gone);

            if (found < 0)
            {
                return;
            }

            double times = into.Values[found];
            constants[user] += times * constant;
            var columns = new List<int>(into.Columns.Length + by.Columns.Length);
            var values = new List<double>(into.Columns.Length + by.Columns.Length);
            int i = 0;
            int k = 0;

            while (i < into.Columns.Length || k < by.Columns.Length)
            {
                if (i == found)
                {
                    i++;
                    continue;
                }

                int a = i < into.Columns.Length ? into.Columns[i] : int.MaxValue;
                int b = k < by.Columns.Length ? by.Columns[k] : int.MaxValue;

                if (a < b)
                {
                    columns.Add(a);
                    values.Add(into.Values[i++]);
                    continue;
                }

                double number = times * by.Values[k++];

                if (a == b)
                {
                    number += into.Values[i++];
                }
                else
                {
                    (usedBy[b] ?? (usedBy[b] = new List<int>())).Add(user);
                }

                if (Math.Abs(number) > 1E-13)
                {
                    columns.Add(b);
                    values.Add(number);
                }
            }

            sums[user] = new SparseRow { Columns = columns.ToArray(), Values = values.ToArray() };
        }

        // min sum w dx^2 over the free unknowns: a row for each number, its own weight for a free one and its sum for another,
        // turned one by one into a triangle by Givens rotations, the heaviest rows first. Every free unknown has a row of its
        // own, so the triangle has no empty place.
        private static double[] LeastSquares(SparseRow[] sums, double[] constants, double[] w, int[] at, int free)
        {
            var rows = new List<(SparseRow Row, double Right, double Size, int Number)>(w.Length);

            for (int k = 0; k < w.Length; k++)
            {
                double root = Math.Sqrt(w[k]);
                SparseRow sum = sums[k];

                if (sum == null)
                {
                    var own = new SparseRow { Columns = new[] { at[k] }, Values = new[] { root } };
                    rows.Add((own, 0.0, root, k));
                }
                else if (sum.Columns.Length > 0)
                {
                    var row = new SparseRow
                    {
                        Columns = new int[sum.Columns.Length],
                        Values = new double[sum.Columns.Length],
                    };
                    double size = 0.0;

                    for (int i = 0; i < sum.Columns.Length; i++)
                    {
                        row.Columns[i] = at[sum.Columns[i]];
                        row.Values[i] = root * sum.Values[i];
                        size = Math.Max(size, Math.Abs(row.Values[i]));
                    }

                    rows.Add((row, -root * constants[k], size, k));
                }
            }

            rows.Sort((a, b) => a.Size != b.Size ? b.Size.CompareTo(a.Size) : a.Number.CompareTo(b.Number));

            // The unknowns in an order in which those that share a row stand near one another, so that the triangle stays thin.
            var rowsOf = new List<int>[free];
            var columnsOf = new List<int>[rows.Count];

            for (int c = 0; c < free; c++)
            {
                rowsOf[c] = new List<int>();
            }

            for (int p = 0; p < rows.Count; p++)
            {
                columnsOf[p] = new List<int>(rows[p].Row.Columns);

                foreach (int c in rows[p].Row.Columns)
                {
                    rowsOf[c].Add(p);
                }
            }

            int[] order = Narrow(rowsOf, columnsOf);
            var place = new int[free];

            for (int i = 0; i < free; i++)
            {
                place[order[i]] = i;
            }

            var triangle = new SparseRow[free];
            var right = new double[free];

            CadProgressMeter stop = CadProgressMeter.Current;

            foreach ((SparseRow row, double first, double _, int _) in rows)
            {
                stop?.ThrowIfCancelled();
                for (int i = 0; i < row.Columns.Length; i++)
                {
                    row.Columns[i] = place[row.Columns[i]];
                }

                Array.Sort(row.Columns, row.Values);
                SparseRow lower = row;
                double left = first;

                while (lower.Columns.Length > 0)
                {
                    int column = lower.Columns[0];

                    if (triangle[column] == null)
                    {
                        if (lower.Values[0] != 0.0)
                        {
                            triangle[column] = lower;
                            right[column] = left;
                            break;
                        }

                        lower = Without(lower);
                        continue;
                    }

                    lower = Rotate(ref triangle[column], lower, ref right[column], ref left);
                }
            }

            var solved = new double[free];

            for (int c = free - 1; c >= 0; c--)
            {
                SparseRow row = triangle[c];
                double value = right[c];

                for (int i = 1; i < row.Columns.Length; i++)
                {
                    value -= row.Values[i] * solved[row.Columns[i]];
                }

                solved[c] = value / row.Values[0];
            }

            var result = new double[free];

            for (int c = 0; c < free; c++)
            {
                result[order[c]] = solved[c];
            }

            return result;
        }

        private static SparseRow Without(SparseRow row)
        {
            var columns = new int[row.Columns.Length - 1];
            var values = new double[columns.Length];
            Array.Copy(row.Columns, 1, columns, 0, columns.Length);
            Array.Copy(row.Values, 1, values, 0, values.Length);
            return new SparseRow { Columns = columns, Values = values };
        }

        // Turns the lower row's first number into the upper row, whose first column is the same, and gives what is left of it.
        private static SparseRow Rotate(
            ref SparseRow upper,
            SparseRow lower,
            ref double upperRight,
            ref double lowerRight
        )
        {
            SparseRow a = upper;
            double x = a.Values[0];
            double y = lower.Values[0];
            double large = Math.Max(Math.Abs(x), Math.Abs(y));
            double h = large * Math.Sqrt(x / large * (x / large) + y / large * (y / large));
            double c = x / h;
            double s = y / h;
            int most = a.Columns.Length + lower.Columns.Length;
            var columnsA = new List<int>(most);
            var valuesA = new List<double>(most);
            var columnsB = new List<int>(most);
            var valuesB = new List<double>(most);
            int i = 0;
            int k = 0;

            while (i < a.Columns.Length || k < lower.Columns.Length)
            {
                int column =
                    k >= lower.Columns.Length || (i < a.Columns.Length && a.Columns[i] <= lower.Columns[k])
                        ? a.Columns[i]
                        : lower.Columns[k];
                double va = i < a.Columns.Length && a.Columns[i] == column ? a.Values[i++] : 0.0;
                double vb = k < lower.Columns.Length && lower.Columns[k] == column ? lower.Values[k++] : 0.0;
                columnsA.Add(column);
                valuesA.Add(c * va + s * vb);
                double down = c * vb - s * va;

                if (down != 0.0 && column != a.Columns[0])
                {
                    columnsB.Add(column);
                    valuesB.Add(down);
                }
            }

            upper = new SparseRow { Columns = columnsA.ToArray(), Values = valuesA.ToArray() };
            double turned = c * upperRight + s * lowerRight;
            lowerRight = c * lowerRight - s * upperRight;
            upperRight = turned;
            return new SparseRow { Columns = columnsB.ToArray(), Values = valuesB.ToArray() };
        }

        // Items in an order in which those that share something stand near one another (reverse Cuthill-McKee): sharedBy[k]
        // are the items that hold k, holds[p] what item p holds.
        private static int[] Narrow(List<int>[] holds, List<int>[] sharedBy)
        {
            int m = holds.Length;
            var degree = new int[m];

            for (int p = 0; p < m; p++)
            {
                foreach (int k in holds[p])
                {
                    degree[p] += sharedBy[k].Count;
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
            var taken = new bool[sharedBy.Length];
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

                    foreach (int k in holds[order[at]])
                    {
                        if (taken[k])
                        {
                            continue;
                        }

                        taken[k] = true;

                        foreach (int p in sharedBy[k])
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
