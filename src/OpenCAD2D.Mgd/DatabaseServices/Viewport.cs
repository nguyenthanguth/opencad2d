using System;
using System.Collections;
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
using Vector2d = OpenCAD2D.Geometry.Vector2d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>A window of a layout that shows model space, as AutoCAD's <c>Viewport</c>.</summary>
    public class Viewport : Entity
    {
        /// <summary>Makes a viewport of no size, off, in no drawing: it is appended to a layout's block.</summary>
        public Viewport()
            : base(new DxfViewport()) { }

        internal Viewport(Database database, ulong handle)
            : base(database, handle) { }

        private DxfViewport View => (DxfViewport)Dxf;

        private void Write(Action<DxfViewport> write) => Change(write);

        private static double Positive(double value) =>
            value > 0.0 ? value : throw new Exception(ErrorStatus.InvalidInput);

        private static Point3d Of(GeoPoint3 point) => new Point3d(point.X, point.Y, point.Z);

        private static Point2d Of(GeoPoint2 point) => new Point2d(point.X, point.Y);

        private static GeoPoint3 To(Point3d point) => new GeoPoint3(point.X, point.Y, point.Z);

        private static GeoPoint2 To(Point2d point) => new GeoPoint2(point.X, point.Y);

        /// <summary>Gets or sets the middle of the viewport on the sheet.</summary>
        public Point3d CenterPoint
        {
            get => Of(View.CenterPoint);
            set => Write(v => v.CenterPoint = To(value));
        }

        /// <summary>Gets or sets the width on the sheet, above nought.</summary>
        public double Width
        {
            get => View.Width;
            set
            {
                double width = Positive(value);
                Write(v => v.Width = width);
            }
        }

        /// <summary>Gets or sets the height on the sheet, above nought; the view's height stays.</summary>
        public double Height
        {
            get => View.Height;
            set
            {
                double height = Positive(value);
                Write(v => v.Height = height);
            }
        }

        /// <summary>Gets the number of the viewport in its layout: 1 for the sheet's own, -1 while it is off.</summary>
        public new int Number => Home == null ? -1 : View.Number;

        /// <summary>Gets or sets whether the viewport shows its view; set in a drawing (eNotInDatabase before).</summary>
        public bool On
        {
            get => Home != null && View.On;
            set
            {
                if (Home == null)
                {
                    throw new Exception(ErrorStatus.NotInDatabase);
                }

                Write(v => v.On = value);
            }
        }

        /// <summary>Gets or sets whether the view is locked against zooming by hand; a tool still sets it.</summary>
        public bool Locked
        {
            get => View.Locked;
            set => Write(v => v.Locked = value);
        }

        /// <summary>Gets or sets the middle of the view, in the coordinates of the view.</summary>
        public Point2d ViewCenter
        {
            get => Of(View.ViewCenter);
            set => Write(v => v.ViewCenter = To(value));
        }

        /// <summary>Gets or sets the height of the view, drawing units, above nought.</summary>
        public double ViewHeight
        {
            get => View.ViewHeight;
            set
            {
                double height = Positive(value);
                Write(v => v.ViewHeight = height);
            }
        }

        /// <summary>Gets or sets the point the view looks at.</summary>
        public Point3d ViewTarget
        {
            get => Of(View.ViewTarget);
            set => Write(v => v.ViewTarget = To(value));
        }

        /// <summary>Gets or sets the direction from the target to the eye.</summary>
        public Vector3d ViewDirection
        {
            get => new Vector3d(View.ViewDirection.X, View.ViewDirection.Y, View.ViewDirection.Z);
            set => Write(v => v.ViewDirection = new GeoVector3(value.X, value.Y, value.Z));
        }

        /// <summary>Gets or sets how far the view is turned, radians.</summary>
        public double TwistAngle
        {
            get => View.TwistAngle;
            set => Write(v => v.TwistAngle = value);
        }

        /// <summary>
        /// Gets or sets the scale, paper over drawing: 0.02 is 1:50. Nought fits the drawing into the viewport; below nought
        /// is eInvalidInput.
        /// </summary>
        public double CustomScale
        {
            get => View.CustomScale;
            set
            {
                if (value == 0.0)
                {
                    Fit();
                    return;
                }

                double scale = Positive(value);
                Write(v => v.CustomScale = scale);
            }
        }

        // Fits model space into the viewport; where there is nothing to fit, the limits, as AutoCAD 2021 does.
        private void Fit()
        {
            if (Home == null || Home.Drawing.ModelSpace.Any(e => !e.IsErased))
            {
                Write(v => v.StandardScale = DxfStandardScaleType.ScaleToFit);
                return;
            }

            GeoPoint2 min = new GeoPoint2(Home.Limmin.X, Home.Limmin.Y);
            GeoPoint2 max = new GeoPoint2(Home.Limmax.X, Home.Limmax.Y);
            Write(v =>
            {
                v.ViewCenter = new GeoPoint2((min.X + max.X) / 2.0, (min.Y + max.Y) / 2.0);
                v.ViewHeight = Math.Max(max.Y - min.Y, (max.X - min.X) * v.Height / v.Width);
            });
        }

        /// <summary>Gets or sets the standard scale the viewport is at; CustomScale is not set (eInvalidInput).</summary>
        public StandardScaleType StandardScale
        {
            get => (StandardScaleType)View.StandardScale;
            set
            {
                if (value == StandardScaleType.CustomScale)
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                if (value == StandardScaleType.ScaleToFit)
                {
                    Fit();
                    return;
                }

                Write(v => v.StandardScale = (DxfStandardScaleType)value);
            }
        }

        /// <summary>Gets or sets whether an object clips the viewport.</summary>
        public bool NonRectClipOn
        {
            get => View.NonRectClipOn;
            set => Write(v => v.NonRectClipOn = value);
        }

        /// <summary>
        /// Gets or sets the entity of the layout that clips the viewport; null takes the clip away. It is told while the
        /// clip is off too.
        /// </summary>
        public ObjectId NonRectClipEntityId
        {
            get => Home != null && ClipOf(Home, View) is DxfEntity clip ? Home.IdOf(clip) : ObjectId.Null;
            set
            {
                if (value.IsNull)
                {
                    Write(v => v.RemoveClip());
                    return;
                }

                DxfEntity boundary =
                    value.Database.Find(value.Number) as DxfEntity ?? throw new Exception(ErrorStatus.NotAnEntity);
                Write(v =>
                {
                    // The library fits the frame to the boundary, as VPCLIP does; AutoCAD 2021's property leaves it.
                    GeoPoint3 center = v.CenterPoint;
                    double width = v.Width;
                    double height = v.Height;
                    double viewHeight = v.ViewHeight;
                    GeoPoint2 viewCenter = v.ViewCenter;
                    v.ClipTo(boundary);
                    v.CenterPoint = center;
                    v.Width = width;
                    v.Height = height;
                    v.ViewHeight = viewHeight;
                    v.ViewCenter = viewCenter;
                });
            }
        }

        // The entity group 340 names, the clip on or off: the library's property tells it only while the clip is on.
        internal static DxfEntity ClipOf(Database database, DxfViewport viewport) =>
            ulong.TryParse(
                CadViewRecordGroups.Get(viewport, 340),
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,
                out ulong handle
            ) && database.Find(handle) is DxfEntity { IsErased: false } clip
                ? clip
                : null;

        // The layers the ids of a walker name; no id at all is eNullObjectId, and what is no layer, or an erased one, is
        // passed over (AutoCAD 2021 keeps such an id in its list, which the library cannot).
        private static List<DxfLayerTableRecord> Layers(IEnumerator ids)
        {
            ArgumentNullException.ThrowIfNull(ids);
            var layers = new List<DxfLayerTableRecord>();

            while (ids.MoveNext())
            {
                if (ids.Current is not ObjectId id)
                {
                    continue;
                }

                if (id.IsNull)
                {
                    throw new Exception(ErrorStatus.NullObjectId);
                }

                if (id.Database.Find(id.Number) is DxfLayerTableRecord { IsErased: false } layer)
                {
                    layers.Add(layer);
                }
            }

            return layers;
        }

        /// <summary>Freezes layers in the viewport.</summary>
        /// <param name="layerIds">A walk over the ids of layers.</param>
        public void FreezeLayersInViewport(IEnumerator layerIds)
        {
            List<DxfLayerTableRecord> layers = Layers(layerIds);
            Write(v => v.FreezeLayersInViewport(layers));
        }

        /// <summary>Thaws layers in the viewport.</summary>
        /// <param name="layerIds">A walk over the ids of layers.</param>
        public void ThawLayersInViewport(IEnumerator layerIds)
        {
            List<DxfLayerTableRecord> layers = Layers(layerIds);
            Write(v => v.ThawLayersInViewport(layers));
        }

        /// <summary>Thaws every layer in the viewport.</summary>
        public void ThawAllLayersInViewport() => Write(v => v.ThawAllLayersInViewport());

        /// <summary>Gets the layers frozen in the viewport, in the order they were made, as AutoCAD 2021 tells them.</summary>
        /// <returns>Their ids.</returns>
        public ObjectIdCollection GetFrozenLayers()
        {
            var ids = new ObjectIdCollection();

            if (Home != null)
            {
                foreach (ObjectId id in View.GetFrozenLayers().Select(Home.IdOf).OrderBy(id => id.Number))
                {
                    ids.Add(id);
                }
            }

            return ids;
        }

        /// <summary>Gets whether a layer is frozen in the viewport.</summary>
        /// <param name="layerId">The layer.</param>
        /// <returns>True where it is.</returns>
        public bool IsLayerFrozenInViewport(ObjectId layerId) =>
            layerId.Database?.Find(layerId.Number) is DxfLayerTableRecord layer && View.IsLayerFrozenInViewport(layer);

        /// <summary>Gets or sets the lens length of a perspective view, mm.</summary>
        public double LensLength
        {
            get => View.LensLength;
            set => Write(v => v.LensLength = value);
        }

        /// <summary>Gets or sets how far the front clip stands from the target.</summary>
        public double FrontClipDistance
        {
            get => View.FrontClipDistance;
            set => Write(v => v.FrontClipDistance = value);
        }

        /// <summary>Gets or sets how far the back clip stands from the target.</summary>
        public double BackClipDistance
        {
            get => View.BackClipDistance;
            set => Write(v => v.BackClipDistance = value);
        }

        /// <summary>Gets or sets whether the view is a perspective one.</summary>
        public bool PerspectiveOn
        {
            get => View.PerspectiveOn;
            set => Write(v => v.PerspectiveOn = value);
        }

        /// <summary>Gets or sets whether the front of the view is clipped.</summary>
        public bool FrontClipOn
        {
            get => View.FrontClipOn;
            set => Write(v => v.FrontClipOn = value);
        }

        /// <summary>Gets or sets whether the back of the view is clipped.</summary>
        public bool BackClipOn
        {
            get => View.BackClipOn;
            set => Write(v => v.BackClipOn = value);
        }

        /// <summary>Gets or sets whether the front clip is at the eye.</summary>
        public bool FrontClipAtEyeOn
        {
            get => View.FrontClipAtEyeOn;
            set => Write(v => v.FrontClipAtEyeOn = value);
        }

        /// <summary>Gets or sets whether a change of the UCS shows its plan view.</summary>
        public bool UcsFollowModeOn
        {
            get => View.UcsFollowModeOn;
            set => Write(v => v.UcsFollowModeOn = value);
        }

        /// <summary>Gets or sets whether hidden lines are removed.</summary>
        public bool HiddenLinesRemoved
        {
            get => View.HiddenLinesRemoved;
            set => Write(v => v.HiddenLinesRemoved = value);
        }

        /// <summary>Gets or sets whether zooming redraws no more than it must.</summary>
        public bool FastZoomOn
        {
            get => View.FastZoomOn;
            set => Write(v => v.FastZoomOn = value);
        }

        /// <summary>Gets or sets how many sides a circle is drawn with.</summary>
        public int CircleSides
        {
            get => View.CircleSides;
            set => Write(v => v.CircleSides = value);
        }

        /// <summary>Gets which side the view looks from, where it looks along an axis.</summary>
        public OrthographicView ViewOrthographic => (OrthographicView)View.ViewOrthographic;

        /// <summary>Makes the view look from a side.</summary>
        /// <param name="view">The side.</param>
        public void SetViewDirection(OrthographicView view) =>
            Write(v => v.SetViewDirection((DxfOrthographicView)view));

        /// <summary>Gets or sets whether the cursor snaps to the snap grid.</summary>
        public bool SnapOn
        {
            get => View.SnapOn;
            set => Write(v => v.SnapOn = value);
        }

        /// <summary>Gets or sets whether the snap grid is an isometric one.</summary>
        public bool SnapIsometric
        {
            get => View.SnapIsometric;
            set => Write(v => v.SnapIsometric = value);
        }

        /// <summary>Gets or sets the isometric plane.</summary>
        public int SnapIsoPair
        {
            get => View.SnapIsoPair;
            set => Write(v => v.SnapIsoPair = value);
        }

        /// <summary>Gets or sets the angle of the snap grid, radians.</summary>
        public double SnapAngle
        {
            get => View.SnapAngle;
            set => Write(v => v.SnapAngle = value);
        }

        /// <summary>Gets or sets the point the snap grid goes through.</summary>
        public Point2d SnapBasePoint
        {
            get => Of(View.SnapBasePoint);
            set => Write(v => v.SnapBasePoint = To(value));
        }

        /// <summary>Gets or sets the spacing of the snap grid.</summary>
        public Vector2d SnapIncrement
        {
            get => new Vector2d(View.SnapIncrement.X, View.SnapIncrement.Y);
            set => Write(v => v.SnapIncrement = new GeoVector2(value.X, value.Y));
        }

        /// <summary>Gets or sets whether the grid is shown.</summary>
        public bool GridOn
        {
            get => View.GridOn;
            set => Write(v => v.GridOn = value);
        }

        /// <summary>Gets or sets the spacing of the grid.</summary>
        public Vector2d GridIncrement
        {
            get => new Vector2d(View.GridIncrement.X, View.GridIncrement.Y);
            set => Write(v => v.GridIncrement = new GeoVector2(value.X, value.Y));
        }

        /// <summary>Gets or sets every how many grid lines is a major one.</summary>
        public short GridMajor
        {
            get => View.GridMajor;
            set => Write(v => v.GridMajor = value);
        }

        /// <summary>Gets or sets whether the grid is kept within the limits.</summary>
        public bool GridBoundToLimits
        {
            get => View.GridBoundToLimits;
            set => Write(v => v.GridBoundToLimits = value);
        }

        /// <summary>Gets or sets whether the grid's spacing follows the zoom.</summary>
        public bool GridAdaptive
        {
            get => View.GridAdaptive;
            set => Write(v => v.GridAdaptive = value);
        }

        /// <summary>Gets or sets whether an adaptive grid is not subdivided below its spacing.</summary>
        public bool GridSubdivisionRestricted
        {
            get => View.GridSubdivisionRestricted;
            set => Write(v => v.GridSubdivisionRestricted = value);
        }

        /// <summary>Gets or sets whether the grid follows the dynamic UCS.</summary>
        public bool GridFollow
        {
            get => View.GridFollow;
            set => Write(v => v.GridFollow = value);
        }

        /// <summary>Gets or sets whether the UCS icon is shown.</summary>
        public bool UcsIconVisible
        {
            get => View.UcsIconVisible;
            set => Write(v => v.UcsIconVisible = value);
        }

        /// <summary>Gets or sets whether the UCS icon is at the origin.</summary>
        public bool UcsIconAtOrigin
        {
            get => View.UcsIconAtOrigin;
            set => Write(v => v.UcsIconAtOrigin = value);
        }

        /// <summary>Gets or sets whether the viewport keeps a coordinate system of its own.</summary>
        public bool UcsPerViewport
        {
            get => View.UcsPerViewport;
            set => Write(v => v.UcsPerViewport = value);
        }

        private static Vector3d Of(GeoVector3 vector) => new Vector3d(vector.X, vector.Y, vector.Z);

        private static GeoVector3 To(Vector3d vector) => new GeoVector3(vector.X, vector.Y, vector.Z);

        /// <summary>Gets the coordinate system of the viewport.</summary>
        /// <param name="origin">Its origin.</param>
        /// <param name="x">The direction of its X axis.</param>
        /// <param name="y">The direction of its Y axis.</param>
        public void GetUcs(ref Point3d origin, ref Vector3d x, ref Vector3d y)
        {
            View.GetUcs(out GeoPoint3 at, out GeoVector3 across, out GeoVector3 up);
            origin = Of(at);
            x = Of(across);
            y = Of(up);
        }

        /// <summary>Gets or sets the coordinate system of the viewport.</summary>
        public CoordinateSystem3d Ucs
        {
            get
            {
                View.GetUcs(out GeoPoint3 origin, out GeoVector3 x, out GeoVector3 y);
                return new CoordinateSystem3d(Of(origin), Of(x), Of(y));
            }
            set => SetUcs(value.Origin, value.Xaxis, value.Yaxis);
        }

        /// <summary>Gives the viewport a coordinate system.</summary>
        /// <param name="origin">Its origin.</param>
        /// <param name="x">The direction of its X axis.</param>
        /// <param name="y">The direction of its Y axis.</param>
        public void SetUcs(Point3d origin, Vector3d x, Vector3d y) => Write(v => v.SetUcs(To(origin), To(x), To(y)));

        /// <summary>Gives the viewport the coordinate system of a side.</summary>
        /// <param name="view">The side.</param>
        public void SetUcs(OrthographicView view) => Write(v => v.SetUcs((DxfOrthographicView)view));

        /// <summary>Gives the viewport a named coordinate system of the drawing.</summary>
        /// <param name="userCoordinateSystemId">The record of the UCS table.</param>
        public void SetUcs(ObjectId userCoordinateSystemId)
        {
            if (userCoordinateSystemId.Database?.Find(userCoordinateSystemId.Number) is not DxfUcsTableRecord ucs)
            {
                throw new Exception(ErrorStatus.NotThatKindOfClass);
            }

            Write(v => v.SetUcs(ucs.Origin, ucs.XAxis, ucs.YAxis));
        }

        /// <summary>Gives the viewport the world's coordinate system.</summary>
        public void SetUcsToWorld() => Write(v => v.SetUcsToWorld());

        /// <summary>Gets which side view the coordinate system is, where it is one.</summary>
        public OrthographicView UcsOrthographic => (OrthographicView)View.UcsOrthographic;

        /// <summary>Gets the named coordinate system of the viewport; null where it has none.</summary>
        public ObjectId UcsName =>
            Home != null && View.UcsName is { Length: > 0 } name && Home.Drawing.UcsTable.Has(name)
                ? Home.IdOf(Home.Drawing.UcsTable[name])
                : ObjectId.Null;

        /// <summary>Gets or sets the elevation of the viewport's coordinate system.</summary>
        public double Elevation
        {
            get => View.Elevation;
            set => Write(v => v.Elevation = value);
        }

        /// <summary>Gets or sets the plot style table of the viewport.</summary>
        public string PlotStyleSheet
        {
            get => View.PlotStyleSheet ?? string.Empty;
            set => Write(v => v.PlotStyleSheet = value ?? string.Empty);
        }

        /// <summary>Gets the plot style table the viewport is plotted with: its own, else the layout's.</summary>
        public string EffectivePlotStyleSheet => View.EffectivePlotStyleSheet ?? string.Empty;

        /// <summary>Gets or sets how the viewport is shaded when plotted.</summary>
        public ShadePlotType ShadePlot
        {
            get => (ShadePlotType)View.ShadePlot;
            set => Write(v => v.SetShadePlot((DxfShadePlotType)value, null));
        }

        /// <summary>
        /// Sets how the viewport is shaded when plotted and by what: a visual style of the drawing for VisualStyle, an object
        /// of it for RenderPreset. The other ways take no object, and one given is dropped, as AutoCAD 2021 drops it.
        /// </summary>
        /// <param name="type">How it is shaded.</param>
        /// <param name="shadePlotId">The visual style or render preset.</param>
        /// <exception cref="Runtime.Exception">
        /// eInvalidInput for a visual style or render preset with no object of the drawing, or a visual style that is none.
        /// </exception>
        public void SetShadePlot(ShadePlotType type, ObjectId shadePlotId)
        {
            DxfDBObject by = null;

            if (type is ShadePlotType.VisualStyle or ShadePlotType.RenderPreset)
            {
                by = (
                    Home != null && ReferenceEquals(shadePlotId.Database, Home) ? Home.Find(shadePlotId.Number) : null
                ) ?? throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);

                if (type == ShadePlotType.VisualStyle && !Home.IsVisualStyle(by))
                {
                    throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
                }
            }

            Write(v => v.SetShadePlot((DxfShadePlotType)type, by));
        }

        /// <summary>Gets the visual style or render preset the viewport is shaded by; null for none.</summary>
        public ObjectId ShadePlotId =>
            Home != null && CadViewRecordGroups.Get(View, 333) is string handle
                ? Home.IdOfHandle(handle)
                : ObjectId.Null;

        /// <summary>Gets whether the viewport is plotted as wires.</summary>
        public bool PlotWireframe => View.PlotWireframe;

        /// <summary>Gets whether the viewport is plotted as a picture.</summary>
        public bool PlotAsRaster => View.PlotAsRaster;
    }
}
