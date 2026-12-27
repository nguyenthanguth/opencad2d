using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// OOPS as AutoCAD's: the objects the last ERASE, BLOCK or WBLOCK took out of the drawing come back, as they were, with
    /// no question and no message. Only the last set comes back: a second OOPS does nothing, and one after an erase that was
    /// undone does nothing either, the objects being there.
    /// </summary>
    /// <remarks>
    /// The objects are put back as they were: each erased entity is unerased in the drawing, with its own handle, in the space it
    /// was erased from, one undo step, so that a group it was in, the dimension that follows it, the hatch bound to it and an
    /// extension dictionary it had are tied to it again. Only where the drawing was read anew since the erase (an undo of a later
    /// command did) are the entities of the erase gone with the old reading; they are then cloned out of the drawing as
    /// it stood before the erase, which the undo list holds (<see cref="ErasedCopy"/>), only when OOPS runs, and put back as copies,
    /// with new handles, and no tie to an object that was not erased with them. An OOPS in a space that is gone (a Block Editor session ended) does nothing.
    /// </remarks>
    internal static partial class CadCommands
    {
        /// <summary>The objects a document's last erase took, with the handles they had and the space they stood in.</summary>
        private sealed class ErasedSet
        {
            public ErasedSet(
                ErasedCopy copy,
                IReadOnlyList<string> handles,
                IReadOnlyList<string> originalHandles,
                string space,
                DxfDatabase sourceDatabase = null,
                IReadOnlyList<DxfEntity> capturedEntities = null,
                IReadOnlyList<DxfEntity> originalEntities = null
            )
            {
                Copy = copy;
                Handles = handles;
                OriginalHandles = originalHandles;
                Space = space;
                SourceDatabase = sourceDatabase;
                CapturedEntities = capturedEntities;
                OriginalEntities = originalEntities;
            }

            /// <summary>The objects kept to be cloned where the drawing was read anew since the erase; null where they could not be kept.</summary>
            public ErasedCopy Copy { get; }

            public IReadOnlyList<string> Handles { get; }

            public IReadOnlyList<string> OriginalHandles { get; }

            public string Space { get; }

            public DxfDatabase SourceDatabase { get; }

            public IReadOnlyList<DxfEntity> CapturedEntities { get; }

            public IReadOnlyList<DxfEntity> OriginalEntities { get; }

            /// <summary>The associations of other objects to the entities erased, to be tied again by OOPS; null for none.</summary>
            public ErasedTies Ties { get; set; }

            /// <summary>The handle of the block record of the space the objects were erased from, so that a layout renamed since still gets them; null where it had none.</summary>
            public string SpaceHandle { get; set; }
        }

        /// <summary>
        /// The objects an erase took, kept for OOPS to bring back as copies where the drawing was read anew since (or an object
        /// cannot be unerased in place). Kept as the drawing stood before the erase, which the undo list holds already, and copied
        /// out of it only when OOPS runs: every ERASE used to copy the objects, and the blocks, dimensions and attributes they
        /// bring, into a drawing of its own, 23.5 s for 1 000 objects of a plan of 309 000, 0.7 s now. Inside an open group that has
        /// written, the state the list holds is no longer the drawing, and a saving of the drawing at each erase would cost more
        /// than the small drawing of the objects did: they are copied into one then, as before.
        /// </summary>
        private sealed class ErasedCopy
        {
            private readonly CadDocument.KeptState _before;
            private readonly DxfUnits _insunits;
            private readonly CadClipboardData _data;
            private readonly IReadOnlyList<string> _handles;

            /// <summary>Keeps the drawing as the undo list holds it before the erase.</summary>
            public ErasedCopy(CadDocument.KeptState before, DxfUnits insunits)
            {
                _before = before;
                _insunits = insunits;
            }

            /// <summary>Keeps the objects as a drawing of their own, in the order of <paramref name="handles"/>.</summary>
            public ErasedCopy(CadClipboardData data, IReadOnlyList<string> handles)
            {
                _data = data;
                _handles = handles;
            }

            /// <summary>Finds the objects of the handles in the drawing kept, in the order of the handles.</summary>
            /// <param name="handles">The handles the objects had; those of the set, or fewer where some survived the erase.</param>
            /// <param name="before">The drawing read, which the objects belong to and copy from.</param>
            public List<DxfEntity> Read(IReadOnlyList<string> handles, out DxfDatabase before)
            {
                if (_data != null)
                {
                    before = DxfDatabase.Parse(_data.Drawing);
                    List<DxfEntity> held = Held(before);

                    if (held.Count != _handles.Count)
                    {
                        return held;
                    }

                    var index = new Dictionary<string, int>(_handles.Count, StringComparer.OrdinalIgnoreCase);

                    for (int i = 0; i < _handles.Count; i++)
                    {
                        index[_handles[i]] = i;
                    }

                    var picked = new List<DxfEntity>(handles.Count);

                    foreach (string handle in handles)
                    {
                        if (index.TryGetValue(handle, out int at))
                        {
                            picked.Add(held[at]);
                        }
                    }

                    return picked;
                }

                byte[] bytes = _before.Bytes.Unpack();
                DxfDatabase opened = DxfDatabase.Open(bytes, bytes.Length);
                Keep(() => opened.Insunits = _insunits, opened.Insunits != _insunits);
                before = opened;
                var entities = new List<DxfEntity>(handles.Count);

                foreach (string handle in handles)
                {
                    if (opened.TryGetObject(handle, out DxfDBObject found) && found is DxfEntity entity)
                    {
                        entities.Add(entity);
                    }
                }

                return entities;
            }
        }

        private static readonly ConditionalWeakTable<CadDocument, ErasedSet> LastErased =
            new ConditionalWeakTable<CadDocument, ErasedSet>();

        /// <summary>
        /// Keeps the objects about to be erased for OOPS, in place of those the last erase kept; called by ERASE and by the
        /// commands that take objects out into a block, before they erase them.
        /// </summary>
        internal static void RememberErased(CadCommandContext c, IReadOnlyList<string> handles)
        {
            LastErased.Remove(c.Document);
            ErasedSet set = CaptureErased(c, handles);

            if (set != null && set.Copy != null)
            {
                LastErased.Add(c.Document, new ErasedSet(set.Copy, set.Handles, set.OriginalHandles, set.Space));
            }
        }

        private static ErasedSet CaptureErased(CadCommandContext c, IReadOnlyList<string> handles)
        {
            if (handles.Count == 0)
            {
                return null;
            }

            List<string> originalHandles = handles.ToList();
            string space = c.Document.WorkingSpace.Name;
            var originalEntities = new List<DxfEntity>(handles.Count);
            var capturedHandles = new List<string>(handles.Count);
            var capturedEntities = new List<DxfEntity>(handles.Count);

            foreach (string handle in originalHandles)
            {
                DxfEntity entity = c.Document.FindEntity(handle);
                originalEntities.Add(entity);

                if (entity != null && !(entity is DxfViewport viewport && viewport.Number == 1))
                {
                    capturedHandles.Add(handle);
                    capturedEntities.Add(entity);
                }
            }

            if (capturedHandles.Count == 0)
            {
                return new ErasedSet(
                    null,
                    capturedHandles,
                    originalHandles,
                    space,
                    c.Database,
                    capturedEntities,
                    originalEntities
                );
            }

            ErasedTies ties = CaptureTies(c, capturedEntities);

            try
            {
                CadDocument.KeptState kept = c.Document.KeptIfNothingWritten();
                CadClipboardData data = kept == null ? CopyToClipboard(c.Document, capturedHandles, null) : null;
                ErasedCopy copy =
                    kept != null ? new ErasedCopy(kept, c.Database.Insunits)
                    : data != null ? new ErasedCopy(data, capturedHandles)
                    : null;
                return new ErasedSet(
                    copy,
                    capturedHandles,
                    originalHandles,
                    space,
                    c.Database,
                    capturedEntities,
                    originalEntities
                )
                {
                    Ties = ties,
                    SpaceHandle = c.Document.WorkingSpace.Block?.Handle,
                };
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn("CadCommands: the objects erased could not be kept for OOPS.", exception);
                return new ErasedSet(
                    null,
                    capturedHandles,
                    originalHandles,
                    space,
                    c.Database,
                    capturedEntities,
                    originalEntities
                )
                {
                    Ties = ties,
                    SpaceHandle = c.Document.WorkingSpace.Block?.Handle,
                };
            }
        }

        /// <summary>
        /// What other objects were tied to the entities an erase took, which the erase let go of as AutoCAD does: the dimensions
        /// that followed them (their point references) and the associative hatches that followed them (the objects of each loop).
        /// </summary>
        private sealed class ErasedTies
        {
            public List<KeyValuePair<string, List<DxfOsnapPointRef>>> Dimensions { get; } =
                new List<KeyValuePair<string, List<DxfOsnapPointRef>>>();

            public List<KeyValuePair<string, List<List<DxfEntity>>>> Hatches { get; } =
                new List<KeyValuePair<string, List<List<DxfEntity>>>>();
        }

        /// <summary>The associations of dimensions and hatches to the entities about to be erased, in the order they are found; null where there are none.</summary>
        private static ErasedTies CaptureTies(CadCommandContext c, IReadOnlyList<DxfEntity> entities)
        {
            var ties = new ErasedTies();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfEntity entity in entities)
            {
                foreach (string reactor in entity.GetPersistentReactorIds())
                {
                    if (!seen.Add(reactor))
                    {
                        continue;
                    }

                    if (
                        c.Database.TryGetObject(reactor, out DxfDBObject found)
                        && found is DxfDimAssoc assoc
                        && assoc.DimensionHandle != null
                        && c.Document.FindEntity(assoc.DimensionHandle) is DxfDimension dimension
                        && dimension.DimAssoc != null
                    )
                    {
                        if (seen.Add("dim:" + dimension.Handle))
                        {
                            ties.Dimensions.Add(
                                new KeyValuePair<string, List<DxfOsnapPointRef>>(
                                    dimension.Handle,
                                    dimension.DimAssoc.PointReferences.ToList()
                                )
                            );
                        }
                    }
                    else if (c.Document.FindEntity(reactor) is DxfHatch hatch && hatch.Associative)
                    {
                        var loops = new List<List<DxfEntity>>(hatch.NumberOfLoops);

                        for (int i = 0; i < hatch.NumberOfLoops; i++)
                        {
                            loops.Add(hatch.GetAssociatedObjectsAt(i).ToList());
                        }

                        ties.Hatches.Add(new KeyValuePair<string, List<List<DxfEntity>>>(hatch.Handle, loops));
                    }
                }
            }

            return ties.Dimensions.Count + ties.Hatches.Count == 0 ? null : ties;
        }

        /// <summary>
        /// Ties again what the erase let go of, as AutoCAD's OOPS does (measured in accoreconsole: a dimension snapped to a line
        /// follows it again after ERASE, OOPS and a MOVE; a hatch whose boundary was erased is associative again): a dimension
        /// that lost some or all of its points, and a hatch that lost its association, where every object they followed is
        /// in the drawing again.
        /// </summary>
        private static void RestoreTies(CadEditScope s, ErasedTies ties)
        {
            if (ties == null)
            {
                return;
            }

            foreach (KeyValuePair<string, List<DxfOsnapPointRef>> tie in ties.Dimensions)
            {
                if (
                    !(s.Document.FindEntity(tie.Key) is DxfDimension dimension)
                    || (dimension.DimAssoc != null && dimension.DimAssoc.PointReferences.Count >= tie.Value.Count)
                )
                {
                    continue;
                }

                try
                {
                    CadDimAssociation.SetAssoc(dimension, tie.Value);
                    s.Record(
                        new CadEditRecord(
                            CadEditRecordKind.PropertyChanged,
                            dimension.Handle,
                            "Associative",
                            null,
                            "Tied"
                        )
                        {
                            Space = s.Document.FindSpace(dimension.Handle)?.Name,
                        }
                    );
                }
                catch (Exception exception)
                    when (exception is ArgumentException || exception is InvalidOperationException)
                {
                    GeometryHelperLog.Warn(
                        "CadCommands: OOPS could not tie the dimension " + tie.Key + " again.",
                        exception
                    );
                }
            }

            foreach (KeyValuePair<string, List<List<DxfEntity>>> tie in ties.Hatches)
            {
                if (
                    !(s.Document.FindEntity(tie.Key) is DxfHatch hatch)
                    || hatch.Associative
                    || tie.Value.Any(loop => loop.Any(e => e.IsErased))
                )
                {
                    continue;
                }

                try
                {
                    hatch.SetAssociatedObjects(tie.Value);
                    s.Record(
                        new CadEditRecord(CadEditRecordKind.PropertyChanged, hatch.Handle, "Associative", null, "Tied")
                        {
                            Space = s.Document.FindSpace(hatch.Handle)?.Name,
                        }
                    );
                }
                catch (Exception exception)
                    when (exception is ArgumentException || exception is InvalidOperationException)
                {
                    GeometryHelperLog.Warn(
                        "CadCommands: OOPS could not tie the hatch " + tie.Key + " again.",
                        exception
                    );
                }
            }
        }

        private static void CommitErased(CadCommandContext c, ErasedSet captured)
        {
            if (captured == null)
            {
                return;
            }

            bool sameDatabase =
                captured.SourceDatabase != null
                && ReferenceEquals(c.Database, captured.SourceDatabase)
                && captured.OriginalEntities != null
                && captured.CapturedEntities != null;

            bool anyErased = false;

            for (int i = 0; i < captured.OriginalHandles.Count; i++)
            {
                bool erased = sameDatabase
                    ? captured.OriginalEntities[i] == null || captured.OriginalEntities[i].IsErased
                    : c.Document.FindEntity(captured.OriginalHandles[i]) == null;

                if (erased)
                {
                    anyErased = true;
                    break;
                }
            }

            if (!anyErased)
            {
                return;
            }

            LastErased.Remove(c.Document);

            if (captured.Copy == null && !sameDatabase)
            {
                return;
            }

            var gone = new List<string>();
            var goneEntities = new List<DxfEntity>();

            for (int i = 0; i < captured.Handles.Count; i++)
            {
                bool erased = sameDatabase
                    ? captured.CapturedEntities[i] == null || captured.CapturedEntities[i].IsErased
                    : c.Document.FindEntity(captured.Handles[i]) == null;

                if (erased)
                {
                    gone.Add(captured.Handles[i]);
                    goneEntities.Add(sameDatabase ? captured.CapturedEntities[i] : null);
                }
            }

            if (gone.Count == 0)
            {
                return;
            }

            // What survived the erase is left out of the set; the copy of the drawing before the erase is read for the handles that are gone alone.
            LastErased.Add(
                c.Document,
                new ErasedSet(
                    captured.Copy,
                    gone,
                    gone,
                    captured.Space,
                    sameDatabase ? c.Database : null,
                    sameDatabase ? goneEntities : null
                )
                {
                    Ties = sameDatabase ? captured.Ties : null,
                    SpaceHandle = captured.SpaceHandle,
                }
            );

            if (sameDatabase)
            {
                Lisp.LispDrawing.NoteErased(c.Document, c.Document.WorkingSpace.Block, goneEntities);

                // Only the entities of this set may still come back: what was kept for the others is let go.
                c.Database.ForgetUnerase(goneEntities);
            }
        }

        private static IEnumerable<CadPrompt> Oops(CadCommandContext c)
        {
            if (!LastErased.TryGetValue(c.Document, out ErasedSet set))
            {
                yield break;
            }

            LastErased.Remove(c.Document);

            // An erase undone has its objects back already: nothing is restored twice. Where only some are back, as entdel
            // brings one back, AutoCAD 2021's OOPS brings the rest, which the drawing that erased them can.
            bool whole = set.SourceDatabase != null && ReferenceEquals(c.Database, set.SourceDatabase);

            if (
                set.Handles.All(h => c.Document.FindEntity(h) != null)
                || (!whole && set.Handles.Any(h => c.Document.FindEntity(h) != null))
            )
            {
                yield break;
            }

            // The space the objects were erased from is gone (a Block Editor session ended): there is nowhere to put them.
            CadSpace space = c.Document.Spaces.FirstOrDefault(s =>
                set.SpaceHandle != null ? s.Block?.Handle == set.SpaceHandle : s.Name == set.Space
            );

            if (space == null)
            {
                yield break;
            }

            // The entities erased are brought back in the drawing they were erased in, with their handles. A drawing read
            // since (an undo of a later command did) has none of them: only the copy kept is left.
            if (
                set.SourceDatabase != null
                && ReferenceEquals(c.Database, set.SourceDatabase)
                && set.CapturedEntities != null
                && set.CapturedEntities.All(e => e != null && (!e.IsErased || c.Database.UneraseRefusal(e) == null))
            )
            {
                IReadOnlyList<DxfEntity> erased = set.CapturedEntities.Where(e => e.IsErased).ToList();
                CadEditResult unerased = c.Apply(null, s =>
                {
                    // Nothing is held back while they come back: the library (751be168) puts the records back into the
                    // lists of a block made in code in their order, and placed a held one a second time, so that a line
                    // brought back into a layout made this session was saved twice, under one handle.
                    s.Database.File.StopBulkPlace();
                    s.Database.UneraseObjects(erased);

                    foreach (DxfEntity entity in erased)
                    {
                        s.Unerased(space, entity);
                    }

                    RestoreTies(s, set.Ties);
                });

                if (unerased.Succeeded)
                {
                    c.Database.ForgetUnerase(null);
                    yield break;
                }
            }

            if (set.Copy == null || set.Handles.Any(h => c.Document.FindEntity(h) != null))
            {
                yield break;
            }

            DxfDatabase before;
            List<DxfEntity> held;

            try
            {
                held = set.Copy.Read(set.Handles, out before);
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn("CadCommands: the objects kept for OOPS could not be read.", exception);
                c.Write("The objects could not be restored: " + exception.Message);
                yield break;
            }

            if (held.Count == 0)
            {
                yield break;
            }

            c.Apply(null, s =>
            {
                foreach (DxfEntity copy in before.WblockCloneObjects(held, space.Block))
                {
                    if (!string.IsNullOrEmpty(copy.Handle) && !copy.IsErased)
                    {
                        s.Added(space, copy);
                    }
                }
            });
        }
    }
}
