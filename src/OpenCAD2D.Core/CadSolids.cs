using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The wires of the entities of ACIS data (3DSOLID, BODY and the surfaces; a REGION for its points alone, as it is drawn
    /// by its loops) as <see cref="DxfUnknownEntity.GetWireframe"/> gives them, kept while the entity's data and ISOLINES do
    /// not change: a cylinder with a hole takes 1.5 ms to read, and 1 000 of them would cost that at every regeneration.
    /// </summary>
    internal static partial class CadSolids
    {
        /// <summary>The wires of one body: its curves, and the shapes they are drawn by.</summary>
        internal sealed class Wires
        {
            private Wires(DxfWireframe read)
            {
                Read = read;
                EdgeShapes = ShapesOf(read.Edges);
                IsolineShapes = ShapesOf(read.Isolines);
            }

            /// <summary>The wires read of a body, at an ISOLINES.</summary>
            internal static Wires Of(DxfUnknownEntity body, int isolines)
            {
                var wires = new Wires(body.GetWireframe(isolines, Tolerance.Default));
                bool round = wires.EdgeShapes.Length == 0 || wires.EdgeShapes.Any(e => !(e.Value is GeoLine3));

                // Too few isolines, as at ISOLINES 0, show no apex and no centre: those of a cone and a sphere do not follow it.
                object[] shown = (
                    round && isolines < EnoughIsolines
                        ? ShapesOf(body.GetWireframe(EnoughIsolines, Tolerance.Default).Isolines)
                        : wires.IsolineShapes
                )
                    .Select(shape => shape.Value)
                    .ToArray();
                IReadOnlyList<Round> rounds = RoundsOf(shown);
                wires.Apexes = ApexesOf(shown, rounds);
                wires.WholeCentres = rounds
                    .Where(r => !r.HasTips && !wires.EdgeShapes.Any(e => r.Holds(e.Value)))
                    .Select(r => r.Centre)
                    .ToArray();
                wires.IsolineCentres = Array.ConvertAll(wires.IsolineShapes, shape =>
                    RoundHolding(rounds, shape.Value)?.Centre
                );
                return wires;
            }

            /// <summary>The wires after a move or an even scale of their body.</summary>
            internal Wires Moved(GeoTransform3 by) =>
                new Wires(
                    new DxfWireframe(
                        Moved(Read.Edges, by),
                        Moved(Read.Isolines, by),
                        Read.Skipped,
                        Read.Extents?.TransformBy(by)
                    )
                )
                {
                    Apexes = Apexes.Select(by.Transform).ToArray(),
                    WholeCentres = WholeCentres.Select(by.Transform).ToArray(),
                    IsolineCentres = Array.ConvertAll(IsolineCentres, centre =>
                        centre.HasValue ? by.Transform(centre.Value) : (GeoPoint3?)null
                    ),
                };

            private static DxfCurve[] Moved(IReadOnlyList<DxfCurve> curves, GeoTransform3 by) =>
                curves.Select(curve => (DxfCurve)curve.GetTransformedCopy(by)).ToArray();

            internal DxfWireframe Read { get; }

            /// <summary>The shapes of the edges, each with the edge it came from.</summary>
            internal KeyValuePair<DxfCurve, object>[] EdgeShapes { get; }

            internal KeyValuePair<DxfCurve, object>[] IsolineShapes { get; }

            /// <summary>The centre of the sphere or the torus each of the <see cref="IsolineShapes"/> lies on; null on any other face.</summary>
            internal GeoPoint3?[] IsolineCentres { get; private set; }

            /// <summary>The apexes of cones, which end no edge.</summary>
            internal IReadOnlyList<GeoPoint3> Apexes { get; private set; }

            /// <summary>The centres of the spheres and tori that are whole, without an edge; a torus with tips has those instead.</summary>
            internal IReadOnlyList<GeoPoint3> WholeCentres { get; private set; }

            private static KeyValuePair<DxfCurve, object>[] ShapesOf(IReadOnlyList<DxfCurve> curves)
            {
                var shapes = new List<KeyValuePair<DxfCurve, object>>(curves.Count);

                foreach (DxfCurve curve in curves)
                {
                    IReadOnlyList<object> many = curve.GeometryOrOne(out object one);

                    if (many == null)
                    {
                        shapes.Add(new KeyValuePair<DxfCurve, object>(curve, one));
                    }
                    else
                    {
                        foreach (object shape in many)
                        {
                            shapes.Add(new KeyValuePair<DxfCurve, object>(curve, shape));
                        }
                    }
                }

                return shapes.ToArray();
            }
        }

        private sealed class Kept
        {
            internal Wires Wires;
            internal int Isolines;
            internal int Edits;
            internal byte[] Sab;
            internal ulong SabHash;
            internal ulong Text;
        }

        private static readonly ConditionalWeakTable<DxfUnknownEntity, Kept> Cache =
            new ConditionalWeakTable<DxfUnknownEntity, Kept>();

        /// <summary>Whether an entity is drawn by its wires: a 3DSOLID, a BODY or a surface.</summary>
        internal static bool Is(DxfEntity entity) =>
            entity is DxfUnknownEntity body && body.DxfName != "REGION" && DxfUnknownEntity.IsAcisBody(body.DxfName);

        /// <summary>ISOLINES of a drawing, within the 0 to 2047 the wires are read at.</summary>
        internal static int IsolinesOf(DxfDatabase database) =>
            database == null ? 4 : Math.Max(0, Math.Min(2047, database.Isolines));

        /// <summary>The wires of a body at ISOLINES <paramref name="isolines"/>, read once while the body does not change.</summary>
        internal static Wires Of(DxfUnknownEntity body, int isolines)
        {
            // A body in no file, as a copy a preview moves, is drawn once and let go.
            if (!body.IsResident)
            {
                return Wires.Of(body, isolines);
            }

            Kept kept = Cache.GetOrCreateValue(body);

            lock (kept)
            {
                if (!IsFresh(body, kept) || kept.Isolines != isolines)
                {
                    kept.Wires = Wires.Of(body, isolines);
                    kept.Isolines = isolines;
                    Stamp(body, kept);
                }

                return kept.Wires;
            }
        }

        // Whether the data of the body is the data its wires were read from. The count of edits of the file answers where nothing
        // was edited; else the data itself is compared, so that a change of colour or an edit of another entity reads nothing.
        private static bool IsFresh(DxfUnknownEntity body, Kept kept)
        {
            if (kept.Wires == null)
            {
                return false;
            }

            int edits = body.Item.File.EditCount;

            if (kept.Edits == edits)
            {
                return true;
            }

            // The file keeps the bytes it has read up to a size, and past it gives the same ones in another array.
            byte[] sab = body.Item.File.AcisData(body.Handle);

            if ((!ReferenceEquals(kept.Sab, sab) && kept.SabHash != HashOf(sab)) || kept.Text != TextOf(body))
            {
                return false;
            }

            kept.Edits = edits;
            return true;
        }

        private static void Stamp(DxfUnknownEntity body, Kept kept)
        {
            kept.Edits = body.Item.File.EditCount;
            kept.Sab = body.Item.File.AcisData(body.Handle);
            kept.SabHash = HashOf(kept.Sab);
            kept.Text = TextOf(body);
        }

        private static ulong HashOf(byte[] sab)
        {
            ulong hash = 14695981039346656037UL;

            foreach (byte b in sab ?? Array.Empty<byte>())
            {
                hash = (hash ^ b) * 1099511628211UL;
            }

            return hash;
        }

        // FNV-1a over the groups the wires are read from: the lines of SAT (1, 3) and a surface's U and V isolines (71, 72).
        private static ulong TextOf(DxfUnknownEntity body)
        {
            ulong hash = 14695981039346656037UL;

            foreach (DxfTypedValue group in body.Item.File.OwnGroupsOf(body.Item, 0))
            {
                if (group.TypeCode == 1 || group.TypeCode == 3 || group.TypeCode == 71 || group.TypeCode == 72)
                {
                    foreach (char c in group.Value)
                    {
                        hash = (hash ^ c) * 1099511628211UL;
                    }

                    hash = (hash ^ (ulong)group.TypeCode) * 1099511628211UL;
                }
            }

            return hash;
        }

        /// <summary>
        /// The box of an entity: of a 3DSOLID, a BODY or a surface the box of its faces (<see cref="DxfWireframe.Extents"/>),
        /// of any other its <see cref="DxfEntity.GeometricExtents"/>, which the library gives none for the former.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown where the entity has no box, as
        /// <see cref="DxfEntity.GeometricExtents"/> throws it.</exception>
        internal static GeoAabb3 ExtentsOf(DxfEntity entity) =>
            !Is(entity)
                ? entity.GeometricExtents
                : BoxOf((DxfUnknownEntity)entity)
                    ?? throw new InvalidOperationException("The entity has no shape the library reads.");

        /// <summary>
        /// The box of an entity moved by a transformation: of a 3DSOLID, a BODY or a surface that of its own box moved, which a
        /// reference scaled unevenly places too, where the library moves no such entity.
        /// </summary>
        internal static GeoAabb3 ExtentsOf(DxfEntity entity, GeoTransform3 by) =>
            Is(entity) ? ExtentsOf(entity).TransformBy(by) : entity.GetTransformedCopy(by).GeometricExtents;

        /// <summary>The box of the faces of a body; null where none of it is read.</summary>
        internal static GeoAabb3? BoxOf(DxfUnknownEntity body)
        {
            // The box does not follow ISOLINES: wires kept at any count of them give it.
            if (body.IsResident && Cache.TryGetValue(body, out Kept kept))
            {
                lock (kept)
                {
                    if (IsFresh(body, kept))
                    {
                        return kept.Wires.Read.Extents;
                    }
                }
            }

            DxfDatabase database = body.IsResident ? body.Item.File.Database : null;
            return Of(body, IsolinesOf(database)).Read.Extents;
        }

        /// <summary>Whether a 3DSOLID points to a history of its making (group 350), as one made with SOLIDHIST on does.</summary>
        internal static bool HasHistory(DxfUnknownEntity body) =>
            body.Item.File.OwnGroupsOf(body.Item, 0).Any(g => g.TypeCode == 350 && g.Value.Trim() != "0");

        /// <summary>
        /// The points AutoCAD 2021 gives a body as its grips and stretch points (GetGripPoints and GetStretchPoints of 40 solids
        /// and surfaces, SOLIDHIST 0): the ends of its straight and curved edges, the centres of its whole circles and ellipses,
        /// the apexes of its cones and the centres of its whole spheres and tori. A surface other than a PLANESURFACE has one,
        /// the centre of its box.
        /// </summary>
        internal static IReadOnlyList<GeoPoint3> PointsOf(DxfUnknownEntity body)
        {
            DxfDatabase database = body.IsResident ? body.Item.File.Database : null;
            Wires wires = Of(body, IsolinesOf(database));
            DxfWireframe read = wires.Read;
            var points = new List<GeoPoint3>();
            bool byItsBox =
                body.DxfName != "3DSOLID"
                && body.DxfName != "BODY"
                && body.DxfName != "REGION"
                && body.DxfName != "PLANESURFACE";

            void Add(GeoPoint3 point)
            {
                // Faces that meet give a corner again.
                if (!points.Exists(p => p.IsEqualTo(point, Tolerance.Default)))
                {
                    points.Add(point);
                }
            }

            foreach (DxfCurve edge in byItsBox ? Array.Empty<DxfCurve>() : read.Edges)
            {
                switch (edge)
                {
                    case DxfCircle circle:
                        Add(circle.Center);
                        break;
                    case DxfEllipse ellipse when ellipse.Closed:
                        Add(ellipse.Center);
                        break;
                    default:
                        Add(edge.StartPoint);
                        Add(edge.EndPoint);
                        break;
                }
            }

            foreach (GeoPoint3 point in byItsBox ? Array.Empty<GeoPoint3>() : wires.Apexes.Concat(wires.WholeCentres))
            {
                Add(point);
            }

            if (points.Count == 0 && read.Extents is GeoAabb3 box)
            {
                Add(
                    new GeoPoint3(
                        (box.Min.X + box.Max.X) / 2.0,
                        (box.Min.Y + box.Max.Y) / 2.0,
                        (box.Min.Z + box.Max.Z) / 2.0
                    )
                );
            }

            return points;
        }

        /// <summary>
        /// Moves an entity as <see cref="DxfEntity.TransformBy"/> does, and takes the wires kept of it along where the move
        /// turns nothing, so that 1 000 solids moved are not read again.
        /// </summary>
        internal static void Transform(DxfEntity entity, GeoTransform3 by)
        {
            Carried carried = Take(entity);
            entity.TransformBy(by);
            Carry(carried, entity, by);
        }

        /// <summary>Wires as they stand, to be carried to the entity after it moves, or to its copy.</summary>
        internal sealed class Carried
        {
            internal Wires Wires;
            internal int Isolines;
        }

        /// <summary>The wires kept of an entity that are still its data's; null for any other.</summary>
        internal static Carried Take(DxfEntity entity)
        {
            if (!Is(entity) || !Cache.TryGetValue((DxfUnknownEntity)entity, out Kept kept))
            {
                return null;
            }

            var body = (DxfUnknownEntity)entity;

            lock (kept)
            {
                return body.IsResident && IsFresh(body, kept)
                    ? new Carried { Wires = kept.Wires, Isolines = kept.Isolines }
                    : null;
            }
        }

        /// <summary>
        /// Gives a moved or copied body the wires taken before, transformed as it was. A transformation that turns or mirrors
        /// is left to a new reading, as the box of a turned body does not follow from the box before.
        /// </summary>
        internal static void Carry(Carried carried, DxfEntity entity, GeoTransform3 by)
        {
            if (carried == null || !Is(entity) || !OnlyScalesAndMoves(by))
            {
                return;
            }

            var body = (DxfUnknownEntity)entity;

            if (!body.IsResident)
            {
                return;
            }

            Wires after = carried.Wires.Moved(by);
            Kept kept = Cache.GetOrCreateValue(body);

            lock (kept)
            {
                kept.Wires = after;
                kept.Isolines = carried.Isolines;
                Stamp(body, kept);
            }
        }

        private static bool OnlyScalesAndMoves(GeoTransform3 by)
        {
            double scale = by[0, 0];
            double slack = 1E-12 * Math.Abs(scale);

            if (!(scale > 0.0))
            {
                return false;
            }

            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    if (Math.Abs(by[r, c] - (r == c ? scale : 0.0)) > slack)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Reads the bodies of a drawing just opened, those of every block, and says which of them are not drawn whole. A DXF
        /// keeps no ISOLINES, and AutoCAD 2021 reads one at 8: a DXF with a 3DSOLID or a BODY and no ISOLINES of its own is
        /// given that 8.
        /// </summary>
        internal static IReadOnlyList<string> Opened(DxfDatabase database, bool dxf, CancellationToken stop)
        {
            var bodies = new List<DxfUnknownEntity>();

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                var space = block.EntitySpace;

                for (int i = 0; space != null && i < space.Count; i++)
                {
                    var item = space[i];

                    if (item.Type != "REGION" && DxfUnknownEntity.IsAcisBody(item.Type))
                    {
                        bodies.Add((DxfUnknownEntity)DxfEntity.Of(item));
                    }
                }
            }

            if (bodies.Count == 0)
            {
                return Array.Empty<string>();
            }

            if (
                dxf
                && database.Variable("ISOLINES") == null
                && CadCommands.CanWriteDictionaryVariable(database)
                && bodies.Exists(b => b.DxfName == "3DSOLID" || b.DxfName == "BODY")
            )
            {
                database.Isolines = 8;
            }

            var lost = new SortedDictionary<string, int>(StringComparer.Ordinal);
            int partly = 0;
            int isolines = IsolinesOf(database);

            // Read on every processor, as nothing else has the drawing yet: 5 000 boxes with a hole took 2 s on one of them.
            // The first is read alone, as it has the file look up where the data of its bodies stands.
            Of(bodies[0], isolines);
            Parallel.For(1, bodies.Count, new ParallelOptions { CancellationToken = stop }, i =>
                Of(bodies[i], isolines)
            );

            foreach (DxfUnknownEntity body in bodies)
            {
                stop.ThrowIfCancellationRequested();
                IReadOnlyList<KeyValuePair<string, int>> skipped = Of(body, isolines).Read.Skipped;
                partly += skipped.Count > 0 ? 1 : 0;

                foreach (KeyValuePair<string, int> one in skipped)
                {
                    lost.TryGetValue(one.Key, out int count);
                    lost[one.Key] = count + one.Value;
                }
            }

            if (partly == 0)
            {
                return Array.Empty<string>();
            }

            string kinds = string.Join(
                ", ",
                lost.Select(kind => kind.Key + " " + kind.Value.ToString(CultureInfo.InvariantCulture))
            );
            return new[]
            {
                partly.ToString(CultureInfo.InvariantCulture)
                    + (partly == 1 ? " solid or surface" : " solids or surfaces")
                    + " of this drawing cannot be drawn whole ("
                    + kinds
                    + "). The drawing keeps "
                    + (partly == 1 ? "it as it is." : "them as they are."),
            };
        }
    }
}
