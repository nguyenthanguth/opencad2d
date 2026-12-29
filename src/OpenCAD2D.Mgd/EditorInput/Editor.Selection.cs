using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using GeometryHelper.Core;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Lisp;

namespace OpenCAD2D.EditorInput
{
    // Choosing objects: GetSelection asks with the command line's own "Select objects:", as AutoLISP's ssget does, and the
    // Select calls find with ssget's engine.
    public sealed partial class Editor
    {
        /// <summary>Raised before a question or a call for objects.</summary>
        public event PromptSelectionOptionsEventHandler PromptingForSelection;

        /// <summary>Raised after it, with its answer.</summary>
        public event PromptSelectionResultEventHandler PromptedForSelection;

        /// <summary>Raised when a selection is made, before it is given.</summary>
        public event PromptForSelectionEndingEventHandler PromptForSelectionEnding;

        /// <summary>Raised when objects are added to a selection.</summary>
        public event SelectionAddedEventHandler SelectionAdded;

        /// <summary>Raised when objects are taken out of a selection.</summary>
        public event SelectionRemovedEventHandler SelectionRemoved;

        /// <summary>Asks "Select objects:" until Enter.</summary>
        /// <returns>The answer: Error for nothing selected, Cancel for Esc.</returns>
        public PromptSelectionResult GetSelection() => Choose(new PromptSelectionOptions(), null);

        /// <summary>Asks for objects.</summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer.</returns>
        public PromptSelectionResult GetSelection(PromptSelectionOptions options) => Choose(options, null);

        /// <summary>Asks for objects, and keeps those of a filter.</summary>
        /// <param name="filter">The filter.</param>
        /// <returns>The answer.</returns>
        public PromptSelectionResult GetSelection(SelectionFilter filter) =>
            Choose(new PromptSelectionOptions(), filter);

        /// <summary>Asks for objects, and keeps those of a filter.</summary>
        /// <param name="options">The question.</param>
        /// <param name="filter">The filter.</param>
        /// <returns>The answer.</returns>
        public PromptSelectionResult GetSelection(PromptSelectionOptions options, SelectionFilter filter) =>
            Choose(options, filter);

        /// <summary>Selects every object of every space, the newest first, those of frozen layers too.</summary>
        /// <returns>The answer.</returns>
        public PromptSelectionResult SelectAll() => Select("X", null, null);

        /// <summary>Selects every object of the filter, of every space.</summary>
        /// <param name="filter">The filter.</param>
        /// <returns>The answer.</returns>
        public PromptSelectionResult SelectAll(SelectionFilter filter) => Select("X", null, filter);

        /// <summary>Selects what lies wholly inside a box seen in the view.</summary>
        /// <param name="pt1">A corner, in the current UCS.</param>
        /// <param name="pt2">The opposite corner.</param>
        /// <returns>The answer.</returns>
        public PromptSelectionResult SelectWindow(Point3d pt1, Point3d pt2) => Select("W", new[] { pt1, pt2 }, null);

        /// <summary>Selects what of a filter lies wholly inside a box.</summary>
        /// <param name="pt1">A corner, in the current UCS.</param>
        /// <param name="pt2">The opposite corner.</param>
        /// <param name="filter">The filter.</param>
        /// <returns>The answer.</returns>
        public PromptSelectionResult SelectWindow(Point3d pt1, Point3d pt2, SelectionFilter filter) =>
            Select("W", new[] { pt1, pt2 }, filter);

        /// <summary>Selects what a box touches.</summary>
        /// <param name="pt1">A corner, in the current UCS.</param>
        /// <param name="pt2">The opposite corner.</param>
        /// <returns>The answer.</returns>
        public PromptSelectionResult SelectCrossingWindow(Point3d pt1, Point3d pt2) =>
            Select("C", new[] { pt1, pt2 }, null);

        /// <summary>Selects what of a filter a box touches.</summary>
        /// <param name="pt1">A corner, in the current UCS.</param>
        /// <param name="pt2">The opposite corner.</param>
        /// <param name="filter">The filter.</param>
        /// <returns>The answer.</returns>
        public PromptSelectionResult SelectCrossingWindow(Point3d pt1, Point3d pt2, SelectionFilter filter) =>
            Select("C", new[] { pt1, pt2 }, filter);

