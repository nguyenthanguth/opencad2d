using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Dimensions tied to the objects inside block references, as AutoCAD 2021 keeps them (measured in its console): a
    /// reference names the INSERT in the space, the INSERTs inside its block down to the object, and the object of the block's
    /// definition (groups 331 in that order), and only that first INSERT has the DIMASSOC among its reactors; an object of an
    /// external reference is named by the INSERT of the reference (331) and its handle in the file referenced (301). The object
    /// of a dynamic block is the one of its definition, found in the <c>*U</c> block the INSERT draws by the tag both carry
    /// (<c>AcDbBlockRepETag</c>). A block reference scaled differently in X, Y and Z is not tied into.
    /// </summary>
    internal static partial class CadDimAssociation
    {
        private const string RepresentationTag = "AcDbBlockRepETag";

        /// <summary>AutoCAD 2021's words where DIMRADIUS picks a circle of a reference it cannot measure.</summary>
        internal static readonly string NotPermitted = CadTexts.Get(
            "cmd.dim-association.mirrored-or-non-uniformly-scaled-block"
        );

        /// <summary>The most levels of blocks a reference goes down, as REFEDIT's list of nested references.</summary>
        private const int Deepest = 8;

        /// <summary>An object inside a block reference, as a snap or a pick found it.</summary>
        internal sealed class Leaf
        {
            /// <summary>A copy of the object where the references draw it, in the coordinates of the space.</summary>
            internal DxfEntity World;

            /// <summary>The handles of the INSERTs gone through before <see cref="Handle"/>, the one in the space first.</summary>
            internal string[] Path;

            /// <summary>The handle of the object, or of the INSERT of the external reference it comes from.</summary>
            internal string Handle;

            /// <summary>The handles of the object in the file of the external reference, and of the INSERTs on the way there.</summary>
            internal string[] Xrefs;

            /// <summary>The number of the leaf in the order of the blocks, depth first.</summary>
            internal int Order;

            /// <summary>The INSERT in the space.</summary>
            internal string Top => Path.Length > 0 ? Path[0] : Handle;
        }

        /// <summary>Whether a reference goes into a block or an external reference.</summary>
        internal static bool IsNested(DxfOsnapPointRef reference) =>
            reference != null
            && (
                reference.PathHandles.Count > 0
                || reference.XrefHandles.Count > 0
                || reference.IntersectionPathHandles.Count > 0
                || reference.IntersectionXrefHandles.Count > 0
            );

        /// <summary>The object of the space a reference hangs on: the INSERT for one into a block, else the object itself.</summary>
        private static string TopOf(DxfOsnapPointRef reference) =>
            reference.PathHandles.Count > 0 ? reference.PathHandles[0] : reference.ObjectHandle;

        /// <summary><see cref="TopOf"/> for the second object of an intersection; null where there is none.</summary>
        private static string SecondTopOf(DxfOsnapPointRef reference) =>
            reference.IntersectionPathHandles.Count > 0
                ? reference.IntersectionPathHandles[0]
                : reference.IntersectionObjectHandle;

        /// <summary>The objects of the space a reference and the points it was drawn from hang on.</summary>
        private static IEnumerable<string> TopsOf(DxfOsnapPointRef reference)
        {
            for (DxfOsnapPointRef at = reference; at != null; at = at.LastPointReference)
            {
                if (at.ObjectHandle != null)
                {
                    yield return TopOf(at);
                }

                if (at.IntersectionObjectHandle != null)
                {
                    yield return SecondTopOf(at);
                }
            }
        }

        /// <summary>The objects found once for a command or an edit, so that the two points tied to one object share it.</summary>
        private sealed class NestedCache
        {
            internal readonly Dictionary<string, KeyValuePair<DxfEntity, bool>> Objects = new Dictionary<
                string,
                KeyValuePair<DxfEntity, bool>
            >(StringComparer.OrdinalIgnoreCase);

            internal readonly Dictionary<DxfBlockTableRecord, Dictionary<string, DxfEntity>> Tags =
                new Dictionary<DxfBlockTableRecord, Dictionary<string, DxfEntity>>();
        }

        /// <summary>
        /// The object a reference names, or with <paramref name="second"/> the second of its intersection: the entity itself,
        /// or for one inside a block a copy where its references draw it. Null where it is gone, and with
        /// <paramref name="unknown"/> where it cannot be told now (an external reference not loaded, an INSERT scaled
        /// differently in X, Y and Z): the tie is then kept and the point left where it is.
        /// </summary>
        private static DxfEntity Target(
            CadDocument document,
            DxfOsnapPointRef reference,
            NestedCache cache,
            out bool unknown,
            bool second = false
        )
        {
            unknown = false;
            string handle = second ? reference.IntersectionObjectHandle : reference.ObjectHandle;
            IReadOnlyList<string> path = second ? reference.IntersectionPathHandles : reference.PathHandles;
            IReadOnlyList<string> xrefs = second ? reference.IntersectionXrefHandles : reference.XrefHandles;

            if (handle == null)
            {
                return null;
            }

            if (path.Count == 0 && xrefs.Count == 0)
            {
                return LiveEntity(document, handle);
            }

            // A POLYLINE and one of its vertices: the segment that vertex starts.
            if (path.Count == 1 && xrefs.Count == 0 && LiveEntity(document, path[0]) is DxfPolyline2d heavy)
            {
                return VertexSegment(heavy, handle, second ? reference.IntersectionGsMarker : reference.GsMarker);
            }

            string key = string.Join("/", path) + "/" + handle + "/" + string.Join("/", xrefs);

            if (cache == null || !cache.Objects.TryGetValue(key, out KeyValuePair<DxfEntity, bool> found))
            {
                cache = cache ?? new NestedCache();
                DxfEntity made = Resolve(
                    document,
                    path.Concat(new[] { handle }).Concat(xrefs).ToList(),
                    cache,
                    out bool u
                );
                found = new KeyValuePair<DxfEntity, bool>(made, u);
                cache.Objects[key] = found;
            }

            unknown = found.Value;
            return found.Key;
        }

        /// <summary>The object a chain of handles leads to from the space, where the references draw it.</summary>
        private static DxfEntity Resolve(
            CadDocument document,
            IReadOnlyList<string> chain,
            NestedCache cache,
            out bool unknown
        )
        {
            unknown = false;
            DxfEntity current = LiveEntity(document, chain[0]);
            GeoTransform3 placing = GeoTransform3.Identity;
            string folder = document.Xrefs?.DrawingFolder;

            for (int i = 1; i < chain.Count; i++)
            {
                if (current is DxfPolyline3d path && i == chain.Count - 1)
                {
                    // The segment where the INSERTs on the way draw it.
                    DxfLine segment = SegmentFrom(path, chain[i]);

                    if (segment == null || chain.Count == 2)
                    {
                        return segment;
                    }

                    DxfEntity put = IsSimilarity(placing) ? Placed(segment, placing) : null;
                    unknown = put == null;
                    return put;
                }

                if (!(current is DxfBlockReference insert))
                {
                    return null;
                }

                if (!Enter(document, insert, ref folder, out DxfBlockTableRecord block, out GeoTransform3 into))
                {
                    unknown = true;
                    return null;
                }

                placing = placing.Multiply(into);
                current = FindIn(block, insert, chain[i], cache);
            }

            if (current == null)
            {
                return null;
            }

            DxfEntity world = IsSimilarity(placing) ? Placed(current, placing) : null;
            unknown = world == null;
            return world;
        }

        /// <summary>
        /// The block an INSERT draws and how its coordinates are put through it: the model space of the file for an external
        /// reference, whose folder is then <paramref name="folder"/>; false where it is not loaded or there is none.
        /// </summary>
        private static bool Enter(
            CadDocument document,
            DxfBlockReference insert,
            ref string folder,
            out DxfBlockTableRecord block,
            out GeoTransform3 into
        )
        {
            block = insert.BlockTableRecord;
            into = GeoTransform3.Identity;

            if (block == null || insert is DxfMInsertBlock)
            {
                return false;
            }

            if (!block.IsFromExternalReference)
            {
                into = insert.BlockTransform;
                return true;
            }

            CadXrefContent content = document.Xrefs?.ContentOf(block, folder, out _);

            if (content == null)
            {
                return false;
            }

            into = CadDocument.PlacingOf(insert, content);
            block = content.Database.ModelSpace;
            folder = System.IO.Path.GetDirectoryName(content.FullPath);
            return true;
        }

        /// <summary>
        /// The object a handle names in the block an INSERT draws: its own, or where the INSERT of a dynamic block draws a
        /// <c>*U</c> block and the handle is of the definition, the one with the same tag.
        /// </summary>
        private static DxfEntity FindIn(
            DxfBlockTableRecord block,
            DxfBlockReference insert,
            string handle,
            NestedCache cache
        )
        {
            DxfDatabase database = block.Item.File.Database;

            if (
                !database.TryGetObject(handle, out DxfDBObject found)
                || !(found is DxfEntity entity)
                || entity.IsErased
            )
            {
                return null;
            }

            if (DxfDatabase.SameHandle(entity.OwnerHandle, block.Handle))
            {
                return entity;
            }

            if (
                !CadDynamicBlocks.IsDynamic(insert)
                || !DxfDatabase.SameHandle(entity.OwnerHandle, insert.DynamicBlockTableRecord?.Handle)
                || !(TagOf(entity) is string tag)
            )
            {
                return null;
            }

            if (!cache.Tags.TryGetValue(block, out Dictionary<string, DxfEntity> tagged))
            {
                cache.Tags[block] = tagged = Tagged(block);
            }

            return tagged.TryGetValue(tag, out DxfEntity same) ? same : null;
        }

        /// <summary>The objects of a block by their representation tags, the first of each.</summary>
        internal static Dictionary<string, DxfEntity> Tagged(DxfBlockTableRecord block)
        {
            var tagged = new Dictionary<string, DxfEntity>(StringComparer.Ordinal);

            foreach (DxfEntity entity in block)
            {
                if (!entity.IsErased && TagOf(entity) is string tag && !tagged.ContainsKey(tag))
                {
                    tagged[tag] = entity;
                }
            }

            return tagged;
        }

        internal static string TagOf(DxfEntity entity)
        {
            IReadOnlyList<DxfTypedValue> data = entity.GetXDataForApplication(RepresentationTag);

            for (int i = 0; data != null && i < data.Count; i++)
            {
                if (data[i].TypeCode == 1071)
                {
                    return data[i].Value;
                }
            }

            return null;
        }

        /// <summary>
        /// Whether a placing scales the same along its three axes, square to each other, and keeps the plane of the drawing:
        /// turned and mirrored or not. AutoCAD 2021 ties no dimension into a reference scaled otherwise.
        /// </summary>
        private static bool IsSimilarity(GeoTransform3 placing)
        {
            GeoVector3 x = placing.Transform(new GeoVector3(1.0, 0.0, 0.0));
            GeoVector3 y = placing.Transform(new GeoVector3(0.0, 1.0, 0.0));
            GeoVector3 z = placing.Transform(new GeoVector3(0.0, 0.0, 1.0));
            double scale = x.Length;
            double slack = scale * Tolerance.Default.EqualVector;
            double square = scale * scale * Tolerance.Default.EqualVector;
            return scale > 0.0
                && Math.Abs(y.Length - scale) <= slack
                && Math.Abs(z.Length - scale) <= slack
                && Math.Abs(x.DotProduct(y)) <= square
                && Math.Abs(z.X) <= slack
                && Math.Abs(z.Y) <= slack;
        }

        /// <summary>A copy of an object put through a placing, an arc counter-clockwise in the drawing; null where it cannot be.</summary>
        private static DxfEntity Placed(DxfEntity entity, GeoTransform3 placing)
        {
            try
            {
                DxfEntity copy = entity.GetTransformedCopy(placing);

                // A mirrored arc comes out facing down: AutoCAD 2021 calls its start the end it turns from in the drawing.
                if (copy is DxfArc arc && arc.Normal.Z < 0.0)
                {
                    GeoPoint3 from = arc.EndPoint;
                    GeoPoint3 to = arc.StartPoint;
                    return new DxfArc(
                        arc.Center,
                        arc.Radius,
                        Normal(Math.Atan2(from.Y - arc.Center.Y, from.X - arc.Center.X)),
                        Normal(Math.Atan2(to.Y - arc.Center.Y, to.X - arc.Center.X))
                    );
                }

                return copy;
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is NotSupportedException
                )
            {
                return null;
            }
        }

        private static bool IsFollowed(DxfEntity entity) =>
            entity is DxfLine
            || entity is DxfArc
            || entity is DxfCircle
            || entity is DxfPolyline
            || entity is DxfDBPoint;

        /// <summary>
        /// The lines, arcs, circles, light polylines and points a block reference draws near a point, depth first in the order
        /// of each block; all of them where <paramref name="reach"/> is infinite. <paramref name="scaled"/> says that some
        /// were left out for a reference scaled differently in X, Y and Z.
        /// </summary>
        private static List<Leaf> LeavesOf(
            CadDocument document,
            DxfBlockReference top,
            GeoPoint2 at,
            double reach,
            out bool scaled,
            bool vertices = false
        )
        {
            var leaves = new List<Leaf>();
            bool skew = false;
            var cache = new NestedCache();

            void Walk(
                DxfBlockReference insert,
                GeoTransform3 placing,
                string carrier,
                string folder,
                List<string> path,
                List<string> xrefs,
                int depth
            )
            {
                if (
                    depth > Deepest
                    || !Enter(document, insert, ref folder, out DxfBlockTableRecord block, out GeoTransform3 into)
                )
                {
                    return;
                }

                GeoTransform3 placed = placing.Multiply(into);
                bool outside = xrefs.Count > 0 || insert.BlockTableRecord.IsFromExternalReference;

                // The INSERTs of a dynamic block's *U block are named by their counterparts of its definition.
                Dictionary<string, DxfEntity> definition =
                    !outside
                    && CadDynamicBlocks.IsDynamic(insert)
                    && insert.DynamicBlockTableRecord is DxfBlockTableRecord dynamic
                    && !ReferenceEquals(dynamic, block)
                    && !DxfDatabase.SameHandle(dynamic.Handle, block.Handle)
                        ? Tagged(dynamic)
                        : null;

                foreach (DxfEntity inside in block)
                {
                    if (
                        inside.IsErased
                        || inside.Handle == null
                        || (!outside && !CadDocument.IsDrawn(document.Database, inside, carrier))
                        || !(
                            inside is DxfBlockReference
                            || IsFollowed(inside)
                            || vertices && !outside && definition == null && inside is DxfPolyline3d
                        )
                    )
                    {
                        continue;
                    }

                    string handle = inside.Handle;

                    if (definition != null)
                    {
                        if (!(TagOf(inside) is string tag) || !definition.TryGetValue(tag, out DxfEntity original))
                        {
                            continue;
                        }

                        handle = original.Handle;
                    }

                    if (inside is DxfBlockReference inner)
                    {
                        List<string> down = outside ? xrefs : path;
                        down.Add(handle);
                        Walk(
                            inner,
                            placed,
                            outside ? carrier : CadDocument.LayerInBlock(inner, carrier),
                            folder,
                            path,
                            xrefs,
                            depth + 1
                        );
                        down.RemoveAt(down.Count - 1);
                        continue;
                    }

                    if (!Reaches(inside, placed, at, reach))
                    {
                        continue;
                    }

                    if (!IsSimilarity(placed))
                    {
                        skew = true;
                        continue;
                    }

                    if (Placed(inside, placed) is DxfEntity world)
                    {
                        leaves.Add(
                            new Leaf
                            {
                                World = world,
                                Path = outside ? path.Take(path.Count - 1).ToArray() : path.ToArray(),
                                Handle = outside ? path[path.Count - 1] : handle,
                                Xrefs = outside ? xrefs.Concat(new[] { handle }).ToArray() : Array.Empty<string>(),
                                Order = leaves.Count,
                            }
                        );
                    }
                }
            }

            Walk(
                top,
                GeoTransform3.Identity,
                top.Layer,
                document.Xrefs?.DrawingFolder,
                new List<string> { top.Handle },
                new List<string>(),
                1
            );
            scaled = skew;
            return leaves;
        }

        private static bool Reaches(DxfEntity entity, GeoTransform3 placing, GeoPoint2 at, double reach)
        {
            if (double.IsPositiveInfinity(reach))
            {
                return true;
            }

            try
            {
                GeoAabb3 box = placing.Transform(CadSolids.ExtentsOf(entity));
                return !box.IsEmpty
                    && at.X >= box.Min.X - reach
                    && at.X <= box.Max.X + reach
                    && at.Y >= box.Min.Y - reach
                    && at.Y <= box.Max.Y + reach;
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is NotSupportedException
                )
            {
                return false;
            }
        }

        /// <summary>The handle a reference made on a copy from a block carries until <see cref="Nest(DxfOsnapPointRef, Leaf, Leaf)"/> names the object.</summary>
        private static string HandleOf(DxfEntity entity) =>
            entity.Handle ?? "~" + RuntimeHelpers.GetHashCode(entity).ToString(CultureInfo.InvariantCulture);

        /// <summary>A reference made on the copies of <paramref name="first"/> (and <paramref name="second"/>) naming the objects in their blocks.</summary>
        private static DxfOsnapPointRef Nest(DxfOsnapPointRef reference, Leaf first, Leaf second = null) =>
            new DxfOsnapPointRef(
                reference.PointIndex,
                reference.OsnapType,
                first != null ? first.Handle : reference.ObjectHandle,
                reference.SubentType,
                reference.GsMarker,
                reference.NearParameter,
                reference.Point,
                second != null ? second.Handle : reference.IntersectionObjectHandle,
                reference.IntersectionSubentType,
                reference.IntersectionGsMarker,
                reference.LastPointReference,
                reference.ViewportHandle,
                first != null ? first.Xrefs : reference.XrefHandles,
                second != null ? second.Xrefs : reference.IntersectionXrefHandles,
                first != null ? first.Path : reference.PathHandles,
                second != null ? second.Path : reference.IntersectionPathHandles
            );

        /// <summary>A reference as it is, of another point of its dimension.</summary>
        internal static DxfOsnapPointRef AsPoint(DxfOsnapPointRef reference, int pointIndex) =>
            new DxfOsnapPointRef(
                pointIndex,
                reference.OsnapType,
                reference.ObjectHandle,
                reference.SubentType,
                reference.GsMarker,
                reference.NearParameter,
                reference.Point,
                reference.IntersectionObjectHandle,
                reference.IntersectionSubentType,
                reference.IntersectionGsMarker,
                reference.LastPointReference,
                reference.ViewportHandle,
                reference.XrefHandles,
                reference.IntersectionXrefHandles,
                reference.PathHandles,
                reference.IntersectionPathHandles
            );

        /// <summary>The references made on copies of objects of blocks (<see cref="PickInside"/>) naming those objects; the others as they are.</summary>
        internal static DxfOsnapPointRef[] Nest(DxfOsnapPointRef[] references, IReadOnlyList<Leaf> picked)
        {
            if (references == null || picked == null || picked.Count == 0)
            {
                return references;
            }

            var named = new DxfOsnapPointRef[references.Length];

            for (int i = 0; i < references.Length; i++)
            {
                DxfOsnapPointRef reference = references[i];
                Leaf leaf =
                    reference == null ? null : picked.FirstOrDefault(p => HandleOf(p.World) == reference.ObjectHandle);
                named[i] = leaf == null ? reference : Nest(reference, leaf);
            }

            return named;
        }

        /// <summary>
        /// The line, arc, circle or light polyline of a block reference nearest a point, the first in the order of the blocks
        /// of two as near: what a pick of an object to dimension takes of an INSERT. Null where there is none, and with
        /// <paramref name="scaled"/> where the reference is scaled differently in X, Y and Z.
        /// </summary>
        internal static Leaf PickInside(CadDocument document, DxfBlockReference insert, GeoPoint2 at, out bool scaled)
        {
            Leaf best = null;
            double nearest = double.MaxValue;

            foreach (Leaf leaf in LeavesOf(document, insert, at, double.PositiveInfinity, out scaled))
            {
                double far = FarFrom(leaf.World, at);

                if (far < nearest - Tolerance.Default.EqualPoint)
                {
                    best = leaf;
                    nearest = far;
                }
            }

            return best;
        }

        private static double FarFrom(DxfEntity entity, GeoPoint2 point)
        {
            int count =
                entity is DxfPolyline polyline ? polyline.NumberOfVertices - (polyline.Closed ? 0 : 1)
                : entity is DxfDBPoint ? 0
                : 1;
            double least = double.MaxValue;

            for (int i = 1; i <= count; i++)
            {
                if (PieceOf(entity, entity is DxfPolyline ? i : 0, out Piece piece))
                {
                    least = Math.Min(least, (ClosestOn(piece, point) - point).Length);
                }
            }

            return least;
        }

        /// <summary>
        /// The reference a snap gives for a point of an object inside a block reference: the first object in the order of the
        /// blocks the snap's point is on in the way the snap says, as AutoCAD 2021 tied a corner where two lines of a block end
        /// to the one made first.
        /// </summary>
        private static DxfOsnapPointRef FromBlock(
            CadDocument document,
            int pointIndex,
            CadSnapResult snap,
            DxfBlockReference insert,
            GeoPoint2? from,
            DxfOsnapPointRef fromTied
        )
        {
            foreach (
                Leaf leaf in LeavesOf(document, insert, snap.Point, Tolerance.Default.EqualPoint, out _, vertices: true)
            )
            {
                if (leaf.World is DxfPolyline3d drawn)
                {
                    if (OnNestedVertex(document, pointIndex, snap, drawn, leaf, from, fromTied) is DxfOsnapPointRef on)
                    {
                        return on;
                    }

                    continue;
                }

                DxfOsnapPointRef reference = OnEntity(pointIndex, snap, leaf.World, from, fromTied);

                if (reference != null && Holds(reference, leaf.World, snap.Point))
                {
                    return Nest(reference, leaf);
                }
            }

            return null;
        }

        /// <summary>
        /// The reference a snap gives on a 3D polyline of a block, <paramref name="drawn"/> the copy where its references draw
        /// it: the vertex of the polyline in the block, the INSERTs and the polyline its path, as AutoCAD 2021 ties it.
        /// </summary>
        private static DxfOsnapPointRef OnNestedVertex(
            CadDocument document,
            int pointIndex,
            CadSnapResult snap,
            DxfPolyline3d drawn,
            Leaf leaf,
            GeoPoint2? from,
            DxfOsnapPointRef fromTied
        ) =>
            document.Database.TryGetObject(leaf.Handle, out DxfDBObject found) && found is DxfPolyline3d named
                ? OnPolyline3d(pointIndex, snap, drawn, from, fromTied, named, leaf.Path)
                : null;

        /// <summary>Whether a reference's point on an object is the point snapped.</summary>
        private static bool Holds(DxfOsnapPointRef reference, DxfEntity entity, GeoPoint2 point)
        {
            double least = Tolerance.Default.EqualPoint;

            if (reference.OsnapType == DxfOsnapType.Perpendicular || reference.OsnapType == DxfOsnapType.Tangent)
            {
                return PieceOf(entity, reference.GsMarker, out Piece piece)
                    && (ClosestOn(piece, point, true) - point).Length <= least;
            }

            GeoPoint3? on = Evaluate(reference, entity);
            return on.HasValue && Distance(point, on.Value) <= least;
        }

        /// <summary>An object through a point where an intersection was snapped, in the space or inside a block reference.</summary>
        private struct Crossed
        {
            internal string Top;
            internal Leaf Leaf;
            internal DxfEntity Entity;
            internal int Marker;
        }

        /// <summary>
        /// The intersection reference where one of the two objects, or both, stand inside a block reference. Two of one INSERT
        /// go in the order of the blocks, as AutoCAD 2021 wrote the crossing of two lines of a block: the one made first in 331;
        /// others the newer first, as two objects of the space.
        /// </summary>
        private static DxfOsnapPointRef NestedCrossing(
            CadDocument document,
            int pointIndex,
            DxfEntity entity,
            GeoPoint3 at
        )
        {
            CadSpace space = entity == null ? null : document.FindSpace(entity.Handle);

            if (space == null)
            {
                return null;
            }

            double least = Tolerance.Default.EqualPoint;
            var p = new GeoPoint2(at.X, at.Y);
            var through = new List<Crossed>();

            void Offer(string top, Leaf leaf, DxfEntity found)
            {
                int marker = MarkerAt(found, p);

                if (PieceOf(found, marker, out Piece piece) && Distance(ClosestOn(piece, p), at) <= least)
                {
                    through.Add(
                        new Crossed
                        {
                            Top = top,
                            Leaf = leaf,
                            Entity = found,
                            Marker = marker,
                        }
                    );
                }
            }

            var handles = new SortedSet<string>(StringComparer.Ordinal) { entity.Handle };
            handles.UnionWith(document.GetPickIndex(space).Pick(at.X, at.Y, least));

            foreach (string handle in handles)
            {
                if (document.FindEntity(handle) is DxfEntity found)
                {
                    if (found is DxfBlockReference insert)
                    {
                        foreach (Leaf leaf in LeavesOf(document, insert, p, least, out _))
                        {
                            Offer(insert.Handle, leaf, leaf.World);
                        }
                    }
                    else
                    {
                        Offer(found.Handle, null, found);
                    }
                }
            }

            int own = through.FindIndex(c => DxfDatabase.SameHandle(c.Top, entity.Handle));

            if (own < 0)
            {
                return null;
            }

            Crossed first = through[own];
            int other = -1;

            for (int i = 0; i < through.Count; i++)
            {
                if (i == own)
                {
                    continue;
                }

                // Another of the same INSERT first, else the newest object.
                bool same = DxfDatabase.SameHandle(through[i].Top, first.Top);

                if (
                    other < 0
                    || (
                        !DxfDatabase.SameHandle(through[other].Top, first.Top)
                        && (same || Newer(through[other].Top, through[i].Top))
                    )
                )
                {
                    other = i;
                }
            }

            if (other < 0 || (first.Leaf == null && through[other].Leaf == null))
            {
                return null;
            }

            Crossed second = through[other];
            bool swap = DxfDatabase.SameHandle(first.Top, second.Top)
                ? second.Leaf.Order < first.Leaf.Order
                : Newer(first.Top, second.Top);

            if (swap)
            {
                (first, second) = (second, first);
            }

            PieceOf(first.Entity, first.Marker, out Piece on);
            var reference = new DxfOsnapPointRef(
                pointIndex,
                DxfOsnapType.Intersection,
                HandleOf(first.Entity),
                2,
                first.Marker,
                ParameterOn(on, p),
                at,
                HandleOf(second.Entity),
                2,
                second.Marker,
                null,
                null
            );
            return Nest(reference, first.Leaf, second.Leaf);
        }

        /// <summary>
        /// Ties a dimension to references, or unties it where there are none; the library keeps the reactors, the DIMASSOC among
        /// those of the INSERT in the space for a reference into a block, as AutoCAD 2021 writes it.
        /// </summary>
        internal static void SetAssoc(DxfDimension dimension, IReadOnlyList<DxfOsnapPointRef> references)
        {
            if (references.Count == 0)
            {
                dimension.ReleaseDimAssoc();
            }
            else
            {
                dimension.SetDimAssoc(references);
            }
        }

        /// <summary>Releases a dimension's DIMASSOC, taken out of the reactors of the INSERTs it went into too.</summary>
        internal static void ReleaseAssoc(DxfDimension dimension) =>
            SetAssoc(dimension, Array.Empty<DxfOsnapPointRef>());

        /// <summary>
        /// Ties into blocks moved from objects to the ones written in their places, as REFCLOSE writes the working set back into
        /// its block: <paramref name="moved"/> gives each old handle the object that took its place.
        /// </summary>
        internal static void Rehandle(DxfDatabase database, IReadOnlyDictionary<string, DxfEntity> moved)
        {
            if (moved.Count == 0)
            {
                return;
            }

            moved = WithVertices(moved, h => database.TryGetObject(h, out DxfDBObject o) ? o as DxfEntity : null);

            string Now(string handle) =>
                handle != null && moved.TryGetValue(handle, out DxfEntity to) ? to.Handle : handle;

            DxfOsnapPointRef Moved(DxfOsnapPointRef reference)
            {
                if (reference == null || !IsNested(reference))
                {
                    return reference;
                }

                var onto = new DxfOsnapPointRef(
                    reference.PointIndex,
                    reference.OsnapType,
                    Now(reference.ObjectHandle),
                    reference.SubentType,
                    reference.GsMarker,
                    reference.NearParameter,
                    reference.Point,
                    Now(reference.IntersectionObjectHandle),
                    reference.IntersectionSubentType,
                    reference.IntersectionGsMarker,
                    null,
                    reference.ViewportHandle,
                    reference.XrefHandles,
                    reference.IntersectionXrefHandles,
                    reference.PathHandles.Select(Now).ToArray(),
                    reference.IntersectionPathHandles.Select(Now).ToArray()
                );
                DxfOsnapPointRef last = reference.LastPointReference;
                return last == null ? onto
                    : last.ObjectHandle == null ? onto.WithLastPoint(last.Point)
                    : onto.WithLastPoint(Moved(last));
            }

            foreach (DxfBlockTableRecord space in database.BlockTable)
            {
                foreach (DxfDimension dimension in space.OfType<DxfDimension>().ToList())
                {
                    DxfDimAssoc assoc = dimension.DimAssoc;

                    if (
                        assoc != null
                        && assoc.PointReferences.Any(r =>
                            IsNested(r)
                            && new[] { r.ObjectHandle, r.IntersectionObjectHandle }
                                .Concat(r.PathHandles)
                                .Concat(r.IntersectionPathHandles)
                                .Any(h => h != null && moved.ContainsKey(h))
                        )
                    )
                    {
                        SetAssoc(dimension, assoc.PointReferences.Select(Moved).ToList());
                    }
                }
            }
        }
    }
}
