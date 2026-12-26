using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>Writing objects: the queued inserts, modifies and deletes of a client, applied as one undo step.</summary>
    public sealed partial class CadRemoteServer
    {
        /// <summary>The name of the undo step a commit makes, as the Undo list and U show it.</summary>
        private const string StepName = "REMOTE";

        private enum StepKind
        {
            Insert,
            Modify,
            Delete,
            AddLayer,
            ModifyLayer,
            Records,
        }

        private sealed class Step
        {
            public StepKind Kind;
            public string Handle;
            public DxfEntity Entity;
            public CadSpace Space;
            public JsonObject Layer;
            public JsonObject Tables;
        }

        private static DxfDatabase ParseFragment(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            try
            {
                return DxfDatabase.Parse(text);
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                throw new Refusal("The member fragment is not a drawing: " + FirstLine(exception));
            }
        }

        private JsonObject Commit(CadDocument document, JsonObject request, CadRemoteToolRun run = null)
        {
            DxfDatabase fragment = ParseFragment(request.GetString("fragment"));
            var byReference = new Dictionary<string, DxfEntity>(StringComparer.Ordinal);

            if (fragment != null)
            {
                foreach (DxfEntity entity in fragment.ModelSpace)
                {
                    if (!string.IsNullOrEmpty(entity.Handle))
                    {
                        byReference[entity.Handle] = entity;
                    }
                }
            }

            // A command running holds the drawing's undo group open: an edit now would be taken back with the command's Esc.
            CadCommandSession session = _host.SessionOf(document);

            // A run's commits are made in its own command's undo step, which is the one group open, so they are taken back with
            // its Esc: only in the drawing it works in.
            if (run != null && !ReferenceEquals(document, run.Document))
            {
                throw new Refusal(
                    "The run "
                        + run.Id
                        + " of "
                        + run.Name
                        + " works in the drawing "
                        + run.Document.Title
                        + ": a commit into "
                        + document.Title
                        + " would not be part of its undo step."
                );
            }

            if (run == null)
            {
                RefuseIfBusy(document, session, "Nothing was changed.");
            }

            // A block the client read as its attribute definitions alone (objectsShallow) is only a name for the drawing that has the
            // block: made in one that has not, it would be a block with no objects.
            foreach (object item in request.GetArray("stubs"))
            {
                if (item is string stub && !document.Database.BlockTable.Has(stub))
                {
                    throw new Refusal(
                        "The drawing "
                            + document.Title
                            + " has no block "
                            + stub
                            + ", and the object came with that block's attribute definitions only (it was read with GetObjectsByHandle): the block would be made with no objects in it. Read the object with GetObject or GetObjects, which bring the whole block, or make the block in the drawing first."
                    );
                }
            }

            // Every step is checked before any is applied, so that one that cannot be made changes nothing.
            var steps = new List<Step>();
            var planned = new List<CadEditRecord>();
            var edits = new List<EditStep>();
            var editOps = new List<JsonObject>();
            var deleted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var modified = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);
            var layerLocks = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var layersAdded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var lockedDeletes = new List<DxfEntity>();
            HashSet<string> linetypesAdded = LinetypesAdded(request);

            foreach (object item in request.GetArray("operations"))
            {
                var operation = (JsonObject)item;
                string kind = operation.GetString("op");
                string handle = operation.GetString("handle");

                switch (kind)
                {
                    case "addLayer":
                        Step addedLayer = PlanNewLayer(
                            document,
                            operation.GetObject("layer"),
                            layersAdded,
                            linetypesAdded
                        );
                        layerLocks[addedLayer.Layer.GetString("name").Trim()] = addedLayer.Layer.GetBool("locked");
                        steps.Add(addedLayer);
                        break;
                    case "modifyLayer":
                        Step changedLayer = PlanLayerLook(
                            document,
                            operation.GetObject("layer"),
                            planned,
                            linetypesAdded
                        );

                        // A modify that leaves "locked" out leaves the layer as it is: its lock stays what the drawing has.
                        if (changedLayer.Layer.Get("locked") != null)
                        {
                            layerLocks[changedLayer.Layer.GetString("name").Trim()] = changedLayer.Layer.GetBool(
                                "locked"
                            );
                        }

                        steps.Add(changedLayer);
                        break;
                    case "records":
                        steps.Add(PlanRecords(fragment, operation.GetObject("tables")));
                        break;
                    case "insert":
                        DxfEntity added = Sent(byReference, operation);
                        CheckBlock(document, fragment, added);
                        steps.Add(
                            new Step
                            {
                                Kind = StepKind.Insert,
                                Entity = added,
                                Space = SpaceNamed(document, operation.GetString("layout")),
                            }
                        );
                        break;
                    case "modify":
                        Existing(document, handle);
                        DxfEntity changed = Sent(byReference, operation);
                        CheckBlock(document, fragment, changed);
                        modified[handle] = changed;
                        steps.Add(
                            new Step
                            {
                                Kind = StepKind.Modify,
                                Handle = handle,
                                Entity = changed,
                            }
                        );
                        planned.Add(new CadEditRecord(CadEditRecordKind.Reshaped, handle, "Remote"));
                        break;
                    case "delete":
                        DxfEntity toDelete = Existing(document, handle);

                        if (operation.GetBool("refuseLocked"))
                        {
                            lockedDeletes.Add(toDelete);
                        }

                        if (!deleted.Add(handle))
                        {
                            throw new Refusal("The object " + handle + " is erased by the same commit.");
                        }

                        steps.Add(new Step { Kind = StepKind.Delete, Handle = handle });
                        planned.Add(new CadEditRecord(CadEditRecordKind.Erased, handle, "Remote"));
                        break;
                    case "transform":
                    case "offset":
                        editOps.Add(operation);
                        break;
                    default:
                        throw new Refusal("OpenCAD2D does not know the change " + kind + ".");
                }
            }

            // An object modified cannot be one the same commit erases: it would find nothing to write to.
            foreach (Step step in steps)
            {
                if (step.Kind == StepKind.Modify && deleted.Contains(step.Handle))
                {
                    throw new Refusal("The object " + step.Handle + " is erased by the same commit.");
                }
            }

            // A refuseLocked delete looks at the locks the layers have once the commit is made: the layer steps are applied before
            // the object steps, whatever the order they were written in.
            foreach (DxfEntity toDelete in lockedDeletes)
            {
                string deleteLayer = modified.TryGetValue(toDelete.Handle, out DxfEntity modDelete)
                    ? modDelete.Layer
                    : toDelete.Layer;
                bool deleteLocked = layerLocks.TryGetValue(deleteLayer, out bool plannedDeleteLock)
                    ? plannedDeleteLock
                    : CadLayerEditor.IsLocked(document.Database, deleteLayer);

                if (deleteLocked)
                {
                    throw new Refusal("The object " + toDelete.Handle + " is on the locked layer " + deleteLayer + ".");
                }
            }

            // Plan edits after layers and object steps so effective layer locks, deletions, and geometry changes are checked.
            var erasedByEdit = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var transformed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (JsonObject operation in editOps)
            {
                EditStep edit = PlanEdit(
                    document,
                    session,
                    operation,
                    deleted,
                    erasedByEdit,
                    modified,
                    transformed,
                    layerLocks
                );
                edits.Add(edit);
                planned.AddRange(edit.Plan.Planned);
            }

            var records = steps.Where(s => s.Kind == StepKind.Records).ToList();
            var layers = steps.Where(s => s.Kind == StepKind.AddLayer || s.Kind == StepKind.ModifyLayer).ToList();
            steps.RemoveAll(s =>
                s.Kind == StepKind.Records || s.Kind == StepKind.AddLayer || s.Kind == StepKind.ModifyLayer
            );
            var inserted = new JsonArray();
            CadEditResult result = document.ApplyEdit(StepName, planned, scope =>
                Apply(document, scope, records, layers, steps, fragment, inserted, edits)
            );

            if (!result.Succeeded)
            {
                throw new Refusal(result.Message);
            }

            JsonObject answer = Shown(document).Set("handles", inserted);
            return edits.Count == 0
                ? answer
                : Edited(document, answer, edits, request.GetBool("shallow"), request.GetBool("handlesOnly"));
        }

        /// <summary>One edit operation of a commit: the plan, and the handles it works on.</summary>
        private sealed class EditStep
        {
            public CadEditPlan Plan;
            public IReadOnlyList<string> Handles;
        }

        /// <summary>
        /// Plans the edit operation <c>transform</c> or <c>offset</c> of a commit, checking it as <see cref="CadEditor"/> checks
        /// its call, so that a refusal changes nothing: the objects are the drawing's, not erased, in a space and not on a locked
        /// layer, and the numbers are those the call takes. Its writing runs with the commit's, after the queued changes.
        /// </summary>
        private static EditStep PlanEdit(
            CadDocument document,
            CadCommandSession session,
            JsonObject operation,
            HashSet<string> deleted,
            HashSet<string> erasedByEdit,
            Dictionary<string, DxfEntity> modified,
            HashSet<string> transformed,
            Dictionary<string, bool> layerLocks
        )
        {
            string kind = operation.GetString("op");
            var handles = new List<string>();
            var seenHandles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            List<object> named =
                kind == "offset" ? new List<object> { operation.GetString("handle") } : operation.GetArray("handles");

            foreach (object item in named)
            {
                DxfEntity entity = item is string handle ? document.FindEntity(handle) : null;

                if (entity == null)
                {
                    throw new Refusal("The drawing " + document.Title + " has no object " + (item as string) + ".");
                }

                if (deleted.Contains(entity.Handle) || erasedByEdit.Contains(entity.Handle))
                {
                    throw new Refusal("The object " + entity.Handle + " is erased by the same commit.");
                }

                string effectiveLayer = modified.TryGetValue(entity.Handle, out DxfEntity modEntity)
                    ? modEntity.Layer
                    : entity.Layer;
                bool effectiveLocked = layerLocks.TryGetValue(effectiveLayer, out bool plannedLock)
                    ? plannedLock
                    : CadLayerEditor.IsLocked(document.Database, effectiveLayer);

                if (effectiveLocked)
                {
                    throw new Refusal(
                        "The object " + entity.Handle + " is on the locked layer " + effectiveLayer + "."
                    );
                }

                if (!CadLayerEditor.IsLocked(document.Database, entity.Layer))
                {
                    string refused = CadEdits.Unfit(document, entity);

                    if (refused != null)
                    {
                        throw new Refusal(refused);
                    }
                }
                else
                {
                    Existing(document, entity.Handle);
                }

                if (seenHandles.Add(entity.Handle))
                {
                    handles.Add(entity.Handle);
                }
            }

            if (kind == "offset" && (modified.ContainsKey(handles[0]) || transformed.Contains(handles[0])))
            {
                throw new Refusal(
                    "The object "
                        + handles[0]
                        + " is changed earlier in the same commit and cannot be offset until that change is committed."
                );
            }

            GeoPoint2 at = new GeoPoint2(operation.GetDouble("x"), operation.GetDouble("y"));
            string how = kind == "offset" ? "offset" : operation.GetString("how");
            bool eraseSource = operation.GetBool("eraseSource");
            CadEditPlan plan = Edit(() =>
            {
                switch (how)
                {
                    case "move":
                        return CadEdits.Move(
                            handles,
                            new GeoVector2(operation.GetDouble("dx"), operation.GetDouble("dy"))
                        );
                    case "copy":
                        return CadEdits.Copy(
                            handles,
                            new GeoVector2(operation.GetDouble("dx"), operation.GetDouble("dy"))
                        );
                    case "rotate":
                        return CadEdits.Rotate(handles, at, operation.GetDouble("angle"));
                    case "scale":
                        return CadEdits.Scale(handles, at, operation.GetDouble("factor"));
                    case "mirror":
                        return CadEdits.Mirror(
                            session,
                            handles,
                            at,
                            new GeoPoint2(operation.GetDouble("x2"), operation.GetDouble("y2")),
                            eraseSource
                        );
                    case "offset":
                        return CadEdits.OffsetBy(
                            session,
                            document.FindEntity(handles[0]) as DxfCurve ?? throw new Refusal(CadEdits.CannotOffset),
                            operation.GetBool("through") ? (double?)null : operation.GetDouble("distance"),
                            at,
                            eraseSource
                        );
                    default:
                        throw new Refusal(
                            "OpenCAD2D does not know the transform "
                                + operation.GetString("how")
                                + ": it is of an older version."
                        );
                }
            });

            if (how == "offset" && eraseSource)
            {
                erasedByEdit.Add(handles[0]);
            }
            else if (how == "move" || how == "rotate" || how == "scale" || (how == "mirror" && eraseSource))
            {
                foreach (string h in handles)
                {
                    transformed.Add(h);
                }
            }

            return new EditStep { Plan = plan, Handles = handles };
        }

        /// <summary>
        /// Adds to the answer of a commit what its edit operations gave: for each, in order, the handles of what it gives back
        /// (<c>edited</c>), and the objects of all of them as <c>get</c> answers (<c>objects</c>), or as <c>objectsShallow</c> answers
        /// where the request says <c>shallow</c>, so that an INSERT does not bring its block back.
        /// </summary>
        private static JsonObject Edited(
            CadDocument document,
            JsonObject answer,
            List<EditStep> edits,
            bool shallow,
            bool handlesOnly
        )
        {
            var lists = new JsonArray();
            List<DxfEntity> entities = handlesOnly ? null : new List<DxfEntity>();

            foreach (EditStep edit in edits)
            {
                var list = new JsonArray();

                foreach (string handle in edit.Plan.Result)
                {
                    list.Add(handle);

                    if (entities != null)
                    {
                        DxfEntity entity = document.FindEntity(handle);

                        if (entity != null)
                        {
                            entities.Add(entity);
                        }
                    }
                }

                lists.Add(list);
            }

            answer.Set("edited", lists);
            return entities == null ? answer : answer.Set("objects", Pack(document, entities, shallow));
        }

        private static DxfEntity Sent(Dictionary<string, DxfEntity> byReference, JsonObject operation)
        {
            string reference = operation.GetString("ref");

            if (reference == null || !byReference.TryGetValue(reference, out DxfEntity entity))
            {
                throw new Refusal("A change names an object that did not come with it.");
            }

            return entity;
        }

        private static DxfEntity Existing(CadDocument document, string handle)
        {
            DxfEntity entity = handle == null ? null : document.FindEntity(handle);

            if (entity == null || entity.IsErased)
            {
                throw new Refusal("The drawing " + document.Title + " has no object " + handle + ".");
            }

            if (document.FindSpace(handle) == null)
            {
                throw new Refusal(
                    "The object "
                        + handle
                        + " is inside a block of "
                        + document.Title
                        + ", not in a space, and is not changed from outside."
                );
            }

            return entity;
        }

        private static CadSpace SpaceNamed(CadDocument document, string layout, string place = null)
        {
            try
            {
                return CadEntityQuery.SpaceOf(document, layout);
            }
            catch (ArgumentException ex)
            {
                throw new Refusal((place ?? string.Empty) + FirstLine(ex));
            }
        }

        /// <summary>
        /// Refuses an INSERT of a block that is neither in the drawing nor defined in the commit: a block the drawing has is its
        /// own and wins, and one the client defined with objects in it comes with the commit, copied in with the INSERT.
        /// </summary>
        private static void CheckBlock(CadDocument document, DxfDatabase fragment, DxfEntity entity)
        {
            if (entity is DxfBlockReference insert)
            {
                string name = insert.Name;

                if (
                    !name.StartsWith("*", StringComparison.Ordinal)
                    && !document.Database.BlockTable.Has(name)
                    && !Defines(fragment, name)
                )
                {
                    throw new Refusal(
                        "The drawing "
                            + document.Title
                            + " has no block "
                            + name
                            + " for the INSERT to place, and the commit does not define it: make the INSERT from a block of your own that holds objects."
                    );
                }
            }
        }

        /// <summary>Whether the commit's small drawing holds a block of the name with an object in it.</summary>
        private static bool Defines(DxfDatabase fragment, string name)
        {
            if (fragment == null || !fragment.BlockTable.Has(name))
            {
                return false;
            }

            foreach (DxfEntity entity in fragment.BlockTable[name])
            {
                if (!entity.IsErased)
                {
                    return true;
                }
            }

            return false;
        }

        private void Apply(
            CadDocument document,
            CadEditScope scope,
            List<Step> records,
            List<Step> layers,
            List<Step> steps,
            DxfDatabase fragment,
            JsonArray inserted,
            List<EditStep> edits
        )
        {
            // The records the commit adds come before the layers and the objects, which can name them.
            foreach (Step step in records)
            {
                WriteRecords(document, scope, fragment, step.Tables);
            }

            // The layers are made first, so that the objects of the commit can be on them.
            foreach (Step layer in layers)
            {
                WriteLayer(document, scope, layer);
            }

            // The copies of the objects bring layers, linetypes, styles and blocks the objects name, without a word: the names are taken
            // once for the steps, not for each, so that a commit of thousands of objects does not look at every table for each.
            BroughtNames before = BroughtNames.Of(document.Database);
            int i = 0;

            while (i < steps.Count)
            {
                Step step = steps[i];

                if (step.Kind == StepKind.Insert)
                {
                    // Objects inserted one after another into one space are copied together, so that what points to another
                    // among them (a hatch to its boundary) points to its copy.
                    var group = new List<DxfEntity>();

                    while (
                        i < steps.Count
                        && steps[i].Kind == StepKind.Insert
                        && ReferenceEquals(steps[i].Space, step.Space)
                    )
                    {
                        group.Add(steps[i].Entity);
                        i++;
                    }

                    InsertGroup(document, scope, fragment, step.Space, group, inserted);
                    continue;
                }

                // An object whose owner took the change itself is left alone.
                if (!scope.IsHandled(step.Handle))
                {
                    DxfEntity old = document.FindEntity(step.Handle);

                    if (step.Kind == StepKind.Delete)
                    {
                        old.Erase();
                    }
                    else
                    {
                        Replace(document, fragment, old, step);
                    }
                }

                i++;
            }

            before.Record(document, scope);

            // The edits of the commit are written last, on the objects as the queued changes left them.
            foreach (EditStep edit in edits)
            {
                edit.Plan.Write(scope);
            }
        }

        private static void InsertGroup(
            CadDocument document,
            CadEditScope scope,
            DxfDatabase fragment,
            CadSpace space,
            List<DxfEntity> group,
            JsonArray inserted
        )
        {
            // An annotative dimension of another drawing names that drawing's picture blocks: its scales get pictures of their own.
            HashSet<string> held = group.Any(e =>
                e is DxfDimension given && given.Annotative == DxfAnnotativeStates.True
            )
                ? CadCommands.DimensionsHeld(document.Database)
                : null;
            IReadOnlyList<DxfEntity> copies = fragment.WblockCloneObjects(group, space.Block);

            foreach (DxfEntity copy in copies)
            {
                // An MTEXT copied into a drawing of R12 is written as TEXTs and is in no space itself.
                if (string.IsNullOrEmpty(copy.Handle) || copy.IsErased)
                {
                    inserted.Add(null);
                    continue;
                }

                // A dimension made in code comes with a picture block that is empty: the app draws it, as DIM would.
                if (copy is DxfDimension dimension && !dimension.DimBlock.Any(e => !e.IsErased))
                {
                    CadCommands.Redraw(dimension);
                }

                scope.Added(space, copy);
                CadCommands.RealignAdded(document, copy);
                inserted.Add(copy.Handle);
            }

            if (held != null)
            {
                CadCommands.DrawContextPictures(document.Database, held);
            }
        }

        /// <summary>
        /// Writes a changed object over the one of the drawing, which keeps its handle (AutoCAD's <c>HandOverTo</c>): the
        /// object is copied into the drawing first, so that the layers, styles and blocks it needs are brought, and that copy
        /// is what takes the place. A dimension is drawn again, in the picture block it had.
        /// </summary>
        private static void Replace(CadDocument document, DxfDatabase fragment, DxfEntity old, Step step)
        {
            CadSpace space = document.FindSpace(step.Handle);
            DxfEntity made = fragment.WblockCloneObjects(new[] { step.Entity }, space.Block)[0];
            DxfEntity fresh = made.Clone();
            made.Erase();
            DxfBlockTableRecord spare = null;

            // The copy was brought with a picture block of its own; the object keeps the one it had, drawn again below.
            if (fresh is DxfDimension dimension && old is DxfDimension was && was.DimBlock != null)
            {
                spare = dimension.DimBlock;
                dimension.DimBlock = was.DimBlock;
            }

            string keyBefore = CadCommands.StartKey(old);
            GeoPoint3? firstBefore = (old as DxfDBText)?.Position;
            old.HandOverTo(fresh, true, true);

            // A justified text whose words, height or the like the program changed, and whose first point it left as it was, has its first point worked out again.
            if (
                firstBefore.HasValue
                && document.FindEntity(step.Handle) is DxfDBText replaced
                && Math.Abs(replaced.Position.X - firstBefore.Value.X) < 1E-12
                && Math.Abs(replaced.Position.Y - firstBefore.Value.Y) < 1E-12
            )
            {
                CadCommands.RealignIfDriven(document, replaced, keyBefore);
            }

            if (spare != null && spare.IsAnonymous)
            {
                spare.Erase();
            }

            if (document.FindEntity(step.Handle) is DxfDimension drawn)
            {
                CadCommands.Redraw(drawn);
            }
        }
    }
}
