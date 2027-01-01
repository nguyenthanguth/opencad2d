using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    // BCPARAMETER and -BCPARAMETER of the Block Editor, the constraint parameters.
    internal static partial class CadCommands
    {
        private static readonly string[] ConstraintKinds =
        {
            "Linear",
            "Horizontal",
            "Vertical",
            "Aligned",
            "ANgular",
            "Radius",
            "Diameter",
            "Convert",
        };

        /// <summary>
        /// BCPARAMETER: "Enter an option [Linear/Horizontal/Vertical/Aligned/ANgular/Radius/Diameter/Convert] &lt;Linear&gt;:",
        /// the constraint points or the arc or circle, the dimension line location, "Enter number of grips [0/1/2] &lt;1&gt;:",
        /// and last the value or name and value, d1=100, asked again after one that is refused. Convert asks "Select
        /// dimensional constraints to convert:" and makes a parameter of one grip of each, keeping its name and value.
        /// </summary>
        private static IEnumerable<CadPrompt> BlockConstraintParameter(CadCommandContext c)
        {
            CadBlockEditor editor = AuthoringEditor(c);

            if (editor == null)
            {
                yield break;
            }

            if (CadDynamicBlockMaker.TooOld(c.Database) is string old)
            {
                c.Write(old);
                yield break;
            }

            int last = (int)c.Remembered("BCPARAMETER.kind", 0.0);
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.common.enter-an-option"),
                ConstraintKinds,
                ConstraintKinds[last]
            );

            string kind =
                c.Input.IsNone ? ConstraintKinds[last]
                : c.Input.Kind == CadInputKind.Keyword ? c.Input.Text
                : null;

            if (kind == null)
            {
                yield break;
            }

            c.Remember("BCPARAMETER.kind", Array.IndexOf(ConstraintKinds, kind));

            // The objects are picked as the constraint commands pick them; a block they could not rewrite is picked in all the same.
            CadConstraints.Work work = CadConstraints.Open(c.Document, c.Space);

            if (kind == "Convert")
            {
                foreach (CadPrompt prompt in ConvertParameters(c, editor, work))
                {
                    yield return prompt;
                }

                yield break;
            }

            switch (kind)
            {
                case "Radius":
                case "Diameter":
                    foreach (CadPrompt prompt in RoundParameter(c, editor, work, kind == "Diameter"))
                    {
                        yield return prompt;
                    }

                    break;
                case "ANgular":
                    foreach (CadPrompt prompt in AngleParameter(c, editor, work))
                    {
                        yield return prompt;
                    }

                    break;
                default:
                    foreach (CadPrompt prompt in DistanceParameter(c, editor, work, kind))
                    {
                        yield return prompt;
                    }

                    break;
            }
        }

        // The dimensional constraints picked become constraint parameters, all in one step.
        private static IEnumerable<CadPrompt> ConvertParameters(
            CadCommandContext c,
            CadBlockEditor editor,
            CadConstraints.Work work
        )
        {
            var names = new List<string>();

            // With none in the block there is nothing to ask for.
            if (work.Set.Dimensional.Exists(d => d.DimensionHandle != null))
            {
                yield return CadPrompt
                    .ForSelection(
                        CadTexts.Get("cmd.block-constraint-parameters.select-dimensional-constraints-to-convert")
                    )
                    .Filtering(e => e is DxfDimension);

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                foreach (string handle in c.Unlocked(c.Input.Handles))
                {
                    CadDimConstraint picked = work.Set.Dimensional.Find(d =>
                        string.Equals(d.DimensionHandle, handle, StringComparison.OrdinalIgnoreCase)
                    );

                    if (picked != null)
                    {
                        names.Add(picked.Name);
                    }
                }
            }

            int converted = 0;
            var refused = new List<string>();

            if (names.Count > 0)
            {
                CadEditResult result = ChangeBlock(c, editor.Name, "Convert constraint parameter", block => // not translated: the name of an edit, read by programs
                {
                    foreach (string name in names)
                    {
                        // The library writes nothing for one it refuses, so the others are converted all the same.
                        try
                        {
                            block.ConvertDimensionalConstraint(name);
                            converted++;
                        }
                        catch (Exception exception)
                            when (exception is ArgumentException || exception is NotSupportedException)
                        {
                            refused.Add(CadBlockAuthoring.Readable(exception));
                        }
                    }
                });

                if (!result.Succeeded)
                {
                    yield break;
                }
            }

            foreach (string why in refused)
            {
                c.Write(why);
            }

            c.Write(
                CadTexts.Format(
                    "cmd.block-constraint-parameters.dimensional-constraints-converted",
                    converted.ToString(CultureInfo.InvariantCulture)
                )
            );
        }

        private static IEnumerable<CadPrompt> DistanceParameter(
            CadCommandContext c,
            CadBlockEditor editor,
            CadConstraints.Work work,
            string kind
        )
        {
            CadRef first = null;
            CadRef second = null;
            GeoPoint2 p = default;
            GeoPoint2 q = default;

            yield return CadPrompt.ForEntity(
                CadTexts.Get("cmd.block-constraint-parameters.specify-first-constraint-point"),
                kind == "Aligned" ? new[] { "Object", "Point & line", "2Lines" } : new[] { "Object" },
                "Object"
            );

            if (c.Input.Is("Point & line") || c.Input.Is("2Lines"))
            {
                c.Write(CadTexts.Get("cmd.block-constraint-parameters.a-constraint-parameter-between-a-point"));
                yield break;
            }

            if (c.Input.IsNone || c.Input.Is("Object"))
            {
                while (first == null)
                {
                    yield return CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-object"));

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    if (PickedRef(c, work, false, out CadRef picked))
                    {
                        CadShapeKind shape = work.Shapes[picked.Handle].Kind;

                        if (shape == CadShapeKind.Line || shape == CadShapeKind.Arc || shape == CadShapeKind.Polyline)
                        {
                            first = picked.Of(CadPart.Start);
                            second = picked.Of(CadPart.End);
                            p = AtOf(work, first);
                            q = AtOf(work, second);
                        }
                        else
                        {
                            c.Write(
                                CadTexts.Line(
                                    "cmd.block-constraint-parameters.invalid-selection-for-select-a-line",
                                    kind
                                )
                            );
                        }
                    }
                }
            }
            else if (c.Input.Kind == CadInputKind.Selection && PickedPoint(c, work, out first, out p))
            {
                while (second == null)
                {
                    yield return CadPrompt.ForEntity(
                        CadTexts.Get("cmd.block-constraint-parameters.specify-second-constraint-point")
                    );

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    if (PickedPoint(c, work, out CadRef picked, out GeoPoint2 there))
                    {
                        if (picked.Equals(first))
                        {
                            c.Write(
                                CadTexts.Get("cmd.block-constraint-parameters.invalid-selection-select-a-second-point")
                            );
                            continue;
                        }

                        second = picked;
                        q = there;
                    }
                }
            }
            else
            {
                yield break;
            }

            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.block-constraint-parameters.specify-dimension-line-location")
            );

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 at = c.Input.Point;
            DxfConstraintParameterType type =
                kind == "Horizontal" ? DxfConstraintParameterType.Horizontal
                : kind == "Vertical" ? DxfConstraintParameterType.Vertical
                : kind == "Aligned" ? DxfConstraintParameterType.Aligned
                : LinearKind(p, q, at) == CadDimKind.Horizontal ? DxfConstraintParameterType.Horizontal
                : DxfConstraintParameterType.Vertical;
            double measured =
                type == DxfConstraintParameterType.Horizontal ? Math.Abs(q.X - p.X)
                : type == DxfConstraintParameterType.Vertical ? Math.Abs(q.Y - p.Y)
                : (q - p).Length;

            if (measured <= c.Session.Tolerance.EqualPoint)
            {
                c.Write(
                    CadTexts.Get("cmd.block-constraint-parameters.zero-distance-between-constraint-parameter-points")
                );
                yield break;
            }

            foreach (
                CadPrompt prompt in FinishParameter(
                    c,
                    editor,
                    type,
                    new[] { first, second },
                    CadBlockAuthoring.OffsetTo(type, p, q, at),
                    measured
                )
            )
            {
                yield return prompt;
            }
        }

        // A point of a constraint parameter: those the constraint commands pick, with the middle of an arc and, of a
        // polyline with arcs, which they do not take, the ends, the middle and the centre of its segments.
        private static bool PickedPoint(
            CadCommandContext c,
            CadConstraints.Work work,
            out CadRef reference,
            out GeoPoint2 point
        )
        {
            reference = null;
            point = default;
            DxfEntity entity = c.Document.FindEntity(c.Input.Handles[0]);
            GeoPoint2? picked = c.Input.IsPickedAt ? c.Input.Point : (GeoPoint2?)null;

            if (entity is DxfPolyline curved && !curved.IsOnlyLines)
            {
                if (RefusedAsLocked(c, curved))
                {
                    return false;
                }

                double least = double.MaxValue;
                int segments = curved.Closed ? curved.NumberOfVertices : curved.NumberOfVertices - 1;

                for (int i = 0; i < segments; i++)
                {
                    GeoPoint2 start = curved.GetPoint2dAt(i);
                    GeoPoint2 end = curved.GetPoint2dAt((i + 1) % curved.NumberOfVertices);
                    var parts = new List<KeyValuePair<CadPart, GeoPoint2>>
                    {
                        new KeyValuePair<CadPart, GeoPoint2>(CadPart.Start, start),
                        new KeyValuePair<CadPart, GeoPoint2>(CadPart.End, end),
                    };

                    if (Math.Abs(curved.GetBulgeAt(i)) > c.Session.Tolerance.EqualVector)
                    {
                        GeoArc3 arc = curved.GetArcSegmentAt(i);
                        parts.Add(
                            new KeyValuePair<CadPart, GeoPoint2>(
                                CadPart.Mid,
                                new GeoPoint2(arc.MidPoint.X, arc.MidPoint.Y)
                            )
                        );
                        parts.Add(
                            new KeyValuePair<CadPart, GeoPoint2>(
                                CadPart.Center,
                                new GeoPoint2(arc.Center.X, arc.Center.Y)
                            )
                        );
                    }
                    else
                    {
                        parts.Add(
                            new KeyValuePair<CadPart, GeoPoint2>(
                                CadPart.Mid,
                                new GeoPoint2((start.X + end.X) / 2.0, (start.Y + end.Y) / 2.0)
                            )
                        );
                    }

                    KeyValuePair<CadPart, GeoPoint2> near = picked.HasValue
                        ? CadConstraintShapes.NearestPart(parts, picked.Value)
                        : parts[0];
                    double distance = picked.HasValue ? (near.Value - picked.Value).Length : 0.0;

                    if (distance < least)
                    {
                        least = distance;
                        reference = new CadRef(curved.Handle, i, near.Key);
                        point = near.Value;
                    }
                }

                return reference != null;
            }

            if (!PickedRef(c, work, true, out reference))
            {
                return false;
            }

            point = AtOf(work, reference);

            // The constraint commands' solver does not move the middle of an arc's curve, so their pick does not offer it.
            if (entity is DxfArc round && picked.HasValue)
            {
                double sweep = round.EndAngle - round.StartAngle;
                double half = round.StartAngle + (sweep < 0.0 ? sweep + 2.0 * Math.PI : sweep) / 2.0;
                var middle = new GeoPoint2(
                    round.Center.X + round.Radius * Math.Cos(half),
                    round.Center.Y + round.Radius * Math.Sin(half)
                );

                if ((middle - picked.Value).Length < (point - picked.Value).Length)
                {
                    reference = reference.Of(CadPart.Mid);
                    point = middle;
                }
            }

            return true;
        }

        private static IEnumerable<CadPrompt> RoundParameter(
            CadCommandContext c,
            CadBlockEditor editor,
            CadConstraints.Work work,
            bool diameter
        )
        {
            CadRef round = null;

            while (round == null)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-arc-or-circle"));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                if (PickedRef(c, work, false, out CadRef picked))
                {
                    CadShapeKind shape = work.Shapes[picked.Handle].Kind;

                    if (shape == CadShapeKind.Arc || shape == CadShapeKind.Circle)
                    {
                        round = picked;
                    }
                    else
                    {
                        c.Write(
                            CadTexts.Format(
                                "cmd.block-constraint-parameters.invalid-selection-for",
                                diameter ? "Diameter" : "Radius"
                            )
                        );
                    }
                }
            }

            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.block-constraint-parameters.specify-dimension-line-location")
            );

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            DxfConstraintParameterType type = diameter
                ? DxfConstraintParameterType.Diametric
                : DxfConstraintParameterType.Radial;
            GeoPoint2 centre = AtOf(work, round.Of(CadPart.Center));
            double radius = work.Shapes[round.Handle].Values[2];

            foreach (
                CadPrompt prompt in FinishParameter(
                    c,
                    editor,
                    type,
                    new[] { round },
                    CadBlockAuthoring.OffsetTo(type, centre, centre, c.Input.Point),
                    diameter ? 2.0 * radius : radius
                )
            )
            {
                yield return prompt;
            }
        }

        private static IEnumerable<CadPrompt> AngleParameter(
            CadCommandContext c,
            CadBlockEditor editor,
            CadConstraints.Work work
        )
        {
            yield return CadPrompt.ForEntity(
                CadTexts.Get("cmd.block-constraint-parameters.select-first-line-or-arc"),
                new[] { "3Point" },
                "3Point"
            );

            List<CadRef> refs = null;
            GeoPoint2 at;

            if (c.Input.IsNone || c.Input.Is("3Point"))
            {
                var points = new CadRef[3];
                string[] asked =
                {
                    CadTexts.Get("cmd.common.specify-angle-vertex"),
                    CadTexts.Get("cmd.block-constraint-parameters.specify-first-angle-constraint-point"),
                    CadTexts.Get("cmd.block-constraint-parameters.specify-second-angle-constraint-point"),
                };

                for (int i = 0; i < points.Length; i++)
                {
                    while (points[i] == null)
                    {
                        yield return CadPrompt.ForEntity(asked[i]);

                        if (c.Input.Kind != CadInputKind.Selection)
                        {
                            yield break;
                        }

                        if (PickedRef(c, work, true, out CadRef picked))
                        {
                            if (Array.IndexOf(points, picked) >= 0)
                            {
                                c.Write(
                                    CadTexts.Get(
                                        "cmd.block-constraint-parameters.invalid-selection-select-a-different-point"
                                    )
                                );
                                continue;
                            }

                            points[i] = picked;
                        }
                    }
                }

                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.block-constraint-parameters.specify-dimension-line-location")
                );

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                at = c.Input.Point;
                refs = ThreePointAngularRefsFor(work, points[0], points[1], points[2], at);
            }
            else
            {
                if (c.Input.Kind != CadInputKind.Selection || !PickedRef(c, work, false, out CadRef first))
                {
                    yield break;
                }

                CadRef second = null;

                if (work.Shapes[first.Handle].Kind != CadShapeKind.Arc)
                {
                    if (!IsLine(work, first))
                    {
                        c.Write(CadTexts.Get("cmd.block-constraint-parameters.invalid-selection-for-angular-select-a"));
                        yield break;
                    }

                    while (second == null)
                    {
                        yield return CadPrompt.ForEntity(CadTexts.Get("cmd.common.select-second-line"));

                        if (c.Input.Kind != CadInputKind.Selection)
                        {
                            yield break;
                        }

                        if (PickedRef(c, work, false, out CadRef picked))
                        {
                            if (!IsLine(work, picked) || picked.SameObject(first))
                            {
                                c.Write(
                                    CadTexts.Get(
                                        "cmd.block-constraint-parameters.invalid-selection-for-angular-select-another"
                                    )
                                );
                                continue;
                            }

                            second = picked;
                        }
                    }
                }

                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.block-constraint-parameters.specify-dimension-line-location")
                );

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                at = c.Input.Point;

                if (second == null)
                {
                    // An arc runs anticlockwise from its start to its end about its centre.
                    refs = new List<CadRef>
                    {
                        first.Of(CadPart.Center),
                        first.Of(CadPart.Start),
                        first.Of(CadPart.End),
                    };
                }
                else
                {
                    refs = AngleOfLines(work, first, second, at, c.Session.Tolerance.EqualPoint);

                    if (refs == null)
                    {
                        c.Write(CadTexts.Get("cmd.block-constraint-parameters.the-lines-do-not-meet-at"));
                        yield break;
                    }
                }
            }

            GeoPoint2 vertex = AtOf(work, refs[0]);
            GeoPoint2 a = AtOf(work, refs[1]);
            GeoPoint2 b = AtOf(work, refs[2]);
            double sweep = Math.Atan2(b.Y - vertex.Y, b.X - vertex.X) - Math.Atan2(a.Y - vertex.Y, a.X - vertex.X);
            sweep = sweep < 0.0 ? sweep + 2.0 * Math.PI : sweep;

            foreach (
                CadPrompt prompt in FinishParameter(
                    c,
                    editor,
                    DxfConstraintParameterType.Angular,
                    refs,
                    CadBlockAuthoring.OffsetTo(DxfConstraintParameterType.Angular, vertex, vertex, at),
                    sweep * 180.0 / Math.PI
                )
            )
            {
                yield return prompt;
            }
        }

        // Two lines meeting at an end of each: that point, and the other ends ordered so that the location is within the angle.
        private static List<CadRef> AngleOfLines(
            CadConstraints.Work work,
            CadRef first,
            CadRef second,
            GeoPoint2 at,
            double tolerance
        )
        {
            CadPart[] ends = { CadPart.Start, CadPart.End };

            foreach (CadPart one in ends)
            {
                foreach (CadPart two in ends)
                {
                    if ((AtOf(work, first.Of(one)) - AtOf(work, second.Of(two))).Length <= tolerance)
                    {
                        return ThreePointAngularRefsFor(
                            work,
                            first.Of(one),
                            first.Of(one == CadPart.Start ? CadPart.End : CadPart.Start),
                            second.Of(two == CadPart.Start ? CadPart.End : CadPart.Start),
                            at
                        );
                    }
                }
            }

            return null;
        }

        // The grips, then the name and the value, and the parameter written.
        private static IEnumerable<CadPrompt> FinishParameter(
            CadCommandContext c,
            CadBlockEditor editor,
            DxfConstraintParameterType type,
            IReadOnlyList<CadRef> refs,
            double offset,
            double measured
        )
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.block-constraint-parameters.enter-number-of-grips"),
                new[] { "0", "1", "2" },
                "1"
            );

            if (!c.Input.IsNone && c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            int grips = c.Input.IsNone ? 1 : int.Parse(c.Input.Text, CultureInfo.InvariantCulture);
            string name = CadBlockAuthoring.FreeConstraintName(
                c.Document,
                editor.Space.Block,
                CadBlockAuthoring.PrefixOf(type)
            );
            string value = CadBlockAuthoring.Plain(measured);
            string blockName = editor.Name;

            // A name or a value refused is told and asked again, the picks kept; a refusal of what was offered ends, as does
            // one of the points, which the library throws as an invalid operation: the constraints fix their value already.
            bool fixedAlready = false;

            while (true)
            {
                yield return CadPrompt
                    .ForString(
                        CadTexts.Get("cmd.block-constraint-parameters.enter-value-or-name-and-value"),
                        name + "=" + value
                    )
                    .AllowingSpaces();

                if (c.Input.Kind != CadInputKind.Text && !c.Input.IsNone)
                {
                    yield break;
                }

                ReadNameAnswer(
                    c.Input.IsNone ? null : c.Input.Text,
                    name,
                    value,
                    out string typedName,
                    out string typed
                );
                CadEditResult made = ChangeBlock(c, blockName, type + " constraint parameter", block => // not translated: the name of an edit, read by programs
                {
                    try
                    {
                        CadBlockAuthoring.AddConstraintParameter(
                            block,
                            type,
                            typedName,
                            null,
                            refs.Select(r => CadBlockAuthoring.ReferenceOf(c.Document.FindEntity(r.Handle), r))
                                .ToList(),
                            offset,
                            null,
                            grips,
                            typed
                        );
                    }
                    catch (InvalidOperationException refused) when (refused.InnerException is InvalidOperationException)
                    {
                        fixedAlready = true;
                        throw;
                    }

                    CadConstraints.RedrawDimensions(c.Document, c.Space.Block);
                });

                if (made.Succeeded || fixedAlready || c.Input.IsNone)
                {
                    yield break;
                }

                // The refusal took back the step it was made in; the next answer is written in a step of its own.
                c.CloseUndoStep();
            }
        }
    }
}
