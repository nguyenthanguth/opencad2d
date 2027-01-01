using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// STRETCH and ALIGN as AutoCAD 2021 asks them. STRETCH takes its objects by crossing windows and polygons drawn at its own
    /// "Select objects:", moves the ends and vertices inside them, moves whole what lies wholly inside or was picked by itself,
    /// and keeps an arc's height off its chord. ALIGN moves, turns and, asked, scales objects by one, two or three pairs of points.
    /// </summary>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> Stretch(CadCommandContext c)
        {
            IReadOnlyList<DisplayBox> boxes = Array.Empty<DisplayBox>();
            IReadOnlyList<IReadOnlyList<GeoPoint2>> polygons = Array.Empty<IReadOnlyList<GeoPoint2>>();
            var single = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            // Objects selected before the command are taken whole, as AutoCAD moves them: no window is asked.
            IReadOnlyList<string> before = c.TakePreSelection();
            List<string> selected;

            if (before.Count > 0)
            {
                selected = before.ToList();
                single.UnionWith(before);
            }
            else
            {
                c.Write(CadTexts.Get("cmd.stretch.select-objects-to-stretch-by-crossing"));
                yield return CadPrompt
                    .ForSelection(CadTexts.Get("cmd.common.select-objects"))
                    .WhenFound(c.ReportLocked)
                    .LeavingOutLocked()
                    .OpeningWindowOnMiss()
                    .WithoutGroup();

                if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
                {
                    yield break;
                }

                selected = c.Input.Handles.ToList();
                boxes = c.Input.CrossingBoxes;
                polygons = c.Input.CrossingPolygons;
                single.UnionWith(c.Input.WholeByFirstPick);
            }

            IReadOnlyList<string> handles = c.Unlocked(selected);

            if (handles.Count == 0)
            {
                yield break;
            }

            c.ClearsSelection = true;
            var move = new Ref<GeoVector3?>();
            Func<GeoPoint3, bool> inside = p => InAny(boxes, polygons, p);
            var taken = new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase);

            // The dimensions tied to an object the windows move: one of them follows its object, as it did.
            var tied = new Lazy<HashSet<string>>(() =>
                new HashSet<string>(
                    handles
                        .Select(h => c.Document.FindEntity(h))
                        .Where(e =>
                            !(e is DxfDimension) && (single.Contains(e.Handle) || Held(e, inside).Any(held => held))
                        )
                        .SelectMany(e => CadDimAssociation.Tied(c.Document, e)),
                    StringComparer.OrdinalIgnoreCase
                )
            );

            var overruled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // What a window holds of an object, null for the whole of it. A clipped viewport takes its frame from its boundary and is
            // fitted to it after the edit, as AutoCAD 2021 leaves it: it goes whole where its boundary does, never by points of its
            // own, and stays where it is without its boundary (probed on a pentagon clip).
            bool[] HeldOf(string handle, DxfEntity entity)
            {
                if (entity is DxfViewport clipped && clipped.NonRectClipEntity is DxfEntity border)
                {
                    bool[] its =
                        !taken.Contains(border.Handle) ? new bool[0]
                        : single.Contains(border.Handle) ? null
                        : Held(border, inside);
                    return its == null || (its.Length > 0 && Array.TrueForAll(its, h => h)) ? null : new bool[0];
                }

                if (single.Contains(handle))
                {
                    return null;
                }

                // A tool's GripOverrule gives the stretch points of its objects, and is told even where all of them are taken.
                IReadOnlyList<GeoPoint3> toolPoints = CadObjectOverrules.Current?.StretchPoints(
                    c.Document,
                    entity,
                    () => OwnStretchPoints(entity)
                );

                if (toolPoints != null)
                {
                    overruled.Add(handle);
                    return toolPoints.Select(p => inside(p)).ToArray();
                }

                if (
                    entity is DxfDimension measured
                    && HeldByPoints(measured)
                    && (measured.DimAssoc == null || !tied.Value.Contains(handle))
                )
                {
                    return HoldPoints(measured, inside);
                }

                bool[] held = Held(entity, inside);

                if (entity is DxfRotatedDimension || entity is DxfAlignedDimension)
                {
                    HoldLineAndWords(c.Document, (DxfDimension)entity, held, inside);
                }

                return held;
            }

            // Which objects the displacement moves whole and which it stretches does not change with the cursor: told once. Those
            // moved whole are drawn under the move as MOVE draws them, so that a block reference of 22 000 objects follows the
            // cursor at once; the others are made anew at each cursor point, stretched by the points the windows hold, as
            // AutoCAD 2021 drags them; those of the model that cannot be stretched left out.
            var whole = new List<string>();
            var partial = new List<KeyValuePair<string, bool[]>>();

            foreach (string handle in handles)
            {
                DxfEntity entity = c.Document.FindEntity(handle);
                bool[] held = HeldOf(handle, entity);

                if (held == null || (held.Length > 0 && Array.TrueForAll(held, h => h) && !(entity is DxfHelix)))
                {
                    whole.Add(handle);
                }
                else if (
                    // The drag of an object with a tool's points shows the entity's own stretch, where they are as many.
                    (!overruled.Contains(handle) || held.Length == OwnStretchPoints(entity).Count)
                    && Array.Exists(held, h => h)
                    && c.Document.Owners.GetEditRule(entity) == CadEditRule.Free
                )
                {
                    partial.Add(new KeyValuePair<string, bool[]>(handle, held));
                }
            }

            IEnumerable<DxfEntity> Stretched(GeoVector3 by)
            {
                var copies = new List<DxfEntity>();

                foreach (KeyValuePair<string, bool[]> one in partial)
                {
                    DxfEntity entity = c.Document.FindEntity(one.Key);

                    if (CadMlineEdit.IsMline(entity))
                    {
                        // A multiline stretched is previewed by the lines it would break into, its style read from the drawing.
                        copies.AddRange(StretchedMline((DxfUnknownEntity)entity, one.Value, by));
                        continue;
                    }

                    var copy = (DxfEntity)entity.Clone();
                    StretchPoints(copy, one.Value, by);
                    copies.Add(copy);
                }

                return copies;
            }

            foreach (
                CadPrompt prompt in Displacement(
                    c,
                    move,
                    partial.Count > 0 ? Stretched : (Func<GeoVector3, IEnumerable<DxfEntity>>)null,
                    whole
                )
            )
            {
                yield return prompt;
            }

            if (!move.Value.HasValue)
            {
                yield break;
            }

            GeoVector3 by = move.Value.Value;
            var planned = new List<CadEditRecord>();
            var stretched = new List<KeyValuePair<string, bool[]>>();
            var left = new List<DxfEntity>();
            GeoTransform3 moved = GeoTransform3.Translation(by);

            foreach (string handle in handles)
            {
                DxfEntity entity = c.Document.FindEntity(handle);
                bool[] held = HeldOf(handle, entity);

                if (held != null && held.Length == 0)
                {
                    continue;
                }

                // A helix whose two ends are both in the window is stretched by them, not moved: its centre stays, as in
                // AutoCAD 2021.
                if (
                    !overruled.Contains(handle)
                    && (held == null || (Array.TrueForAll(held, h => h) && !(entity is DxfHelix)))
                )
                {
                    if (!CadBodies.Goes(entity, moved))
                    {
                        left.Add(entity);
                        continue;
                    }

                    planned.Add(
                        new CadEditRecord(CadEditRecordKind.Transformed, handle, "Move", null, Values(by.X, by.Y))
                        {
                            MovedByStretch = true,
                        }
                    );
                    stretched.Add(new KeyValuePair<string, bool[]>(handle, null));
                    continue;
                }

                if (!Array.Exists(held, h => h))
                {
                    continue;
                }

                if (c.Document.Owners.GetEditRule(entity) != CadEditRule.Free)
                {
                    c.Write(
                        CadTexts.Format("cmd.stretch.this-belongs-to-the-model-and", CadOwnerEditGate.Describe(entity))
                    );
                    continue;
                }

                if (CadMlineEdit.IsMline(entity) && !StretchedMline((DxfUnknownEntity)entity, held, by).Any())
                {
                    continue;
                }

                planned.Add(new CadEditRecord(CadEditRecordKind.Reshaped, handle, "STRETCH"));
                stretched.Add(new KeyValuePair<string, bool[]>(handle, held));
            }

            CadBodies.Say(c, left, "moved");

            if (planned.Count == 0)
            {
                yield break;
            }

            c.Apply(planned, s =>
            {
                var shares = new CadPictureShares(s.Database);

                foreach (KeyValuePair<string, bool[]> one in stretched)
                {
                    if (s.IsHandled(one.Key))
                    {
                        continue;
                    }

                    DxfEntity entity = s.Document.FindEntity(one.Key);

                    // A tool's overrule asked for an object before may have erased this one.
                    if (entity == null)
                    {
                        continue;
                    }

                    if (overruled.Contains(one.Key) && CadObjectOverrules.Current is { } overrules)
                    {
                        List<int> indices = Enumerable.Range(0, one.Value.Length).Where(i => one.Value[i]).ToList();
                        DxfDatabase read = s.Document.Database;
                        overrules.Stretch(s, entity, indices, by, (taken, way) =>
                            StretchOwn(CadObjectOverrules.Live(s.Document, read, entity), taken, way)
                        );
                        continue;
                    }

                    if (one.Value == null)
                    {
                        CadSolids.Transform(entity, moved);
                    }
                    else
                    {
                        if (entity is DxfDimension dimension)
                        {
                            OwnPicture(s.Database, dimension, shares: shares);
                            bool[] points = one.Value;
                            bool led = false;
                            AtShownScale(s.Document, dimension, () =>
                            {
                                // A radius or a diameter stretched off its circle is associative no more, as in AutoCAD 2021: the
                                // tie would take its point back to the circle.
                                if (dimension is DxfRadialDimension || dimension is DxfDiametricDimension)
                                {
                                    CadDimAssociation.ReleaseBeforeErase(dimension);
                                }

                                var out1 = LevelWordsOut(dimension, points, by);
                                StretchPoints(dimension, points, by);

                                if (out1 is (double far, double head))
                                {
                                    led = PutOnKnee(dimension, far, head);
                                }

                                if (!HeldByPoints(dimension))
                                {
                                    PushPlacedWords(dimension);
                                }
                            });
                            Redraw(dimension);

                            // Words led out were drawn from where their leader bends; they are recorded where they stand.
                            if (led)
                            {
                                var drawn = dimension.DimBlock?.Where(e => !e.IsErased).ToList();

                                if (drawn != null && RecordedPoint(drawn) is GeoPoint3 recorded)
                                {
                                    dimension.TextPosition = recorded;
                                }
                            }

                            // An arc length whose end was taken has its arc point written as a grip of the end writes it: a third
                            // or two thirds along its own arc, between where the extension lines meet it.
                            if (dimension is DxfArcDimension && (points[0] || points[1]))
                            {
                                SettleDragged(dimension, 0);
                            }

                            // A radius's or a diameter's chord point STRETCH took has its words recorded where they are drawn,
                            // as its grip has.
                            if (
                                !led
                                && (
                                    dimension is DxfRadialDimension && points[0]
                                    || dimension is DxfDiametricDimension && (points[0] || points[1])
                                )
                                && by.Length > GeometryHelper.Tolerance.Default.EqualPoint
                            )
                            {
                                SettleDragged(dimension, 0);
                            }

                            continue;
                        }

                        StretchPoints(entity, one.Value, by);
                    }
                }
            });
        }

        // How far from the centre the level words of a radius or a diameter put outside its circle by hand stand before
        // STRETCH takes its chord point, under DIMTMOVE 0 with level words (DIMTOH on) drawn in the world's plane; null for
        // every other dimension. With it how far off the circle the knee has to stay at least, two arrowheads.
        private static (double Words, double Head)? LevelWordsOut(DxfDimension dimension, bool[] points, GeoVector3 by)
        {
            bool taken =
                dimension is DxfRadialDimension && points[0]
                || dimension is DxfDiametricDimension && (points[0] || points[1]);

            if (
                !taken
                || dimension.UsingDefaultTextPosition
                || by.Length <= GeometryHelper.Tolerance.Default.EqualPoint
                // One drawn in a turned system or seen from below is left to its picture as it was before.
                || !(dimension.Normal.Z > 0.0)
                || Math.Abs(dimension.Normal.X) > GeometryHelper.Tolerance.Default.EqualVector
                || Math.Abs(dimension.Normal.Y) > GeometryHelper.Tolerance.Default.EqualVector
                || Math.Abs(Math.Sin(dimension.HorizontalRotation / 2.0)) > 1E-9
            )
            {
                return null;
            }

            DxfDimStyleTableRecord data = ShownStyle(dimension);

            if (data.Dimtmove != 0 || !data.Dimtoh)
            {
                return null;
            }

            RoundOf(dimension, out GeoPoint2 center, out GeoPoint2 chord);
            double words = (P2(dimension.TextPosition) - center).Length;
            if (!(words > (chord - center).Length))
            {
                return null;
            }

            return (words, 2.0 * data.Dimasz * (data.Dimscale > 0.0 ? data.Dimscale : 1.0));
        }

        // Puts such words, before they are drawn, at nine tenths of how far they stood, along the new radius, and no nearer the
        // circle than two arrowheads, where AutoCAD 2021 bends their leader: a radius of 12 with "R12" 24.67 from its centre has
        // its knee 22.2 out. False, and nothing moved, where the circle is nothing.
        private static bool PutOnKnee(DxfDimension dimension, double words, double head)
        {
            RoundOf(dimension, out GeoPoint2 center, out GeoPoint2 chord);
            double radius = (chord - center).Length;

            if (radius <= GeometryHelper.Tolerance.Default.EqualPoint)
            {
                return false;
            }

            double knee = Math.Max(0.9 * words, radius + head);
            GeoPoint2 at = center + (chord - center) * (knee / radius);
            dimension.TextPosition = new GeoPoint3(at.X, at.Y, dimension.TextPosition.Z);
            return true;
        }

        private static void RoundOf(DxfDimension dimension, out GeoPoint2 center, out GeoPoint2 chord)
        {
            if (dimension is DxfRadialDimension radial)
            {
                center = P2(radial.Center);
                chord = P2(radial.ChordPoint);
                return;
            }

            var diametric = (DxfDiametricDimension)dimension;
            chord = P2(diametric.ChordPoint);
            GeoPoint2 far = P2(diametric.FarChordPoint);
            center = new GeoPoint2((chord.X + far.X) / 2.0, (chord.Y + far.Y) / 2.0);
        }

        /// <summary>
        /// What STRETCH holds of a linear or aligned dimension, as AutoCAD 2021: its two origins (kept as they are), at 2 its
        /// line, held by group 10 or by either of its arrowheads' ends, and at 3 words that were put by hand, held where the
        /// window has their point or the line's. Both at the scale shown.
        /// </summary>
        private static void HoldLineAndWords(
            CadDocument document,
            DxfDimension dimension,
            bool[] held,
            Func<GeoPoint3, bool> inside
        )
        {
            GeoPoint2 first;
            GeoPoint2 second;
            GeoPoint3 line;

            if (dimension is DxfRotatedDimension rotated)
            {
                first = P2(rotated.XLine1Point);
                second = P2(rotated.XLine2Point);
                line = rotated.DimLinePoint;
            }
            else
            {
                var aligned = (DxfAlignedDimension)dimension;
                first = P2(aligned.XLine1Point);
                second = P2(aligned.XLine2Point);
                line = aligned.DimLinePoint;
            }

            ScaleState shown = ShownState(document, dimension);
            line = shown?.Point(10, line) ?? line;
            held[2] = inside(line);

            // The arrowheads' ends and the rest are read only where they can change the answer: a window over thousands of
            // dimensions holds most of them by their lines.
            if (!held[2])
            {
                double angle = LineAngleOf(dimension);
                var along = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
                double oblique = ObliqueOf(dimension);
                held[2] =
                    inside(P3(Foot(first, P2(line), along, oblique)))
                    || inside(P3(Foot(second, P2(line), along, oblique)));
            }

            // A window about the words alone takes them, put by hand or not: under DIMTMOVE 0 they go with their line, under 1
            // and 2 they move by themselves.
            if (shown?.Placed ?? !dimension.UsingDefaultTextPosition)
            {
                held[3] = held[2] && dimension.Dimtmove == 0 || inside(shown?.Words ?? dimension.TextPosition);
            }
            else
            {
                held[3] = held[2] || inside(P3(CadGrips.WordsAt(dimension)));
            }
        }

        /// <summary>
        /// Before the dimensions a turn or a mirror leaves to be drawn anew are drawn: words put by hand are pushed off the
        /// extension lines as AutoCAD 2021 pushes them when it draws one again, and an ordinate's leader is run to them anew,
        /// but not by a mirror, which keeps the leader's end where the mirror puts it.
        /// </summary>
        internal static void SettleTurnedWords(List<DxfDimension> dimensions, bool mirrored)
        {
            foreach (DxfDimension dimension in dimensions)
            {
                if (dimension.UsingDefaultTextPosition || dimension.Annotative == DxfAnnotativeStates.True)
                {
                    continue;
                }

                if (dimension is DxfOrdinateDimension)
                {
                    if (!mirrored)
                    {
                        MoveWords(dimension, P2(dimension.TextPosition));
                    }
                }
                else if (dimension.TextRotation == 0.0)
                {
                    // Words at an angle of their own were pushed when they were turned, and are not pushed again.
                    PushPlacedWords(dimension);
                }
            }
        }

        /// <summary>Words put by hand that STRETCH leaves on or just past an extension line are pushed out as DIMTEDIT pushes them.</summary>
        private static void PushPlacedWords(DxfDimension dimension)
        {
            if (dimension.UsingDefaultTextPosition || dimension.Dimtmove != 0)
            {
                return;
            }

            GeoPoint2 at = P2(dimension.TextPosition);
            GeoPoint2 pushed = OffExtensionLines(dimension, at);

            if ((pushed - at).Length > NearZero)
            {
                dimension.TextPosition = new GeoPoint3(pushed.X, pushed.Y, dimension.TextPosition.Z);
            }
        }

        /// <summary>Whether a point lies inside one of the windows or the polygons of STRETCH.</summary>
        private static bool InAny(
            IReadOnlyList<DisplayBox> boxes,
            IReadOnlyList<IReadOnlyList<GeoPoint2>> polygons,
            GeoPoint3 point
        )
        {
            foreach (DisplayBox box in boxes)
            {
                if (box.Contains(point.X, point.Y))
                {
                    return true;
                }
            }

            foreach (IReadOnlyList<GeoPoint2> ring in polygons)
            {
                bool odd = false;

                for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
                {
                    if (
                        (ring[i].Y > point.Y) != (ring[j].Y > point.Y)
                        && point.X
                            < (ring[j].X - ring[i].X) * (point.Y - ring[i].Y) / (ring[j].Y - ring[i].Y) + ring[i].X
                    )
                    {
                        odd = !odd;
                    }
                }

                if (odd)
                {
                    return true;
                }
            }

            return false;
        }

        // The points STRETCH moves of an entity, in the order Held asks about them.
        internal static IReadOnlyList<GeoPoint3> OwnStretchPoints(DxfEntity entity)
        {
            var points = new List<GeoPoint3>();
            Held(entity, p =>
            {
                points.Add(p);
                return false;
            });
            return points;
        }

        // STRETCH of the points named by their places in OwnStretchPoints: all of them move the entity whole.
        internal static void StretchOwn(DxfEntity entity, IReadOnlyList<int> taken, GeoVector3 by)
        {
            var held = new bool[OwnStretchPoints(entity).Count];

            foreach (int index in taken)
            {
                if (index >= 0 && index < held.Length)
                {
                    held[index] = true;
                }
            }

            if (held.Length > 0 && Array.TrueForAll(held, h => h) && !(entity is DxfHelix))
            {
                CadSolids.Transform(entity, GeoTransform3.Translation(by));
            }
            else
            {
                StretchPoints(entity, held, by);
            }
        }

        /// <summary>
        /// Which points of an entity STRETCH moves, each true where it lies in a window: a line's two ends, a polyline's
        /// vertices, an arc's two ends, a linear dimension's two origins and the point of its line, a viewport's four corners; one point for an entity
        /// moved whole by it (a circle's or an ellipse's centre, the point a text, a block or a point is placed by); for any
        /// other entity one point, true where all of its box lies inside.
        /// </summary>
        private static bool[] Held(DxfEntity entity, Func<GeoPoint3, bool> inside)
        {
            switch (entity)
            {
                case DxfLine line:
                    return new[] { inside(line.StartPoint), inside(line.EndPoint) };
                case DxfPolyline polyline
                    when Math.Abs(Math.Abs(polyline.Normal.Z) - 1.0) <= Tolerance.Default.EqualVector:
                    var vertices = new bool[polyline.NumberOfVertices];

                    for (int i = 0; i < vertices.Length; i++)
                    {
                        vertices[i] = inside(polyline.GetPoint3dAt(i));
                    }

                    return vertices;
                case DxfPolyline2d heavy when Math.Abs(Math.Abs(heavy.Normal.Z) - 1.0) <= Tolerance.Default.EqualVector:
                {
                    List<DxfVertex2d> frame =
                        heavy.PolyType == DxfPoly2dType.SimplePoly ? heavy.ToList() : CadGrips.FrameOf(heavy);
                    var held = new bool[frame.Count];

                    for (int i = 0; i < held.Length; i++)
                    {
                        held[i] = inside(heavy.VertexPosition(frame[i]));
                    }

                    return held;
                }
                case DxfPolyline3d solid:
                    // Every vertex, of a spline-fitted one those of its frame, as AutoCAD 2021 stretches them.
                    return CadGrips.FrameOf(solid).Select(v => inside(v.Position)).ToArray();
                case DxfLeader leader when Math.Abs(Math.Abs(leader.Normal.Z) - 1.0) <= Tolerance.Default.EqualVector:
                {
                    // The vertices of the scale shown; the hook line goes with the last of them.
                    DxfLeader shown = CadAnnotativeLeaders.Shown(leader);
                    bool[] corners = Enumerable
                        .Range(0, shown.NumVertices)
                        .Select(i => inside(shown.VertexAt(i)))
                        .ToArray();

                    if (leader.HasHookLine && corners.Length > 2 && corners[corners.Length - 1])
                    {
                        corners[corners.Length - 2] = true;
                    }

                    return corners;
                }

                case DxfFace face:
                    return Enumerable.Range(0, 4).Select(i => inside(face.GetVertexAt((short)i))).ToArray();
                case DxfPolygonMesh mesh when mesh.PolyMeshType == DxfPolyMeshType.SimpleMesh:
                    // A smoothed mesh is left to its box: AutoCAD 2021 moves no point of it, and takes it whole only.
                    return CadGrips.MeshVertices(mesh).Select(v => inside(CadGrips.PointOf(v))).ToArray();
                case DxfPolyFaceMesh mesh:
                    return CadGrips.MeshVertices(mesh).Select(v => inside(CadGrips.PointOf(v))).ToArray();
                case DxfHelix helix:
                    return CadHelix.Ends(helix).Select(inside).ToArray();
                case DxfSpline spline when !spline.IsNull:
                {
                    return spline.GetGripPoints().Select(inside).ToArray();
                }
                case DxfArc arc when Math.Abs(Math.Abs(arc.Normal.Z) - 1.0) <= Tolerance.Default.EqualVector:
                    return new[] { inside(arc.StartPoint), inside(arc.EndPoint) };
                case DxfCircle circle:
                    return new[] { inside(circle.Center) };
                case DxfEllipse ellipse:
                    return new[] { inside(ellipse.Center) };
                case DxfDBText text:
                    return new[] { inside(text.Position) };
                case DxfMText mtext:
                    return new[] { inside(mtext.Location) };
                case DxfHatch hatch:
                    // AutoCAD 2021 moves a hatch whole where a window holds the centre of its box, all loops together.
                    return HatchCentre(hatch) is GeoPoint3 centre ? new[] { inside(centre) } : new bool[0];
                case DxfBlockReference insert:
                    return new[] { inside(insert.Position) };
                case DxfRotatedDimension rotated:
                    return new[]
                    {
                        inside(rotated.XLine1Point),
                        inside(rotated.XLine2Point),
                        inside(rotated.DimLinePoint),
                        false,
                    };
                case DxfAlignedDimension aligned:
                    return new[]
                    {
                        inside(aligned.XLine1Point),
                        inside(aligned.XLine2Point),
                        inside(aligned.DimLinePoint),
                        false,
                    };
                case DxfDBPoint point:
                    return new[] { inside(point.Position) };
                case DxfViewport frame when frame.NonRectClipEntity == null && !(frame.On && frame.Number == 1):
                {
                    // The four corners of its frame, from the lower left round counter-clockwise, as its grips lie.
                    GeoPoint3[] corners = FrameCorners(frame);
                    return new[] { inside(corners[0]), inside(corners[1]), inside(corners[2]), inside(corners[3]) };
                }

                case DxfUnknownEntity mline when CadMlineEdit.IsMline(mline):
                {
                    IList<GeoPoint3> points = new DxfMlineBuilder(mline).Points;
                    var held = new bool[points.Count];

                    for (int i = 0; i < held.Length; i++)
                    {
                        held[i] = inside(points[i]);
                    }

                    return held;
                }

                case DxfUnknownEntity region
                    when region.DxfName == "REGION" && region.GetRegionShape() is DxfRegionShape shape:
                    // The stretch points of a region are the start of each curve of its loops (the centre of a whole circle or
                    // ellipse); AutoCAD moves the whole region where any one lies in a window, as it moves a circle by its centre.
                    return new[] { shape.Loops.SelectMany(l => l.Curves).Any(curve => inside(StretchPoint(curve))) };
                case DxfUnknownEntity body when CadSolids.Is(body) || body.DxfName == "REGION":
                    // AutoCAD moves the whole body where any of its stretch points lies in a window.
                    return new[] { CadSolids.PointsOf(body).Any(inside) };
                default:
                    GeoAabb3 box;

                    try
                    {
                        box = entity.GeometricExtents;
                    }
                    catch (Exception exception)
                        when (exception is InvalidOperationException || exception is NotSupportedException)
                    {
                        return new bool[0];
                    }

                    if (box.IsEmpty)
                    {
                        return new bool[0];
                    }

                    return new[]
                    {
                        inside(box.Min)
                            && inside(box.Max)
                            && inside(new GeoPoint3(box.Min.X, box.Max.Y, 0.0))
                            && inside(new GeoPoint3(box.Max.X, box.Min.Y, 0.0)),
                    };
            }
        }

        private static GeoPoint3? HatchCentre(DxfHatch hatch)
        {
            GeoAabb3 box;

            try
            {
                box = hatch.GeometricExtents;
            }
            catch (Exception exception)
                when (exception is InvalidOperationException || exception is NotSupportedException)
            {
                return null;
            }

            return box.IsEmpty
                ? (GeoPoint3?)null
                : new GeoPoint3((box.Min.X + box.Max.X) / 2.0, (box.Min.Y + box.Max.Y) / 2.0, box.Min.Z);
        }

        /// <summary>The corners of a viewport's frame, from the lower left round counter-clockwise.</summary>
        private static GeoPoint3[] FrameCorners(DxfViewport frame)
        {
            GeoPoint3 c = frame.CenterPoint;
            double w = frame.Width / 2.0;
            double h = frame.Height / 2.0;
            return new[]
            {
                new GeoPoint3(c.X - w, c.Y - h, 0.0),
                new GeoPoint3(c.X + w, c.Y - h, 0.0),
                new GeoPoint3(c.X + w, c.Y + h, 0.0),
                new GeoPoint3(c.X - w, c.Y + h, 0.0),
            };
        }

        /// <summary>The point of a curve of a region's loop that STRETCH holds: the centre of a whole circle or ellipse, else where the curve starts.</summary>
        private static GeoPoint3 StretchPoint(DxfCurve curve)
        {
            switch (curve)
            {
                case DxfCircle circle:
                    return circle.Center;
                case DxfEllipse ellipse when ellipse.Closed:
                    return ellipse.Center;
                default:
                    return curve.StartPoint;
            }
        }

        /// <summary>The lines a multiline stretched by the vertices held would break into, for the preview; none where two vertices would meet.</summary>
        private static IEnumerable<DxfEntity> StretchedMline(DxfUnknownEntity mline, bool[] held, GeoVector3 by)
        {
            var builder = new DxfMlineBuilder(mline);
            var moves = new Dictionary<int, GeoPoint3>();

            for (int i = 0; i < held.Length; i++)
            {
                if (held[i])
                {
                    GeoPoint3 at = builder.Points[i];
                    moves[i] = new GeoPoint3(at.X + by.X, at.Y + by.Y, at.Z + by.Z);
                }
            }

            builder.MoveVertices(moves);

            try
            {
                return builder.Explode(builder.Build());
            }
            catch (ArgumentException)
            {
                return Array.Empty<DxfEntity>();
            }
        }

        /// <summary>Moves the points STRETCH holds of an entity it stretches: a line's ends, a polyline's vertices, an arc's ends, a linear dimension's points, a multiline's vertices.</summary>
        private static void StretchPoints(DxfEntity entity, bool[] held, GeoVector3 by)
        {
            switch (entity)
            {
                case DxfLine line:
                    if (held[0])
                    {
                        line.StartPoint = new GeoPoint3(
                            line.StartPoint.X + by.X,
                            line.StartPoint.Y + by.Y,
                            line.StartPoint.Z + by.Z
                        );
                    }

                    if (held[1])
                    {
                        line.EndPoint = new GeoPoint3(
                            line.EndPoint.X + by.X,
                            line.EndPoint.Y + by.Y,
                            line.EndPoint.Z + by.Z
                        );
                    }

                    break;
                case DxfPolyline polyline:
                {
                    // In the plane of a polyline whose normal points down, x runs along the world's -x.
                    double across = polyline.Normal.Z < 0.0 ? -by.X : by.X;
                    StretchPolylineChain(
                        polyline.NumberOfVertices,
                        polyline.Closed,
                        held,
                        across,
                        by.Y,
                        polyline.GetPoint2dAt,
                        polyline.SetPointAt,
                        polyline.GetBulgeAt,
                        polyline.SetBulgeAt
                    );
                    break;
                }

                case DxfPolyline2d heavy:
                {
                    double across = heavy.Normal.Z < 0.0 ? -by.X : by.X;

                    if (heavy.PolyType != DxfPoly2dType.SimplePoly)
                    {
                        DxfPoly2dType type = heavy.PolyType;
                        heavy.Straighten();
                        List<DxfVertex2d> frame = heavy.ToList();

                        for (int i = 0; i < held.Length && i < frame.Count; i++)
                        {
                            if (held[i])
                            {
                                GeoPoint3 at = frame[i].Position;
                                frame[i].Position = new GeoPoint3(at.X + across, at.Y + by.Y, at.Z);
                            }
                        }

                        heavy.ConvertToPolyType(type);
                        break;
                    }

                    List<DxfVertex2d> vertices = heavy.ToList();
                    StretchPolylineChain(
                        vertices.Count,
                        heavy.Closed,
                        held,
                        across,
                        by.Y,
                        i => new GeoPoint2(vertices[i].Position.X, vertices[i].Position.Y),
                        (i, p) => vertices[i].Position = new GeoPoint3(p.X, p.Y, vertices[i].Position.Z),
                        i => vertices[i].Bulge,
                        (i, b) => vertices[i].Bulge = b
                    );
                    break;
                }

                case DxfSpline spline:
                    StretchSpline(spline, held, by);
                    break;

                case DxfLeader leader:
                    CadAnnotativeLeaders.Edit(leader, l =>
                    {
                        for (int i = 0; i < held.Length && i < l.NumVertices; i++)
                        {
                            if (held[i])
                            {
                                l.SetVertexAt(i, l.VertexAt(i) + by);
                            }
                        }

                        return true;
                    });
                    break;

                case DxfHelix helix:
                    helix.MoveStretchPointsAt(Enumerable.Range(0, held.Length).Where(i => held[i]).ToArray(), by);
                    break;

                case DxfPolyline3d solid:
                {
                    // Its z moves too, and a spline-fitted one is fitted again about its frame (AutoCAD 2021).
                    DxfPoly3dType type = solid.PolyType;

                    if (type != DxfPoly3dType.SimplePoly)
                    {
                        solid.Straighten();
                    }

                    List<DxfPolylineVertex3d> frame = CadGrips.FrameOf(solid);

                    for (int i = 0; i < held.Length && i < frame.Count; i++)
                    {
                        if (held[i])
                        {
                            frame[i].Position = frame[i].Position + by;
                        }
                    }

                    if (type != DxfPoly3dType.SimplePoly)
                    {
                        solid.ConvertToPolyType(type);
                    }

                    break;
                }

                case DxfFace face:
                    for (short i = 0; i < 4 && i < held.Length; i++)
                    {
                        if (held[i])
                        {
                            face.SetVertexAt(i, face.GetVertexAt(i) + by);
                        }
                    }

                    break;

                case DxfPolygonMesh _:
                case DxfPolyFaceMesh _:
                {
                    List<DxfVertex> points = CadGrips.MeshVertices(entity);

                    for (int i = 0; i < held.Length && i < points.Count; i++)
                    {
                        if (held[i])
                        {
                            CadGrips.Place(points[i], CadGrips.PointOf(points[i]) + by);
                        }
                    }

                    break;
                }

                case DxfDimension measured when HeldByPoints(measured):
                    StretchMeasured(measured, held, new GeoVector2(by.X, by.Y));
                    break;

                case DxfRotatedDimension rotated:
                {
                    double dimLineZ = rotated.DimLinePoint.Z;
                    GeoVector3 step = by;
                    rotated.XLine1Point = held[0] ? rotated.XLine1Point + step : rotated.XLine1Point;
                    rotated.XLine2Point = held[1] ? rotated.XLine2Point + step : rotated.XLine2Point;
                    GeoPoint3 line = held[2] ? rotated.DimLinePoint + step : rotated.DimLinePoint;
                    line = StretchWords(rotated, held, step, line);

                    // The dimension line's point kept where AutoCAD 2021 keeps it, square across from the second origin,
                    // preserving its Z (AutoCAD 2021 keeps group 10 Z unchanged when stretching 14 or 10+14 in 3D).
                    var square = new GeoVector3(-Math.Sin(rotated.Rotation), Math.Cos(rotated.Rotation), 0.0);
                    double off = (line - rotated.XLine2Point).X * square.X + (line - rotated.XLine2Point).Y * square.Y;
                    GeoPoint3 dimLine = rotated.XLine2Point + square * off;
                    rotated.DimLinePoint = new GeoPoint3(dimLine.X, dimLine.Y, dimLineZ);
                    break;
                }

                case DxfAlignedDimension aligned:
                {
                    GeoVector3 oldAlong = aligned.XLine2Point - aligned.XLine1Point;
                    var step = new GeoVector3(by.X, by.Y, 0.0);
                    aligned.XLine1Point = held[0] ? aligned.XLine1Point + step : aligned.XLine1Point;
                    aligned.XLine2Point = held[1] ? aligned.XLine2Point + step : aligned.XLine2Point;
                    GeoPoint3 line = held[2] ? aligned.DimLinePoint + step : aligned.DimLinePoint;
                    line = StretchWords(aligned, held, step, line);

                    // Kept square across from the second origin along the new aligned direction, as AutoCAD 2021 keeps it.
                    GeoVector3 along = aligned.XLine2Point - aligned.XLine1Point;
                    double length = Math.Sqrt(along.X * along.X + along.Y * along.Y);
                    GeoVector3 square;

                    if (length > Tolerance.Default.EqualPoint)
                    {
                        square = new GeoVector3(-along.Y / length, along.X / length, 0.0);
                    }
                    else
                    {
                        double oldLength = Math.Sqrt(oldAlong.X * oldAlong.X + oldAlong.Y * oldAlong.Y);
                        square =
                            oldLength > Tolerance.Default.EqualPoint
                                ? new GeoVector3(-oldAlong.Y / oldLength, oldAlong.X / oldLength, 0.0)
                                : new GeoVector3(0.0, 1.0, 0.0);
                    }

                    double off = (line - aligned.XLine2Point).X * square.X + (line - aligned.XLine2Point).Y * square.Y;
                    aligned.DimLinePoint = aligned.XLine2Point + square * off;
                    break;
                }

                case DxfArc arc:
                {
                    var planar = new GeoVector2(by.X, by.Y);
                    StretchArc(arc, held[0] ? planar : default, held[1] ? planar : default, by.Z);
                    break;
                }
                case DxfViewport frame:
                {
                    // The frame becomes the box of its corners as moved, the model standing still on the sheet (AutoCAD 2021): a
                    // window about one corner, or the two on one side, resizes it; one about all four moves it whole, elsewhere.
                    GeoPoint3[] corners = FrameCorners(frame);
                    double minX = double.MaxValue,
                        minY = double.MaxValue,
                        maxX = double.MinValue,
                        maxY = double.MinValue;

                    for (int i = 0; i < corners.Length; i++)
                    {
                        double x = corners[i].X + (held[i] ? by.X : 0.0);
                        double y = corners[i].Y + (held[i] ? by.Y : 0.0);
                        minX = Math.Min(minX, x);
                        minY = Math.Min(minY, y);
                        maxX = Math.Max(maxX, x);
                        maxY = Math.Max(maxY, y);
                    }

                    double least = Tolerance.Default.EqualPoint;

                    if (maxX - minX > least && maxY - minY > least)
                    {
                        frame.FitFrame(minX, minY, maxX, maxY);
                    }

                    break;
                }
                case DxfUnknownEntity mline when CadMlineEdit.IsMline(mline):
                {
                    // The vertices inside move together, as AutoCAD 2021's MoveVertexAt moves each: cuts kept where a segment keeps its way.
                    var builder = new DxfMlineBuilder(mline);
                    var moves = new Dictionary<int, GeoPoint3>();

                    for (int i = 0; i < held.Length; i++)
                    {
                        if (held[i])
                        {
                            GeoPoint3 at = builder.Points[i];
                            moves[i] = new GeoPoint3(at.X + by.X, at.Y + by.Y, at.Z + by.Z);
                        }
                    }

                    builder.MoveVertices(moves);
                    builder.Rebuild(mline);
                    break;
                }
            }
        }

        /// <summary>
        /// Whether STRETCH takes a dimension by its definition points: an angle, an arc length, a radius, jogged or not, a
        /// diameter or an ordinate seen in plan. A linear or aligned one is held by <see cref="HoldLineAndWords"/>.
        /// </summary>
        private static bool HeldByPoints(DxfDimension dimension) =>
            (
                dimension is DxfPoint3AngularDimension
                || dimension is DxfLineAngularDimension2
                || dimension is DxfRadialDimension
                || dimension is DxfDiametricDimension
                || dimension is DxfOrdinateDimension
                || dimension is DxfArcDimension
                || dimension is DxfRadialDimensionLarge
            )
            && CadGrips.Of(dimension).Count > 0;

        /// <summary>
        /// What STRETCH holds of such a dimension, by its grips (the words the last), as AutoCAD 2021: null where it moves
        /// whole, as a radius or a diameter does with any two of its two points and its words. Words held alone move nothing
        /// but an ordinate's, which take its leader's end with them.
        /// </summary>
        private static bool[] HoldPoints(DxfDimension dimension, Func<GeoPoint3, bool> inside)
        {
            bool[] held = CadGrips
                .Of(dimension)
                .Select(g => inside(new GeoPoint3(g.Point.X, g.Point.Y, 0.0)))
                .ToArray();
            int points = held.Length - 1;
            int taken = held.Take(points).Count(h => h);
            bool round = dimension is DxfRadialDimension || dimension is DxfDiametricDimension;

            // AutoCAD 2021 moves a jogged radius whole where the window holds two of its points, its words among them, and its
            // chord point or its drawn centre alone as the grip moves it. Its jog and its words alone are left where they are.
            if (dimension is DxfRadialDimensionLarge)
            {
                return held.Count(h => h) > 1 ? null : new[] { held[0], held[1], false, false };
            }

            // AutoCAD 2021 takes an arc length by the ends of its arc alone.

            if (dimension is DxfArcDimension arc)
            {
                // The centre has no grip: with it and both ends held the dimension moves whole.
                return held[0] && held[1] && inside(arc.CenterPoint) ? null : new[] { held[0], held[1], false, false };
            }

            if (taken == points || round && held.Count(h => h) > 1)
            {
                return null;
            }

            if (taken == 0 && !(dimension is DxfOrdinateDimension))
            {
                held[points] = false;
            }

            return held;
        }

        /// <summary>
        /// Moves the points of such a dimension that STRETCH holds, each as its grip moves it (a radius's centre keeps the
        /// radius, a chord point goes round the circle). The words of an angle go back to their place, as AutoCAD 2021 puts
        /// them after its points move.
        /// </summary>
        private static void StretchMeasured(DxfDimension dimension, bool[] held, GeoVector2 by)
        {
            IReadOnlyList<CadGrip> grips = CadGrips.Of(dimension);
            int words = grips.Count - 1;
            // A chord point STRETCH moves brings words placed by hand in as its grip does; one moved by nothing does not.
            bool brought =
                (
                    dimension is DxfRadialDimension
                    || dimension is DxfDiametricDimension
                    || dimension is DxfRadialDimensionLarge
                )
                && by.Length > GeometryHelper.Tolerance.Default.EqualPoint;

            for (int i = 0; i < words; i++)
            {
                if (!held[i])
                {
                    continue;
                }

                if (dimension is DxfDiametricDimension diametric && i == 1)
                {
                    // STRETCH takes the far end of a diameter and the near one the same way the other way, unlike a grip: the
                    // circle keeps its middle and changes its radius.
                    var step = new GeoVector3(by.X, by.Y, 0.0);
                    GeoPoint2 was = P2(diametric.ChordPoint);
                    diametric.FarChordPoint = diametric.FarChordPoint + step;
                    diametric.ChordPoint = diametric.ChordPoint - step;

                    if (brought)
                    {
                        GeoPoint2 near = P2(diametric.ChordPoint);
                        GeoPoint2 far = P2(diametric.FarChordPoint);
                        var middle = new GeoPoint2((near.X + far.X) / 2.0, (near.Y + far.Y) / 2.0);
                        CadGrips.TurnWords(dimension, middle, was, near, CadGrips.GripReach);
                    }

                    continue;
                }

                CadGrips.MoveDimensionPoint(dimension, i, grips[i].Point + by, brought);
            }

            // A jogged radius whose drawn centre was taken has its jog halfway from there to its chord point, as AutoCAD 2021
            // puts it.
            if (dimension is DxfRadialDimensionLarge jogged && held[1])
            {
                GeoPoint3 over = jogged.OverrideCenter;
                GeoPoint3 chord = jogged.ChordPoint;
                jogged.JogPoint = new GeoPoint3((over.X + chord.X) / 2.0, (over.Y + chord.Y) / 2.0, jogged.JogPoint.Z);
            }

            if (dimension is DxfOrdinateDimension)
            {
                // Words put by hand stay where they are when the feature moves, and the leader is run to them anew.
                if (held[0] && !held[1] && !held[words] && !dimension.UsingDefaultTextPosition)
                {
                    MoveWords(dimension, P2(dimension.TextPosition));
                }

                // The leader's end (grip 1) takes placed words with it by itself.
                if (held[words] && !held[1])
                {
                    CadGrips.MoveDimensionPoint(dimension, words, grips[words].Point + by);
                }
            }
            else if (
                !(
                    dimension is DxfRadialDimension
                    || dimension is DxfDiametricDimension
                    || dimension is DxfRadialDimensionLarge
                )
            )
            {
                dimension.UsingDefaultTextPosition = true;

                if (dimension is DxfPoint3AngularDimension angle)
                {
                    KeepArcPoint(angle);
                }
                else if (dimension is DxfArcDimension length && held.Take(words).Any(h => h))
                {
                    KeepArcPoint(length);
                }
                else if (dimension is DxfLineAngularDimension2 lines && held.Take(words).Any(h => h))
                {
                    KeepArcPoint(lines);
                }
            }
        }

        /// <summary>
        /// Writes the arc point of an angle whose points STRETCH moved where AutoCAD 2021 writes it: a third of the way
        /// round the angle it measures, the one the point moved to lies in, from that angle's first ray.
        /// </summary>
        private static void KeepArcPoint(DxfPoint3AngularDimension angle)
        {
            GeoPoint2 center = P2(angle.CenterPoint);
            GeoVector2 arc = P2(angle.ArcPoint) - center;
            double Turn(GeoPoint2 to, double from)
            {
                double turn = (Math.Atan2(to.Y - center.Y, to.X - center.X) - from) % (2.0 * Math.PI);
                return turn < 0.0 ? turn + 2.0 * Math.PI : turn;
            }

            double first = Turn(P2(angle.XLine1Point), 0.0);
            double sweep = Turn(P2(angle.XLine2Point), first);

            if (Turn(P2(angle.ArcPoint), first) > sweep)
            {
                first += sweep;
                sweep = 2.0 * Math.PI - sweep;
            }

            double at = first + sweep / 3.0;
            GeoPoint2 point = center + new GeoVector2(Math.Cos(at), Math.Sin(at)) * arc.Length;
            angle.ArcPoint = new GeoPoint3(point.X, point.Y, angle.ArcPoint.Z);
        }

        /// <summary>
        /// Writes the arc point of an arc length whose ends STRETCH moved a third of the way round its arc from the first
        /// end, as far from the centre as it was, as AutoCAD 2021 writes it.
        /// </summary>
        private static void KeepArcPoint(DxfArcDimension length)
        {
            GeoPoint2 center = P2(length.CenterPoint);
            GeoVector2 first = P2(length.XLine1Point) - center;
            GeoVector2 second = P2(length.XLine2Point) - center;
            double from = Math.Atan2(first.Y, first.X);
            double sweep = (Math.Atan2(second.Y, second.X) - from + 4.0 * Math.PI) % (2.0 * Math.PI);
            double at = from + sweep / 3.0;
            double radius = (P2(length.ArcPoint) - center).Length;
            GeoPoint2 point = center + new GeoVector2(Math.Cos(at), Math.Sin(at)) * radius;
            length.ArcPoint = new GeoPoint3(point.X, point.Y, length.ArcPoint.Z);
        }

        /// <summary>
        /// Writes the arc point of a 2-line angle whose lines STRETCH moved where AutoCAD 2021 writes it: a third of the way
        /// round the angle it measures, from the second line: lines at 99 and 261 degrees have it at 153.
        /// </summary>
        private static void KeepArcPoint(DxfLineAngularDimension2 angle)
        {
            GeoPoint2 a = P2(angle.XLine1Start);
            GeoVector2 first = P2(angle.XLine1End) - a;
            GeoPoint2 b = P2(angle.XLine2Start);
            GeoVector2 second = P2(angle.XLine2End) - b;
            double cross = first.X * second.Y - first.Y * second.X;

            if (Math.Abs(cross) <= Tolerance.Default.EqualVector * first.Length * second.Length)
            {
                return;
            }

            GeoPoint2 vertex = a + first * (((b.X - a.X) * second.Y - (b.Y - a.Y) * second.X) / cross);
            GeoVector2 arc = P2(angle.ArcPoint) - vertex;

            // Each line's ray on the arc point's side of the other line: the two the angle holding it lies between.
            double firstSide = (arc.X * second.Y - arc.Y * second.X) / cross;
            double secondSide = (first.X * arc.Y - first.Y * arc.X) / cross;
            GeoVector2 one = firstSide < 0.0 ? -first : first;
            GeoVector2 two = secondSide < 0.0 ? -second : second;
            double from = Math.Atan2(two.Y, two.X);
            double sweep = Math.IEEERemainder(Math.Atan2(one.Y, one.X) - from, 2.0 * Math.PI);
            double at = from + sweep / 3.0;
            GeoPoint2 point = vertex + new GeoVector2(Math.Cos(at), Math.Sin(at)) * arc.Length;
            angle.ArcPoint = new GeoPoint3(point.X, point.Y, angle.ArcPoint.Z);
        }

        /// <summary>
        /// Moves the words of a linear or aligned dimension put by hand with what STRETCH holds of them, and gives the point its
        /// line is to run through: under DIMTMOVE 0 the words, which the line goes with, as AutoCAD 2021 keeps it (a line 40 long
        /// with words put at 8 has its second origin and line end taken 20 on and its words at 28). Under DIMTMOVE 1 and 2 the
        /// words move only where the window holds their own point, and the line stays; words at their default place are then
        /// put by hand, as AutoCAD 2021 writes them.
        /// </summary>
        private static GeoPoint3 StretchWords(DxfDimension dimension, bool[] held, GeoVector3 step, GeoPoint3 line)
        {
            if (dimension.UsingDefaultTextPosition && (held[2] || !held[3]))
            {
                return line;
            }

            bool withLine = dimension.Dimtmove == 0;

            if (dimension.UsingDefaultTextPosition)
            {
                // Words the window holds where the dimension put them are put by hand from now; under DIMTMOVE 0 they take the
                // line with them.
                GeoPoint2 shown = CadGrips.WordsAt(dimension);
                dimension.TextPosition = new GeoPoint3(shown.X, shown.Y, dimension.TextPosition.Z);
                dimension.UsingDefaultTextPosition = false;
            }

            if (held[3])
            {
                GeoPoint3 words = dimension.TextPosition;
                dimension.TextPosition = new GeoPoint3(words.X + step.X, words.Y + step.Y, words.Z);
            }

            return withLine ? dimension.TextPosition : line;
        }

        /// <summary>Moves held vertices of a light or heavy 2D polyline in its OCS and preserves arc sagitta where one end moves.</summary>
        private static void StretchPolylineChain(
            int count,
            bool closed,
            bool[] held,
            double across,
            double dy,
            Func<int, GeoPoint2> getPoint,
            Action<int, GeoPoint2> setPoint,
            Func<int, double> getBulge,
            Action<int, double> setBulge
        )
        {
            var chords = new double[count];

            for (int i = 0; i < count; i++)
            {
                chords[i] = (getPoint((i + 1) % count) - getPoint(i)).Length;
            }

            for (int i = 0; i < held.Length && i < count; i++)
            {
                if (held[i])
                {
                    GeoPoint2 at = getPoint(i);
                    setPoint(i, new GeoPoint2(at.X + across, at.Y + dy));
                }
            }

            // An arc with one end moved keeps its height off its chord, as AutoCAD 2021 stretches one: the half
            // circle from (100, 200) to (100, 300) whose end goes to (100, 320) takes a bulge of 100 / 120.
            for (int i = 0; i < (closed ? count : count - 1); i++)
            {
                double bulge = getBulge(i);

                if (bulge == 0.0 || held[i] == held[(i + 1) % count])
                {
                    continue;
                }

                double chord = (getPoint((i + 1) % count) - getPoint(i)).Length;

                if (chord <= 1E-12)
                {
                    setBulge(i, 0.0);
                    continue;
                }

                double scaled = bulge * chords[i] / chord;
                setBulge(i, double.IsNaN(scaled) || double.IsInfinity(scaled) ? 0.0 : scaled);
            }
        }

        /// <summary>Moves held fit points (atomically refitting) or control points of a spline.</summary>
        private static void StretchSpline(DxfSpline spline, bool[] held, GeoVector3 by)
        {
            // The points held are the grips: of a periodic spline those of one period, moved at once so that its seam holds.
            List<int> taken = Enumerable.Range(0, held.Length).Where(i => held[i]).ToList();

            if (!spline.HasFitData || CadGrips.MovesByTheLibrary(spline, spline.GetGripPoints()))
            {
                try
                {
                    spline.MoveStretchPointsAt(taken, by);
                }
                catch (ArgumentException exception)
                {
                    // The fit points stretched make no spline, as below: it is left as it was.
                    GeometryHelperLog.Debug("STRETCH: spline fit rebuild skipped: " + exception.Message);
                }

                return;
            }

            DxfFitData data = spline.FitData;
            var points = new List<GeoPoint3>(data.GetFitPoints());

            for (int i = 0; i < held.Length && i < points.Count; i++)
            {
                if (held[i])
                {
                    points[i] = points[i] + by;
                }
            }

            // DxfSpline.FitData refuses CustomParameterization; fall back to Chord as DxfSpline.Refit does.
            DxfKnotParameterizationEnum knotParam =
                data.KnotParam == DxfKnotParameterizationEnum.CustomParameterization
                    ? DxfKnotParameterizationEnum.Chord
                    : data.KnotParam;

            try
            {
                spline.FitData = new DxfFitData(points, data.Degree, data.FitTolerance)
                {
                    StartTangent = data.StartTangent,
                    EndTangent = data.EndTangent,
                    TangentsExist = data.TangentsExist,
                    KnotParam = knotParam,
                    Periodic = data.Periodic,
                };
            }
            catch (ArgumentException exception)
            {
                // FitData throws ArgumentException when stretching collapses all fit points to a single point or
                // yields a singular cubic system (e.g. dragging one end of a 2-point fit spline onto the other);
                // leave the spline atomically unchanged instead of half-moved.
                GeometryHelperLog.Debug("STRETCH: spline fit rebuild skipped: " + exception.Message);
            }
        }

        /// <summary>
        /// Moves the ends of an arc, drawing it anew through them in its plane and its sense with the height of its middle off its
        /// chord kept, as AutoCAD 2021 stretches one: the arc of radius 10 from (100, 25) to (90, 35) whose start goes to
        /// (150, 25) keeps 2.929 and takes a radius of 159.37. An arc whose ends would meet moves whole by its start's move.
        /// </summary>
        private static void StretchArc(DxfArc arc, GeoVector2 start, GeoVector2 end, double dz)
        {
            GeoPoint3 from = arc.StartPoint;
            GeoPoint3 to = arc.EndPoint;
            GeoPoint3 middle = arc.GetPointAtParameter((arc.StartParam + arc.EndParam) / 2.0);
            double cx = to.X - from.X,
                cy = to.Y - from.Y;
            double chord = Math.Sqrt(cx * cx + cy * cy);
            var a = new GeoPoint3(from.X + start.X, from.Y + start.Y, from.Z);
            var b = new GeoPoint3(to.X + end.X, to.Y + end.Y, to.Z);
            double nx = b.X - a.X,
                ny = b.Y - a.Y;
            double reach = Math.Sqrt(nx * nx + ny * ny);

            if (!(chord > 0.0) || !(reach > Tolerance.Default.EqualPoint))
            {
                arc.TransformBy(GeoTransform3.Translation(new GeoVector3(start.X, start.Y, dz)));
                return;
            }

            // The height of the middle off the chord, signed to the left of the chord from the start to the end, kept.
            double height =
                ((middle.X - (from.X + to.X) / 2.0) * -cy + (middle.Y - (from.Y + to.Y) / 2.0) * cx) / chord;
            double absHeight = Math.Abs(height);
            double half = reach / 2.0;
            double radius = absHeight > 0.0 ? (half * half + height * height) / (2.0 * absHeight) : double.NaN;
            double lx = -ny / reach,
                ly = nx / reach;
            double off = height - Math.Sign(height) * radius;
            double centreX = (a.X + b.X) / 2.0 + lx * off;
            double centreY = (a.Y + b.Y) / 2.0 + ly * off;

            if (
                !(radius > 0.0)
                || double.IsNaN(radius)
                || double.IsInfinity(radius)
                || double.IsNaN(centreX)
                || double.IsInfinity(centreX)
                || double.IsNaN(centreY)
                || double.IsInfinity(centreY)
            )
            {
                arc.TransformBy(GeoTransform3.Translation(new GeoVector3(start.X, start.Y, dz)));
                return;
            }

            var centre = new GeoPoint2(centreX, centreY);
            double startAngle = Math.Atan2(a.Y - centre.Y, a.X - centre.X);
            double endAngle = Math.Atan2(b.Y - centre.Y, b.X - centre.X);
            arc.Center = new GeoPoint3(centre.X, centre.Y, arc.Center.Z + dz);
            arc.Radius = radius;

            if (arc.Normal.Z < 0.0)
            {
                // About a normal pointing down the plane's x is the world's -x: an angle there is a half turn less the world's.
                arc.StartAngle = Turn(Math.PI - startAngle);
                arc.EndAngle = Turn(Math.PI - endAngle);
            }
            else
            {
                arc.StartAngle = Turn(startAngle);
                arc.EndAngle = Turn(endAngle);
            }
        }

        private static IEnumerable<CadPrompt> Align(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjectsWithEcho(false))
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            yield return CadPrompt
                .ForPoint(CadTexts.Get("cmd.stretch.specify-first-source-point"))
                .Refusing(CadTexts.Get("error.stretch.invalid-input"))
                .RefusingEmpty();

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 p1 = c.Input.Point;

            // The objects moved by the one pair, as they are moved where no second pair is given.
            yield return CadPrompt
                .ForPoint(CadTexts.Get("cmd.stretch.specify-first-destination-point"), p1)
                .Refusing(CadTexts.Get("error.stretch.invalid-input"))
                .RefusingEmpty()
                .Previewing(
                    CadPreview.MovingOne(
                        c,
                        c.Selected,
                        input =>
                            CadPreview.Flat(
                                GeoTransform3.Translation(
                                    new GeoVector3(input.Point.X - p1.X, input.Point.Y - p1.Y, 0.0)
                                )
                            ),
                        true
                    )
                );

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 q1 = c.Input.Point;
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.stretch.specify-second-source-point"));

            if (!c.Input.IsPoint)
            {
                // One pair moves the objects, as MOVE does.
                Transform(
                    c,
                    c.Selected,
                    GeoTransform3.Translation(new GeoVector3(q1.X - p1.X, q1.Y - p1.Y, 0.0)),
                    false,
                    "Move",
                    Values(q1.X - p1.X, q1.Y - p1.Y)
                );
                yield break;
            }

            GeoPoint2 p2 = c.Input.Point;
            double tolerance = c.Session.Tolerance.EqualPoint;

            // The objects moved and turned by the two pairs, as they are where the third is not given and they are not scaled.
            yield return CadPrompt
                .ForPoint(CadTexts.Get("cmd.stretch.specify-second-destination-point"), p2)
                .Refusing(CadTexts.Get("error.stretch.invalid-input"))
                .RefusingEmpty()
                .Previewing(
                    CadPreview.MovingOne(
                        c,
                        c.Selected,
                        input =>
                            (p2 - p1).Length > tolerance && (input.Point - q1).Length > tolerance
                                ? CadPreview.Flat(Aligned(p1, q1, p2, input.Point))
                                : (Affine2?)null,
                        true
                    )
                );

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 q2 = c.Input.Point;

            if ((p2 - p1).Length <= tolerance || (q2 - q1).Length <= tolerance)
            {
                c.Write(CadTexts.Get("cmd.stretch.the-source-and-destination-points-of"));
                yield break;
            }

            GeoTransform3 moved = Aligned(p1, q1, p2, q2);
            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.stretch.specify-third-source-point-or"),
                null,
                null,
                "continue"
            );

            if (c.Input.IsPoint)
            {
                GeoPoint2 p3 = c.Input.Point;
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.stretch.specify-third-destination-point"), p3)
                    .Refusing(CadTexts.Get("error.stretch.invalid-input"))
                    .RefusingEmpty();

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 q3 = c.Input.Point;
                double sourceDist = Cross(p2 - p1, p3 - p1) / (p2 - p1).Length;
                double targetDist = Cross(q2 - q1, q3 - q1) / (q2 - q1).Length;

                // Three pairs in the plan turn the objects over the line of the first two where the third lies across it.
                if (
                    Math.Abs(sourceDist) > tolerance
                    && Math.Abs(targetDist) > tolerance
                    && sourceDist * targetDist < 0.0
                )
                {
                    GeoVector2 axis = q2 - q1;
                    moved =
                        GeoTransform3.RotationAxis(P3(q1), new GeoVector3(axis.X, axis.Y, 0.0).Normalize(), Math.PI)
                        * moved;
                }
            }
            else if (c.Input.IsNone)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.stretch.scale-objects-based-on-alignment-points"),
                    new[] { "Yes", "No" },
                    "N"
                );

                if (c.Input.Is("Yes"))
                {
                    moved = GeoTransform3.Scaling(P3(q1), (q2 - q1).Length / (p2 - p1).Length) * moved;
                }
            }
            else
            {
                yield break;
            }

            var free = new List<string>();

            foreach (string handle in c.Selected)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (c.Document.Owners.GetEditRule(entity) != CadEditRule.Free)
                {
                    c.Write(
                        CadTexts.Format(
                            "cmd.stretch.this-belongs-to-the-model-and-2",
                            CadOwnerEditGate.Describe(entity)
                        )
                    );
                    continue;
                }

                free.Add(handle);
            }

            if (free.Count > 0)
            {
                Transform(c, free, moved, false, "Align");
            }
        }

        /// <summary>The move ALIGN makes of two pairs of points: the first source onto the first destination, then turned about it so that the line of the sources lies along the line of the destinations.</summary>
        private static GeoTransform3 Aligned(GeoPoint2 p1, GeoPoint2 q1, GeoPoint2 p2, GeoPoint2 q2)
        {
            double turn = Math.Atan2((q2 - q1).Y, (q2 - q1).X) - Math.Atan2((p2 - p1).Y, (p2 - p1).X);
            return GeoTransform3.RotationAxis(P3(q1), Up, turn)
                * GeoTransform3.Translation(new GeoVector3(q1.X - p1.X, q1.Y - p1.Y, 0.0));
        }
    }
}
