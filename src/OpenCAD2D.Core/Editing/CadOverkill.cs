using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// OVERKILL as AutoCAD 2021 does it (probed over its console with -OVERKILL): lines, arcs, circles, points,
    /// lightweight and heavy 2D polylines, and other duplicate-eligible entities (TEXT, ATTDEF, MTEXT, ELLIPSE, SPLINE,
    /// 3DPOLY, INSERT, SOLID, 3DFACE, TRACE, MLINE, dimensions, LEADER, MLEADER, HATCH, TOLERANCE; excluding RAY/XLINE)
    /// are compared by their properties and geometry. Exact duplicates leave one survivor (associative objects win over
    /// plain ones, otherwise the later in drawing order stays); lines and arcs on one carrier (straight line or circle)
    /// that lie within another are deleted, and those overlapping in part or meeting end to end are merged; both straight
    /// and bulged arc segments of polylines participate when Optimize polylines is on, joining consecutive same-direction
    /// collinear or co-circular segments in place and resolving against loose lines/arcs/circles and other polylines.
    /// When MaintainAssociativity is on, associative objects and objects tied to associative dimensions, hatches, arrays,
    /// center marks/lines or viewport clips are never erased or altered.
    /// </summary>
    internal static class CadOverkill
    {
        // How far two directions may differ, as the cross product of their unit vectors.
        private const double Parallel = 1E-6;

        /// <summary>One straight or curved piece of the selection: a line, an arc, a circle, or a segment of a polyline.</summary>
        private sealed class Piece
        {
            internal int Order;
            internal int Part;
            internal string Key;
            internal DxfEntity Entity;
            internal Segment Segment;
            internal bool Line;
            internal bool Gone;

            // A line: its ends, its direction canonical (X up, then Y up), and its place along it.
            internal GeoPoint3 A;
            internal GeoPoint3 B;
            internal double Ux;
            internal double Uy;
            internal bool Reversed;

            // An arc or a circle: its centre, radius, start and sweep (counter-clockwise), whether it is a whole circle.
            internal GeoPoint3 Center;
            internal double Radius;
            internal double Sweep;
            internal bool Full;

            // The span on the carrier: along the line, or the start angle and the end angle past it.
            internal double S;
            internal double E;

            internal bool InPolyline => Segment != null;
        }

        /// <summary>One segment of a polyline taken apart: its ends, bulge and widths, and what became of it.</summary>
        private sealed class Segment
        {
            internal Pline Owner;
            internal int Index;
            internal GeoPoint2 A;
            internal GeoPoint2 B;
            internal double Bulge;
            internal double StartWidth;
            internal double EndWidth;
            internal bool Removed;
            internal bool Dropped;
        }

        /// <summary>A polyline taken apart (lightweight LWPOLYLINE or simple heavy 2D POLYLINE).</summary>
        private sealed class Pline
        {
            internal DxfEntity Entity;
            internal List<Segment> Segments = new List<Segment>();
            internal bool Closed;
            internal bool Touched;
            internal double Elevation;
            internal int Order;
            internal string Key;
        }

        /// <summary>A non-linear/non-arc entity that participates in exact-duplicate removal.</summary>
        private sealed class OtherItem
        {
            internal DxfEntity Entity;
            internal string TypeTag;
            internal string Key;
            internal GeoPoint3 Anchor;
            internal int Order;
            internal bool Associative;
        }

        private sealed class Work
        {
            internal CadDocument Document;
            internal DxfDatabase Database;
            internal CadOverkillSettings Settings;
            internal double Half;
            internal int Duplicates;
            internal int Overlaps;
            internal HashSet<string> Associative;
            internal Dictionary<string, bool> BlockExtentsSafe;
            internal List<DxfEntity> Erase = new List<DxfEntity>();
            internal List<DxfEntity> Reshape = new List<DxfEntity>();
            internal List<Action<CadEditScope>> Edits = new List<Action<CadEditScope>>();
            internal List<Pline> Plines = new List<Pline>();

            internal bool IsAssociative(DxfEntity entity) =>
                Associative != null && entity?.Handle != null && Associative.Contains(entity.Handle);
        }

        /// <summary>
        /// Runs OVERKILL over objects of the space shown, one undo step. Objects on locked layers are left as they are.
        /// </summary>
        internal static CadOverkillResult Run(
            CadCommandContext c,
            IReadOnlyList<string> handles,
            CadOverkillSettings settings
        )
        {
            // Esc stops it from here on: nothing is written before the one edit, which takes itself back.
            using CadProgressMeter meter = c.LongWork(CadTexts.Get("cmd.overkill.deleting-duplicate-objects"));
            var chosen = new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase);
            var entities = new List<DxfEntity>();
            HashSet<string> clippedBoundaries = null;

            foreach (DxfEntity entity in c.Space.Block)
            {
                if (entity.IsErased)
                {
                    continue;
                }

                if (entity is DxfViewport vp && vp.NonRectClipEntity != null && vp.NonRectClipEntity.Handle != null)
                {
                    (
                        clippedBoundaries ?? (clippedBoundaries = new HashSet<string>(StringComparer.OrdinalIgnoreCase))
                    ).Add(vp.NonRectClipEntity.Handle);
                }

                if (entity.Handle != null && chosen.Contains(entity.Handle))
                {
                    entities.Add(entity);
                }
            }

            double tol =
                double.IsNaN(settings.Tolerance) || double.IsInfinity(settings.Tolerance)
                    ? 0.0
                    : Math.Max(settings.Tolerance, 0.0);
            var work = new Work
            {
                Document = c.Document,
                Database = c.Document.Database,
                Settings = settings,
                Half = tol / 2.0,
            };
            meter.SetLimit(entities.Count);
            CollectAssociative(entities, clippedBoundaries, work);
            Plan(entities, work);

            var planned = new List<CadEditRecord>();

            foreach (DxfEntity entity in work.Erase)
            {
                planned.Add(new CadEditRecord(CadEditRecordKind.Erased, entity.Handle));
            }

            foreach (DxfEntity entity in work.Reshape)
            {
                planned.Add(new CadEditRecord(CadEditRecordKind.Reshaped, entity.Handle));
            }

            bool erasedAssociativeHatch = false;

            foreach (DxfEntity entity in work.Erase)
            {
                if (entity is DxfHatch hatch && hatch.Associative)
                {
                    erasedAssociativeHatch = true;
                    break;
                }
            }

            List<string> notices = null;

            if (planned.Count > 0 || work.Edits.Count > 0)
            {
                CadEditResult editResult = c.Session.Apply(
                    c.Command.Name,
                    planned,
                    s =>
                    {
                        foreach (Action<CadEditScope> edit in work.Edits)
                        {
                            edit(s);
                        }

                        foreach (DxfEntity entity in work.Erase)
                        {
                            meter.ThrowIfCancelled();
                            entity.Erase();
                        }
                    },
                    deferNotices: true
                );

                // Stopped by Esc: the edit is taken back, and the command ends here as cancelled.
                if (!editResult.Succeeded)
                {
                    meter.Token.ThrowIfCancellationRequested();
                }

                notices = CollectDisassociationNotices(editResult, erasedAssociativeHatch);
            }

            return new CadOverkillResult(work.Duplicates, work.Overlaps, notices);
        }

        private static List<string> CollectDisassociationNotices(CadEditResult editResult, bool erasedAssociativeHatch)
        {
            List<string> notices = null;
            bool hasHatchNotice = false;

            if (editResult.Notices != null)
            {
                foreach (string notice in editResult.Notices)
                {
                    (notices ?? (notices = new List<string>())).Add(notice);

                    if (string.Equals(notice, CadHatchAssociation.DisassociatedNotice, StringComparison.Ordinal))
                    {
                        hasHatchNotice = true;
                    }
                }
            }

            if (erasedAssociativeHatch && !hasHatchNotice)
            {
                (notices ?? (notices = new List<string>())).Add(CadHatchAssociation.DisassociatedNotice);
            }

            return notices;
        }

        private static void CollectAssociative(List<DxfEntity> entities, HashSet<string> clippedBoundaries, Work w)
        {
            foreach (DxfEntity entity in entities)
            {
                if (entity.Handle != null && IsEntityAssociative(w.Database, entity, clippedBoundaries))
                {
                    (w.Associative ?? (w.Associative = new HashSet<string>(StringComparer.OrdinalIgnoreCase))).Add(
                        entity.Handle
                    );
                }
            }
        }

        private static bool IsEntityAssociative(
            DxfDatabase database,
            DxfEntity entity,
            HashSet<string> clippedBoundaries
        )
        {
            if (entity is DxfHatch hatch && hatch.Associative)
            {
                return true;
            }

            if (entity is DxfDimension dimension && dimension.DimAssoc != null)
            {
                return true;
            }

            if (clippedBoundaries != null && clippedBoundaries.Contains(entity.Handle))
            {
                return true;
            }

            IReadOnlyList<string> reactors = entity.GetPersistentReactorIds();

            if (reactors.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < reactors.Count; i++)
            {
                string reactor = reactors[i];

                if (database.TryGetObject(reactor, out DxfDBObject found))
                {
                    if (found is DxfDimAssoc)
                    {
                        return true;
                    }

                    if (found is DxfHatch reactorHatch && !reactorHatch.IsErased && reactorHatch.Associative)
                    {
                        return true;
                    }

                    if (
                        found.Item != null
                        && !found.Item.IsRemoved
                        && (
                            found.Item.Type == "ACDBASSOCDEPENDENCY"
                            || found.Item.Type == "ACDBASSOCGEOMDEPENDENCY"
                            || found.Item.Type == "BREAKDATA"
                        )
                    )
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool Protected(DxfEntity entity, Work w) =>
            w.Settings.MaintainAssociativity && w.IsAssociative(entity);

        private static void Plan(List<DxfEntity> entities, Work w)
        {
            var points = new List<DxfDBPoint>();
            var plines = new List<Pline>();
            var pieces = new List<Piece>();
            var others = new List<OtherItem>();
            int order = 0;
            string zeroWidth = w.Settings.IgnorePolylineWidths ? string.Empty : "|w0,0";

            foreach (DxfEntity entity in entities)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                int at = order++;
                string key = Key(w.Settings, entity);

                switch (entity)
                {
                    case DxfDBPoint point when UpNormal(point.Normal):
                        points.Add(point);
                        break;
                    case DxfLine line:
                        AddLine(pieces, entity, key + zeroWidth, at, 0, line.StartPoint, line.EndPoint, w.Half, null);
                        break;
                    case DxfArc arc when UpNormal(arc.Normal):
                    {
                        double sweep = Turn(arc.EndAngle - arc.StartAngle);

                        if (sweep > 1E-12 && arc.Radius > w.Half)
                        {
                            pieces.Add(
                                Round(
                                    entity,
                                    key + zeroWidth,
                                    at,
                                    arc.Center,
                                    arc.Radius,
                                    Turn(arc.StartAngle),
                                    sweep,
                                    false
                                )
                            );
                        }

                        break;
                    }
                    case DxfCircle circle when UpNormal(circle.Normal) && circle.Radius > w.Half:
                        pieces.Add(
                            Round(entity, key + zeroWidth, at, circle.Center, circle.Radius, 0.0, 2.0 * Math.PI, true)
                        );
                        break;
                    case DxfPolyline polyline when UpNormal(polyline.Normal) && polyline.NumberOfVertices > 1:
                        plines.Add(TakeApart(polyline, at, key));
                        break;
                    case DxfPolyline2d heavy when UpNormal(heavy.Normal) && heavy.PolyType == DxfPoly2dType.SimplePoly:
                    {
                        Pline taken = TakeApart2d(heavy, at, key);

                        if (taken != null)
                        {
                            plines.Add(taken);
                        }

                        break;
                    }
                    default:
                        TryAddOther(others, entity, key, at, w);
                        break;
                }
            }

            ErasePointDuplicates(points, entities, w);
            ErasePolylineDuplicates(plines, w);
            EraseOtherDuplicates(others, w);
            w.Plines.AddRange(plines);

            if (w.Settings.OptimizePolylines)
            {
                foreach (Pline pline in plines)
                {
                    if (pline.Entity == null)
                    {
                        continue;
                    }

                    bool isProtected = Protected(pline.Entity, w);

                    foreach (Segment segment in pline.Segments)
                    {
                        if (segment.Removed)
                        {
                            continue;
                        }

                        double length = segment.A.DistanceTo(segment.B);

                        if (length <= w.Half)
                        {
                            if (!isProtected)
                            {
                                // A vertex repeated: the segment is no part of the shape.
                                segment.Dropped = true;
                                pline.Touched = true;
                                w.Overlaps++;
                            }

                            continue;
                        }

                        string widths = w.Settings.IgnorePolylineWidths
                            ? string.Empty
                            : "|w" + Num(segment.StartWidth) + "," + Num(segment.EndWidth);

                        if (Math.Abs(segment.Bulge) < 1E-12)
                        {
                            AddLine(
                                pieces,
                                pline.Entity,
                                pline.Key + widths,
                                pline.Order,
                                segment.Index,
                                new GeoPoint3(segment.A.X, segment.A.Y, pline.Elevation),
                                new GeoPoint3(segment.B.X, segment.B.Y, pline.Elevation),
                                w.Half,
                                segment
                            );
                        }
                        else
                        {
                            AddPolylineArc(pieces, pline, segment, pline.Key + widths, w.Half);
                        }
                    }
                }
            }

            foreach (List<Piece> carrier in Carriers(pieces.Where(p => p.Line).ToList(), true, w.Half))
            {
                Resolve(carrier, true, w);
            }

            foreach (List<Piece> carrier in Carriers(pieces.Where(p => !p.Line).ToList(), false, w.Half))
            {
                Resolve(carrier, false, w);
            }

            foreach (Pline pline in w.Plines)
            {
                if (pline.Touched)
                {
                    Rebuild(pline, w);
                }
            }
        }

        // ---- properties ----

        private static string Key(CadOverkillSettings settings, DxfEntity e)
        {
            CadOverkillIgnore ignore = settings.Ignore;
            var key = new StringBuilder();

            if ((ignore & CadOverkillIgnore.Layer) == 0)
            {
                key.Append("L:").Append((e.Layer ?? string.Empty).ToUpperInvariant()).Append('|');
            }

            if ((ignore & CadOverkillIgnore.Color) == 0)
            {
                key.Append("C:").Append(e.Color?.ToString()).Append('|');
            }

            if ((ignore & CadOverkillIgnore.Linetype) == 0)
            {
                key.Append("T:").Append((e.Linetype ?? string.Empty).ToUpperInvariant()).Append('|');
            }

            if ((ignore & CadOverkillIgnore.LinetypeScale) == 0)
            {
                key.Append("S:").Append(Num(e.LinetypeScale)).Append('|');
            }

            if ((ignore & CadOverkillIgnore.Lineweight) == 0)
            {
                key.Append("W:").Append((int)e.LineWeight).Append('|');
            }

            if ((ignore & CadOverkillIgnore.Thickness) == 0)
            {
                key.Append("K:").Append(Num(Thickness(e))).Append('|');
            }

            if ((ignore & CadOverkillIgnore.Transparency) == 0)
            {
                DxfTransparency t = e.Transparency;
                key.Append("A:")
                    .Append(
                        t.IsByBlock ? "b"
                        : t.IsByAlpha ? t.Alpha.ToString(CultureInfo.InvariantCulture)
                        : "l"
                    )
                    .Append('|');
            }

            if ((ignore & CadOverkillIgnore.PlotStyle) == 0)
            {
                key.Append("P:").Append(e.Item.File.CommonValueOf(e.Item, 390)?.Trim()).Append('|');
            }

            if ((ignore & CadOverkillIgnore.Material) == 0)
            {
                key.Append("M:").Append(e.Item.File.CommonValueOf(e.Item, 347)?.Trim()).Append('|');
            }

            return key.ToString();
        }

        private static double Thickness(DxfEntity e)
        {
            switch (e)
            {
                case DxfLine line:
                    return line.Thickness;
                case DxfArc arc:
                    return arc.Thickness;
                case DxfCircle circle:
                    return circle.Thickness;
                case DxfPolyline polyline:
                    return polyline.Thickness;
                case DxfPolyline2d heavy:
                    return heavy.Thickness;
                case DxfDBPoint point:
                    return point.Thickness;
                case DxfDBText text:
                    return text.Thickness;
                case DxfSolid solid:
                    return solid.Thickness;
                default:
                    return 0.0;
            }
        }

        private static string Num(double value) =>
            Math.Round(value, 6).ToString("0.######", CultureInfo.InvariantCulture);

        private static bool UpNormal(GeoVector3 normal) =>
            Math.Abs(normal.X) < 1E-9 && Math.Abs(normal.Y) < 1E-9 && normal.Z > 0.0;

        private static double Turn(double angle)
        {
            double whole = 2.0 * Math.PI;
            double a = angle % whole;
            a = a < 0.0 ? a + whole : a;
            return a;
        }

        // ---- pieces ----

        private static void AddLine(
            List<Piece> pieces,
            DxfEntity entity,
            string key,
            int order,
            int part,
            GeoPoint3 a,
            GeoPoint3 b,
            double half,
            Segment segment
        )
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double length = Math.Sqrt(dx * dx + dy * dy);

            if (length <= half || Math.Abs(b.Z - a.Z) > half)
            {
                return;
            }

            double ux = dx / length;
            double uy = dy / length;
            bool reversed = ux < -1E-12 || (Math.Abs(ux) <= 1E-12 && uy < 0.0);

            if (reversed)
            {
                ux = -ux;
                uy = -uy;
            }

            double ta = a.X * ux + a.Y * uy;
            double tb = b.X * ux + b.Y * uy;
            pieces.Add(
                new Piece
                {
                    Line = true,
                    Entity = entity,
                    Key = key,
                    Order = order,
                    Part = part,
                    A = a,
                    B = b,
                    Ux = ux,
                    Uy = uy,
                    Reversed = reversed,
                    S = Math.Min(ta, tb),
                    E = Math.Max(ta, tb),
                    Segment = segment,
                }
            );
        }

        private static Piece Round(
            DxfEntity entity,
            string key,
            int order,
            GeoPoint3 center,
            double radius,
            double start,
            double sweep,
            bool full,
            int part = 0,
            Segment segment = null,
            bool reversed = false
        ) =>
            new Piece
            {
                Entity = entity,
                Key = key,
                Order = order,
                Part = part,
                Segment = segment,
                Reversed = reversed,
                Center = center,
                Radius = radius,
                Sweep = sweep,
                Full = full,
                S = start,
                E = start + sweep,
            };

        private static void AddPolylineArc(List<Piece> pieces, Pline pline, Segment segment, string key, double half)
        {
            GeoArc2 arc;

            try
            {
                arc = GeoArc2.FromBulge(segment.A, segment.B, segment.Bulge);
            }
            catch (Exception)
            {
                return;
            }

            double sweep = Math.Abs(arc.SweptAngle);

            if (
                double.IsNaN(arc.Radius)
                || double.IsInfinity(arc.Radius)
                || arc.Radius <= half
                || sweep <= 1E-12
                || !arc.Center.IsValid
            )
            {
                return;
            }

            bool reversed = arc.SweptAngle < 0.0;
            double start = reversed ? Turn(arc.StartAngle + arc.SweptAngle) : Turn(arc.StartAngle);
            pieces.Add(
                Round(
                    pline.Entity,
                    key,
                    pline.Order,
                    new GeoPoint3(arc.Center.X, arc.Center.Y, pline.Elevation),
                    arc.Radius,
                    start,
                    sweep,
                    false,
                    segment.Index,
                    segment,
                    reversed
                )
            );
        }

        // ---- carriers ----

        /// <summary>Groups the pieces that lie on one carrier, a straight line or a circle; each group by the order of its first piece, the pieces of one in the order of the drawing.</summary>
        private static List<List<Piece>> Carriers(List<Piece> pieces, bool lines, double half)
        {
            int n = pieces.Count;
            var parent = new int[n];

            for (int i = 0; i < n; i++)
            {
                parent[i] = i;
            }

            int Find(int x)
            {
                while (parent[x] != x)
                {
                    parent[x] = parent[parent[x]];
                    x = parent[x];
                }

                return x;
            }

            void Union(int i, int j)
            {
                int ra = Find(i);
                int rb = Find(j);

                if (ra != rb)
                {
                    parent[Math.Max(ra, rb)] = Math.Min(ra, rb);
                }
            }

            double eps = Math.Max(half, 1E-12);

            if (lines)
            {
                var byAngle = new SortedDictionary<long, List<int>>();

                for (int i = 0; i < n; i++)
                {
                    double angle = Math.Atan2(pieces[i].Uy, pieces[i].Ux);
                    long key = (long)Math.Round(angle / Parallel);

                    if (!byAngle.TryGetValue(key, out List<int> bucket))
                    {
                        bucket = new List<int>();
                        byAngle.Add(key, bucket);
                    }

                    bucket.Add(i);
                }

                void SweepLines(List<int> ids, double cx, double cy)
                {
                    var items = new List<(double Lo, double Hi, int Index)>(ids.Count);

                    foreach (int idx in ids)
                    {
                        Piece p = pieces[idx];
                        double da = -p.A.X * cy + p.A.Y * cx;
                        double db = -p.B.X * cy + p.B.Y * cx;
                        items.Add((Math.Min(da, db) - eps, Math.Max(da, db) + eps, idx));
                    }

                    items.Sort(
                        (u, v) =>
                        {
                            int c = u.Lo.CompareTo(v.Lo);
                            return c != 0 ? c : u.Index.CompareTo(v.Index);
                        }
                    );

                    var active = new List<(double Hi, int Index)>();

                    foreach ((double lo, double hi, int idx) in items)
                    {
                        CadProgressMeter.Current?.ThrowIfCancelled();
                        Piece p = pieces[idx];
                        int write = 0;

                        for (int k = 0; k < active.Count; k++)
                        {
                            if (active[k].Hi >= lo)
                            {
                                int j = active[k].Index;

                                if (SameLine(p, pieces[j], half))
                                {
                                    Union(idx, j);
                                }

                                active[write++] = active[k];
                            }
                        }

                        active.RemoveRange(write, active.Count - write);
                        active.Add((hi, idx));
                    }
                }

                var keys = new List<long>(byAngle.Keys);

                foreach (long key in keys)
                {
                    double theta = key * Parallel;
                    double cx = Math.Cos(theta);
                    double cy = Math.Sin(theta);
                    var pool = new List<int>(byAngle[key]);

                    if (byAngle.TryGetValue(key + 1, out List<int> next))
                    {
                        pool.AddRange(next);
                    }

                    if (Math.Abs(cx) <= 4.0 * Parallel)
                    {
                        double turned = theta > 0.0 ? theta - Math.PI : theta + Math.PI;
                        long wrap = (long)Math.Round(turned / Parallel);

                        for (long dw = -1; dw <= 1; dw++)
                        {
                            if (wrap + dw > key && byAngle.TryGetValue(wrap + dw, out List<int> wrapped))
                            {
                                pool.AddRange(wrapped);
                            }
                        }
                    }

                    SweepLines(pool, cx, cy);
                }
            }
            else
            {
                double bin = Math.Max(half * 2.0, 1E-9);
                var cells = new Dictionary<Tuple<long, long, long>, List<int>>();
                var overflow = new List<int>();

                for (int i = 0; i < n; i++)
                {
                    CadProgressMeter.Current?.ThrowIfCancelled();
                    Piece p = pieces[i];

                    if (
                        !TryBucket(p.Center.X, bin, out long a)
                        || !TryBucket(p.Center.Y, bin, out long b)
                        || !TryBucket(p.Radius, bin, out long z)
                    )
                    {
                        foreach (int j in overflow)
                        {
                            if (SameCircle(p, pieces[j], half))
                            {
                                Union(i, j);
                            }
                        }

                        overflow.Add(i);
                        continue;
                    }

                    for (int da = -1; da <= 1; da++)
                    {
                        for (int db = -1; db <= 1; db++)
                        {
                            for (int dz = -1; dz <= 1; dz++)
                            {
                                if (cells.TryGetValue(Tuple.Create(a + da, b + db, z + dz), out List<int> near))
                                {
                                    foreach (int j in near)
                                    {
                                        if (SameCircle(p, pieces[j], half))
                                        {
                                            Union(i, j);
                                        }
                                    }
                                }
                            }
                        }
                    }

                    var own = Tuple.Create(a, b, z);

                    if (!cells.TryGetValue(own, out List<int> list))
                    {
                        list = new List<int>();
                        cells.Add(own, list);
                    }

                    list.Add(i);
                }
            }

            var groups = new List<List<Piece>>();
            var byRoot = new Dictionary<int, List<Piece>>();

            for (int i = 0; i < n; i++)
            {
                int root = Find(i);

                if (!byRoot.TryGetValue(root, out List<Piece> group))
                {
                    group = new List<Piece>();
                    byRoot.Add(root, group);
                    groups.Add(group);
                }

                group.Add(pieces[i]);
            }

            return groups;
        }

        /// <summary>Whether a distance is within the tolerance: below it, or none at all, so that a tolerance of nought still takes the same for the same.</summary>
        private static bool Within(double distance, double half) =>
            Math.Abs(distance) < half || Math.Abs(distance) <= 1E-12;

        private static bool SameLine(Piece a, Piece b, double half)
        {
            double cross = a.Ux * b.Uy - a.Uy * b.Ux;

            return Math.Abs(cross) <= Parallel
                && Within(a.A.Z - b.A.Z, half)
                && Within((b.A.X - a.A.X) * a.Uy - (b.A.Y - a.A.Y) * a.Ux, half)
                && Within((b.B.X - a.A.X) * a.Uy - (b.B.Y - a.A.Y) * a.Ux, half)
                && a.Key == b.Key;
        }

        private static bool SameCircle(Piece a, Piece b, double half) =>
            Within(a.Center.X - b.Center.X, half)
            && Within(a.Center.Y - b.Center.Y, half)
            && Within(a.Center.Z - b.Center.Z, half)
            && Within(a.Radius - b.Radius, half)
            && a.Key == b.Key;

        // ---- spans ----

        /// <summary>The distance in the span's own measure that stands for the tolerance: the length along a line, the angle on a circle.</summary>
        private static double Slack(Piece p, bool lines, double half) => lines ? half : half / p.Radius;

        /// <summary>Whether Y holds X, within the tolerance.</summary>
        private static bool Holds(Piece y, Piece x, bool lines, double half)
        {
            double slack = Slack(y, lines, half);

            if (lines)
            {
                return y.S <= x.S + slack && y.E >= x.E - slack;
            }

            if (y.Full)
            {
                return true;
            }

            if (x.Full)
            {
                return false;
            }

            double whole = 2.0 * Math.PI;
            double d = Turn(x.S - y.S);
            d = d > whole - slack ? d - whole : d;
            return d >= -slack && d + x.Sweep <= y.Sweep + slack;
        }

        private static bool Same(Piece a, Piece b, bool lines, double half) =>
            Holds(a, b, lines, half) && Holds(b, a, lines, half);

        /// <summary>Whether Y wins over X where they lie the same: an associative object over a plain one, a segment of a polyline over a loose object, then the later in the drawing.</summary>
        private static bool Wins(Piece y, Piece x, Work w)
        {
            bool ya = w.IsAssociative(y.Entity);
            bool xa = w.IsAssociative(x.Entity);

            if (ya != xa)
            {
                return ya;
            }

            if (y.InPolyline != x.InPolyline)
            {
                return y.InPolyline;
            }

            return y.Order != x.Order ? y.Order > x.Order : y.Part > x.Part;
        }

        private static bool CanGo(Piece p, Work w) =>
            !Protected(p.Entity, w) && (!p.InPolyline || (!w.Settings.DoNotBreakPolylines && !p.Segment.Dropped));

        // ---- one carrier ----

        private static void Resolve(List<Piece> carrier, bool lines, Work w)
        {
            CadProgressMeter.Current?.Advance(carrier.Count);
            CadProgressMeter.Current?.ThrowIfCancelled();
            double half = w.Half;
            List<Piece> live = carrier.OrderBy(p => p.Order).ThenBy(p => p.Part).ToList();

            if (lines)
            {
                // One direction for the whole carrier, so that the places along it agree to the tolerance.
                double ux = live[0].Ux;
                double uy = live[0].Uy;

                foreach (Piece p in live)
                {
                    double ta = p.A.X * ux + p.A.Y * uy;
                    double tb = p.B.X * ux + p.B.Y * uy;
                    p.Ux = ux;
                    p.Uy = uy;
                    p.Reversed = tb < ta;
                    p.S = Math.Min(ta, tb);
                    p.E = Math.Max(ta, tb);
                }
            }

            // The same: all but the winner of those that lie alike are deleted. A line over a line is a duplicate; with a
            // segment of a polyline in it, an overlap, taken only where overlaps are.
            var lost = new List<Piece>();

            foreach (Piece x in live)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();

                if (Protected(x.Entity, w))
                {
                    continue;
                }

                foreach (Piece y in live)
                {
                    if (ReferenceEquals(x, y) || !Same(x, y, lines, half) || !Wins(y, x, w))
                    {
                        continue;
                    }

                    bool duplicate = !x.InPolyline && !y.InPolyline;

                    if (duplicate || (w.Settings.CombinePartialOverlaps && CanGo(x, w)))
                    {
                        lost.Add(x);
                        Lose(x, w, duplicate);
                    }

                    break;
                }
            }

            foreach (Piece x in lost)
            {
                x.Gone = true;
            }

            live = live.Where(p => !p.Gone).ToList();

            // Within another: deleted, where overlaps are combined.
            if (w.Settings.CombinePartialOverlaps)
            {
                var within = new List<Piece>();

                foreach (Piece x in live)
                {
                    CadProgressMeter.Current?.ThrowIfCancelled();

                    if (!CanGo(x, w))
                    {
                        continue;
                    }

                    if (live.Any(y => !ReferenceEquals(x, y) && Holds(y, x, lines, half) && !Holds(x, y, lines, half)))
                    {
                        within.Add(x);
                    }
                }

                foreach (Piece x in within)
                {
                    x.Gone = true;
                    Lose(x, w, false);
                }

                live = live.Where(p => !p.Gone).ToList();
            }

            if (!w.Settings.CombinePartialOverlaps && !w.Settings.CombineEndToEnd)
            {
                // AutoCAD 2021 still optimizes consecutive collinear straight segments inside each non-protected polyline
                // when Optimize polylines=Yes, even with both Combine options set to No (without printing the overlap count line).
                if (lines && w.Settings.OptimizePolylines)
                {
                    foreach (
                        IGrouping<Pline, Piece> owned in live.Where(p => p.InPolyline && !Protected(p.Entity, w))
                            .GroupBy(p => p.Segment.Owner)
                            .OrderBy(g => g.Key.Order)
                    )
                    {
                        foreach (List<Piece> group in LineGroups(owned.ToList(), w.Half, false, true))
                        {
                            if (group.Count > 1)
                            {
                                TryMergeInPlace(group, true, w);
                            }
                        }
                    }
                }

                return;
            }

            // Made one: those that overlap in part or meet end to end. Protected associative objects are never altered or combined.
            live = live.Where(p => (lines || !p.Full) && !Protected(p.Entity, w)).ToList();
            List<List<Piece>> groups = lines
                ? LineGroups(live, w.Half, w.Settings.CombinePartialOverlaps, w.Settings.CombineEndToEnd)
                : ArcGroups(live, w);

            foreach (List<Piece> group in groups)
            {
                if (group.Count > 1)
                {
                    if (lines)
                    {
                        MergeLines(group, w);
                    }
                    else
                    {
                        MergeArcs(group, w);
                    }
                }
            }
        }

        /// <summary>Deletes a piece that lost: its object erased where it is loose, its segment cut out of its polyline where it is not.</summary>
        private static void Lose(Piece x, Work w, bool duplicate)
        {
            if (duplicate)
            {
                w.Duplicates++;
            }
            else
            {
                w.Overlaps++;
            }

            if (x.InPolyline)
            {
                x.Segment.Removed = true;
                x.Segment.Owner.Touched = true;
            }
            else
            {
                w.Erase.Add(x.Entity);
            }
        }

        private static List<List<Piece>> LineGroups(List<Piece> live, double half, bool partialOverlaps, bool endToEnd)
        {
            var groups = new List<List<Piece>>();
            List<Piece> sorted = live.OrderBy(p => p.S)
                .ThenByDescending(p => p.E)
                .ThenBy(p => p.Order)
                .ThenBy(p => p.Part)
                .ToList();
            List<Piece> current = null;
            double reach = 0.0;

            foreach (Piece p in sorted)
            {
                bool link =
                    current != null
                    && ((partialOverlaps && p.S < reach - half) || (endToEnd && Math.Abs(p.S - reach) <= half));

                if (link)
                {
                    current.Add(p);
                    reach = Math.Max(reach, p.E);
                }
                else
                {
                    current = new List<Piece> { p };
                    groups.Add(current);
                    reach = p.E;
                }
            }

            return groups;
        }

        private static List<List<Piece>> ArcGroups(List<Piece> live, Work w)
        {
            var groups = new List<List<Piece>>();

            if (live.Count == 0)
            {
                return groups;
            }

            double whole = 2.0 * Math.PI;
            double slack = w.Half / live[0].Radius;
            List<Piece> sorted = live.OrderBy(p => p.S)
                .ThenByDescending(p => p.Sweep)
                .ThenBy(p => p.Order)
                .ThenBy(p => p.Part)
                .ToList();
            var reaches = new List<double>();
            List<Piece> current = null;
            double reach = 0.0;

            foreach (Piece p in sorted)
            {
                bool link =
                    current != null
                    && (
                        (w.Settings.CombinePartialOverlaps && p.S < reach - slack)
                        || (w.Settings.CombineEndToEnd && Math.Abs(p.S - reach) <= slack)
                    );

                if (link)
                {
                    current.Add(p);
                    reach = Math.Max(reach, p.S + p.Sweep);
                    reaches[reaches.Count - 1] = reach;
                }
                else
                {
                    current = new List<Piece> { p };
                    groups.Add(current);
                    reach = p.S + p.Sweep;
                    reaches.Add(reach);
                }
            }

            // The last group may run on round to the first or further groups across 0 degrees.
            if (groups.Count > 1)
            {
                List<Piece> tail = groups[groups.Count - 1];
                double last = reaches[reaches.Count - 1];
                bool merged = false;
                int g = 0;

                while (g < groups.Count - 1)
                {
                    double first = groups[g][0].S + whole;
                    bool round =
                        (w.Settings.CombinePartialOverlaps && last > first + slack)
                        || (w.Settings.CombineEndToEnd && Math.Abs(last - first) <= slack);

                    if (round)
                    {
                        tail.AddRange(groups[g]);
                        last = Math.Max(last, reaches[g] + whole);
                        groups.RemoveAt(g);
                        reaches.RemoveAt(g);
                        merged = true;
                    }
                    else
                    {
                        g++;
                    }
                }

                if (merged)
                {
                    // The tail's own start stays its start: the pieces are listed from there with a full tie-break.
                    double origin = tail[0].S;
                    tail.Sort(
                        (p, q) =>
                        {
                            int c = Turn(p.S - origin).CompareTo(Turn(q.S - origin));

                            if (c != 0)
                            {
                                return c;
                            }

                            c = q.Sweep.CompareTo(p.Sweep);

                            if (c != 0)
                            {
                                return c;
                            }

                            c = p.Order.CompareTo(q.Order);
                            return c != 0 ? c : p.Part.CompareTo(q.Part);
                        }
                    );
                }
            }
            else if (groups[0].Count > 1)
            {
                double first = groups[0][0].S + whole;
                double last = reaches[0];
                bool round =
                    (w.Settings.CombinePartialOverlaps && last > first + slack)
                    || (w.Settings.CombineEndToEnd && Math.Abs(last - first) <= slack);

                if (round)
                {
                    // One group that closes on itself: a whole circle.
                    groups[0]
                        .Sort(
                            (p, q) =>
                            {
                                int c = p.S.CompareTo(q.S);

                                if (c != 0)
                                {
                                    return c;
                                }

                                c = q.Sweep.CompareTo(p.Sweep);

                                if (c != 0)
                                {
                                    return c;
                                }

                                c = p.Order.CompareTo(q.Order);
                                return c != 0 ? c : p.Part.CompareTo(q.Part);
                            }
                        );
                }
            }

            return groups;
        }

        /// <summary>Merges consecutive same-direction collinear or co-circular segments of a single polyline in place.</summary>
        private static bool TryMergeInPlace(List<Piece> group, bool lines, Work w)
        {
            if (!group.All(p => p.InPolyline) || group.Select(p => p.Segment.Owner).Distinct().Count() != 1)
            {
                return false;
            }

            List<Piece> inOrder = group.OrderBy(p => p.Segment.Index).ToList();
            Pline owner = inOrder[0].Segment.Owner;

            if (Protected(owner.Entity, w))
            {
                return false;
            }

            bool sameDirection = inOrder.All(p => p.Reversed == inOrder[0].Reversed);
            bool consecutive = sameDirection;

            for (int i = 1; i < inOrder.Count && consecutive; i++)
            {
                // Only segments dropped for being no length may lie between them.
                for (int k = inOrder[i - 1].Segment.Index + 1; k < inOrder[i].Segment.Index; k++)
                {
                    consecutive &= owner.Segments[k].Dropped;
                }

                consecutive &= inOrder[i].Segment.Index > inOrder[i - 1].Segment.Index;
            }

            // On a closed polyline, a collinear/co-circular run may wrap across the seam from the last segment to segment 0;
            // merging across the seam opens the polyline to match AutoCAD 2021 (-OVERKILL writes 70=0 with closing vertex).
            bool seamWrap = false;

            if (!consecutive && sameDirection && owner.Closed)
            {
                int total = owner.Segments.Count;
                int gapIndex = -1;
                int activeGaps = 0;

                for (int i = 0; i < inOrder.Count; i++)
                {
                    int from = inOrder[i].Segment.Index;
                    int to = inOrder[(i + 1) % inOrder.Count].Segment.Index;
                    bool hasActiveBetween = false;

                    for (int k = (from + 1) % total; k != to; k = (k + 1) % total)
                    {
                        if (!owner.Segments[k].Dropped)
                        {
                            hasActiveBetween = true;
                            break;
                        }
                    }

                    if (hasActiveBetween)
                    {
                        activeGaps++;
                        gapIndex = i;
                    }
                }

                if (activeGaps == 1)
                {
                    int runStart = (gapIndex + 1) % inOrder.Count;
                    var rotated = new List<Piece>(inOrder.Count);

                    for (int i = 0; i < inOrder.Count; i++)
                    {
                        rotated.Add(inOrder[(runStart + i) % inOrder.Count]);
                    }

                    inOrder = rotated;
                    consecutive = true;
                    seamWrap = true;
                }
            }

            if (!consecutive)
            {
                return false;
            }

            if (lines)
            {
                Segment head = inOrder[0].Segment;
                head.B = inOrder[inOrder.Count - 1].Segment.B;
                head.EndWidth = inOrder[inOrder.Count - 1].Segment.EndWidth;

                for (int i = 1; i < inOrder.Count; i++)
                {
                    inOrder[i].Segment.Dropped = true;
                }

                if (seamWrap)
                {
                    owner.Closed = false;
                }

                head.Owner.Touched = true;
                w.Overlaps += group.Count - 1;
                return true;
            }

            // Co-circular consecutive arc segments: verify each chains end-to-end and keep combined sweep strictly < 2*pi.
            for (int i = 1; i < inOrder.Count; i++)
            {
                if (!Within(inOrder[i - 1].Segment.B.DistanceTo(inOrder[i].Segment.A), w.Half))
                {
                    return false;
                }
            }

            double whole = 2.0 * Math.PI;
            double mergedSweep = inOrder[0].Sweep;
            int mergeCount = 1;

            for (int i = 1; i < inOrder.Count; i++)
            {
                if (mergedSweep + inOrder[i].Sweep >= whole - 1E-6)
                {
                    break;
                }

                mergedSweep += inOrder[i].Sweep;
                mergeCount++;
            }

            if (mergeCount < 2)
            {
                // Already minimal (e.g., two 180-degree arcs forming a closed circle); nothing to merge or break.
                return true;
            }

            Segment arcHead = inOrder[0].Segment;
            arcHead.B = inOrder[mergeCount - 1].Segment.B;
            arcHead.EndWidth = inOrder[mergeCount - 1].Segment.EndWidth;
            double signedSweep = arcHead.Bulge < 0.0 ? -mergedSweep : mergedSweep;
            arcHead.Bulge = Math.Tan(signedSweep / 4.0);

            for (int i = 1; i < mergeCount; i++)
            {
                inOrder[i].Segment.Dropped = true;
            }

            if (seamWrap && mergeCount == inOrder.Count)
            {
                owner.Closed = false;
            }

            arcHead.Owner.Touched = true;
            w.Overlaps += mergeCount - 1;
            return true;
        }

        private static void MergeLines(List<Piece> group, Work w)
        {
            // A run of consecutive segments of one polyline, in one direction: joined in place, the vertices between them gone.
            if (TryMergeInPlace(group, true, w))
            {
                return;
            }

            List<Piece> loose = group.Where(p => !p.InPolyline).ToList();
            List<Piece> cut = group.Where(p => p.InPolyline).ToList();

            if (cut.Any(p => w.Settings.DoNotBreakPolylines))
            {
                return;
            }

            Piece low = group.OrderBy(p => p.S).ThenByDescending(p => p.Order).ThenByDescending(p => p.Part).First();
            Piece high = group
                .OrderByDescending(p => p.E)
                .ThenByDescending(p => p.Order)
                .ThenByDescending(p => p.Part)
                .First();
            GeoPoint3 start = AtLow(low);
            GeoPoint3 end = AtHigh(high);
            w.Overlaps += group.Count - 1;

            foreach (Piece p in cut)
            {
                p.Segment.Removed = true;
                p.Segment.Owner.Touched = true;
            }

            if (loose.Count > 0)
            {
                Piece survivor = loose.OrderBy(p => w.IsAssociative(p.Entity) ? 1 : 0).ThenBy(p => p.Order).Last();

                foreach (Piece p in loose)
                {
                    if (!ReferenceEquals(p, survivor))
                    {
                        w.Erase.Add(p.Entity);
                    }
                }

                var line = (DxfLine)survivor.Entity;
                w.Reshape.Add(line);
                bool backwards = survivor.Reversed;
                w.Edits.Add(s =>
                {
                    line.StartPoint = backwards ? end : start;
                    line.EndPoint = backwards ? start : end;
                });
                return;
            }

            Piece template = cut.OrderBy(p => p.Order).ThenBy(p => p.Part).Last();
            w.Edits.Add(s =>
            {
                DxfEntity made = s.Append(s.Document.FindSpace(template.Entity.Handle), new DxfLine(start, end));
                CadPropertyMatcher.Apply(s.Database, template.Entity, made, CadMatchProperties.All);
            });
        }

        private static GeoPoint3 AtLow(Piece p) =>
            (p.A.X * p.Ux + p.A.Y * p.Uy) <= (p.B.X * p.Ux + p.B.Y * p.Uy) ? p.A : p.B;

        private static GeoPoint3 AtHigh(Piece p) =>
            (p.A.X * p.Ux + p.A.Y * p.Uy) <= (p.B.X * p.Ux + p.B.Y * p.Uy) ? p.B : p.A;

        private static void MergeArcs(List<Piece> group, Work w)
        {
            if (TryMergeInPlace(group, false, w))
            {
                return;
            }

            List<Piece> loose = group.Where(p => !p.InPolyline).ToList();
            List<Piece> cut = group.Where(p => p.InPolyline).ToList();

            if (cut.Any(p => w.Settings.DoNotBreakPolylines))
            {
                return;
            }

            double whole = 2.0 * Math.PI;
            Piece head = group[0];
            double slack = w.Half / head.Radius;
            double start = head.S;
            double end = start;

            foreach (Piece p in group)
            {
                double from = Turn(p.S - start);
                from = from > whole - slack ? from - whole : from;
                end = Math.Max(end, start + from + p.Sweep);
            }

            bool full = end - start >= whole - slack || group.Any(p => p.Full);
            w.Overlaps += group.Count - 1;

            foreach (Piece p in cut)
            {
                p.Segment.Removed = true;
                p.Segment.Owner.Touched = true;
            }

            if (loose.Count > 0)
            {
                Piece survivor = loose.OrderBy(p => w.IsAssociative(p.Entity) ? 1 : 0).ThenBy(p => p.Order).Last();

                foreach (Piece p in loose)
                {
                    if (!ReferenceEquals(p, survivor))
                    {
                        w.Erase.Add(p.Entity);
                    }
                }

                if (full)
                {
                    if (survivor.Full)
                    {
                        return;
                    }

                    w.Erase.Add(survivor.Entity);
                    GeoPoint3 centre = survivor.Center;
                    double radius = survivor.Radius;
                    DxfEntity source = survivor.Entity;
                    w.Edits.Add(s =>
                    {
                        var circle = new DxfCircle(centre, new GeoVector3(0.0, 0.0, 1.0), radius);
                        s.Append(s.Document.FindSpace(source.Handle), circle);
                        CadPropertyMatcher.Apply(s.Database, source, circle, CadMatchProperties.All);
                    });
                    return;
                }

                var arc = (DxfArc)survivor.Entity;
                w.Reshape.Add(arc);
                double startAngle = Turn(start);
                double endAngle = Turn(end);
                w.Edits.Add(s =>
                {
                    arc.StartAngle = startAngle;
                    arc.EndAngle = endAngle;
                });
                return;
            }

            Piece template = cut.OrderBy(p => p.Order).ThenBy(p => p.Part).Last();
            GeoPoint3 arcCenter = template.Center;
            double arcRadius = template.Radius;
            double newStart = Turn(start);
            double newEnd = Turn(end);
            w.Edits.Add(s =>
            {
                DxfEntity created = full
                    ? (DxfEntity)new DxfCircle(arcCenter, new GeoVector3(0.0, 0.0, 1.0), arcRadius)
                    : new DxfArc(arcCenter, arcRadius, newStart, newEnd);
                DxfEntity made = s.Append(s.Document.FindSpace(template.Entity.Handle), created);
                CadPropertyMatcher.Apply(s.Database, template.Entity, made, CadMatchProperties.All);
            });
        }

        // ---- points ----

        /// <summary>Converts a coordinate to a spatial-hash bucket index, returning false when scaling overflows 64-bit integer range.</summary>
        private static bool TryBucket(double value, double bin, out long bucket)
        {
            double scaled = value / bin;

            if (double.IsNaN(scaled) || double.IsInfinity(scaled) || Math.Abs(scaled) > 4.0E18)
            {
                bucket = 0;
                return false;
            }

            bucket = (long)Math.Round(scaled);
            return true;
        }

        private static void ErasePointDuplicates(List<DxfDBPoint> points, List<DxfEntity> entities, Work w)
        {
            if (points.Count < 2)
            {
                return;
            }

            List<DxfDBPoint> ordered =
                w.Associative != null
                    ? points
                        .Select((p, idx) => (Point: p, Assoc: w.IsAssociative(p) ? 1 : 0, Index: idx))
                        .OrderBy(x => x.Assoc)
                        .ThenBy(x => x.Index)
                        .Select(x => x.Point)
                        .ToList()
                    : points;

            double bin = Math.Max(w.Half * 2.0, 1E-9);
            var cells = new Dictionary<Tuple<long, long, long>, List<DxfDBPoint>>();
            var overflow = new List<DxfDBPoint>();

            // Associative points first, then the last in drawing order stays, so each is compared with those after it.
            for (int i = ordered.Count - 1; i >= 0; i--)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                DxfDBPoint p = ordered[i];
                GeoPoint3 at = p.Position;
                string key = Key(w.Settings, p);
                bool same = false;
                long a = 0,
                    b = 0,
                    z = 0;
                bool bucketed =
                    TryBucket(at.X, bin, out a) && TryBucket(at.Y, bin, out b) && TryBucket(at.Z, bin, out z);

                if (!Protected(p, w))
                {
                    if (bucketed)
                    {
                        for (int da = -1; da <= 1 && !same; da++)
                        {
                            for (int db = -1; db <= 1 && !same; db++)
                            {
                                for (int dz = -1; dz <= 1 && !same; dz++)
                                {
                                    if (
                                        cells.TryGetValue(
                                            Tuple.Create(a + da, b + db, z + dz),
                                            out List<DxfDBPoint> near
                                        )
                                    )
                                    {
                                        same = near.Any(q =>
                                            Key(w.Settings, q) == key && Within(q.Position.DistanceTo(at), w.Half)
                                        );
                                    }
                                }
                            }
                        }
                    }

                    if (!same && overflow.Count > 0)
                    {
                        same = overflow.Any(q =>
                            Key(w.Settings, q) == key && Within(q.Position.DistanceTo(at), w.Half)
                        );
                    }
                }

                if (same)
                {
                    w.Duplicates++;
                    w.Erase.Add(p);
                    continue;
                }

                if (!bucketed)
                {
                    overflow.Add(p);
                    continue;
                }

                var own = Tuple.Create(a, b, z);

                if (!cells.TryGetValue(own, out List<DxfDBPoint> list))
                {
                    list = new List<DxfDBPoint>();
                    cells.Add(own, list);
                }

                list.Add(p);
            }
        }

        // ---- polylines ----

        private static Pline TakeApart(DxfPolyline polyline, int order, string key)
        {
            int n = polyline.NumberOfVertices;
            var pline = new Pline
            {
                Entity = polyline,
                Closed = polyline.Closed,
                Elevation = polyline.Elevation,
                Order = order,
                Key = key,
            };
            int count = pline.Closed ? n : n - 1;

            for (int i = 0; i < count; i++)
            {
                GeoPoint2 a = polyline.GetPoint2dAt(i);
                GeoPoint2 b = polyline.GetPoint2dAt((i + 1) % n);
                pline.Segments.Add(
                    new Segment
                    {
                        Owner = pline,
                        Index = i,
                        A = a,
                        B = b,
                        Bulge = polyline.GetBulgeAt(i),
                        StartWidth = polyline.GetStartWidthAt(i),
                        EndWidth = polyline.GetEndWidthAt(i),
                    }
                );
            }

            return pline;
        }

        private static Pline TakeApart2d(DxfPolyline2d heavy, int order, string key)
        {
            List<DxfVertex2d> vertices = heavy.ToList();

            if (vertices.Count < 2)
            {
                return null;
            }

            int n = vertices.Count;
            var pline = new Pline
            {
                Entity = heavy,
                Closed = heavy.Closed,
                Elevation = heavy.Elevation,
                Order = order,
                Key = key,
            };
            int count = pline.Closed ? n : n - 1;

            for (int i = 0; i < count; i++)
            {
                DxfVertex2d va = vertices[i];
                DxfVertex2d vb = vertices[(i + 1) % n];
                pline.Segments.Add(
                    new Segment
                    {
                        Owner = pline,
                        Index = i,
                        A = new GeoPoint2(va.Position.X, va.Position.Y),
                        B = new GeoPoint2(vb.Position.X, vb.Position.Y),
                        Bulge = va.Bulge,
                        StartWidth = va.StartWidth,
                        EndWidth = va.EndWidth,
                    }
                );
            }

            return pline;
        }

        /// <summary>
        /// Two polylines of the same kind and vertices, in the order given or reversed (when open), are duplicates,
        /// whatever the setting for polylines: associative ones win over plain ones, otherwise the later stays.
        /// Their widths are compared unless the setting ignores them.
        /// </summary>
        private static void ErasePolylineDuplicates(List<Pline> plines, Work w)
        {
            if (plines.Count < 2)
            {
                return;
            }

            List<Pline> ordered =
                w.Associative != null
                    ? plines.OrderBy(p => w.IsAssociative(p.Entity) ? 1 : 0).ThenBy(p => p.Order).ToList()
                    : plines;

            double bin = Math.Max(w.Half * 2.0, 1E-9);
            var cells = new Dictionary<Tuple<long, long, long>, List<Pline>>();
            var overflow = new List<Pline>();

            for (int i = ordered.Count - 1; i >= 0; i--)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                Pline p = ordered[i];
                GeoPoint2 mid = Middle(p);
                string key = p.Key;
                bool same = false;
                long a = 0,
                    b = 0;
                bool bucketed = TryBucket(mid.X, bin, out a) && TryBucket(mid.Y, bin, out b);

                if (!Protected(p.Entity, w))
                {
                    if (bucketed)
                    {
                        for (int da = -1; da <= 1 && !same; da++)
                        {
                            for (int db = -1; db <= 1 && !same; db++)
                            {
                                if (
                                    cells.TryGetValue(
                                        Tuple.Create(a + da, b + db, (long)p.Segments.Count),
                                        out List<Pline> near
                                    )
                                )
                                {
                                    same = near.Any(q =>
                                        q.Closed == p.Closed
                                        && q.Entity.GetType() == p.Entity.GetType()
                                        && q.Key == key
                                        && SamePolyline(p, q, w)
                                    );
                                }
                            }
                        }
                    }

                    if (!same && overflow.Count > 0)
                    {
                        same = overflow.Any(q =>
                            q.Segments.Count == p.Segments.Count
                            && q.Closed == p.Closed
                            && q.Entity.GetType() == p.Entity.GetType()
                            && q.Key == key
                            && SamePolyline(p, q, w)
                        );
                    }
                }

                if (same)
                {
                    w.Duplicates++;
                    w.Erase.Add(p.Entity);
                    p.Entity = null;
                    p.Segments.Clear();
                    continue;
                }

                if (!bucketed)
                {
                    overflow.Add(p);
                    continue;
                }

                var own = Tuple.Create(a, b, (long)p.Segments.Count);

                if (!cells.TryGetValue(own, out List<Pline> list))
                {
                    list = new List<Pline>();
                    cells.Add(own, list);
                }

                list.Add(p);
            }
        }

        private static GeoPoint2 Middle(Pline p)
        {
            double x0 = double.MaxValue;
            double y0 = double.MaxValue;
            double x1 = double.MinValue;
            double y1 = double.MinValue;

            foreach (Segment s in p.Segments)
            {
                x0 = Math.Min(x0, Math.Min(s.A.X, s.B.X));
                y0 = Math.Min(y0, Math.Min(s.A.Y, s.B.Y));
                x1 = Math.Max(x1, Math.Max(s.A.X, s.B.X));
                y1 = Math.Max(y1, Math.Max(s.A.Y, s.B.Y));
            }

            return new GeoPoint2((x0 + x1) / 2.0, (y0 + y1) / 2.0);
        }

        private static bool SamePolyline(Pline p, Pline q, Work w)
        {
            int n = p.Segments.Count;

            if (n != q.Segments.Count || p.Closed != q.Closed || !(Math.Abs(p.Elevation - q.Elevation) <= w.Half))
            {
                return false;
            }

            bool Forward()
            {
                for (int i = 0; i < n; i++)
                {
                    if (!SameSegment(p.Segments[i], q.Segments[i], false, w))
                    {
                        return false;
                    }
                }

                return true;
            }

            bool Backward()
            {
                for (int i = 0; i < n; i++)
                {
                    if (!SameSegment(p.Segments[i], q.Segments[n - 1 - i], true, w))
                    {
                        return false;
                    }
                }

                return true;
            }

            return Forward() || (!p.Closed && Backward());
        }

        private static bool SameSegment(Segment a, Segment b, bool turned, Work w)
        {
            GeoPoint2 from = turned ? b.B : b.A;
            GeoPoint2 to = turned ? b.A : b.B;
            double bulge = turned ? -b.Bulge : b.Bulge;
            double startWidth = turned ? b.EndWidth : b.StartWidth;
            double endWidth = turned ? b.StartWidth : b.EndWidth;

            return Within(a.A.DistanceTo(from), w.Half)
                && Within(a.B.DistanceTo(to), w.Half)
                && Math.Abs(a.Bulge - bulge) <= 1E-9
                && (
                    w.Settings.IgnorePolylineWidths
                    || (Math.Abs(a.StartWidth - startWidth) <= w.Half && Math.Abs(a.EndWidth - endWidth) <= w.Half)
                );
        }

        /// <summary>
        /// Writes a polyline's runs of kept segments back: the first run into the polyline itself and each other as a copy of
        /// it, or the polyline erased where none is left. A closed polyline with no segment cut out stays closed.
        /// </summary>
        private static void Rebuild(Pline pline, Work w)
        {
            List<Segment> segments = pline.Segments;
            int n = segments.Count;
            bool cut = segments.Any(s => s.Removed);
            var order = new List<int>();

            if (pline.Closed && cut)
            {
                int first = segments.FindIndex(s => s.Removed);

                for (int k = 1; k <= n; k++)
                {
                    order.Add((first + k) % n);
                }
            }
            else
            {
                for (int k = 0; k < n; k++)
                {
                    order.Add(k);
                }
            }

            var runs = new List<List<Segment>>();
            var run = new List<Segment>();

            foreach (int index in order)
            {
                Segment segment = segments[index];

                if (segment.Removed)
                {
                    if (run.Count > 0)
                    {
                        runs.Add(run);
                        run = new List<Segment>();
                    }
                }
                else if (!segment.Dropped)
                {
                    run.Add(segment);
                }
            }

            if (run.Count > 0)
            {
                runs.Add(run);
            }

            DxfEntity entity = pline.Entity;
            bool closed = pline.Closed && !cut && runs.Count == 1 && runs[0].Count > 1;

            if (runs.Count == 0)
            {
                w.Erase.Add(entity);
                return;
            }

            w.Reshape.Add(entity);

            if (entity is DxfPolyline polyline)
            {
                w.Edits.Add(s =>
                {
                    DxfPolyline[] copies = new DxfPolyline[runs.Count];

                    for (int r = 1; r < runs.Count; r++)
                    {
                        copies[r] = (DxfPolyline)polyline.Clone();
                    }

                    Fill(polyline, runs[0], closed);

                    for (int r = 1; r < runs.Count; r++)
                    {
                        Fill(copies[r], runs[r], false);
                        s.Append(s.Document.FindSpace(polyline.Handle), copies[r]);
                    }
                });
                return;
            }

            var heavy = (DxfPolyline2d)entity;
            double elevation = pline.Elevation;
            w.Edits.Add(s =>
            {
                Fill2d(heavy, runs[0], closed, elevation);

                for (int r = 1; r < runs.Count; r++)
                {
                    DxfPolyline2d copy = Make2d(runs[r], elevation);
                    s.Append(s.Document.FindSpace(heavy.Handle), copy);
                    CadPropertyMatcher.Apply(s.Database, heavy, copy, CadMatchProperties.All);
                }
            });
        }

        private static void Fill(DxfPolyline polyline, List<Segment> run, bool closed)
        {
            // A polyline keeps two vertices at least, so the vertices are rewritten in place and the extra ones trimmed.
            int wanted = run.Count + (closed ? 0 : 1);

            while (polyline.NumberOfVertices < wanted)
            {
                polyline.AddVertexAt(polyline.NumberOfVertices, run[0].A, 0.0, 0.0, 0.0);
            }

            for (int i = 0; i < wanted; i++)
            {
                bool end = i == run.Count;
                GeoPoint2 at = end ? run[run.Count - 1].B : run[i].A;
                polyline.SetPointAt(i, at);
                polyline.SetBulgeAt(i, end ? 0.0 : run[i].Bulge);
                polyline.SetStartWidthAt(i, end ? 0.0 : run[i].StartWidth);
                polyline.SetEndWidthAt(i, end ? 0.0 : run[i].EndWidth);
            }

            while (polyline.NumberOfVertices > wanted)
            {
                polyline.RemoveVertexAt(polyline.NumberOfVertices - 1);
            }

            polyline.Closed = closed;
        }

        private static void Fill2d(DxfPolyline2d heavy, List<Segment> run, bool closed, double elevation)
        {
            int wanted = run.Count + (closed ? 0 : 1);
            List<DxfVertex2d> vertices = heavy.ToList();

            while (vertices.Count < wanted)
            {
                var added = new DxfVertex2d(new GeoPoint3(run[0].A.X, run[0].A.Y, elevation), 0.0, 0.0, 0.0, 0.0);
                heavy.AppendVertex(added);
                vertices.Add(added);
            }

            for (int i = 0; i < wanted; i++)
            {
                bool end = i == run.Count;
                GeoPoint2 at = end ? run[run.Count - 1].B : run[i].A;
                DxfVertex2d v = vertices[i];
                v.Position = new GeoPoint3(at.X, at.Y, elevation);
                v.Bulge = end ? 0.0 : run[i].Bulge;
                v.StartWidth = end ? 0.0 : run[i].StartWidth;
                v.EndWidth = end ? 0.0 : run[i].EndWidth;
            }

            for (int i = vertices.Count - 1; i >= wanted; i--)
            {
                vertices[i].Erase();
            }

            heavy.Closed = closed;
        }

        private static DxfPolyline2d Make2d(List<Segment> run, double elevation)
        {
            var points = new List<GeoPoint3>(run.Count + 1);
            var bulges = new List<double>(run.Count + 1);

            for (int i = 0; i < run.Count; i++)
            {
                points.Add(new GeoPoint3(run[i].A.X, run[i].A.Y, elevation));
                bulges.Add(run[i].Bulge);
            }

            points.Add(new GeoPoint3(run[run.Count - 1].B.X, run[run.Count - 1].B.Y, elevation));
            bulges.Add(0.0);
            var made = new DxfPolyline2d(DxfPoly2dType.SimplePoly, points, elevation, false, 0.0, 0.0, bulges);
            List<DxfVertex2d> vertices = made.ToList();

            for (int i = 0; i < run.Count && i < vertices.Count; i++)
            {
                vertices[i].StartWidth = run[i].StartWidth;
                vertices[i].EndWidth = run[i].EndWidth;
            }

            return made;
        }

        // ---- other entity types (H2) ----

        private static bool WithinPoint(GeoPoint3 a, GeoPoint3 b, double half) => Within(a.DistanceTo(b), half);

        private static bool WithinVector(GeoVector3 a, GeoVector3 b, double half) =>
            Within(a.X - b.X, half) && Within(a.Y - b.Y, half) && Within(a.Z - b.Z, half);

        private static bool WithinUnitVector(GeoVector3 a, GeoVector3 b) =>
            Math.Abs(a.X - b.X) <= 1E-6 && Math.Abs(a.Y - b.Y) <= 1E-6 && Math.Abs(a.Z - b.Z) <= 1E-6;

        private static bool NearExact(double a, double b) =>
            Math.Abs(a - b) <= 1E-10 * Math.Max(1.0, Math.Max(Math.Abs(a), Math.Abs(b)));

        private static bool NearExactVector(GeoVector3 a, GeoVector3 b) =>
            NearExact(a.X, b.X) && NearExact(a.Y, b.Y) && NearExact(a.Z, b.Z);

        private static bool TrySameExtents(DxfEntity a, DxfEntity b, double half, out bool same)
        {
            GeoAabb3 ea;
            GeoAabb3 eb;

            try
            {
                ea = a.GeometricExtents;
                eb = b.GeometricExtents;
            }
            catch (InvalidOperationException)
            {
                same = false;
                return false;
            }

            if (ea.IsEmpty || eb.IsEmpty || ea.Min.DistanceTo(ea.Max) <= 1E-12 || eb.Min.DistanceTo(eb.Max) <= 1E-12)
            {
                same = false;
                return false;
            }

            same = WithinPoint(ea.Min, eb.Min, half) && WithinPoint(ea.Max, eb.Max, half);
            return true;
        }

        private static bool WithinAngle(double a, double b)
        {
            double diff = Math.Abs(Turn(a) - Turn(b));
            return diff <= 1E-6 || Math.Abs(diff - 2.0 * Math.PI) <= 1E-6;
        }

        private static bool SameName(string a, string b) =>
            string.Equals(a ?? string.Empty, b ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        private static bool SameExact(string a, string b) =>
            string.Equals(a ?? string.Empty, b ?? string.Empty, StringComparison.Ordinal);

        private static void TryAddOther(List<OtherItem> others, DxfEntity entity, string key, int order, Work w)
        {
            if (entity is DxfRay || entity is DxfXline)
            {
                return;
            }

            string typeTag;
            GeoPoint3 anchor;

            switch (entity)
            {
                case DxfAttributeDefinition attDef:
                    typeTag = "ATTDEF";
                    anchor = attDef.Position;
                    break;
                case DxfDBText text when entity.GetType() == typeof(DxfDBText):
                    typeTag = "TEXT";
                    anchor = text.Position;
                    break;
                case DxfMText mtext:
                    typeTag = "MTEXT";
                    anchor = mtext.Location;
                    break;
                case DxfEllipse ellipse:
                    typeTag = "ELLIPSE";
                    anchor = ellipse.Center;
                    break;
                case DxfSpline spline:
                    typeTag = "SPLINE";
                    anchor = SplineAnchor(spline);
                    break;
                case DxfPolyline2d heavy:
                    typeTag = "POLYLINE2D";
                    anchor = BoxMid(heavy.Select(v => v.Position));
                    break;
                case DxfPolyline3d poly3d:
                    typeTag = "POLYLINE3D";
                    anchor = BoxMid(poly3d.Select(v => v.Position));
                    break;
                case DxfMInsertBlock minsert:
                    typeTag = "MINSERT";
                    anchor = minsert.Position;
                    break;
                case DxfBlockReference blockRef when entity.GetType() == typeof(DxfBlockReference):
                    typeTag = "INSERT";
                    anchor = blockRef.Position;
                    break;
                case DxfSolid solid:
                    typeTag = "SOLID";
                    anchor = solid.GetPointAt(0);
                    break;
                case DxfFace face:
                    typeTag = "3DFACE";
                    anchor = face.GetVertexAt(0);
                    break;
                case DxfUnknownEntity unknown when CadMlineEdit.IsMline(unknown):
                {
                    var builder = new DxfMlineBuilder(unknown);
                    typeTag = "MLINE";
                    anchor = builder.Points.Count > 0 ? builder.Points[0] : default;
                    break;
                }
                case DxfUnknownEntity trace when trace.DxfName == "TRACE":
                    typeTag = "TRACE";
                    anchor = TraceCorner(trace, 0);
                    break;
                case DxfDimension dimension:
                    typeTag = dimension.GetType().Name;
                    anchor = DimensionAnchor(dimension);
                    break;
                case DxfLeader leader:
                    typeTag = "LEADER";
                    anchor = leader.NumVertices > 0 ? leader.FirstVertex : default;
                    break;
                case DxfMLeader mleader:
                    typeTag = "MLEADER";
                    anchor = MLeaderAnchor(mleader);
                    break;
                case DxfHatch hatch:
                    typeTag = "HATCH";
                    anchor = HatchAnchor(hatch);
                    break;
                case DxfTolerance tolerance:
                    typeTag = "TOLERANCE";
                    anchor = tolerance.Location;
                    break;
                default:
                    return;
            }

            others.Add(
                new OtherItem
                {
                    Entity = entity,
                    TypeTag = typeTag,
                    Key = key,
                    Anchor = anchor,
                    Order = order,
                    Associative = w.IsAssociative(entity),
                }
            );
        }

        private static void EraseOtherDuplicates(List<OtherItem> others, Work w)
        {
            if (others.Count < 2)
            {
                return;
            }

            List<OtherItem> ordered = others.OrderBy(o => o.Associative ? 1 : 0).ThenBy(o => o.Order).ToList();
            double bin = Math.Max(w.Half * 2.0, 1E-9);
            var cells = new Dictionary<Tuple<string, long, long, long>, List<OtherItem>>();
            var overflow = new List<OtherItem>();

            for (int i = ordered.Count - 1; i >= 0; i--)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                OtherItem p = ordered[i];
                bool same = false;
                long a = 0,
                    b = 0,
                    z = 0;
                bool bucketed =
                    TryBucket(p.Anchor.X, bin, out a)
                    && TryBucket(p.Anchor.Y, bin, out b)
                    && TryBucket(p.Anchor.Z, bin, out z);

                if (!Protected(p.Entity, w))
                {
                    if (bucketed)
                    {
                        for (int da = -1; da <= 1 && !same; da++)
                        {
                            for (int db = -1; db <= 1 && !same; db++)
                            {
                                for (int dz = -1; dz <= 1 && !same; dz++)
                                {
                                    if (
                                        cells.TryGetValue(
                                            Tuple.Create(p.TypeTag, a + da, b + db, z + dz),
                                            out List<OtherItem> near
                                        )
                                    )
                                    {
                                        same = near.Any(q => q.Key == p.Key && SameOther(p.Entity, q.Entity, w));
                                    }
                                }
                            }
                        }
                    }

                    if (!same && overflow.Count > 0)
                    {
                        same = overflow.Any(q =>
                            q.TypeTag == p.TypeTag && q.Key == p.Key && SameOther(p.Entity, q.Entity, w)
                        );
                    }
                }

                if (same)
                {
                    w.Duplicates++;
                    w.Erase.Add(p.Entity);
                    continue;
                }

                if (!bucketed)
                {
                    overflow.Add(p);
                    continue;
                }

                var own = Tuple.Create(p.TypeTag, a, b, z);

                if (!cells.TryGetValue(own, out List<OtherItem> list))
                {
                    list = new List<OtherItem>();
                    cells.Add(own, list);
                }

                list.Add(p);
            }
        }

        private static GeoPoint3 BoxMid(IEnumerable<GeoPoint3> points)
        {
            double x0 = double.MaxValue,
                y0 = double.MaxValue,
                z0 = double.MaxValue;
            double x1 = double.MinValue,
                y1 = double.MinValue,
                z1 = double.MinValue;
            bool any = false;

            foreach (GeoPoint3 p in points)
            {
                any = true;
                x0 = Math.Min(x0, p.X);
                y0 = Math.Min(y0, p.Y);
                z0 = Math.Min(z0, p.Z);
                x1 = Math.Max(x1, p.X);
                y1 = Math.Max(y1, p.Y);
                z1 = Math.Max(z1, p.Z);
            }

            return any ? new GeoPoint3((x0 + x1) * 0.5, (y0 + y1) * 0.5, (z0 + z1) * 0.5) : default;
        }

        private static GeoPoint3 SplineAnchor(DxfSpline spline)
        {
            if (spline.ControlPoints.Count > 0)
            {
                return BoxMid(spline.ControlPoints);
            }

            return spline.FitPoints.Count > 0 ? BoxMid(spline.FitPoints) : default;
        }

        private static GeoPoint3 DimensionAnchor(DxfDimension d)
        {
            switch (d)
            {
                case DxfRotatedDimension r:
                    return r.XLine1Point;
                case DxfAlignedDimension a:
                    return a.XLine1Point;
                case DxfRadialDimension rad:
                    return rad.Center;
                case DxfDiametricDimension dia:
                    return dia.ChordPoint;
                case DxfOrdinateDimension ord:
                    return ord.DefiningPoint;
                case DxfLineAngularDimension2 la:
                    return la.XLine1Start;
                case DxfPoint3AngularDimension pa:
                    return pa.CenterPoint;
                case DxfArcDimension arc:
                    return arc.CenterPoint;
                case DxfRadialDimensionLarge jog:
                    return jog.Center;
                default:
                    return d.TextPosition;
            }
        }

        private static GeoPoint3 MLeaderAnchor(DxfMLeader ml)
        {
            if (ml.ContentType == DxfContentType.MTextContent)
            {
                return ml.TextLocation;
            }

            if (ml.ContentType == DxfContentType.BlockContent)
            {
                return ml.BlockPosition;
            }

            IReadOnlyList<int> leaders = ml.GetLeaderIndexes();

            if (leaders.Count > 0)
            {
                IReadOnlyList<int> lines = ml.GetLeaderLineIndexes(leaders[0]);

                if (lines.Count > 0 && ml.VerticesCount(lines[0]) > 0)
                {
                    return ml.GetVertex(lines[0], 0);
                }
            }

            return default;
        }

        private static GeoPoint3 HatchAnchor(DxfHatch hatch)
        {
            GeoAabb3 box = hatch.GeometricExtents;

            if (!box.IsEmpty)
            {
                return new GeoPoint3(
                    (box.Min.X + box.Max.X) * 0.5,
                    (box.Min.Y + box.Max.Y) * 0.5,
                    (box.Min.Z + box.Max.Z) * 0.5
                );
            }

            return default;
        }

        private static GeoPoint3 TraceCorner(DxfUnknownEntity trace, int index)
        {
            double x = ParseGroup(trace, 10 + index);
            double y = ParseGroup(trace, 20 + index);
            double z = ParseGroup(trace, 30 + index);
            return new GeoPoint3(x, y, z);
        }

        private static double ParseGroup(DxfUnknownEntity entity, int code, double fallback = 0.0)
        {
            string raw = entity.Item.File.CommonValueOf(entity.Item, code);
            return
                raw != null
                && double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                ? value
                : fallback;
        }

        private static bool SameOther(DxfEntity a, DxfEntity b, Work w)
        {
            double half = w.Half;

            switch (a)
            {
                case DxfAttributeDefinition adA when b is DxfAttributeDefinition adB:
                    return SameText(adA, adB, w)
                        && SameExact(adA.Tag, adB.Tag)
                        && SameExact(adA.Prompt, adB.Prompt)
                        && adA.Invisible == adB.Invisible
                        && adA.Constant == adB.Constant
                        && adA.Verifiable == adB.Verifiable
                        && adA.Preset == adB.Preset
                        && adA.FieldLength == adB.FieldLength
                        && adA.LockPositionInBlock == adB.LockPositionInBlock;
                case DxfDBText tA when b is DxfDBText tB && a.GetType() == b.GetType():
                    return SameText(tA, tB, w);
                case DxfMText mA when b is DxfMText mB:
                    return SameMText(mA, mB, half);
                case DxfEllipse eA when b is DxfEllipse eB:
                    return SameEllipse(eA, eB, half);
                case DxfSpline sA when b is DxfSpline sB:
                    return SameSpline(sA, sB, half);
                case DxfPolyline2d p2A when b is DxfPolyline2d p2B:
                    return SamePolyline2d(p2A, p2B, w);
                case DxfPolyline3d p3A when b is DxfPolyline3d p3B:
                    return SamePolyline3d(p3A, p3B, half);
                case DxfBlockReference brA when b is DxfBlockReference brB && a.GetType() == b.GetType():
                    return SameBlockReference(brA, brB, w);
                case DxfSolid soA when b is DxfSolid soB:
                    return SameSolid(soA, soB, half);
                case DxfFace fA when b is DxfFace fB:
                    return SameFace(fA, fB, half);
                case DxfUnknownEntity uA
                    when b is DxfUnknownEntity uB && CadMlineEdit.IsMline(uA) && CadMlineEdit.IsMline(uB):
                    return SameMline(uA, uB, half);
                case DxfUnknownEntity trA
                    when b is DxfUnknownEntity trB && trA.DxfName == "TRACE" && trB.DxfName == "TRACE":
                    return SameTrace(trA, trB, half, w.Settings.Ignore);
                case DxfDimension dA when b is DxfDimension dB && a.GetType() == b.GetType():
                    return SameDimension(dA, dB, half);
                case DxfLeader lA when b is DxfLeader lB:
                    return SameLeader(lA, lB, half);
                case DxfMLeader mlA when b is DxfMLeader mlB:
                    return SameMLeader(mlA, mlB, half);
                case DxfHatch hA when b is DxfHatch hB:
                    return SameHatch(hA, hB, half);
                case DxfTolerance tolA when b is DxfTolerance tolB:
                    return WithinPoint(tolA.Location, tolB.Location, half)
                        && WithinUnitVector(tolA.Direction, tolB.Direction)
                        && WithinUnitVector(tolA.Normal, tolB.Normal)
                        && SameExact(tolA.Text, tolB.Text)
                        && SameName(tolA.DimensionStyleName, tolB.DimensionStyleName);
                default:
                    return false;
            }
        }

        private static bool SameText(DxfDBText a, DxfDBText b, Work w)
        {
            double half = w.Half;

            if (
                !SameExact(a.TextString, b.TextString)
                || !WithinPoint(a.Position, b.Position, half)
                || !NearExact(a.WidthFactor, b.WidthFactor)
                || !WithinAngle(a.Rotation, b.Rotation)
                || !WithinAngle(a.Oblique, b.Oblique)
                || a.HorizontalMode != b.HorizontalMode
                || a.VerticalMode != b.VerticalMode
                || a.IsMirroredInX != b.IsMirroredInX
                || a.IsMirroredInY != b.IsMirroredInY
                || !SameName(a.TextStyleName, b.TextStyleName)
                || !WithinUnitVector(a.Normal, b.Normal)
                || (!a.IsDefaultAlignment && !WithinPoint(a.AlignmentPoint, b.AlignmentPoint, half))
            )
            {
                return false;
            }

            if (w.Document != null && !string.IsNullOrWhiteSpace(a.TextString))
            {
                double wa = w.Document.TextWidth(a);
                double wb = w.Document.TextWidth(b);

                if (wa > 0.0 && wb > 0.0)
                {
                    return Within(a.Height - b.Height, half) && Within(wa - wb, half);
                }
            }

            return NearExact(a.Height, b.Height);
        }

        private static bool SameMText(DxfMText a, DxfMText b, double half) =>
            SameExact(a.Contents, b.Contents)
            && WithinPoint(a.Location, b.Location, half)
            && NearExact(a.TextHeight, b.TextHeight)
            && NearExact(a.Width, b.Width)
            && WithinAngle(a.Rotation, b.Rotation)
            && WithinUnitVector(a.Direction, b.Direction)
            && a.Attachment == b.Attachment
            && a.FlowDirection == b.FlowDirection
            && a.LineSpacingStyle == b.LineSpacingStyle
            && NearExact(a.LineSpacingFactor, b.LineSpacingFactor)
            && SameName(a.TextStyleName, b.TextStyleName)
            && WithinUnitVector(a.Normal, b.Normal)
            && a.BackgroundFill == b.BackgroundFill;

        private static bool SameEllipse(DxfEllipse a, DxfEllipse b, double half) =>
            a.Closed == b.Closed
            && WithinPoint(a.Center, b.Center, half)
            && WithinVector(a.MajorAxis, b.MajorAxis, half)
            && WithinVector(a.MinorAxis, b.MinorAxis, half)
            && WithinUnitVector(a.Normal, b.Normal)
            && (a.Closed || (WithinAngle(a.StartParam, b.StartParam) && WithinAngle(a.EndParam, b.EndParam)));

        private static bool SameSpline(DxfSpline a, DxfSpline b, double half)
        {
            if (
                a.Degree != b.Degree
                || a.Closed != b.Closed
                || a.IsPeriodic != b.IsPeriodic
                || a.IsRational != b.IsRational
            )
            {
                return false;
            }

            IReadOnlyList<GeoPoint3> cpA = a.ControlPoints;
            IReadOnlyList<GeoPoint3> cpB = b.ControlPoints;

            if (cpA.Count != cpB.Count)
            {
                return false;
            }

            if (cpA.Count > 0)
            {
                return SameSplineControls(a, b, false, half) || SameSplineControls(a, b, true, half);
            }

            IReadOnlyList<GeoPoint3> fpA = a.FitPoints;
            IReadOnlyList<GeoPoint3> fpB = b.FitPoints;

            if (fpA.Count != fpB.Count)
            {
                return false;
            }

            bool fwd = true;
            bool rev = true;

            for (int i = 0; i < fpA.Count; i++)
            {
                if (fwd && !WithinPoint(fpA[i], fpB[i], half))
                {
                    fwd = false;
                }

                if (rev && !WithinPoint(fpA[i], fpB[fpB.Count - 1 - i], half))
                {
                    rev = false;
                }
            }

            return fwd || rev;
        }

        private static bool SameSplineControls(DxfSpline a, DxfSpline b, bool reversed, double half)
        {
            IReadOnlyList<GeoPoint3> cpA = a.ControlPoints;
            IReadOnlyList<GeoPoint3> cpB = b.ControlPoints;
            int n = cpA.Count;

            for (int i = 0; i < n; i++)
            {
                GeoPoint3 pb = reversed ? cpB[n - 1 - i] : cpB[i];

                if (!WithinPoint(cpA[i], pb, half))
                {
                    return false;
                }
            }

            if (a.IsRational)
            {
                IReadOnlyList<double> wA = a.Weights;
                IReadOnlyList<double> wB = b.Weights;

                if (wA.Count != wB.Count)
                {
                    return false;
                }

                for (int i = 0; i < wA.Count; i++)
                {
                    double wb = reversed ? wB[wB.Count - 1 - i] : wB[i];

                    if (!NearExact(wA[i], wb))
                    {
                        return false;
                    }
                }
            }

            IReadOnlyList<double> kA = a.Knots;
            IReadOnlyList<double> kB = b.Knots;

            if (kA.Count != kB.Count)
            {
                return false;
            }

            if (kA.Count > 1)
            {
                double spanA = kA[kA.Count - 1] - kA[0];
                double spanB = kB[kB.Count - 1] - kB[0];

                if (Math.Abs(spanA) > 1E-12 && Math.Abs(spanB) > 1E-12)
                {
                    for (int i = 0; i < kA.Count; i++)
                    {
                        double na = (kA[i] - kA[0]) / spanA;
                        double nb = reversed ? 1.0 - (kB[kB.Count - 1 - i] - kB[0]) / spanB : (kB[i] - kB[0]) / spanB;

                        if (Math.Abs(na - nb) > 1E-6)
                        {
                            return false;
                        }
                    }
                }
            }

            return true;
        }

        private static bool SamePolyline2d(DxfPolyline2d a, DxfPolyline2d b, Work w)
        {
            if (
                a.PolyType != b.PolyType
                || a.Closed != b.Closed
                || !Within(a.Elevation - b.Elevation, w.Half)
                || !WithinUnitVector(a.Normal, b.Normal)
            )
            {
                return false;
            }

            List<DxfVertex2d> va = a.ToList();
            List<DxfVertex2d> vb = b.ToList();

            if (va.Count != vb.Count)
            {
                return false;
            }

            bool Forward()
            {
                for (int i = 0; i < va.Count; i++)
                {
                    if (
                        !WithinPoint(va[i].Position, vb[i].Position, w.Half)
                        || Math.Abs(va[i].Bulge - vb[i].Bulge) > 1E-9
                        || (
                            !w.Settings.IgnorePolylineWidths
                            && (
                                Math.Abs(va[i].StartWidth - vb[i].StartWidth) > w.Half
                                || Math.Abs(va[i].EndWidth - vb[i].EndWidth) > w.Half
                            )
                        )
                    )
                    {
                        return false;
                    }
                }

                return true;
            }

            bool Backward()
            {
                int n = va.Count;

                for (int i = 0; i < n; i++)
                {
                    if (!WithinPoint(va[i].Position, vb[n - 1 - i].Position, w.Half))
                    {
                        return false;
                    }

                    if (i < n - 1)
                    {
                        DxfVertex2d prevB = vb[n - 2 - i];

                        if (
                            Math.Abs(va[i].Bulge + prevB.Bulge) > 1E-9
                            || (
                                !w.Settings.IgnorePolylineWidths
                                && (
                                    Math.Abs(va[i].StartWidth - prevB.EndWidth) > w.Half
                                    || Math.Abs(va[i].EndWidth - prevB.StartWidth) > w.Half
                                )
                            )
                        )
                        {
                            return false;
                        }
                    }
                }

                return true;
            }

            return Forward() || (!a.Closed && Backward());
        }

        private static bool SamePolyline3d(DxfPolyline3d a, DxfPolyline3d b, double half)
        {
            if (a.PolyType != b.PolyType || a.Closed != b.Closed)
            {
                return false;
            }

            List<DxfPolylineVertex3d> va = a.ToList();
            List<DxfPolylineVertex3d> vb = b.ToList();

            if (va.Count != vb.Count)
            {
                return false;
            }

            bool fwd = true;
            bool rev = !a.Closed;

            for (int i = 0; i < va.Count; i++)
            {
                if (fwd && !WithinPoint(va[i].Position, vb[i].Position, half))
                {
                    fwd = false;
                }

                if (rev && !WithinPoint(va[i].Position, vb[vb.Count - 1 - i].Position, half))
                {
                    rev = false;
                }
            }

            return fwd || rev;
        }

        private static bool CanUseBlockExtentsForScale(DxfBlockReference a, DxfBlockReference b, Work w)
        {
            if (
                a.AttributeCollection.Count > 0
                || b.AttributeCollection.Count > 0
                || string.IsNullOrEmpty(a.Name)
                || w.Database == null
            )
            {
                return false;
            }

            if (w.BlockExtentsSafe != null && w.BlockExtentsSafe.TryGetValue(a.Name, out bool cached))
            {
                return cached;
            }

            bool safe = false;

            if (w.Database.BlockTable.Has(a.Name))
            {
                DxfBlockTableRecord record = w.Database.BlockTable[a.Name];
                bool hasEntity = false;
                safe = true;

                foreach (DxfEntity child in record)
                {
                    if (child.IsErased)
                    {
                        continue;
                    }

                    hasEntity = true;

                    if (
                        child is DxfDBText
                        || child is DxfMText
                        || child is DxfBlockReference
                        || child is DxfDimension
                        || child is DxfMLeader
                        || child is DxfTolerance
                        || child is DxfDBPoint
                    )
                    {
                        safe = false;
                        break;
                    }
                }

                if (!hasEntity)
                {
                    safe = false;
                }
            }

            (
                w.BlockExtentsSafe
                ?? (w.BlockExtentsSafe = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase))
            )[a.Name] = safe;
            return safe;
        }

        private static bool SameBlockReference(DxfBlockReference a, DxfBlockReference b, Work w)
        {
            double half = w.Half;

            if (
                !SameName(a.Name, b.Name)
                || !WithinPoint(a.Position, b.Position, half)
                || Math.Sign(a.ScaleFactors.X) != Math.Sign(b.ScaleFactors.X)
                || Math.Sign(a.ScaleFactors.Y) != Math.Sign(b.ScaleFactors.Y)
                || Math.Sign(a.ScaleFactors.Z) != Math.Sign(b.ScaleFactors.Z)
                || !WithinAngle(a.Rotation, b.Rotation)
                || !WithinUnitVector(a.Normal, b.Normal)
            )
            {
                return false;
            }

            bool sameScale =
                CanUseBlockExtentsForScale(a, b, w) && TrySameExtents(a, b, half, out bool sameExtents)
                    ? sameExtents
                    : NearExactVector(a.ScaleFactors, b.ScaleFactors);

            if (!sameScale)
            {
                return false;
            }

            if (a is DxfMInsertBlock ma && b is DxfMInsertBlock mb)
            {
                if (
                    ma.Columns != mb.Columns
                    || ma.Rows != mb.Rows
                    || !Within(ma.ColumnSpacing - mb.ColumnSpacing, half)
                    || !Within(ma.RowSpacing - mb.RowSpacing, half)
                )
                {
                    return false;
                }
            }

            DxfAttributeCollection attrA = a.AttributeCollection;
            DxfAttributeCollection attrB = b.AttributeCollection;

            if (attrA.Count != attrB.Count)
            {
                return false;
            }

            for (int i = 0; i < attrA.Count; i++)
            {
                DxfAttributeReference ra = attrA[i];
                DxfAttributeReference rb = attrB[i];

                if (
                    !SameExact(ra.Tag, rb.Tag)
                    || !SameExact(ra.TextString, rb.TextString)
                    || !WithinPoint(ra.Position, rb.Position, half)
                    || !NearExact(ra.Height, rb.Height)
                    || !WithinAngle(ra.Rotation, rb.Rotation)
                    || ra.Invisible != rb.Invisible
                )
                {
                    return false;
                }
            }

            return true;
        }

        private static bool SameSolid(DxfSolid a, DxfSolid b, double half)
        {
            if (!WithinUnitVector(a.Normal, b.Normal))
            {
                return false;
            }

            for (short i = 0; i < 4; i++)
            {
                if (!WithinPoint(a.GetPointAt(i), b.GetPointAt(i), half))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool SameFace(DxfFace a, DxfFace b, double half)
        {
            for (short i = 0; i < 4; i++)
            {
                if (
                    a.IsEdgeVisibleAt(i) != b.IsEdgeVisibleAt(i)
                    || !WithinPoint(a.GetVertexAt(i), b.GetVertexAt(i), half)
                )
                {
                    return false;
                }
            }

            return true;
        }

        private static bool SameMline(DxfUnknownEntity a, DxfUnknownEntity b, double half)
        {
            var ma = new DxfMlineBuilder(a);
            var mb = new DxfMlineBuilder(b);

            if (
                !SameName(ma.Style?.Name, mb.Style?.Name)
                || !NearExact(ma.Scale, mb.Scale)
                || ma.Justification != mb.Justification
                || ma.IsClosed != mb.IsClosed
                || ma.SuppressStartCaps != mb.SuppressStartCaps
                || ma.SuppressEndCaps != mb.SuppressEndCaps
                || !WithinUnitVector(ma.Normal, mb.Normal)
                || ma.Points.Count != mb.Points.Count
            )
            {
                return false;
            }

            for (int i = 0; i < ma.Points.Count; i++)
            {
                if (!WithinPoint(ma.Points[i], mb.Points[i], half))
                {
                    return false;
                }
            }

            // Compare cut parameters on elements so multilines edited with MLEDIT remain distinct from uncut ones.
            List<double> cutsA = MlineCutNumbers(a);
            List<double> cutsB = MlineCutNumbers(b);

            if (cutsA.Count != cutsB.Count)
            {
                return false;
            }

            for (int i = 0; i < cutsA.Count; i++)
            {
                if (!Within(cutsA[i] - cutsB[i], half))
                {
                    return false;
                }
            }

            return true;
        }

        private static List<double> MlineCutNumbers(DxfUnknownEntity mline)
        {
            var values = new List<double>();

            foreach (DxfTypedValue group in mline.Item.Groups)
            {
                if (
                    (group.TypeCode == 41 || group.TypeCode == 42)
                    && double.TryParse(
                        group.Value?.ToString()?.Trim(),
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out double num
                    )
                )
                {
                    values.Add(num);
                }
            }

            return values;
        }

        private static bool SameTrace(DxfUnknownEntity a, DxfUnknownEntity b, double half, CadOverkillIgnore ignore)
        {
            for (int i = 0; i < 4; i++)
            {
                if (!WithinPoint(TraceCorner(a, i), TraceCorner(b, i), half))
                {
                    return false;
                }
            }

            var na = new GeoVector3(ParseGroup(a, 210), ParseGroup(a, 220), ParseGroup(a, 230, 1.0));
            var nb = new GeoVector3(ParseGroup(b, 210), ParseGroup(b, 220), ParseGroup(b, 230, 1.0));

            if (!WithinUnitVector(na, nb))
            {
                return false;
            }

            return (ignore & CadOverkillIgnore.Thickness) != 0 || Within(ParseGroup(a, 39) - ParseGroup(b, 39), half);
        }

        private static bool SameDimension(DxfDimension a, DxfDimension b, double half)
        {
            if (
                !SameName(a.DimensionStyleName, b.DimensionStyleName)
                || !SameExact(a.DimensionText, b.DimensionText)
                || a.UsingDefaultTextPosition != b.UsingDefaultTextPosition
                || (!a.UsingDefaultTextPosition && !WithinPoint(a.TextPosition, b.TextPosition, half))
                || !WithinAngle(a.TextRotation, b.TextRotation)
                || !WithinAngle(a.HorizontalRotation, b.HorizontalRotation)
                || !WithinUnitVector(a.Normal, b.Normal)
                || !Within(a.Elevation - b.Elevation, half)
                || a.TextAttachment != b.TextAttachment
                || !Within(a.Measurement - b.Measurement, half)
            )
            {
                return false;
            }

            switch (a)
            {
                case DxfRotatedDimension ra when b is DxfRotatedDimension rb:
                    return WithinPoint(ra.XLine1Point, rb.XLine1Point, half)
                        && WithinPoint(ra.XLine2Point, rb.XLine2Point, half)
                        && WithinPoint(ra.DimLinePoint, rb.DimLinePoint, half)
                        && WithinAngle(ra.Rotation, rb.Rotation)
                        && WithinAngle(ra.Oblique, rb.Oblique);
                case DxfAlignedDimension aa when b is DxfAlignedDimension ab:
                    return WithinPoint(aa.XLine1Point, ab.XLine1Point, half)
                        && WithinPoint(aa.XLine2Point, ab.XLine2Point, half)
                        && WithinPoint(aa.DimLinePoint, ab.DimLinePoint, half)
                        && WithinAngle(aa.Oblique, ab.Oblique);
                case DxfRadialDimension radA when b is DxfRadialDimension radB:
                    return WithinPoint(radA.Center, radB.Center, half)
                        && WithinPoint(radA.ChordPoint, radB.ChordPoint, half)
                        && Within(radA.LeaderLength - radB.LeaderLength, half);
                case DxfDiametricDimension diaA when b is DxfDiametricDimension diaB:
                    return WithinPoint(diaA.ChordPoint, diaB.ChordPoint, half)
                        && WithinPoint(diaA.FarChordPoint, diaB.FarChordPoint, half)
                        && Within(diaA.LeaderLength - diaB.LeaderLength, half);
                case DxfOrdinateDimension ordA when b is DxfOrdinateDimension ordB:
                    return ordA.UsingXAxis == ordB.UsingXAxis
                        && ordA.UsingYAxis == ordB.UsingYAxis
                        && WithinPoint(ordA.Origin, ordB.Origin, half)
                        && WithinPoint(ordA.DefiningPoint, ordB.DefiningPoint, half)
                        && WithinPoint(ordA.LeaderEndPoint, ordB.LeaderEndPoint, half);
                case DxfLineAngularDimension2 laA when b is DxfLineAngularDimension2 laB:
                    return WithinPoint(laA.XLine1Start, laB.XLine1Start, half)
                        && WithinPoint(laA.XLine1End, laB.XLine1End, half)
                        && WithinPoint(laA.XLine2Start, laB.XLine2Start, half)
                        && WithinPoint(laA.XLine2End, laB.XLine2End, half)
                        && WithinPoint(laA.ArcPoint, laB.ArcPoint, half);
                case DxfPoint3AngularDimension paA when b is DxfPoint3AngularDimension paB:
                    return WithinPoint(paA.CenterPoint, paB.CenterPoint, half)
                        && WithinPoint(paA.XLine1Point, paB.XLine1Point, half)
                        && WithinPoint(paA.XLine2Point, paB.XLine2Point, half)
                        && WithinPoint(paA.ArcPoint, paB.ArcPoint, half);
                case DxfArcDimension arcA when b is DxfArcDimension arcB:
                    return arcA.IsPartial == arcB.IsPartial
                        && arcA.HasLeader == arcB.HasLeader
                        && arcA.ArcSymbolType == arcB.ArcSymbolType
                        && WithinPoint(arcA.CenterPoint, arcB.CenterPoint, half)
                        && WithinPoint(arcA.XLine1Point, arcB.XLine1Point, half)
                        && WithinPoint(arcA.XLine2Point, arcB.XLine2Point, half)
                        && WithinPoint(arcA.ArcPoint, arcB.ArcPoint, half)
                        && WithinPoint(arcA.Leader1Point, arcB.Leader1Point, half)
                        && WithinPoint(arcA.Leader2Point, arcB.Leader2Point, half);
                case DxfRadialDimensionLarge jogA when b is DxfRadialDimensionLarge jogB:
                    return WithinPoint(jogA.Center, jogB.Center, half)
                        && WithinPoint(jogA.ChordPoint, jogB.ChordPoint, half)
                        && WithinPoint(jogA.OverrideCenter, jogB.OverrideCenter, half)
                        && WithinPoint(jogA.JogPoint, jogB.JogPoint, half)
                        && WithinAngle(jogA.JogAngle, jogB.JogAngle);
                default:
                    return false;
            }
        }

        private static bool SameLeader(DxfLeader a, DxfLeader b, double half)
        {
            if (
                a.NumVertices != b.NumVertices
                || a.HasArrowHead != b.HasArrowHead
                || a.HasHookLine != b.HasHookLine
                || a.IsSplined != b.IsSplined
                || !SameName(a.DimensionStyleName, b.DimensionStyleName)
                || !WithinUnitVector(a.Normal, b.Normal)
            )
            {
                return false;
            }

            for (int i = 0; i < a.NumVertices; i++)
            {
                if (!WithinPoint(a.VertexAt(i), b.VertexAt(i), half))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool SameMLeader(DxfMLeader a, DxfMLeader b, double half)
        {
            if (
                a.ContentType != b.ContentType
                || !SameName(a.MLeaderStyle, b.MLeaderStyle)
                || !NearExact(a.Scale, b.Scale)
                || !WithinUnitVector(a.Normal, b.Normal)
                || a.EnableLanding != b.EnableLanding
                || a.EnableDogleg != b.EnableDogleg
                || !NearExact(a.DoglegLength, b.DoglegLength)
                || !NearExact(a.ArrowSize, b.ArrowSize)
                || a.LeaderLineType != b.LeaderLineType
            )
            {
                return false;
            }

            if (a.ContentType == DxfContentType.MTextContent)
            {
                if (
                    !WithinPoint(a.TextLocation, b.TextLocation, half)
                    || !NearExact(a.TextHeight, b.TextHeight)
                    || !SameExact(a.MText?.Contents, b.MText?.Contents)
                )
                {
                    return false;
                }
            }
            else if (a.ContentType == DxfContentType.BlockContent)
            {
                if (
                    !SameName(a.BlockContent?.Name, b.BlockContent?.Name)
                    || !WithinPoint(a.BlockPosition, b.BlockPosition, half)
                    || !NearExactVector(a.BlockScale, b.BlockScale)
                    || !WithinAngle(a.BlockRotation, b.BlockRotation)
                )
                {
                    return false;
                }
            }

            IReadOnlyList<int> leadersA = a.GetLeaderIndexes();
            IReadOnlyList<int> leadersB = b.GetLeaderIndexes();

            if (leadersA.Count != leadersB.Count)
            {
                return false;
            }

            for (int i = 0; i < leadersA.Count; i++)
            {
                IReadOnlyList<int> linesA = a.GetLeaderLineIndexes(leadersA[i]);
                IReadOnlyList<int> linesB = b.GetLeaderLineIndexes(leadersB[i]);

                if (linesA.Count != linesB.Count)
                {
                    return false;
                }

                for (int j = 0; j < linesA.Count; j++)
                {
                    int n = a.VerticesCount(linesA[j]);

                    if (n != b.VerticesCount(linesB[j]))
                    {
                        return false;
                    }

                    for (int k = 0; k < n; k++)
                    {
                        if (!WithinPoint(a.GetVertex(linesA[j], k), b.GetVertex(linesB[j], k), half))
                        {
                            return false;
                        }
                    }
                }
            }

            return true;
        }

        private static bool SameHatch(DxfHatch a, DxfHatch b, double half)
        {
            if (
                a.IsSolidFill != b.IsSolidFill
                || a.IsGradient != b.IsGradient
                || a.PatternType != b.PatternType
                || !SameName(a.PatternName, b.PatternName)
                || !WithinAngle(a.PatternAngle, b.PatternAngle)
                || !NearExact(a.PatternScale, b.PatternScale)
                || !NearExact(a.PatternSpace, b.PatternSpace)
                || a.PatternDouble != b.PatternDouble
                || a.HatchStyle != b.HatchStyle
                || !Within(a.Elevation - b.Elevation, half)
                || !WithinUnitVector(a.Normal, b.Normal)
                || a.NumberOfLoops != b.NumberOfLoops
            )
            {
                return false;
            }

            for (int i = 0; i < a.NumberOfLoops; i++)
            {
                DxfHatchLoop la = a.GetLoopAt(i);
                DxfHatchLoop lb = b.GetLoopAt(i);

                if (la.IsPolyline != lb.IsPolyline || la.LoopType != lb.LoopType)
                {
                    return false;
                }

                if (la.IsPolyline)
                {
                    if (!SameHatchPoly(la.Polyline, lb.Polyline, half))
                    {
                        return false;
                    }
                }
                else
                {
                    if (la.Curves.Count != lb.Curves.Count)
                    {
                        return false;
                    }

                    for (int j = 0; j < la.Curves.Count; j++)
                    {
                        if (!SameHatchCurve(la.Curves[j], lb.Curves[j], half))
                        {
                            return false;
                        }
                    }
                }
            }

            return true;
        }

        private static bool SameHatchPoly(object a, object b, double half)
        {
            if (a is GeoPolygonArc3 pa && b is GeoPolygonArc3 pb)
            {
                if (pa.Vertices.Count != pb.Vertices.Count)
                {
                    return false;
                }

                for (int i = 0; i < pa.Vertices.Count; i++)
                {
                    if (
                        !WithinPoint(pa.Vertices[i], pb.Vertices[i], half)
                        || Math.Abs(pa.Bulges[i] - pb.Bulges[i]) > 1E-9
                    )
                    {
                        return false;
                    }
                }

                return true;
            }

            if (a is GeoPolylineArc3 la && b is GeoPolylineArc3 lb)
            {
                if (la.Vertices.Count != lb.Vertices.Count)
                {
                    return false;
                }

                for (int i = 0; i < la.Vertices.Count; i++)
                {
                    if (
                        !WithinPoint(la.Vertices[i], lb.Vertices[i], half)
                        || (i < la.Bulges.Count && i < lb.Bulges.Count && Math.Abs(la.Bulges[i] - lb.Bulges[i]) > 1E-9)
                    )
                    {
                        return false;
                    }
                }

                return true;
            }

            return false;
        }

        private static bool SameHatchCurve(object a, object b, double half)
        {
            switch (a)
            {
                case GeoLine3 la when b is GeoLine3 lb:
                    return WithinPoint(la.StartPoint, lb.StartPoint, half)
                        && WithinPoint(la.EndPoint, lb.EndPoint, half);
                case GeoArc3 aa when b is GeoArc3 ab:
                    return WithinPoint(aa.Center, ab.Center, half)
                        && Within(aa.Radius - ab.Radius, half)
                        && WithinPoint(aa.StartPoint, ab.StartPoint, half)
                        && WithinPoint(aa.EndPoint, ab.EndPoint, half);
                case GeoCircle3 ca when b is GeoCircle3 cb:
                    return WithinPoint(ca.Center, cb.Center, half)
                        && Within(ca.Radius - cb.Radius, half)
                        && WithinUnitVector(ca.Normal, cb.Normal);
                case GeoEllipse3 ea when b is GeoEllipse3 eb:
                    return WithinPoint(ea.Center, eb.Center, half)
                        && WithinUnitVector(ea.MajorAxis, eb.MajorAxis)
                        && Within(ea.MajorRadius - eb.MajorRadius, half)
                        && Within(ea.MinorRadius - eb.MinorRadius, half)
                        && WithinUnitVector(ea.Normal, eb.Normal);
                case GeoSpline3 sa when b is GeoSpline3 sb:
                    if (sa.ControlPoints.Count != sb.ControlPoints.Count || sa.Degree != sb.Degree)
                    {
                        return false;
                    }

                    for (int i = 0; i < sa.ControlPoints.Count; i++)
                    {
                        if (!WithinPoint(sa.ControlPoints[i], sb.ControlPoints[i], half))
                        {
                            return false;
                        }
                    }

                    return true;
                case GeoEdge3 eda when b is GeoEdge3 edb:
                    return WithinPoint(eda.StartPoint, edb.StartPoint, half)
                        && WithinPoint(eda.EndPoint, edb.EndPoint, half)
                        && Math.Abs(eda.Bulge - edb.Bulge) <= 1E-9;
                default:
                    return false;
            }
        }
    }
}
