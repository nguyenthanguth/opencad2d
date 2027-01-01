using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// PLINE with every option AutoCAD 2021 offers: straight segments to a point or of a Length along the last, Width and
    /// Halfwidth for the segments drawn next, Undo and Close; and arc segments to an end point, leaving the polyline the way it
    /// came, or by an included Angle, a CEnter, a Direction, a Radius or a Second pt on them.
    /// </summary>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> Polyline(CadCommandContext c)
        {
            // TAN and PER at the start are measured from the last point, as AutoCAD 2021 measures them: PLINE defers none.
            yield return CadPrompt
                .ForPoint(CadTexts.Get("cmd.common.specify-start-point"))
                .SnappingFrom(c.Session.LastPoint);

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            // The widths of the segment drawn next, its start and its end, from PLINEWID; each segment's end the next one's start.
            double plinewid = c.Database.Plinewid;
            var widths = new[] { plinewid, plinewid };
            c.Write(CadTexts.Format("cmd.draw-polyline.current-line-width-is", Length(c, plinewid)));
            double elevation = PointElevation(c);
            var points = new List<GeoPoint2> { c.Input.Point };

            // The way the polyline leaves its last vertex, which an arc segment drawn next starts along: at the first vertex the
            // way the line, arc or polyline drawn last left its end, as AutoCAD 2021 starts a first arc segment along it.
            var tangents = new List<GeoVector2> { c.Session.LastSegment ?? new GeoVector2(1.0, 0.0) };
            string handle = null;
            bool arcs = false;

            // Whether the segment that ends at each vertex is an arc, which LINE goes on from asking a length.
            var arcEnds = new List<bool> { false };

            // Whether Width or Halfwidth was applied to any segment up to each vertex: AutoCAD 2021 keeps ConstantWidth
            // (initial PLINEWID) while no per-vertex width was set, and resets PLINEWID to 0 on Undo once any remaining
            // segment carries a custom width, or back to initial PLINEWID when all custom-width segments are undone.
            var customWidths = new List<bool> { false };
            bool usedWidth = false;

            // What was drawn last before this PLINE, put back where U takes back every segment it drew.
            Dictionary<string, double> before = KeepLastDrawn(c.Session);

            // The bulge of the arc segment drawn last, which AutoCAD 2021 leaves on the polyline's last vertex too until Line,
            // Undo or a line segment takes it off: a polyline ended in arc mode keeps it there.
            double trailing = 0.0;

            while (true)
            {
                GeoPoint2 last = points[points.Count - 1];
                GeoVector2 along = tangents[tangents.Count - 1];
                int segments = points.Count - 1;

                // The segment the point at the cursor would add, its widths drawn: a line, or the arc leaving the way the
                // polyline came.
                double[] drawn = { widths[0], widths[1] };

                if (arcs)
                {
                    yield return CadPrompt
                        .ForPoint(
                            CadTexts.Format("cmd.draw-polyline.specify-endpoint-of-arc", HoldCtrl),
                            last,
                            segments >= 1
                                ? new[]
                                {
                                    "Angle",
                                    "CEnter",
                                    "CLose",
                                    "Direction",
                                    "Halfwidth",
                                    "Line",
                                    "Radius",
                                    "Second pt", // not translated: a keyword
                                    "Undo",
                                    "Width",
                                }
                                : new[]
                                {
                                    "Angle",
                                    "CEnter",
                                    "Direction",
                                    "Halfwidth",
                                    "Line",
                                    "Radius",
                                    "Second pt", // not translated: a keyword
                                    "Undo",
                                    "Width",
                                }
                        )
                        .BreakingBeforeKeywords()
                        .Refusing(CadTexts.Get("cmd.common.2d-point-or-option"))
                        .Previewing(
                            CadPreview.MakingOne(c, input =>
                                PlineSegment(
                                    c,
                                    last,
                                    input.Point,
                                    SweepLeaving(c.Session.Tolerance, along, input.Point - last),
                                    drawn,
                                    elevation
                                )
                            )
                        );
                }
                else
                {
                    yield return CadPrompt
                        .ForPoint(
                            CadTexts.Get("cmd.common.specify-next-point"),
                            last,
                            segments >= 1
                                ? new[] { "Arc", "Close", "Halfwidth", "Length", "Undo", "Width" }
                                : new[] { "Arc", "Halfwidth", "Length", "Undo", "Width" }
                        )
                        .Refusing(CadTexts.Get("cmd.common.2d-point-or-option"))
                        .Previewing(
                            CadPreview.MakingOne(c, input => PlineSegment(c, last, input.Point, 0.0, drawn, elevation))
                        );
                }

                if (c.Input.Is("Arc"))
                {
                    arcs = true;

                    // AutoCAD 2021 decides LINE+Enter continuation by PLINE's ending mode, continuing along the leaving tangent.
                    if (handle != null)
                    {
                        RememberLast(c, last, along, true, elevation);
                    }

                    continue;
                }

                if (c.Input.Is("Line"))
                {
                    arcs = false;

                    // The bulge an arc segment left on the last vertex goes, as AutoCAD 2021 does.
                    if (handle != null && trailing != 0.0)
                    {
                        string growing = handle;
                        int at = points.Count - 1;
                        c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Reshaped, growing) }, s =>
                            PlineChange(s, growing, p => p.SetBulgeAt(at, 0.0))
                        );
                        trailing = 0.0;
                    }

                    if (handle != null)
                    {
                        RememberLast(c, last, along, false, elevation);
                    }

                    continue;
                }

                if (c.Input.Is("Width") || c.Input.Is("Halfwidth"))
                {
                    var changed = new Ref<bool>();

                    foreach (CadPrompt prompt in AskWidths(c, c.Input.Is("Halfwidth"), last, widths, changed))
                    {
                        yield return prompt;
                    }

                    if (changed.Value)
                    {
                        usedWidth = true;
                    }

                    continue;
                }

                if (c.Input.Is("Undo"))
                {
                    if (segments == 0)
                    {
                        c.Write(CadTexts.Get("cmd.common.already-undone"));
                        continue;
                    }

                    customWidths.RemoveAt(customWidths.Count - 1);
                    usedWidth = customWidths[customWidths.Count - 1];
                    double restored = usedWidth ? 0.0 : plinewid;

                    string removed = handle;
                    int count = points.Count;

                    if (count == 2)
                    {
                        EraseAll(c, new[] { removed });
                        handle = null;
                    }
                    else
                    {
                        c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Reshaped, removed) }, s =>
                            PlineChange(s, removed, p =>
                            {
                                p.RemoveVertexAt(count - 1);
                                p.SetBulgeAt(count - 2, 0.0);
                                SetWidths(p, count - 2, restored, restored);
                            })
                        );
                    }

                    widths[0] = restored;
                    widths[1] = restored;
                    SetHeader(c, "$PLINEWID", c.Database.Plinewid, restored, db => db.Plinewid = restored);

                    points.RemoveAt(points.Count - 1);
                    tangents.RemoveAt(tangents.Count - 1);
                    arcEnds.RemoveAt(arcEnds.Count - 1);
                    trailing = 0.0;

                    // The vertex left last is the last point again, as AutoCAD 2021 measures @5,0 from it, and the segment left last
                    // is the one drawn last, as it goes on from it.
                    c.Session.SetLastPoint(P3(points[points.Count - 1], elevation));

                    if (points.Count >= 2)
                    {
                        RememberLast(
                            c,
                            points[points.Count - 1],
                            tangents[tangents.Count - 1],
                            arcEnds[arcEnds.Count - 1],
                            elevation
                        );
                    }
                    else
                    {
                        PutBackLastDrawn(c.Session, before);
                    }

                    continue;
                }

                bool close = c.Input.Is("Close") || c.Input.Is("CLose");
                bool fromLength = false;
                GeoPoint2 next;
                double sweep = 0.0;

                if (close || c.Input.IsPoint)
                {
                    next = close ? points[0] : c.Input.Point;

                    // The arc that leaves the last vertex along the way the polyline came and ends at the point: its sweep is twice
                    // the angle between that way and the chord. Ctrl held takes it leaving the other way.
                    if (arcs)
                    {
                        sweep = SweepLeaving(c.Session.Tolerance, c.Input.Control ? along * -1.0 : along, next - last);
                    }
                }
                else if (!arcs && c.Input.Is("Length"))
                {
                    yield return CadPrompt
                        .ForDistance(CadTexts.Get("cmd.draw-polyline.specify-length-of-line"), last)
                        .Previewing(
                            CadPreview.MakingOne(
                                c,
                                input => PlineSegment(c, last, last + along * input.Number, 0.0, drawn),
                                true
                            )
                        );

                    if (c.Input.Kind != CadInputKind.Number)
                    {
                        continue;
                    }

                    next = last + along * c.Input.Number;
                    fromLength = true;
                }
                else if (arcs && !c.Input.IsNone)
                {
                    var end = new PlineArcEnd();

                    foreach (CadPrompt prompt in PlineArc(c, c.Input.Text, last, along, end, drawn))
                    {
                        yield return prompt;
                    }

                    if (!end.Done)
                    {
                        continue;
                    }

                    next = end.End;
                    sweep = end.Sweep;
                }
                else
                {
                    yield break;
                }

                if (!Guard.IsFinite(next.X) || !Guard.IsFinite(next.Y))
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                    continue;
                }

                GeoVector2 span = next - last;
                bool zeroLine = !arcs && !close && span.Length <= c.Session.Tolerance.EqualPoint;

                if (!zeroLine && (!Guard.IsFinite(span.Length) || span.Length <= c.Session.Tolerance.EqualPoint))
                {
                    c.Write(CadTexts.Get("cmd.draw-polyline.invalid-point-a-segment-needs-two"));
                    continue;
                }

                if (arcs && NoArc(c, sweep))
                {
                    continue;
                }

                double bulge = Math.Tan(sweep / 4.0);

                if (!Guard.IsFinite(bulge))
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                    continue;
                }
                GeoVector2 leaving = zeroLine ? along : LeavingTangent(span, arcs, sweep);

                double w0 = widths[0];
                double w1 = widths[1];

                if (handle == null)
                {
                    GeoPoint2 start = last;
                    double turn = sweep;
                    handle = AddedHandle(
                        c.Apply(null, s =>
                            s.Append(
                                c.Space,
                                OfPlineType(
                                    c,
                                    PlineSegment(c, start, next, turn, new[] { w0, w1 }, elevation, zeroLine)
                                )
                            )
                        )
                    );

                    if (handle == null)
                    {
                        yield break;
                    }
                }
                else
                {
                    string growing = handle;
                    int at = points.Count - 1;
                    CadEditResult updated = c.Apply(
                        new[] { new CadEditRecord(CadEditRecordKind.Reshaped, growing) },
                        s => PlineChange(s, growing, p =>
                            {
                                p.SetBulgeAt(at, bulge);
                                SetWidths(p, at, w0, w1);

                                if (close)
                                {
                                    p.Closed = true;
                                }
                                else
                                {
                                    p.AddVertexAt(at + 1, next, bulge, w1, w1);
                                }
                            })
                    );

                    if (!updated.Succeeded)
                    {
                        yield break;
                    }
                }

                widths[0] = w1;
                trailing = bulge;

                if (fromLength)
                {
                    c.Session.SetLastPoint(P3(next, elevation));
                }

                RememberLast(c, next, leaving, arcs, elevation);

                if (close)
                {
                    yield break;
                }

                points.Add(next);
                tangents.Add(leaving);
                arcEnds.Add(arcs);
                customWidths.Add(usedWidth);
            }
        }

        /// <summary>
        /// The polyline of one segment PLINE draws from a vertex to the next, as the first segment is made and every segment
        /// is previewed: an arc of the sweep where it is not nought, its bulge on the end vertex too as AutoCAD 2021 leaves it,
        /// the widths at its two ends. Null where the two lie at one point.
        /// </summary>
        private static DxfPolyline PlineSegment(
            CadCommandContext c,
            GeoPoint2 from,
            GeoPoint2 next,
            double sweep,
            double[] widths,
            double elevation = 0.0,
            bool allowZero = false
        )
        {
            if ((!allowZero && (next - from).Length <= c.Session.Tolerance.EqualPoint) || double.IsNaN(sweep))
            {
                return null;
            }

            var made = new DxfPolyline();
            made.AddVertexAt(0, from, Math.Tan(sweep / 4.0), widths[0], widths[1]);
            made.AddVertexAt(1, next, Math.Tan(sweep / 4.0), widths[1], widths[1]);

            if (elevation != 0.0)
            {
                made.Elevation = elevation;
            }

            // PLINEGEN: the linetype runs on through the vertices as one pattern.
            if (c.Database.Plinegen)
            {
                made.Plinegen = true;
            }

            return Current(c, made);
        }

        /// <summary>
        /// Changes the polyline PLINE is drawing: a LWPOLYLINE as it is; the POLYLINE PLINETYPE 0 makes through a LWPOLYLINE put
        /// in its place and made a POLYLINE again, of the same handle.
        /// </summary>
        private static void PlineChange(CadEditScope s, string handle, Action<DxfPolyline> change)
        {
            DxfEntity own = s.Document.FindEntity(handle);

            if (own is DxfPolyline light)
            {
                change(light);
                return;
            }

            string space = s.Document.FindSpace(handle)?.Name;
            var drawn = new DxfPolyline();
            drawn.ConvertFrom(own, true);
            change(drawn);
            drawn.ConvertTo(true);
            s.Record(new CadEditRecord(CadEditRecordKind.Added, handle) { Space = space, ReplacesObject = true });
        }

        /// <summary>The unit tangent leaving a segment of a polyline: along the chord for a line, turned by half the sweep for an arc.</summary>
        private static GeoVector2 LeavingTangent(GeoVector2 span, bool arcs, double sweep)
        {
            if (arcs)
            {
                double outAngle = Math.Atan2(span.Y, span.X) + sweep / 2.0;
                return new GeoVector2(Math.Cos(outAngle), Math.Sin(outAngle));
            }

            return span / span.Length;
        }

        /// <summary>
        /// Asks the segments of a polyline-like boundary from a start point, shared by VPCLIP/MVIEW Polygonal and -HATCH draW
        /// boundary: line and arc modes, Undo (returning to line mode once a segment is removed), Close/CLose, Length (accepting
        /// zero and negative lengths and updating <see cref="CadCommandSession.LastPoint"/>) and the PLINE arc options
        /// (<see cref="PlineArc"/>). Leaves the vertices and bulges in <paramref name="points"/> and <paramref name="bulges"/>
        /// and calls <paramref name="onClosed"/> when the user closed the shape explicitly. When
        /// <paramref name="requireThreeVertices"/> is true (VPCLIP/MVIEW Polygonal), Enter or Close with two vertices refuses
        /// with "Clip polyline must have at least 3 vertices.", Enter with one vertex exits quietly, and Enter in arc mode with
        /// three or more vertices closes with the tangent arc (or straight after "*Invalid*" when the chord runs straight back).
        /// </summary>
        private static IEnumerable<CadPrompt> TracePolylineBoundary(
            CadCommandContext c,
            GeoPoint2 start,
            List<GeoPoint2> points,
            List<double> bulges,
            bool requireThreeVertices,
            bool preview,
            Action onClosed = null
        )
        {
            var tangents = new List<GeoVector2> { c.Session.LastSegment ?? new GeoVector2(1.0, 0.0) };
            double elevation = c.Session.LastPointZ;
            points.Add(start);
            bulges.Add(0.0);
            bool arcs = false;
            var plain = new[] { 0.0, 0.0 };

            while (true)
            {
                GeoPoint2 last = points[points.Count - 1];
                GeoVector2 along = tangents[tangents.Count - 1];
                int segments = points.Count - 1;

                // The polygon so far with the segment the cursor would add, drawn as the rubber band.
                DxfPolyline Band(GeoPoint2 to, double sweep)
                {
                    if ((to - last).Length <= c.Session.Tolerance.EqualPoint || double.IsNaN(sweep))
                    {
                        return null;
                    }

                    var band = new DxfPolyline();

                    for (int i = 0; i < points.Count; i++)
                    {
                        band.AddVertexAt(
                            i,
                            points[i],
                            i == points.Count - 1 ? Math.Tan(sweep / 4.0) : bulges[i],
                            0.0,
                            0.0
                        );
                    }

                    band.AddVertexAt(points.Count, to, 0.0, 0.0, 0.0);
                    return Current(c, band);
                }

                if (arcs)
                {
                    var keywords = new List<string> { "Angle", "CEnter" };

                    if (segments >= 1)
                    {
                        keywords.Add("CLose");
                    }

                    keywords.AddRange(new[] { "Direction", "Line", "Radius", "Second pt", "Undo", "Endpoint of arc" }); // not translated: a keyword

                    CadPrompt arcPrompt = CadPrompt
                        .ForPoint(
                            CadTexts.Get("cmd.draw-polyline.enter-an-arc-boundary-option"),
                            last,
                            keywords,
                            "Endpoint"
                        )
                        .WithoutOr();
                    yield return preview
                        ? arcPrompt.Previewing(
                            CadPreview.MakingOne(c, input =>
                                Band(input.Point, SweepLeaving(c.Session.Tolerance, along, input.Point - last))
                            )
                        )
                        : arcPrompt;
                }
                else
                {
                    CadPrompt nextPrompt = CadPrompt.ForPoint(
                        CadTexts.Get("cmd.common.specify-next-point"),
                        last,
                        segments >= 1 ? new[] { "Arc", "Close", "Length", "Undo" } : new[] { "Arc", "Length", "Undo" }
                    );
                    yield return preview
                        ? nextPrompt.Previewing(CadPreview.MakingOne(c, input => Band(input.Point, 0.0)))
                        : nextPrompt;
                }

                if (c.Input.Is("Arc"))
                {
                    arcs = true;
                    continue;
                }

                if (c.Input.Is("Line"))
                {
                    arcs = false;
                    bulges[bulges.Count - 1] = 0.0;
                    continue;
                }

                if (c.Input.Is("Undo"))
                {
                    if (segments == 0)
                    {
                        c.Write(CadTexts.Get("cmd.common.already-undone"));
                        continue;
                    }

                    points.RemoveAt(points.Count - 1);
                    bulges.RemoveAt(bulges.Count - 1);
                    tangents.RemoveAt(tangents.Count - 1);
                    bulges[bulges.Count - 1] = 0.0;

                    // AutoCAD takes the last segment off and goes on in line mode, whichever it was in.
                    arcs = false;

                    // The vertex left last is the last point again, so that a relative point goes on from it.
                    c.Session.SetLastPoint(P3(points[points.Count - 1], elevation));
                    continue;
                }

                bool close = c.Input.Is("Close") || c.Input.Is("CLose");
                bool enterEnd = (!arcs && c.Input.IsNone) || (arcs && c.Input.Is("Endpoint of arc"));

                if (enterEnd)
                {
                    if (requireThreeVertices)
                    {
                        if (points.Count == 1)
                        {
                            points.Clear();
                            bulges.Clear();
                        }
                        else if (points.Count < 3)
                        {
                            c.Write(CadTexts.Get("cmd.draw-polyline.clip-polyline-must-have-at-least"));
                            points.Clear();
                            bulges.Clear();
                        }
                        else if (arcs)
                        {
                            GeoVector2 closing = points[0] - last;

                            if (closing.Length > c.Session.Tolerance.EqualPoint)
                            {
                                double closingSweep = SweepLeaving(c.Session.Tolerance, along, closing);

                                if (!NoArc(c, closingSweep) && Math.Abs(closingSweep) > AngleEpsilon)
                                {
                                    bulges[bulges.Count - 1] = Math.Tan(closingSweep / 4.0);
                                }
                            }
                        }
                    }

                    yield break;
                }

                bool fromLength = false;
                GeoPoint2 next;
                double sweep = 0.0;

                if (close || c.Input.IsPoint)
                {
                    next = close ? points[0] : c.Input.Point;

                    if (arcs)
                    {
                        sweep = SweepLeaving(c.Session.Tolerance, c.Input.Control ? along * -1.0 : along, next - last);
                    }
                }
                else if (!arcs && c.Input.Is("Length"))
                {
                    CadPrompt lengthPrompt = CadPrompt.ForDistance(
                        CadTexts.Get("cmd.draw-polyline.specify-length-of-line"),
                        last
                    );
                    yield return preview
                        ? lengthPrompt.Previewing(
                            CadPreview.MakingOne(c, input => Band(last + along * input.Number, 0.0), true)
                        )
                        : lengthPrompt;

                    if (c.Input.Kind != CadInputKind.Number)
                    {
                        continue;
                    }

                    next = last + along * c.Input.Number;
                    fromLength = true;
                }
                else if (arcs && !c.Input.IsNone)
                {
                    var end = new PlineArcEnd();

                    foreach (CadPrompt prompt in PlineArc(c, c.Input.Text, last, along, end, plain))
                    {
                        yield return prompt;
                    }

                    if (!end.Done)
                    {
                        continue;
                    }

                    next = end.End;
                    sweep = end.Sweep;
                }
                else
                {
                    continue;
                }

                GeoVector2 span = next - last;

                if (arcs && NoArc(c, sweep))
                {
                    continue;
                }

                if (close)
                {
                    if (requireThreeVertices && points.Count < 3)
                    {
                        c.Write(CadTexts.Get("cmd.draw-polyline.clip-polyline-must-have-at-least"));
                        points.Clear();
                        bulges.Clear();
                        yield break;
                    }

                    if (span.Length <= c.Session.Tolerance.EqualPoint)
                    {
                        bulges[bulges.Count - 1] = 0.0;
                        onClosed?.Invoke();
                        yield break;
                    }

                    if (arcs && Math.Abs(sweep) <= AngleEpsilon)
                    {
                        c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                        continue;
                    }

                    bulges[bulges.Count - 1] = Math.Tan(sweep / 4.0);
                    onClosed?.Invoke();
                    yield break;
                }

                // An arc segment ending at the last point or straight ahead along its leaving tangent has no arc: AutoCAD says
                // "*Invalid*". A line segment of no length (clicked or Length 0) is kept and resets the leaving tangent to +X.
                if (span.Length <= c.Session.Tolerance.EqualPoint || (arcs && Math.Abs(sweep) <= AngleEpsilon))
                {
                    if (arcs)
                    {
                        c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                    }
                    else
                    {
                        points.Add(next);
                        bulges.Add(0.0);
                        tangents.Add(new GeoVector2(1.0, 0.0));

                        if (fromLength)
                        {
                            c.Session.SetLastPoint(P3(next, elevation));
                        }
                    }

                    continue;
                }

                bulges[bulges.Count - 1] = Math.Tan(sweep / 4.0);
                points.Add(next);
                bulges.Add(0.0);
                tangents.Add(LeavingTangent(span, arcs, sweep));

                if (fromLength)
                {
                    c.Session.SetLastPoint(P3(next, elevation));
                }
            }
        }

        /// <summary>
        /// The sweep of the arc that leaves a point a way and ends along a chord from it: twice the angle between the two. NaN
        /// where the chord runs straight back along the way, within the point tolerance across it (a way along +X and a chord
        /// from 0, 0 to -10, 0), which no arc leaves by: its sweep would be a whole turn of an endless radius.
        /// </summary>
        private static double SweepLeaving(Tolerance tolerance, GeoVector2 way, GeoVector2 chord)
        {
            double turn = Math.Atan2(way.X * chord.Y - way.Y * chord.X, Dot(way, chord));
            return Dot(way, chord) < 0.0 && Math.Abs(Math.Sin(turn)) * chord.Length <= tolerance.EqualPoint
                ? double.NaN
                : 2.0 * turn;
        }

        /// <summary>Says "*Invalid*", as AutoCAD 2021 does of an arc segment that has no sweep (<see cref="SweepLeaving"/>), and gives true.</summary>
        private static bool NoArc(CadCommandContext c, double sweep)
        {
            if (!double.IsNaN(sweep))
            {
                return false;
            }

            c.Write(CadTexts.Get("cmd.common.invalid-mark"));
            return true;
        }

        /// <summary>Gives a vertex the widths of the segment leaving it, writing only those that change.</summary>
        private static void SetWidths(DxfPolyline polyline, int index, double start, double end)
        {
            if (polyline.GetStartWidthAt(index) != start)
            {
                polyline.SetStartWidthAt(index, start);
            }

            if (polyline.GetEndWidthAt(index) != end)
            {
                polyline.SetEndWidthAt(index, end);
            }
        }

        /// <summary>
        /// Width or Halfwidth: the starting width offered as the ending width last given, as AutoCAD 2021 offers 4 after
        /// half-widths of 1 and 2 with no segment between, the ending one as the starting one given; PLINEWID takes the ending
        /// width, as AutoCAD keeps it for the next polyline.
        /// </summary>
        private static IEnumerable<CadPrompt> AskWidths(
            CadCommandContext c,
            bool half,
            GeoPoint2 from,
            double[] widths,
            Ref<bool> changed
        )
        {
            double scale = half ? 0.5 : 1.0;
            double current = widths[1];
            yield return CadPrompt
                .ForDistance(
                    half
                        ? CadTexts.Get("cmd.draw-polyline.specify-starting-half-width")
                        : CadTexts.Get("cmd.draw-polyline.specify-starting-width"),
                    from,
                    null,
                    Length(c, current * scale)
                )
                .Refusing(CadTexts.Get("cmd.common.requires-distance-or-second-point"))
                .RefusingNumbers(4);

            if (c.Input.Kind == CadInputKind.Number)
            {
                current = c.Input.Number / scale;
            }
            else if (!c.Input.IsNone)
            {
                yield break;
            }

            yield return CadPrompt
                .ForDistance(
                    half
                        ? CadTexts.Get("cmd.draw-polyline.specify-ending-half-width")
                        : CadTexts.Get("cmd.draw-polyline.specify-ending-width"),
                    from,
                    null,
                    Length(c, current * scale)
                )
                .Refusing(CadTexts.Get("cmd.common.requires-distance-or-second-point"))
                .RefusingNumbers(4);
            double ending = current;

            if (c.Input.Kind == CadInputKind.Number)
            {
                ending = c.Input.Number / scale;
            }
            else if (!c.Input.IsNone)
            {
                yield break;
            }

            widths[0] = current;
            widths[1] = ending;
            changed.Value = true;
            SetHeader(c, "$PLINEWID", c.Database.Plinewid, ending, db => db.Plinewid = ending);
        }

        /// <summary>
        /// Asks PLINE's included angle, refusing zero or multiples of 360 degrees with "Value must be nonzero." and looping,
        /// as AutoCAD 2021 does for both PLINE Arc Angle and PLINE Arc Radius Angle.
        /// </summary>
        private static IEnumerable<CadPrompt> AskPlineIncludedAngle(
            CadCommandContext c,
            GeoPoint2 from,
            Ref<double?> result
        )
        {
            while (true)
            {
                yield return CadPrompt
                    .ForAngle(CadTexts.Get("cmd.draw-polyline.specify-included-angle"), from)
                    .Turning();

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                double sweep = Included(c, c.Input, c.Input.Control);

                if (double.IsNaN(sweep))
                {
                    c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                    continue;
                }

                result.Value = sweep;
                yield break;
            }
        }

        /// <summary>Where an arc segment of PLINE ends and its sweep, counter-clockwise above nought; not done where the command was left.</summary>
        private sealed class PlineArcEnd
        {
            public bool Done;
            public GeoPoint2 End;
            public double Sweep;
        }

        /// <summary>The arc segment of an option of PLINE's arc mode: Angle, CEnter, Direction, Radius or Second pt.</summary>
        private static IEnumerable<CadPrompt> PlineArc(
            CadCommandContext c,
            string option,
            GeoPoint2 from,
            GeoVector2 along,
            PlineArcEnd result,
            double[] widths
        )
        {
            Tolerance tolerance = c.Session.Tolerance;

            // The arc segment of an end and a sweep, as the polyline gets it; none where the end makes none.
            CadPreview Shown(Func<CadInput, GeoPoint2?> end, Func<CadInput, double> turn, bool band = false) =>
                CadPreview.MakingOne(
                    c,
                    input => end(input) is GeoPoint2 to ? PlineSegment(c, from, to, turn(input), widths) : null,
                    band
                );

            switch (option)
            {
                case "Angle":
                {
                    var askedSweep = new Ref<double?>();

                    foreach (CadPrompt prompt in AskPlineIncludedAngle(c, from, askedSweep))
                    {
                        yield return prompt;
                    }

                    if (!askedSweep.Value.HasValue)
                    {
                        yield break;
                    }

                    double sweep = askedSweep.Value.Value;

                    yield return CadPrompt
                        .ForPoint(
                            CadTexts.Format("cmd.draw-polyline.specify-endpoint-of-arc", HoldCtrl),
                            from,
                            new[] { "CEnter", "Radius" }
                        )
                        .Previewing(Shown(input => input.Point, input => sweep));

                    if (c.Input.IsPoint)
                    {
                        Finish(result, c.Input.Point, c.Input.Control ? -sweep : sweep);
                    }
                    else if (c.Input.Is("CEnter"))
                    {
                        yield return CadPrompt
                            .ForPoint(CadTexts.Get("cmd.draw-polyline.specify-center-point-of-arc"), from)
                            .Previewing(Shown(input => Rotated(from, input.Point, sweep), input => sweep, true));

                        if (c.Input.IsPoint)
                        {
                            Finish(result, Rotated(from, c.Input.Point, sweep), sweep);
                        }
                    }
                    else if (c.Input.Is("Radius"))
                    {
                        yield return CadPrompt.ForDistance(CadTexts.Get("cmd.draw-polyline.specify-radius-of-arc"));

                        if (c.Input.Kind != CadInputKind.Number)
                        {
                            yield break;
                        }

                        double radius = Math.Abs(c.Input.Number);
                        double chord = 2.0 * radius * Math.Sin(Math.Abs(sweep) / 2.0);

                        if (!Guard.IsFinite(chord) || chord <= tolerance.EqualPoint)
                        {
                            c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                            yield break;
                        }

                        foreach (CadPrompt prompt in ChordDirection(c, from, along, chord, sweep, result, widths))
                        {
                            yield return prompt;
                        }
                    }

                    yield break;
                }

                case "CEnter":
                {
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.draw-polyline.specify-center-point-of-arc"),
                        from
                    );

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    GeoPoint2 center = c.Input.Point;
                    double radius = (from - center).Length;

                    if (radius <= tolerance.EqualPoint)
                    {
                        c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                        yield break;
                    }

                    double a0 = Math.Atan2(from.Y - center.Y, from.X - center.X);

                    // Counter-clockwise from the start to the way of the end; none for an end at the centre or on the start ray.
                    double Around(GeoPoint2 end) => SweepTo(c, center, a0, end, false);

                    yield return CadPrompt
                        .ForPoint(
                            CadTexts.Format("cmd.draw-polyline.specify-endpoint-of-arc", HoldCtrl),
                            center,
                            new[] { "Angle", "Length" }
                        )
                        .Refusing(CadTexts.Get("cmd.common.2d-point-or-option"))
                        .Previewing(
                            Shown(
                                input => Rotated(from, center, Around(input.Point)),
                                input => Around(input.Point),
                                true
                            )
                        );
                    double sweep;

                    if (c.Input.IsPoint)
                    {
                        sweep = SweepTo(c, center, a0, c.Input.Point, c.Input.Control);

                        if (NoArc(c, sweep))
                        {
                            yield break;
                        }
                    }
                    else if (c.Input.Is("Angle"))
                    {
                        yield return CadPrompt
                            .ForAngle(CadTexts.Format("cmd.draw-polyline.specify-included-angle-2", HoldCtrl), center)
                            .Turning()
                            .Previewing(
                                Shown(
                                    input => Rotated(from, center, Included(c, input, false)),
                                    input => Included(c, input, false),
                                    true
                                )
                            );

                        if (c.Input.Kind != CadInputKind.Number || !IncludedAngle(c, out sweep))
                        {
                            yield break;
                        }
                    }
                    else if (c.Input.Is("Length"))
                    {
                        yield return CadPrompt
                            .ForDistance(CadTexts.Format("cmd.draw-polyline.specify-length-of-chord", HoldCtrl), from)
                            .Previewing(
                                Shown(
                                    input => Rotated(from, center, ChordSweep(c, radius, input.Number, false)),
                                    input => ChordSweep(c, radius, input.Number, false),
                                    true
                                )
                            );
                        sweep = ChordSweep(
                            c,
                            radius,
                            c.Input.Kind == CadInputKind.Number ? c.Input.Number : 0.0,
                            c.Input.Control
                        );

                        if (NoArc(c, sweep))
                        {
                            yield break;
                        }
                    }
                    else
                    {
                        yield break;
                    }

                    Finish(result, Rotated(from, center, sweep), sweep);
                    yield break;
                }

                case "Direction":
                {
                    yield return CadPrompt.ForAngle(
                        CadTexts.Get("cmd.draw-polyline.specify-the-tangent-direction-for-the"),
                        from
                    );

                    if (c.Input.Kind != CadInputKind.Number)
                    {
                        yield break;
                    }

                    double angle = c.Session.Ucs.AngleToWorld(c.Input.Number);
                    var way = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
                    yield return CadPrompt
                        .ForPoint(CadTexts.Format("cmd.draw-polyline.specify-endpoint-of-the-arc", HoldCtrl), from)
                        .Previewing(
                            Shown(input => input.Point, input => SweepLeaving(tolerance, way, input.Point - from))
                        );

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    double turned = SweepLeaving(tolerance, way, c.Input.Point - from);

                    if (!NoArc(c, turned))
                    {
                        Finish(result, c.Input.Point, c.Input.Control ? -turned : turned);
                    }

                    yield break;
                }

                case "Radius":
                {
                    double radius;

                    while (true)
                    {
                        yield return CadPrompt.ForDistance(
                            CadTexts.Get("cmd.draw-polyline.specify-radius-of-arc"),
                            from
                        );

                        if (c.Input.Kind != CadInputKind.Number)
                        {
                            yield break;
                        }

                        if (Math.Abs(c.Input.Number) <= tolerance.EqualPoint)
                        {
                            c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                            continue;
                        }

                        radius = c.Input.Number;
                        break;
                    }

                    // The shorter arc of the radius counter-clockwise, the longer where the radius is below nought; none where the
                    // end lies farther than the diameter or the sweep degenerates.
                    double Bent(GeoPoint2 end) => RadiusSweep(c, (end - from).Length, radius, false);

                    yield return CadPrompt
                        .ForPoint(
                            CadTexts.Format("cmd.draw-polyline.specify-endpoint-of-arc", HoldCtrl),
                            from,
                            new[] { "Angle" }
                        )
                        .Previewing(Shown(input => input.Point, input => Bent(input.Point)));

                    if (c.Input.IsPoint)
                    {
                        double sweep = Bent(c.Input.Point);

                        if (NoArc(c, sweep))
                        {
                            yield break;
                        }

                        Finish(result, c.Input.Point, c.Input.Control ? -sweep : sweep);
                    }
                    else if (c.Input.Is("Angle"))
                    {
                        var askedSweep = new Ref<double?>();

                        foreach (CadPrompt prompt in AskPlineIncludedAngle(c, from, askedSweep))
                        {
                            yield return prompt;
                        }

                        if (!askedSweep.Value.HasValue)
                        {
                            yield break;
                        }

                        double sweep = askedSweep.Value.Value;

                        double chord = 2.0 * Math.Abs(radius) * Math.Sin(Math.Abs(sweep) / 2.0);

                        if (!Guard.IsFinite(chord) || chord <= tolerance.EqualPoint)
                        {
                            c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                            yield break;
                        }

                        foreach (CadPrompt prompt in ChordDirection(c, from, along, chord, sweep, result, widths))
                        {
                            yield return prompt;
                        }
                    }

                    yield break;
                }

                case "Second pt":
                {
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.draw-polyline.specify-second-point-on-arc"),
                        from
                    );

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    GeoPoint2 second = c.Input.Point;

                    // The sweep of the arc through the second point to an end; none where the three lie in a line.
                    double Through(GeoPoint2 end)
                    {
                        if (!CadGrips.CircleThrough(from, second, end, out GeoPoint2 center, out _))
                        {
                            return double.NaN;
                        }

                        double a0 = Math.Atan2(from.Y - center.Y, from.X - center.X);
                        double a1 = Math.Atan2(end.Y - center.Y, end.X - center.X);
                        bool ccw = Cross(end - from, second - from) < 0.0;
                        double turn = ccw ? Turn(a1 - a0) : -Turn(a0 - a1);
                        return
                            !Guard.IsFinite(turn)
                            || Math.Abs(turn) <= AngleEpsilon
                            || Math.Abs(turn) >= 2.0 * Math.PI - AngleEpsilon
                            ? double.NaN
                            : turn;
                    }

                    yield return CadPrompt
                        .ForPoint(CadTexts.Get("cmd.draw-polyline.specify-end-point-of-arc"), second)
                        .Previewing(Shown(input => input.Point, input => Through(input.Point)));

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    GeoPoint2 last = c.Input.Point;
                    double sweep = Through(last);

                    if (double.IsNaN(sweep))
                    {
                        c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                        yield break;
                    }

                    Finish(result, last, sweep);
                    yield break;
                }
            }
        }

        /// <summary>The end of a chord of a length from a point, its direction asked with the way the polyline leaves offered.</summary>
        private static IEnumerable<CadPrompt> ChordDirection(
            CadCommandContext c,
            GeoPoint2 from,
            GeoVector2 along,
            double length,
            double sweep,
            PlineArcEnd result,
            double[] widths
        )
        {
            double leaving = c.Session.Ucs.AngleToUcs(Math.Atan2(along.Y, along.X));
            yield return CadPrompt
                .ForAngle(
                    CadTexts.Format("cmd.draw-polyline.specify-direction-of-chord-for-arc", HoldCtrl),
                    from,
                    null,
                    Counted(c, Turn(leaving))
                )
                .Previewing(
                    CadPreview.MakingOne(
                        c,
                        input =>
                        {
                            double angle = c.Session.Ucs.AngleToWorld(input.Number);
                            return PlineSegment(
                                c,
                                from,
                                from + new GeoVector2(Math.Cos(angle), Math.Sin(angle)) * length,
                                sweep,
                                widths
                            );
                        },
                        true
                    )
                );
            double angle;

            if (c.Input.IsNone)
            {
                angle = leaving;
            }
            else if (c.Input.Kind == CadInputKind.Number)
            {
                angle = c.Input.Number;
            }
            else
            {
                yield break;
            }

            angle = c.Session.Ucs.AngleToWorld(angle);
            Finish(
                result,
                from + new GeoVector2(Math.Cos(angle), Math.Sin(angle)) * length,
                c.Input.Control ? -sweep : sweep
            );
        }

        /// <summary>A point turned about a centre through an angle, counter-clockwise above nought.</summary>
        private static GeoPoint2 Rotated(GeoPoint2 point, GeoPoint2 center, double angle)
        {
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);
            double dx = point.X - center.X;
            double dy = point.Y - center.Y;
            return new GeoPoint2(center.X + dx * cos - dy * sin, center.Y + dx * sin + dy * cos);
        }

        private static void Finish(PlineArcEnd result, GeoPoint2 end, double sweep)
        {
            result.Done = true;
            result.End = end;
            result.Sweep = sweep;
        }
    }
}
