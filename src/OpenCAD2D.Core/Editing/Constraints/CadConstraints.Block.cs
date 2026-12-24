using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    // Edits of a block with constraint or user parameters, whose network the library writes again and not CadConstraintStore.
    internal static partial class CadConstraints
    {
        /// <summary>
        /// Follows an edit in a block with constraint or user parameters: the constrained geometry is moved to meet its
        /// constraints with what the edit placed held, and the network, the parameters' points and their grips are written as the
        /// geometry stands then. Where no place meets the constraints the edit is taken back.
        /// </summary>
        private static void FollowBlock(
            Work work,
            ISet<string> edited,
            ISet<string> erased,
            List<CadEditRecord> followed
        )
        {
            DxfBlockTableRecord block = work.Space.Block;
            DxfBlockConstraints was = DxfBlockConstraints.Of(block);
            Dictionary<string, DxfEntity> own = Constrained(work);
            var editedMine = new HashSet<string>(edited.Where(own.ContainsKey), StringComparer.OrdinalIgnoreCase);

            if (was == null || editedMine.Count == 0)
            {
                return;
            }

            Dictionary<string, CadShape> before = own.Where(e => !edited.Contains(e.Key))
                .ToDictionary(e => e.Key, e => CadConstraintShapes.Of(e.Value), StringComparer.OrdinalIgnoreCase);

            // The solver moves the others and leaves what was edited where it was put; the library then takes the hair it stops
            // short of. What the solver does not work out is left to the library, which moves everything the least it can.
            if (work.Set.Unread == null)
            {
                foreach (string handle in erased)
                {
                    RemoveOn(work, handle, null);
                }

                CadSolveResult result = SolveEdited(work, editedMine);

                foreach (KeyValuePair<string, double[]> pair in result.Values)
                {
                    if (CadConstraintShapes.Differ(work.Shapes[pair.Key].Values, pair.Value))
                    {
                        CadConstraintShapes.Apply(own[pair.Key], work.Shapes[pair.Key], pair.Value);
                    }
                }
            }

            Restate(block, was, own);

            // The dimensions DIMCONSTRAINT put beside the parameters.
            if (work.Set.Dimensional.Exists(d => d.DimensionHandle != null))
            {
                Work now = Open(work.Document, work.Space, true, work.Own);
                RefreshDimensions(now);
                followed.AddRange(DimensionRecords(now));
            }

            foreach (KeyValuePair<string, CadShape> pair in before.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                CadShape now = pair.Value == null ? null : CadConstraintShapes.Of(own[pair.Key]);

                if (now == null || CadConstraintShapes.Differ(pair.Value.Values, now.Values))
                {
                    followed.Add(
                        new CadEditRecord(CadEditRecordKind.Reshaped, pair.Key, OwnProperty) { Space = work.Space.Name }
                    );
                }
            }
        }

        /// <summary>
        /// Moves the objects of a block with constraint or user parameters where a solution puts them, the network and the
        /// parameters with them.
        /// </summary>
        internal static void CommitToBlock(Work work, CadSolveResult result)
        {
            DxfBlockConstraints was = DxfBlockConstraints.Of(work.Space.Block);

            foreach (KeyValuePair<string, double[]> pair in result.Values)
            {
                if (CadConstraintShapes.Differ(work.Shapes[pair.Key].Values, pair.Value))
                {
                    CadConstraintShapes.Apply(work.Entity(pair.Key), work.Shapes[pair.Key], pair.Value);
                }
            }

            if (was != null)
            {
                Restate(work.Space.Block, was, Constrained(work));
            }
        }

        /// <summary>
        /// Writes the network of a block, the points of its constraint parameters and their grips as its objects stand, those
        /// moved first the hair they stand off their constraints. Throws <see cref="CannotSatisfy"/> where they stand further off.
        /// </summary>
        /// <param name="block">The block.</param>
        /// <param name="was">Its constraints as they were read before its objects were moved.</param>
        /// <param name="own">The objects they tie, by handle.</param>
        private static void Restate(
            DxfBlockTableRecord block,
            DxfBlockConstraints was,
            IReadOnlyDictionary<string, DxfEntity> own
        )
        {
            // What the library cannot move, as a Symmetric of AutoCAD's own, it cannot write about an object moved either.
            if (was.Refusal != null)
            {
                throw new InvalidOperationException(CadBlockAuthoring.Readable(new NotSupportedException(was.Refusal)));
            }

            try
            {
                var none = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                was.Restate(own, none);
                DxfBlockConstraints now = DxfBlockConstraints.Of(block);
                DxfBlockConstraints.Solution settled = now.Settle();

                if (settled != null)
                {
                    settled.Write(own, null);
                    settled.Write(own, own);
                    now.Restate(own, none);
                    now = DxfBlockConstraints.Of(block);
                }

                // The geometry as it is now, in the terms of the constraints as they were, which the parameters' points are of.
                DxfBlockConstraints.Solution moved = was.Solve(
                    none,
                    new Dictionary<string, GeoPoint3>(StringComparer.OrdinalIgnoreCase),
                    null,
                    now
                );

                if (moved != null)
                {
                    PlaceParameters(block, was, moved);
                }
            }
            catch (NotSupportedException exception)
            {
                GeometryHelper.GeometryHelperLog.Warn(
                    "CadConstraints: an edit of the block " + block.Name + " was taken back.",
                    exception
                );
                throw new InvalidOperationException(CannotSatisfy, exception);
            }
        }

        /// <summary>
        /// Follows what an edit in place did to a block as it is saved, which was made to copies of its objects in another space:
        /// the objects that stand elsewhere than its constraints hold them are the ones edited, those no longer in it erased.
        /// </summary>
        internal static void FollowSaved(CadDocument document, DxfBlockTableRecord block, List<string> notices)
        {
            if (CadConstraintStore.NetworkOf(block) == null)
            {
                return;
            }

            var own = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfEntity entity in block)
            {
                own[entity.Handle] = entity;
            }

            var space = new CadSpace(document, block.Name, true, block, null);
            CadConstraintSet set = Open(document, space, true, own).Set;
            var edited = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var erased = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string handle in set.Handles().Concat(set.Cached.Keys))
            {
                if (!own.TryGetValue(handle, out DxfEntity entity))
                {
                    erased.Add(handle);
                    continue;
                }

                CadShape shape = CadConstraintShapes.Of(entity);
                set.Cached.TryGetValue(handle, out Dictionary<int, double> held);

                if (shape == null || held == null || MovedIndices(shape, held).Count > 0)
                {
                    edited.Add(handle);
                }
            }

            if (edited.Count > 0 || erased.Count > 0)
            {
                FollowSpace(document, space, edited, erased, new List<CadEditRecord>(), notices, own);
            }
        }

        /// <summary>
        /// Takes the constraint parameters out that measure an object the edit erased, as nothing is left for them to measure;
        /// true where there were any. Throws, and so takes the edit back, where a table of the block reads one.
        /// </summary>
        private static bool DropMeasured(Work work, ISet<string> erased, List<string> notices)
        {
            DxfBlockTableRecord block = work.Space.Block;
            var names = new List<string>();

            foreach (CadDimConstraint constraint in work.Set.Dimensional)
            {
                if (constraint.Refs.Exists(r => erased.Contains(r.Handle)))
                {
                    names.Add(constraint.Name);
                }
            }

            bool any = false;

            foreach (string name in names)
            {
                if (RemoveParameter(block, name))
                {
                    notices?.Add("Constraint parameter " + name + " was erased with the geometry it measured.");
                    any = true;
                }
            }

            return any;
        }

        /// <summary>
        /// Takes constraints out of a block with constraint or user parameters: the geometric ones by their nodes, a constraint
        /// parameter with its grips and its variable. Throws, in words, where a table reads a parameter.
        /// </summary>
        internal static void RemoveFromBlock(
            Work work,
            IEnumerable<CadGeoConstraint> geometric,
            IEnumerable<CadDimConstraint> dimensional
        )
        {
            DxfBlockTableRecord block = work.Space.Block;

            foreach (CadGeoConstraint constraint in geometric)
            {
                DxfConstraintSheet
                    .Of(block)
                    .RemoveConstraint(int.Parse(constraint.Source, CultureInfo.InvariantCulture));
            }

            foreach (CadDimConstraint constraint in dimensional)
            {
                if (!RemoveParameter(block, constraint.Name))
                {
                    throw new InvalidOperationException(
                        "The dimensional constraint "
                            + constraint.Name
                            + " was made before the block had parameters, and is not taken out of it yet."
                    );
                }
            }
        }

        /// <summary>Takes the constraint parameter of a name out of a block; false where the block has none.</summary>
        private static bool RemoveParameter(DxfBlockTableRecord block, string name)
        {
            DxfBlockConstraintParameter parameter = block.ConstraintParameters.FirstOrDefault(p =>
                string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)
            );

            if (parameter == null)
            {
                return false;
            }

            try
            {
                block.RemoveConstraintParameter(parameter);
                return true;
            }
            catch (NotSupportedException exception)
            {
                throw new InvalidOperationException(CadBlockAuthoring.Readable(exception), exception);
            }
        }

        /// <summary>The objects of the space the constraints tie, by handle.</summary>
        private static Dictionary<string, DxfEntity> Constrained(Work work)
        {
            var own = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            // Where the reading stopped at what it does not know, any object may be tied.
            foreach (
                DxfEntity entity in work.Set.Unread != null
                    ? work.Space.Block
                    : work.Set.Cached.Keys.Concat(work.Set.Handles()).Select(work.Entity)
            )
            {
                if (entity != null && !entity.IsErased && entity.GetPersistentReactorIds().Count > 0)
                {
                    own[entity.Handle] = entity;
                }
            }

            return own;
        }

        /// <summary>
        /// Takes the points of the constraint parameters of a block, and their grips, where the geometry solved puts them, as the
        /// library does where a value is set.
        /// </summary>
        private static void PlaceParameters(
            DxfBlockTableRecord block,
            DxfBlockConstraints constraints,
            DxfBlockConstraints.Solution solution
        )
        {
            foreach (DxfBlockConstraintParameter parameter in block.ConstraintParameters)
            {
                DxfBlockConstraints.Dimension dimension = constraints.DimensionOf(parameter.Handle);
                DxfBlockElement element = CadBlockAuthoring.Find(block, parameter.Handle);

                if (dimension == null || element == null)
                {
                    continue;
                }

                GeoPoint3 start,
                    end;
                GeoVector3 way;

                if (parameter.Type == DxfConstraintParameterType.Angular)
                {
                    string subclass = DxfDynamicProperties.ConstraintSubclass(element.Item.Type);
                    List<DxfTypedValue> own = DxfDynamicProperties.Section(element.Item.Groups, subclass);
                    double[] corner = DxfDynamicProperties.PointOf(own, 1011);
                    double[] arc = DxfDynamicProperties.PointOf(own, 1012);
                    double[] from = { parameter.BasePoint.X, parameter.BasePoint.Y };
                    double[] to = { parameter.EndPoint.X, parameter.EndPoint.Y };
                    constraints.PlacesAngle(
                        dimension,
                        solution,
                        new GeoPoint3(corner[0], corner[1], corner[2]),
                        parameter.BasePoint,
                        parameter.EndPoint,
                        out GeoPoint3 vertex,
                        out start,
                        out end
                    );
                    double radius = Math.Sqrt(
                        (arc[0] - corner[0]) * (arc[0] - corner[0]) + (arc[1] - corner[1]) * (arc[1] - corner[1])
                    );
                    double first = Math.Atan2(start.Y - vertex.Y, start.X - vertex.X);
                    double[] now =  { vertex.X, vertex.Y },
                        nowFrom =  { start.X, start.Y },
                        nowTo =  { end.X, end.Y };
                    double middle = DxfDynamicProperties.Clockwise(own, corner, from, to)
                        ? first - DxfDynamicProperties.Sweep(now, nowTo, nowFrom) / 2.0
                        : first + DxfDynamicProperties.Sweep(now, nowFrom, nowTo) / 2.0;
                    SetNumbers(element.Item, subclass, 1011, 10, vertex.X, vertex.Y, vertex.Z);
                    SetNumbers(
                        element.Item,
                        subclass,
                        1012,
                        10,
                        vertex.X + radius * Math.Cos(middle),
                        vertex.Y + radius * Math.Sin(middle),
                        vertex.Z
                    );
                    way = new GeoVector3(vertex.Y - end.Y, end.X - vertex.X, 0.0);
                }
                else
                {
                    constraints.Places(
                        dimension,
                        solution,
                        parameter.BasePoint,
                        parameter.EndPoint,
                        out start,
                        out end
                    );
                    way =
                        parameter.Type == DxfConstraintParameterType.Horizontal
                            ? new GeoVector3(Math.Sign(end.X - start.X), 0.0, 0.0)
                        : parameter.Type == DxfConstraintParameterType.Vertical
                            ? new GeoVector3(0.0, Math.Sign(end.Y - start.Y), 0.0)
                        : start.GetVectorTo(end);
                }

                SetNumbers(element.Item, "AcDbBlock2PtParameter", 1010, 10, start.X, start.Y, start.Z);
                SetNumbers(element.Item, "AcDbBlock2PtParameter", 1011, 10, end.X, end.Y, end.Z);

                foreach (DxfBlockGripNode grip in DxfDynamicBlockWriter.GripsOf(element))
                {
                    GeoPoint3 at = grip.Slot == 0 ? start : end;
                    GeoVector3 along = grip.Slot == 0 ? way.Negate() : way;
                    SetNumbers(grip.Item, "AcDbBlockGrip", 1010, 10, at.X, at.Y, at.Z);
                    SetNumbers(grip.Item, "AcDbBlockLinearGrip", 140, 1, along.X, along.Y, along.Z);
                    double[] places = { at.X, at.Y };
                    List<string> components = DxfDynamicProperties
                        .Section(grip.Item.Groups, "AcDbBlockGrip")
                        .FindAll(g => g.TypeCode == 91 || g.TypeCode == 92)
                        .ConvertAll(g => g.Value.Trim());

                    for (int i = 0; i < places.Length && i < components.Count; i++)
                    {
                        if (NodeOf(element.Item, components[i]) is DxfItem component)
                        {
                            SetNumbers(component, "AcDbEvalExpr", 140, 1, places[i]);
                        }
                    }
                }
            }
        }

        /// <summary>The node of an id in the evaluation graph another node is of.</summary>
        private static DxfItem NodeOf(DxfItem sibling, string id)
        {
            DxfFile file = sibling.File;
            DxfItem graph = file.ObjectItem(file.OwnerOf(sibling) ?? string.Empty);

            foreach (DxfTypedValue group in graph?.Groups ?? (IReadOnlyList<DxfTypedValue>)new DxfTypedValue[0])
            {
                if (
                    group.TypeCode == 360
                    && file.ObjectItem(group.Value.Trim()) is DxfItem node
                    && DxfDynamicProperties.Text(DxfDynamicProperties.Section(node.Groups, "AcDbEvalExpr"), 90)?.Trim()
                        == id
                )
                {
                    return node;
                }
            }

            return null;
        }

        /// <summary>Sets the numbers after a subclass marker: of one code and those a step above it.</summary>
        private static void SetNumbers(DxfItem item, string marker, int code, int step, params double[] values)
        {
            List<DxfTypedValue> groups = item.File.TailOf(item, 0);
            int from = groups.FindIndex(g => g.TypeCode == 100 && g.Value?.Trim() == marker);

            for (int i = 0; from >= 0 && i < values.Length; i++)
            {
                int at = groups.FindIndex(from, g => g.TypeCode == code + step * i);

                if (at >= 0)
                {
                    item.File.SetValueAt(item, at, values[i].ToString("R", CultureInfo.InvariantCulture));
                }
            }
        }
    }
}
