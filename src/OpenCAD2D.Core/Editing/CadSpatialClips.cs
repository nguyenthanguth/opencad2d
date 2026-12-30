using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The SPATIAL_FILTER of a clip as a tool defines it (OpenCAD2D.Mgd's SpatialFilter): points, the normal and height of
    /// their plane, the planes of the depth, and the two matrices as given, where the library's ClipTo makes them of the
    /// reference's placing.
    /// </summary>
    internal static class CadSpatialClips
    {
        private const string Marker = "AcDbSpatialFilter";

        /// <summary>What a definition says; a plane of null is none.</summary>
        internal sealed class Definition
        {
            internal IReadOnlyList<GeoPoint2> Points;
            internal GeoVector3 Normal;
            internal double Elevation;
            internal double? Front;
            internal double? Back;
            internal bool Enabled;
        }

        /// <summary>
        /// The 3 by 4 matrix, row by row, from the world into the clip system of a plane: its axes by AutoCAD's arbitrary axis
        /// rule, the third row the normal as given, not of length one, as AutoCAD 2021 writes it.
        /// </summary>
        internal static double[] ClipMatrix(GeoVector3 normal, double elevation)
        {
            double length = Math.Sqrt(normal.X * normal.X + normal.Y * normal.Y + normal.Z * normal.Z);
            var unit = new GeoVector3(normal.X / length, normal.Y / length, normal.Z / length);
            GeoVector3 across =
                Math.Abs(unit.X) < 1.0 / 64 && Math.Abs(unit.Y) < 1.0 / 64
                    ? new GeoVector3(unit.Z, 0.0, -unit.X)
                    : new GeoVector3(-unit.Y, unit.X, 0.0);
            double size = Math.Sqrt(across.X * across.X + across.Y * across.Y + across.Z * across.Z);
            var x = new GeoVector3(across.X / size, across.Y / size, across.Z / size);
            var y = new GeoVector3(
                unit.Y * x.Z - unit.Z * x.Y,
                unit.Z * x.X - unit.X * x.Z,
                unit.X * x.Y - unit.Y * x.X
            );
            return new[]
            {
                x.X,
                x.Y,
                x.Z,
                0.0,
                y.X,
                y.Y,
                y.Z,
                0.0,
                normal.X,
                normal.Y,
                normal.Z,
                -elevation * length * length + 0.0,
            };
        }

        /// <summary>
        /// Puts a new filter under a name of a dictionary, its matrix into the block the identity, as AutoCAD 2021 writes a
        /// filter a tool defines. Run inside an edit.
        /// </summary>
        internal static DxfSpatialFilter Add(DxfDBDictionary into, string key, Definition definition)
        {
            List<KeyValuePair<int, string>> groups = StateOf(definition, DxfSpatialFilter.Identity()).Groups();
            into.Add(key, "SPATIAL_FILTER", b =>
            {
                b.Group(100, "AcDbFilter");
                b.Group(100, Marker);

                foreach (KeyValuePair<int, string> group in groups)
                {
                    b.Group(group.Key, group.Value);
                }
            });
            into.Item.File.AddClass("SPATIAL_FILTER", Marker, 0);
            into.Item.File.CountClass("SPATIAL_FILTER");
            return (DxfSpatialFilter)into.GetAt(key);
        }

        /// <summary>
        /// Defines a filter anew: its points, plane, depth and whether it is on, the matrix into the block kept as it was; a
        /// clip turned inside out is turned back. Run inside an edit.
        /// </summary>
        internal static void Redefine(DxfSpatialFilter filter, Definition definition)
        {
            filter.IsInverted = false;
            DxfSpatialFilter.State state = StateOf(definition, filter.InverseBlockTransform.ToArray());
            IReadOnlyList<DxfTypedValue> groups = filter.Item.File.GroupsOf(filter.Item);
            int start = 0;

            while (start < groups.Count && !(groups[start].TypeCode == 100 && groups[start].Value.Trim() == Marker))
            {
                start++;
            }

            filter.Item.File.ReplaceTail(filter.Item, start + 1, state.Groups());
        }

        /// <summary>
        /// Turns a clip inside out, or back. The library draws the slit round the extents of the block the reference names,
        /// which for an external reference holds nothing here: it is drawn round the drawing referenced instead, so that what
        /// lies outside the boundary shows however far it goes. Run inside an edit.
        /// </summary>
        /// <param name="filter">The filter.</param>
        /// <param name="inverted">Whether it hides what the boundary holds.</param>
        /// <param name="document">The drawing's document, which reads the drawings referenced; null for one with none.</param>
        internal static void Invert(DxfSpatialFilter filter, bool inverted, CadDocument document)
        {
            // Two corners stay two under the round trip, as AutoCAD 2021 keeps a rectangle there.
            var plain = new List<GeoPoint2>(inverted && !filter.IsInverted ? filter.Points : filter.InvertedBoundary);
            filter.IsInverted = inverted;
            DxfBlockReference reference = inverted ? ReferenceOf(filter) : null;

            if (reference?.BlockTableRecord == null)
            {
                return;
            }

            document ??= CadDocument.From(filter.Item.File.Database);

            if (InvertedRing(document, reference, filter, filter.InvertedBoundary) is IReadOnlyList<GeoPoint2> ring)
            {
                filter.SetPoints(ring);
                MarkInverted(filter, plain);
            }
        }

        /// <summary>
        /// Writes beside the ring of a clip turned inside out what tells AutoCAD 2021 that it is one, as its DXF and DWG files
        /// have it: the XRECORD ACAD_XREC_ROUNDTRIP of the filter's extension dictionary, the boundary as it was picked (two
        /// corners of a rectangle) under ACAD_INVERTEDCLIP_ROUNDTRIP and the ring again under
        /// ACAD_INVERTEDCLIP_ROUNDTRIP_COMPARE. Without it AutoCAD reads an ordinary clip of eleven points. Run inside an edit,
        /// once the filter holds the ring.
        /// </summary>
        /// <param name="filter">The filter, in a drawing, its points the ring.</param>
        /// <param name="boundary">The polygon, or the two corners of a rectangle, in the clip coordinate system.</param>
        internal static void MarkInverted(DxfSpatialFilter filter, IReadOnlyList<GeoPoint2> boundary)
        {
            // Read once: each reading takes the points out of the record anew.
            IReadOnlyList<GeoPoint2> ring = filter.Points;
            var data = new List<DxfTypedValue>((boundary.Count + ring.Count) * 3 + 2);

            void Section(string marker, IReadOnlyList<GeoPoint2> points)
            {
                data.Add(new DxfTypedValue(102, marker));

                foreach (GeoPoint2 point in points)
                {
                    data.Add(new DxfTypedValue(10, DxfSpatialFilter.Real(point.X)));
                    data.Add(new DxfTypedValue(20, DxfSpatialFilter.Real(point.Y)));
                    data.Add(new DxfTypedValue(30, "0.0"));
                }
            }

            Section("ACAD_INVERTEDCLIP_ROUNDTRIP", boundary);
            Section("ACAD_INVERTEDCLIP_ROUNDTRIP_COMPARE", ring);
            WriteRoundTrip(filter, data);
        }

        // Writes the groups of the round trip under the filter.
        private static void WriteRoundTrip(DxfSpatialFilter filter, IReadOnlyList<DxfTypedValue> data)
        {
            filter.CreateExtensionDictionary();
            DxfDBDictionary extension = filter.ExtensionDictionary;

            if (extension.Contains(RoundTrip) && extension.GetAt(RoundTrip) is DxfXrecord kept)
            {
                kept.SetKept(data);
                return;
            }

            extension.Add(RoundTrip, "XRECORD", b =>
            {
                b.Group(100, "AcDbXrecord");
                b.Group(280, "1");

                foreach (DxfTypedValue group in data)
                {
                    b.Group(group.TypeCode, group.Value);
                }
            });
        }

        /// <summary>
        /// Gives the copy of a clipped reference what says its clip is turned inside out: the library's copy of a clip
        /// (<c>KeepClipOf</c>) takes the filter's record and leaves its extension dictionary behind. Run inside an edit.
        /// </summary>
        /// <param name="original">The reference copied.</param>
        /// <param name="copy">The copy, clipped as its original.</param>
        internal static void KeepInverted(DxfBlockReference original, DxfBlockReference copy)
        {
            if (
                !(original.SpatialFilter is DxfSpatialFilter from)
                || !(from.ExtensionDictionary is DxfDBDictionary extension)
                || !extension.Contains(RoundTrip)
                || !(copy.SpatialFilter is DxfSpatialFilter to)
                || to.ExtensionDictionary?.Contains(RoundTrip) == true
            )
            {
                return;
            }

            // The copy holds the points of its original, so that the record is the original's, group for group, as AutoCAD's
            // copy of the filter has it; the points are not read again, which costs as much as the copy of the clip.
            if (extension.GetAt(RoundTrip) is DxfXrecord record)
            {
                WriteRoundTrip(to, record.Data);
            }
        }

        private const string RoundTrip = "ACAD_XREC_ROUNDTRIP";

        /// <summary>
        /// The ring a reference is clipped to as it is shown and picked, in the coordinates of its block
        /// (<see cref="DxfBlockReference.ClipOutline"/>). A clip turned inside out on an external reference is drawn round what
        /// the drawing referenced holds now, as AutoCAD 2021 draws it anew when it reads it: a circle added 2 m away to a
        /// drawing attached at (100, 50) takes the box from (49.75, 9.75)-(1155.25, 895.25) to (-50.25, -75.25)-(3255.25,
        /// 2680.25). The record keeps the points it has.
        /// </summary>
        internal static IReadOnlyList<GeoPoint2> ShownOutline(
            CadDocument document,
            DxfBlockReference reference,
            DxfSpatialFilter filter
        )
        {
            // The filter is read first: looking through the block walks every entity of it and of the blocks it places, for
            // each reference clipped, a fifth of what a REGEN of a drawing with such references made and threw away, and only
            // a clip turned inside out needs it.
            if (
                document != null
                && InvertedPolygon(filter) is IReadOnlyList<GeoPoint2> polygon
                && reference.BlockTableRecord is DxfBlockTableRecord block
                && HoldsReferences(block, new HashSet<string>(StringComparer.OrdinalIgnoreCase))
                && InvertedRing(document, reference, filter, polygon) is IReadOnlyList<GeoPoint2> ring
            )
            {
                return ring.Select(p => filter.ToBlock(p)).Select(p => new GeoPoint2(p.X, p.Y)).ToList();
            }

            return reference.ClipOutline;
        }

        // The boundary of a clip turned inside out, flagged (a tool's) or written as its ring alone (XCLIP's); null for another.
        private static IReadOnlyList<GeoPoint2> InvertedPolygon(DxfSpatialFilter filter)
        {
            if (filter.IsInverted)
            {
                return filter.InvertedBoundary;
            }

            IReadOnlyList<GeoPoint2> points = filter.Points;
            return points.Count > 2 && CadXClips.TryUninvert(points, out IReadOnlyList<GeoPoint2> polygon)
                ? polygon
                : null;
        }

        /// <summary>
        /// The ring of a clip turned inside out, round what the drawings the reference names hold; null where no external
        /// reference is in what it places, whose extents the library knows.
        /// </summary>
        internal static IReadOnlyList<GeoPoint2> InvertedRing(
            CadDocument document,
            DxfBlockReference reference,
            DxfSpatialFilter filter,
            IReadOnlyList<GeoPoint2> boundary
        )
        {
            if (
                !Matrix(filter.InverseBlockTransform).TryGetInverse(out GeoTransform3 outOfBlock, Tolerance.Default)
                || ReferencedExtent(document, reference, Matrix(filter.WorldToClip).Multiply(outOfBlock))
                    is not Extent held
            )
            {
                return null;
            }

            return RingRound(boundary, held);
        }

        /// <summary>The ring of a clip turned inside out round what a box of its clip system holds (<see cref="CadXClips.Inverted"/>).</summary>
        internal static IReadOnlyList<GeoPoint2> RingRound(IReadOnlyList<GeoPoint2> boundary, Extent held) =>
            CadXClips.Inverted(boundary, new GeoPoint2(held.MinX, held.MinY), new GeoPoint2(held.MaxX, held.MaxY));

        /// <summary>The box, in the plane of a clip system, of points put into it; a value, empty until it is given a point.</summary>
        internal struct Extent
        {
            public double MinX;
            public double MinY;
            public double MaxX;
            public double MaxY;
            public bool Any;

            public void Add(double minX, double minY, double maxX, double maxY)
            {
                MinX = Any ? Math.Min(MinX, minX) : minX;
                MinY = Any ? Math.Min(MinY, minY) : minY;
                MaxX = Any ? Math.Max(MaxX, maxX) : maxX;
                MaxY = Any ? Math.Max(MaxY, maxY) : maxY;
                Any = true;
            }
        }

        /// <summary>
        /// The box of the corners of the boxes of what the block of a reference holds, taken in the block's coordinates (those of
        /// the drawing referenced, for an external reference) and put through <paramref name="clip"/>, where an external
        /// reference is among it: its block holds nothing in this drawing, so that the library's extents of the reference are
        /// empty. References nested in it are followed, those to drawings of their own too. Null where no external reference is
        /// in it, or none that is loaded holds anything.
        /// </summary>
        internal static Extent? ReferencedExtent(CadDocument document, DxfBlockReference reference, GeoTransform3 clip)
        {
            DxfBlockTableRecord block = reference.BlockTableRecord;

            if (block == null || !HoldsReferences(block, new HashSet<string>(StringComparer.OrdinalIgnoreCase)))
            {
                return null;
            }

            var held = default(Extent);
            Gather(document, block, document.DrawingFolder, GeoTransform3.Identity, clip, ref held, 0);
            return held.Any ? held : (Extent?)null;
        }

        // Whether a block is an external reference or places one, however deep.
        private static bool HoldsReferences(DxfBlockTableRecord block, HashSet<string> seen) =>
            block.IsFromExternalReference
            || (
                seen.Add(block.Name)
                && block
                    .OfType<DxfBlockReference>()
                    .Any(r => r.BlockTableRecord != null && HoldsReferences(r.BlockTableRecord, seen))
            );

        /// <summary>
        /// What is worked out once of a drawing referenced, which is read once and not changed (a reload reads another): the
        /// references in it that place drawings of their own, and, for each way its objects have been put into a clip system,
        /// the box of the others. Without it every display built over a clip turned inside out walked the whole drawing: 0.6 s
        /// of a REGEN of 0.9 s for 500,000 lines.
        /// </summary>
        private sealed class Walked
        {
            // One box a placing of the drawing with a clip of its own: 4096 of them are a megabyte or two.
            private const int Kept = 4096;

            private readonly Dictionary<(GeoTransform3, GeoTransform3), Extent> _boxes =
                new Dictionary<(GeoTransform3, GeoTransform3), Extent>();
            private List<DxfBlockReference> _referring;

            public (Extent Own, List<DxfBlockReference> Referring) Of(
                CadXrefContent content,
                GeoTransform3 into,
                GeoTransform3 clip
            )
            {
                lock (_boxes)
                {
                    if (_referring != null && _boxes.TryGetValue((into, clip), out Extent own))
                    {
                        return (own, _referring);
                    }

                    own = default;
                    var referring = new List<DxfBlockReference>();

                    foreach ((DxfEntity entity, GeoAabb3? box) in content.BoxedObjects())
                    {
                        if (Refers(entity, out DxfBlockReference inner))
                        {
                            referring.Add(inner);
                        }
                        else
                        {
                            Take(entity, box, into, clip, ref own);
                        }
                    }

                    // A grip dragged asks for a new one at every move.
                    if (_boxes.Count >= Kept)
                    {
                        _boxes.Clear();
                    }

                    _referring = referring;
                    _boxes[(into, clip)] = own;
                    return (own, referring);
                }
            }
        }

        private static readonly ConditionalWeakTable<CadXrefContent, Walked> Contents =
            new ConditionalWeakTable<CadXrefContent, Walked>();

        // Whether an object of a block is a reference to a drawing, or to a block that places one.
        private static bool Refers(DxfEntity entity, out DxfBlockReference reference)
        {
            reference = entity as DxfBlockReference;
            return reference != null
                && !(reference is DxfMInsertBlock)
                && reference.BlockTableRecord is DxfBlockTableRecord child
                && HoldsReferences(child, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        }

        // Adds the eight corners of an object's box, put through the two transformations.
        private static void Take(
            DxfEntity entity,
            GeoAabb3? box,
            GeoTransform3 into,
            GeoTransform3 clip,
            ref Extent held
        )
        {
            GeoAabb3 extents;

            if (box.HasValue)
            {
                extents = box.Value;
            }
            else
            {
                try
                {
                    extents = entity.GeometricExtents;
                }
                catch (InvalidOperationException)
                {
                    // What has no extents, as a ray, bounds nothing.
                    return;
                }
            }

            if (extents.IsEmpty)
            {
                return;
            }

            for (int corner = 0; corner < 8; corner++)
            {
                GeoPoint3 at = clip.Transform(
                    into.Transform(
                        new GeoPoint3(
                            (corner & 1) == 0 ? extents.Min.X : extents.Max.X,
                            (corner & 2) == 0 ? extents.Min.Y : extents.Max.Y,
                            (corner & 4) == 0 ? extents.Min.Z : extents.Max.Z
                        )
                    )
                );
                held.Add(at.X, at.Y, at.X, at.Y);
            }
        }

        // The box of what a block holds, put through the transformations; the depth ends a chain that goes round.
        private static void Gather(
            CadDocument document,
            DxfBlockTableRecord block,
            string folder,
            GeoTransform3 into,
            GeoTransform3 clip,
            ref Extent held,
            int depth
        )
        {
            IEnumerable<DxfBlockReference> referring;

            if (block.IsFromExternalReference)
            {
                CadXrefContent content = document.Xrefs.ContentOf(block, folder, out _);

                if (content?.Database == null)
                {
                    return;
                }

                (Extent own, List<DxfBlockReference> inside) = Contents
                    .GetOrCreateValue(content)
                    .Of(content, into, clip);

                if (own.Any)
                {
                    held.Add(own.MinX, own.MinY, own.MaxX, own.MaxY);
                }

                referring = inside;
                folder = System.IO.Path.GetDirectoryName(content.FullPath);
            }
            else
            {
                var inside = new List<DxfBlockReference>();

                foreach (DxfEntity entity in block)
                {
                    if (Refers(entity, out DxfBlockReference inner))
                    {
                        inside.Add(inner);
                    }
                    else
                    {
                        Take(entity, null, into, clip, ref held);
                    }
                }

                referring = inside;
            }

            foreach (DxfBlockReference inner in referring)
            {
                if (depth >= 16)
                {
                    break;
                }

                DxfBlockTableRecord child = inner.BlockTableRecord;
                CadXrefContent named = child.IsFromExternalReference
                    ? document.Xrefs.ContentOf(child, folder, out _)
                    : null;

                if (!child.IsFromExternalReference || named?.Database != null)
                {
                    GeoTransform3 placed = into.Multiply(CadDocument.PlacingOf(inner, named));
                    Gather(document, child, folder, placed, clip, ref held, depth + 1);
                }
            }
        }

        private static GeoTransform3 Matrix(IReadOnlyList<double> rows) =>
            new GeoTransform3(
                new[,]
                {
                    { rows[0], rows[1], rows[2], rows[3] },
                    { rows[4], rows[5], rows[6], rows[7] },
                    { rows[8], rows[9], rows[10], rows[11] },
                    { 0.0, 0.0, 0.0, 1.0 },
                }
            );

        /// <summary>The block reference whose dictionary ACAD_FILTER holds a filter; null for none.</summary>
        internal static DxfBlockReference ReferenceOf(DxfSpatialFilter filter)
        {
            DxfDBObject at = filter;
            DxfDatabase database = filter.Item?.File?.Database;

            // The filter, the dictionary ACAD_FILTER, the extension dictionary, the reference.
            for (int up = 0; up < 3; up++)
            {
                if (
                    database == null
                    || string.IsNullOrEmpty(at.OwnerHandle)
                    || !database.TryGetObject(at.OwnerHandle, out at)
                )
                {
                    return null;
                }
            }

            return at as DxfBlockReference;
        }

        private static DxfSpatialFilter.State StateOf(Definition definition, double[] inverse) =>
            new DxfSpatialFilter.State
            {
                Points = new List<GeoPoint2>(definition.Points),
                Normal = definition.Normal,
                Enabled = definition.Enabled,
                Front = definition.Front,
                Back = definition.Back,
                Inverse = inverse,
                Clip = ClipMatrix(definition.Normal, definition.Elevation),
            };
    }
}
