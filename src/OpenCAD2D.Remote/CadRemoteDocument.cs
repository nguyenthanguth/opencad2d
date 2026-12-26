using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Remote
{
    /// <summary>
    /// One drawing of a running OpenCAD2D. It always means its own drawing, whichever tab the user has shown
    /// meanwhile; if the user closes the drawing, the next call throws a <see cref="CadRemoteException"/> and never reaches
    /// another drawing in its place.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Reads are live: <see cref="GetObject"/>, <see cref="GetObjects"/> and <see cref="GetSelectedObjects"/> ask the app now,
    /// and give the library's own entities (<c>DxfLine</c>, <c>DxfMText</c>, <c>DxfBlockReference</c>...) made from the DXF text
    /// of the objects. They are copies: changing one changes nothing in the app until <see cref="Modify(DxfEntity)"/> and
    /// <see cref="CommitChanges"/>. The <c>Handle</c> of such a copy is its handle in the copy's own small drawing; the handle
    /// in the app's drawing is <see cref="HandleOf"/>.
    /// </para>
    /// <para>
    /// Writes are queued: <see cref="Insert"/>, <see cref="Modify(DxfEntity)"/>, <see cref="Delete(string)"/>, <see cref="AddLayer"/> and
    /// <see cref="ModifyLayer"/> keep what they were given as it is at the call, and <see cref="CommitChanges"/> sends them
    /// all and the app applies them as one undo step with the canvas drawn again: the layers first, then the objects in the
    /// order they were queued, so that an object can be put on a layer made in the same step. If the app refuses any of them
    /// (the owner of an object does not take the change, a block is missing from the drawing) nothing is applied,
    /// <see cref="CommitChanges"/> throws with the reason and the queue is empty.
    /// </para>
    /// <para>
    /// The user's picks (<see cref="PickPoint"/>, <see cref="PickObjects"/>, <see cref="PickObject"/>) wait for the user at
    /// the app's command line and canvas; the layers and layouts have their own members (<see cref="Layers"/>,
    /// <see cref="CurrentLayer"/>, <see cref="Layouts"/>, <see cref="CurrentLayout"/>).
    /// </para>
    /// <para>
    /// An object inserted is not in the drawing until the commit, so <see cref="Insert"/> returns a ticket such as
    /// <c>~1</c> instead of its handle. A ticket stands for the object in <see cref="GetObject"/>, <see cref="Delete(string)"/>
    /// and <see cref="Select"/> once the commit is done, and <see cref="CommitChanges"/> returns the real handles.
    /// </para>
    /// </remarks>
    public sealed partial class CadRemoteDocument
    {
        private sealed class ReadObject
        {
            public CadRemoteDocument Document;
            public string Handle;
            public DxfDatabase Source;
            public HashSet<string> Stubs;
            public ResolvedNames Resolved;
        }

        private sealed class Pending
        {
            public string Kind;
            public string Handle;
            public string Reference;
            public string Layout;
            public string Ticket;
            public CadRemoteLayer Layer;
            public JsonObject Tables;
            public bool RefuseLocked;
        }

        private sealed class DocumentInfo
        {
            public string Name = string.Empty;
            public string Path = string.Empty;
            public bool IsActive;
            public bool IsModified;
            public string ReadOnlyReason = string.Empty;
            public IReadOnlyList<string> ReadLosses = Array.Empty<string>();
        }

        // What each object read is the copy of: the drawing it came from, its handle there and the small drawing it lives in.
        private static readonly ConditionalWeakTable<DxfEntity, ReadObject> Read =
            new ConditionalWeakTable<DxfEntity, ReadObject>();

        private readonly CadApplication _app;
        private readonly object _stateGate = new object();
        private readonly List<Pending> _queue = new List<Pending>();
        private readonly Dictionary<string, string> _tickets = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Queue<string> _ticketOrder = new Queue<string>();
        private DxfDatabase _batch;
        private int _ticketCount;
        private int _highestEvictedTicket;
        private readonly SortedSet<string> _stubs = new SortedSet<string>(StringComparer.Ordinal);
        private volatile DocumentInfo _info = new DocumentInfo();

        internal long LastSeenRequestId;

        /// <summary>The most committed insert tickets kept in memory for <see cref="HandleOfTicket"/>.</summary>
        internal int MaxKeptTickets { get; set; } = 65_536;

        internal CadRemoteDocument(CadApplication app, int id)
        {
            _app = app;
            Id = id;
        }

        internal void Update(JsonObject entry)
        {
            _info = new DocumentInfo
            {
                Name = entry.GetString("name") ?? string.Empty,
                Path = entry.GetString("path") ?? string.Empty,
                IsActive = entry.GetBool("active"),
                IsModified = entry.GetBool("modified"),
                ReadOnlyReason = entry.GetString("readOnlyReason") ?? string.Empty,
                ReadLosses = entry.Get("readLosses") is JsonArray losses
                    ? losses.OfType<string>().ToArray()
                    : Array.Empty<string>(),
            };
        }

        internal void UpdateModified(bool modified)
        {
            DocumentInfo held = _info;
            _info = new DocumentInfo
            {
                Name = held.Name,
                Path = held.Path,
                IsActive = held.IsActive,
                IsModified = modified,
                ReadOnlyReason = held.ReadOnlyReason,
                ReadLosses = held.ReadLosses,
            };
        }

        /// <summary>Gets the id of the drawing, which holds as long as the app runs and is never given to another drawing.</summary>
        public int Id { get; }

        /// <summary>Gets the name of the drawing with its extension, as <c>A-101.dwg</c>, or <c>Drawing1.dwg</c> for one with no file yet; as the app last said.</summary>
        public string Name => _info.Name;

        /// <summary>Gets the full path of the drawing's file; empty for a drawing with no file yet; as the app last said.</summary>
        public string Path => _info.Path;

        /// <summary>Gets whether the drawing is the one the user works in; as the app last said (<see cref="CadRemoteDocuments"/> asks again each time it is walked).</summary>
        public bool IsActive => _info.IsActive;

        /// <summary>Gets whether the drawing has changes not saved; as the app last said.</summary>
        public bool IsModified => _info.IsModified;

        /// <summary>Gets whether the app has the drawing open read-only, so that it is not saved over its file; as the app last said. False from an app that does not say.</summary>
        public bool IsReadOnly => _info.ReadOnlyReason.Length > 0;

        /// <summary>Gets why the drawing is open read-only, as "D:\plan.dwg is currently in use by an.tran, OTHER-PC."; empty where it is not.</summary>
        public string ReadOnlyReason => _info.ReadOnlyReason;

        /// <summary>
        /// Gets what of the file the app opened the drawing from could not be read, a sentence each, as the app's command line
        /// says it: saving the drawing over the file loses it. Empty where it was read whole, and from an app that does not say.
        /// </summary>
        public IReadOnlyList<string> ReadLosses => _info.ReadLosses;

        /// <summary>
        /// Gets what was found of the damaged file the drawing was recovered from, as
        /// <see cref="CadApplication.Open(string, bool)"/> was told; null for a drawing opened as it is.
        /// </summary>
        public CadRemoteRecovery Recovery { get; internal set; }

        private JsonObject Ask(string op, Action<JsonObject> fill = null)
        {
            var request = new JsonObject().Set("op", op).Set("doc", (long)Id);
            fill?.Invoke(request);
            JsonObject answer;

            try
            {
                answer = _app.Connection.Request(request);
            }
            catch (CadRemoteException ex) when (ex.Answer != null)
            {
                _app.TakeModified(ex.Answer, this);
                throw;
            }

            if (answer.Get("document") is JsonObject entry)
            {
                _app.UpdateDocument(this, entry, answer.GetLong("id"));
            }

            _app.TakeModified(answer, this);
            return answer;
        }

        /// <summary>Shows the drawing in the app, as clicking its tab does.</summary>
        /// <exception cref="CadRemoteException">Thrown when the drawing has been closed.</exception>
        public void Activate() => Ask(RemoteOps.Activate);

        private string ResolveOptional(string handle)
        {
            if (handle == null)
            {
                throw new ArgumentNullException(nameof(handle));
            }

            if (handle.Length == 0 || handle[0] != '~')
            {
                return handle;
            }

            bool expired = false;

            lock (_stateGate)
            {
                if (_tickets.TryGetValue(handle, out string real))
                {
                    return real;
                }

                if (
                    handle.Length > 1
                    && int.TryParse(
                        handle.Substring(1),
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out int ticketNumber
                    )
                    && ticketNumber > 0
                    && ticketNumber <= _highestEvictedTicket
                )
                {
                    expired = true;
                }
            }

            if (expired)
            {
                throw new CadRemoteException(
                    "The insert ticket "
                        + handle
                        + " has expired: only the last "
                        + MaxKeptTickets
                        + " committed tickets are kept; use the handle returned by CommitChanges."
                );
            }

            throw new CadRemoteException(
                "The object " + handle + " is not in the drawing yet: call CommitChanges first."
            );
        }

        private string Resolve(string handle)
        {
            string real = ResolveOptional(handle);

            if (real == null)
            {
                throw new CadRemoteException(
                    "The object " + handle + " has no handle in the drawing: the commit made no object for it."
                );
            }

            return real;
        }

        /// <summary>Gets the handle an object read from this drawing has in the app's drawing.</summary>
        /// <param name="entity">An object returned by <see cref="GetObject"/>, <see cref="GetObjects"/> or <see cref="GetSelectedObjects"/> of this drawing.</param>
        /// <returns>The handle in the app's drawing, or null for an object this drawing did not give.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the entity is null.</exception>
        public string HandleOf(DxfEntity entity)
        {
            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            return Read.TryGetValue(entity, out ReadObject read) && ReferenceEquals(read.Document, this)
                ? read.Handle
                : null;
        }

        /// <summary>
        /// Gets the handle in the app's drawing of the object a ticket stands for, from what the commit that made it answered:
        /// no request is sent, where <see cref="GetObject"/> of the ticket and <see cref="HandleOf"/> ask the app once. After an
        /// edit call (<see cref="Move{T}"/>, <see cref="Copy{T}(IEnumerable{T}, GeometryHelper.Geometry.GeoVector2)"/>, <see cref="Offset(DxfCurve, double, GeometryHelper.Geometry.GeoPoint2)"/>...) it has the handles of the objects
        /// inserted in the same commit.
        /// </summary>
        /// <param name="ticket">The ticket <see cref="Insert"/> returned, once the commit that sent it is done; a handle stands for itself.</param>
        /// <returns>The handle; null where the app made no object of the insert (an MTEXT put in a drawing of R12 is written as TEXTs).</returns>
        /// <exception cref="ArgumentNullException">Thrown when the ticket is null.</exception>
        /// <exception cref="CadRemoteException">Thrown when the ticket is of an object not committed yet, or one this drawing did not give.</exception>
        public string HandleOfTicket(string ticket) => ResolveOptional(ticket);

        private DxfDatabase BatchLocked()
        {
            if (_batch == null)
            {
                // A fresh commit batch never relies on style/linetype hits cached earlier (e.g. before an external PURGE).
                ClearAppHas();
                _batch = new DxfDatabase(RemoteFragment.Version);
            }

            return _batch;
        }

        /// <summary>
        /// Queues an object to be added to the drawing. The entity is copied now, so changing it afterwards changes nothing;
        /// it can be one made in code (<c>new DxfLine(...)</c>), or one read from this or another drawing of the same app,
        /// which is copied with the layers, styles and blocks it needs. A layer the drawing has not is made. An INSERT of a
        /// block the drawing has not brings the block's definition when the INSERT was made from a block of your own that holds
        /// objects (<c>new DxfBlockReference(point, record)</c> with <c>record</c> in a <c>DxfDatabase</c> of yours); a block the
        /// drawing has already is the drawing's own, whatever yours holds. An INSERT of a block that is neither in the
        /// drawing nor defined with objects is refused at the commit. A dimension made in code is drawn by the app, with the
        /// drawing's current dimension style unless it names one. A text or MTEXT (or an attribute of an INSERT) that names a
        /// text style, or any object that names a linetype, is one the drawing has (the app's own record is kept) or
        /// <see cref="AddRecords"/> adds in the same commit; one nobody has is refused at once, as the library refuses an
        /// object that names a style its drawing has not.
        /// </summary>
        /// <param name="entity">The object.</param>
        /// <param name="layout">The name of the layout to put it in; null for model space.</param>
        /// <returns>A ticket for the object, such as <c>~1</c>, which stands for its handle once <see cref="CommitChanges"/> is done.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the entity is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the entity is in a drawing of the caller's own, not made in code or read from the app, or names a text style or a linetype that neither the drawing nor <see cref="AddRecords"/> has.</exception>
        public string Insert(DxfEntity entity, string layout = null)
        {
            lock (_stateGate)
            {
                DxfEntity copy = CopyLocked(entity);
                string ticket = "~" + (++_ticketCount).ToString(CultureInfo.InvariantCulture);
                _queue.Add(
                    new Pending
                    {
                        Kind = "insert",
                        Reference = copy.Handle,
                        Layout = layout,
                        Ticket = ticket,
                    }
                );
                return ticket;
            }
        }

        /// <summary>
        /// Queues the changes made to an object read from this drawing, to be written over the object it was read from when
        /// <see cref="CommitChanges"/> is called, which keeps its handle. A dimension is drawn again by the app.
        /// </summary>
        /// <param name="entity">The object, as <see cref="GetObject"/> returned it and changed since.</param>
        /// <exception cref="ArgumentNullException">Thrown when the entity is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the entity was not read from this drawing, or was given a linetype,
        /// text style or dimension style by name that the app's drawing no longer has.</exception>
        public void Modify(DxfEntity entity)
        {
            string handle = HandleOf(entity ?? throw new ArgumentNullException(nameof(entity)));

            if (handle == null)
            {
                throw new ArgumentException(
                    "Modify takes an object read from this drawing with GetObject or GetObjects.",
                    nameof(entity)
                );
            }

            lock (_stateGate)
            {
                DxfEntity copy = CopyLocked(entity);
                _queue.Add(
                    new Pending
                    {
                        Kind = "modify",
                        Handle = handle,
                        Reference = copy.Handle,
                    }
                );
            }
        }

        /// <summary>
        /// Queues an object to be written over the object of <paramref name="handle"/> when <see cref="CommitChanges"/> is
        /// called, which keeps that handle. Takes an object made in code or read from the app, as <see cref="Insert"/> does;
        /// a dimension is drawn again by the app.
        /// </summary>
        /// <param name="handle">Its handle in the drawing, or the ticket <see cref="Insert"/> gave once committed.</param>
        /// <param name="entity">The replacement state.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle"/> or <paramref name="entity"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when <paramref name="entity"/> is in a drawing of the caller's own, or names a text style or linetype neither the drawing nor <see cref="AddRecords"/> has.</exception>
        /// <exception cref="CadRemoteException">Thrown when <paramref name="handle"/> is the ticket of an object not committed yet.</exception>
        public void Modify(string handle, DxfEntity entity)
        {
            string resolved = Resolve(handle);

            lock (_stateGate)
            {
                DxfEntity copy = CopyLocked(entity);
                _queue.Add(
                    new Pending
                    {
                        Kind = "modify",
                        Handle = resolved,
                        Reference = copy.Handle,
                    }
                );
            }
        }

        /// <summary>Queues the erasing of an object.</summary>
        /// <param name="handle">Its handle in the drawing, or the ticket <see cref="Insert"/> gave.</param>
        /// <exception cref="ArgumentNullException">Thrown when the handle is null.</exception>
        /// <exception cref="CadRemoteException">Thrown when the handle is the ticket of an object not committed yet, or of a commit that made no object (such as an MTEXT inserted into an R12 drawing).</exception>
        public void Delete(string handle)
        {
            string resolved = Resolve(handle);

            lock (_stateGate)
            {
                _queue.Add(new Pending { Kind = "delete", Handle = resolved });
            }
        }

        /// <summary>Queues erasing an object by handle while asking the server to refuse if the object lies on a locked layer.</summary>
        internal void DeleteUnlocked(string handle)
        {
            string resolved = Resolve(handle);

            lock (_stateGate)
            {
                _queue.Add(
                    new Pending
                    {
                        Kind = "delete",
                        Handle = resolved,
                        RefuseLocked = true,
                    }
                );
            }
        }

        /// <summary>Queues the erasing of an object read from this drawing.</summary>
        /// <param name="entity">The object, as <see cref="GetObject"/> returned it.</param>
        /// <exception cref="ArgumentNullException">Thrown when the entity is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the entity was not read from this drawing.</exception>
        public void Delete(DxfEntity entity)
        {
            string handle = HandleOf(entity ?? throw new ArgumentNullException(nameof(entity)));

            if (handle == null)
            {
                throw new ArgumentException(
                    "Delete takes an object read from this drawing, or a handle.",
                    nameof(entity)
                );
            }

            lock (_stateGate)
            {
                _queue.Add(new Pending { Kind = "delete", Handle = handle });
            }
        }

        private DxfEntity CopyLocked(DxfEntity entity)
        {
            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            DxfDatabase batch = BatchLocked();

            if (Read.TryGetValue(entity, out ReadObject read))
            {
                // A block read as its attribute definitions alone (GetObjectsByHandle) that this copy brings into the small drawing is
                // told to the app with the commit, which refuses it where the drawing it goes to has no such block.
                List<string> brought =
                    read.Stubs == null
                        ? null
                        : read
                            .Stubs.Where(name => !batch.BlockTable.Has(name))
                            .OrderBy(n => n, StringComparer.Ordinal)
                            .ToList();
                VerifyResolved(entity, read.Resolved);
                DxfEntity made = read.Source.WblockCloneObjects(new[] { entity }, batch.ModelSpace)[0];

                if (brought != null)
                {
                    foreach (string name in brought.Where(name => batch.BlockTable.Has(name)))
                    {
                        _stubs.Add(name);
                    }
                }

                return made;
            }

            if (entity.Handle != null)
            {
                throw new ArgumentException(
                    "The object is in a drawing of your own. Insert takes an object made in code, such as new DxfLine(...) or a Clone() of one, or one read from the app.",
                    nameof(entity)
                );
            }

            return PrepareEntity(entity, batch, null);
        }

        /// <summary>
        /// Copies an entity made in code into a small drawing (either the commit batch or a measure fragment), adding any
        /// dimension picture block, block definitions, text styles and linetypes it needs before appending it.
        /// </summary>
        private DxfEntity PrepareEntity(DxfEntity entity, DxfDatabase target, List<string> externalBlocks)
        {
            DxfEntity copy = entity.Clone();
            EnsureDimensionBlock(copy, target);
            EnsureBlockRecord(entity, target, externalBlocks);
            Provide(copy, target);
            target.ModelSpace.AppendEntity(copy);
            return copy;
        }

        private static void EnsureDimensionBlock(DxfEntity entity, DxfDatabase target)
        {
            // The app draws a dimension's picture; the copy only needs a block of its own to be added with.
            if (entity is DxfDimension dimension && dimension.DimBlock == null)
            {
                var picture = new DxfBlockTableRecord { Name = "*D" };
                target.BlockTable.Add(picture);
                dimension.DimBlock = picture;
            }
        }

        private void EnsureBlockRecord(DxfEntity entity, DxfDatabase target, List<string> externalBlocks)
        {
            // The block an INSERT places is the drawing's own where it has one; a block of the caller's that holds objects
            // goes with the copy, and any other is carried by its name alone, in a block left empty.
            if (entity is DxfBlockReference original)
            {
                DxfBlockTableRecord block = original.BlockTableRecord;

                if (Holds(block))
                {
                    Bring(target, block, externalBlocks);
                }
                else if (!string.IsNullOrEmpty(original.Name))
                {
                    if (!target.BlockTable.Has(original.Name))
                    {
                        target.BlockTable.Add(new DxfBlockTableRecord { Name = original.Name });
                    }

                    externalBlocks?.Add(original.Name);
                }
            }
        }

        /// <summary>Whether a block of the caller's holds an object, which makes it a definition and not only a name.</summary>
        private static bool Holds(DxfBlockTableRecord block)
        {
            if (block == null)
            {
                return false;
            }

            foreach (DxfEntity entity in block)
            {
                if (!entity.IsErased)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Makes a block of the caller's in the small drawing the commit travels in, with the blocks it inserts that hold
        /// objects, so that the INSERT copied next places it. A block the small drawing has is left as it is.
        /// </summary>
        private void Bring(DxfDatabase batch, DxfBlockTableRecord source, List<string> externalBlocks)
        {
            if (string.IsNullOrEmpty(source.Name) || batch.BlockTable.Has(source.Name))
            {
                return;
            }

            var made = new DxfBlockTableRecord { Name = source.Name, Origin = source.Origin };
            batch.BlockTable.Add(made);
            made.Comments = source.Comments ?? string.Empty;
            made.Units = source.Units;
            made.Explodable = source.Explodable;
            made.BlockScaling = source.BlockScaling;

            foreach (DxfEntity inside in source)
            {
                if (inside.IsErased)
                {
                    continue;
                }

                DxfEntity copy = inside.Clone();
                EnsureDimensionBlock(copy, batch);
                EnsureBlockRecord(inside, batch, externalBlocks);
                Provide(copy, batch);
                made.AppendEntity(copy);
            }
        }

        /// <summary>Discards queued uncommitted operations and their scratch state after a queueing error.</summary>
        public void DiscardPending()
        {
            lock (_stateGate)
            {
                _queue.Clear();
                _batch = null;
                _stubs.Clear();
            }

            ClearAppHas();
        }

        /// <summary>
        /// Sends the queued inserts, modifies, deletes and layers and has the app apply them as one undo step, the canvas drawn
        /// again. Nothing queued is no request.
        /// </summary>
        /// <returns>The handles of the objects inserted, in the order of the <see cref="Insert"/> calls.</returns>
        /// <exception cref="CadRemoteException">
        /// Thrown when the drawing is closed, a command is running in it, the owner of an object refuses the change, an object
        /// to modify or delete is not in the drawing, a block an INSERT places is neither there nor defined with the INSERT, a
        /// layer to add is there already or has a name or look the drawing refuses, or a layer to modify is not there. Nothing
        /// is applied and the queue is emptied.
        /// </exception>
        public IReadOnlyList<string> CommitChanges()
        {
            lock (_stateGate)
            {
                if (_queue.Count == 0)
                {
                    return Array.Empty<string>();
                }
            }

            var handles = new List<string>();
            Send(Array.Empty<JsonObject>(), handles);
            return handles;
        }

        /// <summary>
        /// Sends what is queued, and the edit operations after it where any are given, as one commit, and notes the tickets of the
        /// objects inserted. The queue is empty after it, whatever the app answers.
        /// </summary>
        /// <param name="edits">The edit operations to send after the queued ones, in order; none for the queue alone.</param>
        /// <param name="handles">Gets the handles of the objects inserted.</param>
        /// <param name="handlesOnly">Whether the server may omit packing the edited entities back when only their handles are needed.</param>
        /// <returns>What the app answered.</returns>
        private JsonObject Send(IReadOnlyList<JsonObject> edits, List<string> handles, bool handlesOnly = false)
        {
            List<Pending> sent;
            DxfDatabase batch;
            string[] stubs;

            lock (_stateGate)
            {
                sent = new List<Pending>(_queue);
                batch = _batch;
                stubs = _stubs.ToArray();
                _queue.Clear();
                _batch = null;
                _stubs.Clear();
            }

            ClearAppHas();

            var operations = new JsonArray();

            foreach (Pending item in sent)
            {
                var operation = new JsonObject().Set("op", item.Kind);

                if (item.Handle != null)
                {
                    operation.Set("handle", item.Handle);
                }

                if (item.Reference != null)
                {
                    operation.Set("ref", item.Reference);
                }

                if (item.Layout != null)
                {
                    operation.Set("layout", item.Layout);
                }

                if (item.Layer != null)
                {
                    operation.Set("layer", item.Layer.ToJson());
                }

                if (item.Tables != null)
                {
                    operation.Set("tables", item.Tables);
                }

                if (item.RefuseLocked)
                {
                    operation.Set("refuseLocked", true);
                }

                operations.Add(operation);
            }

            foreach (JsonObject edit in edits)
            {
                operations.Add(edit);
            }

            string fragment = batch == null ? string.Empty : batch.ToText();
            JsonObject answer = Ask(RemoteOps.Commit, request =>
            {
                request.Set("fragment", fragment).Set("operations", operations);

                if (ShallowAnswers)
                {
                    request.Set("shallow", true);
                }

                if (handlesOnly)
                {
                    request.Set("handlesOnly", true);
                }

                if (stubs.Length > 0)
                {
                    request.Set("stubs", new JsonArray(stubs.Cast<object>()));
                }
            });
            JsonArray made = answer.GetArray("handles");
            int next = 0;
            int inserted = 0;

            foreach (Pending item in sent)
            {
                if (item.Kind == "insert")
                {
                    inserted++;
                }
            }

            lock (_stateGate)
            {
                int limit = Math.Max(MaxKeptTickets, inserted);

                foreach (Pending item in sent)
                {
                    if (item.Kind == "insert")
                    {
                        string real = next < made.Count ? made[next++] as string : null;

                        if (!_tickets.ContainsKey(item.Ticket))
                        {
                            _ticketOrder.Enqueue(item.Ticket);
                        }

                        _tickets[item.Ticket] = real;

                        while (_tickets.Count > limit && _ticketOrder.Count > 0)
                        {
                            string evicted = _ticketOrder.Dequeue();
                            _tickets.Remove(evicted);

                            if (
                                evicted.Length > 1
                                && int.TryParse(
                                    evicted.Substring(1),
                                    NumberStyles.None,
                                    CultureInfo.InvariantCulture,
                                    out int evictedNumber
                                )
                                && evictedNumber > _highestEvictedTicket
                            )
                            {
                                _highestEvictedTicket = evictedNumber;
                            }
                        }

                        if (real != null)
                        {
                            handles.Add(real);
                        }
                    }
                }
            }

            return answer;
        }

        /// <summary>Reads an object by its handle.</summary>
        /// <param name="handle">The handle in the drawing, or the ticket of an object inserted and committed.</param>
        /// <returns>A copy of the object as it is now, or null when the drawing has no object of that handle.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the handle is null.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, or the handle is the ticket of an object not committed yet or of a commit that made no object (such as an MTEXT inserted into an R12 drawing).</exception>
        public DxfEntity GetObject(string handle)
        {
            string real = Resolve(handle);
            JsonObject answer = Ask(RemoteOps.Get, request =>
                request.Set("handles", new JsonArray(new object[] { real }))
            );
            IReadOnlyList<DxfEntity> found = Objects(answer);
            return found.Count == 0 ? null : found[0];
        }

        /// <summary>
        /// Reads many objects by their handles, as <see cref="GetObject"/> reads one (an INSERT comes with the blocks it places), 500
        /// handles to a request: for 2 000 handles four requests, where a call of <see cref="GetObject"/> for each is 2 000.
        /// </summary>
        /// <param name="handles">The handles in the drawing, or the tickets of objects inserted and committed.</param>
        /// <returns>Copies of the objects as they are now, in the order the handles were given; a handle the drawing has no object of is left out.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the handles are null.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, or a handle is the ticket of an object not committed yet or of a commit that made no object.</exception>
        public IReadOnlyList<DxfEntity> GetObjectsWithBlocks(IEnumerable<string> handles) =>
            ReadByHandles(handles, RemoteOps.Get);

        /// <summary>Reads the objects that match a filter, in the order of the drawing: model space first, then each layout, each in the order its objects were made.</summary>
        /// <param name="filter">The filter; null for every object.</param>
        /// <returns>Copies of the objects as they are now.</returns>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed or the filter names a layout the drawing has not.</exception>
        public IReadOnlyList<DxfEntity> GetObjects(CadObjectFilter filter = null)
        {
            JsonObject answer = Ask(RemoteOps.Query, request =>
                request
                    .Set("kind", filter?.Kind?.FullName)
                    .Set("dxfType", filter?.DxfType)
                    .Set("layer", filter?.Layer)
                    .Set("layout", filter?.Layout)
            );
            return Objects(answer);
        }

        /// <summary>Reads the objects the user has selected in the drawing, in the order of their handles.</summary>
        /// <returns>Copies of the objects, none when nothing is selected.</returns>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed.</exception>
        public IReadOnlyList<DxfEntity> GetSelectedObjects() => Objects(Ask(RemoteOps.Selected));

        /// <summary>Reads the handles of the objects the user has selected without packing their entities or blocks.</summary>
        internal IReadOnlyList<string> GetSelectedHandles()
        {
            if (AppAnnounces("selectedHandles"))
            {
                JsonObject answer = Ask(RemoteOps.Selected, request => request.Set("handlesOnly", true));
                var result = new List<string>();

                foreach (object item in answer.GetArray("handles"))
                {
                    result.Add(RequireString(item, "selected handle"));
                }

                return result;
            }

            return GetSelectedObjects().Select(HandleOf).Where(h => h != null).ToList();
        }

        /// <summary>Selects objects in the drawing, as the user does, in place of what was selected.</summary>
        /// <param name="handles">The handles, or tickets of objects committed; none clears the selection.</param>
        /// <exception cref="ArgumentNullException">Thrown when the handles are null.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, or a handle is the ticket of an object not committed yet or of a commit that made no object (such as an MTEXT inserted into an R12 drawing).</exception>
        public void Select(IEnumerable<string> handles)
        {
            if (handles == null)
            {
                throw new ArgumentNullException(nameof(handles));
            }

            var list = new JsonArray();

            foreach (string handle in handles)
            {
                list.Add(Resolve(handle));
            }

            Ask(RemoteOps.Select, request => request.Set("handles", list));
        }

        internal IReadOnlyList<DxfEntity> Objects(JsonObject answer)
        {
            string fragment = answer.GetString("fragment");
            JsonArray handles = answer.GetArray("handles");
            JsonArray references = answer.GetArray("refs");
            HashSet<string> stubs = StubsOf(answer);
            var objects = new List<DxfEntity>();

            if (fragment == null || handles.Count == 0)
            {
                return objects;
            }

            DxfDatabase source = ParseFragmentText(fragment);
            var byReference = new Dictionary<string, DxfEntity>(StringComparer.Ordinal);

            // A viewport is in the paper space of the small drawing, as objectsShallow and a shallow commit put it.
            foreach (DxfBlockTableRecord space in new[] { source.ModelSpace, source.PaperSpace })
            {
                foreach (DxfEntity entity in space)
                {
                    if (entity.Handle != null)
                    {
                        byReference[entity.Handle] = entity;
                    }
                }
            }

            ResolvedNames resolved = ResolveNames(source);

            for (int i = 0; i < handles.Count && i < references.Count; i++)
            {
                if (
                    references[i] is string reference
                    && byReference.TryGetValue(reference, out DxfEntity entity)
                    && handles[i] is string handle
                )
                {
                    if (!Read.TryGetValue(entity, out _))
                    {
                        Read.Add(
                            entity,
                            new ReadObject
                            {
                                Document = this,
                                Handle = handle,
                                Source = source,
                                Stubs = stubs,
                                Resolved = resolved,
                            }
                        );
                    }

                    objects.Add(entity);
                }
            }

            return objects;
        }

        /// <summary>
        /// Types text on the drawing's command line, as the user would, and waits for the command to end. The drawing is
        /// shown first, since a command works on the drawing the user sees. Lines parted by a line feed are typed one after
        /// the other, and words in a line as if parted by Space, so <c>"ZOOM E "</c> zooms to the extents and <c>"LINE
        /// 0,0 100,0"</c> starts a line and gives two points. Waits up to 30 seconds.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <returns>Whether the command ended and what the command line wrote.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the text is null.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed.</exception>
        public CadRemoteCommandResult SendCommand(string text) => SendCommand(text, TimeSpan.FromSeconds(30));

        /// <summary>
        /// Types text on the drawing's command line as <see cref="SendCommand(string)"/> does, and waits up to a time for the
        /// command to end. A command that asks the user for a point stays running after the time: the result says so, and
        /// the command goes on in the app.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <param name="timeout">How long to wait for the command to end; zero does not wait.</param>
        /// <returns>Whether the command ended and what the command line wrote.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the text is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the time is negative.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed.</exception>
        public CadRemoteCommandResult SendCommand(string text, TimeSpan timeout)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (timeout < TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(timeout), "The time to wait cannot be negative.");
            }

            ClearAppHas();
            JsonObject answer = Ask(RemoteOps.Command, request =>
                request.Set("text", text).Set("timeout", (long)timeout.TotalMilliseconds)
            );
            return new CadRemoteCommandResult(answer.GetBool("completed"), StringsOf(answer.GetArray("output")));
        }

        /// <summary>Saves the drawing to its file.</summary>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, has no file yet (use <see cref="SaveAs"/>) or cannot be written.</exception>
        public void Save() => Ask(RemoteOps.Save);

        /// <summary>Saves the drawing to a file, which it is known by from then on.</summary>
        /// <param name="path">The path; a name ending in .dwg is written as a DWG, any other as a DXF.</param>
        /// <param name="version">The version of the file, as <c>AC1024</c> for AutoCAD 2010; null for the drawing's own.</param>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, or the file cannot be written or is open as another drawing.</exception>
        public void SaveAs(string path, string version = null)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            string full = System.IO.Path.GetFullPath(path);
            Ask(RemoteOps.SaveAs, request => request.Set("path", full).Set("version", version));
        }

        /// <summary>
        /// Closes the drawing in the app, as the x of its row does, but with no question and no dialog: the app never asks the
        /// user about a drawing closed from here. A drawing with changes not saved is refused unless <paramref name="discard"/>
        /// is set, which throws the changes away. The app shows the next drawing, or its start screen where this was the last;
        /// the drawing is no longer in <see cref="CadApplication.Documents"/>, and every later call on it throws.
        /// </summary>
        /// <param name="discard">Whether to close a drawing with changes not saved, without saving them.</param>
        /// <exception cref="CadRemoteException">
        /// Thrown when the drawing is closed already, has changes not saved and <paramref name="discard"/> is false
        /// (<c>A-101.dwg has changes not saved: save it, or close it with discard.</c>), or has a command running in it or a
        /// routine of AutoLISP or Python waiting for the user.
        /// </exception>
        public void Close(bool discard = false)
        {
            Ask(RemoteOps.Close, request => request.Set("discard", discard));
            ClearAppHas();

            lock (_stateGate)
            {
                _tickets.Clear();
                _ticketOrder.Clear();
            }

            _app.Forget(Id);
        }

        internal static JsonObject RequireObject(object item, string what) =>
            item as JsonObject ?? throw new CadRemoteException("The app sent an incomplete " + what + " answer.");

        internal static JsonArray RequireArray(object item, string what) =>
            item as JsonArray ?? throw new CadRemoteException("The app sent a malformed " + what + " answer.");

        internal static string RequireString(object item, string what) =>
            item as string ?? throw new CadRemoteException("The app sent a malformed " + what + " answer.");

        internal static DxfDatabase ParseFragment(JsonObject answer, string member = "fragment")
        {
            string text = answer.GetString(member);

            if (text == null)
            {
                throw new CadRemoteException("The app sent an answer without '" + member + "'.");
            }

            return ParseFragmentText(text);
        }

        private static DxfDatabase ParseFragmentText(string text)
        {
            try
            {
                return DxfDatabase.Parse(text);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                throw new CadRemoteException("The app sent a malformed drawing fragment: " + ex.Message, ex);
            }
        }

        /// <inheritdoc/>
        public override string ToString() => Name + (IsActive ? " (active)" : string.Empty);
    }
}
