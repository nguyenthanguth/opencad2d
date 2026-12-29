using System;
using System.Collections.Generic;
using System.Globalization;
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

        // The objects in the order they were added to each group, by the group's handle: of two a constraint ties, the one
        // added first stays. Not kept in the drawing: opened again, the order the constraint names them in stands for it.
        private Dictionary<ulong, List<CadRef>> _order;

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

        // Lists a group made by AddDBObject in the network of the space the network is of. The app writes the constraints
        // of a space into one group, so that a second one is refused.
        internal void ListGroup(ObjectId network, DxfDBObject group)
        {
            DxfBlockTableRecord space = Opened()
                .Spaces.Select(s => s.Block)
                .FirstOrDefault(b => NetworkId(b) == network)
                ?? throw new Exception(ErrorStatus.NotImplementedYet, "A group is listed in the network of a space.");

            if (GroupOf(space) != null)
            {
                throw new Exception(
                    ErrorStatus.NotImplementedYet,
                    "A space has one constraint group here: constrain in the one it lists."
                );
            }

            Write(new CadEditRecord(CadEditRecordKind.TableChanged, null), () =>
                CadConstraintStore.ListGroup(Drawing, space, group)
            );
        }

        private CadDocument Opened() => _document ?? CadDocument.From(Drawing);

        // The constraint group the network of a space lists; null where it lists none.
        private DxfDBObject GroupOf(DxfBlockTableRecord space)
        {
            foreach (string handle in CadCenterMarks.ActionsOf(Drawing, DxfNetworkOf(space)))
            {
                if (
                    Drawing.TryGetObject(handle, out DxfDBObject found)
                    && !found.IsErased
                    && CadRecordType.Of(found) == "ACDBASSOC2DCONSTRAINTGROUP"
                )
                {
                    return found;
                }
            }

            return null;
        }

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

            _order ??= new Dictionary<ulong, List<CadRef>>();

            if (!_order.TryGetValue(group, out List<CadRef> order))
            {
                _order[group] = order = new List<CadRef>();
            }

            held.Add(reference);
            order.Add(reference);
            TransactionManager.WhenAborted(() =>
            {
                held.Remove(reference);
                order.Remove(reference);
            });
        }

        internal void GeometryWritten(ulong group, CadRef[] refs)
        {
            if (_added != null && _added.TryGetValue(group, out List<CadRef> held))
            {
                held.RemoveAll(r => refs.Any(r.SameObject));
            }
        }

        // Whether the object of the second reference was added before the first's; one in the drawing already was added
        // before any this run added.
        private bool SecondAddedFirst(ulong group, IReadOnlyList<CadRef> refs)
        {
            if (refs.Count != 2 || _order == null || !_order.TryGetValue(group, out List<CadRef> order))
            {
                return false;
            }

            int first = order.FindIndex(refs[0].SameObject);
            int second = order.FindIndex(refs[1].SameObject);
            return first >= 0 && second < first;
        }

        internal void Pending(ulong group, CadGeoKind kind, CadRef[] refs) =>
            (_unsolved ??= new List<(ulong, CadGeoKind, CadRef[])>()).Add((group, kind, refs));

        // Puts a constraint on as the commands do and moves nothing; the reason where it is not, empty where nothing is to
        // be said.
        internal string Constrain(ulong group, CadConstraints.Work work, CadGeoConstraint constraint)
        {
            // Where others wait, the solve starts from where it left their objects, as the group keeps them.
            if (_unsolved?.Any(u => u.Group == group) == true || CadConstraintStore.Waits(Find(group)))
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
            bool second = SecondAddedFirst(group, constraint.Refs);
            Solving(work, session =>
                why = CadCommands.ConstrainForTool(session, work, constraint, later: true, secondAddedFirst: second)
            );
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
            work.Set.Unevaluated = Waiting(work, GroupOf(work.Space.Block)).Count > 0;
            Rewrite(work, gone.Refs[0].Handle);
        }

        // Writes the constraints of a space as the set holds them, nothing moved.
        private void Rewrite(CadConstraints.Work work, string changed)
        {
            RefuseIfOver();
            OnOwner(() =>
            {
                Edit?.Start();
                CadEditResult done = work.Document.ApplyEdit(
                    "GEOMCONSTRAINT",
                    new[]
                    {
                        changed == null
                            ? new CadEditRecord(CadEditRecordKind.TableChanged, null)
                            : new CadEditRecord(CadEditRecordKind.PropertyChanged, changed, CadConstraints.OwnProperty),
                    },
                    _ => CadConstraints.Write(work)
                );

                if (!done.Succeeded)
                {
                    throw new Exception(ErrorStatus.InvalidInput, done.Message);
                }
            });
        }

        // The constraints of a group that wait: those added since the last evaluation, and where the drawing has the group
        // waiting, saved and opened again or its evaluation taken back, those not met. In the order of the group.
        private List<CadGeoConstraint> Waiting(CadConstraints.Work work, DxfDBObject group)
        {
            bool marked = CadConstraintStore.Waits(group);
            var added = new HashSet<CadGeoConstraint>(
                (_unsolved ?? new())
                    .Where(u => Find(u.Group) == group)
                    .Select(u => CadCommands.Same(work.Set, u.Kind, u.Refs))
                    .Where(g => g != null)
            );
            return work
                .Set.Geometric.Where(g =>
                    g.Refs.All(r => work.Take(r.Handle))
                    && (added.Contains(g) || marked && !CadConstraintSolver.Meets(work.Set, work.Shapes, g, null, 0.0))
                )
                .ToList();
        }

        // Takes off what an object erased, or taken out of the plane, was tied by. In a drawing the app shows an edit does
        // so as it is made; nothing follows the edits of one in the background.
        private void DropLost(CadDocument document, CadSpace space)
        {
            CadConstraints.Work work = CadConstraints.Open(document, space, true);
            List<string> lost = work
                .Set.Handles()
                .Where(h => work.Entity(h) is not { IsErased: false } || work.Set.LeftPlane.Contains(h))
                .ToList();

            if (lost.Count == 0 || work.Set.Refusal != null)
            {
                return;
            }

            Solving(work, _ =>
            {
                CadConstraints.Drop(work, lost);
                Rewrite(work, work.Set.Geometric.FirstOrDefault()?.Refs[0].Handle);
            });
        }

        // Solves what waits, as AutoCAD 2021 does at an evaluation.
        internal void EvaluateConstraints()
        {
            if (!CadConstraints.HoldsAny(Drawing))
            {
                _unsolved = null;
                return;
            }

            CadDocument document = Opened();

            foreach (CadSpace space in document.Spaces.ToList())
            {
                if (GroupOf(space.Block) == null)
                {
                    continue;
                }

                if (_document == null)
                {
                    DropLost(document, space);
                }

                if (GroupOf(space.Block) is not { } held)
                {
                    continue;
                }

                bool marked = CadConstraintStore.Waits(held);

                if (!marked && _unsolved?.Any(u => Find(u.Group) == held) != true)
                {
                    continue;
                }

                CadConstraints.Work work = CadConstraints.Open(document, space);

                if (work.Set.Refusal != null)
                {
                    continue;
                }

                List<CadGeoConstraint> waiting = Waiting(work, held);

                if (waiting.Count > 0)
                {
                    Solving(work, session =>
                    {
                        ulong group = ulong.Parse(held.Handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                        CadEditResult done = CadCommands.EvaluateForTool(session, work, waiting, g =>
                            SecondAddedFirst(group, g.Refs)
                        );

                        if (!done.Succeeded)
                        {
                            throw new InvalidOperationException(done.Message);
                        }
                    });
                }
                else if (marked && work.Set.Geometric.Count > 0)
                {
                    // Met as it stands: the group waits no longer.
                    Rewrite(work, work.Set.Geometric[0].Refs[0].Handle);
                }
            }

            // What U or an abort took back, or what went with its object, leaves nothing to solve.
            _unsolved = null;
        }
    }
}
