using System;
using System.Collections.Generic;
using System.Globalization;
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

        /// <summary>The heaviest weight, that of a number an edit has just placed.</summary>
        private const double Pinned = 1E30;

        /// <summary>The weight of the object a constraint is made on first: the others move to it.</summary>
        private const double Anchored = 1E24;

        /// <summary>The weight of a line's start over its end, which AutoCAD 2021 keeps where it is as it turns or stretches the line.</summary>
        private const double Start = 1E12;

        /// <summary>The working state of one operation on the constraints of one space.</summary>
        internal sealed class Work
        {
            internal CadDocument Document;
            internal CadSpace Space;
            internal CadConstraintSet Set;
            internal readonly Dictionary<string, CadShape> Shapes = new Dictionary<string, CadShape>(
                StringComparer.OrdinalIgnoreCase
            );

            /// <summary>The object of a handle, as the document finds it.</summary>
            internal DxfEntity Entity(string handle) => Kept ? Document.FindKept(handle) : Document.FindEntity(handle);

            /// <summary>Whether an object an edit erased is still found, as it is while the edit is followed.</summary>
            internal bool Kept;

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
        internal static Work Open(CadDocument document, CadSpace space, bool kept = false)
        {
            var work = new Work
            {
                Document = document,
                Space = space,
                Kept = kept,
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
        /// Solves a set where the objects stand now. The weights keep what an edit placed (<paramref name="pinned"/>, by handle)
        /// where it is, and the object a constraint was made on first (<paramref name="anchor"/>) nearly so; every line keeps its
        /// start nearer than its end.
        /// </summary>
        internal static CadSolveResult Solve(Work work, ISet<string> pinned, string anchor)
        {
            Func<string, double?> parameter = name =>
            {
                CadParameter p = work.Set.Parameter(name);
                return p == null ? (double?)null : p.Value;
            };

            CadConstraintSolver.Weighter weight = (handle, index) =>
            {
                double w = 1.0;
                CadShape shape = work.Shapes[handle];

                if (shape.Kind == CadShapeKind.Line && index < 2)
                {
                    w *= Start;
                }
                else if (shape.Kind == CadShapeKind.Arc && index < 5)
                {
                    w *= Start;
                }
                else if (shape.Kind == CadShapeKind.Ellipse && (index < 2 || index == 4))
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

                return w;
            };

            return CadConstraintSolver.Solve(work.Set, work.Shapes, parameter, weight);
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
        /// set written into the network.
        /// </summary>
        internal static void Commit(Work work, CadSolveResult result)
        {
            if (result != null)
            {
                foreach (KeyValuePair<string, double[]> pair in result.Values)
                {
                    CadShape before = work.Shapes[pair.Key];

                    if (CadConstraintShapes.Differ(before.Values, pair.Value))
                    {
                        CadConstraintShapes.Apply(work.Entity(pair.Key), before, pair.Value);
                        work.Shapes[pair.Key] = new CadShape(pair.Key, before.Kind, pair.Value, before.Closed);
                    }
                }
            }

            RefreshDimensions(work);
            Write(work);
        }

        /// <summary>Writes the set into the drawing, with the shapes the work holds.</summary>
        internal static void Write(Work work)
        {
            CadConstraintStore.Write(work.Document.Database, work.Space.Block, work.Set, work.Shapes, h =>
                work.Document.FindEntity(h)
            );
        }

        /// <summary>Draws the dimension of each dimensional constraint again from the numbers the work holds now.</summary>
        internal static void RefreshDimensions(Work work)
        {
            foreach (CadDimConstraint constraint in work.Set.Dimensional)
            {
                if (constraint.IsReference)
                {
                    CadParameter parameter = work.Set.Parameter(constraint.Name);

                    if (parameter != null)
                    {
                        parameter.Value = CadCommands.Measured(work, constraint.Kind, constraint.Refs, out _);
                    }
                }

                if (constraint.DimensionHandle == null)
                {
                    continue;
                }

                if (work.Entity(constraint.DimensionHandle) is DxfDimension dimension)
                {
                    CadCommands.RefreshConstraintDimension(work, constraint, dimension);
                }
            }
        }

        /// <summary>
        /// Updates every existing dimensional constraint in the drawing to display using <paramref name="format"/>
        /// (AutoCAD's CONSTRAINTNAMEFORMAT: 0 name, 1 value, 2 name and expression), immediately refreshing each
        /// dimension's text and block.
        /// </summary>
        internal static void RefreshNameFormat(CadDocument document, int format)
        {
            if (document == null || !HoldsAny(document.Database))
            {
                return;
            }

            bool changed = false;

            foreach (CadSpace space in document.Spaces)
            {
                if (CadConstraintStore.NetworkOf(space.Block) == null)
                {
                    continue;
                }

                Work work = Open(document, space);

                if (work.Set.Dimensional.Count == 0)
                {
                    continue;
                }

                foreach (CadDimConstraint constraint in work.Set.Dimensional)
                {
                    constraint.NameFormat = format;
                }

                RefreshDimensions(work);
                Write(work);
                changed = true;
            }

            if (changed)
            {
                document.Regen();
            }
        }

        /// <summary>
        /// Duplicates geometric and dimensional constraints onto entities produced by COPY or MIRROR according to
        /// <see cref="CadDocument.ParameterCopyMode"/> (AutoCAD's PARAMETERCOPYMODE: 0 none, 1..4 copy dimensional
        /// constraints with fresh parameter names and remapped references).
        /// </summary>
        internal static void TieCopies(CadEditScope s, Dictionary<string, DxfEntity> copies, GeoTransform3 transform)
        {
            if (
                s == null
                || copies == null
                || copies.Count == 0
                || s.Document.ParameterCopyMode == 0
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

            foreach (CadSpace space in s.Document.Spaces)
            {
                if (CadConstraintStore.NetworkOf(space.Block) == null)
                {
                    continue;
                }

                Work work = Open(s.Document, space);

                if (work.Set.IsEmpty)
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
                    newGeometric.Add(clone);
                }

                var sourceDims = new List<CadDimConstraint>();
                var renamed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var newParams = new List<(CadDimConstraint Source, CadParameter OldParam, CadParameter NewParam)>();

                foreach (CadDimConstraint dim in work.Set.Dimensional)
                {
                    if (!AllCopied(dim.Refs, copies))
                    {
                        continue;
                    }

                    CadParameter oldParam = work.Set.Parameter(dim.Name);

                    if (oldParam == null)
                    {
                        continue;
                    }

                    string newName = work.Set.NextName(CadDimConstraint.PrefixOf(dim.Kind));
                    var newParam = new CadParameter(newName, oldParam.Expression, oldParam.Value, false);
                    work.Set.Parameters.Add(newParam);
                    renamed[oldParam.Name] = newName;
                    sourceDims.Add(dim);
                    newParams.Add((dim, oldParam, newParam));
                }

                foreach (CadGeoConstraint geo in newGeometric)
                {
                    work.Set.Geometric.Add(geo);
                    s.Document.ConstraintBars.Added(geo);
                    copiedAny = true;
                }

                foreach ((CadDimConstraint source, CadParameter oldParam, CadParameter newParam) in newParams)
                {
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

                CadConstraintStore.Write(work.Document.Database, work.Space.Block, work.Set, work.Shapes, h =>
                    addedByHandle.TryGetValue(h, out DxfEntity e) ? e : work.Document.FindEntity(h)
                );
            }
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

        /// <summary>
        /// Automatically infers geometric constraints (Horizontal, Vertical, Coincident, Concentric) on entities just
        /// created by drawing commands when <see cref="CadDocument.InferConstraints"/> (CONSTRAINTINFER) is enabled.
        /// </summary>
        internal static void Infer(CadDocument document, string commandName, IReadOnlyList<CadEditRecord> made)
        {
            if (
                document == null
                || !document.InferConstraints
                || made == null
                || made.Count == 0
                || !CanHold(document.Database)
                || !IsInferCommand(commandName)
            )
            {
                return;
            }

            var addedBySpace = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            foreach (CadEditRecord record in made)
            {
                if (record.Kind != CadEditRecordKind.Added || string.IsNullOrEmpty(record.Handle))
                {
                    continue;
                }

                string spaceName = record.Space ?? document.WorkingSpace?.Name;

                if (string.IsNullOrEmpty(spaceName))
                {
                    continue;
                }

                if (!addedBySpace.TryGetValue(spaceName, out List<string> list))
                {
                    list = new List<string>();
                    addedBySpace[spaceName] = list;
                }

                list.Add(record.Handle);
            }

            const double Tol = 1E-6;

            foreach (KeyValuePair<string, List<string>> pair in addedBySpace)
            {
                CadSpace space = FindSpaceByName(document, pair.Key);

                if (space == null)
                {
                    continue;
                }

                Work work = Open(document, space);
                var newHandles = new List<string>();

                foreach (string handle in pair.Value)
                {
                    if (work.Take(handle))
                    {
                        newHandles.Add(handle);
                    }
                }

                if (newHandles.Count == 0)
                {
                    continue;
                }

                var newSet = new HashSet<string>(newHandles, StringComparer.OrdinalIgnoreCase);
                var existingHandles = new List<string>();
                int scanned = 0;

                foreach (DxfEntity entity in space.Block)
                {
                    if (++scanned > 2000)
                    {
                        existingHandles.Clear();
                        break;
                    }

                    if (
                        !string.IsNullOrEmpty(entity.Handle)
                        && !newSet.Contains(entity.Handle)
                        && work.Take(entity.Handle)
                    )
                    {
                        existingHandles.Add(entity.Handle);
                    }
                }

                var candidates = new List<CadGeoConstraint>();

                foreach (string handle in newHandles)
                {
                    CadShape shape = work.Shapes[handle];

                    if (shape.Kind == CadShapeKind.Line || shape.Kind == CadShapeKind.Polyline)
                    {
                        int segments = shape.Kind == CadShapeKind.Polyline ? shape.Segments : 1;

                        for (int seg = 0; seg < segments; seg++)
                        {
                            var unit = new CadRef(
                                handle,
                                shape.Kind == CadShapeKind.Polyline ? seg : -1,
                                CadPart.Whole
                            );
                            GeoPoint2? p0 = CadConstraintShapes.PointOf(shape, unit.Of(CadPart.Start));
                            GeoPoint2? p1 = CadConstraintShapes.PointOf(shape, unit.Of(CadPart.End));

                            if (!p0.HasValue || !p1.HasValue)
                            {
                                continue;
                            }

                            GeoVector2 d = p1.Value - p0.Value;
                            double len = d.Length;

                            if (len <= Tol)
                            {
                                continue;
                            }

                            if (Math.Abs(d.Y) <= Tol * Math.Max(1.0, len))
                            {
                                candidates.Add(new CadGeoConstraint(CadGeoKind.Horizontal, new[] { unit }));
                            }
                            else if (Math.Abs(d.X) <= Tol * Math.Max(1.0, len))
                            {
                                candidates.Add(new CadGeoConstraint(CadGeoKind.Vertical, new[] { unit }));
                            }
                        }
                    }

                    if (shape.Kind == CadShapeKind.Circle || shape.Kind == CadShapeKind.Arc)
                    {
                        var unit = new CadRef(handle, -1, CadPart.Whole);
                        var center = new GeoPoint2(shape.Values[0], shape.Values[1]);

                        foreach (string otherHandle in existingHandles)
                        {
                            CadShape other = work.Shapes[otherHandle];

                            if (
                                other.Kind != CadShapeKind.Circle
                                && other.Kind != CadShapeKind.Arc
                                && other.Kind != CadShapeKind.Ellipse
                            )
                            {
                                continue;
                            }

                            var otherCenter = new GeoPoint2(other.Values[0], other.Values[1]);

                            if ((center - otherCenter).Length <= Tol)
                            {
                                candidates.Add(
                                    new CadGeoConstraint(
                                        CadGeoKind.Concentric,
                                        new[] { unit, new CadRef(otherHandle, -1, CadPart.Whole) }
                                    )
                                );
                                break;
                            }
                        }
                    }

                    if (shape.Kind == CadShapeKind.Line || shape.Kind == CadShapeKind.Arc)
                    {
                        foreach (CadPart part in new[] { CadPart.Start, CadPart.End })
                        {
                            var r = new CadRef(handle, -1, part);
                            GeoPoint2? pt = CadConstraintShapes.PointOf(shape, r);

                            if (!pt.HasValue)
                            {
                                continue;
                            }

                            CadRef match = FindCoincidentEndpoint(work, existingHandles, pt.Value, Tol);

                            if (match != null)
                            {
                                candidates.Add(new CadGeoConstraint(CadGeoKind.Coincident, new[] { r, match }));
                            }
                        }
                    }
                }

                bool appliedAny = false;

                foreach (CadGeoConstraint candidate in candidates)
                {
                    if (CadCommands.ConstraintExists(work.Set, candidate))
                    {
                        continue;
                    }

                    CadSolveResult before = Solve(work, null, candidate.Refs[0].Handle);
                    work.Set.Geometric.Add(candidate);
                    CadSolveResult after = Solve(work, null, candidate.Refs[0].Handle);

                    if (
                        !after.Succeeded
                        || !before.Succeeded
                        || after.Equations - after.Rank > before.Equations - before.Rank
                    )
                    {
                        work.Set.Geometric.Remove(candidate);
                        continue;
                    }

                    document.ConstraintBars.Added(candidate);
                    appliedAny = true;
                }

                if (appliedAny)
                {
                    Write(work);
                }
            }
        }

        private static bool IsInferCommand(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            return string.Equals(name, "LINE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "PLINE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "POLYLINE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "RECTANG", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "RECTANGLE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "CIRCLE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "ARC", StringComparison.OrdinalIgnoreCase);
        }

        private static CadSpace FindSpaceByName(CadDocument document, string name)
        {
            foreach (CadSpace space in document.Spaces)
            {
                if (string.Equals(space.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return space;
                }
            }

            return null;
        }

        private static CadRef FindCoincidentEndpoint(Work work, List<string> handles, GeoPoint2 point, double tol)
        {
            foreach (string handle in handles)
            {
                CadShape other = work.Shapes[handle];

                if (other.Kind == CadShapeKind.Line || other.Kind == CadShapeKind.Arc)
                {
                    foreach (CadPart part in new[] { CadPart.Start, CadPart.End })
                    {
                        var r = new CadRef(handle, -1, part);
                        GeoPoint2? p = CadConstraintShapes.PointOf(other, r);

                        if (p.HasValue && (p.Value - point).Length <= tol)
                        {
                            return r;
                        }
                    }
                }
                else if (other.Kind == CadShapeKind.Polyline)
                {
                    for (int seg = 0; seg < other.Segments; seg++)
                    {
                        foreach (CadPart part in new[] { CadPart.Start, CadPart.End })
                        {
                            var r = new CadRef(handle, seg, part);
                            GeoPoint2? p = CadConstraintShapes.PointOf(other, r);

                            if (p.HasValue && (p.Value - point).Length <= tol)
                            {
                                return r;
                            }
                        }
                    }
                }
            }

            return null;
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
            IReadOnlyList<CadEditRecord> made
        )
        {
            var followed = new List<CadEditRecord>();

            if (!HoldsAny(document.Database))
            {
                return followed;
            }

            var edited = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var erased = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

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
                            }

                            break;
                        case CadEditRecordKind.PropertyChanged:
                            if (record.Property != OwnProperty && IsGeometry(record.Property))
                            {
                                edited.Add(record.Handle);
                            }

                            break;
                        case CadEditRecordKind.Erased:
                            erased.Add(record.Handle);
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
                foreach (CadSpace space in document.Spaces)
                {
                    DxfItem held = CadConstraintStore.NetworkOf(space.Block);

                    if (held == null || !string.Equals(held.Handle, network, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    FollowSpace(document, space, edited, erased, followed);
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

        private static void FollowSpace(
            CadDocument document,
            CadSpace space,
            ISet<string> edited,
            ISet<string> erased,
            List<CadEditRecord> followed
        )
        {
            Work work = Open(document, space, true);

            if (work.Set.Refusal != null || work.Set.IsEmpty)
            {
                return;
            }

            // An object erased takes its constraints with it, and the dimensions of the dimensional ones.
            bool taken = false;

            foreach (string handle in erased)
            {
                taken |= RemoveOn(work, handle, followed);
            }

            var mine = new HashSet<string>(work.Set.Handles(), StringComparer.OrdinalIgnoreCase);
            var pinned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string handle in edited)
            {
                if (mine.Contains(handle))
                {
                    pinned.Add(handle);
                }
            }

            if (pinned.Count == 0 && !taken)
            {
                return;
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
                return;
            }

            CadSolveResult result = Solve(work, pinned, null);

            if (!result.Succeeded)
            {
                throw new InvalidOperationException(CannotSatisfy);
            }

            foreach (CadEditRecord record in Moves(work, result))
            {
                if (!pinned.Contains(record.Handle))
                {
                    followed.Add(
                        new CadEditRecord(CadEditRecordKind.Reshaped, record.Handle, OwnProperty) { Space = space.Name }
                    );
                }
            }

            Commit(work, result);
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
            if (constraint.DimensionHandle != null && work.Entity(constraint.DimensionHandle) is DxfEntity dimension)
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
