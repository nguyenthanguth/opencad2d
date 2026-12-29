using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    // The constraints of the file of an external reference edited in place: the objects of the working set take the place of
    // others there, and what was not taken into the edit keeps its constraints.
    internal static partial class CadConstraints
    {
        /// <summary>
        /// Takes the constraints out of the model space of the file of a reference, before the objects the working set replaces
        /// are erased, which would take every constraint of the space with them; null where it holds none that can be read.
        /// </summary>
        internal static CadConstraintSet TakeOut(DxfDatabase file)
        {
            IReadOnlyDictionary<string, DxfEntity> own = Standing(file);
            Func<string, DxfEntity> entityOf = h => own.TryGetValue(h, out DxfEntity found) ? found : null;
            CadConstraintSet set = CadConstraintStore.Read(file, file.ModelSpace, entityOf);

            if (set.Refusal != null || set.IsEmpty)
            {
                return null;
            }

            CadConstraintStore.Clear(file, file.ModelSpace, entityOf);
            return set;
        }

        /// <summary>
        /// Puts the constraints of the file back (<see cref="TakeOut"/>) beside those the copies brought: the copies' own under
        /// the names and expressions the file had, those that tie what was not taken into the edit as they were, on the copy
        /// where one end of them was replaced. What the edit changed is followed: the objects of the file tied to it move.
        /// Throws <see cref="CannotSatisfy"/> where no place meets them all.
        /// </summary>
        /// <param name="document">The drawing the edit was made in.</param>
        /// <param name="file">The file, the copies in its model space.</param>
        /// <param name="was">The constraints it had.</param>
        /// <param name="copies">What stands for each object of the file that was in the working set, by the handle it had there; null for one that is gone.</param>
        /// <param name="geometric">Whether the drawing of the edit held the geometric constraints of the copies.</param>
        /// <param name="dimensional">Whether it held the dimensional ones, which a copy scaled does not keep.</param>
        internal static void PutBack(
            CadDocument document,
            DxfDatabase file,
            CadConstraintSet was,
            IReadOnlyDictionary<string, DxfEntity> copies,
            bool geometric,
            bool dimensional
        )
        {
            IReadOnlyDictionary<string, DxfEntity> own = Standing(file);
            var work = new Work
            {
                Document = document,
                Space = new CadSpace(document, file.ModelSpace.Name, true, file.ModelSpace, null),
                Own = own,
            };
            CadConstraintSet set = work.Set = CadConstraintStore.Read(file, file.ModelSpace, work.Entity);

            if (set.Refusal != null)
            {
                throw new InvalidOperationException(set.Refusal);
            }

            HashSet<string> changed = GiveNamesBack(set, was, copies);

            foreach (CadGeoConstraint constraint in was.Geometric)
            {
                if (Refs(constraint.Refs, copies, geometric) is List<CadRef> refs)
                {
                    set.Geometric.Add(
                        new CadGeoConstraint(constraint.Kind, refs) { Side = constraint.Side, Place = constraint.Place }
                    );
                }
            }

            foreach (CadDimConstraint constraint in was.Dimensional)
            {
                if (Refs(constraint.Refs, copies, dimensional) is List<CadRef> refs)
                {
                    set.Dimensional.Add(
                        new CadDimConstraint(constraint.Kind, refs, constraint.Name)
                        {
                            Direction = constraint.Direction,
                            Dynamic = constraint.Dynamic,
                            NameFormat = constraint.NameFormat,
                            IsReference = constraint.IsReference,
                            DimensionHandle =
                                constraint.DimensionHandle != null
                                && copies.TryGetValue(constraint.DimensionHandle, out DxfEntity shown)
                                    ? shown?.Handle
                                    : constraint.DimensionHandle,
                        }
                    );
                }
                else if (
                    constraint.DimensionHandle != null
                    && own.TryGetValue(constraint.DimensionHandle, out DxfEntity left)
                )
                {
                    left.Erase();
                }
            }

            // The user's parameters, those of the constraints put back and those an expression reads, as an erased length one
            // reads stays a parameter.
            var needed = new Queue<string>(
                was.Parameters.Where(p => p.IsUser).Select(p => p.Name).Concat(set.Dimensional.Select(d => d.Name))
            );

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            while (needed.Count > 0)
            {
                string name = needed.Dequeue();
                CadParameter parameter = set.Parameter(name);

                if (parameter == null && (parameter = was.Parameter(name)) != null)
                {
                    set.Parameters.Add(parameter);
                }

                if (parameter != null && seen.Add(name))
                {
                    CadConstraintExpression.NamesIn(parameter.Expression).ForEach(needed.Enqueue);
                }
            }

            foreach (string handle in set.Handles())
            {
                if (!work.Take(handle))
                {
                    RemoveOn(work, handle, null);
                }
            }

            RemoveMissingSegments(work, null);

            Dictionary<string, double> values = set.Parameters.ToDictionary(p => p.Name, p => p.Value);

            if (!Evaluate(set, out string error))
            {
                throw new InvalidOperationException(error);
            }

            changed.UnionWith(set.Parameters.Where(p => p.Value != values[p.Name]).Select(p => p.Name));
            var pinned = new HashSet<string>(
                copies.Values.Where(c => c?.Handle != null).Select(c => c.Handle),
                StringComparer.OrdinalIgnoreCase
            );
            CadSolveResult result = Solve(work, pinned, null);

            if (!result.Succeeded)
            {
                throw new InvalidOperationException(CannotSatisfy);
            }

            foreach (KeyValuePair<string, double[]> pair in result.Values)
            {
                CadShape before = work.Shapes[pair.Key];

                if (CadConstraintShapes.Differ(before.Values, pair.Value))
                {
                    CadConstraintShapes.Apply(work.Entity(pair.Key), before, pair.Value);
                    work.Shapes[pair.Key] = before.WithValues(pair.Value);
                    changed.UnionWith(
                        set.Dimensional.Where(d =>
                                d.Refs.Exists(r =>
                                    string.Equals(r.Handle, pair.Key, StringComparison.OrdinalIgnoreCase)
                                )
                            )
                            .Select(d => d.Name)
                    );
                }
            }

            foreach (CadDimConstraint constraint in set.Dimensional.Where(d => changed.Contains(d.Name)))
            {
                if (
                    constraint.DimensionHandle != null
                    && work.Entity(constraint.DimensionHandle) is DxfDimension dimension
                )
                {
                    CadCommands.RefreshConstraintDimension(work, constraint, dimension);
                }
            }

            NoteWritten(work.Document, file.ModelSpace);
            CadConstraintStore.Write(file, file.ModelSpace, set, work.Shapes, work.Entity, work.Document.TextWidth);
        }

        /// <summary>
        /// Takes the constraints on the copies the end of a reference edit erased out of the drawing, with their dimensions and
        /// parameters. The copies are no longer known by their handles then, so each space that holds constraints is looked through.
        /// </summary>
        internal static void FollowErased(CadDocument document, IEnumerable<string> erased, List<string> notices)
        {
            if (!HoldsAny(document.Database))
            {
                return;
            }

            var gone = new SortedSet<string>(erased, StringComparer.OrdinalIgnoreCase);
            var none = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (CadSpace space in document.AllSpaces)
            {
                if (gone.Count > 0 && CadConstraintStore.NetworkOf(space.Block) != null)
                {
                    FollowSpace(document, space, none, gone, new List<CadEditRecord>(), notices);
                }
            }
        }

        private static IReadOnlyDictionary<string, DxfEntity> Standing(DxfDatabase file)
        {
            var own = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfEntity entity in file.ModelSpace)
            {
                if (entity.Handle != null && !entity.IsErased)
                {
                    own[entity.Handle] = entity;
                }
            }

            return own;
        }

        /// <summary>
        /// What a constraint of the file ties now; null where one of its objects is gone, and where all of them were in the
        /// working set, which held the constraint (<paramref name="held"/>): there it is what the edit left of it.
        /// </summary>
        private static List<CadRef> Refs(List<CadRef> refs, IReadOnlyDictionary<string, DxfEntity> copies, bool held)
        {
            if (held && refs.TrueForAll(r => copies.ContainsKey(r.Handle)))
            {
                return null;
            }

            var now = new List<CadRef>(refs.Count);

            foreach (CadRef r in refs)
            {
                if (!copies.TryGetValue(r.Handle, out DxfEntity copy))
                {
                    now.Add(r);
                }
                else if (copy == null)
                {
                    return null;
                }
                else
                {
                    now.Add(new CadRef(copy.Handle, r.Segment, r.Part));
                }
            }

            return now;
        }

        /// <summary>
        /// Gives the lengths the copies brought the names they had in the file, which the drawing of the edit may have had taken
        /// (d1 came back d3), and those made in the edit a name the file does not have. An expression that read a parameter the
        /// edit did not hold (d1 = Wide*8, its value there) is the file's again where its value is the same. Gives the names
        /// whose dimensions say something else now.
        /// </summary>
        private static HashSet<string> GiveNamesBack(
            CadConstraintSet set,
            CadConstraintSet was,
            IReadOnlyDictionary<string, DxfEntity> copies
        )
        {
            var original = new Dictionary<string, CadParameter>(StringComparer.OrdinalIgnoreCase);

            foreach (CadDimConstraint constraint in was.Dimensional)
            {
                if (
                    constraint.DimensionHandle != null
                    && copies.TryGetValue(constraint.DimensionHandle, out DxfEntity copy)
                    && copy?.Handle != null
                )
                {
                    original[copy.Handle] = was.Parameter(constraint.Name);
                }
            }

            var taken = new HashSet<string>(was.Parameters.Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
            taken.UnionWith(set.Parameters.Select(p => p.Name));
            var renamed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (CadDimConstraint constraint in set.Dimensional)
            {
                CadParameter before =
                    constraint.DimensionHandle != null
                    && original.TryGetValue(constraint.DimensionHandle, out CadParameter found)
                        ? found
                        : null;
                string name = before?.Name;

                if (before == null)
                {
                    name = constraint.Name;

                    for (int i = 1; was.Parameter(name) != null; i++)
                    {
                        string free = CadDimConstraint.PrefixOf(constraint.Kind) + i;
                        name = taken.Add(free) ? free : name;
                    }
                }

                if (!string.Equals(name, constraint.Name, StringComparison.OrdinalIgnoreCase))
                {
                    renamed[constraint.Name] = name;
                    changed.Add(name);
                }
            }

            foreach (CadParameter parameter in set.Parameters)
            {
                string expression = DxfFile.Renamed(parameter.Expression, renamed);
                parameter.Name = renamed.TryGetValue(parameter.Name, out string name) ? name : parameter.Name;

                if (expression != parameter.Expression)
                {
                    parameter.Expression = expression;
                    changed.Add(parameter.Name);
                }
            }

            foreach (CadDimConstraint constraint in set.Dimensional)
            {
                constraint.Name = renamed.TryGetValue(constraint.Name, out string name) ? name : constraint.Name;

                if (
                    constraint.DimensionHandle != null
                    && original.TryGetValue(constraint.DimensionHandle, out CadParameter before)
                    && before != null
                    && set.Parameter(constraint.Name) is CadParameter now
                    && !string.Equals(now.Expression, before.Expression, StringComparison.OrdinalIgnoreCase)
                    && !CadConstraintShapes.Differs(now.Value, before.Value)
                    && CadConstraintExpression.NamesIn(before.Expression).Exists(n => set.Parameter(n) == null)
                )
                {
                    now.Expression = before.Expression;
                    changed.Add(now.Name);
                }
            }

            return changed;
        }
    }
}