        /// <summary>Selects what of a filter a box touches.</summary>
        /// <param name="pt1">A corner, in the current UCS.</param>
        /// <param name="pt2">The opposite corner.</param>
        /// <param name="filter">The filter.</param>
        /// <param name="forceSubEntitySelection">Whether parts of solids are taken; a 2D drawing has none.</param>
        /// <returns>The answer.</returns>
        public PromptSelectionResult SelectCrossingWindow(
            Point3d pt1,
            Point3d pt2,
            SelectionFilter filter,
            bool forceSubEntitySelection
        ) => Select("C", new[] { pt1, pt2 }, filter);

        /// <summary>Selects what lies wholly inside a polygon.</summary>
        /// <param name="polygon">Its corners, in the current UCS.</param>
        /// <returns>The answer.</returns>
        public PromptSelectionResult SelectWindowPolygon(Point3dCollection polygon) =>
            Select("WP", Points(polygon), null);

        /// <summary>Selects what of a filter lies wholly inside a polygon.</summary>
        /// <param name="polygon">Its corners, in the current UCS.</param>
        /// <param name="filter">The filter.</param>
        /// <returns>The answer.</returns>
        public PromptSelectionResult SelectWindowPolygon(Point3dCollection polygon, SelectionFilter filter) =>
            Select("WP", Points(polygon), filter);

        /// <summary>Selects what a polygon touches.</summary>
        /// <param name="polygon">Its corners, in the current UCS.</param>
        /// <returns>The answer.</returns>
        public PromptSelectionResult SelectCrossingPolygon(Point3dCollection polygon) =>
            Select("CP", Points(polygon), null);

        /// <summary>Selects what of a filter a polygon touches.</summary>
        /// <param name="polygon">Its corners, in the current UCS.</param>
        /// <param name="filter">The filter.</param>
        /// <returns>The answer.</returns>
        public PromptSelectionResult SelectCrossingPolygon(Point3dCollection polygon, SelectionFilter filter) =>
            Select("CP", Points(polygon), filter);

        /// <summary>Selects what a fence crosses, in the order along it.</summary>
        /// <param name="fence">Its points, in the current UCS.</param>
        /// <returns>The answer.</returns>
        public PromptSelectionResult SelectFence(Point3dCollection fence) => Select("F", Points(fence), null);

        /// <summary>Selects what of a filter a fence crosses.</summary>
        /// <param name="fence">Its points, in the current UCS.</param>
        /// <param name="filter">The filter.</param>
        /// <returns>The answer.</returns>
        public PromptSelectionResult SelectFence(Point3dCollection fence, SelectionFilter filter) =>
            Select("F", Points(fence), filter);

        /// <summary>Selects the object made last of those the current space shows.</summary>
        /// <returns>The answer.</returns>
        public PromptSelectionResult SelectLast() => Select("L", null, null);

        /// <summary>Selects what the last selection took.</summary>
        /// <returns>The answer.</returns>
        public PromptSelectionResult SelectPrevious() => Select("P", null, null);

        /// <summary>
        /// Gets the objects selected before the command (one of <see cref="Runtime.CommandFlags.UsePickSet"/>) or set by
        /// <see cref="SetImpliedSelection(ObjectId[])"/>.
        /// </summary>
        /// <returns>The answer: Error for none.</returns>
        public PromptSelectionResult SelectImplied()
        {
            var options = new PromptSelectionOptions();
            RaisePrompting(options, null, Array.Empty<Point3d>());

            // A program that started the command without the user's selection (Remote's ignoreSelection) is given none.
            List<string> handles = Document.OnOwner(() =>
                Session.KeepsSelection ? new List<string>() : LispDrawing.PickFirstHandles(Session)
            );
            var taken = new List<SelectedObject>(Taken(handles, null));
            RaiseEnding(taken, SelectionFlags.PickfirstSet);
            PromptSelectionResult result = Result(taken);
            PromptedForSelection?.Invoke(
                this,
                new PromptSelectionResultEventArgs(
                    taken.Count > 0 ? result : new PromptSelectionResult(PromptStatus.None, null)
                )
            );
            return result;
        }

