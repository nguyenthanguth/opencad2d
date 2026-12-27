using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Export;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// A LEADER and its annotation (an MTEXT, a TOLERANCE or an INSERT), as AutoCAD 2021 keeps them: the annotation changed,
    /// the end of the leader and its hook line are made again from it, in the same undo step, the arrow and the vertices
    /// between staying; the annotation erased, the leader points to none (73 = 3, no 340) and loses its hook line. The leaders
    /// are found among the reactors of what was changed, where AutoCAD and the library list them.
    /// </summary>
    internal static class CadLeaderNotes
    {
        /// <summary>
        /// Follows the annotations an edit changed or erased: a leader erased with its annotation is left as it was. A leader
        /// edited alone stays where it is put until its annotation is next changed, as AutoCAD 2021 leaves it.
        /// </summary>
        internal static List<CadEditRecord> Follow(
            CadDocument document,
            IReadOnlyList<CadEditRecord> planned,
            IReadOnlyList<CadEditRecord> made
        )
        {
            var followed = new List<CadEditRecord>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (IReadOnlyList<CadEditRecord> records in new[] { planned, made })
            {
                foreach (CadEditRecord record in records)
                {
                    bool erased = record.Kind == CadEditRecordKind.Erased;

                    if (
                        record.Handle == null
                        || !(
                            erased
                            || record.Kind == CadEditRecordKind.Transformed
                            || record.Kind == CadEditRecordKind.Reshaped
                            || record.Kind == CadEditRecordKind.PropertyChanged
                        )
                    )
                    {
                        continue;
                    }

                    DxfEntity note = document.FindKept(record.Handle);

                    if (note == null || note.IsErased != erased || !Annotates(note) || !seen.Add(note.Handle))
                    {
                        continue;
                    }

                    foreach (string reactor in note.GetPersistentReactorIds())
                    {
                        // By the handle its record gives: asking for the annotation walks the drawing, and it reads none now.
                        if (
                            document.FindEntity(reactor) is DxfLeader leader
                            && !leader.IsErased
                            && string.Equals(leader.AnnotationHandle, note.Handle, StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            if (erased)
                            {
                                LetGo(leader);
                            }
                            else if (!Reshape(leader, note))
                            {
                                continue;
                            }

                            followed.Add(
                                new CadEditRecord(CadEditRecordKind.Reshaped, leader.Handle)
                                {
                                    Space = document.FindSpace(leader.Handle)?.Name,
                                }
                            );
                        }
                    }
                }
            }

            return followed;
        }

        /// <summary>
        /// Points a leader to none and takes its hook line out, as AutoCAD 2021 does where the annotation is erased, exploded
        /// or left behind by a copy: the leader through (0, 0), (17.5, 20) and (20, 20) is left through (0, 0) and (20, 20).
        /// </summary>
        private static void LetGo(DxfLeader leader)
        {
            leader.PointToNone();
            var points = Enumerable.Range(0, leader.NumVertices).Select(leader.VertexAt).ToList();

            // A leader of a DWG of AutoCAD's lists no end of its hook line: its flag alone says there is one.
            if (HasHook(leader, points))
            {
                points.RemoveAt(points.Count - 2);
                CadAnnotativeLeaders.SetVertices(leader, points);
            }

            leader.SetMade(false, false, 0.0, 0.0, Horizontal(leader));
        }

        /// <summary>Where an annotation stands: the point it is placed by, its direction and, for words or a frame, its width.</summary>
        private struct Stands
        {
            internal GeoPoint3 Anchor;
            internal GeoVector3 Direction;
            internal double Width;
            internal double Height;

            // 1 where the words run on from the point along the direction, -1 where they end at it, 0 about it.
            internal int Runs;
        }

        /// <summary>The sizes of a leader in the drawing's units at one scale.</summary>
        private struct Sizes
        {
            internal double Gap;
            internal double Arrow;
            internal bool Above;
            internal bool Splined;
        }

        /// <summary>
        /// Makes the end and the hook line of a leader again from its annotation, as AutoCAD 2021 does; true where anything
        /// changed. Words of MTEXT at (20.625, 20) with a gap of 0.625 hold the end at (20, 20) and, with an arrow of 2.5, the
        /// hook from (17.5, 20); moved left of the vertex before, they are held by their right edge and the hook turns about.
        /// </summary>
        internal static bool Reshape(DxfLeader leader, DxfEntity note)
        {
            if (leader.NumVertices < 2)
            {
                return false;
            }

            bool changed = false;
            double ratio = leader.Dimscale > 0.0 ? leader.Dimscale : 1.0;
            List<CadAnnotativeLeaders.ScalePoints> scales = null;
            DxfAnnotationScale shown = null;

            if (CadAnnotativeLeaders.IsSized(leader))
            {
                // Every scale it has: the record holds the default one, and the library writes that context from it.
                scales = CadAnnotativeLeaders.Scales(leader);
                shown = scales.FirstOrDefault(s => s.IsDefault)?.Scale;
                ratio = shown == null ? 1.0 : DisplayBuilder.ScaleRatioOf(shown);
            }

            bool wasLeft = leader.Item.File.ValueOf(leader.Item, 74)?.Trim() == "1";
            var record = Enumerable.Range(0, leader.NumVertices).Select(leader.VertexAt).ToList();
            var core = new List<GeoPoint3>(record);
            bool listed = HasHook(leader, core);

            if (listed)
            {
                core.RemoveAt(core.Count - 2);
            }

            // A leader of a DWG says it has a hook line (75 of 1) and lists no end of it: it is kept so, which the DWG writer
            // keeps and AutoCAD 2021 reads.
            bool implied = !listed && !leader.IsSplined && leader.Item.File.ValueOf(leader.Item, 75)?.Trim() == "1";

            if (!TryStands(note, shown, Horizontal(leader), out Stands stands))
            {
                return false;
            }

            GeoVector3 offset = note is DxfBlockReference ? BlockOffset(leader) : leader.AnnotationOffset;
            List<GeoPoint3> points = Place(
                leader,
                note,
                core,
                wasLeft,
                stands,
                SizesOf(leader, ratio),
                offset,
                out bool left,
                out bool hook
            );
            if (implied && hook)
            {
                points.RemoveAt(points.Count - 2);
            }

            bool moved =
                points.Count != record.Count
                || points.Where((p, i) => p.DistanceTo(record[i]) > Tolerance.Default.EqualPoint).Any();
            double height =
                note is DxfBlockReference ? 0.0
                : note is DxfMText ? stands.Height
                : stands.Width;
            double width =
                note is DxfBlockReference ? 0.0
                : note is DxfMText ? stands.Width
                : stands.Height;
            bool sized =
                Math.Abs(height - leader.AnnoHeight) > Tolerance.Default.EqualPoint
                || Math.Abs(width - leader.AnnoWidth) > Tolerance.Default.EqualPoint;
            GeoVector3 horizontal = stands.Direction;

            if (moved || sized || left != wasLeft || (horizontal - Horizontal(leader)).Length > 1e-9)
            {
                // The words are held by the edge next to the leader once they change sides, as AutoCAD 2021 turns them about.
                if (left != wasLeft && note is DxfMText words)
                {
                    words.Attachment = Turned(words.Attachment, left);
                }

                CadAnnotativeLeaders.SetVertices(leader, points);
                leader.SetMade(hook, left, height, width, horizontal);
                changed = true;
            }

            foreach (
                CadAnnotativeLeaders.ScalePoints scale in scales ?? Enumerable.Empty<CadAnnotativeLeaders.ScalePoints>()
            )
            {
                if (scale.Scale == null || !TryStands(note, scale.Scale, scale.Direction, out Stands at))
                {
                    continue;
                }

                List<GeoPoint3> own = Place(
                    leader,
                    note,
                    scale.Points,
                    scale.Left,
                    at,
                    SizesOf(leader, DisplayBuilder.ScaleRatioOf(scale.Scale)),
                    note is DxfBlockReference ? scale.BlockOffset : scale.Offset,
                    out bool onLeft,
                    out bool hooked
                );

                // The context holds the points without the end of the hook line.
                if (hooked)
                {
                    own.RemoveAt(own.Count - 2);
                }

                bool same =
                    onLeft == scale.Left
                    && (at.Direction - scale.Direction).Length <= 1e-9
                    && own.Count == scale.Points.Count
                    && !own.Where((p, i) => p.DistanceTo(scale.Points[i]) > Tolerance.Default.EqualPoint).Any();

                // The default context is written from the record whatever the library keeps of it now.
                if (!same || (scale.IsDefault && changed))
                {
                    scale.Points = own;
                    scale.Direction = at.Direction;
                    scale.Left = onLeft;
                    CadAnnotativeLeaders.Write(scale);
                    changed = true;
                }
            }

            return changed;
        }

        private static Sizes SizesOf(DxfLeader leader, double ratio) =>
            new Sizes
            {
                Gap = Math.Abs(leader.Dimgap) * ratio,
                Arrow = leader.Dimasz * ratio,
                Above = leader.Dimtad != 0,
                Splined = leader.IsSplined,
            };

        /// <summary>
        /// The vertices of a leader whose annotation stands as given: those before the end as they are, the hook line where the
        /// last segment stands more than 15 degrees off the annotation's direction, and the end.
        /// </summary>
        private static List<GeoPoint3> Place(
            DxfLeader leader,
            DxfEntity note,
            List<GeoPoint3> core,
            bool wasLeft,
            Stands stands,
            Sizes sizes,
            GeoVector3 offset,
            out bool left,
            out bool hook
        )
        {
            GeoVector3 along = stands.Direction;
            GeoVector3 up = leader.Normal.CrossProduct(along);
            GeoPoint3 previous = core[core.Count - 2];
            GeoPoint3 end;

            if (note is DxfBlockReference)
            {
                end = stands.Anchor + offset;
                left = Side(previous.GetVectorTo(end).DotProduct(along), wasLeft);
            }
            else
            {
                GeoPoint3 middle = stands.Anchor + along * (stands.Runs * stands.Width / 2.0);
                left = Side(previous.GetVectorTo(middle).DotProduct(along), wasLeft);

                // A frame is held by its left edge and meets the end with the edge next to it; words keep their point.
                end =
                    note is DxfMText
                        ? stands.Anchor
                            + offset
                            + along * (left ? sizes.Gap : -sizes.Gap)
                            - up * (sizes.Above ? sizes.Gap : 0.0)
                        : stands.Anchor + offset + along * (left ? stands.Width : 0.0);
            }

            var points = new List<GeoPoint3>(core);
            points[points.Count - 1] = end;
            GeoVector3 last = previous.GetVectorTo(end);
            hook =
                !(note is DxfBlockReference)
                && !sizes.Splined
                && sizes.Arrow > Tolerance.Default.EqualPoint
                && Math.Abs(last.DotProduct(up)) > CadCommands.LeaderHookSlope * Math.Abs(last.DotProduct(along));

            if (hook)
            {
                points.Insert(points.Count - 1, end + along * (left ? sizes.Arrow : -sizes.Arrow));
            }

            return points;
        }

        // At the vertex before, the side stays.
        private static bool Side(double along, bool wasLeft) =>
            along < -Tolerance.Default.EqualPoint || (along <= Tolerance.Default.EqualPoint && wasLeft);

        private static DxfAttachmentPoint Turned(DxfAttachmentPoint attachment, bool left)
        {
            int column = ((int)attachment - 1) % 3;
            return left && column == 0 ? (DxfAttachmentPoint)((int)attachment + 2)
                : !left && column == 2 ? (DxfAttachmentPoint)((int)attachment - 2)
                : attachment;
        }

        private static bool TryStands(
            DxfEntity note,
            DxfAnnotationScale scale,
            GeoVector3 horizontal,
            out Stands stands
        )
        {
            stands = default;

            switch (note)
            {
                case DxfMText words:
                {
                    double factor = 1.0;
                    DxfMText at = words;

                    if (scale != null && words.TryFactorAt(scale, true, out factor))
                    {
                        at = DisplayBuilder.MTextAtScale(words, scale, true, factor);
                    }

                    CadMTextLayout layout = CadMTextEdit.LayoutOf(words);
                    stands.Anchor = at.Location;
                    stands.Direction = at.Direction;
                    stands.Width = (layout?.ActualWidth ?? 0.0) * factor;
                    stands.Height = (layout?.ActualHeight ?? 0.0) * factor;
                    int column = ((int)at.Attachment - 1) % 3;
                    stands.Runs =
                        column == 0 ? 1
                        : column == 2 ? -1
                        : 0;
                    break;
                }

                case DxfTolerance frame:
                {
                    CadToleranceFrame laid = CadToleranceFrame.Of(
                        frame,
                        CadDocument.Showing(frame.Item.File.Database).LayoutOf
                    );
                    stands.Anchor = frame.Location;
                    stands.Direction = frame.Direction;
                    stands.Width = laid.Width;
                    stands.Height = laid.Height;
                    stands.Runs = 1;
                    break;
                }

                case DxfBlockReference insert:
                    stands.Anchor = insert.Position;
                    stands.Direction = horizontal;
                    break;

                default:
                    return false;
            }

            if (!(stands.Direction.Length > Tolerance.Default.EqualPoint))
            {
                return false;
            }

            stands.Direction = stands.Direction.Normalize();
            return true;
        }

        /// <summary>Whether the vertex before the end is that of a hook line: along the leader's horizontal.</summary>
        private static bool HasHook(DxfLeader leader, List<GeoPoint3> points)
        {
            if (leader.IsSplined || !leader.HasHookLine || points.Count < 3)
            {
                return false;
            }

            GeoVector3 hook = points[points.Count - 2].GetVectorTo(points[points.Count - 1]);
            return !(hook.CrossProduct(Horizontal(leader)).Length > Tolerance.Default.EqualPoint);
        }

        /// <summary>A leader's horizontal direction (211), the world's X where it has none.</summary>
        private static GeoVector3 Horizontal(DxfLeader leader)
        {
            double Read(int code, double fallback) =>
                Numbers.TryRead(leader.Item.File.ValueOf(leader.Item, code) ?? string.Empty, out double value)
                    ? value
                    : fallback;

            var way = new GeoVector3(Read(211, 1.0), Read(221, 0.0), Read(231, 0.0));
            return way.Length > Tolerance.Default.EqualPoint ? way.Normalize() : new GeoVector3(1.0, 0.0, 0.0);
        }

        /// <summary>The offset of the end from a block annotation's insertion point (212), nought where the record gives none.</summary>
        private static GeoVector3 BlockOffset(DxfLeader leader)
        {
            double Read(int code) =>
                Numbers.TryRead(leader.Item.File.ValueOf(leader.Item, code) ?? string.Empty, out double value)
                    ? value
                    : 0.0;

            return new GeoVector3(Read(212), Read(222), Read(232));
        }

        /// <summary>
        /// Writes the offset of a leader's end from the insertion point of its block annotation (212), as AutoCAD 2021 writes it
        /// for a leader it makes to a block: (-5, 0) for an end at (20, 20) and a block at (25, 20).
        /// </summary>
        internal static void KeepBlockOffset(DxfLeader leader, DxfBlockReference insert)
        {
            GeoVector3 offset = insert.Position.GetVectorTo(leader.VertexAt(leader.NumVertices - 1));
            DxfItem item = leader.Item;
            var groups = item
                .File.TailOf(item, 0)
                .Select(g => new KeyValuePair<int, string>(g.TypeCode, g.Value))
                .Where(g => g.Key != 212 && g.Key != 222 && g.Key != 232)
                .ToList();
            int at = groups.FindIndex(g => g.Key == 213);

            if (at < 0)
            {
                int last = groups.FindLastIndex(g => g.Key == 231 || g.Key == 230 || g.Key == 340);
                at = last < 0 ? groups.Count : last + 1;
            }

            groups.InsertRange(
                at,
                new[]
                {
                    new KeyValuePair<int, string>(212, Numbers.Exact(offset.X)),
                    new KeyValuePair<int, string>(222, Numbers.Exact(offset.Y)),
                    new KeyValuePair<int, string>(232, Numbers.Exact(offset.Z)),
                }
            );
            item.File.ReplaceTail(item, 0, groups);
        }

        /// <summary>
        /// Makes the leaders among mirrored copies follow their mirrored annotations, as AutoCAD 2021 turns a mirrored pair
        /// about.
        /// </summary>
        internal static void FollowCopies(IReadOnlyDictionary<string, DxfEntity> copies)
        {
            foreach (string handle in copies.Keys.OrderBy(h => h, StringComparer.Ordinal))
            {
                if (copies[handle] is DxfLeader copy && copy.Annotation is DxfEntity note)
                {
                    Reshape(copy, note);
                }
            }
        }

        /// <summary>
        /// Ties the leaders among the copies of a set to the copies of their annotations, as AutoCAD 2021's COPY, MIRROR and
        /// ARRAY do, whichever of the two was picked first: a leader copied with its annotation points at the copy of it, which
        /// lists it, and one copied without points at none.
        /// </summary>
        /// <param name="set">Each object copied with its copy, in the order they were copied.</param>
        internal static void TieCopies(IReadOnlyList<KeyValuePair<DxfEntity, DxfEntity>> set)
        {
            Dictionary<string, DxfEntity> copies = null;

            foreach (KeyValuePair<DxfEntity, DxfEntity> one in set)
            {
                if (!(one.Key is DxfLeader original) || !(one.Value is DxfLeader copy))
                {
                    continue;
                }

                string named = original.AnnotationHandle;

                if (named == null)
                {
                    copy.PointToNone();
                    continue;
                }

                if (copies == null)
                {
                    copies = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

                    foreach (KeyValuePair<DxfEntity, DxfEntity> pair in set)
                    {
                        if (pair.Key.Handle != null)
                        {
                            copies[pair.Key.Handle] = pair.Value;
                        }
                    }
                }

                if (copies.TryGetValue(named, out DxfEntity note) && Annotates(note))
                {
                    copy.PointToNone();
                    copy.Annotation = note;
                }
                else
                {
                    // Copied without its annotation: its hook line goes, as where the annotation is erased.
                    LetGo(copy);
                }
            }
        }

        /// <summary>Ties the leaders among the copies a command made of the objects of the drawing, given by handle.</summary>
        internal static void TieCopies(CadEditScope s, IReadOnlyDictionary<string, DxfEntity> copies)
        {
            var set = new List<KeyValuePair<DxfEntity, DxfEntity>>(copies.Count);

            foreach (string handle in copies.Keys.OrderBy(h => h, StringComparer.Ordinal))
            {
                if (s.Document.FindEntity(handle) is DxfEntity original)
                {
                    set.Add(new KeyValuePair<DxfEntity, DxfEntity>(original, copies[handle]));
                }
            }

            TieCopies(set);
        }

        /// <summary>
        /// Points to none the leaders among objects taken out of a block or otherwise made with nothing to say which object is
        /// the copy of their annotation: the handle they carry is that of the original.
        /// </summary>
        internal static void PointToNone(IEnumerable<DxfEntity> pieces)
        {
            foreach (DxfEntity piece in pieces)
            {
                (piece as DxfLeader)?.PointToNone();
            }
        }

        internal static bool Annotates(DxfEntity entity) =>
            entity is DxfMText || entity is DxfTolerance || entity is DxfBlockReference;
    }
}
