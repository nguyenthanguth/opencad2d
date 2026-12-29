using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Runtime;
using CoordinateSystem3d = OpenCAD2D.Geometry.CoordinateSystem3d;
using Exception = OpenCAD2D.Runtime.Exception;
using Point2d = OpenCAD2D.Geometry.Point2d;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>The table of named views.</summary>
    [System.Reflection.DefaultMember("Item")]
    public sealed class ViewTable : SymbolTable
    {
        internal ViewTable(Database database, ulong handle)
            : base(database, handle) { }
    }

    /// <summary>
    /// The table of the tiled viewports of model space. OpenCAD2D adds no record to it: a tool reads and changes the ones
    /// there are.
    /// </summary>
    [System.Reflection.DefaultMember("Item")]
    public sealed class ViewportTable : SymbolTable
    {
        internal ViewportTable(Database database, ulong handle)
            : base(database, handle) { }
    }

    /// <summary>The table of named coordinate systems.</summary>
    [System.Reflection.DefaultMember("Item")]
    public sealed class UcsTable : SymbolTable
    {
        internal UcsTable(Database database, ulong handle)
            : base(database, handle) { }
    }

    /// <summary>What a named view and a tiled viewport both have, as AutoCAD's <c>AbstractViewTableRecord</c>.</summary>
    public abstract class AbstractViewTableRecord : SymbolTableRecord
    {
        // The groups of a record that is in no drawing yet, by code; written into it when it is added.
        private Dictionary<int, string> _pending;

        private protected AbstractViewTableRecord(DxfSymbolTableRecord own)
            : base(own) => _pending = new Dictionary<int, string>();

        private protected AbstractViewTableRecord(Database database, ulong handle)
            : base(database, handle) { }

        // The codes of the centre, the target, the view direction and the twist, which the two kinds of record write apart.
        private protected abstract int CenterCode { get; }
        private protected abstract int TargetCode { get; }
        private protected abstract int DirectionCode { get; }
        private protected abstract int TwistCode { get; }

        private protected string Group(int code) =>
            Home == null ? _pending.GetValueOrDefault(code) : CadViewRecordGroups.Get(Dxf, code);

        private protected double Real(int code, double missing) =>
            double.TryParse(Group(code), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                ? value
                : missing;

        private protected int Whole(int code, int missing) => (int)Real(code, missing);

        private protected void Put(params (int Code, string Value)[] groups)
        {
            RequireWrite();

            if (Home == null)
            {
                foreach ((int code, string value) in groups)
                {
                    _pending[code] = value;
                }

                return;
            }

            Change<DxfSymbolTableRecord>(record =>
                CadViewRecordGroups.Set(record, groups.Select(g => new KeyValuePair<int, string>(g.Code, g.Value)))
            );
        }

        private protected static string Text(double value)
        {
            if (!double.IsFinite(value))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        private protected static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

        private protected void Put(int code, double value) => Put((code, Text(value)));

        private protected void Flag(int code, int bit, bool value, int missing = 0)
        {
            int flags = Whole(code, missing);
            Put((code, Text(value ? flags | bit : flags & ~bit)));
        }

        // Adds the record's groups kept while it was in no drawing.
        internal void Added()
        {
            if (_pending is { Count: > 0 })
            {
                CadViewRecordGroups.Set(Dxf, _pending);
            }

            _pending = null;
        }

        private protected Point2d Point2(int code) => new Point2d(Real(code, 0.0), Real(code + 10, 0.0));

        private protected void Point2(int code, Point2d value) =>
            Put((code, Text(value.X)), (code + 10, Text(value.Y)));

        private protected Point3d Point3(int code) =>
            new Point3d(Real(code, 0.0), Real(code + 10, 0.0), Real(code + 20, 0.0));

        private Vector3d Vector3(int code, double x, double y, double z) =>
            new Vector3d(Real(code, x), Real(code + 10, y), Real(code + 20, z));

        private static (int, string)[] Triple(int code, double x, double y, double z) =>
            new[] { (code, Text(x)), (code + 10, Text(y)), (code + 20, Text(z)) };

        /// <summary>Gets or sets the middle of the view, in the coordinates of the view.</summary>
        public Point2d CenterPoint
        {
            get => Point2(CenterCode);
            set => Point2(CenterCode, value);
        }

        /// <summary>Gets or sets the height of the view, drawing units.</summary>
        public double Height
        {
            get => Real(40, 1.0);
            set => Put(40, value);
        }

        /// <summary>Gets or sets the width of the view, drawing units.</summary>
        public double Width
        {
            get => WidthOf;
            set => WidthOf = value;
        }

        private protected abstract double WidthOf { get; set; }

        /// <summary>Gets or sets the point the view looks at, world coordinates.</summary>
        public Point3d Target
        {
            get => Point3(TargetCode);
            set => Put(Triple(TargetCode, value.X, value.Y, value.Z));
        }

        /// <summary>Gets or sets the direction from the target to the eye.</summary>
        public Vector3d ViewDirection
        {
            get => Vector3(DirectionCode, 0.0, 0.0, 1.0);
            set => Put(Triple(DirectionCode, value.X, value.Y, value.Z));
        }

        /// <summary>Gets or sets how far the view is turned, radians.</summary>
        public double ViewTwist
        {
            get => Real(TwistCode, 0.0) * Math.PI / 180.0;
            set => Put(TwistCode, value * 180.0 / Math.PI);
        }

        /// <summary>Gets or sets the lens length of a perspective view, mm.</summary>
        public double LensLength
        {
            get => Real(42, 50.0);
            set => Put(42, value);
        }

        /// <summary>Gets or sets how far the front clip stands from the target.</summary>
        public double FrontClipDistance
        {
            get => Real(43, 0.0);
            set => Put(43, value);
        }

        /// <summary>Gets or sets how far the back clip stands from the target.</summary>
        public double BackClipDistance
        {
            get => Real(44, 0.0);
            set => Put(44, value);
        }

        /// <summary>Gets or sets whether the view is a perspective one.</summary>
        public bool PerspectiveEnabled
        {
            get => (Whole(71, 0) & 1) != 0;
            set => Flag(71, 1, value);
        }

        /// <summary>Gets or sets whether the front of the view is clipped.</summary>
        public bool FrontClipEnabled
        {
            get => (Whole(71, 0) & 2) != 0;
            set => Flag(71, 2, value);
        }

        /// <summary>Gets or sets whether the back of the view is clipped.</summary>
        public bool BackClipEnabled
        {
            get => (Whole(71, 0) & 4) != 0;
            set => Flag(71, 4, value);
        }

        /// <summary>Gets or sets whether the front clip is at the eye.</summary>
        public bool FrontClipAtEye
        {
            get => (Whole(71, 0) & 16) == 0;
            set => Flag(71, 16, !value);
        }

        /// <summary>Gets or sets the elevation of the view's coordinate system.</summary>
        public double Elevation
        {
            get => Real(146, 0.0);
            set => Put(146, value);
        }

        // Whether the record keeps a coordinate system.
        private protected virtual bool HasUcs => true;

        private protected virtual void KeepsUcs() { }

        /// <summary>Gets the coordinate system of the view; eBadUcs for a view that keeps none.</summary>
        public CoordinateSystem3d Ucs =>
            HasUcs
                ? new CoordinateSystem3d(Point3(110), Vector3(111, 1.0, 0.0, 0.0), Vector3(112, 0.0, 1.0, 0.0))
                : throw new Exception(ErrorStatus.BadUcs);

        /// <summary>Gets the named coordinate system of the view; null where it has none.</summary>
        public ObjectId UcsName => Home == null ? ObjectId.Null : Home.IdOfHandle(Group(345));

        /// <summary>Gets which side view the coordinate system is, where it is one.</summary>
        public OrthographicView UcsOrthographic => (OrthographicView)Whole(79, 0);

        /// <summary>Gets which side the view looks from, where the direction is along an axis of the world.</summary>
        public OrthographicView ViewOrthographic
        {
            get
            {
                Vector3d direction = ViewDirection;

                foreach ((OrthographicView view, Vector3d along) in Sides)
                {
                    if (direction.X == along.X && direction.Y == along.Y && direction.Z == along.Z)
                    {
                        return view;
                    }
                }

                return OrthographicView.NonOrthoView;
            }
        }

        // The direction of each side view and the X and Y of its coordinate system.
        private static readonly (OrthographicView, Vector3d)[] Sides =
        {
            (OrthographicView.TopView, new Vector3d(0, 0, 1)),
            (OrthographicView.BottomView, new Vector3d(0, 0, -1)),
            (OrthographicView.FrontView, new Vector3d(0, -1, 0)),
            (OrthographicView.BackView, new Vector3d(0, 1, 0)),
            (OrthographicView.LeftView, new Vector3d(-1, 0, 0)),
            (OrthographicView.RightView, new Vector3d(1, 0, 0)),
        };

        private static (Vector3d X, Vector3d Y) AxesOf(OrthographicView view) =>
            view switch
            {
                OrthographicView.TopView => (new Vector3d(1, 0, 0), new Vector3d(0, 1, 0)),
                OrthographicView.BottomView => (new Vector3d(-1, 0, 0), new Vector3d(0, 1, 0)),
                OrthographicView.FrontView => (new Vector3d(1, 0, 0), new Vector3d(0, 0, 1)),
                OrthographicView.BackView => (new Vector3d(-1, 0, 0), new Vector3d(0, 0, 1)),
                OrthographicView.LeftView => (new Vector3d(0, -1, 0), new Vector3d(0, 0, 1)),
                OrthographicView.RightView => (new Vector3d(0, 1, 0), new Vector3d(0, 0, 1)),
                _ => throw new Exception(ErrorStatus.InvalidInput),
            };

        /// <summary>Makes the view look from a side, not turned.</summary>
        /// <param name="view">The side.</param>
        public void SetViewDirection(OrthographicView view)
        {
            Vector3d along = Sides.FirstOrDefault(s => s.Item1 == view).Item2;

            if (along.Length == 0.0)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            ViewDirection = along;
            ViewTwist = 0.0;
        }

        private void SetUcs(Point3d origin, Vector3d x, Vector3d y, OrthographicView side, string name)
        {
            var groups = new List<(int, string)>();
            groups.AddRange(Triple(110, origin.X, origin.Y, origin.Z));
            groups.AddRange(Triple(111, x.X, x.Y, x.Z));
            groups.AddRange(Triple(112, y.X, y.Y, y.Z));
            groups.Add((79, Text((int)side)));

            if (name != null)
            {
                groups.Add((345, name));
            }

            KeepsUcs();
            Put(groups.ToArray());
        }

        /// <summary>Gives the view a coordinate system.</summary>
        /// <param name="origin">Its origin.</param>
        /// <param name="x">The direction of its X axis.</param>
        /// <param name="y">The direction of its Y axis.</param>
        public void SetUcs(Point3d origin, Vector3d x, Vector3d y) =>
            SetUcs(origin, x, y, OrthographicView.NonOrthoView, null);

        /// <summary>Gives the view the coordinate system of a side.</summary>
        /// <param name="view">The side.</param>
        public void SetUcs(OrthographicView view)
        {
            (Vector3d x, Vector3d y) = AxesOf(view);
            SetUcs(Point3d.Origin, x, y, view, null);
        }

        /// <summary>Gives the view a named coordinate system of the drawing.</summary>
        /// <param name="id">The record of the UCS table.</param>
        public void SetUcs(ObjectId id)
        {
            if (id.Database?.Find(id.Number) is not DxfUcsTableRecord ucs)
            {
                throw new Exception(ErrorStatus.NotThatKindOfClass);
            }

            SetUcs(From(ucs.Origin), From(ucs.XAxis), From(ucs.YAxis), OrthographicView.NonOrthoView, ucs.Handle);
        }

        /// <summary>Gives the view the world's coordinate system.</summary>
        public void SetUcsToWorld() => SetUcs(Point3d.Origin, new Vector3d(1, 0, 0), new Vector3d(0, 1, 0));

        private static Point3d From(GeoPoint3 point) => new Point3d(point.X, point.Y, point.Z);

        private static Vector3d From(GeoVector3 vector) => new Vector3d(vector.X, vector.Y, vector.Z);
    }

    /// <summary>A named view, as AutoCAD's <c>ViewTableRecord</c>.</summary>
    public class ViewTableRecord : AbstractViewTableRecord
    {
        /// <summary>Makes a view of 1 by 1 about the origin, in no drawing: <see cref="SymbolTable.Add"/> puts it in one.</summary>
        public ViewTableRecord()
            : base(new DxfViewTableRecord()) { }

        internal ViewTableRecord(Database database, ulong handle)
            : base(database, handle) { }

        private protected override int CenterCode => 10;
        private protected override int TargetCode => 12;
        private protected override int DirectionCode => 11;
        private protected override int TwistCode => 50;

        private protected override double WidthOf
        {
            get => Real(41, 1.0);
            set => Put(41, value);
        }

        private protected override bool HasUcs => IsUcsAssociatedToView;

        private protected override void KeepsUcs() => Put((72, "1"));

        /// <summary>Gets whether the view keeps a coordinate system.</summary>
        public bool IsUcsAssociatedToView => Whole(72, 0) != 0;

        /// <summary>Lets the view keep no coordinate system.</summary>
        public void DisassociateUcsFromView() => Put((72, "0"));

        /// <summary>Gets or sets whether the view is one of a layout's paper space.</summary>
        public bool IsPaperspaceView
        {
            get => (Whole(70, 0) & 1) != 0;
            set => Flag(70, 1, value);
        }

        private DxfViewTableRecord View => (DxfViewTableRecord)Dxf;

        /// <summary>Gets or sets the name of the layer state the view restores; a view in a drawing only takes one.</summary>
        public string LayerState
        {
            get => View.LayerState ?? string.Empty;
            set => Change<DxfViewTableRecord>(view => view.LayerState = value ?? string.Empty);
        }

        /// <summary>Gets or sets the layout the view belongs to; null for one of model space.</summary>
        public ObjectId Layout
        {
            get => Home == null || View.Layout is not DxfLayout layout ? ObjectId.Null : Home.IdOf(layout);
            set
            {
                DxfLayout layout = value.IsNull
                    ? null
                    : value.Database.Find(value.Number) as DxfLayout
                        ?? throw new Exception(ErrorStatus.NotThatKindOfClass);
                Change<DxfViewTableRecord>(view => view.Layout = layout);
            }
        }
    }

    /// <summary>
    /// A tiled viewport of model space, as AutoCAD's <c>ViewportTableRecord</c>. OpenCAD2D writes the view of <c>*Active</c>
    /// from the canvas when a document's drawing is saved, so a tool sets the view shown with
    /// <see cref="EditorInput.Editor.SetCurrentView"/>.
    /// </summary>
    public class ViewportTableRecord : AbstractViewTableRecord
    {
        internal ViewportTableRecord(Database database, ulong handle)
            : base(database, handle) { }

        private protected override int CenterCode => 12;
        private protected override int TargetCode => 17;
        private protected override int DirectionCode => 16;
        private protected override int TwistCode => 51;

        private DxfViewportTableRecord Viewport => (DxfViewportTableRecord)Dxf;

        private protected override double WidthOf
        {
            // A VPORT keeps its width as the shape of the view.
            get => Real(41, 1.0) * Height;
            set => Put(41, value / Height);
        }

        /// <summary>Gets or sets the lower left corner of the viewport on the screen, each 0 to 1.</summary>
        public Point2d LowerLeftCorner
        {
            get => Point2(10);
            set => Point2(10, value);
        }

        /// <summary>Gets or sets the upper right corner of the viewport on the screen, each 0 to 1.</summary>
        public Point2d UpperRightCorner
        {
            get => Point2(11);
            set => Point2(11, value);
        }

        /// <summary>Gets the number of the viewport: 2 for the first one shown.</summary>
        public new int Number
        {
            get
            {
                int number = 2;

                foreach (DxfViewportTableRecord record in Home.Drawing.ViewportTable)
                {
                    if (ReferenceEquals(record, Viewport))
                    {
                        return number;
                    }

                    number++;
                }

                return 0;
            }
        }

        /// <summary>Gets or sets how many sides a circle is drawn with.</summary>
        public short CircleSides
        {
            get => (short)Whole(72, 100);
            set => Put((72, Text(value)));
        }

        /// <summary>Gets or sets whether zooming redraws no more than it must.</summary>
        public bool FastZoomsEnabled
        {
            get => Whole(73, 1) != 0;
            set => Put((73, value ? "1" : "0"));
        }

        /// <summary>Gets or sets whether the UCS icon is shown.</summary>
        public bool IconEnabled
        {
            get => Viewport.IconEnabled;
            set => Change<DxfViewportTableRecord>(v => v.IconEnabled = value);
        }

        /// <summary>Gets or sets whether the UCS icon is at the origin.</summary>
        public bool IconAtOrigin
        {
            get => Viewport.IconAtOrigin;
            set => Change<DxfViewportTableRecord>(v => v.IconAtOrigin = value);
        }

        /// <summary>Gets or sets whether the cursor snaps to the snap grid.</summary>
        public bool SnapEnabled
        {
            get => Viewport.SnapEnabled;
            set => Change<DxfViewportTableRecord>(v => v.SnapEnabled = value);
        }

        /// <summary>Gets or sets whether the grid is shown.</summary>
        public bool GridEnabled
        {
            get => Viewport.GridEnabled;
            set => Change<DxfViewportTableRecord>(v => v.GridEnabled = value);
        }

        /// <summary>Gets or sets the spacing of the snap grid.</summary>
        public Point2d SnapIncrements
        {
            get => new Point2d(Viewport.SnapIncrements.X, Viewport.SnapIncrements.Y);
            set => Change<DxfViewportTableRecord>(v => v.SnapIncrements = new GeoVector2(value.X, value.Y));
        }

        /// <summary>Gets or sets the spacing of the grid.</summary>
        public Point2d GridIncrements
        {
            get => new Point2d(Viewport.GridIncrements.X, Viewport.GridIncrements.Y);
            set => Change<DxfViewportTableRecord>(v => v.GridIncrements = new GeoVector2(value.X, value.Y));
        }

        /// <summary>Gets or sets the point the snap grid goes through.</summary>
        public Point2d SnapBase
        {
            get => new Point2d(Viewport.SnapBase.X, Viewport.SnapBase.Y);
            set => Change<DxfViewportTableRecord>(v => v.SnapBase = new GeoPoint2(value.X, value.Y));
        }

        /// <summary>Gets or sets the angle of the snap grid, radians.</summary>
        public double SnapAngle
        {
            get => Viewport.SnapAngle;
            set => Change<DxfViewportTableRecord>(v => v.SnapAngle = value);
        }

        /// <summary>Gets or sets whether the snap grid is an isometric one.</summary>
        public bool IsometricSnapEnabled
        {
            get => Viewport.IsometricSnapEnabled;
            set => Change<DxfViewportTableRecord>(v => v.IsometricSnapEnabled = value);
        }

        /// <summary>Gets or sets the isometric plane: 0 left, 1 top, 2 right.</summary>
        public short SnapPair
        {
            get => (short)Viewport.SnapPair;
            set => Change<DxfViewportTableRecord>(v => v.SnapPair = value);
        }

        /// <summary>Gets or sets every how many grid lines is a major one.</summary>
        public short GridMajor
        {
            get => (short)Viewport.GridMajor;
            set => Change<DxfViewportTableRecord>(v => v.GridMajor = value);
        }

        // Group 60: 1 the grid goes past the limits, 2 it adapts, 4 it subdivides, 8 it follows the dynamic UCS.
        private bool Grid(int bit) => (Viewport.GridDisplay & bit) != 0;

        private void Grid(int bit, bool value) =>
            Change<DxfViewportTableRecord>(v => v.GridDisplay = value ? v.GridDisplay | bit : v.GridDisplay & ~bit);

        /// <summary>Gets or sets whether the grid is kept within the limits.</summary>
        public bool GridBoundToLimits
        {
            get => !Grid(1);
            set => Grid(1, !value);
        }

        /// <summary>Gets or sets whether the grid's spacing follows the zoom.</summary>
        public bool GridAdaptive
        {
            get => Grid(2);
            set => Grid(2, value);
        }

        /// <summary>Gets or sets whether an adaptive grid is not subdivided below its spacing.</summary>
        public bool GridSubdivisionRestricted
        {
            get => !Grid(4);
            set => Grid(4, !value);
        }

        /// <summary>Gets or sets whether the grid follows the dynamic UCS.</summary>
        public bool GridFollow
        {
            get => Grid(8);
            set => Grid(8, value);
        }

        /// <summary>Gets or sets whether a change of the UCS shows its plan view.</summary>
        public bool UcsFollowMode
        {
            get => (Whole(71, 0) & 8) != 0;
            set => Flag(71, 8, value);
        }

        /// <summary>Gets or sets whether the viewport keeps a coordinate system of its own.</summary>
        public bool UcsSavedWithViewport
        {
            get => Whole(65, 1) != 0;
            set => Put((65, value ? "1" : "0"));
        }
    }

    /// <summary>A named coordinate system, as AutoCAD's <c>UcsTableRecord</c>.</summary>
    public class UcsTableRecord : SymbolTableRecord
    {
        /// <summary>Makes a record of the world's axes, in no drawing: <see cref="SymbolTable.Add"/> puts it in one.</summary>
        public UcsTableRecord()
            : base(new DxfUcsTableRecord { XAxis = GeoVector3.XAxis, YAxis = GeoVector3.YAxis }) { }

        internal UcsTableRecord(Database database, ulong handle)
            : base(database, handle) { }

        private DxfUcsTableRecord Record => (DxfUcsTableRecord)Dxf;

        /// <summary>Gets or sets the origin, world coordinates.</summary>
        public Point3d Origin
        {
            get => new Point3d(Record.Origin.X, Record.Origin.Y, Record.Origin.Z);
            set => Change<DxfUcsTableRecord>(u => u.Origin = new GeoPoint3(value.X, value.Y, value.Z));
        }

        /// <summary>Gets or sets the direction of the X axis, kept at length 1.</summary>
        public Vector3d XAxis
        {
            get => Unit(Record.XAxis);
            set => Change<DxfUcsTableRecord>(u => u.XAxis = new GeoVector3(value.X, value.Y, value.Z));
        }

        /// <summary>Gets or sets the direction of the Y axis, kept at length 1.</summary>
        public Vector3d YAxis
        {
            get => Unit(Record.YAxis);
            set => Change<DxfUcsTableRecord>(u => u.YAxis = new GeoVector3(value.X, value.Y, value.Z));
        }

        private static Vector3d Unit(GeoVector3 axis)
        {
            var vector = new Vector3d(axis.X, axis.Y, axis.Z);
            return vector.Length > 0.0 ? vector / vector.Length : vector;
        }
    }
}
