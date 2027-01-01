using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Model space worked in through a viewport of a layout, as AutoCAD's MSPACE: the layout is still the one shown, but
    /// picks, snaps and commands work in model space as the viewport shows it, and zooming changes the viewport's view.
    /// </summary>
    public sealed partial class CadDocument
    {
        /// <summary>Raised when model space is entered through a viewport, another viewport is made the one worked through, or the paper is worked on again.</summary>
        public event EventHandler ActiveViewportChanged;

        /// <summary>
        /// Gets the viewport of the layout shown whose model space is worked in (MSPACE), as AutoCAD's current viewport; null
        /// on the paper (PSPACE), in model space, and where that viewport has been erased or switched off since.
        /// </summary>
        public DxfViewport ActiveViewport => WorkedThrough(CurrentSpace, CurrentSpace?.Through);

        /// <summary>
        /// Gets the space edits go into: model space while a viewport is worked through (<see cref="ActiveViewport"/>), else the
        /// space shown (<see cref="CurrentSpace"/>). A line drawn in a viewport of Layout1 goes into model space.
        /// </summary>
        public CadSpace WorkingSpace => ActiveViewport != null ? ModelSpace : CurrentSpace;

        /// <summary>
        /// Gets whether the layout shown has a viewport that is on, with a frame and a view of some size, on a layer that is
        /// shown, and whose view is not a plan from above (<see cref="CadViewports.HasPlanView"/>): one the display draws
        /// projected and MSPACE refuses to work through.
        /// </summary>
        internal bool HasViewportWithThreeDView
        {
            get
            {
                CadSpace space = CurrentSpace;

                if (space == null || space.IsModel)
                {
                    return false;
                }

                foreach (DxfEntity entity in space.Block)
                {
                    if (
                        entity is DxfViewport viewport
                        && !viewport.IsErased
                        && viewport.Number > 1
                        && viewport.On
                        && viewport.Width > 0.0
                        && viewport.Height > 0.0
                        && viewport.ViewHeight > 0.0
                        && !CadViewports.HasPlanView(viewport)
                        && IsOnShownLayer(viewport)
                    )
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>
        /// Works in model space through a viewport of the layout shown, as a double click inside it does in AutoCAD: the
        /// selection is let go, and <see cref="ActiveViewportChanged"/> raised where it was not already the one.
        /// </summary>
        /// <param name="handle">The handle of the viewport.</param>
        /// <returns>False, nothing changed, where the layout shown has no such viewport, or the viewport cannot be worked
        /// through: the sheet's own, one switched off, or one whose view is not a plan, which the canvas cannot show the cursor
        /// in. A plan twisted by DVIEW TWist is worked through turned, as AutoCAD works through it.</returns>
        public bool EnterViewport(string handle)
        {
            CadSpace space = CurrentSpace;
            DxfViewport viewport = WorkedThrough(space, handle);

            if (viewport == null)
            {
                return false;
            }

            if (!string.Equals(space.Through, viewport.Handle, StringComparison.OrdinalIgnoreCase))
            {
                space.Through = viewport.Handle;
                space.LastThrough = viewport.Handle;
                Selection.Clear();
                ActiveViewportChanged?.Invoke(this, EventArgs.Empty);
            }

            return true;
        }

        /// <summary>Works on the paper of the layout shown again, as PSPACE: the selection let go; nothing where no viewport is worked through.</summary>
        public void LeaveViewport()
        {
            CadSpace space = CurrentSpace;

            if (space == null || space.Through == null)
            {
                return;
            }

            space.Through = null;
            Selection.Clear();
            ActiveViewportChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Gets the viewports of the layout shown that can be worked through, in the order the layout holds them, as Ctrl+R
        /// cycles them; empty in model space.
        /// </summary>
        public IReadOnlyList<DxfViewport> EnterableViewports
        {
            get
            {
                var found = new List<DxfViewport>();
                CadSpace space = CurrentSpace;

                if (space == null || space.IsModel)
                {
                    return found;
                }

                foreach (DxfEntity entity in space.Block)
                {
                    if (
                        entity is DxfViewport viewport
                        && !viewport.IsErased
                        && CadViewports.CanWorkThrough(viewport)
                        && IsOnShownLayer(viewport)
                    )
                    {
                        found.Add(viewport);
                    }
                }

                return found;
            }
        }

        /// <summary>
        /// Works through the next viewport of the layout shown, in the order of <see cref="EnterableViewports"/>, the first after
        /// the last, as Ctrl+R does in AutoCAD.
        /// </summary>
        /// <returns>False, nothing changed, on the paper or in model space.</returns>
        public bool NextViewport()
        {
            DxfViewport active = ActiveViewport;

            if (active == null)
            {
                return false;
            }

            IReadOnlyList<DxfViewport> all = EnterableViewports;
            int at = 0;

            for (int i = 0; i < all.Count; i++)
            {
                if (string.Equals(all[i].Handle, active.Handle, StringComparison.OrdinalIgnoreCase))
                {
                    at = i;
                }
            }

            return EnterViewport(all[(at + 1) % all.Count].Handle);
        }

        /// <summary>
        /// The viewport MSPACE enters: the one last worked through where it still can be, else the newest of the layout's
        /// (the last of <see cref="EnterableViewports"/>, matching AutoCAD 2021).
        /// </summary>
        internal DxfViewport ViewportToEnter()
        {
            CadSpace space = CurrentSpace;
            DxfViewport last = WorkedThrough(space, space?.LastThrough);

            if (last != null)
            {
                return last;
            }

            IReadOnlyList<DxfViewport> all = EnterableViewports;
            return all.Count > 0 ? all[all.Count - 1] : null;
        }

        /// <summary>
        /// Sets the view a viewport shows of model space, one undo step: the point at the middle of its frame and the height it
        /// shows, so its scale is its height over that one. A viewport 150 high given a view 3 000 high shows model space at
        /// 1:20. The view it showed goes on the viewport's ZOOM Previous list, 20 at most.
        /// </summary>
        /// <param name="handle">The handle of the viewport.</param>
        /// <param name="viewCenter">The point of model space at the middle of the frame, as the viewport keeps it
        /// (<see cref="DxfViewport.ViewCenter"/>, about the view's target and turned by its twist; see <see cref="CadViewports.ToView(DxfViewport, GeoPoint2)"/>).</param>
        /// <param name="viewHeight">The height of model space shown, above nought.</param>
        /// <param name="name">The name of the undo step, as ZOOM or PAN.</param>
        /// <returns>What came of it: refused for no such viewport, a height not above nought, or a viewport whose display is locked.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        public CadEditResult SetViewportView(string handle, GeoPoint2 viewCenter, double viewHeight, string name) =>
            SetViewportView(handle, viewCenter, viewHeight, name, false);

        /// <summary>
        /// Sets the view a viewport shows of model space, as <see cref="SetViewportView(string, GeoPoint2, double, string)"/>; a
        /// real-time zoom or pan, the wheel's or the middle button's, made straight after another joins its undo step, as
        /// AutoCAD 2021 combines consecutive real-time zooms and pans where UNDO Control Combine is Yes (UNDOCTL has its 16; the machine
        /// measured has No, UNDOCTL 13, and the presenter starts as it does); with UNDO Control Combine No each is a step of its own.
        /// ZOOM and PAN typed stay a step each, as AutoCAD's console undoes ZOOM 2X, ZOOM 2X and -PAN one U each.
        /// </summary>
        /// <param name="handle">The handle of the viewport.</param>
        /// <param name="viewCenter">The view's centre, as the viewport keeps it.</param>
        /// <param name="viewHeight">The height of model space shown, above nought.</param>
        /// <param name="name">The name of the undo step, as ZOOM or PAN; a step joined keeps the name of the first.</param>
        /// <param name="realTime">Whether the change is a real-time zoom or pan, which joins the step of the real-time one
        /// before it where no other step, a save or an undo came between.</param>
        /// <returns>What came of it, refused as the other overload refuses.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        public CadEditResult SetViewportView(
            string handle,
            GeoPoint2 viewCenter,
            double viewHeight,
            string name,
            bool realTime
        )
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            string refused = ViewRefused(handle, viewCenter, viewHeight);

            if (refused != null)
            {
                return CadEditResult.Refuse(refused);
            }

            var was = (DxfViewport)FindEntity(handle);
            GeoPoint2 wasCenter = was.ViewCenter;
            double wasHeight = was.ViewHeight;
            _realTime = realTime && UndoCombine;

            try
            {
                CadEditResult result = ApplyEdit(
                    name,
                    ViewRecord(handle, viewCenter, viewHeight),
                    ViewWriter(handle, viewCenter, viewHeight)
                );

                // The view it showed goes on the viewport's own ZOOM Previous list, one entry for each wheel gesture or pan.
                if (result.Succeeded && !SameView(wasCenter, wasHeight, viewCenter, viewHeight))
                {
                    KeepViewportView(result, handle, wasCenter, wasHeight);
                }

                return result;
            }
            finally
            {
                _realTime = false;
            }
        }

        /// <summary>Whether a viewport's view is where it was, within a hundred-thousandth of its height.</summary>
        private static bool SameView(GeoPoint2 center, double height, GeoPoint2 otherCenter, double otherHeight)
        {
            double tolerance = Tolerance.Default.EqualVector * height;
            return Math.Abs(center.X - otherCenter.X) <= tolerance
                && Math.Abs(center.Y - otherCenter.Y) <= tolerance
                && Math.Abs(height - otherHeight) <= tolerance;
        }

        /// <summary>Why a view cannot be given to a viewport; null where it can.</summary>
        internal string ViewRefused(string handle, GeoPoint2 viewCenter, double viewHeight)
        {
            if (!(FindEntity(handle) is DxfViewport viewport))
            {
                return CadTexts.Format("error.document.the-drawing-has-no-viewport", handle);
            }

            if (!viewCenter.IsValid || !(viewHeight > 0.0) || double.IsInfinity(viewHeight))
            {
                return CadTexts.Get("error.document.a-view-needs-a-centre-of");
            }

            return IsViewLocked(viewport) ? CadTexts.Get("error.document.the-viewports-display-is-locked") : null;
        }

        /// <summary>
        /// The record of a viewport given a view: its centre and height before and after. The step puts them back by these
        /// values, as a setting's does (<see cref="ApplySetting"/>), so that no copy of the drawing is kept for a zoom or a pan
        /// through a viewport and U of one reads none.
        /// </summary>
        internal IReadOnlyList<CadEditRecord> ViewRecord(string handle, GeoPoint2 viewCenter, double viewHeight)
        {
            var viewport = (DxfViewport)FindEntity(handle);
            GeoPoint2 wasCenter = viewport.ViewCenter;
            double wasHeight = viewport.ViewHeight;
            return new[]
            {
                new CadEditRecord(
                    CadEditRecordKind.PropertyChanged,
                    handle,
                    "View", // not translated: what an edit record names, which plugins read
                    CadCommands.Values(wasCenter.X, wasCenter.Y, wasHeight),
                    CadCommands.Values(viewCenter.X, viewCenter.Y, viewHeight)
                )
                {
                    Replay = (document, forward) =>
                    {
                        if (document.FindEntity(handle) is DxfViewport shown)
                        {
                            shown.ViewCenter = forward ? viewCenter : wasCenter;
                            shown.ViewHeight = forward ? viewHeight : wasHeight;
                        }
                    },
                },
            };
        }

        /// <summary>The writer of a viewport's view, found through the scope.</summary>
        internal static Action<CadEditScope> ViewWriter(string handle, GeoPoint2 viewCenter, double viewHeight) =>
            s =>
            {
                if (s.IsHandled(handle))
                {
                    return;
                }

                var viewport = (DxfViewport)s.Document.FindEntity(handle);
                viewport.ViewCenter = viewCenter;
                viewport.ViewHeight = viewHeight;
            };

        /// <summary>The viewport of a handle a layout can be worked in through; null for none.</summary>
        private DxfViewport WorkedThrough(CadSpace space, string handle)
        {
            if (space == null || space.IsModel || string.IsNullOrEmpty(handle))
            {
                return null;
            }

            return
                FindEntity(handle) is DxfViewport viewport
                && ReferenceEquals(FindSpace(handle), space)
                && CadViewports.CanWorkThrough(viewport)
                && IsOnShownLayer(viewport)
                ? viewport
                : null;
        }

        /// <summary>
        /// Whether a viewport's own layer is on and thawed: a viewport on a layer switched off or frozen is not drawn, and AutoCAD
        /// works through none it does not show. A layer set not to plot changes nothing.
        /// </summary>
        private bool IsOnShownLayer(DxfViewport viewport)
        {
            string name = viewport.Layer;

            if (string.IsNullOrEmpty(name) || !Database.LayerTable.Has(name))
            {
                return true;
            }

            DxfLayerTableRecord layer = Database.LayerTable[name];
            return !layer.IsOff && !layer.IsFrozen;
        }
    }

    /// <summary>
    /// The arithmetic of model space seen through a viewport of a layout: the view of the canvas in model units, the view a
    /// viewport takes from it back, a box of model space fitted to the frame, and the scales a viewport is set to.
    /// </summary>
    public static class CadViewports
    {
        private static readonly string[] Scales = BuildScales();

        /// <summary>The line the command line gives where a viewport cannot be worked through because its view is not a plan from above.</summary>
        internal static readonly string ThreeDViewRefusal = CadTexts.Get(
            "error.document.cannot-work-in-model-space-through"
        );

        /// <summary>
        /// Gets the standard scales a viewport is set to, as the status bar and the Properties' Standard scale offer them: 1:1,
        /// 1:2, 1:4, 1:5, 1:8, 1:10, 1:16, 1:20, 1:30, 1:40, 1:50, 1:100, 2:1, 4:1, 8:1, 10:1 and 100:1.
        /// </summary>
        public static IReadOnlyList<string> StandardScales => Scales;

        /// <summary>
        /// Gets whether a viewport's model space can be worked in through it: on and not the sheet's own, with a frame and a
        /// view of some size, its view a plan seen from above (the canvas shows model space through it at one scale). A plan
        /// twisted (group 51) is one: the canvas shows it turned, the cursor, the crosshair and the UCS icon with it.
        /// </summary>
        /// <param name="viewport">The viewport.</param>
        /// <returns>Whether it can.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the viewport is null.</exception>
        public static bool CanWorkThrough(DxfViewport viewport)
        {
            if (viewport == null)
            {
                throw new ArgumentNullException(nameof(viewport));
            }

            if (
                viewport.IsErased
                || viewport.Number <= 1
                || !Guard.IsFinite(viewport.Width)
                || !(viewport.Width > 0.0)
                || !Guard.IsFinite(viewport.Height)
                || !(viewport.Height > 0.0)
                || !Guard.IsFinite(viewport.ViewHeight)
                || !(viewport.ViewHeight > 0.0)
            )
            {
                return false;
            }

            return HasPlanView(viewport);
        }

        /// <summary>
        /// Gets whether a viewport looks straight down on model space, its view direction (group 16) the world's Z: the only view
        /// the canvas can work through, and the one the display draws as a plan, without a projection. A viewport set up in
        /// AutoCAD with a south-east isometric view, direction (1, -1, 1), has none; nor has one that looks from below.
        /// </summary>
        /// <param name="viewport">The viewport.</param>
        /// <returns>Whether its view is a plan seen from above.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the viewport is null.</exception>
        public static bool HasPlanView(DxfViewport viewport)
        {
            if (viewport == null)
            {
                throw new ArgumentNullException(nameof(viewport));
            }

            GeoVector3 direction = viewport.ViewDirection;
            return Guard.IsFinite(direction.X)
                && Guard.IsFinite(direction.Y)
                && Guard.IsFinite(direction.Z)
                && direction.Z > 0.0
                && Math.Abs(direction.X / direction.Z) <= 1E-12
                && Math.Abs(direction.Y / direction.Z) <= 1E-12;
        }

        /// <summary>
        /// The axes of a viewport's display coordinate system before its twist, as AutoCAD's arbitrary axis algorithm gives them
        /// for the view direction: Z along the direction, X across it and level with the world's XY plane (the world's Y where
        /// the direction is within 1/64 of the Z axis), Y up the screen. For direction (1, -1, 1) the X axis runs to the north-east,
        /// (0.7071, 0.7071, 0), and the Y axis is (-0.4082, 0.4082, 0.8165). False where the direction has no length.
        /// </summary>
        private static bool TryAxes(DxfViewport viewport, out GeoVector3 x, out GeoVector3 y, out GeoVector3 z)
        {
            GeoVector3 direction = viewport.ViewDirection;
            double length = Math.Sqrt(
                direction.X * direction.X + direction.Y * direction.Y + direction.Z * direction.Z
            );

            if (!(length > 0.0) || double.IsInfinity(length))
            {
                x = y = z = default;
                return false;
            }

            double nx = direction.X / length;
            double ny = direction.Y / length;
            double nz = direction.Z / length;

            // The world's Y crossed with the direction where it is within 1/64 of the Z axis, else the world's Z.
            bool upright = Math.Abs(nx) < 1.0 / 64.0 && Math.Abs(ny) < 1.0 / 64.0;
            double ax = upright ? nz : -ny;
            double ay = upright ? 0.0 : nx;
            double az = upright ? -nx : 0.0;
            double span = Math.Sqrt(ax * ax + ay * ay + az * az);
            ax /= span;
            ay /= span;
            az /= span;
            z = new GeoVector3(nx, ny, nz);
            x = new GeoVector3(ax, ay, az);

            // Y = N x X.
            y = new GeoVector3(ny * az - nz * ay, nz * ax - nx * az, nx * ay - ny * ax);
            return true;
        }

        /// <summary>
        /// The transformation that takes a point of model space into the display coordinates of a viewport whose view is not a
        /// plan, before the twist: the point taken from the view's target, then along the display axes of
        /// <see cref="TryAxes"/>. The display draws model space through it and drops the depth, which is a parallel projection
        /// along the view direction, as AutoCAD draws a viewport whose perspective is off.
        /// </summary>
        /// <param name="viewport">The viewport.</param>
        /// <returns>The transformation; null for a viewport whose view is a plan (<see cref="HasPlanView"/>) or whose direction
        /// has no length, which the display draws as it is.</returns>
        internal static GeoTransform3 ProjectionOf(DxfViewport viewport)
        {
            if (HasPlanView(viewport) || !TryAxes(viewport, out GeoVector3 x, out GeoVector3 y, out GeoVector3 z))
            {
                return null;
            }

            GeoPoint3 target = viewport.ViewTarget;
            double tx = x.X * target.X + x.Y * target.Y + x.Z * target.Z;
            double ty = y.X * target.X + y.Y * target.Y + y.Z * target.Z;
            double tz = z.X * target.X + z.Y * target.Y + z.Z * target.Z;
            return new GeoTransform3(
                new[,]
                {
                    { x.X, x.Y, x.Z, -tx },
                    { y.X, y.Y, y.Z, -ty },
                    { z.X, z.Y, z.Z, -tz },
                    { 0.0, 0.0, 0.0, 1.0 },
                }
            );
        }

        /// <summary>
        /// The view of the canvas in model units through a viewport: the paper view scaled by the viewport's scale, about the
        /// point of model space under the middle of the canvas. A viewport at 1:20 seen at 2 pixels to the paper unit is seen at
        /// a tenth of a pixel to the model unit.
        /// </summary>
        /// <param name="paper">The view of the layout.</param>
        /// <param name="viewport">The viewport.</param>
        /// <returns>A new view, which zooms and pans as the paper's would.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the view or the viewport is null.</exception>
        public static CadView ModelView(CadView paper, DxfViewport viewport)
        {
            if (paper == null)
            {
                throw new ArgumentNullException(nameof(paper));
            }

            if (viewport == null)
            {
                throw new ArgumentNullException(nameof(viewport));
            }

            double scale = viewport.Height / viewport.ViewHeight;
            GeoPoint2 middle = ToModel(viewport, new GeoPoint2(paper.CenterX, paper.CenterY));
            var model = new CadView(paper.Width, paper.Height);
            model.Set(middle.X, middle.Y, paper.PixelsPerUnit * scale, viewport.TwistAngle);
            return model;
        }

        /// <summary>
        /// The view a viewport takes from a view of the canvas in model units, the paper's staying as it is: the scale the two
        /// zooms give and the model point at the middle of the frame. The way back from <see cref="ModelView"/>, so a model
        /// view zoomed about the cursor gives the viewport's view zoomed there.
        /// </summary>
        /// <param name="paper">The view of the layout.</param>
        /// <param name="model">The view of the canvas in model units.</param>
        /// <param name="viewport">The viewport.</param>
        /// <param name="viewCenter">The centre of the view as the viewport keeps it (<see cref="DxfViewport.ViewCenter"/>): the
        /// point of model space at the middle of the frame, about the view's target and turned by its twist.</param>
        /// <param name="viewHeight">The height of model space the frame shows.</param>
        /// <exception cref="ArgumentNullException">Thrown when a view or the viewport is null.</exception>
        public static void ViewOf(
            CadView paper,
            CadView model,
            DxfViewport viewport,
            out GeoPoint2 viewCenter,
            out double viewHeight
        )
        {
            if (paper == null)
            {
                throw new ArgumentNullException(nameof(paper));
            }

            if (model == null)
            {
                throw new ArgumentNullException(nameof(model));
            }

            if (viewport == null)
            {
                throw new ArgumentNullException(nameof(viewport));
            }

            double scale = model.PixelsPerUnit / paper.PixelsPerUnit;
            GeoPoint3 frame = viewport.CenterPoint;
            viewHeight = viewport.Height / scale;
            GeoPoint2 middle = ToView(viewport, new GeoPoint2(model.CenterX, model.CenterY));
            viewCenter = new GeoPoint2(
                middle.X - (paper.CenterX - frame.X) / scale,
                middle.Y - (paper.CenterY - frame.Y) / scale
            );
        }

        /// <summary>
        /// A point of model space in the coordinates of a viewport's view, as AutoCAD's display coordinates (TRANS 0 to 2): about
        /// the view's target and turned by its twist. Through a viewport twisted 30 degrees about the origin, (100, 0) is
        /// (86.603, 50).
        /// </summary>
        /// <param name="viewport">The viewport.</param>
        /// <param name="model">The point of model space.</param>
        /// <returns>The point in the view's coordinates, where <see cref="DxfViewport.ViewCenter"/> is given.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the viewport is null.</exception>
        public static GeoPoint2 ToView(DxfViewport viewport, GeoPoint2 model)
        {
            if (viewport == null)
            {
                throw new ArgumentNullException(nameof(viewport));
            }

            GeoPoint3 target = viewport.ViewTarget;
            double x = model.X - target.X;
            double y = model.Y - target.Y;
            double twist = viewport.TwistAngle;

            if (twist == 0.0)
            {
                return new GeoPoint2(x, y);
            }

            double cos = Math.Cos(twist);
            double sin = Math.Sin(twist);
            return new GeoPoint2(cos * x - sin * y, sin * x + cos * y);
        }

        /// <summary>
        /// A point of model space, height and all, in the coordinates of a viewport's view, as AutoCAD's display coordinates
        /// (TRANS 0 to 2): the point taken from the view's target, along the view's axes, then turned by its twist. Through a
        /// viewport looking from (1, -1, 1), the point (100, 0, 0) is (70.711, -40.825), (0, 0, 100) is (0, 81.650), and the
        /// depth, which is its third coordinate, is dropped. Through a plan it is the point of <see cref="ToView(DxfViewport, GeoPoint2)"/>
        /// whatever its height.
        /// </summary>
        /// <param name="viewport">The viewport.</param>
        /// <param name="model">The point of model space.</param>
        /// <returns>The point in the view's coordinates, where <see cref="DxfViewport.ViewCenter"/> is given.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the viewport is null.</exception>
        public static GeoPoint2 ToView(DxfViewport viewport, GeoPoint3 model)
        {
            GeoTransform3 projection = ProjectionOf(viewport ?? throw new ArgumentNullException(nameof(viewport)));

            if (projection == null)
            {
                return ToView(viewport, new GeoPoint2(model.X, model.Y));
            }

            GeoPoint3 seen = projection.Transform(model);
            double twist = viewport.TwistAngle;

            if (twist == 0.0)
            {
                return new GeoPoint2(seen.X, seen.Y);
            }

            double cos = Math.Cos(twist);
            double sin = Math.Sin(twist);
            return new GeoPoint2(cos * seen.X - sin * seen.Y, sin * seen.X + cos * seen.Y);
        }

        /// <summary>The point of model space a point in the coordinates of a viewport's view stands for: the way back from <see cref="ToView(DxfViewport, GeoPoint2)"/>.</summary>
        /// <param name="viewport">The viewport.</param>
        /// <param name="view">The point in the view's coordinates.</param>
        /// <returns>The point of model space.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the viewport is null.</exception>
        public static GeoPoint2 FromView(DxfViewport viewport, GeoPoint2 view)
        {
            if (viewport == null)
            {
                throw new ArgumentNullException(nameof(viewport));
            }

            GeoPoint3 target = viewport.ViewTarget;
            double twist = viewport.TwistAngle;
            double x = view.X;
            double y = view.Y;

            if (twist != 0.0)
            {
                double cos = Math.Cos(twist);
                double sin = Math.Sin(twist);
                x = cos * view.X + sin * view.Y;
                y = -sin * view.X + cos * view.Y;
            }

            return new GeoPoint2(target.X + x, target.Y + y);
        }

        /// <summary>The point of model space a point of the paper shows through a viewport.</summary>
        /// <param name="viewport">The viewport.</param>
        /// <param name="paper">The point of the paper.</param>
        /// <returns>The point of model space.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the viewport is null.</exception>
        public static GeoPoint2 ToModel(DxfViewport viewport, GeoPoint2 paper)
        {
            if (viewport == null)
            {
                throw new ArgumentNullException(nameof(viewport));
            }

            double scale = viewport.Height / viewport.ViewHeight;
            GeoPoint3 frame = viewport.CenterPoint;
            GeoPoint2 view = viewport.ViewCenter;
            return FromView(
                viewport,
                new GeoPoint2(view.X + (paper.X - frame.X) / scale, view.Y + (paper.Y - frame.Y) / scale)
            );
        }

        /// <summary>The point of the paper a point of model space is shown at through a viewport.</summary>
        /// <param name="viewport">The viewport.</param>
        /// <param name="model">The point of model space.</param>
        /// <returns>The point of the paper.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the viewport is null.</exception>
        public static GeoPoint2 ToPaper(DxfViewport viewport, GeoPoint2 model)
        {
            if (viewport == null)
            {
                throw new ArgumentNullException(nameof(viewport));
            }

            double scale = viewport.Height / viewport.ViewHeight;
            GeoPoint3 frame = viewport.CenterPoint;
            GeoPoint2 view = viewport.ViewCenter;
            GeoPoint2 at = ToView(viewport, model);
            return new GeoPoint2(frame.X + (at.X - view.X) * scale, frame.Y + (at.Y - view.Y) * scale);
        }

        /// <summary>The box of model space a viewport's frame shows: through a twisted view, the box about the frame turned.</summary>
        /// <param name="viewport">The viewport.</param>
        /// <returns>The box.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the viewport is null.</exception>
        public static DisplayBox ViewBox(DxfViewport viewport)
        {
            if (viewport == null)
            {
                throw new ArgumentNullException(nameof(viewport));
            }

            double height = viewport.ViewHeight;
            double width = height * viewport.Width / viewport.Height;
            GeoPoint2 view = viewport.ViewCenter;
            double twist = viewport.TwistAngle;

            if (twist != 0.0)
            {
                CadView.RotatedBounds(width, height, twist, out width, out height);
            }

            view = FromView(viewport, view);
            return new DisplayBox(
                view.X - width / 2.0,
                view.Y - height / 2.0,
                view.X + width / 2.0,
                view.Y + height / 2.0
            );
        }

        /// <summary>
        /// The view that shows a box of model space wholly in a viewport's frame, as ZOOM Window or Extents in a viewport: about
        /// the box's middle, as high as the box or as its width needs in the frame's proportion; through a twisted view, the box
        /// as the view turns it.
        /// </summary>
        /// <param name="viewport">The viewport.</param>
        /// <param name="box">The box of model space; not empty.</param>
        /// <param name="viewCenter">The centre of the view as the viewport keeps it (<see cref="DxfViewport.ViewCenter"/>).</param>
        /// <param name="viewHeight">The height of model space the frame shows.</param>
        /// <exception cref="ArgumentNullException">Thrown when the viewport is null.</exception>
        public static void Fit(DxfViewport viewport, DisplayBox box, out GeoPoint2 viewCenter, out double viewHeight)
        {
            if (viewport == null)
            {
                throw new ArgumentNullException(nameof(viewport));
            }

            if (!box.IsFinite)
            {
                viewCenter = viewport.ViewCenter;
                viewHeight =
                    Guard.IsFinite(viewport.ViewHeight) && viewport.ViewHeight > 0.0 ? viewport.ViewHeight : 1.0;
                return;
            }

            double width = box.Width;
            double height = box.Height;
            double twist = viewport.TwistAngle;

            if (twist != 0.0)
            {
                CadView.RotatedBounds(width, height, twist, out width, out height);
            }

            GeoPoint2 nextCenter = ToView(viewport, new GeoPoint2(box.MidX, box.MidY));
            double ratio =
                Guard.IsFinite(viewport.Width)
                && viewport.Width > 0.0
                && Guard.IsFinite(viewport.Height)
                && viewport.Height > 0.0
                    ? viewport.Height / viewport.Width
                    : 1.0;
            double nextHeight = Math.Max(Math.Max(height, width * ratio), 1E-9);

            if (!Guard.IsFinite(nextCenter.X) || !Guard.IsFinite(nextCenter.Y) || !Guard.IsFinite(nextHeight))
            {
                viewCenter = viewport.ViewCenter;
                viewHeight =
                    Guard.IsFinite(viewport.ViewHeight) && viewport.ViewHeight > 0.0 ? viewport.ViewHeight : 1.0;
                return;
            }

            viewCenter = nextCenter;
            viewHeight = nextHeight;
        }

        /// <summary>
        /// The name of a viewport's scale, the paper's units to the model's: a standard one as the list writes it, 1:50; another
        /// to the third place, 1:37.5 or 3.125:1.
        /// </summary>
        /// <param name="scale">The paper length of one model unit, as <see cref="DxfViewport.CustomScale"/> gives it; above nought.</param>
        /// <returns>The name; empty for a scale not above nought.</returns>
        public static string ScaleName(double scale)
        {
            if (!(scale > 0.0) || double.IsInfinity(scale))
            {
                return string.Empty;
            }

            if (scale < 1.0)
            {
                double inverse = 1.0 / scale;
                return Guard.IsFinite(inverse)
                    ? "1:" + inverse.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                    : string.Empty;
            }

            return scale.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ":1";
        }

        /// <summary>The paper length of one model unit a scale's name gives, 0.02 for 1:50; false for a name that is none.</summary>
        /// <param name="name">The name, as 1:50, 2:1 or 1:37.5.</param>
        /// <param name="scale">The scale.</param>
        /// <returns>Whether the name was read.</returns>
        public static bool TryReadScale(string name, out double scale)
        {
            scale = 0.0;
            string[] parts = (name ?? string.Empty).Trim().Split(':');
            var culture = System.Globalization.CultureInfo.InvariantCulture;

            if (
                parts.Length != 2
                || !double.TryParse(parts[0].Trim(), System.Globalization.NumberStyles.Float, culture, out double paper)
                || !double.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float, culture, out double model)
                || !(paper > 0.0)
                || !(model > 0.0)
                || double.IsInfinity(paper)
                || double.IsInfinity(model)
            )
            {
                return false;
            }

            double ratio = paper / model;

            if (!(ratio > 0.0) || double.IsInfinity(ratio))
            {
                return false;
            }

            scale = ratio;
            return true;
        }

        private static string[] BuildScales()
        {
            var names = new List<string>();

            foreach (DxfStandardScaleType type in (DxfStandardScaleType[])Enum.GetValues(typeof(DxfStandardScaleType)))
            {
                string name = CadProperties.ScaleText(type);

                if (name.IndexOf(':') > 0)
                {
                    names.Add(name);
                }
            }

            return names.ToArray();
        }
    }
}
