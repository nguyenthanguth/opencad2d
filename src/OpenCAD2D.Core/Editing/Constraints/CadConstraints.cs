using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The parametric constraints of AutoCAD 2021's Parametric tab for the presenter: the geometric constraints (GCCOINCIDENT
    /// and the others) and the dimensional ones (DCLINEAR and the others) of the lines, circles, arcs and straight polyline
    /// segments of a space, kept in the drawing as AutoCAD keeps them (<see cref="CadConstraintStore"/>), and solved by
    /// <see cref="CadConstraintSolver"/> when a constraint is made, a parameter changed, or a constrained object edited: the
    /// edit then carries the other objects with it (<see cref="Follow"/>), or is taken back with "Constraints cannot be
    /// satisfied." where no place meets them all.
    /// </summary>
    internal static partial class CadConstraints
    {
        /// <summary>The property name of the records the constraints make, which <see cref="Follow"/> does not take for the user's edits.</summary>
        internal const string OwnProperty = "Constraints";

        /// <summary>The message of constraints no place can meet.</summary>
        internal const string CannotSatisfy = "Constraints cannot be satisfied.";

        /// <summary>What AutoCAD 2021 says of a constraint that repeats what the objects are held by.</summary>
        internal const string Inconsistent =
            "Dimensional value or resultant geometry is inconsistent with existing configuration";

        /// <summary>The heaviest weight, that of a number an edit has just placed (or a symmetry axis held still).</summary>
        private const double Pinned = 1E30;

        /// <summary>The power the weights are taken to where the heaviest are too far from the lightest to be solved with.</summary>
        private const double Mild = 0.2;

        /// <summary>The weight of the object a constraint is made on first, or the unmoved parts of an edited object.</summary>
        private const double Anchored = 1E20;

        // The end of a line an edit placed anew: below what CadConstraintSolver takes as placed, far above a start.
        private const double PlacedEnd = 1E17;

        // The end a STRETCH left of a line that gives way to the line named before it: far below that line's, above a start.
        private const double Yielding = 1E12;

        /// <summary>The weight of a line's start (or picked pivot end) over its other end.</summary>
        private const double Start = 1E10;

        /// <summary>The weight of a radius a new constraint keeps over the centre it moves instead.</summary>
        private const double Radius = 1E6;

        /// <summary>The working state of one operation on the constraints of one space.</summary>
        internal sealed class Work
        {
            internal CadDocument Document;
            internal CadSpace Space;
            internal CadConstraintSet Set;
            internal readonly Dictionary<string, CadShape> Shapes = new Dictionary<string, CadShape>(
                StringComparer.OrdinalIgnoreCase
            );

            /// <summary>The object of a handle, as the document finds it, or in the block edited in place, which no space shows.</summary>
            internal DxfEntity Entity(string handle) =>
                Own != null ? (Own.TryGetValue(handle, out DxfEntity own) ? own : null)
                : Kept ? Document.FindKept(handle)
                : Document.FindEntity(handle);

            /// <summary>The objects of the block by their handles, where it is in no space of the document; else null.</summary>
            internal IReadOnlyDictionary<string, DxfEntity> Own;

            /// <summary>Whether an object an edit erased is still found, as it is while the edit is followed.</summary>
            internal bool Kept;

            /// <summary>The objects on locked layers an edit did not touch, which no solve after it may move; else null.</summary>
            internal ISet<string> Locked;

            /// <summary>The lines a STRETCH took one end of whose other end gives way before that of the line named first; else null.</summary>
            internal ISet<string> GivesWay;

            /// <summary>The lines an edit placed anew, whose ends give way to a constraint before their starts do; else null.</summary>
            internal ISet<string> PlacedByStart;

            /// <summary>The points of each joint of GCCOINCIDENT, by point; null until a turn asks.</summary>
            internal Dictionary<string, List<(string Handle, int Index)>> Joints;

            /// <summary>The numbers of the objects GCFIX holds whole an edit left where they were, which no solve after it may move; else null.</summary>
            internal IReadOnlyDictionary<string, SortedSet<int>> Held;

            /// <summary>Takes the shape of an object into the work where it has one; false where it is not an object constraints are tied to.</summary>
            internal bool Take(string handle)
            {
                if (Shapes.ContainsKey(handle))
                {
                    return true;
                }

                CadShape shape = CadConstraintShapes.Of(Entity(handle));

                if (shape == null)
                {
                    return false;
                }

                Shapes[handle] = shape;
                return true;
            }
        }

        /// <summary>
        /// Opens the constraints of a space: the set read from its network, and the shape of each object it ties.
        /// </summary>
        internal static Work Open(
            CadDocument document,
            CadSpace space,
            bool kept = false,
            IReadOnlyDictionary<string, DxfEntity> own = null
        )
        {
            var work = new Work
            {
                Document = document,
                Space = space,
                Kept = kept,
                Own = own,
            };
            work.Set = CadConstraintStore.Read(document.Database, space.Block, work.Entity, kept);

            foreach (string handle in work.Set.Handles())
            {
                work.Take(handle);
            }

            return work;
        }

        /// <summary>Whether the drawing can hold constraints: AutoCAD 2010 brought the objects that keep them.</summary>
        internal static bool CanHold(DxfDatabase database) => CadCenterMarks.CanTie(database);

        /// <summary>The message of a drawing that cannot hold constraints.</summary>
        internal const string CannotHold =
            "A drawing of this version cannot hold constraints: save it as AutoCAD 2010 or later first.";

        /// <summary>
        /// Whether the space of a handle holds constraints at all: its network lists a constraint group. Quick enough to ask of
        /// every edit.
        /// </summary>
        internal static bool HoldsAny(DxfDatabase database)
        {
            try
            {
                return database.File.HoldsObjects
                    && database.NamedObjectsDictionary.Contains(CadCenterMarks.NetworkKey);
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        #region Parameters

        /// <summary>
        /// Works the expression of every parameter out, each from the others it names, and puts the values in. A parameter with
        /// no expression keeps its value. False, and the values untouched, where an expression cannot be worked out or the
        /// parameters name one another in a ring.
        /// </summary>
        internal static bool Evaluate(CadConstraintSet set, out string error)
        {
            error = null;
            var values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string failure = null;

            double? Resolve(string name)
            {
                if (values.TryGetValue(name, out double done))
                {
                    return done;
                }

                CadParameter parameter = set.Parameter(name);

                if (parameter == null)
                {
                    return null;
                }

                if (!visiting.Add(name))
                {
                    failure = "The parameters " + name + " and others name one another in a ring.";
                    throw new FormatException(failure);
                }

                double value = parameter.Value;

                if (!string.IsNullOrWhiteSpace(parameter.Expression))
                {
                    if (!CadConstraintExpression.TryEvaluate(parameter.Expression, Resolve, out value, out string why))
                    {
                        failure = parameter.Name + ": " + why;
                        throw new FormatException(failure);
                    }
                }

                visiting.Remove(name);
                values[name] = value;
                return value;
            }

            try
            {
                foreach (CadParameter parameter in set.Parameters)
                {
                    Resolve(parameter.Name);
                }
            }
            catch (FormatException exception)
            {
                error = failure ?? exception.Message;
                return false;
            }

            foreach (CadParameter parameter in set.Parameters)
            {
                parameter.Value = values[parameter.Name];
            }

            return true;
        }

        #endregion

        #region Solving

        /// <summary>
        /// Solves a set where the objects stand now. The weights keep what an edit placed (<paramref name="pinned"/> by
        /// handle, or <paramref name="pinnedVars"/> for the specific variables that moved on an edited handle) where it is,
        /// the unmoved variables of an edited handle or the first-picked <paramref name="anchor"/> next, and each line's
        /// start (or picked end in <paramref name="pivotVars"/>) over its other end.
        /// </summary>
        internal static CadSolveResult Solve(
            Work work,
            ISet<string> pinned,
            string anchor,
            IReadOnlyDictionary<string, HashSet<int>> pinnedVars = null,
            IReadOnlyDictionary<string, HashSet<int>> pivotVars = null,
            IReadOnlyList<KeyValuePair<CadRef, double>> keepLengths = null,
            bool mild = false,
            ISet<string> keepRadii = null,
            CadKeep keep = CadKeep.Arcs,
            ISet<string> edited = null,
            ISet<string> turning = null
        )
        {
            using CadProgressMeter meter = LongSolve(work);
            Func<string, double?> parameter = name =>
            {
                CadParameter p = work.Set.Parameter(name);
                return p == null ? (double?)null : p.Value;
            };

            CadConstraintSolver.Weighter weight = (handle, index) =>
            {
                if (pinnedVars != null && pinnedVars.TryGetValue(handle, out HashSet<int> moved))
                {
                    double held = moved.Contains(index) ? Pinned : Anchored;

                    if (!moved.Contains(index) && work.GivesWay != null && work.GivesWay.Contains(handle))
                    {
                        held = Yielding;
                    }

                    // Of a line placed anew the end still stands before the objects no edit touched, but not so firmly that
                    // the rounding of its solve counts as giving it up.
                    if (index >= 2 && work.PlacedByStart != null && work.PlacedByStart.Contains(handle))
                    {
                        held = PlacedEnd;
                    }

                    return mild ? Math.Pow(held, Mild) : held;
                }

                double w = 1.0;
                CadShape shape = work.Shapes[handle];

                if (pivotVars != null && pivotVars.TryGetValue(handle, out HashSet<int> pivot))
                {
                    if (pivot.Contains(index))
                    {
                        w *= Start;
                    }
                }
                else if (shape.Kind == CadShapeKind.Line && index < 2)
                {
                    w *= Start;
                }
                else if (shape.Kind == CadShapeKind.Arc && index < 5)
                {
                    w *= Start;
                }
                else if (shape.Kind == CadShapeKind.Ellipse && (index < 2 || index == 4 || index == 5 || index == 6))
                {
                    w *= Start;
                }
                else if (shape.Kind == CadShapeKind.Text && index < 2)
                {
                    w *= Start;
                }

                if (pinned != null && pinned.Contains(handle))
                {
                    w *= Pinned;
                }
                else if (anchor != null && string.Equals(anchor, handle, StringComparison.OrdinalIgnoreCase))
                {
                    w *= Anchored;
                }

                // The radius of a circle or an arc, its third number, stands where the centre can give way instead.
                if (index == 2 && keepRadii != null && keepRadii.Contains(handle))
                {
                    w *= Radius;
                }

                return mild ? Math.Pow(w, Mild) : w;
            };

            return CadConstraintSolver.Solve(
                work.Set,
                work.Shapes,
                parameter,
                weight,
                keepLengths,
                // A line an edit placed stays where it was put.
                turnLoneAngles: (pinned == null || pinned.Count == 0) && pinnedVars == null,
                placed: pinned == null && pinnedVars == null
                    ? null
                    : new HashSet<string>(
                        (pinned ?? Enumerable.Empty<string>()).Concat(
                            pinnedVars?.Where(p => p.Value.Count > 0).Select(p => p.Key) ?? Enumerable.Empty<string>()
                        ),
                        StringComparer.OrdinalIgnoreCase
                    ),
                keep: keep,
                edited: edited,
                locked: work.Locked,
                heldNumbers: work.Held,
                turning: turning,
                // No edit placed anything and no constraint is being put on: a value made or changed. Measured in AutoCAD 2021
                // in model space only, so the constraints of a block definition are solved as before.
                dimensioned: work.Space.Block.IsLayout
                    && pinned == null
                    && pinnedVars == null
                    && pivotVars == null
                    && keepLengths == null
                    && keepRadii == null
                    && !mild
            );
        }

        // The constraints from which a solve is a long work: the panel shows it, and Esc stops it.
        private const int LongSolveFrom = 50;

        // The meter of the solve of many constraints, made the current one of the thread so that the solver asks it whether
        // Esc went down; null where the figure is small, or a meter hears for the work already.
        private static CadProgressMeter LongSolve(Work work)
        {
            if (
                CadProgressMeter.Current != null
                || work.Set.Geometric.Count + work.Set.Dimensional.Count < LongSolveFrom
            )
            {
                return null;
            }

            CadProgress progress = work.Document.ProgressOf?.Invoke() ?? new CadProgress();
            return progress.Start("Solving constraints", null, true).MakeCurrent();
        }

        /// <summary>
        /// The place a Fix constraint holds from where <paramref name="shape"/> stands now: (x, y) for a point,
        /// (px, py, dx, dy) with unit direction for a line or polyline segment, or (cx, cy, r) for a circle or arc;
        /// null where the reference does not fit the shape.
        /// </summary>
        internal static double[] FixPlace(CadShape shape, CadRef reference)
        {
            if (shape == null || reference == null)
            {
                return null;
            }

            if (reference.IsPoint)
            {
                GeoPoint2? p = CadConstraintShapes.PointOf(shape, reference);
                return p.HasValue ? new[] { p.Value.X, p.Value.Y } : null;
            }

            shape = shape.RoundOf(reference);

            if (shape.Kind == CadShapeKind.Line || shape.Kind == CadShapeKind.Polyline)
            {
                GeoPoint2? p = CadConstraintShapes.PointOf(shape, reference.Of(CadPart.Start));
                GeoPoint2? q = CadConstraintShapes.PointOf(shape, reference.Of(CadPart.End));

                if (!p.HasValue || !q.HasValue)
                {
                    return null;
                }

                double dx = q.Value.X - p.Value.X;
                double dy = q.Value.Y - p.Value.Y;
                double len = Math.Sqrt(dx * dx + dy * dy);

                if (len < 1E-12)
                {
                    return null;
                }

                return new[] { p.Value.X, p.Value.Y, dx / len, dy / len };
            }

            if (shape.Kind == CadShapeKind.Circle || shape.Kind == CadShapeKind.Arc)
            {
                return new[] { shape.Values[0], shape.Values[1], shape.Values[2] };
            }

            // An ellipse is held whole: centre, the end of its major axis and its ratio.
            if (shape.Kind == CadShapeKind.Ellipse)
            {
                return (double[])shape.Values.Clone();
            }

            return null;
        }

        /// <summary>The first variable index (x, followed by y) of an end of a line or polyline segment, or -1 if none.</summary>
        internal static int EndIndex(CadShape shape, int segment, CadPart end)
        {
            if (shape == null || (end != CadPart.Start && end != CadPart.End))
            {
                return -1;
            }

            if (shape.Kind == CadShapeKind.Line)
            {
                return end == CadPart.Start ? 0 : 2;
            }

            if (shape.Kind == CadShapeKind.Polyline && segment >= 0 && segment < shape.Segments)
            {
                int vertex = end == CadPart.Start ? segment : (segment + 1) % shape.Vertices;
                return 2 * vertex;
            }

            return -1;
        }

        /// <summary>
        /// The records of the objects a solution moves, as planned changes for <see cref="CadDocument.ApplyEdit"/>; none where
        /// it moves nothing.
        /// </summary>
        internal static List<CadEditRecord> Moves(Work work, CadSolveResult result)
        {
            var records = new List<CadEditRecord>();

            foreach (KeyValuePair<string, double[]> pair in result.Values)
            {
                if (CadConstraintShapes.Differ(work.Shapes[pair.Key].Values, pair.Value))
                {
                    records.Add(new CadEditRecord(CadEditRecordKind.Reshaped, pair.Key, OwnProperty));
                }
            }

            records.AddRange(DimensionRecords(work));
            return records;
        }

        /// <summary>The records of the dimensions of the dimensional constraints, which are drawn again whenever a number changes.</summary>
        internal static List<CadEditRecord> DimensionRecords(Work work)
        {
            var records = new List<CadEditRecord>();

            foreach (CadDimConstraint constraint in work.Set.Dimensional)
            {
                if (constraint.DimensionHandle != null && work.Entity(constraint.DimensionHandle) != null)
                {
                    records.Add(new CadEditRecord(CadEditRecordKind.Reshaped, constraint.DimensionHandle, OwnProperty));
                }
            }

            return records;
        }

        /// <summary>
        /// Puts a solution into the drawing: the objects it moves written, the dimensions that show constraints drawn again, the
        /// set written into the network, unless <paramref name="write"/> is false: the caller writes it in the same step.
        /// </summary>
        internal static void Commit(Work work, CadSolveResult result, ISet<string> edited = null, bool write = true)
        {
            if (result != null)
            {
                foreach (KeyValuePair<string, double[]> pair in result.Values)
                {
                    CadShape before = work.Shapes[pair.Key];

                    if (CadConstraintShapes.Differ(before.Values, pair.Value))
                    {
                        CadConstraintShapes.Apply(work.Entity(pair.Key), before, pair.Value);
                        work.Shapes[pair.Key] = before.WithValues(pair.Value);
                    }
                }
            }

            // Only what the solution changed is drawn again: 200 dimensions drawn anew for each new constraint took 100 ms.
            RefreshDimensions(work, true, edited);

            if (write)
            {
                Write(work);
            }
        }

        /// <summary>Writes the set into the drawing, with the shapes the work holds.</summary>
        internal static void Write(Work work)
        {
            CadConstraintStore.Write(
                work.Document.Database,
                work.Space.Block,
                work.Set,
                work.Shapes,
                h => work.Own != null ? work.Entity(h) : work.Document.FindEntity(h),
                work.Document.TextWidth
            );
        }

        /// <summary>
        /// Draws the dimension of each dimensional constraint again from the numbers the work holds now; with
        /// <paramref name="onlyChanged"/> only those whose points or words come out otherwise than they are, and those the
        /// <paramref name="edited"/> handles name: an edit that turned a dimension with its object left its picture turned.
        /// </summary>
        internal static void RefreshDimensions(Work work, bool onlyChanged = false, ISet<string> edited = null)
        {
            foreach (CadDimConstraint constraint in work.Set.Dimensional)
            {
                if (constraint.IsReference)
                {
                    CadParameter parameter = work.Set.Parameter(constraint.Name);

                    if (parameter != null)
                    {
                        parameter.Value = CadCommands.Measured(work, constraint.Kind, constraint.Refs, out _);

                        // An angle is read in the sector it was read in.
                        if (constraint.Kind == CadDimKind.Angular && constraint.Direction != 1)
                        {
                            parameter.Value = CadDimConstraint.InSector(parameter.Value, constraint.Direction);
                        }
                    }
                }

                if (constraint.DimensionHandle == null)
                {
                    continue;
                }

                if (work.Entity(constraint.DimensionHandle) is DxfDimension dimension)
                {
                    CadCommands.RefreshConstraintDimension(
                        work,
                        constraint,
                        dimension,
                        onlyChanged && edited?.Contains(constraint.DimensionHandle) != true
                    );
                }
            }
        }

        /// <summary>
        /// Changes CONSTRAINTNAMEFORMAT and refreshes every existing dimensional constraint in one undo step,
        /// marking the document modified when any constraint dimension changes.
        /// </summary>
        internal static void SetNameFormat(CadDocument document, int value, CadCommandContext context = null)
        {
            if (document == null)
            {
                return;
            }

            int old = document.ConstraintSettings.NameFormat;
            bool useCommandGroup = context != null && context.Session.IsRunning;

            if (useCommandGroup)
            {
                context.OpenUndoStep();
            }
            else
            {
                document.BeginGroup("CONSTRAINTNAMEFORMAT");
            }

            try
            {
                if (old != value)
                {
                    string oldText = old.ToString(CultureInfo.InvariantCulture);
                    string newText = value.ToString(CultureInfo.InvariantCulture);
                    bool applied = false;
                    document.RecordSetting(
                        context?.Command?.Name ?? "CONSTRAINTNAMEFORMAT",
                        "CONSTRAINTNAMEFORMAT",
                        () => applied ? newText : oldText,
                        () =>
                        {
                            applied = true;
                            document.ConstraintSettings.NameFormat = value;
                        },
                        (doc, forward) => doc.ConstraintSettings.NameFormat = forward ? value : old,
                        false,
                        true,
                        true,
                        false
                    );
                }

                RefreshNameFormat(document, value);
            }
            finally
            {
                if (!useCommandGroup)
                {
                    document.EndGroup();
                }
            }
        }

        /// <summary>
        /// Updates every existing dimensional constraint in the drawing to display using <paramref name="format"/>
        /// (AutoCAD's CONSTRAINTNAMEFORMAT: 0 name, 1 value, 2 name and expression) inside an edit so it is recorded
        /// for undo and marks the drawing modified.
        /// </summary>
        internal static void RefreshNameFormat(CadDocument document, int format)
        {
            if (document == null || !HoldsAny(document.Database))
            {
                return;
            }

            var works = new List<Work>();
            var planned = new List<CadEditRecord>();

            foreach (CadSpace space in document.AllSpaces)
            {
                if (CadConstraintStore.NetworkOf(space.Block) == null)
                {
                    continue;
                }

                Work work = Open(document, space);

                if (work.Set.BlockParameters)
                {
                    continue;
                }

                bool anyInSpace = false;

                foreach (CadDimConstraint constraint in work.Set.Dimensional)
                {
                    if (constraint.NameFormat == format)
                    {
                        continue;
                    }

                    anyInSpace = true;

                    if (constraint.DimensionHandle != null && work.Entity(constraint.DimensionHandle) != null)
                    {
                        planned.Add(
                            new CadEditRecord(
                                CadEditRecordKind.PropertyChanged,
                                constraint.DimensionHandle,
                                OwnProperty
                            )
                            {
                                Space = space.Name,
                            }
                        );
                    }
                }

                if (anyInSpace)
                {
                    works.Add(work);
                }
            }

            if (works.Count == 0)
            {
                return;
            }

            if (planned.Count == 0)
            {
                planned.Add(
                    new CadEditRecord(
                        CadEditRecordKind.SettingChanged,
                        null,
                        "CONSTRAINTNAMEFORMAT",
                        null,
                        format.ToString(CultureInfo.InvariantCulture)
                    )
                );
            }

            document.ApplyEdit("CONSTRAINTNAMEFORMAT", planned, s =>
            {
                foreach (Work work in works)
                {
                    foreach (CadDimConstraint constraint in work.Set.Dimensional)
                    {
                        constraint.NameFormat = format;
                    }

                    RefreshDimensions(work);
                    Write(work);
                }
            });
        }

        /// <summary>
        /// The drawing's units and precisions that the words of a constraint are written in: AutoCAD 2021 writes them all again
        /// when one of these changes, with DIMZIN as it then is, and leaves them when DIMZIN alone changes.
        /// </summary>
        internal static (int, int, int, int) WordUnits(DxfDatabase database) =>
            (database.Lunits, database.Luprec, database.Aunits, database.Auprec);

        /// <summary>
        /// Writes the words of the dimensional constraints of every space again after a change of <see cref="WordUnits"/>, in the
        /// edit that changed them: d1=50.5000 at LUPREC 4 is d1=50.50 at 2. Returns the records of the dimensions written.
        /// </summary>
        internal static List<CadEditRecord> Restate(CadDocument document)
        {
            var written = new List<CadEditRecord>();

            if (!HoldsAny(document.Database))
            {
                return written;
            }

            foreach (CadSpace space in document.AllSpaces)
            {
                if (CadConstraintStore.NetworkOf(space.Block) == null)
                {
                    continue;
                }

                Work work = Open(document, space);

                if (work.Set.BlockParameters)
                {
                    continue;
                }

                RefreshDimensions(work);

                foreach (CadDimConstraint constraint in work.Set.Dimensional)
                {
                    if (constraint.DimensionHandle != null && work.Entity(constraint.DimensionHandle) != null)
                    {
                        written.Add(
                            new CadEditRecord(
                                CadEditRecordKind.PropertyChanged,
                                constraint.DimensionHandle,
                                OwnProperty
                            )
                            {
                                Space = space.Name,
                            }
                        );
                    }
                }
            }

            return written;
        }

        /// <summary>
        /// Duplicates geometric and dimensional constraints onto entities produced by COPY or MIRROR according to
        /// <see cref="CadConstraintSettings.CopyMode"/> (AutoCAD's PARAMETERCOPYMODE: 0 none, 1..4 copy dimensional
        /// constraints with fresh parameter names and remapped references).
        /// </summary>
        internal static void TieCopies(CadEditScope s, Dictionary<string, DxfEntity> copies, GeoTransform3 transform)
        {
            if (
                s == null
                || copies == null
                || copies.Count == 0
                || s.Document.ConstraintSettings.CopyMode == 0
                || !HoldsAny(s.Database)
            )
            {
                return;
            }

            var addedByHandle = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfEntity copy in copies.Values)
            {
                if (!string.IsNullOrEmpty(copy.Handle))
                {
                    addedByHandle[copy.Handle] = copy;
                }
            }

            foreach (CadSpace space in s.Document.AllSpaces)
            {
                if (CadConstraintStore.NetworkOf(space.Block) == null)
                {
                    continue;
                }

                Work work = Open(s.Document, space);

                // The copies of a block's measured geometry are free, as AutoCAD's: the library writes that network.
                if (work.Set.IsEmpty || work.Set.BlockParameters)
                {
                    continue;
                }

                bool copiedAny = false;
                var newGeometric = new List<CadGeoConstraint>();

                foreach (CadGeoConstraint geo in work.Set.Geometric)
                {
                    if (!AllCopied(geo.Refs, copies))
                    {
                        continue;
                    }

                    var refs = MapRefs(geo.Refs, copies, work);
                    var clone = new CadGeoConstraint(geo.Kind, refs) { Side = geo.Side };

                    // A copy turned or mirrored off the level takes no GCHORIZONTAL with it, nor off the upright GCVERTICAL,
                    // as AutoCAD 2021.
                    if (
                        (geo.Kind == CadGeoKind.Horizontal || geo.Kind == CadGeoKind.Vertical)
                        && !CadConstraintSolver.Meets(work.Set, work.Shapes, clone, null, 0.0)
                    )
                    {
                        continue;
                    }

                    newGeometric.Add(clone);
                }

                var matched = new List<(CadDimConstraint Source, CadParameter OldParam)>();

                foreach (CadDimConstraint dim in work.Set.Dimensional)
                {
                    if (!AllCopied(dim.Refs, copies))
                    {
                        continue;
                    }

                    CadParameter oldParam = work.Set.Parameter(dim.Name);

                    // A copy takes DCHORIZONTAL or DCVERTICAL only where it still measures the value along that axis, as
                    // AutoCAD 2021: a level line 80 long rotated 90 degrees as a copy gets none.
                    if (
                        oldParam != null
                        && (dim.Kind == CadDimKind.Horizontal || dim.Kind == CadDimKind.Vertical)
                        && !StillMeasured(work, dim, MapRefs(dim.Refs, copies, work), oldParam.Value)
                    )
                    {
                        continue;
                    }

                    if (oldParam != null)
                    {
                        matched.Add((dim, oldParam));
                    }
                }

                // AutoCAD 2021 allocates copied parameter names in reverse order (copying d1=10 and d2=d1+ucp gives
                // d4=10 and d3=d4+ucp) while listing the new parameters in the source constraints' order.
                var allocated = new CadParameter[matched.Count];
                var renamed = new List<KeyValuePair<string, string>>(matched.Count);
                int beforeCount = work.Set.Parameters.Count;

                for (int i = matched.Count - 1; i >= 0; i--)
                {
                    (CadDimConstraint dim, CadParameter oldParam) = matched[i];
                    string newName = work.Set.NextName(CadDimConstraint.PrefixOf(dim.Kind));
                    var newParam = new CadParameter(newName, oldParam.Expression, oldParam.Value, false);
                    work.Set.Parameters.Add(newParam);
                    allocated[i] = newParam;
                    renamed.Add(new KeyValuePair<string, string>(oldParam.Name, newName));
                }

                if (matched.Count > 1)
                {
                    work.Set.Parameters.RemoveRange(beforeCount, matched.Count);
                    work.Set.Parameters.AddRange(allocated);
                }

                foreach (CadGeoConstraint geo in newGeometric)
                {
                    work.Set.Geometric.Add(geo);
                    s.Document.ConstraintBars.Added(geo);
                    copiedAny = true;
                }

                for (int i = 0; i < matched.Count; i++)
                {
                    (CadDimConstraint source, CadParameter oldParam) = matched[i];
                    CadParameter newParam = allocated[i];

                    if (!string.IsNullOrEmpty(oldParam.Expression))
                    {
                        string rewritten = oldParam.Expression;

                        foreach (KeyValuePair<string, string> pair in renamed)
                        {
                            rewritten = CadParameters.Renamed(rewritten, pair.Key, pair.Value);
                        }

                        newParam.Expression = rewritten;
                    }

                    List<CadRef> refs = MapRefs(source.Refs, copies, work);
                    var clonedDim = new CadDimConstraint(source.Kind, refs, newParam.Name)
                    {
                        Direction = source.Direction,
                        Dynamic = source.Dynamic,
                        NameFormat = source.NameFormat,
                        IsReference = source.IsReference,
                    };

                    if (
                        source.DimensionHandle != null
                        && copies.TryGetValue(source.DimensionHandle, out DxfEntity copiedDimEntity)
                        && copiedDimEntity is DxfDimension existingCopiedDim
                    )
                    {
                        clonedDim.DimensionHandle = existingCopiedDim.Handle;
                    }
                    else
                    {
                        DxfDimension sourceDim =
                            source.DimensionHandle != null ? work.Entity(source.DimensionHandle) as DxfDimension : null;
                        GeoPoint2 location = TransformDimensionLocation(work, clonedDim, sourceDim, transform);
                        string handle = CadCommands.AddConstraintDimension(
                            s,
                            space,
                            work,
                            clonedDim,
                            newParam.Value,
                            location,
                            sourceDim?.DimensionStyle
                        );
                        clonedDim.DimensionHandle = handle;

                        foreach (DxfEntity e in space.Block)
                        {
                            if (string.Equals(e.Handle, handle, StringComparison.OrdinalIgnoreCase))
                            {
                                addedByHandle[handle] = e;
                                break;
                            }
                        }
                    }

                    work.Set.Dimensional.Add(clonedDim);
                    copiedAny = true;
                }

                if (!copiedAny)
                {
                    continue;
                }

                Evaluate(work.Set, out _);

                foreach (CadDimConstraint constraint in work.Set.Dimensional)
                {
                    if (constraint.DimensionHandle == null)
                    {
                        continue;
                    }

                    DxfEntity dimEnt = addedByHandle.TryGetValue(constraint.DimensionHandle, out DxfEntity addedDim)
                        ? addedDim
                        : work.Entity(constraint.DimensionHandle);

                    if (dimEnt is DxfDimension dimension)
                    {
                        CadCommands.RefreshConstraintDimension(work, constraint, dimension);
                    }
                }

                CadConstraintStore.Write(
                    work.Document.Database,
                    work.Space.Block,
                    work.Set,
                    work.Shapes,
                    h => addedByHandle.TryGetValue(h, out DxfEntity e) ? e : work.Document.FindEntity(h),
                    work.Document.TextWidth
                );
            }
        }

        // Whether the points of a copy stand as far apart along the axis of a distance as its value.
        private static bool StillMeasured(Work work, CadDimConstraint dim, List<CadRef> refs, double value)
        {
            if (
                refs.Count != 2
                || !(CadConstraintShapes.PointOf(work.Shapes[refs[0].Handle], refs[0]) is GeoPoint2 p)
                || !(CadConstraintShapes.PointOf(work.Shapes[refs[1].Handle], refs[1]) is GeoPoint2 q)
            )
            {
                return true;
            }

            double apart = dim.Kind == CadDimKind.Horizontal ? q.X - p.X : q.Y - p.Y;
            return !CadConstraintShapes.Differs(Math.Abs(apart), Math.Abs(value));
        }

        private static bool AllCopied(List<CadRef> refs, Dictionary<string, DxfEntity> copies)
        {
            if (refs == null || refs.Count == 0)
            {
                return false;
            }

            foreach (CadRef r in refs)
            {
                if (!copies.ContainsKey(r.Handle))
                {
                    return false;
                }
            }

            return true;
        }

        private static List<CadRef> MapRefs(List<CadRef> refs, Dictionary<string, DxfEntity> copies, Work work)
        {
            var mapped = new List<CadRef>(refs.Count);

            foreach (CadRef r in refs)
            {
                DxfEntity copy = copies[r.Handle];
                CadShape shape = CadConstraintShapes.Of(copy);

                if (shape != null)
                {
                    work.Shapes[copy.Handle] = shape;
                }

                mapped.Add(new CadRef(copy.Handle, r.Segment, r.Part));
            }

            return mapped;
        }

        private static GeoPoint2 TransformDimensionLocation(
            Work work,
            CadDimConstraint constraint,
            DxfDimension sourceDim,
            GeoTransform3 transform
        )
        {
            GeoPoint3 anchor;

            switch (sourceDim)
            {
                case DxfRotatedDimension rotated:
                    anchor = rotated.DimLinePoint;
                    break;
                case DxfAlignedDimension aligned:
                    anchor = aligned.DimLinePoint;
                    break;
                case DxfLineAngularDimension2 angular:
                    anchor = angular.ArcPoint;
                    break;
                case DxfPoint3AngularDimension three:
                    anchor = three.ArcPoint;
                    break;
                case DxfRadialDimension radial:
                    anchor = radial.ChordPoint;
                    break;
                case DxfDiametricDimension diametric:
                    anchor = diametric.ChordPoint;
                    break;
                default:
                    GeoPoint2? p = CadConstraintShapes.PointOf(
                        work.Shapes[constraint.Refs[0].Handle],
                        constraint.Refs[0]
                    );
                    return p ?? default;
            }

            GeoPoint3 moved = transform.Transform(anchor);
            return new GeoPoint2(moved.X, moved.Y);
        }

        #endregion

        #region Edits

        /// <summary>
        /// Follows an edit, as the other associations do (<see cref="CadDocument.ApplyEdit"/> calls it after the edit is made):
        /// each space whose constraints tie an object the edit changed is solved again with what the edit placed held, the
        /// other objects moved to meet the constraints; an object erased takes the constraints on it with it, the dimensions
        /// of the dimensional ones too. Where no place meets the constraints the edit is taken back, with
        /// <see cref="CannotSatisfy"/>. Returns the records of the objects moved, for the edit's step.
        /// </summary>
        internal static List<CadEditRecord> Follow(
            CadDocument document,
            IReadOnlyList<CadEditRecord> planned,
            IReadOnlyList<CadEditRecord> made,
            List<string> notices,
            ref int removed
        )
        {
            var followed = new List<CadEditRecord>();

            if (!HoldsAny(document.Database))
            {
                return followed;
            }

            var edited = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var erased = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            // Those of the edited the edit may have given another shape, and not only moved, turned or scaled.
            var reshaped = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            // Those cut or run on, and those moved, turned, scaled or mirrored as a whole.
            var cut = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var whole = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var scaled = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var mirrored = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (IReadOnlyList<CadEditRecord> records in new[] { planned, made })
            {
                foreach (CadEditRecord record in records)
                {
                    if (record.Handle == null)
                    {
                        continue;
                    }

                    switch (record.Kind)
                    {
                        case CadEditRecordKind.Transformed:
                        case CadEditRecordKind.Reshaped:
                            if (record.Property != OwnProperty)
                            {
                                edited.Add(record.Handle);

                                if (record.Kind == CadEditRecordKind.Reshaped)
                                {
                                    reshaped.Add(record.Handle);

                                    if (Cuts(record.Property))
                                    {
                                        cut.Add(record.Handle);
                                    }
                                }
                                else
                                {
                                    whole.Add(record.Handle);

                                    if (record.Property == "Scale")
                                    {
                                        scaled.Add(record.Handle);
                                    }
                                    else if (record.Property == "Mirror")
                                    {
                                        mirrored.Add(record.Handle);
                                    }
                                }
                            }

                            break;
                        case CadEditRecordKind.PropertyChanged:
                            if (record.Property != OwnProperty && IsGeometry(record.Property))
                            {
                                edited.Add(record.Handle);
                                reshaped.Add(record.Handle);
                            }

                            break;
                        case CadEditRecordKind.Erased:
                            if (!record.LeavesConstraints)
                            {
                                erased.Add(record.Handle);
                            }

                            break;
                    }
                }
            }

            if (edited.Count == 0 && erased.Count == 0)
            {
                return followed;
            }

            DxfFile file = document.Database.File;
            var networks = new SortedSet<string>(StringComparer.Ordinal);

            foreach (string handle in new SortedSet<string>(edited, StringComparer.OrdinalIgnoreCase))
            {
                CollectNetworks(document, file, handle, networks);
            }

            foreach (string handle in erased)
            {
                CollectNetworks(document, file, handle, networks);
            }

            foreach (string network in networks)
            {
                foreach (CadSpace space in document.AllSpaces)
                {
                    DxfItem held = CadConstraintStore.NetworkOf(space.Block);

                    if (held == null || !string.Equals(held.Handle, network, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    removed += FollowSpace(
                        document,
                        space,
                        edited,
                        erased,
                        followed,
                        notices,
                        null,
                        reshaped,
                        cut,
                        scaled,
                        mirrored
                    );
                }
            }

            return followed;
        }

        private static bool IsGeometry(string property)
        {
            switch (property)
            {
                case "Start X":
                case "Start Y":
                case "Start Z":
                case "End X":
                case "End Y":
                case "End Z":
                case "Center X":
                case "Center Y":
                case "Center Z":
                case "Radius":
                case "Diameter":
                case "Circumference":
                case "Start angle":
                case "End angle":
                case "Vertex X":
                case "Vertex Y":
                case "Elevation":
                case "Closed":
                case "Length":
                case "Angle":
                    return true;
                default:
                    return property != null
                        && (
                            property.IndexOf("X", StringComparison.Ordinal) >= 0
                            || property.IndexOf("Y", StringComparison.Ordinal) >= 0
                            || property.IndexOf("Radius", StringComparison.Ordinal) >= 0
                        );
            }
        }

        private static void CollectNetworks(
            CadDocument document,
            DxfFile file,
            string handle,
            SortedSet<string> networks
        )
        {
            DxfEntity entity = document.FindKept(handle);

            if (entity == null)
            {
                return;
            }

            foreach (string reactor in entity.GetPersistentReactorIds())
            {
                DxfItem dependency = file.ObjectItem(reactor);

                if (dependency == null || dependency.IsRemoved)
                {
                    continue;
                }

                DxfItem owner = file.ObjectItem(file.OwnerOf(dependency) ?? string.Empty);

                if (owner != null && !owner.IsRemoved && owner.Type == "ACDBASSOC2DCONSTRAINTGROUP")
                {
                    DxfItem network = file.ObjectItem(file.OwnerOf(owner) ?? string.Empty);

                    if (network != null)
                    {
                        networks.Add(network.Handle);
                    }
                }
            }
        }

        private static int FollowSpace(
            CadDocument document,
            CadSpace space,
            ISet<string> edited,
            ISet<string> erased,
            List<CadEditRecord> followed,
            List<string> notices,
            IReadOnlyDictionary<string, DxfEntity> own = null,
            ISet<string> reshaped = null,
            ISet<string> cut = null,
            ISet<string> scaled = null,
            ISet<string> mirrored = null
        )
        {
            Work work = Open(document, space, true, own);

            // The last parameter of a block gone with what it measured, the network is this writer's to write again.
            if (work.Set.BlockParameters && DropMeasured(work, erased, notices))
            {
                work = Open(document, space, true, own);
            }

            if (work.Set.BlockParameters)
            {
                FollowBlock(work, edited, erased, followed);
                return 0;
            }

            if (work.Set.Refusal != null || work.Set.IsEmpty)
            {
                return 0;
            }

            // An object the edit took out of the plane of its constraints loses them as one erased does: AutoCAD 2021 keeps
            // none of a line moved to z = 5, nor gives them back where it is moved down again.
            if (work.Set.LeftPlane.Any(edited.Contains))
            {
                erased = new SortedSet<string>(
                    erased.Concat(work.Set.LeftPlane.Where(edited.Contains)),
                    StringComparer.OrdinalIgnoreCase
                );
            }

            // An object the presenter does not work out, which the edit did not reshape, was one already (a polyline with arcs
            // AutoCAD 2021 constrained): the network stays as it was read, where writing it again would lose what it holds. An
            // object of it erased is still followed below.
            if (
                reshaped != null
                && !work.Set.Handles().Any(erased.Contains)
                && work.Set.Handles().Any(h => !reshaped.Contains(h) && work.Entity(h) != null && !work.Take(h))
            )
            {
                return 0;
            }

            // AutoCAD 2021 takes every constraint off a polyline a constrained arc segment of which the edit straightened.
            bool taken = false;
            int dropped = 0;

            foreach (string handle in edited.Where(work.Set.Straightened.Contains))
            {
                taken |= RemoveOn(work, handle, followed);
            }

            // A constraint on an arc segment of a polyline cannot be worked out nor written again: the network stays as it
            // was read, unless what is erased takes every such constraint with it.
            bool OnArc(CadRef r) => r.Segment < 0 && work.Set.ArcSegments.Contains(r.Handle);
            bool Stays(IReadOnlyList<CadRef> refs) => refs.Any(OnArc) && !refs.Any(r => erased.Contains(r.Handle));

            if (
                work.Set.ArcSegments.Count > 0
                && (work.Set.Geometric.Any(g => Stays(g.Refs)) || work.Set.Dimensional.Any(d => Stays(d.Refs)))
            )
            {
                // AutoCAD 2021 solves these: said where the edit took one of their objects, as they may no longer be met.
                if (work.Set.Handles().Any(h => edited.Contains(h) || erased.Contains(h)))
                {
                    notices?.Add(
                        "The constraints here hold an arc segment of a polyline, which the presenter does not work out; "
                            + "they were left as they were."
                    );
                }

                return dropped;
            }

            // An object erased takes its constraints with it, and the dimensions of the dimensional ones; the command line
            // says how many went, as AutoCAD 2021's does.
            int held = work.Set.Geometric.Count + work.Set.Dimensional.Count;

            foreach (string handle in erased)
            {
                taken |= RemoveOn(work, handle, followed);
            }

            dropped = held - work.Set.Geometric.Count - work.Set.Dimensional.Count;

            if (cut != null)
            {
                dropped += DropCut(work, cut, followed);
                taken |= dropped > 0;
            }

            if (mirrored != null && mirrored.Count > 0)
            {
                int broken = DropBroken(work, mirrored, followed);
                dropped += broken;
                taken |= broken > 0;
            }

            using CadProgressMeter meter = LongSolve(work);
            var mine = new HashSet<string>(work.Set.Handles(), StringComparer.OrdinalIgnoreCase);
            var editedMine = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string handle in edited)
            {
                if (mine.Contains(handle))
                {
                    editedMine.Add(handle);
                }
            }

            if (editedMine.Count == 0 && !taken)
            {
                return dropped;
            }

            foreach (string handle in work.Set.Handles())
            {
                if (!work.Take(handle))
                {
                    // An object that is no longer one constraints can be tied to (it was made an arc segment): its constraints go.
                    taken |= RemoveOn(work, handle, followed);
                }
            }

            taken |= RemoveMissingSegments(work, followed);

            if (work.Set.IsEmpty)
            {
                Write(work);

                // AutoCAD drops a block's network of no action as it reads it, and then reports the dictionary that names it.
                if (!space.Block.IsLayout)
                {
                    DxfBlockConstraints.Release(space.Block);
                    CadDynamicBlockMaker.DropGraph(space.Block);
                }

                return dropped;
            }

            // The solve starts with the fixed objects the edit took off what is fixed where they were; the records are told from
            // the shapes the edit left, so that putting them back is written too.
            Dictionary<string, CadShape> asEdited = PutFixedBack(work, editedMine);

            if (scaled != null)
            {
                RestoreSizes(work, scaled, editedMine, asEdited);
            }

            CadSolveResult result;

            try
            {
                result = SolveBesideFixed(work, editedMine, asEdited);
            }
            catch (OperationCanceledException) when (meter != null)
            {
                document.SolveStopped = true;
                throw;
            }
            finally
            {
                foreach (KeyValuePair<string, CadShape> pair in asEdited)
                {
                    work.Shapes[pair.Key] = pair.Value;
                }
            }

            foreach (CadEditRecord record in Moves(work, result))
            {
                if (!editedMine.Contains(record.Handle))
                {
                    followed.Add(
                        new CadEditRecord(CadEditRecordKind.Reshaped, record.Handle, OwnProperty) { Space = space.Name }
                    );
                }
            }

            Commit(work, result, edited);

            return dropped;
        }

        // MIRROR with its source erased moves nothing else in AutoCAD 2021: a constraint the mirrored object still meets
        // stays, its direction, sector or side turned over where that is what meets it, and any other goes. Gives how many
        // went.
        private static int DropBroken(Work work, ISet<string> mirrored, List<CadEditRecord> followed)
        {
            bool Touched(List<CadRef> refs) =>
                refs.Exists(r => mirrored.Contains(r.Handle)) && refs.TrueForAll(r => work.Take(r.Handle));
            int dropped = 0;

            for (int i = work.Set.Geometric.Count - 1; i >= 0; i--)
            {
                CadGeoConstraint g = work.Set.Geometric[i];

                if (!Touched(g.Refs) || CadConstraintSolver.Meets(work.Set, work.Shapes, g, null, 0.0))
                {
                    continue;
                }

                if (g.Kind == CadGeoKind.Tangent && g.Side != 0)
                {
                    g.Side = -g.Side;

                    if (CadConstraintSolver.Meets(work.Set, work.Shapes, g, null, 0.0))
                    {
                        continue;
                    }
                }

                work.Set.Geometric.RemoveAt(i);
                dropped++;
            }

            for (int i = work.Set.Dimensional.Count - 1; i >= 0; i--)
            {
                CadDimConstraint d = work.Set.Dimensional[i];

                if (d.IsReference || !Touched(d.Refs) || !(work.Set.Parameter(d.Name) is CadParameter parameter))
                {
                    continue;
                }

                if (CadConstraintSolver.Meets(work.Set, work.Shapes, null, d, parameter.Value))
                {
                    continue;
                }

                d.Direction = -d.Direction;

                if (CadConstraintSolver.Meets(work.Set, work.Shapes, null, d, parameter.Value))
                {
                    continue;
                }

                work.Set.Dimensional.RemoveAt(i);
                EraseDimension(work, d, followed);
                DropParameter(work, d.Name);
                dropped++;
            }

            return dropped;
        }

        // How far, in millimetres, an edited object may come from what GCFIX holds and still be on it: the rounding of an edit.
        private const double OffFix = 1E-6;

        // AutoCAD 2021 lets an edit of an object GCFIX holds whole stand as long as the object is still on what is fixed: a
        // line moved along itself, an arc turned about its centre. One taken off it is put back exactly where it was, both
        // ends of a line, of a polyline the fixed segment's two vertices. Gives back the shapes as the edit left them.
        private static Dictionary<string, CadShape> PutFixedBack(Work work, HashSet<string> editedMine)
        {
            var asEdited = new Dictionary<string, CadShape>(StringComparer.OrdinalIgnoreCase);

            foreach (CadGeoConstraint fix in work.Set.Geometric)
            {
                if (fix.Kind != CadGeoKind.Fix || fix.Refs[0].IsPoint || fix.Place == null)
                {
                    continue;
                }

                CadRef held = fix.Refs[0];

                if (
                    !editedMine.Contains(held.Handle)
                    || !work.Shapes.TryGetValue(held.Handle, out CadShape shape)
                    || !work.Set.Cached.TryGetValue(held.Handle, out Dictionary<int, double> cached)
                    || OnFix(shape, held, fix.Place)
                )
                {
                    continue;
                }

                var values = (double[])shape.Values.Clone();

                foreach (int i in IndicesOf(shape, held.Segment))
                {
                    if (cached.TryGetValue(i, out double was))
                    {
                        values[i] = was;
                    }
                }

                if (!asEdited.ContainsKey(held.Handle))
                {
                    asEdited.Add(held.Handle, shape);
                }

                work.Shapes[held.Handle] = shape.WithValues(values);
            }

            return asEdited;
        }

        // What GCFIX holds whole is its line, circle or arc: AutoCAD 2021 slides its ends along it, or round it, where what
        // was edited can stand just where it was put that way (a line joined to a fixed one moved along it) or where only a
        // point joined to the fixed object could stay otherwise and more would have to give way (a vertical one moved
        // across). Elsewhere the fixed object stays number by number and the point joined to it goes back.
        private static CadSolveResult SolveBesideFixed(
            Work work,
            HashSet<string> editedMine,
            Dictionary<string, CadShape> putBack
        )
        {
            Dictionary<string, SortedSet<int>> held = FixedNumbers(work, editedMine, putBack);

            if (held.Count == 0)
            {
                return SolveEdited(work, editedMine);
            }

            work.Held = held;
            CadSolveResult stood = TrySolveEdited(work, editedMine);
            HashSet<CadRef> joined = JoinedToFixed(work, out List<CadRef> ends);
            Dictionary<string, SortedSet<int>> sliding = Without(work, held, ends);

            bool Stays(CadSolveResult result, HashSet<CadRef> passed) =>
                result.Succeeded && PlacedStay(work, result, editedMine, putBack, passed);

            if (sliding != null && !Stays(stood, null))
            {
                work.Held = sliding;
                bool othersStand = Stays(stood, joined);

                if (!othersStand)
                {
                    // The points joined to what is fixed give way first: they are not held where they were put.
                    CadSolveResult given = TrySolveEdited(work, editedMine, joined);

                    if (Stays(given, joined) || (given.Succeeded && !stood.Succeeded))
                    {
                        return given;
                    }
                }

                // A point put off what is fixed cannot stay where it was put, and a solve that tries takes long over it
                // (16 s in a chain of 150 lines).
                if (Reaches(work, editedMine))
                {
                    CadSolveResult slid = TrySolveEdited(work, editedMine);

                    if (Stays(slid, null) || (slid.Succeeded && !stood.Succeeded))
                    {
                        return slid;
                    }
                }
            }

            return stood.Succeeded ? stood : throw new InvalidOperationException(CannotSatisfy);
        }

        // Whether every point the edit placed on a point of a fixed line or circle is still on that line or circle.
        private static bool Reaches(Work work, HashSet<string> editedMine)
        {
            foreach (CadGeoConstraint fix in work.Set.Geometric)
            {
                if (fix.Kind != CadGeoKind.Fix || fix.Refs[0].IsPoint || fix.Place == null || fix.Place.Length > 4)
                {
                    continue;
                }

                foreach (CadGeoConstraint g in work.Set.Geometric)
                {
                    if (
                        g.Kind != CadGeoKind.Coincident
                        || !g.Refs.All(r => r.IsPoint)
                        || !g.Refs.Exists(r => r.SameObject(fix.Refs[0]))
                    )
                    {
                        continue;
                    }

                    foreach (CadRef r in g.Refs)
                    {
                        if (
                            !editedMine.Contains(r.Handle)
                            || r.SameObject(fix.Refs[0])
                            || !work.Shapes.TryGetValue(r.Handle, out CadShape shape)
                            || !(CadConstraintShapes.PointOf(shape, r) is GeoPoint2 p)
                        )
                        {
                            continue;
                        }

                        double[] at = fix.Place;
                        double off =
                            at.Length == 4
                                ? (p.X - at[0]) * at[3] - (p.Y - at[1]) * at[2]
                                : Math.Sqrt((p.X - at[0]) * (p.X - at[0]) + (p.Y - at[1]) * (p.Y - at[1])) - at[2];

                        if (Math.Abs(off) > OffFix)
                        {
                            return false;
                        }
                    }
                }
            }

            return true;
        }

        // Whether a solution leaves the numbers the edit placed where it put them, those of the points passed over apart.
        private static bool PlacedStay(
            Work work,
            CadSolveResult result,
            HashSet<string> editedMine,
            Dictionary<string, CadShape> putBack,
            HashSet<CadRef> passed
        )
        {
            foreach (string handle in editedMine)
            {
                if (
                    putBack.ContainsKey(handle)
                    || !work.Shapes.TryGetValue(handle, out CadShape shape)
                    || !result.Values.TryGetValue(handle, out double[] values)
                )
                {
                    continue;
                }

                work.Set.Cached.TryGetValue(handle, out Dictionary<int, double> cached);
                IEnumerable<int> placed = MovedIndices(shape, cached)
                    ?? (IEnumerable<int>)Enumerable.Range(0, values.Length);
                var apart = new HashSet<int>();

                foreach (CadRef r in passed ?? Enumerable.Empty<CadRef>())
                {
                    int x = string.Equals(r.Handle, handle, StringComparison.OrdinalIgnoreCase)
                        ? PointIndex(shape, r)
                        : -1;

                    if (x >= 0)
                    {
                        apart.Add(x);
                        apart.Add(x + 1);
                    }
                }

                if (placed.Any(i => !apart.Contains(i) && Math.Abs(values[i] - shape.Values[i]) > OffFix))
                {
                    return false;
                }
            }

            return true;
        }

        // The first number (x, followed by y) of an end or a centre; -1 for another part.
        private static int PointIndex(CadShape shape, CadRef r)
        {
            int end = EndIndex(shape, r.Segment, r.Part);

            if (end >= 0 || (shape.Kind != CadShapeKind.Arc && shape.Kind != CadShapeKind.Circle))
            {
                return end;
            }

            return r.Part == CadPart.Center ? 0
                : shape.Kind != CadShapeKind.Arc ? -1
                : r.Part == CadPart.Start ? 3
                : r.Part == CadPart.End ? 5
                : -1;
        }

        // The numbers held without those of the ends of fixed objects that something is joined to; null where none are.
        private static Dictionary<string, SortedSet<int>> Without(
            Work work,
            Dictionary<string, SortedSet<int>> held,
            List<CadRef> ends
        )
        {
            var free = held.ToDictionary(p => p.Key, p => new SortedSet<int>(p.Value), held.Comparer);
            bool any = false;

            foreach (CadRef end in ends)
            {
                if (
                    free.TryGetValue(end.Handle, out SortedSet<int> numbers)
                    && work.Shapes.TryGetValue(end.Handle, out CadShape shape)
                    && PointIndex(shape, end) is int x
                    && x >= 0
                    && numbers.Contains(x)
                )
                {
                    numbers.Remove(x);
                    numbers.Remove(x + 1);
                    any = true;
                }
            }

            return any ? free : null;
        }

        // The points coincident with an object GCFIX holds whole, or with a point of it; in ends, the points of the fixed
        // objects themselves that are coincident with another.
        private static HashSet<CadRef> JoinedToFixed(Work work, out List<CadRef> ends)
        {
            List<CadRef> fixes = work
                .Set.Geometric.Where(g => g.Kind == CadGeoKind.Fix && !g.Refs[0].IsPoint)
                .Select(g => g.Refs[0])
                .ToList();

            bool OfFixed(CadRef r) =>
                fixes.Exists(f =>
                    string.Equals(f.Handle, r.Handle, StringComparison.OrdinalIgnoreCase)
                    && (
                        f.Segment == r.Segment
                        || (
                            r.IsPoint
                            && r.Part != CadPart.Center
                            && work.Shapes.TryGetValue(r.Handle, out CadShape shape)
                            && shape.Kind == CadShapeKind.Polyline
                            && (Vertex(shape, r) == f.Segment || Vertex(shape, r) == (f.Segment + 1) % shape.Vertices)
                        )
                    )
                );

            var joined = new HashSet<CadRef>();
            ends = new List<CadRef>();

            foreach (CadGeoConstraint g in work.Set.Geometric)
            {
                if (g.Kind == CadGeoKind.Coincident && g.Refs.Exists(OfFixed))
                {
                    joined.UnionWith(g.Refs.Where(r => r.IsPoint && !OfFixed(r)));

                    if (g.Refs.Exists(r => !OfFixed(r)))
                    {
                        ends.AddRange(g.Refs.Where(r => r.IsPoint && OfFixed(r)));
                    }
                }
            }

            return joined;
        }

        // The numbers of the objects GCFIX holds whole that no edit left elsewhere. What the edit moved along the fix is
        // where it was put, and left to the weights.
        private static Dictionary<string, SortedSet<int>> FixedNumbers(
            Work work,
            HashSet<string> editedMine,
            Dictionary<string, CadShape> putBack
        )
        {
            var held = new Dictionary<string, SortedSet<int>>(StringComparer.OrdinalIgnoreCase);

            foreach (CadGeoConstraint fix in work.Set.Geometric)
            {
                if (fix.Kind != CadGeoKind.Fix || fix.Refs[0].IsPoint)
                {
                    continue;
                }

                CadRef whole = fix.Refs[0];

                if (
                    !work.Shapes.TryGetValue(whole.Handle, out CadShape shape)
                    || (editedMine.Contains(whole.Handle) && !putBack.ContainsKey(whole.Handle))
                )
                {
                    continue;
                }

                if (!held.TryGetValue(whole.Handle, out SortedSet<int> numbers))
                {
                    held.Add(whole.Handle, numbers = new SortedSet<int>());
                }

                numbers.UnionWith(IndicesOf(shape, whole.Segment));
            }

            return held;
        }

        // The numbers of a whole object, of a polyline those of one segment: its two vertices and its bulge.
        private static IEnumerable<int> IndicesOf(CadShape shape, int segment)
        {
            if (shape.Kind != CadShapeKind.Polyline)
            {
                return Enumerable.Range(0, shape.Values.Length);
            }

            if (segment < 0 || segment >= shape.Segments)
            {
                return Enumerable.Empty<int>();
            }

            int a = 2 * segment;
            int b = 2 * ((segment + 1) % shape.Vertices);
            var indices = new List<int> { a, a + 1, b, b + 1 };

            if (shape.Bulged)
            {
                indices.Add(2 * shape.Vertices + segment);
            }

            return indices;
        }

        // Whether an object stands on what a GCFIX of it holds: a line or a segment both ends on the fixed line, a circle or
        // an arc with the fixed centre and radius, an ellipse as it was.
        private static bool OnFix(CadShape shape, CadRef held, double[] place)
        {
            double[] now = FixPlace(shape, held);

            if (now == null || now.Length != place.Length)
            {
                return false;
            }

            CadShape round = shape.RoundOf(held);

            if (round.Kind == CadShapeKind.Line || round.Kind == CadShapeKind.Polyline)
            {
                double Off(CadPart end) =>
                    CadConstraintShapes.PointOf(round, held.Of(end)) is GeoPoint2 p
                        ? Math.Abs((p.X - place[0]) * place[3] - (p.Y - place[1]) * place[2])
                        : double.MaxValue;

                return Off(CadPart.Start) <= OffFix && Off(CadPart.End) <= OffFix;
            }

            return !now.Where((v, i) => Math.Abs(v - place[i]) > OffFix).Any();
        }

        /// <summary>Solves the constraints with what an edit placed held; throws <see cref="CannotSatisfy"/> where no place meets them.</summary>
        private static CadSolveResult SolveEdited(Work work, HashSet<string> editedMine)
        {
            CadSolveResult result = TrySolveEdited(work, editedMine);
            return result.Succeeded ? result : throw new InvalidOperationException(CannotSatisfy);
        }

        // The same, a solve that failed given back as it is. Of a symmetry AutoCAD 2021 keeps the first object where it is, the
        // axis over the second, and of two circles the axis over both: tried so, and as ever where the edit cannot be met so.
        private static CadSolveResult TrySolveEdited(
            Work work,
            HashSet<string> editedMine,
            HashSet<CadRef> unplaced = null
        )
        {
            foreach (HashSet<string> standing in Standing(work, editedMine))
            {
                CadSolveResult held = TrySolveEdited(work, editedMine, unplaced, standing);

                // What the edit placed stays where it was put.
                if (
                    held.Succeeded
                    && !editedMine.Any(h =>
                        held.Values.TryGetValue(h, out double[] now)
                        && work.Shapes[h].Values.Where((v, i) => CadConstraintShapes.Differs(v, now[i])).Any()
                    )
                )
                {
                    return held;
                }
            }

            return TrySolveEdited(work, editedMine, unplaced, null);
        }

        // The objects of the symmetries no edit touched that are tried held where they are, the most first.
        private static IEnumerable<HashSet<string>> Standing(Work work, HashSet<string> editedMine)
        {
            var first = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var axes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var roundAxes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (CadGeoConstraint c in work.Set.Geometric)
            {
                if (c.Kind != CadGeoKind.Symmetric || c.Refs.Count != 3)
                {
                    continue;
                }

                CadRef a = c.Refs[0];

                if (
                    !a.IsPoint
                    && work.Shapes.TryGetValue(a.Handle, out CadShape shape)
                    && (
                        shape.Kind == CadShapeKind.Circle
                        || shape.Kind == CadShapeKind.Arc
                        || (shape.Kind == CadShapeKind.Polyline && shape.IsArc(a.Segment))
                    )
                )
                {
                    roundAxes.Add(c.Refs[2].Handle);
                }
                else
                {
                    first.Add(a.Handle);
                    axes.Add(c.Refs[2].Handle);
                }
            }

            first.ExceptWith(editedMine);
            axes.ExceptWith(editedMine);
            roundAxes.ExceptWith(editedMine);
            var all = new HashSet<string>(first, StringComparer.OrdinalIgnoreCase);
            all.UnionWith(axes);
            all.UnionWith(roundAxes);

            if (all.Count > 0)
            {
                yield return all;
            }

            if (first.Count > 0 && first.Count < all.Count)
            {
                yield return first;
            }
        }

        private static CadSolveResult TrySolveEdited(
            Work work,
            HashSet<string> editedMine,
            HashSet<CadRef> unplaced,
            HashSet<string> standing
        )
        {
            var pinned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pinnedVars = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
            var part = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var moves = new List<(double X, double Y)>();

            // AutoCAD 2021 holds what is on a locked layer where it is, and what was edited gives way to it.
            work.Locked = new HashSet<string>(
                work.Shapes.Keys.Where(h =>
                    !editedMine.Contains(h)
                    && work.Entity(h) is DxfEntity entity
                    && CadLayerEditor.IsLocked(work.Document.Database, entity.Layer)
                ),
                StringComparer.OrdinalIgnoreCase
            );
            work.Locked.UnionWith(standing ?? Enumerable.Empty<string>());

            // The objects an edit placed anew other than by a step: rotated, mirrored or scaled.
            var rotated = new List<string>();
            var byStart = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var byEnd = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            work.PlacedByStart = byStart;

            foreach (string handle in editedMine.OrderBy(h => h, StringComparer.OrdinalIgnoreCase))
            {
                if (!work.Shapes.TryGetValue(handle, out CadShape shape))
                {
                    continue;
                }

                work.Set.Cached.TryGetValue(handle, out Dictionary<int, double> cached);
                HashSet<int> moved = MovedIndices(shape, cached);

                foreach (CadRef r in unplaced ?? Enumerable.Empty<CadRef>())
                {
                    if (
                        moved != null
                        && string.Equals(r.Handle, handle, StringComparison.OrdinalIgnoreCase)
                        && PointIndex(shape, r) is int x
                        && x >= 0
                    )
                    {
                        moved.Remove(x);
                        moved.Remove(x + 1);
                    }
                }

                if (moved == null)
                {
                    pinned.Add(handle);
                }
                else
                {
                    pinnedVars[handle] = moved;

                    if (TryTranslation(shape, cached, out double dx, out double dy))
                    {
                        moves.Add((dx, dy));
                    }
                    else if (moved.Count > 0)
                    {
                        part.Add(handle);

                        if (PlacedAnew(shape, cached, moved))
                        {
                            rotated.Add(handle);

                            // Where the start was left and the end was not, the end is what was placed: a line rotated about
                            // its start keeps its new end.
                            if (shape.Kind == CadShapeKind.Line && !moved.Contains(0) && !moved.Contains(1))
                            {
                                byEnd.Add(handle);
                            }

                            // Of a line so placed that a dimension measures AutoCAD 2021 holds the start: the end goes where
                            // the value asks it.
                            if (
                                shape.Kind == CadShapeKind.Line
                                && moved.Contains(0)
                                && moved.Contains(1)
                                && IsSizedOrLevelled(work, handle)
                            )
                            {
                                byStart.Add(handle);
                            }
                        }
                    }
                }
            }

            work.GivesWay = NamedSecond(work, part, rotated);
            Dictionary<string, HashSet<int>> followers = Followers(work, editedMine, part, rotated);
            var turning =
                followers == null ? null : new HashSet<string>(followers.Keys, StringComparer.OrdinalIgnoreCase);
            KeepSides(work, editedMine);
            Dictionary<string, CadShape> turned = TurnEdited(work, rotated, byEnd);

            // What was moved bodily, all one way, takes what is joined to it along, as AutoCAD 2021 does: the solver starts
            // from there.
            CadSolveResult result = null;
            bool together =
                pinned.Count == 0
                && part.Count == 0
                && moves.Count > 0
                && moves.All(m =>
                    !CadConstraintShapes.Differs(m.X, moves[0].X) && !CadConstraintShapes.Differs(m.Y, moves[0].Y)
                );

            if (together)
            {
                Dictionary<string, CadShape> was = Carry(
                    work,
                    pinnedVars.Keys,
                    moves[0].X,
                    moves[0].Y,
                    out bool givesWay
                );

                try
                {
                    if (was.Count > 0)
                    {
                        result = Solve(work, pinned, null, pinnedVars, keep: CadKeep.Shapes, edited: part);

                        // A figure too large to be solved with the rounding that keeps a smaller one from moving what was
                        // placed (see CadConstraintSolver.Sparse.cs) may find an answer that does; it is none, as a smaller
                        // figure finds none.
                        bool carriedOff = result.Succeeded && result.Exact && MovesPlaced(work, result, pinnedVars);

                        // Where what was edited must give way to what is held, the heaviest weights may leave no answer.
                        if (givesWay && (carriedOff || !result.Succeeded))
                        {
                            result = SolveMildly(work, pinned, pinnedVars);
                        }
                        else if (carriedOff)
                        {
                            result = null;
                        }
                    }
                }
                finally
                {
                    foreach (KeyValuePair<string, CadShape> pair in was)
                    {
                        work.Shapes[pair.Key] = pair.Value;
                    }
                }
            }

            if (result == null || !result.Succeeded)
            {
                result = Solve(
                    work,
                    pinned,
                    null,
                    pinnedVars,
                    followers,
                    keep: CadKeep.Shapes,
                    edited: part,
                    turning: turning
                );
            }

            if (!result.Succeeded)
            {
                result = SolveMildly(work, pinned, pinnedVars);
            }

            RestoreTurned(work, turned);
            return result;
        }

        // Of two lines a STRETCH took one end of each, or of one and the corner they share, that GCPARALLEL,
        // GCPERPENDICULAR or GCEQUAL ties: the one named second, whose other end AutoCAD 2021 lets give way.
        private static HashSet<string> NamedSecond(Work work, HashSet<string> part, List<string> rotated)
        {
            var second = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var first = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            bool Stretched(CadRef r) =>
                part.Contains(r.Handle)
                && !rotated.Contains(r.Handle)
                && work.Shapes.TryGetValue(r.Handle, out CadShape shape)
                && shape.Kind == CadShapeKind.Line;

            foreach (CadGeoConstraint g in work.Set.Geometric)
            {
                if (
                    (
                        g.Kind == CadGeoKind.Parallel
                        || g.Kind == CadGeoKind.Perpendicular
                        || g.Kind == CadGeoKind.EqualLength
                    )
                    && g.Refs.Count == 2
                    && Stretched(g.Refs[0])
                    && Stretched(g.Refs[1])
                    && !first.Contains(g.Refs[1].Handle)
                )
                {
                    first.Add(g.Refs[0].Handle);
                    second.Add(g.Refs[1].Handle);
                }
            }

            second.ExceptWith(first);
            return second.Count > 0 ? second : null;
        }

        // The lines no edit touched that follow a STRETCH by one of their ends, each with the other end, which stands: a line
        // with an end joined to a point of what was stretched, level or upright with it, or put on it turns about its other end,
        // its length kept where it can be, as AutoCAD 2021 turns it, rather than moving off the way it ran. Null where nothing
        // was stretched to another direction (SCALE leaves the directions, and AutoCAD then moves what follows whole) or no line
        // follows.
        private static Dictionary<string, HashSet<int>> Followers(
            Work work,
            HashSet<string> editedMine,
            HashSet<string> part,
            List<string> rotated
        )
        {
            var stretched = new HashSet<string>(
                part.Where(h =>
                    !rotated.Contains(h) && work.Shapes.TryGetValue(h, out CadShape shape) && Turned(work, h, shape)
                ),
                StringComparer.OrdinalIgnoreCase
            );

            if (stretched.Count == 0)
            {
                return null;
            }

            var stands = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
            var both = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (CadGeoConstraint g in work.Set.Geometric)
            {
                if (
                    g.Refs.Count != 2
                    || (
                        g.Kind != CadGeoKind.Coincident
                        && g.Kind != CadGeoKind.PointOnCurve
                        && g.Kind != CadGeoKind.Horizontal
                        && g.Kind != CadGeoKind.Vertical
                    )
                )
                {
                    continue;
                }

                for (int i = 0; i < 2; i++)
                {
                    CadRef line = g.Refs[1 - i];

                    if (
                        !stretched.Contains(g.Refs[i].Handle)
                        || (line.Part != CadPart.Start && line.Part != CadPart.End)
                        || editedMine.Contains(line.Handle)
                        || work.Locked.Contains(line.Handle)
                        || !work.Shapes.TryGetValue(line.Handle, out CadShape shape)
                        || shape.Kind != CadShapeKind.Line
                    )
                    {
                        continue;
                    }

                    int end = line.Part == CadPart.Start ? 2 : 0;
                    var numbers = new HashSet<int> { end, end + 1 };

                    // A line asked to stand at each of its ends is left as any other.
                    if (!stands.TryGetValue(line.Handle, out HashSet<int> had))
                    {
                        stands.Add(line.Handle, numbers);
                    }
                    else if (!had.SetEquals(numbers))
                    {
                        both.Add(line.Handle);
                    }
                }
            }

            foreach (string handle in both)
            {
                stands.Remove(handle);
            }

            return stands.Count > 0 ? stands : null;
        }

        // Whether an edit left a side of a line or a polyline running another way than it ran.
        private static bool Turned(Work work, string handle, CadShape shape)
        {
            if (
                (shape.Kind != CadShapeKind.Line && shape.Kind != CadShapeKind.Polyline)
                || !work.Set.Cached.TryGetValue(handle, out Dictionary<int, double> cached)
            )
            {
                return false;
            }

            double Was(int i) => cached.TryGetValue(i, out double v) ? v : shape.Values[i];
            int sides = shape.Kind == CadShapeKind.Line ? 1 : shape.Segments;

            for (int i = 0; i < sides; i++)
            {
                int p = 2 * i;
                int q = shape.Kind == CadShapeKind.Line ? 2 : 2 * ((i + 1) % shape.Vertices);
                var was = new GeoVector2(Was(q) - Was(p), Was(q + 1) - Was(p + 1));
                var now = new GeoVector2(shape.Values[q] - shape.Values[p], shape.Values[q + 1] - shape.Values[p + 1]);

                if (Math.Abs(was.X * now.Y - was.Y * now.X) > 1E-9 * was.Length * now.Length)
                {
                    return true;
                }
            }

            return false;
        }

        // Whether a dimension measures a line, or it is held level or upright.
        private static bool IsSizedOrLevelled(Work work, string handle)
        {
            bool Is(CadRef r) => string.Equals(r.Handle, handle, StringComparison.OrdinalIgnoreCase);

            return work.Set.Dimensional.Any(d => !d.IsReference && d.Refs.Any(Is))
                || work.Set.Geometric.Any(g =>
                    (g.Kind == CadGeoKind.Horizontal || g.Kind == CadGeoKind.Vertical) && g.Refs.Any(Is)
                );
        }

        // Whether an edit placed a line anew rather than stretching it: every number held moved, or its length is what it was.
        private static bool PlacedAnew(CadShape shape, Dictionary<int, double> cached, HashSet<int> moved)
        {
            if (cached == null || shape.Kind != CadShapeKind.Line)
            {
                return cached != null && cached.Keys.All(moved.Contains);
            }

            if (cached.Keys.All(moved.Contains))
            {
                return true;
            }

            double Was(int i) => cached.TryGetValue(i, out double v) ? v : shape.Values[i];
            double was = new GeoVector2(Was(2) - Was(0), Was(3) - Was(1)).Length;
            double now = new GeoVector2(shape.Values[2] - shape.Values[0], shape.Values[3] - shape.Values[1]).Length;
            return !CadConstraintShapes.Differs(was, now);
        }

        private static bool MovesPlaced(Work work, CadSolveResult result, Dictionary<string, HashSet<int>> placed) =>
            placed.Any(of =>
                result.Values.TryGetValue(of.Key, out double[] values)
                && of.Value.Any(i => CadConstraintShapes.Differs(work.Shapes[of.Key].Values[i], values[i]))
            );

        // Whether an object was moved bodily: every point its constraints held by the same step, no radius or bulge changed.
        private static bool TryTranslation(CadShape shape, Dictionary<int, double> cached, out double dx, out double dy)
        {
            dx = 0.0;
            dy = 0.0;

            if (cached == null)
            {
                return false;
            }

            var steps = new double?[2];

            foreach (KeyValuePair<int, double> was in cached.OrderBy(p => p.Key))
            {
                int axis = CadConstraintSolver.Axis(shape, was.Key);
                double step = shape.Values[was.Key] - was.Value;

                if (axis < 0)
                {
                    if (Math.Abs(step) > 1E-9 * Math.Max(1.0, Math.Abs(was.Value)))
                    {
                        return false;
                    }
                }
                else if (!steps[axis].HasValue)
                {
                    steps[axis] = step;
                }
                else if (Math.Abs(step - steps[axis].Value) > 1E-7)
                {
                    return false;
                }
            }

            dx = steps[0] ?? 0.0;
            dy = steps[1] ?? 0.0;
            return Math.Abs(dx) > 1E-9 || Math.Abs(dy) > 1E-9;
        }

        private static int Vertex(CadShape shape, CadRef r) =>
            r.Part == CadPart.End ? (r.Segment + 1) % shape.Vertices : r.Segment;

        private static bool Meet(CadShape shape, CadRef a, CadRef b) =>
            string.Equals(a.Handle, b.Handle, StringComparison.OrdinalIgnoreCase)
            && a.Segment >= 0
            && b.Segment >= 0
            && ((a.Segment + 1) % shape.Vertices == b.Segment || (b.Segment + 1) % shape.Vertices == a.Segment);

        // Moves by the step every object, of a polyline the segment, joined to what was moved: by GCCOINCIDENT of two points or
        // GCCONCENTRIC to it, and from there on by whatever makes two objects touch. A line only parallel to it, or level, or
        // as long, stays, and so does one that only touches what was moved. Nothing is taken along through what stays where it
        // is: a point GCFIX holds, an object it fixes whole, an object on a locked layer. Gives back the shapes as they stood,
        // and in givesWay whether what was moved is itself joined to something that stays.
        private static Dictionary<string, CadShape> Carry(
            Work work,
            IEnumerable<string> movedHandles,
            double dx,
            double dy,
            out bool givesWay
        )
        {
            bool held = false;
            var moved = new HashSet<string>(movedHandles, StringComparer.OrdinalIgnoreCase);
            List<CadRef> fixes = work
                .Set.Geometric.Where(g => g.Kind == CadGeoKind.Fix)
                .Select(g => g.Refs[0])
                .ToList();

            // Whether a reference of a constraint stands whatever is moved. A vertex of a polyline is the end of one segment
            // and the start of the next.
            bool Stands(CadRef r) =>
                work.Locked.Contains(r.Handle)
                || fixes.Exists(f =>
                    string.Equals(f.Handle, r.Handle, StringComparison.OrdinalIgnoreCase)
                    && (
                        !f.IsPoint
                            ? f.Segment == r.Segment
                            : r.IsPoint
                                && work.Shapes.TryGetValue(r.Handle, out CadShape shape)
                                && (
                                    shape.Kind == CadShapeKind.Polyline && r.Part != CadPart.Center
                                        ? Vertex(shape, f) == Vertex(shape, r)
                                        : f.Segment == r.Segment && f.Part == r.Part
                                )
                    )
                );

            // What is carried only grows, so each constraint is looked at from the objects of it as they are taken: going
            // over all of them until nothing is added took 150 ms on a chain of 500 lines.
            var carried = new HashSet<CadRef>(CadConstraintSolver.SameObject.Instance);
            var taken = new Queue<CadRef>();
            var on = new Dictionary<CadRef, List<CadGeoConstraint>>(CadConstraintSolver.SameObject.Instance);
            var segments = new Dictionary<string, List<CadRef>>(StringComparer.OrdinalIgnoreCase);

            foreach (CadGeoConstraint g in work.Set.Geometric)
            {
                foreach (CadRef r in g.Refs)
                {
                    if (!on.TryGetValue(r, out List<CadGeoConstraint> list))
                    {
                        on.Add(r, list = new List<CadGeoConstraint>());

                        if (
                            work.Shapes.TryGetValue(r.Handle, out CadShape shape)
                            && shape.Kind == CadShapeKind.Polyline
                        )
                        {
                            if (!segments.TryGetValue(r.Handle, out List<CadRef> of))
                            {
                                segments.Add(r.Handle, of = new List<CadRef>());
                            }

                            of.Add(r);
                        }
                    }

                    list.Add(g);
                }
            }

            bool Joins(CadGeoConstraint g) =>
                (g.Kind == CadGeoKind.Coincident && g.Refs.All(r => r.IsPoint)) || g.Kind == CadGeoKind.Concentric;

            bool Touches(CadGeoConstraint g) =>
                Joins(g)
                || g.Kind == CadGeoKind.Coincident
                || g.Kind == CadGeoKind.PointOnCurve
                || g.Kind == CadGeoKind.Tangent
                || g.Kind == CadGeoKind.Collinear
                || g.Kind == CadGeoKind.Smooth;

            void Take(CadRef r)
            {
                if (!moved.Contains(r.Handle) && carried.Add(r))
                {
                    taken.Enqueue(r);
                }
            }

            void Along(CadGeoConstraint g)
            {
                if (g.Refs.Exists(Stands))
                {
                    held |= Joins(g) && g.Refs.Exists(r => moved.Contains(r.Handle));
                    return;
                }

                g.Refs.ForEach(Take);
            }

            foreach (CadGeoConstraint g in work.Set.Geometric)
            {
                if (Joins(g) && g.Refs.Exists(r => moved.Contains(r.Handle)))
                {
                    Along(g);
                }
            }

            while (taken.Count > 0)
            {
                CadRef from = taken.Dequeue();

                foreach (CadGeoConstraint g in on[from])
                {
                    if (Touches(g))
                    {
                        Along(g);
                    }
                }

                // The segments of one polyline that constraints are on are joined where they meet.
                if (segments.TryGetValue(from.Handle, out List<CadRef> others))
                {
                    CadShape shape = work.Shapes[from.Handle];

                    foreach (CadRef r in others)
                    {
                        if (!work.Locked.Contains(r.Handle) && Meet(shape, from, r))
                        {
                            Take(r);
                        }
                    }
                }
            }

            givesWay = held;
            var was = new Dictionary<string, CadShape>(StringComparer.OrdinalIgnoreCase);

            foreach (IGrouping<string, CadRef> of in carried.GroupBy(r => r.Handle, StringComparer.OrdinalIgnoreCase))
            {
                if (!work.Shapes.TryGetValue(of.Key, out CadShape shape))
                {
                    continue;
                }

                var values = (double[])shape.Values.Clone();
                var shifted = new SortedSet<int>();

                foreach (CadRef r in of)
                {
                    if (shape.Kind != CadShapeKind.Polyline)
                    {
                        shifted.UnionWith(Enumerable.Range(0, values.Length));
                    }
                    else if (r.Segment >= 0 && r.Segment < shape.Segments)
                    {
                        int a = 2 * r.Segment;
                        int b = 2 * ((r.Segment + 1) % shape.Vertices);
                        shifted.UnionWith(new[] { a, a + 1, b, b + 1 });
                    }
                }

                foreach (int i in shifted)
                {
                    int axis = CadConstraintSolver.Axis(shape, i);

                    if (axis >= 0)
                    {
                        values[i] += axis == 0 ? dx : dy;
                    }
                }

                was.Add(of.Key, shape);
                work.Shapes[of.Key] = shape.WithValues(values);
            }

            return was;
        }

        /// <summary>
        /// Solves with weights near one another, where the heaviest leave the equations none that can be told from rounding: a
        /// line moved whose two neighbours a dimension is between says that dimension a second time. What was edited gives way a
        /// millionth part at each pass, so it is put back where it was placed and the others solved about it again.
        /// </summary>
        private static CadSolveResult SolveMildly(
            Work work,
            HashSet<string> pinned,
            Dictionary<string, HashSet<int>> pinnedVars
        )
        {
            var placed = new Dictionary<string, CadShape>(work.Shapes, StringComparer.OrdinalIgnoreCase);
            CadSolveResult result;
            int pass = 0;

            try
            {
                do
                {
                    result = Solve(work, pinned, null, pinnedVars, mild: true);

                    foreach (KeyValuePair<string, double[]> pair in result.Values)
                    {
                        double[] own = placed[pair.Key].Values;
                        pinnedVars.TryGetValue(pair.Key, out HashSet<int> moved);
                        work.Shapes[pair.Key] = placed[pair.Key]
                            .WithValues(
                                pair.Value.Select(
                                        (v, i) => pinned.Contains(pair.Key) || moved?.Contains(i) == true ? own[i] : v
                                    )
                                    .ToArray()
                            );
                    }
                } while (result.Succeeded && ++pass < 4);
            }
            finally
            {
                foreach (KeyValuePair<string, CadShape> pair in placed)
                {
                    work.Shapes[pair.Key] = pair.Value;
                }
            }

            return result;
        }

        /// <summary>
        /// The variable indices of <paramref name="shape"/> whose logical point or radius changed compared to the cached
        /// pre-edit values; null when no cached values exist so the caller pins the whole entity.
        /// </summary>
        private static HashSet<int> MovedIndices(CadShape shape, Dictionary<int, double> cached)
        {
            if (cached == null || cached.Count == 0)
            {
                return null;
            }

            var moved = new HashSet<int>();
            double[] v = shape.Values;

            void TakePoint(int a)
            {
                if (
                    (cached.TryGetValue(a, out double cx) && CadConstraintShapes.Differs(v[a], cx))
                    || (cached.TryGetValue(a + 1, out double cy) && CadConstraintShapes.Differs(v[a + 1], cy))
                )
                {
                    moved.Add(a);
                    moved.Add(a + 1);
                }
            }

            switch (shape.Kind)
            {
                case CadShapeKind.Line:
                    TakePoint(0);
                    TakePoint(2);
                    break;
                case CadShapeKind.Circle:
                    TakePoint(0);

                    if (cached.TryGetValue(2, out double cr) && CadConstraintShapes.Differs(v[2], cr))
                    {
                        moved.Add(2);
                    }

                    break;
                case CadShapeKind.Arc:
                    TakePoint(0);

                    if (cached.TryGetValue(2, out double ar) && CadConstraintShapes.Differs(v[2], ar))
                    {
                        moved.Add(2);
                    }

                    TakePoint(3);
                    TakePoint(5);
                    break;
                case CadShapeKind.Polyline:
                    for (int i = 0; i < shape.Vertices; i++)
                    {
                        TakePoint(2 * i);
                    }

                    // An arc segment's centre is held where its bulge was changed, or both its ends were moved alike.
                    for (int i = 0; shape.Bulged && i < shape.Segments; i++)
                    {
                        int a = 2 * i;
                        int b = 2 * ((i + 1) % shape.Vertices);
                        int own = 2 * shape.Vertices + i;

                        if (
                            cached.TryGetValue(own, out double bulge)
                            && (
                                Math.Abs(v[own] - bulge) > 1E-9
                                || (
                                    moved.Contains(a)
                                    && moved.Contains(b)
                                    && !CadConstraintShapes.Differs(v[a] - cached[a], v[b] - cached[b])
                                    && !CadConstraintShapes.Differs(v[a + 1] - cached[a + 1], v[b + 1] - cached[b + 1])
                                )
                            )
                        )
                        {
                            moved.Add(own);
                        }
                    }

                    break;
                case CadShapeKind.Ellipse:
                    TakePoint(0);
                    TakePoint(2);

                    if (cached.TryGetValue(4, out double ratio) && CadConstraintShapes.Differs(v[4], ratio))
                    {
                        moved.Add(4);
                    }

                    if (v.Length > 5)
                    {
                        TakePoint(5);
                        TakePoint(7);
                    }

                    break;
                case CadShapeKind.Text:
                    TakePoint(0);
                    TakePoint(2);
                    break;
                case CadShapeKind.Spline:
                    for (int i = 0; i + 1 < v.Length; i += 2)
                    {
                        TakePoint(i);
                    }

                    break;
            }

            return moved;
        }

        /// <summary>Takes the constraints on objects that are gone out of the work, and the dimensions of the dimensional ones.</summary>
        internal static void Drop(Work work, IEnumerable<string> gone)
        {
            foreach (string handle in gone)
            {
                RemoveOn(work, handle, null);
            }
        }

        /// <summary>Takes the constraints on an object out of the work, and the dimensions of the dimensional ones; true where there were any.</summary>
        private static bool RemoveOn(Work work, string handle, List<CadEditRecord> followed)
        {
            bool any = false;

            for (int i = work.Set.Geometric.Count - 1; i >= 0; i--)
            {
                if (
                    work
                        .Set.Geometric[i]
                        .Refs.Exists(r => string.Equals(r.Handle, handle, StringComparison.OrdinalIgnoreCase))
                )
                {
                    work.Set.Geometric.RemoveAt(i);
                    any = true;
                }
            }

            for (int i = work.Set.Dimensional.Count - 1; i >= 0; i--)
            {
                CadDimConstraint constraint = work.Set.Dimensional[i];
                bool isDimension = string.Equals(
                    constraint.DimensionHandle,
                    handle,
                    StringComparison.OrdinalIgnoreCase
                );

                if (
                    isDimension
                    || constraint.Refs.Exists(r => string.Equals(r.Handle, handle, StringComparison.OrdinalIgnoreCase))
                )
                {
                    work.Set.Dimensional.RemoveAt(i);

                    if (!isDimension)
                    {
                        EraseDimension(work, constraint, followed);
                    }

                    DropParameter(work, constraint.Name);
                    any = true;
                }
            }

            return any;
        }

        /// <summary>Takes out constraints whose polyline edge no longer exists (for example after a vertex was deleted or a polyline opened).</summary>
        private static bool RemoveMissingSegments(Work work, List<CadEditRecord> followed)
        {
            bool Missing(CadRef r) =>
                work.Shapes.TryGetValue(r.Handle, out CadShape shape)
                && shape.Kind == CadShapeKind.Polyline
                && (r.Segment < 0 || r.Segment >= shape.Segments);

            bool any = false;

            for (int i = work.Set.Geometric.Count - 1; i >= 0; i--)
            {
                if (work.Set.Geometric[i].Refs.Exists(Missing))
                {
                    work.Set.Geometric.RemoveAt(i);
                    any = true;
                }
            }

            for (int i = work.Set.Dimensional.Count - 1; i >= 0; i--)
            {
                CadDimConstraint constraint = work.Set.Dimensional[i];

                if (constraint.Refs.Exists(Missing))
                {
                    work.Set.Dimensional.RemoveAt(i);
                    EraseDimension(work, constraint, followed);
                    DropParameter(work, constraint.Name);
                    any = true;
                }
            }

            return any;
        }

        /// <summary>Erases the dimension of a dimensional constraint that is taken away.</summary>
        internal static void EraseDimension(Work work, CadDimConstraint constraint, List<CadEditRecord> records)
        {
            if (
                constraint.DimensionHandle != null
                && work.Entity(constraint.DimensionHandle) is DxfEntity dimension
                && !dimension.IsErased
            )
            {
                string space = work.Space.Name;
                dimension.Erase();
                records?.Add(new CadEditRecord(CadEditRecordKind.Erased, constraint.DimensionHandle) { Space = space });
            }
        }

        /// <summary>Takes a parameter out of the set unless some other dimensional constraint still measures it or an expression names it.</summary>
        internal static void DropParameter(Work work, string name)
        {
            CadParameter parameter = work.Set.Parameter(name);

            if (parameter == null)
            {
                return;
            }

            if (work.Set.Dimensional.Exists(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            foreach (CadParameter other in work.Set.Parameters)
            {
                if (
                    !ReferenceEquals(other, parameter)
                    && CadConstraintExpression
                        .NamesIn(other.Expression)
                        .Exists(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase))
                )
                {
                    return;
                }
            }

            work.Set.Parameters.Remove(parameter);

            foreach (string used in CadConstraintExpression.NamesIn(parameter.Expression))
            {
                CadParameter referenced = work.Set.Parameter(used);

                if (referenced != null && !referenced.IsUser)
                {
                    DropParameter(work, referenced.Name);
                }
            }
        }

        #endregion

        /// <summary>Writes a length as the history of the command line writes one: to four places.</summary>
        internal static string Text(double value) =>
            (Math.Abs(value) < 5E-5 ? 0.0 : value).ToString("0.0000", CultureInfo.InvariantCulture);
    }
}
