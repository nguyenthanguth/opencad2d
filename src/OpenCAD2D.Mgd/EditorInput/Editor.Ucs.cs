using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.EditorInput
{
    // The user coordinate system, the viewports and what else a tool reads of the drawing area.
    public sealed partial class Editor
    {
        private int _commandVersion;

        /// <summary>
        /// Gets or sets the current UCS as a matrix whose columns are its axes in the world and its origin. Setting takes
        /// the origin and the X and Y axes, made of unit length and square to one another; where they make no system the
        /// World UCS is set. U does not take it back. The system has to be parallel to the XY plane of the world.
        /// </summary>
        /// <exception cref="Runtime.Exception">Thrown with eInvalidInput for a system tilted out of the plane.</exception>
        public Matrix3d CurrentUserCoordinateSystem
        {
            get
            {
                CadUcs ucs = Session.Ucs;
                return new Matrix3d(
                    new[]
                    {
                        ucs.XAxis.X + 0.0,
                        ucs.YAxis.X + 0.0,
                        ucs.ZAxis.X + 0.0,
                        ucs.Origin.X + 0.0,
                        ucs.XAxis.Y + 0.0,
                        ucs.YAxis.Y + 0.0,
                        ucs.ZAxis.Y + 0.0,
                        ucs.Origin.Y + 0.0,
                        ucs.XAxis.Z + 0.0,
                        ucs.YAxis.Z + 0.0,
                        ucs.ZAxis.Z + 0.0,
                        ucs.Origin.Z + 0.0,
                        0.0,
                        0.0,
                        0.0,
                        1.0,
                    }
                );
            }
            set
            {
                CadUcs ucs;

                try
                {
                    ucs = new CadUcs(
                        new GeoPoint3(value[0, 3], value[1, 3], value[2, 3]),
                        new GeoVector3(value[0, 0], value[1, 0], value[2, 0]),
                        new GeoVector3(value[0, 1], value[1, 1], value[2, 1])
                    );
                }
                catch (ArgumentException)
                {
                    ucs = CadUcs.World;
                }

                if (!ucs.IsPlanar)
                {
                    throw new Runtime.Exception(
                        ErrorStatus.InvalidInput,
                        "A UCS that is not parallel to the view cannot be worked in: the drawing is shown from above."
                    );
                }

                Document.OnOwner(() => Session.Document.Ucs.SetUnrecorded(ucs));
            }
        }

        /// <summary>Gets the id of the active viewport: of a tile in model space, of a viewport on a layout.</summary>
        public ObjectId ActiveViewportId =>
            Document.OnOwner(() =>
            {
                CadDocument drawing = Session.Document;
                return drawing.CurrentSpace.IsModel
                    ? Document.Database.IdOfHandle(drawing.TiledViewports.ActiveRecordHandle())
                    : ViewportOfLayout();
            });

        /// <summary>Gets the id of the viewport entity worked in; null in model space.</summary>
        public ObjectId CurrentViewportObjectId =>
            Document.OnOwner(() => Session.Document.CurrentSpace.IsModel ? ObjectId.Null : ViewportOfLayout());

        /// <summary>Gets the id of the viewport of a number, as CVPORT counts them; null for none.</summary>
        /// <param name="viewportNumber">The number.</param>
        /// <returns>The id.</returns>
        public ObjectId ViewportIdFromNumber(int viewportNumber)
        {
            if (viewportNumber == CurrentViewportNumber())
            {
                return ActiveViewportId;
            }

            return Document.OnOwner(() =>
            {
                CadSpace space = Session.Document.CurrentSpace;
                DxfViewport found = space.IsModel
                    ? null
                    : space.Block.OfType<DxfViewport>().FirstOrDefault(v => !v.IsErased && v.Number == viewportNumber);
                return found == null ? ObjectId.Null : Document.Database.IdOfHandle(found.Handle);
            });
        }

        /// <summary>Gets the number of the viewport at a point of the screen: that of the active one (CVPORT).</summary>
        /// <param name="point">The point, in pixels of the drawing area.</param>
        /// <returns>The number.</returns>
        public int GetViewportNumber(System.Windows.Point point) => CurrentViewportNumber();

        /// <summary>Works in model space through a viewport of the layout, as MSPACE.</summary>
        /// <exception cref="Runtime.Exception">Thrown with eInvalidInput in model space and on a layout with no viewport.</exception>
        public void SwitchToModelSpace() =>
            Document.OnOwner(() =>
            {
                CadDocument drawing = Session.Document;

                if (drawing.CurrentSpace.IsModel)
                {
                    throw new Runtime.Exception(ErrorStatus.InvalidInput);
                }

                if (drawing.ActiveViewport != null || drawing.EnterViewport(drawing.CurrentSpace.LastThrough))
                {
                    return;
                }

                DxfViewport first = drawing.EnterableViewports.FirstOrDefault();

                if (first == null || !drawing.EnterViewport(first.Handle))
                {
                    throw new Runtime.Exception(ErrorStatus.InvalidInput);
                }
            });

        /// <summary>Works on the paper of the layout again, as PSPACE.</summary>
        /// <exception cref="Runtime.Exception">Thrown with eInvalidInput in model space.</exception>
        public void SwitchToPaperSpace() =>
            Document.OnOwner(() =>
            {
                if (Session.Document.CurrentSpace.IsModel)
                {
                    throw new Runtime.Exception(ErrorStatus.InvalidInput);
                }

                Session.Document.LeaveViewport();
            });

        /// <summary>Draws the drawing again from its objects, as REGEN.</summary>
        public void Regen()
        {
            // Code that draws would be asked to draw again by it, for ever.
            if (Hosting.OverruleDraw.Drawing)
            {
                throw new Runtime.Exception(ErrorStatus.WasNotifying, "No REGEN while the drawing is drawn.");
            }

            Document.OnOwner(() => CadZoom.Regen(Session, stoppable: false));
        }

        /// <summary>Draws what was changed before the code goes on: the window's waiting drawing is done now.</summary>
        public void UpdateScreen() =>
            Document.OnOwner(() =>
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                    () => { },
                    System.Windows.Threading.DispatcherPriority.Render
                )
            );

        /// <summary>Gets whether no command runs.</summary>
        public bool IsQuiescent => !Session.IsRunning;

        /// <summary>Gets whether no command runs that a transparent command could not run inside.</summary>
        public bool IsQuiescentForTransparentCommand => !Session.IsRunning;

        /// <summary>Gets whether a <see cref="Drag(Jig)"/> is under way.</summary>
        public bool IsDragging => _dragging > 0;

        /// <summary>
        /// Gets the version of the command lines a command reads: 1, whatever <see cref="InitCommandVersion"/> was told
        /// (AutoCAD 2021).
        /// </summary>
        /// <returns>1.</returns>
        public int GetCommandVersion() => 1;

        /// <summary>Keeps a version of the command lines, which changes none here.</summary>
        /// <param name="nVersion">The version.</param>
        /// <returns>The version kept before, 0 at first.</returns>
        public int InitCommandVersion(int nVersion)
        {
            int before = _commandVersion;
            _commandVersion = nVersion;
            return before;
        }

        /// <summary>Gets where a point of the drawing is on the screen.</summary>
        /// <param name="pt">The point, in the world.</param>
        /// <param name="viewportNumber">The viewport; the current one is taken.</param>
        /// <returns>The point, in pixels of the drawing area.</returns>
        /// <exception cref="Runtime.Exception">Thrown with eNotApplicable where there is no window.</exception>
        public System.Windows.Point PointToScreen(Point3d pt, int viewportNumber)
        {
            Area().DrawingToPixel(pt.X, pt.Y, out double x, out double y);
            return new System.Windows.Point(Math.Round(x), Math.Round(y));
        }

        /// <summary>Gets the point of the drawing under a point of the screen.</summary>
        /// <param name="pt">The point, in pixels of the drawing area.</param>
        /// <returns>The point, in the world.</returns>
        /// <exception cref="Runtime.Exception">Thrown with eNotApplicable where there is no window.</exception>
        public Point3d PointToWorld(System.Windows.Point pt) => PointToWorld(pt, CurrentViewportNumber());

        /// <summary>Gets the point of the drawing under a point of the screen.</summary>
        /// <param name="pt">The point, in pixels of the drawing area.</param>
        /// <param name="viewportNumber">The viewport; the current one is taken.</param>
        /// <returns>The point, in the world.</returns>
        /// <exception cref="Runtime.Exception">Thrown with eNotApplicable where there is no window.</exception>
        public Point3d PointToWorld(System.Windows.Point pt, int viewportNumber)
        {
            Area().ScreenToDrawing(pt.X, pt.Y, out double x, out double y);
            return new Point3d(x, y, 0.0);
        }

        /// <summary>
        /// Gets the object snap point of the object at a point, as AutoCAD's <c>(osnap)</c>: "end", "mid,cen"; "non" gives
        /// the point itself.
        /// </summary>
        /// <param name="snapMode">The modes, split by commas.</param>
        /// <param name="input">The point, in the current UCS.</param>
        /// <returns>The snap point, in the current UCS.</returns>
        /// <exception cref="Runtime.Exception">
        /// Thrown with eInvalidInput for a mode that is none and where nothing is found.
        /// </exception>
        public Point3d Snap(string snapMode, Point3d input)
        {
            if (!CadCommandSession.TryParseSnapModeList(snapMode ?? string.Empty, out CadSnapModes modes))
            {
                throw new Runtime.Exception(ErrorStatus.InvalidInput);
            }

            if (modes == CadSnapModes.None)
            {
                return input;
            }

            return Document.OnOwner(() =>
            {
                CadUcs ucs = Session.Ucs;
                GeoPoint2 at = ucs.ToWorld(new GeoPoint2(input.X, input.Y));
                GeoPoint3? found = CadCalcSnap.SnapAt3(Session, modes, at, Session.LastPoint);

                if (!found.HasValue)
                {
                    throw new Runtime.Exception(ErrorStatus.InvalidInput);
                }

                GeoPoint3 point = ucs.ToUcs(found.Value);
                return new Point3d(point.X, point.Y, point.Z);
            });
        }

        /// <summary>
        /// Gets the boundary round a point as BOUNDARY finds it: polylines on the current layer that are in no drawing, with
        /// <paramref name="detectIslands"/> the islands inside first, clockwise, and the outline last. A square with a circle
        /// in it, asked between them, gives the circle and the square.
        /// </summary>
        /// <param name="seedPoint">A point inside the area, in the current UCS.</param>
        /// <param name="detectIslands">Whether the islands inside are bounded too.</param>
        /// <returns>
        /// The polylines; none, with BOUNDARY's words on the command line, where the point is in no area or on an object, and
        /// where an ellipse or a spline bounds the area.
        /// </returns>
        public DBObjectCollection TraceBoundary(Point3d seedPoint, bool detectIslands)
        {
            var found = new DBObjectCollection();

            foreach (
                DxfPolyline polyline in Document.OnOwner(() =>
                    CadCommands.TracedBoundary(Session, WorldOf(seedPoint), detectIslands)
                )
            )
            {
                found.Add(DBObject.Detached(polyline));
            }

            return found;
        }

        /// <summary>Lets the drawing area be used while a window of the tool is up, which is hidden meanwhile.</summary>
        /// <param name="hwnd">The window's handle; zero for none.</param>
        /// <returns>What shows the window again when it is ended or disposed of.</returns>
        public EditorUserInteraction StartUserInteraction(IntPtr hwnd) => new EditorUserInteraction(hwnd);

        /// <summary>Lets the drawing area be used while a window of the tool is up, which is hidden meanwhile.</summary>
        /// <param name="window">The window.</param>
        /// <returns>What shows the window again when it is ended or disposed of.</returns>
        /// <exception cref="ArgumentException">Thrown for no window, and one not yet shown.</exception>
        public EditorUserInteraction StartUserInteraction(System.Windows.Window window)
        {
            IntPtr handle =
                window == null ? IntPtr.Zero : new System.Windows.Interop.WindowInteropHelper(window).Handle;

            if (handle == IntPtr.Zero)
            {
                throw new ArgumentException("Invalid window");
            }

            return new EditorUserInteraction(handle);
        }

        private CadView Area() =>
            Session.WorkView
            ?? throw new Runtime.Exception(ErrorStatus.NotApplicable, "There is no window to take the point of.");

        private int CurrentViewportNumber()
        {
            CadDocument drawing = Session.Document;

            if (drawing.CurrentSpace.IsModel)
            {
                return drawing.TiledViewports.Current.Id;
            }

            return drawing.ActiveViewport?.Number ?? 1;
        }

        private ObjectId ViewportOfLayout()
        {
            CadDocument drawing = Session.Document;
            DxfViewport viewport = drawing.ActiveViewport
                ?? drawing.CurrentSpace.Block.OfType<DxfViewport>().FirstOrDefault(v => !v.IsErased && v.Number == 1);
            return viewport == null ? ObjectId.Null : Document.Database.IdOfHandle(viewport.Handle);
        }
    }
}
