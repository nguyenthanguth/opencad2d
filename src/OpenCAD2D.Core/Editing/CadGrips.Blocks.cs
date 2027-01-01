using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Internal role metadata carried by a <see cref="CadGrip"/> when dragging it targets a sub-part of a block reference
    /// (an unlocked attribute, a GRIPBLOCK 1 sub-entity, or an associative array parameter) or a second point of text.
    /// </summary>
    internal enum CadGripRole
    {
        None,
        TextSecondPoint,
        BlockAttribute,
        BlockAttributeSecondPoint,
        BlockSubEntity,
        ArrayColumnCount,
        ArrayColumnSpacing,
        ArrayRowCount,
        ArrayRowSpacing,
        ArrayRowAndColumnCount,
        ArrayPolarRadius,
        ArrayPolarItemAngle,
        ArrayPolarFillAngle,
        ArrayPolarRowCount,
        ArrayPolarRowSpacing,
        ArrayPathItemSpacing,
        ArrayPathRowCount,
        ArrayPathRowSpacing,
    }

    /// <summary>
    /// The grips of block references (unlocked visible attributes, GRIPBLOCK 1 sub-entity grips, and associative arrays)
    /// together with the shared text/attribute grip helpers.
    /// </summary>
    public static partial class CadGrips
    {
        private const int MaxBlockGripDepth = 16;
        private const int MaxBlockSubEntityGrips = 4096;

        /// <summary>Whether a text or attribute uses Aligned (72 = 3) or Fit (72 = 5) horizontal alignment on its baseline.</summary>
        private static bool IsAlignedOrFit(DxfDBText text) =>
            text.VerticalMode == DxfTextVerticalMode.TextBase
            && (
                text.HorizontalMode == DxfTextHorizontalMode.TextAlign
                || text.HorizontalMode == DxfTextHorizontalMode.TextFit
            );

        /// <summary>
        /// Emits the grips of a single-line text, attribute definition or single-line attribute: one grip at
        /// <see cref="DxfDBText.Position"/> for Left-Baseline, two grips (<see cref="DxfDBText.Position"/> then
        /// <see cref="DxfDBText.AlignmentPoint"/>) for Aligned/Fit, and two grips (<see cref="DxfDBText.AlignmentPoint"/> then
        /// <see cref="DxfDBText.Position"/>) for every other justification.
        /// </summary>
        private static void TextGrips(DxfDBText text, Action<GeoPoint2, bool> add)
        {
            if (IsLeftOnBaseline(text))
            {
                add(new GeoPoint2(text.Position.X, text.Position.Y), false);
                return;
            }

            if (IsAlignedOrFit(text))
            {
                add(new GeoPoint2(text.Position.X, text.Position.Y), false);
                add(new GeoPoint2(text.AlignmentPoint.X, text.AlignmentPoint.Y), true);
                return;
            }

            add(new GeoPoint2(text.AlignmentPoint.X, text.AlignmentPoint.Y), false);
            add(new GeoPoint2(text.Position.X, text.Position.Y), true);
        }

        /// <summary>
        /// Applies a grip drag on a <see cref="DxfDBText"/> (TEXT, ATTDEF or single-line ATTRIB): Aligned and Fit reshape
        /// between the two endpoints (updating rotation and height/width factor); all other justifications translate the whole
        /// text by <paramref name="to"/> minus <paramref name="from"/>.
        /// </summary>
        private static bool TryApplyTextDrag(
            DxfDBText text,
            bool isSecondPoint,
            GeoPoint2 from,
            GeoPoint2 to,
            out string refusal
        )
        {
            refusal = null;

            if (!IsAlignedOrFit(text))
            {
                var shift = new GeoVector3(to.X - from.X, to.Y - from.Y, 0.0);
                text.TransformBy(GeoTransform3.Translation(shift));
                return true;
            }

            GeoPoint3 oldPos = text.Position;
            GeoPoint3 oldAlign = text.AlignmentPoint;
            double oldDist = (new GeoPoint2(oldAlign.X, oldAlign.Y) - new GeoPoint2(oldPos.X, oldPos.Y)).Length;
            GeoPoint3 newPos = isSecondPoint ? oldPos : new GeoPoint3(to.X, to.Y, oldPos.Z);
            GeoPoint3 newAlign = isSecondPoint ? new GeoPoint3(to.X, to.Y, oldAlign.Z) : oldAlign;
            GeoVector2 span = new GeoPoint2(newAlign.X, newAlign.Y) - new GeoPoint2(newPos.X, newPos.Y);
            double newDist = span.Length;

            if (!(newDist > Tolerance.Default.EqualPoint) || !Guard.IsFinite(newDist))
            {
                refusal = CadTexts.Get("error.grips.aligned-or-fitted-text-needs-two");
                return false;
            }

            double oldHeight = text.Height;
            double oldWidth = text.WidthFactor;

            if (isSecondPoint)
            {
                text.AlignmentPoint = newAlign;
            }
            else
            {
                text.Position = newPos;
            }

            bool below = text.Normal.Z < 0.0;
            double angle = below ? Math.Atan2(span.Y, -span.X) : Math.Atan2(span.Y, span.X);
            text.Rotation = Normalize(angle);

            // When no font is loaded to refit automatically, scale height (Aligned) or width factor (Fit) proportionally.
            if (oldDist > Tolerance.Default.EqualPoint)
            {
                double ratio = newDist / oldDist;

                if (
                    text.HorizontalMode == DxfTextHorizontalMode.TextAlign
                    && Math.Abs(text.Height - oldHeight) <= 1E-12
                    && Guard.IsFinite(oldHeight * ratio)
                    && oldHeight * ratio > Tolerance.Default.EqualPoint
                )
                {
                    text.Height = oldHeight * ratio;
                }
                else if (
                    text.HorizontalMode == DxfTextHorizontalMode.TextFit
                    && Math.Abs(text.WidthFactor - oldWidth) <= 1E-12
                    && Guard.IsFinite(oldWidth * ratio)
                    && oldWidth * ratio > Tolerance.Default.EqualPoint
                )
                {
                    text.WidthFactor = oldWidth * ratio;
                }
            }

            return true;
        }

        /// <summary>
        /// Emits grips for visible, position-unlocked attributes of a block reference (honouring <c>$ATTMODE</c>: 0 none,
        /// 1 non-invisible, 2 all), as AutoCAD 2021 shows them even when <c>GRIPBLOCK = 0</c>.
        /// </summary>
        private static void BlockAttributeGrips(DxfBlockReference insert, List<CadGrip> grips)
        {
            int attmode = insert.Item?.File?.Database?.Attmode ?? 1;

            if (attmode == 0)
            {
                return;
            }

            int index = 0;

            foreach (DxfAttributeReference attribute in insert.AttributeCollection)
            {
                int currentIndex = index++;

                if (
                    attribute.IsErased
                    || attribute.LockPositionInBlock
                    || (attmode == 1 && attribute.Invisible)
                    || !IsPlan(attribute.Normal)
                )
                {
                    continue;
                }

                if (attribute.IsMTextAttribute)
                {
                    DxfMText embedded = attribute.MTextAttribute;
                    GeoPoint3 at =
                        embedded != null ? embedded.Location
                        : IsLeftOnBaseline(attribute) ? attribute.Position
                        : attribute.AlignmentPoint;
                    grips.Add(
                        new CadGrip(
                            grips.Count,
                            CadGripKind.Insertion,
                            new GeoPoint2(at.X, at.Y),
                            default(GeoVector2),
                            CadGripRole.BlockAttribute,
                            currentIndex
                        )
                    );
                    continue;
                }

                TextGrips(attribute, (pt, second) =>
                    grips.Add(
                        new CadGrip(
                            grips.Count,
                            CadGripKind.Insertion,
                            pt,
                            default(GeoVector2),
                            second ? CadGripRole.BlockAttributeSecondPoint : CadGripRole.BlockAttribute,
                            currentIndex
                        )
                    )
                );
            }
        }

        /// <summary>Drags an unlocked attribute grip on a block reference, moving or reshaping only that attribute.</summary>
        private static CadEditResult DragBlockAttribute(
            CadDocument document,
            DxfBlockReference insert,
            string handle,
            CadGrip grip,
            GeoPoint2 to,
            string property,
            string was,
            string went
        )
        {
            List<DxfAttributeReference> attributes = insert.AttributeCollection.ToList();

            if (grip.SubIndex < 0 || grip.SubIndex >= attributes.Count)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-block-reference-has-no-attribute"));
            }

            DxfAttributeReference attribute = attributes[grip.SubIndex];

            if (attribute.IsErased || attribute.LockPositionInBlock)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-attribute-position-is-locked"));
            }

            if (CadLayerEditor.IsLocked(document.Database, attribute.Layer))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.on-locked-layer"));
            }

            bool isSecond = grip.Role == CadGripRole.BlockAttributeSecondPoint;

            if (!attribute.IsMTextAttribute && IsAlignedOrFit(attribute))
            {
                GeoPoint3 other = isSecond ? attribute.Position : attribute.AlignmentPoint;

                if (!((to - new GeoPoint2(other.X, other.Y)).Length > Tolerance.Default.EqualPoint))
                {
                    return CadEditResult.Refuse(CadTexts.Get("error.grips.aligned-or-fitted-text-needs-two"));
                }
            }

            int attrIndex = grip.SubIndex;
            GeoPoint2 from = grip.Point;
            return Reshape(document, handle, property, was, went, () =>
            {
                var written = (DxfBlockReference)document.FindEntity(handle);
                DxfAttributeReference target = written.AttributeCollection.ElementAtOrDefault(attrIndex);

                if (target == null || target.IsErased)
                {
                    return false;
                }

                if (target.IsMTextAttribute)
                {
                    var shift = new GeoVector3(to.X - from.X, to.Y - from.Y, 0.0);
                    target.TransformBy(GeoTransform3.Translation(shift));
                    return true;
                }

                return TryApplyTextDrag(target, isSecond, from, to, out _);
            });
        }

        /// <summary>
        /// Appends grips of objects inside a block reference when <c>GRIPBLOCK = 1</c> (skipping dynamic blocks and
        /// associative arrays, and skipping <see cref="DxfAttributeDefinition"/> which is represented by attributes).
        /// </summary>
        private static void AppendBlockSubEntityGrips(
            DxfBlockReference insert,
            double unitsPerPixel,
            List<CadGrip> grips
        )
        {
            DxfBlockTableRecord definition = insert.BlockTableRecord;

            if (definition == null)
            {
                return;
            }

            DxfDatabase database = insert.Item?.File?.Database;

            if (database != null && CadArrays.Find(database, insert, collectModifyActions: false) != null)
            {
                return;
            }

            if (CadDynamicBlocks.GripsOf(insert).Count > 0)
            {
                return;
            }

            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrEmpty(definition.Name))
            {
                visited.Add(definition.Name);
            }

            var grid = new GripPointGrid(Tolerance.Default.EqualPoint);

            for (int i = 0; i < grips.Count; i++)
            {
                grid.AddIfDistinct(grips[i].Point);
            }

            CollectBlockSubEntityGrips(definition, insert.BlockTransform, unitsPerPixel, 0, visited, grid, grips);
        }

        private static void CollectBlockSubEntityGrips(
            DxfBlockTableRecord definition,
            GeoTransform3 toWorld,
            double unitsPerPixel,
            int depth,
            HashSet<string> visited,
            GripPointGrid grid,
            List<CadGrip> grips
        )
        {
            if (depth >= MaxBlockGripDepth || grips.Count >= MaxBlockSubEntityGrips)
            {
                return;
            }

            double scale = TransformScale2d(toWorld);
            double childUpp = scale > 1E-12 ? unitsPerPixel / scale : unitsPerPixel;

            foreach (DxfEntity child in definition)
            {
                if (grips.Count >= MaxBlockSubEntityGrips)
                {
                    return;
                }

                if (child == null || child.IsErased || child is DxfAttributeDefinition)
                {
                    continue;
                }

                if (child is DxfBlockReference nested)
                {
                    DxfBlockTableRecord nestedDef = nested.BlockTableRecord;
                    string nestedName = nestedDef?.Name;

                    if (nestedDef != null && (string.IsNullOrEmpty(nestedName) || visited.Add(nestedName)))
                    {
                        CollectBlockSubEntityGrips(
                            nestedDef,
                            toWorld.Multiply(nested.BlockTransform),
                            unitsPerPixel,
                            depth + 1,
                            visited,
                            grid,
                            grips
                        );

                        if (!string.IsNullOrEmpty(nestedName))
                        {
                            visited.Remove(nestedName);
                        }
                    }

                    continue;
                }

                // The points of a spline and the ends of a helix stand at heights of their own, which a tilted block moves
                // on the sheet: a spline is read where the block puts it, a helix's ends are taken there with their heights.
                DxfEntity read = child;
                GeoTransform3 placing = toWorld;

                if (child is DxfSpline spline && (Math.Abs(toWorld[0, 2]) > 1E-9 || Math.Abs(toWorld[1, 2]) > 1E-9))
                {
                    read = spline.GetTransformedCopy(toWorld);
                    placing = GeoTransform3.Identity;
                }

                IReadOnlyList<CadGrip> childGrips = OfAt(read, childUpp);
                IReadOnlyList<GeoPoint3> ends = child is DxfHelix helix ? CadHelix.Ends(helix) : null;

                for (int i = 0; i < childGrips.Count && grips.Count < MaxBlockSubEntityGrips; i++)
                {
                    CadGrip cg = childGrips[i];

                    // A grip inside a block moves the whole block: a control of the object inside has nothing to act on. A clip
                    // corner of an image or an underlay is left as a plain point; a clip arrow and a spline's method
                    // triangle are left out.
                    if (cg.Kind == CadGripKind.ClipFlip || cg.Kind == CadGripKind.SplineMethod)
                    {
                        continue;
                    }

                    GeoPoint3 worldPt = placing.Transform(
                        ends != null && i < ends.Count ? ends[i] : new GeoPoint3(cg.Point.X, cg.Point.Y, 0.0)
                    );
                    var pt = new GeoPoint2(worldPt.X, worldPt.Y);

                    if (!grid.AddIfDistinct(pt))
                    {
                        continue;
                    }

                    GeoVector2 dir = default;

                    if (cg.Direction.Length > 1E-12)
                    {
                        GeoVector3 worldDir = placing.Transform(new GeoVector3(cg.Direction.X, cg.Direction.Y, 0.0));
                        double len = Math.Sqrt(worldDir.X * worldDir.X + worldDir.Y * worldDir.Y);

                        if (len > 1E-12)
                        {
                            dir = new GeoVector2(worldDir.X / len, worldDir.Y / len);
                        }
                    }

                    CadGripKind kind = cg.Kind == CadGripKind.ClipVertex ? CadGripKind.Vertex : cg.Kind;
                    grips.Add(new CadGrip(grips.Count, kind, pt, dir, CadGripRole.BlockSubEntity, -1));
                }
            }
        }

        private sealed class GripPointGrid
        {
            private readonly double _tolerance;
            private readonly double _inverseCell;
            private readonly Dictionary<CellKey, List<GeoPoint2>> _cells = new Dictionary<CellKey, List<GeoPoint2>>();

            public GripPointGrid(double tolerance)
            {
                _tolerance = tolerance;
                _inverseCell = tolerance > 0.0 ? 0.5 / tolerance : 0.5E9;
            }

            public bool AddIfDistinct(GeoPoint2 point)
            {
                long cx = CellOf(point.X);
                long cy = CellOf(point.Y);

                for (long dx = -1; dx <= 1; dx++)
                {
                    for (long dy = -1; dy <= 1; dy++)
                    {
                        if (_cells.TryGetValue(new CellKey(cx + dx, cy + dy), out List<GeoPoint2> bucket))
                        {
                            for (int i = 0; i < bucket.Count; i++)
                            {
                                if ((bucket[i] - point).Length <= _tolerance)
                                {
                                    return false;
                                }
                            }
                        }
                    }
                }

                var key = new CellKey(cx, cy);

                if (!_cells.TryGetValue(key, out List<GeoPoint2> cell))
                {
                    cell = new List<GeoPoint2>(1);
                    _cells[key] = cell;
                }

                cell.Add(point);
                return true;
            }

            private long CellOf(double value)
            {
                const double MaxCell = 1E15;
                double scaled = Math.Floor(value * _inverseCell);

                if (double.IsNaN(scaled) || scaled <= -MaxCell)
                {
                    return (long)-MaxCell;
                }

                if (scaled >= MaxCell)
                {
                    return (long)MaxCell;
                }

                return (long)scaled;
            }

            private readonly struct CellKey : IEquatable<CellKey>
            {
                private readonly long _x;
                private readonly long _y;

                public CellKey(long x, long y)
                {
                    _x = x;
                    _y = y;
                }

                public bool Equals(CellKey other) => _x == other._x && _y == other._y;

                public override bool Equals(object obj) => obj is CellKey other && Equals(other);

                public override int GetHashCode()
                {
                    unchecked
                    {
                        return (_x.GetHashCode() * 397) ^ _y.GetHashCode();
                    }
                }
            }
        }

        private static double TransformScale2d(GeoTransform3 transform)
        {
            GeoVector3 ex = transform.Transform(new GeoVector3(1.0, 0.0, 0.0));
            GeoVector3 ey = transform.Transform(new GeoVector3(0.0, 1.0, 0.0));
            double area = Math.Abs(ex.X * ey.Y - ex.Y * ey.X);
            return Math.Sqrt(area);
        }

        /// <summary>Reads an associative array's parameters once for grip computation without scanning all item records.</summary>
        private static CadAssocArray TryReadAssociativeArrayForGrips(
            DxfBlockReference insert,
            out List<CadArrayItem> items
        )
        {
            items = null;
            DxfDatabase database = insert.Item?.File?.Database;

            if (database == null || !CadArrays.Holds(database))
            {
                return null;
            }

            CadArrays.Record record = CadArrays.Find(database, insert, collectModifyActions: false);
            return record == null ? null : CadArrays.ReadArray(database, record, out items, readItems: false);
        }

        /// <summary>
        /// Emits parameter grips for an associative array (<c>ARRAYRECT</c>, <c>ARRAYPOLAR</c>, <c>ARRAYPATH</c>),
        /// leaving the base point (<see cref="CadGripKind.Insertion"/>) intact.
        /// </summary>
        private static void AssociativeArrayGrips(
            DxfBlockReference insert,
            CadAssocArray array,
            List<CadArrayItem> items,
            List<CadGrip> grips
        )
        {
            GeoTransform3 toWorld = insert.BlockTransform;
            double least = Tolerance.Default.EqualPoint;

            void AddWorld(CadGripKind kind, GeoPoint3 local, GeoVector2 localDir, CadGripRole role)
            {
                GeoPoint3 world = toWorld.Transform(local);
                GeoVector2 dir = default;

                if (localDir.Length > 1E-12)
                {
                    GeoVector3 wd = toWorld.Transform(new GeoVector3(localDir.X, localDir.Y, 0.0));
                    double len = Math.Sqrt(wd.X * wd.X + wd.Y * wd.Y);

                    if (len > 1E-12)
                    {
                        dir = new GeoVector2(wd.X / len, wd.Y / len);
                    }
                }

                grips.Add(new CadGrip(grips.Count, kind, new GeoPoint2(world.X, world.Y), dir, role, -1));
            }

            switch (array.Kind)
            {
                case CadArrayKind.Rectangular:
                {
                    var colAxis = new GeoVector2(Math.Cos(array.RowAngle), Math.Sin(array.RowAngle));
                    double rowAng = array.RowAngle + array.AxesAngle;
                    var rowAxis = new GeoVector2(Math.Cos(rowAng), Math.Sin(rowAng));

                    double colSpan = (array.Columns > 1 ? array.Columns - 1 : 1) * array.ColumnSpacing;
                    double rowSpan = (array.Rows > 1 ? array.Rows - 1 : 1) * array.RowSpacing;

                    if (Math.Abs(colSpan) > least)
                    {
                        AddWorld(
                            CadGripKind.End,
                            new GeoPoint3(colAxis.X * colSpan, colAxis.Y * colSpan, 0.0),
                            colAxis,
                            CadGripRole.ArrayColumnCount
                        );
                    }

                    if (array.Columns > 2 && Math.Abs(array.ColumnSpacing) > least)
                    {
                        AddWorld(
                            CadGripKind.End,
                            new GeoPoint3(colAxis.X * array.ColumnSpacing, colAxis.Y * array.ColumnSpacing, 0.0),
                            colAxis,
                            CadGripRole.ArrayColumnSpacing
                        );
                    }

                    if (Math.Abs(rowSpan) > least)
                    {
                        AddWorld(
                            CadGripKind.End,
                            new GeoPoint3(rowAxis.X * rowSpan, rowAxis.Y * rowSpan, 0.0),
                            rowAxis,
                            CadGripRole.ArrayRowCount
                        );
                    }

                    if (array.Rows > 2 && Math.Abs(array.RowSpacing) > least)
                    {
                        AddWorld(
                            CadGripKind.End,
                            new GeoPoint3(rowAxis.X * array.RowSpacing, rowAxis.Y * array.RowSpacing, 0.0),
                            rowAxis,
                            CadGripRole.ArrayRowSpacing
                        );
                    }

                    if (array.Columns > 1 && array.Rows > 1 && Math.Abs(colSpan) > least && Math.Abs(rowSpan) > least)
                    {
                        AddWorld(
                            CadGripKind.Corner,
                            new GeoPoint3(
                                colAxis.X * colSpan + rowAxis.X * rowSpan,
                                colAxis.Y * colSpan + rowAxis.Y * rowSpan,
                                0.0
                            ),
                            default,
                            CadGripRole.ArrayRowAndColumnCount
                        );
                    }

                    break;
                }

                case CadArrayKind.Polar:
                {
                    double radius = array.Radius;

                    if (!(radius > least))
                    {
                        break;
                    }

                    double start = array.StartAngle;
                    double dir = array.Clockwise ? -1.0 : 1.0;
                    GeoPoint3 origin = array.Origin;

                    AddWorld(
                        CadGripKind.Quadrant,
                        array.BasePoint,
                        new GeoVector2(Math.Cos(start), Math.Sin(start)),
                        CadGripRole.ArrayPolarRadius
                    );

                    if (array.Items > 1 && array.Between > 1E-9)
                    {
                        double ang1 = start + dir * array.Between;
                        AddWorld(
                            CadGripKind.End,
                            new GeoPoint3(
                                origin.X + radius * Math.Cos(ang1),
                                origin.Y + radius * Math.Sin(ang1),
                                origin.Z
                            ),
                            new GeoVector2(-dir * Math.Sin(ang1), dir * Math.Cos(ang1)),
                            CadGripRole.ArrayPolarItemAngle
                        );
                    }

                    if (array.Items > 2 && array.Fill > 1E-9 && array.Fill < 2.0 * Math.PI - 1E-9)
                    {
                        double angLast = start + dir * array.Fill;
                        AddWorld(
                            CadGripKind.End,
                            new GeoPoint3(
                                origin.X + radius * Math.Cos(angLast),
                                origin.Y + radius * Math.Sin(angLast),
                                origin.Z
                            ),
                            new GeoVector2(-dir * Math.Sin(angLast), dir * Math.Cos(angLast)),
                            CadGripRole.ArrayPolarFillAngle
                        );
                    }

                    if (array.Rows > 1 && Math.Abs(array.RowSpacing) > least)
                    {
                        double rLast = radius + (array.Rows - 1) * array.RowSpacing;
                        AddWorld(
                            CadGripKind.End,
                            new GeoPoint3(
                                origin.X + rLast * Math.Cos(start),
                                origin.Y + rLast * Math.Sin(start),
                                origin.Z
                            ),
                            new GeoVector2(Math.Cos(start), Math.Sin(start)),
                            CadGripRole.ArrayPolarRowCount
                        );
                    }

                    if (array.Rows > 2 && Math.Abs(array.RowSpacing) > least)
                    {
                        double r1 = radius + array.RowSpacing;
                        AddWorld(
                            CadGripKind.End,
                            new GeoPoint3(origin.X + r1 * Math.Cos(start), origin.Y + r1 * Math.Sin(start), origin.Z),
                            new GeoVector2(Math.Cos(start), Math.Sin(start)),
                            CadGripRole.ArrayPolarRowSpacing
                        );
                    }

                    break;
                }

                case CadArrayKind.Path:
                {
                    CadArrayItem item00 = items.FirstOrDefault(it => it.Index == 0 && it.Row == 0 && it.Level == 0);

                    if (item00 == null)
                    {
                        break;
                    }

                    if (!array.Divide && array.Items > 1)
                    {
                        CadArrayItem item10 = items.FirstOrDefault(it => it.Index == 1 && it.Row == 0 && it.Level == 0);

                        if (item10 != null)
                        {
                            GeoPoint3 p10 = item10.Matrix.Transform(GeoPoint3.Origin);
                            AddWorld(CadGripKind.End, p10, default, CadGripRole.ArrayPathItemSpacing);
                        }
                    }

                    if (array.Rows > 1)
                    {
                        CadArrayItem lastRow = items.FirstOrDefault(it =>
                            it.Index == 0 && it.Row == array.Rows - 1 && it.Level == 0
                        );

                        if (lastRow != null)
                        {
                            GeoPoint3 pLast = lastRow.Matrix.Transform(GeoPoint3.Origin);
                            AddWorld(CadGripKind.End, pLast, default, CadGripRole.ArrayPathRowCount);
                        }
                    }

                    if (array.Rows > 2)
                    {
                        CadArrayItem row1 = items.FirstOrDefault(it => it.Index == 0 && it.Row == 1 && it.Level == 0);

                        if (row1 != null)
                        {
                            GeoPoint3 p1 = row1.Matrix.Transform(GeoPoint3.Origin);
                            AddWorld(CadGripKind.End, p1, default, CadGripRole.ArrayPathRowSpacing);
                        }
                    }

                    break;
                }
            }
        }

        /// <summary>Drags an associative array parameter grip and rebuilds the array in one undo step.</summary>
        private static CadEditResult DragArrayGrip(
            CadDocument document,
            DxfBlockReference insert,
            string handle,
            CadGrip grip,
            GeoPoint2 to,
            string property,
            string was,
            string went
        )
        {
            CadArrays.Record record = CadArrays.Find(document.Database, insert);

            if (record == null)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-entity-is-no-associative-array"));
            }

            CadAssocArray array = CadArrays.ReadArray(document, record, out List<CadArrayItem> items);

            if (array == null)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-associative-array-cannot-be-edited"));
            }

            if (!insert.BlockTransform.TryGetInverse(out GeoTransform3 toLocal, Tolerance.Default))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-array-transform-is-not-invertible"));
            }

            GeoPoint3 local = toLocal.Transform(new GeoPoint3(to.X, to.Y, 0.0));
            double least = Tolerance.Default.EqualPoint;
            double turnBefore = array.SourceTurn();

            switch (grip.Role)
            {
                case CadGripRole.ArrayColumnCount:
                case CadGripRole.ArrayColumnSpacing:
                case CadGripRole.ArrayRowCount:
                case CadGripRole.ArrayRowSpacing:
                case CadGripRole.ArrayRowAndColumnCount:
                {
                    var colAxis = new GeoVector2(Math.Cos(array.RowAngle), Math.Sin(array.RowAngle));
                    double rowAng = array.RowAngle + array.AxesAngle;
                    var rowAxis = new GeoVector2(Math.Cos(rowAng), Math.Sin(rowAng));
                    double det = colAxis.X * rowAxis.Y - colAxis.Y * rowAxis.X;

                    if (Math.Abs(det) <= 1E-12)
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.the-array-axes-are-collinear"));
                    }

                    double uCoord = (local.X * rowAxis.Y - local.Y * rowAxis.X) / det;
                    double vCoord = (colAxis.X * local.Y - colAxis.Y * local.X) / det;

                    if (grip.Role == CadGripRole.ArrayColumnCount || grip.Role == CadGripRole.ArrayRowAndColumnCount)
                    {
                        if (Math.Abs(array.ColumnSpacing) <= least)
                        {
                            return CadEditResult.Refuse(CadTexts.Get("error.grips.column-spacing-cannot-be-zero"));
                        }

                        array.Columns = Math.Max(1, (int)Math.Round(uCoord / array.ColumnSpacing) + 1);
                    }

                    if (grip.Role == CadGripRole.ArrayColumnSpacing)
                    {
                        if (!(Math.Abs(uCoord) > least) || !Guard.IsFinite(uCoord))
                        {
                            return CadEditResult.Refuse(CadTexts.Get("error.grips.column-spacing-must-be-nonzero"));
                        }

                        array.ColumnSpacing = uCoord;
                    }

                    if (grip.Role == CadGripRole.ArrayRowCount || grip.Role == CadGripRole.ArrayRowAndColumnCount)
                    {
                        if (Math.Abs(array.RowSpacing) <= least)
                        {
                            return CadEditResult.Refuse(CadTexts.Get("error.grips.row-spacing-cannot-be-zero"));
                        }

                        array.Rows = Math.Max(1, (int)Math.Round(vCoord / array.RowSpacing) + 1);
                    }

                    if (grip.Role == CadGripRole.ArrayRowSpacing)
                    {
                        if (!(Math.Abs(vCoord) > least) || !Guard.IsFinite(vCoord))
                        {
                            return CadEditResult.Refuse(CadTexts.Get("error.grips.row-spacing-must-be-nonzero"));
                        }

                        array.RowSpacing = vCoord;
                    }

                    break;
                }

                case CadGripRole.ArrayPolarRadius:
                {
                    var d = new GeoVector2(local.X - array.Origin.X, local.Y - array.Origin.Y);

                    if (!(d.Length > least) || !Guard.IsFinite(d.Length))
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.a-polar-array-needs-a-radius"));
                    }

                    array.BasePoint = new GeoPoint3(local.X, local.Y, array.BasePoint.Z);
                    break;
                }

                case CadGripRole.ArrayPolarItemAngle:
                case CadGripRole.ArrayPolarFillAngle:
                {
                    var d = new GeoVector2(local.X - array.Origin.X, local.Y - array.Origin.Y);

                    if (!(d.Length > least))
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.an-angle-needs-a-point-apart"));
                    }

                    double angle = Math.Atan2(d.Y, d.X);
                    double sweep = array.Clockwise ? Sweep(angle, array.StartAngle) : Sweep(array.StartAngle, angle);

                    if (!(sweep > 1E-6))
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.angle-between-items-must-be-above"));
                    }

                    if (grip.Role == CadGripRole.ArrayPolarItemAngle)
                    {
                        array.Between = sweep;
                    }
                    else
                    {
                        array.Between = sweep / Math.Max(1, array.Items - 1);
                    }

                    break;
                }

                case CadGripRole.ArrayPolarRowCount:
                case CadGripRole.ArrayPolarRowSpacing:
                {
                    var radial = new GeoVector2(Math.Cos(array.StartAngle), Math.Sin(array.StartAngle));
                    double along =
                        (local.X - array.Origin.X) * radial.X + (local.Y - array.Origin.Y) * radial.Y - array.Radius;

                    if (grip.Role == CadGripRole.ArrayPolarRowCount)
                    {
                        if (Math.Abs(array.RowSpacing) <= least)
                        {
                            return CadEditResult.Refuse(CadTexts.Get("error.grips.row-spacing-cannot-be-zero"));
                        }

                        array.Rows = Math.Max(1, (int)Math.Round(along / array.RowSpacing) + 1);
                    }
                    else
                    {
                        if (!(Math.Abs(along) > least) || !Guard.IsFinite(along))
                        {
                            return CadEditResult.Refuse(CadTexts.Get("error.grips.row-spacing-must-be-nonzero"));
                        }

                        array.RowSpacing = along;
                    }

                    break;
                }

                case CadGripRole.ArrayPathItemSpacing:
                {
                    CadArrayItem item00 = items.FirstOrDefault(it => it.Index == 0 && it.Row == 0 && it.Level == 0);

                    if (item00 == null)
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.the-path-array-has-no-first"));
                    }

                    GeoPoint3 p0 = item00.Matrix.Transform(GeoPoint3.Origin);
                    double dist = (new GeoPoint2(local.X, local.Y) - new GeoPoint2(p0.X, p0.Y)).Length;

                    if (!(dist > least) || !Guard.IsFinite(dist))
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.item-spacing-must-be-above-nought"));
                    }

                    array.Spacing = dist;

                    if (array.FillPath && array.Path != null)
                    {
                        array.Items = Math.Max(1, array.MostAlongPath(dist));
                    }

                    break;
                }

                case CadGripRole.ArrayPathRowCount:
                case CadGripRole.ArrayPathRowSpacing:
                {
                    CadArrayItem item00 = items.FirstOrDefault(it => it.Index == 0 && it.Row == 0 && it.Level == 0);
                    CadArrayItem item01 = items.FirstOrDefault(it => it.Index == 0 && it.Row == 1 && it.Level == 0);

                    if (item00 == null || item01 == null)
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.the-path-array-has-no-row"));
                    }

                    GeoPoint3 p0 = item00.Matrix.Transform(GeoPoint3.Origin);
                    GeoPoint3 p1 = item01.Matrix.Transform(GeoPoint3.Origin);
                    var rowVec = new GeoVector2(p1.X - p0.X, p1.Y - p0.Y);
                    double rowLen = rowVec.Length;

                    if (!(rowLen > least))
                    {
                        return CadEditResult.Refuse(CadTexts.Get("error.grips.row-spacing-cannot-be-zero"));
                    }

                    GeoVector2 rowUnit = new GeoVector2(rowVec.X / rowLen, rowVec.Y / rowLen);

                    if (array.RowSpacing < 0.0)
                    {
                        rowUnit = new GeoVector2(-rowUnit.X, -rowUnit.Y);
                    }

                    double along = (local.X - p0.X) * rowUnit.X + (local.Y - p0.Y) * rowUnit.Y;

                    if (grip.Role == CadGripRole.ArrayPathRowCount)
                    {
                        if (Math.Abs(array.RowSpacing) <= least)
                        {
                            return CadEditResult.Refuse(CadTexts.Get("error.grips.row-spacing-cannot-be-zero"));
                        }

                        array.Rows = Math.Max(1, (int)Math.Round(along / array.RowSpacing) + 1);
                    }
                    else
                    {
                        if (!(Math.Abs(along) > least) || !Guard.IsFinite(along))
                        {
                            return CadEditResult.Refuse(CadTexts.Get("error.grips.row-spacing-must-be-nonzero"));
                        }

                        array.RowSpacing = along;
                    }

                    break;
                }

                default:
                    return CadEditResult.Refuse(CadTexts.Get("error.grips.the-array-grip-cannot-be-dragged"));
            }

            if (array.TotalItems > CadAssocArray.MostItems)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-array-would-exceed-the-maximum"));
            }

            return Reshape(document, handle, "ARRAYEDIT", was, went, () =>
            {
                var liveInsert = (DxfBlockReference)document.FindEntity(handle);
                CadArrays.Record liveRecord = CadArrays.Find(document.Database, liveInsert);

                if (liveRecord == null)
                {
                    return false;
                }

                return CadArrays.Rebuild(document, liveRecord, array, liveInsert, turnBefore) != null;
            });
        }
    }
}
