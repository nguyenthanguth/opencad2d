using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The dimensional constraints of AutoCAD 2021's Parametric tab, asked as it asks them: DCLINEAR, DCHORIZONTAL,
    /// DCVERTICAL, DCALIGNED, DCANGULAR, DCRADIUS and DCDIAMETER, DIMCONSTRAINT which asks which, DCCONVERT (an associative
    /// dimension made a constraint), DCFORM and DCDISPLAY; and -PARAMETERS with its New, Edit, Rename, Delete and ? options,
    /// PARAMETERS and PARAMETERSCLOSE for the palette. A dimensional constraint is a parameter with a name (d1, rad1, dia1,
    /// ang1), a value and the DIMENSION that shows <c>name=value</c>; a value typed moves the objects to it.
    /// </summary>
    internal static partial class CadCommands
    {
        private static void AddDimensionalConstraintsTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("DCLINEAR", c => DcLinear(c, 'L')));
            registry.Add(new CadCommand("DCHORIZONTAL", c => DcLinear(c, 'H')));
            registry.Add(new CadCommand("DCVERTICAL", c => DcLinear(c, 'V')));
            registry.Add(new CadCommand("DCALIGNED", c => DcLinear(c, 'A')));
            registry.Add(new CadCommand("DCANGULAR", DcAngular));
            registry.Add(new CadCommand("DCRADIUS", c => DcRound(c, false)));
            registry.Add(new CadCommand("DCDIAMETER", c => DcRound(c, true)));
            registry.Add(new CadCommand("DIMCONSTRAINT", DimConstraintCommand));
            registry.Add(new CadCommand("DCCONVERT", DcConvert));
            registry.Add(new CadCommand("DCFORM", DcForm));
            registry.Add(new CadCommand("DCDISPLAY", DcDisplay, true));
            registry.Add(new CadCommand("-PARAMETERS", ParametersTyped));
            registry.Add(new CadCommand("PARAMETERS", ParametersPalette));
            registry.Add(new CadCommand("PARAMETERSCLOSE", ParametersClose));
        }

        private static string FormName(CadConstraintSettings settings) =>
            settings.Form == 0 ? "Dynamic" : "Annotational";

        #region Making a dimensional constraint

        /// <summary>The number the work holds a measurement as: a text with up to ten places, which AutoCAD writes into an expression.</summary>
        private static string PlainNumber(double value) =>
            Math.Round(value, 10).ToString("0.##########", CultureInfo.InvariantCulture);

        /// <summary>The value a constraint of a kind measures where the objects stand: a distance, an angle in degrees, a radius or a diameter.</summary>
        internal static double Measured(CadConstraints.Work work, CadDimKind kind, List<CadRef> refs, out int direction)
        {
            direction = 1;

            switch (kind)
            {
                case CadDimKind.Horizontal:
                case CadDimKind.Vertical:
                {
                    GeoPoint2 p = AtOf(work, refs[0]);
                    GeoPoint2 q = AtOf(work, refs[1]);
                    double d = kind == CadDimKind.Horizontal ? q.X - p.X : q.Y - p.Y;
                    direction = d >= 0.0 ? 1 : -1;
                    return Math.Abs(d);
                }

                case CadDimKind.Aligned:
                {
                    if (refs[0].IsPoint && refs[1].IsPoint)
                    {
                        return (AtOf(work, refs[1]) - AtOf(work, refs[0])).Length;
                    }

                    if (refs[0].IsPoint && !refs[1].IsPoint)
                    {
                        GeoPoint2 pt = AtOf(work, refs[0]);
                        GeoPoint2 a = AtOf(work, refs[1].Of(CadPart.Start));
                        GeoPoint2 b = AtOf(work, refs[1].Of(CadPart.End));
                        GeoVector2 ab = b - a;
                        double len = ab.Length;

                        if (len <= 1E-12)
                        {
                            return (pt - a).Length;
                        }

                        double signed = (ab.X * (pt.Y - a.Y) - ab.Y * (pt.X - a.X)) / len;
                        direction = signed >= 0.0 ? 1 : -1;
                        return Math.Abs(signed);
                    }

                    if (!refs[0].IsPoint && !refs[1].IsPoint)
                    {
                        GeoPoint2 a0 = AtOf(work, refs[0].Of(CadPart.Start));
                        GeoPoint2 a1 = AtOf(work, refs[0].Of(CadPart.End));
                        GeoPoint2 bMid = AtOf(work, refs[1].Of(CadPart.Mid));
                        GeoVector2 ab = a1 - a0;
                        double len = ab.Length;

                        if (len <= 1E-12)
                        {
                            return 0.0;
                        }

                        double signed = (ab.X * (bMid.Y - a0.Y) - ab.Y * (bMid.X - a0.X)) / len;
                        direction = signed >= 0.0 ? 1 : -1;
                        return Math.Abs(signed);
                    }

                    return 0.0;
                }

                case CadDimKind.Angular:
                {
                    double a;
                    double b;

                    if (refs.Count == 3)
                    {
                        GeoPoint2 vtx = AtOf(work, refs[0]);
                        GeoPoint2 p1 = AtOf(work, refs[1]);
                        GeoPoint2 p2 = AtOf(work, refs[2]);
                        a = Math.Atan2(p1.Y - vtx.Y, p1.X - vtx.X);
                        b = Math.Atan2(p2.Y - vtx.Y, p2.X - vtx.X);
                    }
                    else
                    {
                        a = Direction(work, refs[0]);
                        b = Direction(work, refs[1]);
                    }

                    double turn = (b - a) % (2.0 * Math.PI);

                    if (turn < 0.0)
                    {
                        turn += 2.0 * Math.PI;
                    }

                    return turn * 180.0 / Math.PI;
                }

                case CadDimKind.Radius:
                    return work.Shapes[refs[0].Handle].RoundOf(refs[0]).Values[2];
                default:
                    return 2.0 * work.Shapes[refs[0].Handle].RoundOf(refs[0]).Values[2];
            }
        }

        /// <summary>The words an answer to the name prompt is read as: "name=expression", "name=" with a default expression, or an expression alone.</summary>
        private static bool ReadNameAnswer(
            string typed,
            string name,
            string defaultExpression,
            out string newName,
            out string expression
        )
        {
            newName = name;
            expression = defaultExpression;

            if (string.IsNullOrWhiteSpace(typed))
            {
                return true;
            }

            int equals = typed.IndexOf('=');

            if (equals >= 0)
            {
                string left = typed.Substring(0, equals).Trim();

                if (left.Length > 0)
                {
                    newName = left;
                }

                string right = typed.Substring(equals + 1).Trim();

                if (right.Length > 0)
                {
                    expression = right;
                }

                return true;
            }

            expression = typed.Trim();
            return true;
        }

        /// <summary>
        /// Makes a dimensional constraint from objects: the parameter named and valued, the constraint solved with the others (the
        /// objects moved where the value typed is not the one they measure), the DIMENSION that shows it drawn through
        /// <paramref name="location"/>, one undo step. False, with the reason written, where it cannot be.
        /// </summary>
        private static bool ApplyDimensional(
            CadCommandContext c,
            CadConstraints.Work work,
            CadDimKind kind,
            List<CadRef> refs,
            GeoPoint2 location,
            string typedName,
            string typedExpression,
            int sector = 1
        )
        {
            CadConstraintSettings settings = c.Session.Constraints;
            string name = typedName ?? work.Set.NextName(CadDimConstraint.PrefixOf(kind));

            if (!CadConstraintExpression.IsName(name))
            {
                c.Write(CadTexts.Format("cmd.dimensional-constraints.is-not-a-name-a-parameter", name));
                return false;
            }

            if (work.Set.Parameter(name) != null)
            {
                c.Write(CadTexts.Format("cmd.dimensional-constraints.there-is-a-parameter-already", name));
                return false;
            }

            double measured = Measured(work, kind, refs, out int direction);

            if (sector != 1)
            {
                measured = CadDimConstraint.InSector(measured, sector);
                direction = sector;
            }

            string anchor = refs[0].Handle;
            CadSolveResult before = CadConstraints.Solve(work, null, anchor);
            // AutoCAD 2021 writes this for one asked again on the same points, but not for a horizontal or vertical one with its
            // points in the same order: that one is left to the refusal of what over-constrains, below.
            bool repeated = work.Set.Dimensional.Any(d =>
                d.Kind == kind
                && SameRefs(d.Refs, refs)
                && !((kind == CadDimKind.Horizontal || kind == CadDimKind.Vertical) && d.Refs.SequenceEqual(refs))
            );

            if (!before.Succeeded)
            {
                c.Write(before.Message ?? CadConstraints.CannotSatisfy);
                return false;
            }

            if (repeated)
            {
                c.Write(AlreadyExists);
                return false;
            }

            var constraint = new CadDimConstraint(kind, refs, name)
            {
                Direction = direction,
                Dynamic = settings.Form == 0,
                NameFormat = settings.NameFormat,
            };
            var parameter = new CadParameter(name, PlainNumber(measured), measured, false);
            work.Set.Parameters.Add(parameter);
            work.Set.Dimensional.Add(constraint);

            if (!string.IsNullOrWhiteSpace(typedExpression))
            {
                parameter.Expression = typedExpression;
            }

            if (!CadConstraints.Evaluate(work.Set, out string error))
            {
                Undo(work, constraint, parameter);
                c.Write(error);
                return false;
            }

            CadSolveResult result = CadConstraints.Solve(work, null, anchor);

            if (!result.Succeeded)
            {
                Undo(work, constraint, parameter);
                c.Write(result.Message ?? CadConstraints.CannotSatisfy);
                return false;
            }

            if (result.Equations - result.Rank > before.Equations - before.Rank)
            {
                Undo(work, constraint, parameter);
                c.Write(CadTexts.Get("cmd.dimensional-constraints.the-dimension-would-over-constrain-the"));
                return false;
            }

            DxfDimStyleTableRecord style = DimStyle(c, null);

            if (style == null)
            {
                Undo(work, constraint, parameter);
                c.Write(CadTexts.Get("cmd.dimensional-constraints.invalid-the-dimension-measures-nothing"));
                return false;
            }

            List<CadEditRecord> planned = CadConstraints.Moves(work, result);

            if (planned.Count == 0)
            {
                planned.Add(
                    new CadEditRecord(CadEditRecordKind.PropertyChanged, refs[0].Handle, CadConstraints.OwnProperty)
                );
            }

            // Commit the geometry move and the constraint dimension in one atomic step so any failure rolls back
            // inside the step without leaving an undone move on the redo stack; then write the new handle once indexed.
            string handle = null;
            CadEditResult applied = c.Apply(planned, s =>
            {
                // The network is written once, below, with the new dimension's handle: twice took 12 ms more at 200.
                CadConstraints.Commit(work, result, write: false);
                handle = AddConstraintDimension(s, c, work, constraint, parameter.Value, location, style);
            });

            if (!applied.Succeeded || handle == null)
            {
                Undo(work, constraint, parameter);
                c.Write(
                    applied.Succeeded
                        ? CadTexts.Get("cmd.dimensional-constraints.invalid-the-dimension-measures-nothing")
                        : applied.Message
                );
                return false;
            }

            constraint.DimensionHandle = handle;
            c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, CadConstraints.OwnProperty) },
                s => CadConstraints.Write(work)
            );
            return true;
        }

        private static void Undo(CadConstraints.Work work, CadDimConstraint constraint, CadParameter parameter)
        {
            work.Set.Dimensional.Remove(constraint);
            work.Set.Parameters.Remove(parameter);
        }

        /// <summary>The prompt for the name and the value of a new dimensional constraint, which Enter takes as it stands.</summary>
        private static CadPrompt NamePrompt(CadConstraints.Work work, CadDimKind kind, double measured) =>
            CadPrompt
                .ForString(
                    CadTexts.Get("cmd.dimensional-constraints.enter-value-or-name-and-value"),
                    work.Set.NextName(CadDimConstraint.PrefixOf(kind)) + "=" + PlainNumber(measured)
                )
                .AllowingSpaces();

        /// <summary>Formats a measured value for the <c>Dimension text = ...</c> line using LUPREC or AUPREC.</summary>
        private static string FormatMeasuredText(CadCommandContext c, CadDimKind kind, double measured) =>
            kind == CadDimKind.Angular
                ? measured.ToString(
                    "F" + Math.Max(0, c.Database.Auprec).ToString(CultureInfo.InvariantCulture),
                    CultureInfo.InvariantCulture
                )
                : measured.ToString(
                    "F" + Math.Max(0, c.Database.Luprec).ToString(CultureInfo.InvariantCulture),
                    CultureInfo.InvariantCulture
                );

        #endregion

        #region Commands

        private static IEnumerable<CadPrompt> DcLinear(CadCommandContext c, char mode)
        {
            CadConstraints.Work work = ConstraintWork(c);

            if (work == null)
            {
                yield break;
            }

            CadRef first = null;
            CadRef second = null;
            CadPrompt ask = Asking(
                work,
                CadPrompt.ForEntity(
                    CadTexts.Get("cmd.dimensional-constraints.specify-first-constraint-point"),
                    mode == 'A' ? new[] { "Object", "Point & line", "2Lines" } : new[] { "Object" },
                    "Object"
                )
            );

            yield return ask;

            if (c.Input.Is("Point & line"))
            {
                CadRef pt = null;
                CadRef line = null;
                yield return Asking(
                    work,
                    CadPrompt.ForEntity(
                        CadTexts.Get("cmd.dimensional-constraints.specify-constraint-point"),
                        new[] { "Line" },
                        "Line"
                    )
                );

                if (c.Input.IsNone || c.Input.Is("Line"))
                {
                    while (line == null)
                    {
                        yield return Asking(
                            work,
                            CadPrompt.ForEntity(CadTexts.Get("cmd.dimensional-constraints.select-line"))
                        );

                        if (c.Input.Kind != CadInputKind.Selection)
                        {
                            yield break;
                        }

                        if (PickedRef(c, work, false, out CadRef picked))
                        {
                            if (IsLine(work, picked))
                            {
                                line = picked;
                            }
                            else
                            {
                                c.Write(
                                    CadTexts.Get("cmd.dimensional-constraints.invalid-selection-for-aligned-select-a")
                                );
                            }
                        }
                    }

                    while (pt == null)
                    {
                        yield return Asking(
                            work,
                            CadPrompt.ForEntity(CadTexts.Get("cmd.dimensional-constraints.specify-constraint-point"))
                        );

                        if (c.Input.Kind != CadInputKind.Selection)
                        {
                            yield break;
                        }

                        PickedRef(c, work, true, out pt);
                    }
                }
                else if (c.Input.Kind == CadInputKind.Selection && PickedRef(c, work, true, out pt))
                {
                    while (line == null)
                    {
                        yield return Asking(
                            work,
                            CadPrompt.ForEntity(CadTexts.Get("cmd.dimensional-constraints.select-line"))
                        );

                        if (c.Input.Kind != CadInputKind.Selection)
                        {
                            yield break;
                        }

                        if (PickedRef(c, work, false, out CadRef picked))
                        {
                            if (IsLine(work, picked))
                            {
                                line = picked;
                            }
                            else
                            {
                                c.Write(
                                    CadTexts.Get("cmd.dimensional-constraints.invalid-selection-for-aligned-select-a")
                                );
                            }
                        }
                    }
                }
                else
                {
                    yield break;
                }

                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.dimensional-constraints.specify-dimension-line-location")
                );

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 atPl = c.Input.Point;

                foreach (
                    CadPrompt prompt in FinishDimensional(
                        c,
                        work,
                        CadDimKind.Aligned,
                        new List<CadRef> { pt, line },
                        atPl
                    )
                )
                {
                    yield return prompt;
                }

                yield break;
            }

            if (c.Input.Is("2Lines"))
            {
                CadRef line1 = null;

                while (line1 == null)
                {
                    yield return Asking(work, CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-first-line")));

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    if (PickedRef(c, work, false, out CadRef picked))
                    {
                        if (IsLine(work, picked))
                        {
                            line1 = picked;
                        }
                        else
                        {
                            c.Write(CadTexts.Get("cmd.dimensional-constraints.invalid-selection-for-aligned-select-a"));
                        }
                    }
                }

                CadRef line2 = null;

                while (line2 == null)
                {
                    yield return Asking(
                        work,
                        CadPrompt.ForEntity(
                            CadTexts.Get("cmd.dimensional-constraints.select-second-line-to-make-parallel")
                        )
                    );

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    if (PickedRef(c, work, false, out CadRef picked))
                    {
                        if (IsLine(work, picked) && !picked.SameObject(line1))
                        {
                            line2 = picked;
                        }
                        else
                        {
                            c.Write(
                                CadTexts.Get("cmd.dimensional-constraints.invalid-selection-for-aligned-select-another")
                            );
                        }
                    }
                }

                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.dimensional-constraints.specify-dimension-line-location")
                );

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 at2 = c.Input.Point;

                foreach (
                    CadPrompt prompt in FinishDimensional(
                        c,
                        work,
                        CadDimKind.Aligned,
                        new List<CadRef> { line1, line2 },
                        at2
                    )
                )
                {
                    yield return prompt;
                }

                yield break;
            }

            if (c.Input.IsNone || c.Input.Is("Object"))
            {
                CadRef line = null;

                while (line == null)
                {
                    yield return Asking(work, CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-object")));

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    if (PickedRef(c, work, false, out CadRef picked, arcs: true))
                    {
                        // AutoCAD 2021 measures an arc between its ends, a polyline's segment or an ARC.
                        if (
                            IsLine(work, picked)
                            || IsArcSegment(work, picked)
                            || work.Shapes[picked.Handle].Kind == CadShapeKind.Arc
                        )
                        {
                            line = picked;
                        }
                        else
                        {
                            c.Write(CadTexts.Get("cmd.dimensional-constraints.invalid-selection-for-linear-select-a"));
                        }
                    }
                }

                first = line.Of(CadPart.Start);
                second = line.Of(CadPart.End);
            }
            else if (c.Input.Kind == CadInputKind.Selection && PickedRef(c, work, true, out first, arcs: true))
            {
                while (second == null)
                {
                    yield return Asking(
                        work,
                        CadPrompt.ForEntity(CadTexts.Get("cmd.dimensional-constraints.specify-second-constraint-point"))
                    );

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    if (PickedRef(c, work, true, out CadRef picked, arcs: true))
                    {
                        if (picked.Equals(first))
                        {
                            c.Write(
                                CadTexts.Get("cmd.dimensional-constraints.invalid-selection-select-a-second-point")
                            );
                            continue;
                        }

                        second = picked;
                    }
                }
            }
            else
            {
                yield break;
            }

            NameVertices(work, ref first, ref second);
            GeoPoint2 p = AtOf(work, first);
            GeoPoint2 q = AtOf(work, second);

            if ((q - p).Length <= 1E-9)
            {
                c.Write(CadTexts.Get("cmd.dimensional-constraints.invalid-the-dimension-measures-nothing"));
                yield break;
            }

            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.dimensional-constraints.specify-dimension-line-location")
            );

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 at = c.Input.Point;
            CadDimKind kind =
                mode == 'A' ? CadDimKind.Aligned
                : mode == 'H' ? CadDimKind.Horizontal
                : mode == 'V' ? CadDimKind.Vertical
                : LinearKind(p, q, at);

            foreach (CadPrompt p2 in FinishDimensional(c, work, kind, new List<CadRef> { first, second }, at))
            {
                yield return p2;
            }
        }

        // A vertex of a polyline ends one segment and starts the next, and which of the two a constraint names decides what
        // goes with the point. AutoCAD 2021 names a vertex on the segment that ends there where that one is constrained
        // already, else on the one that starts there; the vertex a closed polyline starts at is named on segment 0, also
        // where the closing segment was picked. The two ends of one segment are named on it, but for that first rule.
        private static void NameVertices(CadConstraints.Work work, ref CadRef first, ref CadRef second)
        {
            if (!OnOneSegment(work, ref first, ref second))
            {
                first = NameVertex(work, first);
                second = NameVertex(work, second);
                return;
            }
            else
            {
                first = OffTheClosingEnd(work, first);
                second = OffTheClosingEnd(work, second);
            }

            first = OnTheSegmentConstrained(work, first);
            second = OnTheSegmentConstrained(work, second);
        }

        // The name of one vertex picked by itself, as GCFIX and GCCOINCIDENT name it too.
        private static CadRef NameVertex(CadConstraints.Work work, CadRef r) =>
            OnTheSegmentConstrained(work, OnSegmentStartingThere(work, r));

        private static bool OnOneSegment(CadConstraints.Work work, ref CadRef first, ref CadRef second)
        {
            if (
                first.Segment < 0
                || second.Segment < 0
                || !string.Equals(first.Handle, second.Handle, StringComparison.OrdinalIgnoreCase)
            )
            {
                return false;
            }

            GeoPoint2 p = AtOf(work, first);
            GeoPoint2 q = AtOf(work, second);
            CadShape shape = work.Shapes[first.Handle];

            for (int i = 0; i < shape.Segments; i++)
            {
                var start = new CadRef(first.Handle, i, CadPart.Start);
                var end = new CadRef(first.Handle, i, CadPart.End);
                GeoPoint2 a = AtOf(work, start);
                GeoPoint2 b = AtOf(work, end);
                bool along = (p - a).Length <= 1E-9 && (q - b).Length <= 1E-9;

                if (along || (p - b).Length <= 1E-9 && (q - a).Length <= 1E-9)
                {
                    first = along ? start : end;
                    second = along ? end : start;
                    return true;
                }
            }

            return false;
        }

        // Whether a reference names an end of a segment of a polyline.
        private static bool IsVertex(CadConstraints.Work work, CadRef r) =>
            r.Segment >= 0
            && (r.Part == CadPart.Start || r.Part == CadPart.End)
            && work.Shapes[r.Handle].Kind == CadShapeKind.Polyline;

        // The end of the closing segment of a closed polyline is the start of segment 0.
        private static CadRef OffTheClosingEnd(CadConstraints.Work work, CadRef r) =>
            IsVertex(work, r)
            && r.Part == CadPart.End
            && work.Shapes[r.Handle] is CadShape shape
            && shape.Segments == shape.Vertices
            && r.Segment == shape.Segments - 1
                ? new CadRef(r.Handle, 0, CadPart.Start)
                : r;

        private static CadRef OnSegmentStartingThere(CadConstraints.Work work, CadRef r)
        {
            r = OffTheClosingEnd(work, r);
            return IsVertex(work, r) && r.Part == CadPart.End && r.Segment + 1 < work.Shapes[r.Handle].Segments
                ? new CadRef(r.Handle, r.Segment + 1, CadPart.Start)
                : r;
        }

        private static CadRef OnTheSegmentConstrained(CadConstraints.Work work, CadRef r)
        {
            if (!IsVertex(work, r) || r.Part != CadPart.Start || r.Segment == 0)
            {
                return r;
            }

            bool Constrained(int segment) =>
                work
                    .Set.Geometric.SelectMany(g => g.Refs)
                    .Concat(work.Set.Dimensional.SelectMany(d => d.Refs))
                    .Any(o =>
                        o.Segment == segment && string.Equals(o.Handle, r.Handle, StringComparison.OrdinalIgnoreCase)
                    );

            return Constrained(r.Segment - 1) ? new CadRef(r.Handle, r.Segment - 1, CadPart.End) : r;
        }

        /// <summary>
        /// Horizontal or vertical from where the location lies, reusing <see cref="LinearAngle"/> as AutoCAD 2021's DCLINEAR
        /// chooses it.
        /// </summary>
        private static CadDimKind LinearKind(GeoPoint2 p, GeoPoint2 q, GeoPoint2 at) =>
            LinearAngle(p, q, at) == 0.0 ? CadDimKind.Horizontal : CadDimKind.Vertical;

        private static IEnumerable<CadPrompt> DcAngular(CadCommandContext c)
        {
            CadConstraints.Work work = ConstraintWork(c);

            if (work == null)
            {
                yield break;
            }

            yield return Asking(
                work,
                CadPrompt.ForEntity(
                    CadTexts.Get("cmd.dimensional-constraints.select-first-line-or-arc"),
                    new[] { "3Point" },
                    "3Point"
                )
            );

            if (c.Input.IsNone || c.Input.Is("3Point"))
            {
                CadRef vertex = null;

                while (vertex == null)
                {
                    yield return Asking(work, CadPrompt.ForEntity(CadTexts.Get("cmd.common.specify-angle-vertex")));

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    PickedRef(c, work, true, out vertex, arcs: true);
                }

                CadRef p1 = null;

                while (p1 == null)
                {
                    yield return Asking(
                        work,
                        CadPrompt.ForEntity(
                            CadTexts.Get("cmd.dimensional-constraints.specify-first-angle-constraint-point")
                        )
                    );

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    if (PickedRef(c, work, true, out CadRef picked, arcs: true))
                    {
                        if (picked.Equals(vertex))
                        {
                            c.Write(
                                CadTexts.Get("cmd.dimensional-constraints.invalid-selection-select-a-different-point")
                            );
                            continue;
                        }

                        p1 = picked;
                    }
                }

                CadRef p2 = null;

                while (p2 == null)
                {
                    yield return Asking(
                        work,
                        CadPrompt.ForEntity(
                            CadTexts.Get("cmd.dimensional-constraints.specify-second-angle-constraint-point")
                        )
                    );

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    if (PickedRef(c, work, true, out CadRef picked, arcs: true))
                    {
                        if (picked.Equals(vertex) || picked.Equals(p1))
                        {
                            c.Write(
                                CadTexts.Get("cmd.dimensional-constraints.invalid-selection-select-a-different-point")
                            );
                            continue;
                        }

                        p2 = picked;
                    }
                }

                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.dimensional-constraints.specify-dimension-line-location")
                );

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 at3 = c.Input.Point;
                // AutoCAD 2021 names the vertex between two segments of a polyline by the one that ends there.
                if (
                    vertex.Segment > 0
                    && vertex.Part == CadPart.Start
                    && vertex.Handle == p1.Handle
                    && vertex.Handle == p2.Handle
                )
                {
                    vertex = new CadRef(vertex.Handle, vertex.Segment - 1, CadPart.End);
                }

                var refs3 = new List<CadRef> { vertex, p1, p2 };
                int sector3 = ThreePointSector(work, refs3, at3);

                foreach (CadPrompt p in FinishDimensional(c, work, CadDimKind.Angular, refs3, at3, sector: sector3))
                {
                    yield return p;
                }

                yield break;
            }

            if (c.Input.Kind != CadInputKind.Selection)
            {
                yield break;
            }

            if (!PickedRef(c, work, false, out CadRef first, arcs: true))
            {
                yield break;
            }

            if (work.Shapes[first.Handle].Kind == CadShapeKind.Arc || IsArcSegment(work, first))
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.dimensional-constraints.specify-dimension-line-location")
                );

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 atArc = c.Input.Point;
                var refsArc = new List<CadRef>
                {
                    first.Of(CadPart.Center),
                    first.Of(CadPart.Start),
                    first.Of(CadPart.End),
                };

                // A segment of negative bulge runs clockwise from its start: AutoCAD 2021 lists its ends in the same order.
                int turn =
                    IsArcSegment(work, first)
                    && work.Shapes[first.Handle].Values[2 * work.Shapes[first.Handle].Vertices + first.Segment] < 0.0
                        ? -1
                        : 1;

                foreach (CadPrompt p in FinishDimensional(c, work, CadDimKind.Angular, refsArc, atArc, sector: turn))
                {
                    yield return p;
                }

                yield break;
            }

            if (!IsLine(work, first))
            {
                c.Write(CadTexts.Get("cmd.dimensional-constraints.invalid-selection-for-angular-select-a"));
                yield break;
            }

            CadRef second = null;

            while (second == null)
            {
                yield return Asking(work, CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-second-line")));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                if (PickedRef(c, work, false, out CadRef picked))
                {
                    if (!IsLine(work, picked) || picked.SameObject(first))
                    {
                        c.Write(
                            CadTexts.Get("cmd.dimensional-constraints.invalid-selection-for-angular-select-another")
                        );
                        continue;
                    }

                    second = picked;
                }
            }

            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.dimensional-constraints.specify-dimension-line-location")
            );

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 at = c.Input.Point;
            var refs = new List<CadRef> { first, second };
            int sector = AngularSectorFor(work, first, second, at, c.Session.Tolerance);

            foreach (CadPrompt p in FinishDimensional(c, work, CadDimKind.Angular, refs, at, sector: sector))
            {
                yield return p;
            }
        }

        // A block's angle parameter holds its ends in the order the angle runs.
        private static List<CadRef> ThreePointAngularRefsFor(
            CadConstraints.Work work,
            CadRef vertex,
            CadRef p1,
            CadRef p2,
            GeoPoint2 at
        ) =>
            ThreePointSector(work, new List<CadRef> { vertex, p1, p2 }, at) == 1
                ? new List<CadRef> { vertex, p1, p2 }
                : new List<CadRef> { vertex, p2, p1 };

        /// <summary>
        /// The sector (<see cref="CadDimConstraint.AngleBetween"/>) of an angle of three points at <paramref name="at"/>, the
        /// ends staying in the order they were picked, as AutoCAD 2021 keeps them: the second one turns when the value changes.
        /// </summary>
        private static int ThreePointSector(CadConstraints.Work work, List<CadRef> refs, GeoPoint2 at)
        {
            GeoPoint2 v = AtOf(work, refs[0]);
            GeoPoint2 a = AtOf(work, refs[1]);
            GeoPoint2 b = AtOf(work, refs[2]);
            double ang1 = Math.Atan2(a.Y - v.Y, a.X - v.X);
            double ang2 = Math.Atan2(b.Y - v.Y, b.X - v.X);
            double angAt = Math.Atan2(at.Y - v.Y, at.X - v.X);
            double sweep = (ang2 - ang1) % (2.0 * Math.PI);

            if (sweep < 0.0)
            {
                sweep += 2.0 * Math.PI;
            }

            double offset = (angAt - ang1) % (2.0 * Math.PI);

            if (offset < 0.0)
            {
                offset += 2.0 * Math.PI;
            }

            return offset <= sweep ? 1 : -1;
        }

        /// <summary>
        /// The sector (<see cref="CadDimConstraint.AngleBetween"/>) in which two lines, kept in the order picked, hold the
        /// angle shown at <paramref name="at"/>: 1 where the lines do not cross.
        /// </summary>
        private static int AngularSectorFor(
            CadConstraints.Work work,
            CadRef first,
            CadRef second,
            GeoPoint2 at,
            GeometryHelper.Tolerance tolerance
        )
        {
            var forward = new List<CadRef> { first, second };
            GeoPoint2 a0 = P2Of(work, first.Of(CadPart.Start));
            GeoPoint2 a1 = P2Of(work, first.Of(CadPart.End));
            GeoPoint2 b0 = P2Of(work, second.Of(CadPart.Start));
            GeoPoint2 b1 = P2Of(work, second.Of(CadPart.End));
            var line1 = new DxfLine(P3(a0), P3(a1));
            var line2 = new DxfLine(P3(b0), P3(b1));

            if (!Meet(line1, line2, tolerance, out GeoPoint2 vertex))
            {
                return 1;
            }

            var rays = new GeoVector2[2];
            AngularSector(
                line1,
                line2,
                vertex,
                new GeoPoint2[2],
                at,
                rays,
                new double[2],
                new double[2],
                out _,
                out double sweep
            );
            double between = Measured(work, CadDimKind.Angular, forward, out _);
            double value = sweep * 180.0 / Math.PI;

            // At a right angle two sectors hold the value: the one whose rays run as those the angle was picked between, one
            // line taken backwards where its ray runs against it. AutoCAD 2021 takes the second of two lines joined end to
            // start, (20, 20) to (20, 100) and on to (90, 100), to (69.5, 50.5) for 45 degrees.
            bool Runs(GeoPoint2 from, GeoPoint2 to)
            {
                GeoVector2 along = to - from;
                GeoVector2 ray =
                    Math.Abs(rays[0].X * along.Y - rays[0].Y * along.X)
                    <= Math.Abs(rays[1].X * along.Y - rays[1].Y * along.X)
                        ? rays[0]
                        : rays[1];
                return ray.X * along.X + ray.Y * along.Y >= 0.0;
            }

            int size = Runs(a0, a1) == Runs(b0, b1) ? 1 : 2;

            foreach (int sector in new[] { size, -size })
            {
                double off = Math.IEEERemainder(between - CadDimConstraint.AngleBetween(sector, value), 360.0);

                if (Math.Abs(off) * Math.PI / 180.0 <= tolerance.EqualAngleRad)
                {
                    return sector;
                }
            }

            return CadDimConstraint.AngleSector(between, value, tolerance);
        }

        private static IEnumerable<CadPrompt> DcRound(CadCommandContext c, bool diameter)
        {
            CadConstraints.Work work = ConstraintWork(c);

            if (work == null)
            {
                yield break;
            }

            CadRef round = null;

            while (round == null)
            {
                yield return Asking(work, CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-arc-or-circle")));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                if (PickedRef(c, work, false, out CadRef picked, arcs: true))
                {
                    if (IsRound(work, picked))
                    {
                        round = picked;
                    }
                    else
                    {
                        c.Write(CadTexts.Get("cmd.dimensional-constraints.invalid-selection-for-radial-select-a"));
                    }
                }
            }

            CadDimKind kind = diameter ? CadDimKind.Diameter : CadDimKind.Radius;
            var refs = new List<CadRef> { round };
            double measured = Measured(work, kind, refs, out _);
            c.Write(CadTexts.Format("cmd.common.dimension-text", FormatMeasuredText(c, kind, measured)));
            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.dimensional-constraints.specify-dimension-line-location")
            );

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 at = c.Input.Point;

            foreach (CadPrompt p in FinishDimensional(c, work, kind, refs, at, writeMeasured: false))
            {
                yield return p;
            }
        }

        /// <summary>
        /// Measures the pending dimensional constraint, optionally prints AutoCAD's <c>Dimension text = ...</c>,
        /// prompts for value/name/expression, and applies the constraint.
        /// </summary>
        private static IEnumerable<CadPrompt> FinishDimensional(
            CadCommandContext c,
            CadConstraints.Work work,
            CadDimKind kind,
            List<CadRef> refs,
            GeoPoint2 at,
            bool writeMeasured = true,
            int sector = 1
        )
        {
            double measured = Measured(work, kind, refs, out _);

            if (sector != 1)
            {
                measured = CadDimConstraint.InSector(measured, sector);
            }

            if (writeMeasured)
            {
                c.Write(CadTexts.Format("cmd.common.dimension-text", FormatMeasuredText(c, kind, measured)));
            }

            double shown = kind == CadDimKind.Angular ? Math.Round(measured, 10) : measured;
            yield return NamePrompt(work, kind, shown);
            string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text : null;
            string plain = PlainNumber(measured);
            ReadNameAnswer(
                typed,
                work.Set.NextName(CadDimConstraint.PrefixOf(kind)),
                plain,
                out string name,
                out string expression
            );
            ApplyDimensional(c, work, kind, refs, at, name, expression == plain ? null : expression, sector);
        }

        private static IEnumerable<CadPrompt> DimConstraintCommand(CadCommandContext c)
        {
            while (true)
            {
                c.Write(
                    CadTexts.Line(
                        "cmd.dimensional-constraints.current-settings-constraint-form",
                        FormName(c.Session.Constraints)
                    )
                );
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.dimensional-constraints.enter-a-dimensional-constraint-option"),
                    new[]
                    {
                        "Linear",
                        "Horizontal",
                        "Vertical",
                        "Aligned",
                        "ANgular",
                        "Radius",
                        "Diameter",
                        "Form",
                        "Convert",
                    },
                    "Aligned"
                );

                IEnumerable<CadPrompt> body;
                string chosen = c.Input.IsNone ? "Aligned" : c.Input.Text;

                if (chosen == "Form")
                {
                    foreach (CadPrompt prompt in AskConstraintForm(c))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                switch (chosen)
                {
                    case "Linear":
                        body = DcLinear(c, 'L');
                        break;
                    case "Horizontal":
                        body = DcLinear(c, 'H');
                        break;
                    case "Vertical":
                        body = DcLinear(c, 'V');
                        break;
                    case "ANgular":
                        body = DcAngular(c);
                        break;
                    case "Radius":
                        body = DcRound(c, false);
                        break;
                    case "Diameter":
                        body = DcRound(c, true);
                        break;
                    case "Convert":
                        body = DcConvert(c);
                        break;
                    default:
                        body = DcLinear(c, 'A');
                        break;
                }

                foreach (CadPrompt prompt in body)
                {
                    yield return prompt;
                }

                yield break;
            }
        }

        private static IEnumerable<CadPrompt> AskConstraintForm(CadCommandContext c)
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.dimensional-constraints.enter-constraint-form"),
                new[] { "Annotational", "Dynamic" },
                FormName(c.Session.Constraints)
            );

            if (c.Input.Is("Annotational"))
            {
                c.Session.Constraints.Form = 1;
            }
            else if (c.Input.Is("Dynamic"))
            {
                c.Session.Constraints.Form = 0;
            }
        }

        private static IEnumerable<CadPrompt> DcForm(CadCommandContext c)
        {
            foreach (CadPrompt prompt in AskConstraintForm(c))
            {
                yield return prompt;
            }

            foreach (CadPrompt prompt in DimConstraintCommand(c))
            {
                yield return prompt;
            }
        }

        private static IEnumerable<CadPrompt> DcDisplay(CadCommandContext c)
        {
            foreach (
                CadPrompt prompt in c.SelectFirst(
                    CadPrompt.ForSelection(CadTexts.Get("cmd.common.select-objects")).Hiding("Showall", "Hideall")
                )
            )
            {
                yield return prompt;
            }

            bool all = c.Input.Is("Showall") || c.Input.Is("Hideall");

            if (!all && (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0))
            {
                yield break;
            }

            IReadOnlyList<string> handles = all ? null : c.Input.Handles;
            bool show;

            if (all)
            {
                show = c.Input.Is("Showall");
            }
            else
            {
                yield return CadPrompt
                    .ForKeyword(CadTexts.Get("cmd.common.enter-an-option"), new[] { "Show", "Hide" }, "Show")
                    .WithDefaultTight()
                    .Hiding("Showall", "Hideall");

                if (c.Input.Is("Showall") || c.Input.Is("Hideall"))
                {
                    all = true;
                    handles = null;
                    show = c.Input.Is("Showall");
                }
                else
                {
                    show = !c.Input.Is("Hide");
                }
            }

            CadConstraints.Work current = ConstraintWork(c);

            if (current == null)
            {
                yield break;
            }

            var works = new List<CadConstraints.Work> { current };

            if (all && c.Document.BlockEditor == null && c.Document.RefEdit == null)
            {
                foreach (CadSpace space in c.Document.Spaces)
                {
                    if (space == c.Space)
                    {
                        continue;
                    }

                    CadConstraints.Work other = CadConstraints.Open(c.Document, space);

                    if (other.Set.Refusal == null)
                    {
                        works.Add(other);
                    }
                }
            }

            var planned = new List<CadEditRecord>();
            var targets = new List<DxfEntity>();

            foreach (CadConstraints.Work work in works)
            {
                foreach (CadDimConstraint dim in work.Set.Dimensional)
                {
                    if (
                        dim.DimensionHandle == null
                        || !dim.Dynamic
                        || (!all && !dim.Refs.Exists(r => handles.Contains(r.Handle, StringComparer.OrdinalIgnoreCase)))
                    )
                    {
                        continue;
                    }

                    if (work.Entity(dim.DimensionHandle) is DxfEntity dimension && dimension.Visible != show)
                    {
                        targets.Add(dimension);
                        planned.Add(
                            new CadEditRecord(
                                CadEditRecordKind.PropertyChanged,
                                dim.DimensionHandle,
                                "Visible",
                                show ? "No" : "Yes",
                                show ? "Yes" : "No"
                            )
                        );
                    }
                }
            }

            if (planned.Count > 0)
            {
                c.Apply(planned, s =>
                {
                    foreach (DxfEntity dimension in targets)
                    {
                        dimension.Visible = show;
                    }
                });
            }
        }

        #endregion

        #region DCCONVERT

        private static bool IsAssociativeDimension(DxfEntity entity) =>
            entity is DxfDimension dimension && dimension.DimAssoc != null;

        private static IEnumerable<CadPrompt> DcConvert(CadCommandContext c)
        {
            yield return CadPrompt
                .ForSelection(CadTexts.Get("cmd.dimensional-constraints.select-associative-dimensions-to-convert"))
                .Filtering(IsAssociativeDimension)
                .FilteringFound(found =>
                {
                    var kept = new List<string>(found.Count);

                    foreach (string handle in found)
                    {
                        if (IsAssociativeDimension(c.Document.FindEntity(handle)))
                        {
                            kept.Add(handle);
                        }
                    }

                    return kept;
                })
                .WhenFound(found =>
                {
                    int filtered = 0;

                    foreach (string handle in found)
                    {
                        if (!IsAssociativeDimension(c.Document.FindEntity(handle)))
                        {
                            filtered++;
                        }
                    }

                    if (filtered > 0)
                    {
                        c.Write(
                            filtered == 1
                                ? CadTexts.Get("cmd.dimensional-constraints.1-was-filtered-out")
                                : CadTexts.Format(
                                    "cmd.dimensional-constraints.were-filtered-out",
                                    filtered.ToString(CultureInfo.InvariantCulture)
                                )
                        );
                    }
                });

            if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
            {
                yield break;
            }

            CadConstraints.Work work = ConstraintWork(c);

            if (work == null)
            {
                yield break;
            }

            int converted = 0;
            int failed = 0;
            IReadOnlyList<string> handles = c.Unlocked(c.Input.Handles);

            foreach (string handle in handles)
            {
                if (!(c.Document.FindEntity(handle) is DxfDimension dimension))
                {
                    continue;
                }

                if (dimension.DimAssoc == null)
                {
                    continue;
                }

                if (ConvertDimension(c, work, dimension))
                {
                    converted++;
                    work = ConstraintWork(c);

                    if (work == null)
                    {
                        break;
                    }
                }
                else
                {
                    failed++;
                }
            }

            c.Write(
                CadTexts.Format(
                    "cmd.dimensional-constraints.associative-dimensions-converted",
                    converted.ToString(CultureInfo.InvariantCulture)
                )
            );
            c.Write(
                CadTexts.Format(
                    "cmd.dimensional-constraints.associative-dimension-s-could-not-be",
                    failed.ToString(CultureInfo.InvariantCulture)
                )
            );
        }

        /// <summary>The reference of the point a dimension's DIMASSOC ties: the object and the end, middle or centre of it the snap named; null for another snap.</summary>
        private static CadRef AssocRef(CadConstraints.Work work, DxfOsnapPointRef point)
        {
            // A constraint cannot take an object inside a block.
            if (CadDimAssociation.IsNested(point) || !work.Take(point.ObjectHandle))
            {
                return null;
            }

            CadShape shape = work.Shapes[point.ObjectHandle];
            int segment = shape.Kind == CadShapeKind.Polyline ? Math.Max(0, point.GsMarker - 1) : -1;
            CadPart part;

            switch (point.OsnapType)
            {
                case DxfOsnapType.StartPoint:
                    part = CadPart.Start;
                    break;
                case DxfOsnapType.Endpoint:
                    part =
                        shape.Kind == CadShapeKind.Arc
                        || shape.Kind == CadShapeKind.Line
                        || shape.Kind == CadShapeKind.Polyline
                            ? CadPart.End
                            : CadPart.Start;
                    break;
                case DxfOsnapType.Midpoint:
                    part = CadPart.Mid;
                    break;
                case DxfOsnapType.Center:
                    part = CadPart.Center;
                    break;
                default:
                    return null;
            }

            return CadConstraintShapes.PointOf(shape, new CadRef(shape.Handle, segment, part)).HasValue
                ? new CadRef(shape.Handle, segment, part)
                : null;
        }

        private static bool ConvertDimension(CadCommandContext c, CadConstraints.Work work, DxfDimension dimension)
        {
            IReadOnlyList<DxfOsnapPointRef> points = dimension.DimAssoc.PointReferences;
            CadDimKind kind;
            var refs = new List<CadRef>();
            int sector = 1;

            switch (dimension)
            {
                case DxfRotatedDimension rotated:
                {
                    double angle = Math.Abs(rotated.Rotation) % Math.PI;

                    if (Math.Min(angle, Math.PI - angle) < 1E-6)
                    {
                        kind = CadDimKind.Horizontal;
                    }
                    else if (Math.Abs(angle - Math.PI / 2.0) < 1E-6)
                    {
                        kind = CadDimKind.Vertical;
                    }
                    else
                    {
                        return false;
                    }

                    break;
                }

                case DxfAlignedDimension _:
                    kind = CadDimKind.Aligned;
                    break;
                case DxfRadialDimension _:
                    kind = CadDimKind.Radius;
                    break;
                case DxfDiametricDimension _:
                    kind = CadDimKind.Diameter;
                    break;
                case DxfLineAngularDimension2 _:
                case DxfPoint3AngularDimension _:
                    kind = CadDimKind.Angular;
                    break;
                default:
                    return false;
            }

            if (kind == CadDimKind.Radius || kind == CadDimKind.Diameter)
            {
                if (points.Count == 0)
                {
                    return false;
                }

                if (!work.Take(points[0].ObjectHandle))
                {
                    return false;
                }

                // Of a polyline, the arc segment the dimension is associated with.
                CadShape of = work.Shapes[points[0].ObjectHandle];
                int segment = of.Kind == CadShapeKind.Polyline ? Math.Max(0, points[0].GsMarker - 1) : -1;
                var round = new CadRef(points[0].ObjectHandle, segment, CadPart.Whole);

                if (segment >= of.Segments || !IsRound(work, round))
                {
                    return false;
                }

                refs.Add(round);
            }
            else if (dimension is DxfLineAngularDimension2 twoLines)
            {
                DxfOsnapPointRef p0 = points.FirstOrDefault(p => p.PointIndex == 0);
                DxfOsnapPointRef p2 = points.FirstOrDefault(p => p.PointIndex == 2);

                if (p0 == null || p2 == null || !work.Take(p0.ObjectHandle) || !work.Take(p2.ObjectHandle))
                {
                    return false;
                }

                int seg0 =
                    work.Shapes[p0.ObjectHandle].Kind == CadShapeKind.Polyline ? Math.Max(0, p0.GsMarker - 1) : -1;
                int seg2 =
                    work.Shapes[p2.ObjectHandle].Kind == CadShapeKind.Polyline ? Math.Max(0, p2.GsMarker - 1) : -1;
                var r0 = new CadRef(p0.ObjectHandle, seg0, CadPart.Whole);
                var r2 = new CadRef(p2.ObjectHandle, seg2, CadPart.Whole);

                if (!IsLine(work, r0) || !IsLine(work, r2) || r0.SameObject(r2))
                {
                    return false;
                }

                GeoPoint2 at = new GeoPoint2(twoLines.ArcPoint.X, twoLines.ArcPoint.Y);
                refs.Add(r0);
                refs.Add(r2);
                sector = AngularSectorFor(work, r0, r2, at, c.Session.Tolerance);
            }
            else if (dimension is DxfPoint3AngularDimension threePoint)
            {
                DxfOsnapPointRef a = points.FirstOrDefault(p => p.PointIndex == 0);
                DxfOsnapPointRef b = points.FirstOrDefault(p => p.PointIndex == 1);
                DxfOsnapPointRef v = points.FirstOrDefault(p => p.PointIndex == 2);
                CadRef ra = a == null ? null : AssocRef(work, a);
                CadRef rb = b == null ? null : AssocRef(work, b);
                CadRef rv = v == null ? null : AssocRef(work, v);

                if (ra == null || rb == null || rv == null || ra.Equals(rb) || ra.Equals(rv) || rb.Equals(rv))
                {
                    return false;
                }

                GeoPoint2 at = new GeoPoint2(threePoint.ArcPoint.X, threePoint.ArcPoint.Y);
                refs.AddRange(new[] { rv, ra, rb });
                sector = ThreePointSector(work, refs, at);
            }
            else
            {
                DxfOsnapPointRef a = points.FirstOrDefault(p => p.PointIndex == 0);
                DxfOsnapPointRef b = points.FirstOrDefault(p => p.PointIndex == 1);
                CadRef ra = a == null ? null : AssocRef(work, a);
                CadRef rb = b == null ? null : AssocRef(work, b);

                if (ra == null || rb == null || ra.Equals(rb))
                {
                    return false;
                }

                refs.Add(ra);
                refs.Add(rb);
            }

            CadConstraintSettings settings = c.Session.Constraints;
            double measured = Measured(work, kind, refs, out int direction);

            if (sector != 1)
            {
                measured = CadDimConstraint.InSector(measured, sector);
                direction = sector;
            }

            string name = work.Set.NextName(CadDimConstraint.PrefixOf(kind));
            var constraint = new CadDimConstraint(kind, refs, name)
            {
                Direction = direction,
                Dynamic = settings.Form == 0,
                NameFormat = settings.NameFormat,
                DimensionHandle = dimension.Handle,
            };
            var parameter = new CadParameter(name, PlainNumber(measured), measured, false);
            CadSolveResult before = CadConstraints.Solve(work, null, refs[0].Handle);
            work.Set.Parameters.Add(parameter);
            work.Set.Dimensional.Add(constraint);
            CadSolveResult after = CadConstraints.Solve(work, null, refs[0].Handle);

            if (!before.Succeeded || !after.Succeeded || after.Equations - after.Rank > before.Equations - before.Rank)
            {
                Undo(work, constraint, parameter);
                return false;
            }

            string layer = constraint.Dynamic ? CadConstraintStore.DynamicLayer : null;
            CadEditResult applied = c.Apply(
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.PropertyChanged, dimension.Handle, CadConstraints.OwnProperty),
                },
                s =>
                {
                    if (layer != null)
                    {
                        EnsureConstraintLayer(s.Database);
                    }

                    CadDimAssociation.ReleaseAssoc(dimension);

                    if (layer != null)
                    {
                        PutOnConstraintLayer(dimension);
                    }

                    dimension.DimensionText = ConstraintWords(
                        dimension,
                        kind,
                        name,
                        parameter.Value,
                        constraint.NameFormat,
                        parameter.Expression,
                        constraint.IsReference
                    );
                    Redraw(dimension);
                    CadConstraints.Write(work);
                }
            );

            if (!applied.Succeeded)
            {
                Undo(work, constraint, parameter);
                return false;
            }

            return true;
        }

        #endregion

        #region PARAMETERS

        private static string FormatParameterValue(CadCommandContext c, CadParameterRow row) =>
            row.IsAngle
                ? row.Value.ToString(
                    "F" + Math.Max(0, c.Database.Auprec).ToString(CultureInfo.InvariantCulture),
                    CultureInfo.InvariantCulture
                )
                : row.Value.ToString(
                    "F" + Math.Max(0, c.Database.Luprec).ToString(CultureInfo.InvariantCulture),
                    CultureInfo.InvariantCulture
                );

        private static string ParameterLine(CadCommandContext c, CadParameterRow row) =>
            CadTexts.Format(
                "cmd.dimensional-constraints.parameter-expression-value",
                row.Name.PadRight(13),
                (row.Expression ?? string.Empty).PadRight(22),
                (row.Text ?? FormatParameterValue(c, row))
            );

        private static IEnumerable<CadPrompt> ParametersTyped(CadCommandContext c)
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.dimensional-constraints.enter-a-parameter-option"),
                new[] { "New", "Edit", "Rename", "Delete", "?" }
            );

            string option = c.Input.IsNone ? null : c.Input.Text;
            string name;
            string text;

            switch (option)
            {
                case "New":
                    while (true)
                    {
                        yield return CadPrompt
                            .ForString(CadTexts.Get("cmd.dimensional-constraints.enter-name-for-new-user-parameter"))
                            .AllowingSpaces();

                        if (c.Input.IsNone || c.Input.Kind != CadInputKind.Text)
                        {
                            yield break;
                        }

                        name = c.Input.Text.Trim();

                        if (name.Length == 0)
                        {
                            yield break;
                        }

                        if (!CadConstraintExpression.IsName(name))
                        {
                            c.Write(
                                CadTexts.Get("cmd.dimensional-constraints.only-alphanumeric-names-starting-with-alpha")
                            );
                            c.Write(CadTexts.Line("cmd.dimensional-constraints.invalid-parameter-name", name));
                            continue;
                        }

                        if (
                            CadParameters
                                .Rows(c.Document)
                                .Any(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase))
                        )
                        {
                            c.Write(
                                CadTexts.Get("cmd.dimensional-constraints.parameter-with-this-name-already-exists")
                            );
                            continue;
                        }

                        break;
                    }

                    yield return CadPrompt
                        .ForString(CadTexts.Get("cmd.dimensional-constraints.enter-expression"))
                        .AllowingSpaces();

                    if (c.Input.IsNone || c.Input.Kind != CadInputKind.Text)
                    {
                        yield break;
                    }

                    text = c.Input.Text;
                    Report(c, CadParameters.New(c.Document, name, text));
                    break;
                case "Edit":
                    CadParameterRow row;

                    while (true)
                    {
                        yield return CadPrompt
                            .ForString(CadTexts.Get("cmd.dimensional-constraints.enter-parameter-name"))
                            .AllowingSpaces();

                        if (c.Input.IsNone || c.Input.Kind != CadInputKind.Text)
                        {
                            yield break;
                        }

                        name = c.Input.Text.Trim();

                        if (name.Length == 0)
                        {
                            yield break;
                        }

                        row = CadParameters
                            .Rows(c.Document)
                            .FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));

                        if (row != null)
                        {
                            break;
                        }

                        c.Write(CadTexts.Get("cmd.dimensional-constraints.parameter-with-this-name-does-not"));
                    }

                    c.Write(
                        string.IsNullOrWhiteSpace(row.Expression)
                            ? CadTexts.Format("cmd.dimensional-constraints.old-value", FormatParameterValue(c, row))
                            : CadTexts.Format(
                                "cmd.dimensional-constraints.old-expression-value",
                                row.Expression,
                                FormatParameterValue(c, row)
                            )
                    );
                    yield return CadPrompt
                        .ForString(CadTexts.Get("cmd.dimensional-constraints.enter-expression"))
                        .AllowingSpaces();

                    if (c.Input.IsNone || c.Input.Kind != CadInputKind.Text)
                    {
                        yield break;
                    }

                    Report(c, CadParameters.Edit(c.Document, name, c.Input.Text));
                    break;
                case "Rename":
                    while (true)
                    {
                        yield return CadPrompt
                            .ForString(CadTexts.Get("cmd.dimensional-constraints.enter-old-parameter-name"))
                            .AllowingSpaces();

                        if (c.Input.IsNone || c.Input.Kind != CadInputKind.Text)
                        {
                            yield break;
                        }

                        name = c.Input.Text.Trim();

                        if (name.Length == 0)
                        {
                            yield break;
                        }

                        if (
                            CadParameters
                                .Rows(c.Document)
                                .Any(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase))
                        )
                        {
                            break;
                        }

                        c.Write(CadTexts.Get("cmd.dimensional-constraints.parameter-with-this-name-does-not"));
                    }

                    string newName;

                    while (true)
                    {
                        yield return CadPrompt
                            .ForString(CadTexts.Get("cmd.dimensional-constraints.enter-new-parameter-name"))
                            .AllowingSpaces();

                        if (c.Input.IsNone || c.Input.Kind != CadInputKind.Text)
                        {
                            yield break;
                        }

                        newName = c.Input.Text.Trim();

                        if (newName.Length == 0)
                        {
                            yield break;
                        }

                        if (!CadConstraintExpression.IsName(newName))
                        {
                            c.Write(
                                CadTexts.Get("cmd.dimensional-constraints.only-alphanumeric-names-starting-with-alpha")
                            );
                            c.Write(CadTexts.Line("cmd.dimensional-constraints.invalid-parameter-name", newName));
                            continue;
                        }

                        if (
                            !string.Equals(name, newName, StringComparison.OrdinalIgnoreCase)
                            && CadParameters
                                .Rows(c.Document)
                                .Any(r => string.Equals(r.Name, newName, StringComparison.OrdinalIgnoreCase))
                        )
                        {
                            c.Write(
                                CadTexts.Get("cmd.dimensional-constraints.parameter-with-this-name-already-exists")
                            );
                            continue;
                        }

                        break;
                    }

                    Report(c, CadParameters.Rename(c.Document, name, newName));
                    break;
                case "Delete":
                    while (true)
                    {
                        yield return CadPrompt
                            .ForString(CadTexts.Get("cmd.dimensional-constraints.enter-parameter-name-to-delete"))
                            .AllowingSpaces();

                        if (c.Input.IsNone || c.Input.Kind != CadInputKind.Text)
                        {
                            yield break;
                        }

                        name = c.Input.Text.Trim();

                        if (name.Length == 0)
                        {
                            yield break;
                        }

                        if (
                            CadParameters
                                .Rows(c.Document)
                                .Any(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase))
                        )
                        {
                            break;
                        }

                        c.Write(CadTexts.Get("cmd.dimensional-constraints.parameter-with-this-name-does-not"));
                    }

                    Report(c, CadParameters.Delete(c.Document, name));
                    break;
                case "?":
                    var rule = new string('-', 74);
                    c.Write(rule);

                    foreach (CadParameterRow each in CadParameters.Rows(c.Document))
                    {
                        c.Write(ParameterLine(c, each));
                    }

                    c.Write(rule);
                    break;
            }
        }

        private static void Report(CadCommandContext c, CadEditResult result)
        {
            if (!result.Succeeded && result.Message != null)
            {
                c.Write(result.Message);
            }

            // Esc stopped it: no empty step, which would forget the redo.
            if (result.IsStopped)
            {
                c.Session.LeaveNoStep();
            }
        }

        private static IEnumerable<CadPrompt> ParametersPalette(CadCommandContext c)
        {
            if (!c.Session.Request("PARAMETERS", c.Document, true))
            {
                c.Write(CadTexts.Get("cmd.dimensional-constraints.the-parameters-manager-needs-the-window"));
            }

            yield break;
        }

        private static IEnumerable<CadPrompt> ParametersClose(CadCommandContext c)
        {
            c.Session.Request("PARAMETERS", c.Document, false);
            yield break;
        }

        #endregion
    }
}