        /// <summary>Selects objects, which the next command of <see cref="Runtime.CommandFlags.UsePickSet"/> takes.</summary>
        /// <param name="selectedObjects">The objects; null or none selects nothing.</param>
        public void SetImpliedSelection(ObjectId[] selectedObjects)
        {
            ObjectId[] ids = selectedObjects ?? Array.Empty<ObjectId>();

            if (ids.Any(id => id.IsNull))
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.NullObjectId);
            }

            Document.OnOwner(() =>
            {
                var seen = new HashSet<ulong>();
                List<string> handles = ids.Where(id => ReferenceEquals(id.Database, Document.Database))
                    .Where(id => seen.Add(id.Number))
                    .Select(id => id.Handle.ToString())
                    .Where(handle =>
                        Session.Document.FindEntity(handle) != null
                        && ReferenceEquals(Session.Document.FindSpace(handle), Session.Document.WorkingSpace)
                    )
                    .ToList();
                Session.Document.Selection.Set(handles);
                Session.PickFirstOrder = handles;
                Session.KeepsSelection = false;
            });
        }

        /// <summary>Selects the objects of a set.</summary>
        /// <param name="selectionSet">The set; null selects nothing.</param>
        public void SetImpliedSelection(SelectionSet selectionSet) => SetImpliedSelection(selectionSet?.GetObjectIds());

        private static Point3d[] Points(Point3dCollection points)
        {
            if (points == null)
            {
                throw new ArgumentNullException(nameof(points));
            }

            return points.Cast<Point3d>().ToArray();
        }

        private static PromptSelectionResult Result(List<SelectedObject> taken) =>
            taken.Count > 0
                ? new PromptSelectionResult(PromptStatus.OK, new SelectionSet.Objects(taken.ToArray()))
                : new PromptSelectionResult(PromptStatus.Error, null);

        private void RaisePrompting(PromptSelectionOptions options, SelectionFilter filter, Point3d[] points) =>
            PromptingForSelection?.Invoke(
                this,
                new PromptSelectionOptionsEventArgs(
                    options,
                    filter ?? new SelectionFilter(Array.Empty<TypedValue>()),
                    points
                )
            );

        private void RaiseEnding(List<SelectedObject> taken, SelectionFlags flags) =>
            PromptForSelectionEnding?.Invoke(this, new PromptForSelectionEndingEventArgs(taken, flags));

        private void RaiseAdded(List<SelectedObject> added, IEnumerable<SelectedObject> before) =>
            SelectionAdded?.Invoke(this, new SelectionAddedEventArgs(added, before.ToArray(), SelectionFlags.Normal));

        // The end of every way of choosing: the events, then the answer.
        private PromptSelectionResult Give(List<SelectedObject> taken)
        {
            RaiseEnding(taken, SelectionFlags.Normal);
            PromptSelectionResult result = Result(taken);
            PromptedForSelection?.Invoke(this, new PromptSelectionResultEventArgs(result));
            return result;
        }

        // The Select calls: what ssget finds with a mode, its points and a filter.
        private PromptSelectionResult Select(string mode, Point3d[] points, SelectionFilter filter)
        {
            points ??= Array.Empty<Point3d>();

            // A polygon given closed is the polygon of its corners (AutoCAD 2021).
            if ((mode == "WP" || mode == "CP") && points.Length > 1 && points[0].IsEqualTo(points[points.Length - 1]))
            {
                points = points.Take(points.Length - 1).ToArray();
            }
            RaisePrompting(new PromptSelectionOptions(), filter, points);

            (List<string> found, Dictionary<string, CadSelectionHow> how) = Document.OnOwner(() =>
            {
                var none = (new List<string>(), (Dictionary<string, CadSelectionHow>)null);

                if (!TryFilter(filter, out LispSelectionFilter parsed) || !Takes(mode, points))
                {
                    return none;
                }

                var request = new LispDrawing.Request
                {
                    Mode = mode,
                    Filter = parsed,
                    Groups = (Session.Document.PickStyle & 3) != 0,
                };

                if (mode == "W" || mode == "C")
                {
                    request.Point = new GeoPoint2(points[0].X, points[0].Y);
                    request.Corner = new GeoPoint2(points[1].X, points[1].Y);
                }
                else
                {
                    request.Points = points.Select(p => new GeoPoint2(p.X, p.Y)).ToList();
                }

                List<string> handles;
                Dictionary<string, CadSelectionHow> taken;

                if (mode == "P")
                {
                    // Every object of the last selection that is still there, of whichever space, as AutoCAD 2021 gives.
                    handles = Session.PreviousSelection.Where(h => Session.Document.FindEntity(h) != null).ToList();
                    taken = Session.PreviousHow;
                }
                else
                {
                    handles = LispDrawing.Find(Session, request);
                    taken = LispDrawing.HowTaken(Session, request, handles);
                }

                if (handles.Count > 0)
                {
                    Session.RememberSelection(handles, taken);
                }

                return (handles, taken);
            });

            var selected = new List<SelectedObject>(Taken(found, how));

            if (selected.Count > 0)
            {
                RaiseAdded(selected, Array.Empty<SelectedObject>());
            }

            return Give(selected);
        }

        // Whether the points make the box, the fence or the polygon of the mode: a polygon of three corners or more that
        // does not cross itself, a fence of two points or more (AutoCAD 2021 gives nothing for the others).
        private bool Takes(string mode, Point3d[] points)
        {
            if (mode == "F")
            {
                return points.Length >= 2;
            }

            if (mode != "WP" && mode != "CP")
            {
                return true;
            }

            var corners = points.Select(p => new GeoPoint2(p.X, p.Y)).ToList();
            return corners.Count >= 3 && Intersection2.IsSimple(new GeoPolygon2(corners), Session.Tolerance);
        }

        // A filter as ssget's list: each value as the type of its code, an application's name of code 1001 as (-3 ("name")).
        // False where the filter takes nothing: a -4 that does not close, a -3 (AutoCAD 2021 gives nothing for one).
        private bool TryFilter(SelectionFilter filter, out LispSelectionFilter parsed)
        {
            parsed = null;

            if (filter == null)
            {
                return true;
            }

            var items = new List<object>();

            foreach (TypedValue item in new ResultBuffer(filter.GetFilter()).AsArray())
            {
                if (item.TypeCode == -3)
                {
                    return false;
                }

                if (item.TypeCode == 1001)
                {
                    object name = LispInterpreter.ListOf(new[] { item.Value });
                    items.Add(new LispCons(-3, LispInterpreter.ListOf(new[] { name })));
                    continue;
                }

                items.Add(new LispCons((int)item.TypeCode, LispValue(item.Value)));
            }

            return LispSelectionFilter.TryParse(LispInterpreter.ListOf(items), Session.Tolerance, out parsed);
        }

        internal static object LispValue(object value) =>
            value switch
            {
                short number => (int)number,
                long number => (int)number,
                bool flag => flag ? 1 : 0,
                Point3d point => LispInterpreter.ListOf(new object[] { point.X, point.Y, point.Z }),
                Point2d point => LispInterpreter.ListOf(new object[] { point.X, point.Y }),
                ObjectId id => new LispEntityName(id.Handle.ToString()),
                _ => value,
            };

        // The objects of the handles, each as it was taken. Owner thread or the tool's.
        private IEnumerable<SelectedObject> Taken(
            IReadOnlyList<string> handles,
            IReadOnlyDictionary<string, CadSelectionHow> how
        )
        {
            Database database = Document.Database;
            var made = new SelectedObject[handles.Count];

            for (int i = 0; i < made.Length; i++)
            {
                CadSelectionHow taken = null;
                how?.TryGetValue(handles[i], out taken);
                made[i] = Object(database.IdOfHandle(handles[i]), taken);
            }

            return made;
        }

        private static SelectedObject Object(ObjectId id, CadSelectionHow how)
        {
            switch (how?.Method)
            {
                case 1:
                    return new PickPointSelectedObject(id, SelectionMethod.PickPoint, IntPtr.Zero, Line(how.Points[0]));
                case 2:
                    return new CrossingOrWindowSelectedObject(id, SelectionMethod.Window, Lines(how.Points));
                case 3:
                    return new CrossingOrWindowSelectedObject(id, SelectionMethod.Crossing, Lines(how.Points));
                case 4:
                    return new FenceSelectedObject(id, SelectionMethod.Fence, IntPtr.Zero, Lines(how.Points));
                case -1:
                case 6:
                    // Handed over by a program: AddObjects, or an entity name or a set given by (command ...).
                    return new SelectedObject(id, SelectionMethod.Unavailable, IntPtr.Zero);
                default:
                    return new SelectedObject(id, SelectionMethod.NonGraphical, IntPtr.Zero);
            }
        }

        // The line of sight through a point of the drawing, as AutoCAD gives where a pick or a window met an object.
        private static PickPointDescriptor Line(GeoPoint2 point) =>
            new PickPointDescriptor(PickPointKind.InfiniteLine, new Point3d(point.X, point.Y, 0), Vector3d.ZAxis);

        private static PickPointDescriptor[] Lines(IReadOnlyList<GeoPoint2> points) => points.Select(Line).ToArray();

        // GetSelection: the command line's "Select objects:", asked as a program asks it.
        private PromptSelectionResult Choose(PromptSelectionOptions options, SelectionFilter filter)
        {
            options ??= new PromptSelectionOptions();
            CadCodeRun run = CadCodeRun.Current;
            RaisePrompting(options, filter, Array.Empty<Point3d>());

            LispSelectionFilter parsed = null;

            if (!Document.OnOwner(() => TryFilter(filter, out parsed)))
            {
                return Give(new List<SelectedObject>());
            }

            Func<string, bool> accepts = null;

            if (parsed != null || options.RejectPaperspaceViewport)
            {
                accepts = handle =>
                    (parsed == null || LispDrawing.Accepted(Session, parsed, handle))
                    && !(options.RejectPaperspaceViewport && Session.Document.FindEntity(handle) is DxfViewport);
            }

            Func<string, bool> locked = null;

            if (options.RejectObjectsOnLockedLayers)
            {
                locked = handle =>
                    Session.Document.FindEntity(handle) is DxfEntity entity
                    && CadLayerEditor.IsLocked(Session.Document.Database, entity.Layer);
            }

            (IReadOnlyCollection<string> listed, bool point) = options.Listed();
            var ask = new LispAsk
            {
                Kind = LispAskKind.Selection,
                Single = options.SingleOnly,
                Duplicates = options.AllowDuplicates,
                Aperture = options.SelectEverythingInAperture,
                AllSpaces = true,
                Accepts = accepts,
                Locked = locked,
                Options = listed,
                NoPointListed = !point,
                RemoveMessage = options.MessageForRemoval?.TrimEnd(' ', ':'),
            };

            if (options.RejectObjectsFromNonCurrentSpace)
            {
                ask.Elsewhere = handle =>
                    !ReferenceEquals(Session.Document.FindSpace(handle), Session.Document.WorkingSpace);
            }

            List<string> implied = Document.OnOwner(() =>
                Session.KeepsSelection ? null : LispDrawing.TakeImplied(Session, accepts, locked, options.SingleOnly)
            );

            if (implied?.Count > 0)
            {
                var taken = new List<SelectedObject>(Taken(implied, null));
                RaiseAdded(taken, Array.Empty<SelectedObject>());
                return Give(taken);
            }

            ExceptionDispatchInfo failure = null;

            // Runs a handler of the tool while the command line waits for it; one that throws ends the selection.
            bool Call(Action handler)
            {
                try
                {
                    CadCodeRun.RunAs(run, handler);
                    return true;
                }
                catch (Exception thrown)
                {
                    failure = ExceptionDispatchInfo.Capture(thrown);
                    ask.Abandoned = true;
                    return false;
                }
            }

            bool Typed(SelectionTextInputEventArgs e, bool keyword)
            {
                Session.EchoWord();

                if (
                    !Call(() =>
                        (keyword ? (Action<SelectionTextInputEventArgs>)options.RaiseKeyword : options.RaiseUnknown)(e)
                    )
                )
                {
                    Session.LeaveSelection();
                    return true;
                }

                if (e.Adds)
                {
                    var given = new CadSelectionHow(-1, Array.Empty<GeoPoint2>());
                    Session.AddChosen(e.Added.Select(id => id.Handle.ToString()).ToList(), _ => given);
                }

                if (e.Error != null)
                {
                    Session.Write(e.Error.TrimStart('\n'));

                    // An unknown word the tool refuses is refused as any other; a keyword is not (AutoCAD 2021).
                    if (!keyword)
                    {
                        Session.RefuseWord();
                        return true;
                    }
                }

                Session.WordTaken();
                return true;
            }

            if (options.Keywords.Count > 0)
            {
                Keyword[] keywords = options.Keywords.Typed.ToArray();
                string[] words = keywords
                    .Select(k => k.LocalName)
                    .Concat(keywords.Select(k => "_" + k.GlobalName))
                    .ToArray();
                CadPrompt matcher = CadPrompt
                    .ForKeyword(string.Empty, Array.Empty<string>())
                    .Abbreviating(words, Array.Empty<string>())
                    .WithInitgetKeywords();

                ask.Word = typed =>
                {
                    string matched = matcher.MatchKeyword(typed, out _);

                    if (matched == null)
                    {
                        return false;
                    }

                    int at = Array.FindIndex(words, w => string.Equals(w, matched, StringComparison.OrdinalIgnoreCase));
                    return Typed(new SelectionTextInputEventArgs(keywords[at % keywords.Length].GlobalName), true);
                };
            }

            if (options.HasUnknownHandler)
            {
                ask.UnknownWord = typed => Typed(new SelectionTextInputEventArgs(typed), false);
            }

            if (SelectionAdded != null || SelectionRemoved != null)
            {
                ask.Offered = (remove, handles, before, how) =>
                {
                    Dictionary<string, CadSelectionHow> taken = handles
                        .Concat(before)
                        .Distinct()
                        .ToDictionary(h => h, how);
                    var offered = new List<SelectedObject>(Taken(handles, taken));

                    // The set is given in the order it was made, and newest first where objects leave it (AutoCAD 2021).
                    SelectedObject[] earlier = Taken(remove ? before.Reverse().ToArray() : before, taken).ToArray();

                    if (
                        !Call(() =>
                        {
                            if (remove)
                            {
                                SelectionRemoved?.Invoke(
                                    this,
                                    new SelectionRemovedEventArgs(offered, earlier, SelectionFlags.Normal)
                                );
                            }
                            else
                            {
                                RaiseAdded(offered, earlier);
                            }
                        })
                    )
                    {
                        return handles;
                    }

                    return offered.Select(o => o.ObjectId.Handle.ToString()).ToList();
                };
            }

            string message = (options.MessageForAdding ?? "Select objects:").Replace("\r\n", "\n");
            int end = message.LastIndexOf('\n');

            if (end > 0)
            {
                Document.OnOwner(() =>
                {
                    foreach (string line in message.Substring(0, end).Split('\n'))
                    {
                        Session.Write(line);
                    }
                });
            }

            CadPrompt prompt = CadPrompt.ForSelection(message.Substring(end + 1).TrimEnd(' ', ':')).ChoosingBy(ask);

            // Where the objects selected before were all refused, the first taken ends the question (AutoCAD 2021).
            CadInput input = Ask(implied == null ? prompt : prompt.TakingOne());
            failure?.Throw();

            if (input.IsEscape)
            {
                var cancelled = new PromptSelectionResult(PromptStatus.Cancel, null);
                PromptedForSelection?.Invoke(this, new PromptSelectionResultEventArgs(cancelled));
                return cancelled;
            }

            IReadOnlyList<string> picked = input.PickOrder.Count > 0 ? input.PickOrder : input.Handles;
            var selected = new List<SelectedObject>(
                Document.OnOwner(() => Taken(picked, picked.Count > 0 ? Session.PreviousHow : null))
            );

            if (options.PrepareOptionalDetails)
            {
                Document.OnOwner(() => Detail(selected));
            }

            return Give(selected);
        }

        // PrepareOptionalDetails: a pick inside a block reference gives the object of the block and the references.
        private void Detail(List<SelectedObject> selected)
        {
            for (int i = 0; i < selected.Count; i++)
            {
                if (
                    selected[i] is PickPointSelectedObject pick
                    && Session.Document.FindEntity(pick.ObjectId.Handle.ToString()) is DxfBlockReference top
                )
                {
                    Point3d at = pick.PickPoint.PointOnLine;
                    Inner inner = Nested(top, new GeoPoint2(at.X, at.Y));

                    if (inner.Containers.Length > 0)
                    {
                        selected[i] = pick.Inside(inner.Id);
                        selected[i].OptionalDetails = new SelectionDetails(inner.Containers, inner.Transform);
                    }
                }
            }
        }
    }
}
