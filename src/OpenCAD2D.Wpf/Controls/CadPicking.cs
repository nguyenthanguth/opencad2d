using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Wpf
{
    /// <summary>What a lasso is made by Space, in the order it cycles.</summary>
    internal enum CadLassoKind
    {
        Window,
        Crossing,
        Fence,
    }

    /// <summary>
    /// What a click and a box do, as AutoCAD does with PICKADD on. With no command running: a click on an entity adds it,
    /// Shift+click adds or removes it, a click on nothing clears the selection; a box adds what it takes, and with Shift held
    /// removes it. With a command running: a click answers a point prompt with the snapped point, and a click, a box or a lasso
    /// answers "Select objects:", with Shift held taking out what it picks, as AutoCAD's. The canvas and the view model both go
    /// through here, so a test of the one holds for the other.
    /// </summary>
    internal static class CadPicking
    {
        /// <summary>
        /// Gets the objects SELECTIONCYCLING 2 lists for a click: those within the aperture, the nearest first and of those as
        /// near the one drawn on top first (<see cref="PickIndex.Pick"/>), a clipped viewport and its boundary counting as one
        /// (<see cref="CadViewportClips.WithoutPartners"/>), where more than one lies there and the click would
        /// pick (no command, or "Select objects:" and the like); else none.
        /// </summary>
        public static IReadOnlyList<string> Overlapping(
            CadDocument document,
            CadSpace space,
            CadCommandSession session,
            GeoPoint2 at,
            double aperture
        )
        {
            if (document.SelectionCycling != 2 || (session != null && session.IsRunning && !WantsObjects(session)))
            {
                return Array.Empty<string>();
            }

            IReadOnlyList<string> found = CadViewportClips.WithoutPartners(
                document,
                document.GetPickIndex(space).Pick(at.X, at.Y, aperture)
            );
            return found.Count > 1 ? found : (IReadOnlyList<string>)Array.Empty<string>();
        }

        /// <summary>The words of a row of the Selection list: the type of the object and its layer, "Line · WALLS".</summary>
        public static string CycleLabel(CadDocument document, string handle)
        {
            DxfEntity entity = document.FindEntity(handle);
            return entity == null
                ? handle
                : CadProperties.Describe(document, null, new[] { handle }).Label.Replace(" (1)", string.Empty)
                    + " · "
                    + (entity.Layer ?? "0");
        }

        /// <summary>An object chosen from the Selection list, taken as a click on it alone takes it: fed to "Select objects:", or selected with its group.</summary>
        /// <returns>Whether the selection or the command changed.</returns>
        public static bool Choose(CadDocument document, CadCommandSession session, string handle, bool shift)
        {
            if (session != null && session.IsRunning)
            {
                return WantsObjects(session) && session.FeedSelection(new[] { handle }, shift);
            }

            IReadOnlyList<string> group = document.WithGroups(new[] { handle });

            if (shift && document.Selection.Contains(handle))
            {
                document.Selection.Remove(group);
            }
            else
            {
                if (document.PickAdd == 0 && !shift)
                {
                    document.Selection.Clear();
                }

                document.Selection.Add(group);
            }

            return true;
        }

        /// <summary>Gets whether the prompt waiting takes a point: a point, a distance or an angle.</summary>
        public static bool WantsPoint(CadCommandSession session)
        {
            CadPrompt prompt = session?.Prompt;
            return prompt != null
                && (
                    prompt.Kind == CadPromptKind.Point
                    || prompt.Kind == CadPromptKind.Distance
                    || prompt.Kind == CadPromptKind.Angle
                );
        }

        /// <summary>Gets whether the prompt waiting takes objects: "Select objects:" or a prompt for one object.</summary>
        public static bool WantsObjects(CadCommandSession session)
        {
            CadPrompt prompt = session?.Prompt;
            return prompt != null && (prompt.Kind == CadPromptKind.Selection || prompt.Kind == CadPromptKind.Entity);
        }

        /// <summary>
        /// Gets whether the prompt waiting takes the point modifiers and the object snaps of the Shift+right-click menu: a point, a
        /// distance or an angle, and, as AutoCAD 2021 takes them, objects, "Select objects:" or a prompt for one object, where the
        /// point they give picks.
        /// </summary>
        public static bool WantsModifiers(CadCommandSession session) => WantsPoint(session) || WantsObjects(session);

        /// <summary>
        /// Gets whether a right-click while a command runs shows a menu rather than being Enter, as AutoCAD's SHORTCUTMENU 11
        /// has it: the Grips menu while a grip edit runs, the Command menu while the prompt offers options in its brackets
        /// ("Specify next point or [Undo]:"), and the menu of real-time pan and zoom; "Specify first point:" and "Select objects:"
        /// offer none, so a right-click there is Enter.
        /// </summary>
        public static bool WantsCommandMenu(CadCommandSession session) =>
            session != null
            && session.IsRunning
            && (
                session.IsGripEditing
                || (
                    session.Prompt != null
                    && (session.Prompt.Keywords.Count > 0 || session.Prompt.Realtime != CadRealtimeMode.None)
                )
            );

        /// <summary>
        /// Gets whether a right-click while a command runs shows a menu rather than being Enter, by AutoCAD's SHORTCUTMENU
        /// (<see cref="GlobalSettings.ShortcutMenu"/>): with its 4 always, with its 8 where <see cref="WantsCommandMenu(CadCommandSession)"/>
        /// says so, with neither never; SHORTCUTMENU 11 asks as that does, 15 gives "Specify first point:" the Command menu too.
        /// </summary>
        /// <param name="session">The command line; false where it is null or runs nothing.</param>
        /// <param name="shortcutMenu">SHORTCUTMENU, 0 to 31.</param>
        /// <returns>Whether the menu is shown.</returns>
        public static bool WantsCommandMenu(CadCommandSession session, int shortcutMenu) =>
            session != null
            && session.IsRunning
            && ((shortcutMenu & 4) != 0 || ((shortcutMenu & 8) != 0 && WantsCommandMenu(session)));

        /// <summary>
        /// Gets the point a click at the cursor takes, snapped from the prompt's base point (perpendicular and tangent from
        /// <paramref name="drawnFrom"/> where it has none, <see cref="CadPrompt.SnapFrom"/>), the grid, ortho and polar along the
        /// space's UCS; null where no snap is given. With <paramref name="session"/>, TAN and PER take the object where the
        /// prompt defers them (LINE's first point, CIRCLE 2P and 3P), as AutoCAD 2021's Deferred Tangent does.
        /// </summary>
        public static CadSnapResult Snap(
            CadDocument document,
            CadSpace space,
            ObjectSnap snap,
            GeoPoint2 cursor,
            double aperture,
            GeoPoint2? basePoint,
            GeoPoint2? drawnFrom = null,
            CadCommandSession session = null
        )
        {
            if (snap == null)
            {
                return null;
            }

            // After _tan, and at Ttr's prompts, a click only says which object is touched: no running snap is taken, and the
            // object is marked Deferred Tangent where the prompt defers it (CIRCLE 2P and 3P).
            if (snap.Override == null && session?.Prompt?.TouchesOnly == true)
            {
                return session.DeferredSnapAt(null, CadSnapModes.Tangent, cursor, aperture);
            }

            CadSnapResult result = WithSnapContext(document, space, snap, () =>
            {
                CadSnapResult own = snap.Snap(document.GetPickIndex(space), cursor, aperture, basePoint, drawnFrom);

                // On the paper, the model space a viewport shows is snapped to as well, where it lies nearer the cursor.
                return CadViewportSnap.Through(document, space, snap, own, cursor, aperture, basePoint, drawnFrom);
            });
            CadSnapModes modes = snap.Override ?? (snap.IsOn ? snap.Modes : CadSnapModes.None);
            return session == null ? result : session.DeferredSnapAt(result, modes, cursor, aperture);
        }

        /// <summary>The cursor has rested at a point prompt: a point is acquired or let go for Extension, Parallel and tracking (<see cref="ObjectSnap.Acquire"/>).</summary>
        /// <returns>Whether one was.</returns>
        public static bool Acquire(
            CadDocument document,
            CadSpace space,
            ObjectSnap snap,
            GeoPoint2 cursor,
            double aperture,
            GeoPoint2? basePoint
        )
        {
            if (snap == null)
            {
                return false;
            }

            return WithSnapContext(document, space, snap, () =>
                // On the paper, a point of the model space a viewport shows is acquired too, where none of the paper's is.
                snap.Acquire(document.GetPickIndex(space), cursor, aperture, basePoint)
                || CadViewportSnap.AcquireThrough(document, space, snap, cursor, aperture));
        }

        private static T WithSnapContext<T>(CadDocument document, CadSpace space, ObjectSnap snap, Func<T> work)
        {
            snap.Ucs = document.Ucs.WorkingOf(space);

            // Through a viewport worked in, the layers frozen in it are not shown, and not snapped to or acquired.
            snap.HiddenLayers = space.IsModel ? CadViewportSnap.FrozenIn(document.ActiveViewport) : null;

            // The snaps of plugins ask the drawing for the entity under the cursor and hand it to their finders.
            snap.Document = document;
            snap.EntityOf = document.FindEntity;
            snap.IgnoreHatchObjects = (document.OsnapOptions & 1) != 0;
            snap.IgnoreExtensionLines = (document.OsnapOptions & 4) != 0;

            try
            {
                return work();
            }
            finally
            {
                snap.HiddenLayers = null;
                snap.Document = null;
                snap.EntityOf = null;
            }
        }

        /// <summary>A left click at a point of the drawing.</summary>
        /// <returns>Whether the selection or the command changed.</returns>
        public static bool Click(
            CadDocument document,
            CadSpace space,
            CadCommandSession session,
            ObjectSnap snap,
            GeoPoint2 cursor,
            double aperture,
            bool shift,
            bool control = false
        )
        {
            if (session != null && session.IsRunning)
            {
                session.PickAperture = aperture;

                if (WantsPoint(session))
                {
                    // " and" asks for a point on the second object, which is picked as it is: no snap marker touches it.
                    if (session.IsAskingSecondObject)
                    {
                        return session.Feed(cursor, false, control);
                    }

                    // INT or APP as the override, clicked over one object, asks " and" for the second, as typed.
                    if (session.ClickFirstObject(cursor, aperture))
                    {
                        return true;
                    }

                    CadSnapResult snapped = Snap(
                        document,
                        space,
                        snap,
                        cursor,
                        aperture,
                        session.Prompt.BasePoint,
                        session.Prompt.SnapFrom,
                        session
                    );

                    // A click on the object an Extended Apparent Intersection offers picks it as the first of two, and takes no point.
                    if (snap != null && snap.TakeFirstObject(snapped))
                    {
                        return false;
                    }

                    // An object snap taken for this point that found nothing takes no point.
                    if (
                        snap != null
                        && snap.Override.HasValue
                        && (snapped == null || IsNoObjectSnap(snapped.Kind))
                        && session.RefuseSnapClick()
                    )
                    {
                        return false;
                    }

                    // Ctrl held as the point is picked turns an arc of ARC or PLINE the other way, as in AutoCAD, and a grip
                    // edit's first point copies. The snap goes with its point, so that a dimension ties the point to its object.
                    return snapped != null && snapped.Handle != null
                        ? session.Feed(snapped, shift, control)
                        : session.Feed(snapped?.Point ?? cursor, shift, control);
                }

                // TEXT: a click while a line is typed gives the point the next line starts at, snapped as any point is.
                if (session.Prompt.TakesPointAtText)
                {
                    CadSnapResult snappedText = Snap(document, space, snap, cursor, aperture, null);
                    return snappedText != null && snappedText.Handle != null
                        ? session.Feed(snappedText, control)
                        : session.Feed(snappedText?.Point ?? cursor, false, control);
                }

                if (!WantsObjects(session))
                {
                    return false;
                }

                // An object snap taken for the next point (the Shift+right-click menu, END typed) gives the point the object is
                // picked at, as AutoCAD 2021 picks at the point the snap finds; where it finds none the click is the point.
                if (snap != null && snap.Override.HasValue)
                {
                    if (session.ClickFirstObject(cursor, aperture))
                    {
                        return true;
                    }

                    CadSnapResult snapped = Snap(document, space, snap, cursor, aperture, null);

                    if (snapped != null && snapped.Kind != CadSnapKind.None)
                    {
                        cursor = snapped.Point;
                    }
                }

                return session.Feed(cursor, shift);
            }

            int before = document.Selection.Count;
            return Pick(document, space, cursor.X, cursor.Y, aperture, shift) != null
                || before != document.Selection.Count;
        }

        /// <summary>Whether a point snapped lies on nothing of the drawing: the cursor's own, or the grid's, ortho's or polar's.</summary>
        private static bool IsNoObjectSnap(CadSnapKind kind) =>
            kind == CadSnapKind.None
            || kind == CadSnapKind.Grid
            || kind == CadSnapKind.Ortho
            || kind == CadSnapKind.Polar;

        /// <summary>
        /// Gets the handles a window (left to right) or crossing (right to left) box selects in <paramref name="space"/>,
        /// expanding selectable groups when <paramref name="includeGroups"/> is true. Shared by final selection and live
        /// box-drag selection preview so both follow the exact same geometry test.
        /// </summary>
        public static IReadOnlyList<string> BoxHandles(
            CadDocument document,
            CadSpace space,
            DisplayBox box,
            bool crossing,
            bool includeGroups
        )
        {
            PickIndex index = document.GetPickIndex(space);
            IReadOnlyList<string> found = crossing ? index.Crossing(box) : index.Window(box);
            return includeGroups ? document.WithGroups(found) : found;
        }

        /// <summary>
        /// Gets the handles a polygon lasso selects in <paramref name="space"/> (counter-clockwise crossing, clockwise window),
        /// expanding selectable groups when <paramref name="includeGroups"/> is true. Shared by final selection and live preview.
        /// </summary>
        public static IReadOnlyList<string> LassoHandles(
            CadDocument document,
            CadSpace space,
            IReadOnlyList<GeoPoint2> ring,
            bool includeGroups
        ) => LassoHandles(document, space, ring, includeGroups, null);

        /// <summary>As the public one, the lasso made a window, a crossing or a fence; null for the way it winds.</summary>
        internal static IReadOnlyList<string> LassoHandles(
            CadDocument document,
            CadSpace space,
            IReadOnlyList<GeoPoint2> ring,
            bool includeGroups,
            CadLassoKind? kind
        )
        {
            PickIndex index = document.GetPickIndex(space);
            IReadOnlyList<string> found =
                kind == CadLassoKind.Fence ? index.Fence(ring)
                : kind == CadLassoKind.Crossing || (kind == null && SignedArea(ring) > 0.0)
                    ? index.CrossingPolygon(ring)
                : index.WindowPolygon(ring);
            return includeGroups ? document.WithGroups(found) : found;
        }

        // Whether a lasso let go selects: a fence needs two points, a window or a crossing an area.
        internal static bool TakesLasso(IReadOnlyList<GeoPoint2> ring, CadLassoKind? kind) =>
            kind == CadLassoKind.Fence ? ring.Count >= 2 : IsLoop(ring);

        /// <summary>A window (left to right) or crossing (right to left) box dragged over the drawing.</summary>
        /// <returns>The handles the box took.</returns>
        public static IReadOnlyList<string> BoxDone(
            CadDocument document,
            CadSpace space,
            CadCommandSession session,
            DisplayBox box,
            bool crossing,
            bool shift,
            GeoPoint2? pressed = null,
            GeoPoint2? released = null
        )
        {
            if (session != null && session.IsRunning)
            {
                if (!WantsObjects(session))
                {
                    return new string[0];
                }

                if (pressed.HasValue && released.HasValue)
                {
                    session.DragCorners(pressed.Value, released.Value);
                }

                IReadOnlyList<string> found = BoxHandles(document, space, box, crossing, includeGroups: false);
                session.FeedSelection(found, box, crossing, shift);
                return found;
            }

            return Box(document, space, box, crossing, shift);
        }

        /// <summary>The area a ring of points encloses, positive where it runs counter-clockwise in drawing units (Y up).</summary>
        public static double SignedArea(IReadOnlyList<GeoPoint2> ring)
        {
            double twice = 0.0;

            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                twice += ring[j].X * ring[i].Y - ring[i].X * ring[j].Y;
            }

            return twice / 2.0;
        }

        /// <summary>
        /// Gets whether a lasso encloses enough to be one: a tenth of its bounding box at least. A drag along a line encloses
        /// nothing and leaves the box open for its second click, as before the lasso.
        /// </summary>
        public static bool IsLoop(IReadOnlyList<GeoPoint2> ring)
        {
            if (ring.Count < 3)
            {
                return false;
            }

            DisplayBox bounds = Bounds(ring);
            return Math.Abs(SignedArea(ring)) >= 0.1 * bounds.Width * bounds.Height
                && bounds.Width > 0.0
                && bounds.Height > 0.0;
        }

        /// <summary>
        /// A lasso drawn over the drawing, closed back to its start: drawn clockwise it takes what lies wholly inside, as a
        /// window; counter-clockwise what it touches, as a crossing. It answers "Select objects:" as a box does.
        /// </summary>
        /// <returns>The handles the lasso took.</returns>
        public static IReadOnlyList<string> LassoDone(
            CadDocument document,
            CadSpace space,
            CadCommandSession session,
            IReadOnlyList<GeoPoint2> ring,
            bool shift
        ) => LassoDone(document, space, session, ring, shift, null);

        /// <summary>As the public one, the lasso made a window, a crossing or a fence; null for the way it winds.</summary>
        internal static IReadOnlyList<string> LassoDone(
            CadDocument document,
            CadSpace space,
            CadCommandSession session,
            IReadOnlyList<GeoPoint2> ring,
            bool shift,
            CadLassoKind? kind
        )
        {
            bool running = session != null && session.IsRunning;

            if (running && !WantsObjects(session))
            {
                return new string[0];
            }

            IReadOnlyList<string> found = LassoHandles(document, space, ring, includeGroups: !running, kind);

            if (running)
            {
                session.FeedSelection(found, shift);
            }
            else if (shift && document.PickAdd != 0)
            {
                document.Selection.Remove(found);
            }
            else
            {
                // With PICKADD 0 the lasso makes the selection, Shift adding to it.
                if (document.PickAdd == 0 && !shift)
                {
                    document.Selection.Clear();
                }

                document.Selection.Add(found);
            }

            return found;
        }

        private static DisplayBox Bounds(IReadOnlyList<GeoPoint2> ring)
        {
            DisplayBox box = DisplayBox.Empty;

            foreach (GeoPoint2 point in ring)
            {
                box = box.Add(point.X, point.Y);
            }

            return box;
        }

        /// <summary>Picks at a point of the drawing with no command running.</summary>
        /// <returns>The handle picked, or null where nothing lies within the tolerance.</returns>
        public static string Pick(
            CadDocument document,
            CadSpace space,
            double x,
            double y,
            double tolerance,
            bool toggle
        )
        {
            IReadOnlyList<string> found = document.GetPickIndex(space).Pick(x, y, tolerance);

            // In the Block Editor a parameter or an action is picked by its glyph where no object is under the pick.
            if (found.Count == 0 && ReferenceEquals(document.BlockEditor?.Space, space))
            {
                CadAuthoringElement element = CadBlockAuthoring.ElementAt(
                    document.BlockEditor,
                    new GeoPoint2(x, y),
                    tolerance
                );

                if (element != null)
                {
                    found = new[] { element.Handle };
                }
            }

            if (found.Count == 0)
            {
                if (!toggle)
                {
                    document.Selection.Clear();
                }

                return null;
            }

            if (toggle)
            {
                IReadOnlyList<string> group = document.WithGroups(new[] { found[0] });

                if (document.Selection.Contains(found[0]))
                {
                    document.Selection.Remove(group);
                }
                else
                {
                    document.Selection.Add(group);
                }
            }
            else
            {
                // With PICKADD 0 what is picked last is the selection.
                if (document.PickAdd == 0)
                {
                    document.Selection.Clear();
                }

                document.Selection.Add(document.WithGroups(new[] { found[0] }));
            }

            return found[0];
        }

        /// <summary>
        /// Gets what ZOOM Extents fits for a space: the finite bounds of its objects (including Off non-frozen layers and
        /// excluding Frozen layers, invisible entities, XLINE/RAY and the paper sheet), falling back to its limits when empty.
        /// </summary>
        public static DisplayBox Extents(CadDocument document, CadSpace space) => CadZoom.Extents(document, space);

        /// <summary>Selects by a box of the drawing with no command running: a window takes the entities wholly inside, a crossing those it touches.</summary>
        /// <returns>The handles the box took.</returns>
        public static IReadOnlyList<string> Box(
            CadDocument document,
            CadSpace space,
            DisplayBox box,
            bool crossing,
            bool remove
        )
        {
            IReadOnlyList<string> found = BoxHandles(document, space, box, crossing, includeGroups: true);

            // With PICKADD 0 the box makes the selection, Shift adding to it.
            if (document.PickAdd == 0 && !remove)
            {
                document.Selection.Clear();
            }

            if (remove && document.PickAdd != 0)
            {
                document.Selection.Remove(found);
            }
            else
            {
                document.Selection.Add(found);
            }

            return found;
        }
    }
}
