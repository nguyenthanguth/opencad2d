using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Per-build local bounding-box cache for blocks and their entities, used to skip nested blocks and entities whose
    /// world box does not meet the active <see cref="DisplayClipRegion"/> before drawing them.
    /// </summary>
    internal sealed partial class DisplayBuilder
    {
        // Cached bounds states shared by BlockContent.BlockBoundsState and BlockContent.EntityBoundsState[i].
        private const sbyte BoundsUnknown = 0;
        private const sbyte BoundsFinite = 1;
        private const sbyte BoundsEmpty = 2;
        private const sbyte BoundsText = 3;
        private const sbyte BoundsUnbounded = -1;

        /// <summary>
        /// Returns true when the entity at <paramref name="index"/> in <paramref name="content"/> is guaranteed not to
        /// produce any visible item inside <paramref name="clip"/> under <paramref name="matrix"/>.
        /// </summary>
        private bool ShouldCullEntity(
            BlockContent content,
            int index,
            Affine2 matrix,
            bool isSimilarity,
            DisplayClipRegion clip
        )
        {
            sbyte state = GetEntityLocalBox(content, index, depth: 0, out DisplayBox local);

            if (state == BoundsEmpty)
            {
                NoteCulledAnonymousRead(content.Entities[index]);
                return true;
            }

            if (state == BoundsFinite || (state == BoundsText && isSimilarity))
            {
                DisplayBox world = matrix.Transform(local);

                if (IsFiniteBox(world) && !clip.Meets(world))
                {
                    NoteCulledAnonymousRead(content.Entities[index]);
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Returns true when every entity of <paramref name="block"/> placed under <paramref name="matrix"/> is
        /// guaranteed not to meet <paramref name="clip"/>.
        /// </summary>
        private bool ShouldCullBlock(DxfBlockTableRecord block, Affine2 matrix, DisplayClipRegion clip)
        {
            if (block == null)
            {
                return true;
            }

            sbyte state = GetBlockLocalBox(block, depth: 0, out DisplayBox local);

            if (state == BoundsEmpty)
            {
                return true;
            }

            if (state == BoundsFinite || (state == BoundsText && matrix.IsSimilarity))
            {
                DisplayBox world = matrix.Transform(local);

                if (IsFiniteBox(world) && !clip.Meets(world))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Preserves depth &gt; 0 anonymous block read tracking when a nested block, dimension or table is culled, so edits
        /// to a top-level entity sharing that anonymous block still redraw this run. Only records in the host builder
        /// (<see cref="_building"/> != null), matching <see cref="DrawBlock"/> so XREF-database handles never leak into host runs.
        /// </summary>
        private void NoteCulledAnonymousRead(DxfEntity entity)
        {
            if (_building == null || entity == null)
            {
                return;
            }

            DxfBlockTableRecord childBlock = ChildBlockOf(entity);

            if (childBlock != null)
            {
                RecordBlockAnonymousReads(childBlock, own: false);
            }
        }

        private static DxfBlockTableRecord ChildBlockOf(DxfEntity entity)
        {
            if (entity is DxfBlockReference reference)
            {
                bool read = reference.TryReadForDisplay(out DxfBlockReference.DisplayRead placing);
                return read ? placing.Block : reference.BlockTableRecord;
            }

            if (entity is DxfDimension dimension)
            {
                return dimension.DimBlock;
            }

            return entity is DxfTable table ? table.BlockTableRecord : null;
        }

        private void RecordBlockAnonymousReads(DxfBlockTableRecord block, bool own)
        {
            if (_building == null || block == null)
            {
                return;
            }

            BlockContent content = ContentOf(block);
            string[] reads = content?.AnonymousReads;

            if (reads == null)
            {
                if (content?.IsAnonymous ?? IsAnonymous(block))
                {
                    Read(block.Handle, own: own);
                }

                return;
            }

            string selfHandle = own ? block.Handle : null;

            for (int i = 0; i < reads.Length; i++)
            {
                string h = reads[i];
                Read(h, own: selfHandle != null && string.Equals(h, selfHandle, StringComparison.OrdinalIgnoreCase));
            }
        }

        private sbyte GetBlockLocalBox(DxfBlockTableRecord block, int depth, out DisplayBox box)
        {
            box = DisplayBox.Empty;

            if (block == null || depth > MaxDepth)
            {
                return BoundsUnbounded;
            }

            BlockContent content = ContentOf(block);

            if (content == null)
            {
                return BoundsUnbounded;
            }

            sbyte cached = content.BlockBoundsState;

            if (cached != BoundsUnknown)
            {
                box = content.LocalBounds;
                return cached;
            }

            // Guard against cyclic block references while computing.
            content.BlockBoundsState = BoundsUnbounded;
            IReadOnlyList<DxfEntity> entities = content.Entities;
            DisplayBox union = DisplayBox.Empty;
            bool hasText = false;
            List<string> anonymousReads = null;
            HashSet<string> anonymousReadSet = null;

            if (content.IsAnonymous)
            {
                AddAnonymousRead(ref anonymousReads, ref anonymousReadSet, block.Handle);
            }

            for (int i = 0; i < entities.Count; i++)
            {
                sbyte state = GetEntityLocalBox(content, i, depth + 1, out DisplayBox child);

                if (state == BoundsUnbounded)
                {
                    return BoundsUnbounded;
                }

                CollectEntityAnonymousReads(entities[i], ref anonymousReads, ref anonymousReadSet);

                if (state == BoundsEmpty)
                {
                    continue;
                }

                if (state == BoundsText)
                {
                    hasText = true;
                }

                union = union.Union(child);
            }

            content.AnonymousReads = anonymousReads?.ToArray();

            if (union.IsEmpty)
            {
                content.BlockBoundsState = BoundsEmpty;
                return BoundsEmpty;
            }

            if (!IsFiniteBox(union))
            {
                return BoundsUnbounded;
            }

            content.LocalBounds = union;
            content.BlockBoundsState = hasText ? BoundsText : BoundsFinite;
            box = union;
            return content.BlockBoundsState;
        }

        private void CollectEntityAnonymousReads(DxfEntity entity, ref List<string> into, ref HashSet<string> intoSet)
        {
            DxfBlockTableRecord childBlock = ChildBlockOf(entity);

            if (childBlock == null)
            {
                return;
            }

            BlockContent childContent = ContentOf(childBlock);
            string[] reads = childContent?.AnonymousReads;

            if (reads != null)
            {
                for (int i = 0; i < reads.Length; i++)
                {
                    AddAnonymousRead(ref into, ref intoSet, reads[i]);
                }
            }
            else if (childContent?.IsAnonymous ?? IsAnonymous(childBlock))
            {
                AddAnonymousRead(ref into, ref intoSet, childBlock.Handle);
            }
        }

        private static void AddAnonymousRead(ref List<string> into, ref HashSet<string> intoSet, string handle)
        {
            if (string.IsNullOrEmpty(handle))
            {
                return;
            }

            if (into == null)
            {
                into = new List<string>(2) { handle };
                return;
            }

            if (intoSet != null)
            {
                if (intoSet.Add(handle))
                {
                    into.Add(handle);
                }

                return;
            }

            for (int i = 0; i < into.Count; i++)
            {
                if (string.Equals(into[i], handle, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            into.Add(handle);

            if (into.Count >= 8)
            {
                intoSet = new HashSet<string>(into, StringComparer.OrdinalIgnoreCase);
            }
        }

        private sbyte GetEntityLocalBox(BlockContent content, int index, int depth, out DisplayBox box)
        {
            sbyte[] states = content.EntityBoundsState;

            if (states == null)
            {
                int n = content.Entities.Count;
                states = new sbyte[n];
                content.EntityBoundsState = states;
                content.EntityBounds = new DisplayBox[n];
            }

            sbyte cached = states[index];

            if (cached != BoundsUnknown)
            {
                box = content.EntityBounds[index];
                return cached;
            }

            sbyte computed = ComputeEntityLocalBox(content.Entities[index], depth, out box);
            states[index] = computed;
            content.EntityBounds[index] = box;
            return computed;
        }

        /// <summary>
        /// The 2D and 3D placing of a dimension's picture block (<see cref="DxfDimension.PicturePlacing"/>), returning false
        /// with no allocation for an ordinary plan dimension whose block sits at the origin.
        /// </summary>
        private static bool TryDimensionPlacing(
            DxfDimension dimension,
            DxfBlockTableRecord picture,
            out Affine2 placement,
            out GeoTransform3 placing
        )
        {
            if (picture != null)
            {
                GeoPoint3 at = dimension.DimBlockPosition;
                GeoPoint3 origin = picture.Origin;

                if (!dimension.HasFlatNormal || at.X != origin.X || at.Y != origin.Y || at.Z != origin.Z)
                {
                    placing = dimension.PicturePlacing(picture);
                    placement = CadPreview.Flat(placing);
                    return true;
                }
            }

            placement = Affine2.Identity;
            placing = null;
            return false;
        }

        private sbyte ComputeEntityLocalBox(DxfEntity entity, int depth, out DisplayBox box)
        {
            box = DisplayBox.Empty;

            if (entity == null || depth > MaxDepth)
            {
                return BoundsUnbounded;
            }

            try
            {
                if (entity is DxfLine || entity is DxfArc || entity is DxfCircle)
                {
                    return ComputeShapesLocalBox(entity, out box);
                }

                if (entity is DxfPolyline polyline)
                {
                    return polyline.HasWidth ? BoundsUnbounded : ComputeShapesLocalBox(entity, out box);
                }

                switch (entity)
                {
                    case DxfUnknownEntity body when CadSolids.Is(body):
                    {
                        if (!(CadSolids.BoxOf(body) is GeoAabb3 faces))
                        {
                            return BoundsEmpty;
                        }

                        box = new DisplayBox(faces.Min.X, faces.Min.Y, faces.Max.X, faces.Max.Y);
                        return IsFiniteBox(box) ? BoundsFinite : BoundsUnbounded;
                    }

                    case DxfBlockReference reference:
                        return ComputeInsertLocalBox(reference, depth, out box);
                    case DxfHatch hatch:
                        return ComputeHatchLocalBox(hatch, out box);
                    case DxfAttributeDefinition definition when !definition.Constant:
                        // Non-constant ATTDEFs are not drawn inside blocks (only ATTRIBs of the INSERT are).
                        return BoundsEmpty;
                    case DxfDBText text:
                        return ComputeTextLocalBox(text, out box);
                    case DxfMText mtext:
                        return ComputeMTextLocalBox(mtext, out box);
                    case DxfDimension dimension:
                    {
                        DxfBlockTableRecord picture = dimension.DimBlock;
                        sbyte state = GetBlockLocalBox(picture, depth + 1, out DisplayBox inner);

                        if (
                            (state == BoundsFinite || state == BoundsText)
                            && TryDimensionPlacing(dimension, picture, out Affine2 placement, out _)
                        )
                        {
                            box = placement.Transform(inner);
                            return IsFiniteBox(box) ? state : BoundsUnbounded;
                        }

                        box = inner;
                        return state;
                    }
                    case DxfTable table:
                    {
                        sbyte state = GetBlockLocalBox(table.BlockTableRecord, depth + 1, out DisplayBox inner);

                        if (state == BoundsFinite || state == BoundsText)
                        {
                            GeoPoint3 at = table.Position;
                            box = Affine2.Translation(at.X, at.Y).Transform(inner);
                            return IsFiniteBox(box) ? state : BoundsUnbounded;
                        }

                        return state;
                    }
                    case DxfDBPoint point:
                        return ComputePointLocalBox(point, out box);
                    case DxfSolid _:
                    case DxfFace _:
                    case DxfWipeout _:
                    case DxfEllipse _:
                    case DxfSpline _:
                        return ComputeShapesLocalBox(entity, out box);
                    default:
                        return BoundsUnbounded;
                }
            }
            catch (Exception exception) when (!IsBuildCancellation(exception))
            {
                box = DisplayBox.Empty;
                return BoundsUnbounded;
            }
        }

        private sbyte ComputeInsertLocalBox(DxfBlockReference reference, int depth, out DisplayBox box)
        {
            box = DisplayBox.Empty;
            bool read = reference.TryReadForDisplay(out DxfBlockReference.DisplayRead placing);
            DxfBlockTableRecord block = read ? placing.Block : reference.BlockTableRecord;

            if (block == null)
            {
                return BoundsEmpty;
            }

            if (block.IsFromExternalReference)
            {
                return BoundsUnbounded;
            }

            // A nested clipped INSERT may still draw its own clip frame, and an INSERT with attributes draws ATTRIBs
            // outside the block's own coordinates; leave them to DrawInsert (which still culls their DrawBlock body).
            if (!read && (ClipOf(reference) != null || reference.HasFollowers))
            {
                return BoundsUnbounded;
            }

            if (read && reference.HasFollowers)
            {
                return BoundsUnbounded;
            }

            sbyte state = GetBlockLocalBox(block, depth + 1, out DisplayBox inner);

            if (state == BoundsUnbounded || state == BoundsEmpty)
            {
                return state;
            }

            Affine2 own;

            if (read)
            {
                own = new Affine2(placing.A, placing.B, placing.C, placing.D, placing.Tx, placing.Ty);
            }
            else
            {
                GeoTransform3 transform = reference.BlockTransform;
                own = new Affine2(
                    transform[0, 0],
                    transform[1, 0],
                    transform[0, 1],
                    transform[1, 1],
                    transform[0, 3],
                    transform[1, 3]
                );
            }

            if (state == BoundsText && !own.IsSimilarity)
            {
                return BoundsUnbounded;
            }

            if (reference is DxfMInsertBlock array)
            {
                int columns = Math.Max(1, (int)array.Columns);
                int rows = Math.Max(1, (int)array.Rows);

                if (columns > 1 || rows > 1)
                {
                    if (TryTiltedSteps(reference, out _, out _))
                    {
                        return BoundsUnbounded;
                    }

                    double rotation = array.Rotation;
                    double cos = Math.Cos(rotation);
                    double sin = Math.Sin(rotation);
                    double maxDx = (columns - 1) * array.ColumnSpacing;
                    double maxDy = (rows - 1) * array.RowSpacing;
                    DisplayBox cell00 = own.Transform(inner);
                    double shiftCx = maxDx * cos;
                    double shiftCy = maxDx * sin;
                    double shiftRx = -maxDy * sin;
                    double shiftRy = maxDy * cos;
                    DisplayBox all = cell00
                        .Union(Affine2.Translation(shiftCx, shiftCy).Transform(cell00))
                        .Union(Affine2.Translation(shiftRx, shiftRy).Transform(cell00))
                        .Union(Affine2.Translation(shiftCx + shiftRx, shiftCy + shiftRy).Transform(cell00));
                    box = all;
                    return IsFiniteBox(box) ? state : BoundsUnbounded;
                }
            }

            box = own.Transform(inner);
            return IsFiniteBox(box) ? state : BoundsUnbounded;
        }

        private sbyte ComputeShapesLocalBox(DxfEntity entity, out DisplayBox box)
        {
            box = DisplayBox.Empty;
            IReadOnlyList<object> shapes = entity.GeometryOrOne(out object one);

            if (shapes == null)
            {
                if (one == null)
                {
                    return ComputeDotLocalBox(entity, out box);
                }

                if (!AddShapeBounds(one, ref box))
                {
                    box = DisplayBox.Empty;
                    return BoundsUnbounded;
                }
            }
            else
            {
                for (int i = 0; i < shapes.Count; i++)
                {
                    if (!AddShapeBounds(shapes[i], ref box))
                    {
                        box = DisplayBox.Empty;
                        return BoundsUnbounded;
                    }
                }
            }

            if (box.IsEmpty)
            {
                return ComputeDotLocalBox(entity, out box);
            }

            return IsFiniteBox(box) ? BoundsFinite : BoundsUnbounded;
        }

        // The box of an entity with no shape to bound: the point of its dot (AddDot), else none. Asked only of such an entity,
        // as reading the ends of every line of a block costs a clipped drawing its time.
        private static sbyte ComputeDotLocalBox(DxfEntity entity, out DisplayBox box)
        {
            box = DisplayBox.Empty;

            if (!(DotOf(entity) is GeoPoint3 dot))
            {
                return BoundsEmpty;
            }

            box = new DisplayBox(dot.X, dot.Y, dot.X, dot.Y);
            return IsFiniteBox(box) ? BoundsFinite : BoundsUnbounded;
        }

        private static sbyte ComputeHatchLocalBox(DxfHatch hatch, out DisplayBox box)
        {
            box = DisplayBox.Empty;
            int loops = hatch.NumberOfLoops;

            if (loops == 0)
            {
                return BoundsEmpty;
            }

            for (int i = 0; i < loops; i++)
            {
                DxfHatchLoop loop = hatch.GetLoopAt(i);

                if (loop.IsPolyline)
                {
                    if (!AddShapeBounds(loop.Polyline, ref box))
                    {
                        box = DisplayBox.Empty;
                        return BoundsUnbounded;
                    }
                }
                else
                {
                    foreach (object curve in loop.Curves)
                    {
                        if (!AddShapeBounds(curve, ref box))
                        {
                            box = DisplayBox.Empty;
                            return BoundsUnbounded;
                        }
                    }
                }
            }

            if (box.IsEmpty)
            {
                return BoundsEmpty;
            }

            if (!IsFiniteBox(box))
            {
                box = DisplayBox.Empty;
                return BoundsUnbounded;
            }

            double pad = 1E-6 * (1.0 + Math.Max(box.Width, box.Height));
            box = box.Inflate(pad);
            return BoundsFinite;
        }

        private static sbyte ComputeTextLocalBox(DxfDBText text, out DisplayBox box)
        {
            box = DisplayBox.Empty;
            DxfDBText.DisplayRead read = text.ReadForDisplay();

            if (string.IsNullOrWhiteSpace(read.TextString) || !(read.Height > 0.0))
            {
                return BoundsEmpty;
            }

            if (
                read.HorizontalMode == DxfTextHorizontalMode.TextAlign
                || read.HorizontalMode == DxfTextHorizontalMode.TextFit
                || Math.Abs(read.Oblique) > 1.2
            )
            {
                return BoundsUnbounded;
            }

            double h = read.Height;
            double wf = read.WidthFactor > 0.0 ? read.WidthFactor : 1.0;
            double slant = Math.Abs(Math.Tan(read.Oblique)) * h;
            double reach = Math.Max(3.0 * h, h * Math.Max(1.0, wf) * (read.TextString.Length * 2.5 + 3.0) + slant);
            GeoPoint3 at = read.At;
            box = new DisplayBox(at.X - reach, at.Y - reach, at.X + reach, at.Y + reach);
            return IsFiniteBox(box) ? BoundsText : BoundsUnbounded;
        }

        private sbyte ComputeMTextLocalBox(DxfMText text, out DisplayBox box)
        {
            box = DisplayBox.Empty;
            double h = text.TextHeight;
            string contents = text.Contents;

            if (!(h > 0.0) || string.IsNullOrWhiteSpace(contents))
            {
                return BoundsEmpty;
            }

            if (text.ColumnType != DxfColumnType.NoColumns)
            {
                return BoundsUnbounded;
            }

            int lineBreaks = 1;

            for (int i = 0; i < contents.Length; i++)
            {
                char ch = contents[i];

                if (ch == '\t')
                {
                    return BoundsUnbounded;
                }

                if (ch == '\n')
                {
                    lineBreaks++;
                }
                else if (ch == '\\' && i + 1 < contents.Length)
                {
                    char code = contents[i + 1];

                    if (code == 'P')
                    {
                        lineBreaks++;
                    }
                    else if (code == 'p')
                    {
                        int end = contents.IndexOf(';', i + 2);

                        if (end < 0 || ParagraphExpandsBounds(contents.Substring(i + 2, end - i - 2)))
                        {
                            return BoundsUnbounded;
                        }

                        i = end;
                        continue;
                    }
                    else if (
                        code == 'H'
                        || code == 'h'
                        || code == 'W'
                        || code == 'w'
                        || code == 'T'
                        || code == 't'
                        || code == 'Q'
                        || code == 'q'
                        || code == 'S'
                        || code == 's'
                    )
                    {
                        // Inline height/width/tracking/oblique/fraction overrides can expand beyond nominal height.
                        return BoundsUnbounded;
                    }

                    i++;
                }
            }

            double oblique = ObliqueOf(text.TextStyleName);

            if (double.IsNaN(oblique) || Math.Abs(oblique) > 1.2)
            {
                return BoundsUnbounded;
            }

            double bgGrow = 0.0;

            if (text.BackgroundFill || text.ShowBorders)
            {
                double factor = text.BackgroundFill ? text.BackgroundScaleFactor : 1.5;

                if (double.IsNaN(factor) || double.IsInfinity(factor))
                {
                    return BoundsUnbounded;
                }

                bgGrow = Math.Max(0.0, (factor > 0.0 ? factor : 1.5) - 1.0) * h;
            }

            double wf = Math.Max(1.0, WidthFactorOf(text.TextStyleName));
            double textWidth = Math.Max(text.Width, contents.Length * h * 2.5 * wf);
            double wrapLines = text.Width > 0.0 ? Math.Ceiling(contents.Length * h * 2.5 * wf / text.Width) : 1.0;
            double lines = Math.Max(lineBreaks, wrapLines) + lineBreaks;
            double lineStep = Math.Max(2.0, text.LineSpacingFactor * 2.0) * h;
            double slant = Math.Abs(Math.Tan(oblique)) * lines * lineStep;
            double reach = Math.Max(textWidth + slant, lines * lineStep) + 5.0 * h + bgGrow;
            GeoPoint3 at = text.Location;
            box = new DisplayBox(at.X - reach, at.Y - reach, at.X + reach, at.Y + reach);
            return IsFiniteBox(box) ? BoundsText : BoundsUnbounded;
        }

        /// <summary>
        /// Whether a <c>\p...;</c> MTEXT paragraph code carries anything that can move text outside the nominal local box
        /// (indents, paragraph or line spacing, or tab stops), as opposed to alignment-only codes such as <c>\pxqc;</c>.
        /// </summary>
        private static bool ParagraphExpandsBounds(string group)
        {
            if (string.IsNullOrEmpty(group))
            {
                return false;
            }

            string body = group[0] == 'x' ? group.Substring(1) : group;

            foreach (string item in CadMTextParagraphFormat.Items(body))
            {
                if (item.Length == 0)
                {
                    continue;
                }

                char kind = item[0];

                // Alignment-only items (\pxql;, \pxqc;, \pxqr;, \pxqj;, \pxqd;, \pxq*;) stay inside the nominal box.
                if (kind == 'q')
                {
                    continue;
                }

                // Explicit resets (\pi*, \ps*, \ptz) add no extent.
                string rest = item.Substring(1);

                if (rest == "*" || (kind == 't' && rest == "z"))
                {
                    continue;
                }

                if (
                    (kind == 'i' || kind == 'l' || kind == 'r' || kind == 'b' || kind == 'a')
                    && double.TryParse(rest, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                    && Math.Abs(value) <= Tolerance.Default.EqualPoint
                )
                {
                    continue;
                }

                return true;
            }

            return false;
        }

        private sbyte ComputePointLocalBox(DxfDBPoint point, out DisplayBox box)
        {
            GeoPoint3 p = point.Position;

            if (_pdmode == 0 || IsDefpoints(point.Layer))
            {
                box = new DisplayBox(p.X, p.Y, p.X, p.Y);
                return IsFiniteBox(box) ? BoundsFinite : BoundsUnbounded;
            }

            if (_pdmode == 1)
            {
                box = DisplayBox.Empty;
                return BoundsEmpty;
            }

            if (_pdsize > 0.0)
            {
                box = new DisplayBox(p.X - _pdsize, p.Y - _pdsize, p.X + _pdsize, p.Y + _pdsize);
                return IsFiniteBox(box) ? BoundsFinite : BoundsUnbounded;
            }

            box = DisplayBox.Empty;
            return BoundsUnbounded;
        }

        private static bool AddShapeBounds(object shape, ref DisplayBox box)
        {
            switch (shape)
            {
                case null:
                    return true;
                case GeoPoint3 point:
                    box = box.Add(point.X, point.Y);
                    return true;
                case GeoLine3 line:
                    box = box.Add(line.StartPoint.X, line.StartPoint.Y).Add(line.EndPoint.X, line.EndPoint.Y);
                    return true;
                case GeoCircle3 circle:
                {
                    GeoPoint3 c = circle.Center;
                    double r = circle.Radius;
                    box = box.Add(c.X - r, c.Y - r).Add(c.X + r, c.Y + r);
                    return true;
                }
                case GeoArc3 arc:
                {
                    GeoPoint3 c = arc.Center;
                    double r = arc.Radius;
                    box = box.Add(c.X - r, c.Y - r).Add(c.X + r, c.Y + r);
                    return true;
                }
                case GeoPolyline3 polyline:
                {
                    IReadOnlyList<GeoPoint3> vertices = polyline.Vertices;

                    for (int i = 0; i < vertices.Count; i++)
                    {
                        GeoPoint3 v = vertices[i];
                        box = box.Add(v.X, v.Y);
                    }

                    return true;
                }
                case GeoPolygon3 polygon3:
                {
                    IReadOnlyList<GeoPoint3> vertices = polygon3.Vertices;

                    for (int i = 0; i < vertices.Count; i++)
                    {
                        GeoPoint3 v = vertices[i];
                        box = box.Add(v.X, v.Y);
                    }

                    return true;
                }
                case GeoTriangle3 triangle:
                    box = box.Add(triangle.A.X, triangle.A.Y)
                        .Add(triangle.B.X, triangle.B.Y)
                        .Add(triangle.C.X, triangle.C.Y);
                    return true;
                case GeoPolylineArc3 chain:
                    AddArcChainBounds(chain.Vertices, chain.Bulges, closed: false, ref box);
                    return true;
                case GeoPolygonArc3 polygon:
                    AddArcChainBounds(polygon.Vertices, polygon.Bulges, closed: true, ref box);
                    return true;
                case GeoFace3 face:
                    if (!AddShapeBounds(face.Boundary, ref box))
                    {
                        return false;
                    }

                    foreach (GeoPolygon3 hole in face.Holes)
                    {
                        if (!AddShapeBounds(hole, ref box))
                        {
                            return false;
                        }
                    }

                    return true;
                case GeoEllipse3 ellipse:
                {
                    GeoPoint3 c = ellipse.Center;
                    double r = ellipse.MajorRadius;
                    box = box.Add(c.X - r, c.Y - r).Add(c.X + r, c.Y + r);
                    return true;
                }
                case GeoSpline3 spline:
                {
                    IReadOnlyList<GeoPoint3> control = spline.ControlPoints;

                    if (control == null || control.Count == 0)
                    {
                        return false;
                    }

                    if (spline.IsRational)
                    {
                        IReadOnlyList<double> weights = spline.Weights;

                        if (weights == null || weights.Count != control.Count)
                        {
                            return false;
                        }

                        for (int i = 0; i < weights.Count; i++)
                        {
                            if (!(weights[i] > 0.0))
                            {
                                return false;
                            }
                        }
                    }

                    for (int i = 0; i < control.Count; i++)
                    {
                        GeoPoint3 p = control[i];
                        box = box.Add(p.X, p.Y);
                    }

                    return true;
                }
                default:
                    return false;
            }
        }

        private static void AddArcChainBounds(
            IReadOnlyList<GeoPoint3> vertices,
            IReadOnlyList<double> bulges,
            bool closed,
            ref DisplayBox box
        )
        {
            int n = vertices.Count;

            for (int i = 0; i < n; i++)
            {
                GeoPoint3 v = vertices[i];
                box = box.Add(v.X, v.Y);
            }

            int segments = closed ? n : n - 1;

            for (int i = 0; i < segments && i < bulges.Count; i++)
            {
                double bulge = Math.Abs(bulges[i]);

                if (bulge < 1E-12)
                {
                    continue;
                }

                GeoPoint3 a = vertices[i];
                GeoPoint3 b = vertices[(i + 1) % n];
                double dx = b.X - a.X;
                double dy = b.Y - a.Y;
                double dz = b.Z - a.Z;
                double chord = Math.Sqrt(dx * dx + dy * dy + dz * dz);

                if (!(chord > 0.0))
                {
                    continue;
                }

                // Every point on a circular arc of chord L and bulge |b| lies within sagitta s = 0.5 * L * |b|
                // of the chord (for |b| <= 1) and within s of the midpoint (for |b| > 1), in any 3D plane.
                double s = 0.5 * chord * bulge;
                box = box.Add(Math.Min(a.X, b.X) - s, Math.Min(a.Y, b.Y) - s)
                    .Add(Math.Max(a.X, b.X) + s, Math.Max(a.Y, b.Y) + s);
            }
        }

        private static bool IsFiniteBox(DisplayBox box) =>
            !box.IsEmpty
            && !double.IsNaN(box.MinX)
            && !double.IsInfinity(box.MinX)
            && !double.IsNaN(box.MinY)
            && !double.IsInfinity(box.MinY)
            && !double.IsNaN(box.MaxX)
            && !double.IsInfinity(box.MaxX)
            && !double.IsNaN(box.MaxY)
            && !double.IsInfinity(box.MaxY);
    }
}
