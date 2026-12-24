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
            "LInear",
            "Horizontal",
            "Vertical",
            "Aligned",
            "ANgular",
            "Radial",
            "Diameter",
            "Convert",
        };

        /// <summary>
        /// BCPARAMETER: "Enter an option [LInear/Horizontal/Vertical/Aligned/ANgular/Radial/Diameter/Convert] &lt;Linear&gt;:",
        /// the constraint points or the arc or circle, the dimension line location, "Enter number of grips [0/1/2] &lt;1&gt;:",
        /// and last the value or name and value, d1=100.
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
            yield return CadPrompt.ForKeyword("Enter an option", ConstraintKinds, ConstraintKinds[last]);

            string kind =
                c.Input.IsNone ? ConstraintKinds[last]
                : c.Input.Kind == CadInputKind.Keyword ? c.Input.Text
                : null;

            if (kind == null)
            {
                yield break;
            }

            c.Remember("BCPARAMETER.kind", Array.IndexOf(ConstraintKinds, kind));

            if (kind == "Convert")
            {
                // AutoCAD makes a constraint parameter of a dimensional constraint picked; the drawing's records for that are
                // not written yet.
                c.Write("0 dimensional constraints converted.");
                c.Write("Dimensional constraints cannot be converted yet: make the parameter with BCPARAMETER.");
                yield break;
            }

            // The objects are picked as the constraint commands pick them; a block they could not rewrite is picked in all the same.
            CadConstraints.Work work = CadConstraints.Open(c.Document, c.Space);

            switch (kind)
            {
                case "Radial":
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

        private static IEnumerable<CadPrompt> DistanceParameter(
            CadCommandContext c,
            CadBlockEditor editor,
            CadConstraints.Work work,
            string kind
        )
        {
            CadRef first = null;
            CadRef second = null;

            yield return CadPrompt.ForEntity(
                "Specify first constraint point",
                kind == "Aligned" ? new[] { "Object", "Point & line", "2Lines" } : new[] { "Object" },
                "Object"
            );

            if (c.Input.Is("Point & line") || c.Input.Is("2Lines"))
            {
                c.Write("A constraint parameter between a point and a line or two lines cannot be written yet.");
                yield break;
            }

            if (c.Input.IsNone || c.Input.Is("Object"))
            {
                while (first == null)
                {
                    yield return CadPrompt.ForEntity("Select object");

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
                        }
                        else
                        {
                            c.Write("Invalid selection for " + kind + ". Select a line, arc or polyline segment.");
                        }
                    }
                }
            }
            else if (c.Input.Kind == CadInputKind.Selection && PickedRef(c, work, true, out first))
            {
                while (second == null)
                {
                    yield return CadPrompt.ForEntity("Specify second constraint point");

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    if (PickedRef(c, work, true, out CadRef picked))
                    {
                        if (picked.Equals(first))
                        {
                            c.Write("Invalid selection. Select a second point.");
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

            GeoPoint2 p = AtOf(work, first);
            GeoPoint2 q = AtOf(work, second);

            if ((q - p).Length <= c.Session.Tolerance.EqualPoint)
            {
                c.Write("***Zero distance between aligned constraint parameter points is not allowed.***");
                yield break;
            }

            yield return CadPrompt.ForPoint("Specify dimension line location");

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
                yield return CadPrompt.ForEntity("Select arc or circle");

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
                            "Invalid selection for " + (diameter ? "Diameter" : "Radial") + ". Select a circle or arc."
                        );
                    }
                }
            }

            yield return CadPrompt.ForPoint("Specify dimension line location");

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
            yield return CadPrompt.ForEntity("Select first line or arc", new[] { "3Point" }, "3Point");

            List<CadRef> refs = null;
            GeoPoint2 at;

            if (c.Input.IsNone || c.Input.Is("3Point"))
            {
                var points = new CadRef[3];
                string[] asked =
                {
                    "Specify angle vertex",
                    "Specify first angle constraint point",
                    "Specify second angle constraint point",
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
                                c.Write("Invalid selection. Select a different point.");
                                continue;
                            }

                            points[i] = picked;
                        }
                    }
                }

                yield return CadPrompt.ForPoint("Specify dimension line location");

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
                        c.Write("Invalid selection for Angular. Select a line segment, polyline segment or arc.");
                        yield break;
                    }

                    while (second == null)
                    {
                        yield return CadPrompt.ForEntity("Select second line");

                        if (c.Input.Kind != CadInputKind.Selection)
                        {
                            yield break;
                        }

                        if (PickedRef(c, work, false, out CadRef picked))
                        {
                            if (!IsLine(work, picked) || picked.SameObject(first))
                            {
                                c.Write(
                                    "Invalid selection for Angular. Select another line segment or polyline segment."
                                );
                                continue;
                            }

                            second = picked;
                        }
                    }
                }

                yield return CadPrompt.ForPoint("Specify dimension line location");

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
                        c.Write("The lines do not meet at an end of each: give the angle by 3Point.");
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
            yield return CadPrompt.ForKeyword("Enter number of grips", new[] { "0", "1", "2" }, "1");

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
            yield return CadPrompt.ForString("Enter value or name and value", name + "=" + value).AllowingSpaces();

            if (c.Input.Kind != CadInputKind.Text && !c.Input.IsNone)
            {
                yield break;
            }

            ReadNameAnswer(c.Input.IsNone ? null : c.Input.Text, name, value, out string typedName, out string typed);
            string blockName = editor.Name;

            ChangeBlock(c, blockName, type + " constraint parameter", block =>
                CadBlockAuthoring.AddConstraintParameter(
                    block,
                    type,
                    typedName,
                    null,
                    refs.Select(r => CadBlockAuthoring.ReferenceOf(c.Document.FindEntity(r.Handle), r)).ToList(),
                    offset,
                    null,
                    grips,
                    typed
                )
            );
        }
    }
}
