using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    // The geometric constraints a tool puts on, by the app's own code.
    public sealed partial class Database
    {
        // The objects added to a group that no constraint is on yet, by the group's handle.
        private Dictionary<ulong, List<CadRef>> _added;

        // The constraints written and not yet evaluated, in the order added.
        private List<(ulong Group, CadGeoKind Kind, CadRef[] Refs)> _unsolved;

        /// <summary>Puts a new constraint group into the drawing; a network lists it with <see cref="AssocNetwork.AddAction"/>.</summary>
        /// <param name="appendIt">A group in no drawing.</param>
        /// <returns>Its id.</returns>
        /// <exception cref="Runtime.Exception">
        /// eNotImplementedYet for any other object: an object is put in by its own table or dictionary; eAlreadyInDb for one
        /// in a drawing.
        /// </exception>
        public ObjectId AddDBObject(DBObject appendIt)
        {
            ArgumentNullException.ThrowIfNull(appendIt);

            if (appendIt is not Assoc2dConstraintGroup)
            {
                throw new Exception(ErrorStatus.NotImplementedYet, "Only a constraint group is added on its own.");
            }

            if (appendIt.Home != null)
            {
                throw new Exception(ErrorStatus.AlreadyInDB);
            }

            RefuseIfOver();

            if (!CadConstraints.CanHold(Drawing))
            {
                throw new Exception(ErrorStatus.NotImplementedYet, "A drawing of before R2010 holds no constraints.");
            }

            DxfDBObject made = null;
            Write(new CadEditRecord(CadEditRecordKind.TableChanged, null), () =>
                made = CadConstraintStore.MakeGroup(Drawing)
            );
            Adopt(appendIt, made);
            return appendIt.ObjectId;
        }

        // Lists a group made by AddDBObject in the network of the space the network is of.
        internal void ListGroup(ObjectId network, DxfDBObject group)
        {
            DxfBlockTableRecord space = Opened()
                .Spaces.Select(s => s.Block)
                .FirstOrDefault(b => NetworkId(b) == network)
                ?? throw new Exception(ErrorStatus.NotImplementedYet, "A group is listed in the network of a space.");
            Write(new CadEditRecord(CadEditRecordKind.TableChanged, null), () =>
                CadConstraintStore.ListGroup(Drawing, space, group)
            );
        }

        private CadDocument Opened() => _document ?? CadDocument.From(Drawing);

        internal DxfEntity EntityOf(string handle) =>
            Drawing.TryGetObject(handle, out DxfDBObject found) && found is DxfEntity { IsErased: false } entity
                ? entity
                : throw new Exception(ErrorStatus.WasErased);

        internal bool IsLocked(string layer) => CadLayerEditor.IsLocked(Drawing, layer);

        // Whether a dependency of the group is on the object.
        internal bool IsTiedTo(DxfEntity entity, DxfDBObject group) =>
            entity
                .GetPersistentReactorIds()
                .Any(id =>
                    Drawing.TryGetObject(id, out DxfDBObject found)
                    && string.Equals(found.OwnerHandle, group.Handle, StringComparison.OrdinalIgnoreCase)
                );

        internal List<CadConstraintNode> NodesOf(DxfDBObject group) =>
            CadConstraintStore.Nodes(Drawing, group, h =>
                Drawing.TryGetObject(h, out DxfDBObject found) ? found as DxfEntity : null
            );

        internal string ClassOfConstrained(CadRef reference)
        {
            CadShape shape = CadConstraintShapes.Of(EntityOf(reference.Handle));
            return shape?.RoundOf(reference).Kind switch
            {
                CadShapeKind.Circle => "AcConstrainedCircle",
                CadShapeKind.Arc => "AcConstrainedArc",
                CadShapeKind.Ellipse => "AcConstrainedEllipse",
                CadShapeKind.Spline => "AcConstrainedSpline",
                _ => "AcConstrainedBoundedLine",
            };
        }

        // The space whose network lists a group, with its constraints as they are read; nulls where none does.
        internal (CadSpace Space, CadConstraints.Work Work) ConstraintsOf(DxfDBObject group)
        {
            CadDocument document = Opened();
            CadSpace space = SpaceOfGroup(group, document);
            return space == null ? (null, null) : (space, CadConstraints.Open(document, space));
        }

        internal CadSpace SpaceOfGroup(DxfDBObject group) => SpaceOfGroup(group, Opened());

        private CadSpace SpaceOfGroup(DxfDBObject group, CadDocument document) =>
            document.Spaces.FirstOrDefault(s =>
                CadCenterMarks
                    .ActionsOf(Drawing, DxfNetworkOf(s.Block))
                    .Contains(group.Handle, StringComparer.OrdinalIgnoreCase)
            );

        private DxfDBObject DxfNetworkOf(DxfBlockTableRecord block) =>
            NetworkId(block) is { IsNull: false } id ? Find(id.Number) : null;

        internal IReadOnlyList<CadRef> GeometryAdded(ulong group) =>
            _added != null && _added.TryGetValue(group, out List<CadRef> held) ? held : Array.Empty<CadRef>();

        internal void AddGeometry(ulong group, CadRef reference)
        {
            _added ??= new Dictionary<ulong, List<CadRef>>();

            if (!_added.TryGetValue(group, out List<CadRef> held))
            {
                _added[group] = held = new List<CadRef>();
            }

            held.Add(reference);
            TransactionManager.WhenAborted(() => held.Remove(reference));
        }

        internal void GeometryWritten(ulong group, CadRef[] refs)
        {
            if (_added != null && _added.TryGetValue(group, out List<CadRef> held))
            {
                held.RemoveAll(r => refs.Any(r.SameObject));
            }
        }

        internal void Pending(ulong group, CadGeoKind kind, CadRef[] refs) =>
            (_unsolved ??= new List<(ulong, CadGeoKind, CadRef[])>()).Add((group, kind, refs));

        // Puts a constraint on as the commands do and moves nothing; the reason where it is not, empty where nothing is to
        // be said.
        internal string Constrain(ulong group, CadConstraints.Work work, CadGeoConstraint constraint)
        {
            // Where others wait, the solve starts from where it left their objects, as the group keeps them.
            if (_unsolved?.Any(u => u.Group == group) == true)
            {
                foreach (string handle in work.Shapes.Keys.ToList())
                {
                    CadShape shape = work.Shapes[handle];

                    if (
                        work.Set.Cached.TryGetValue(handle, out Dictionary<int, double> cached)
                        && cached.Keys.All(i => i < shape.Values.Length)
                    )
                    {
                        double[] values = (double[])shape.Values.Clone();

                        foreach (KeyValuePair<int, double> number in cached)
                        {
                            values[number.Key] = number.Value;
                        }

                        work.Shapes[handle] = shape.WithValues(values);
                    }
                }
            }

            string why = null;
            Solving(work, session => why = CadCommands.ConstrainForTool(session, work, constraint, later: true));
            return why;
        }

        // A solve of the app's own, part of the open transaction where there is one.
        private void Solving(CadConstraints.Work work, Action<CadCommandSession> solve)
        {
            RefuseIfOver();
            OnOwner(() =>
            {
                // A transaction that has written nothing yet takes this edit in, so that its abort takes it back.
                Edit?.Start();
                CadCommandSession session = HostApplicationServices.SessionFor(work.Document)
                    ?? new CadCommandSession(work.Document, new CadCommandRegistry(), attachFieldVariable: false);
                Refusals.Run(() => solve(session));
            });
        }

        internal void Unconstrain(CadConstraints.Work work, CadGeoConstraint gone)
        {
            work.Set.Geometric.Remove(gone);
            work.Set.KeepsGroup = true;
            Rewrite(work, gone);
        }

        // Writes the constraints of a space as the set holds them, nothing moved.
        private void Rewrite(CadConstraints.Work work, CadGeoConstraint changed)
        {
            RefuseIfOver();
            work.Set.Unevaluated = _unsolved?.Any(u => CadCommands.Same(work.Set, u.Kind, u.Refs) != null) == true;
            OnOwner(() =>
            {
                Edit?.Start();
                CadEditResult done = work.Document.ApplyEdit(
                    "GEOMCONSTRAINT",
                    new[]
                    {
                        new CadEditRecord(
                            CadEditRecordKind.PropertyChanged,
                            changed.Refs[0].Handle,
                            CadConstraints.OwnProperty
                        ),
                    },
                    _ => CadConstraints.Write(work)
                );

                if (!done.Succeeded)
                {
                    throw new Exception(ErrorStatus.InvalidInput, done.Message);
                }
            });
        }

        // Solves what was added since the last evaluation.
        internal void EvaluateConstraints()
        {
            if (_unsolved == null)
            {
                return;
            }

            List<(ulong Group, CadGeoKind Kind, CadRef[] Refs)> unsolved = _unsolved;
            _unsolved = null;

            // What U or an abort took back, or what went with its object, leaves nothing to solve.
            foreach (
                IGrouping<ulong, (ulong Group, CadGeoKind Kind, CadRef[] Refs)> of in unsolved.GroupBy(u => u.Group)
            )
            {
                if (Find(of.Key) is not { IsErased: false } held || ConstraintsOf(held) is not ({ }, { } work))
                {
                    continue;
                }

                List<CadGeoConstraint> waiting = of.Select(u => CadCommands.Same(work.Set, u.Kind, u.Refs))
                    .Where(g => g != null && g.Refs.All(r => work.Take(r.Handle)))
                    .Distinct()
                    .ToList();

                if (waiting.Count == 0)
                {
                    continue;
                }

                Solving(work, session =>
                {
                    CadEditResult done = CadCommands.EvaluateForTool(session, work, waiting);

                    if (!done.Succeeded)
                    {
                        throw new InvalidOperationException(done.Message);
                    }
                });
            }
        }
    }
}
