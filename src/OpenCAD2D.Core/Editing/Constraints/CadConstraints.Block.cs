using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    // Edits of a block with constraint or user parameters, whose network the library writes again and not CadConstraintStore.
    internal static partial class CadConstraints
    {
        /// <summary>
        /// Follows an edit in a block with constraint or user parameters: the constrained geometry is moved to meet its
        /// constraints with what the edit placed held, and the library writes the network, the parameters' points and their
        /// grips as the geometry stands then. Where no place meets the constraints the edit is taken back.
        /// </summary>
        private static void FollowBlock(
            Work work,
            ISet<string> edited,
            ISet<string> erased,
            List<CadEditRecord> followed
        )
        {
            Dictionary<string, DxfEntity> own = Constrained(work);
            var editedMine = new HashSet<string>(edited.Where(own.ContainsKey), StringComparer.OrdinalIgnoreCase);

            if (editedMine.Count == 0)
            {
                return;
            }

            Dictionary<string, CadShape> before = own.Where(e => !edited.Contains(e.Key))
                .ToDictionary(e => e.Key, e => CadConstraintShapes.Of(e.Value), StringComparer.OrdinalIgnoreCase);

            // The solver moves the others and leaves what was edited where it was put; where two ends must meet the library alone
            // would move both half way. What the solver does not work out is left to the library.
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

            SolveBlock(work.Space.Block);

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
            foreach (KeyValuePair<string, double[]> pair in result.Values)
            {
                if (CadConstraintShapes.Differ(work.Shapes[pair.Key].Values, pair.Value))
                {
                    CadConstraintShapes.Apply(work.Entity(pair.Key), work.Shapes[pair.Key], pair.Value);
                }
            }

            SolveBlock(work.Space.Block);
        }

        /// <summary>
        /// Draws the dimensions of the dimensional constraints of a block again, after the library changed a value or moved
        /// the geometry: it leaves them at the points and with the words they had.
        /// </summary>
        internal static void RedrawDimensions(CadDocument document, DxfBlockTableRecord block)
        {
            if (CadConstraintStore.NetworkOf(block) != null)
            {
                var own = block.ToDictionary(e => e.Handle, StringComparer.OrdinalIgnoreCase);
                RefreshDimensions(Open(document, new CadSpace(document, block.Name, true, block, null), true, own));
            }
        }

        // The library solves the block as its objects stand. What it refuses takes the edit back, in the library's words.
        private static void SolveBlock(DxfBlockTableRecord block)
        {
            try
            {
                block.SolveConstraints();
            }
            catch (NotSupportedException exception)
            {
                GeometryHelper.GeometryHelperLog.Warn(
                    "CadConstraints: an edit of the block " + block.Name + " was taken back.",
                    exception
                );
                throw new InvalidOperationException(CadBlockAuthoring.Readable(exception), exception);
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
                    notices?.Add(CadTexts.Format("cmd.constraints.constraint-parameter-was-erased-with-the", name));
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
                    // One DIMCONSTRAINT made before the block had parameters; its dimension goes with it.
                    block.RemoveDimensionalConstraint(constraint.Name);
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
    }
}
