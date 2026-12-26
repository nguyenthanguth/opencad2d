using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// A block INSERT drags with the cursor while it asks where and how to place it, as AutoCAD drags it: the block's display
    /// items in its own coordinates, and the transformation that places them with the cursor at a point. At the insertion
    /// point the cursor carries the block's base point; at the scale it sets the opposite corner of a unit square (its sides along the UCS axes), or the
    /// factor as its distance from the insertion point; at the rotation, the angle from the insertion point as the click answers it (from ANGBASE, in the UCS). A block drawn
    /// about (100, 70), dragged at scale 1 to (500, 500), has its circle about (100, 100) drawn about (500, 530).
    /// </summary>
    public sealed class CadBlockDrag
    {
        private readonly Lazy<IReadOnlyList<DisplayItem2>> _items;
        private readonly CadBlockDragMode _mode;
        private readonly GeoPoint2 _point;
        private readonly GeoVector3 _scale;
        private readonly double _rotation;
        private GeoVector3 _shift;

        // Insertion cycling: the shift of each point the insertion point goes through, the command's own first.
        private IReadOnlyList<GeoVector3> _cycle = Array.Empty<GeoVector3>();
        private readonly GeoPoint2 _origin;
        private readonly double _factor;
        private readonly CadCommandSession _session;

        internal CadBlockDrag(
            string block,
            Lazy<IReadOnlyList<DisplayItem2>> items,
            CadBlockDragMode mode,
            GeoPoint2 point,
            GeoVector3 scale,
            double rotation,
            GeoVector3 shift,
            GeoPoint3 origin,
            double factor,
            CadCommandSession session
        )
        {
            Block = block;
            _items = items;
            _mode = mode;
            _point = point;
            _scale = scale;
            _rotation = rotation;
            _shift = shift;
            _origin = new GeoPoint2(origin.X, origin.Y);
            _factor = factor;
            _session = session;
        }

        /// <summary>Gets the place in the insertion cycle shown, nought for the command's own insertion point.</summary>
        internal int CycleIndex { get; private set; }

        /// <summary>Gets what brings the point of the block shown to the insertion point, in place of its origin.</summary>
        internal GeoVector3 Shift => _shift;

        /// <summary>Gives the drag the points insertion cycling goes through, at a place of the cycle reached before.</summary>
        internal void SetCycle(IReadOnlyList<GeoVector3> shifts, int index)
        {
            _cycle = shifts;
            CycleIndex = index;
            _shift = shifts.Count > index ? shifts[index] : _shift;
        }

        /// <summary>
        /// AutoCAD's insertion cycling, Ctrl while a dynamic block is dragged: the insertion point goes to the block's next
        /// cycling grip, and after the last back to the point it started at. A bar 100 long whose grip at its end cycles,
        /// cycled once with the cursor at (500, 500), is placed at (400, 500).
        /// </summary>
        /// <returns>Whether there was a point to go to: false while a scale or a rotation is dragged, and for a block of no
        /// cycling grip.</returns>
        public bool CycleInsertionPoint()
        {
            if (_mode != CadBlockDragMode.Point || _cycle.Count < 2)
            {
                return false;
            }

            SetCycle(_cycle, (CycleIndex + 1) % _cycle.Count);
            return true;
        }

        /// <summary>Gets the name of the block dragged.</summary>
        public string Block { get; }

        /// <summary>
        /// Gets the display items of the block in its own coordinates, as a space of its own draws them, its attribute
        /// definitions left out, as an INSERT shows none of them.
        /// </summary>
        public IReadOnlyList<DisplayItem2> Items => _items.Value;

        /// <summary>Gets the transformation that takes the block's coordinates to where the INSERT would place it with the cursor at a point.</summary>
        /// <param name="cursor">The cursor, in drawing units.</param>
        /// <returns>The transformation.</returns>
        public Affine2 Transform(GeoPoint2 cursor)
        {
            GeoPoint2 at = _point;
            double sx = _scale.X;
            double sy = _scale.Y;
            double turn = _rotation;
            GeoVector2 way = cursor - _point;

            switch (_mode)
            {
                case CadBlockDragMode.Point:
                    at = cursor;
                    break;
                case CadBlockDragMode.Corner:
                    // The corner's sides are measured along the UCS axes, as INSERT reads them.
                    GeoVector2 sides = _session.Ucs.ToUcs(way);
                    sx = sides.X;
                    sy = sides.Y;
                    break;
                case CadBlockDragMode.Scale:
                    sx = way.Length;
                    sy = way.Length;
                    break;
                case CadBlockDragMode.Rotation:
                    // The angle the click answers with (from ANGBASE, in the UCS), turned to the world as INSERT places it.
                    turn = _session.Ucs.AngleToWorld(_session.PickedAngle(_session.Prompt, way));
                    break;
            }

            // As INSERT places it: the base point picked brought to the insertion point by the shift scaled and turned, then
            // the block's origin there, its scale (and so the shift's) times the factor of its units.
            double cos = Math.Cos(turn);
            double sin = Math.Sin(turn);
            double shiftX = _shift.X * sx * _factor;
            double shiftY = _shift.Y * sy * _factor;
            double px = at.X + (cos * shiftX) - (sin * shiftY);
            double py = at.Y + (sin * shiftX) + (cos * shiftY);
            Affine2 placed = Affine2.ScaleRotate(sx * _factor, sy * _factor, turn);
            return Affine2.Translation(-_origin.X, -_origin.Y).Then(placed).Then(Affine2.Translation(px, py));
        }

        /// <summary>The display items of a block, as a space of its own draws them, its definitions of attributes that are not constant left out.</summary>
        internal static IReadOnlyList<DisplayItem2> ItemsOf(CadDocument document, string name)
        {
            DxfBlockTableRecord record = document.Database.BlockTable[name];
            var definitions = new HashSet<string>(
                record
                    .OfType<DxfAttributeDefinition>()
                    .Where(d => !d.Constant && d.Handle != null)
                    .Select(d => d.Handle),
                StringComparer.OrdinalIgnoreCase
            );
            // As the INSERT will draw them: a constant definition by its value, not by its tag.
            var builder = new DisplayBuilder(document.Database, document) { ShowsAsInserted = true };
            builder.AsOnSheetOf(document);
            DisplayList2 list = builder.Build(record, false);
            return list.Items.Where(i => i.Handle == null || !definitions.Contains(i.Handle)).ToList();
        }
    }

    /// <summary>What the cursor sets while a block is dragged.</summary>
    internal enum CadBlockDragMode
    {
        /// <summary>The insertion point.</summary>
        Point,

        /// <summary>The scales along X and Y, as the opposite corner of a unit square from the insertion point.</summary>
        Corner,

        /// <summary>One scale for every axis, as the distance from the insertion point.</summary>
        Scale,

        /// <summary>The rotation, as the angle from the insertion point.</summary>
        Rotation,
    }
}
