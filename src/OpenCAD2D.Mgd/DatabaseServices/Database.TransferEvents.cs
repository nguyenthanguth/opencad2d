using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.DatabaseServices
{
    // The events of what is copied into, out of and inside a drawing, of DXF copies, of the variables, and of the drawing
    // being made and let go (M29). Those of the app's commands are told by OpenCAD2D.Core; those of a tool's own calls are
    // raised by the members that make the copies.
    public sealed partial class Database
    {
        private readonly EventList _beginDeepClone = new EventList();
        private readonly EventList _beginDeepCloneTranslation = new EventList();
        private readonly EventList _deepCloneEnded = new EventList();
        private readonly EventList _deepCloneAborted = new EventList();
        private readonly EventList _beginInsert = new EventList();
        private readonly EventList _insertMappingAvailable = new EventList();
        private readonly EventList _insertEnded = new EventList();
        private readonly EventList _insertAborted = new EventList();
        private readonly EventList _wblockNotice = new EventList();
        private readonly EventList _beginWblockBlock = new EventList();
        private readonly EventList _beginWblockEntireDatabase = new EventList();
        private readonly EventList _beginWblockSelectedObjects = new EventList();
        private readonly EventList _beginWblockObjects = new EventList();
        private readonly EventList _wblockMappingAvailable = new EventList();
        private readonly EventList _wblockEnded = new EventList();
        private readonly EventList _wblockAborted = new EventList();
        private readonly EventList _xrefBeginAttached = new EventList();
        private readonly EventList _xrefBeginOtherAttached = new EventList();
        private readonly EventList _xrefBeginRestore = new EventList();
        private readonly EventList _xrefRedirected = new EventList();
        private readonly EventList _xrefAttachEnded = new EventList();
        private readonly EventList _xrefRestoreEnded = new EventList();
        private readonly EventList _xrefRestoreAborted = new EventList();
        private readonly EventList _xrefSubCommandStart = new EventList();
        private readonly EventList _xrefSubCommandEnd = new EventList();
        private readonly EventList _xrefSubCommandAborted = new EventList();
        private readonly EventList _beginDxfOut = new EventList();
        private readonly EventList _dxfOutComplete = new EventList();
        private readonly EventList _abortDxfOut = new EventList();
        private readonly EventList _beginDxfIn = new EventList();
        private readonly EventList _dxfInComplete = new EventList();
        private readonly EventList _abortDxfIn = new EventList();
        private readonly EventList _dwgFileOpened = new EventList();
        private readonly EventList _disposed = new EventList();

        /// <summary>Raised before objects are deep cloned: COPY, INSERT, XREF, <c>DeepCloneObjects</c> and their like.</summary>
        public event IdMappingEventHandler BeginDeepClone
        {
            add => Listen(_beginDeepClone, value);
            remove => _beginDeepClone.Remove(value);
        }

        /// <summary>Raised once the copies are made, with each object and its copy.</summary>
        public event IdMappingEventHandler BeginDeepCloneTranslation
        {
            add => Listen(_beginDeepCloneTranslation, value);
            remove => _beginDeepCloneTranslation.Remove(value);
        }

        /// <summary>Raised when the deep clone is done.</summary>
        public event EventHandler DeepCloneEnded
        {
            add => Listen(_deepCloneEnded, value);
            remove => _deepCloneEnded.Remove(value);
        }

        /// <summary>Raised where the deep clone failed.</summary>
        public event EventHandler DeepCloneAborted
        {
            add => Listen(_deepCloneAborted, value);
            remove => _deepCloneAborted.Remove(value);
        }

        /// <summary>Raised before a drawing, or the objects of the Clipboard, are inserted.</summary>
        public event BeginInsertEventHandler BeginInsert
        {
            add => Listen(_beginInsert, value);
            remove => _beginInsert.Remove(value);
        }

        /// <summary>Raised inside an insert once the copies are made, before <see cref="BeginDeepCloneTranslation"/>.</summary>
        public event IdMappingEventHandler InsertMappingAvailable
        {
            add => Listen(_insertMappingAvailable, value);
            remove => _insertMappingAvailable.Remove(value);
        }

        /// <summary>Raised when the insert is done.</summary>
        public event EventHandler InsertEnded
        {
            add => Listen(_insertEnded, value);
            remove => _insertEnded.Remove(value);
        }

        /// <summary>Raised where the insert failed.</summary>
        public event EventHandler InsertAborted
        {
            add => Listen(_insertAborted, value);
            remove => _insertAborted.Remove(value);
        }

        /// <summary>Raised first of a wblock.</summary>
        public event WblockNoticeEventHandler WblockNotice
        {
            add => Listen(_wblockNotice, value);
            remove => _wblockNotice.Remove(value);
        }

        /// <summary>Raised before a block is written as a drawing.</summary>
        public event BeginWblockBlockEventHandler BeginWblockBlock
        {
            add => Listen(_beginWblockBlock, value);
            remove => _beginWblockBlock.Remove(value);
        }

        /// <summary>Raised before the whole drawing is written as a drawing.</summary>
        public event BeginWblockEntireDatabaseEventHandler BeginWblockEntireDatabase
        {
            add => Listen(_beginWblockEntireDatabase, value);
            remove => _beginWblockEntireDatabase.Remove(value);
        }

        /// <summary>Raised before selected objects are written as a drawing.</summary>
        public event BeginWblockSelectedObjectsEventHandler BeginWblockSelectedObjects
        {
            add => Listen(_beginWblockSelectedObjects, value);
            remove => _beginWblockSelectedObjects.Remove(value);
        }

        /// <summary>Raised before <c>WblockCloneObjects</c> copies into another drawing.</summary>
        public event BeginWblockObjectsEventHandler BeginWblockObjects
        {
            add => Listen(_beginWblockObjects, value);
            remove => _beginWblockObjects.Remove(value);
        }

        /// <summary>Raised inside a wblock once the pairs of the copies are known.</summary>
        public event IdMappingEventHandler WblockMappingAvailable
        {
            add => Listen(_wblockMappingAvailable, value);
            remove => _wblockMappingAvailable.Remove(value);
        }

        /// <summary>Raised when the wblock is done.</summary>
        public event EventHandler WblockEnded
        {
            add => Listen(_wblockEnded, value);
            remove => _wblockEnded.Remove(value);
        }

        /// <summary>Raised where the wblock wrote nothing.</summary>
        public event EventHandler WblockAborted
        {
            add => Listen(_wblockAborted, value);
            remove => _wblockAborted.Remove(value);
        }

        /// <summary>Raised before an external reference is attached, overlaid or reloaded.</summary>
        public event XrefBeginOperationEventHandler XrefBeginAttached
        {
            add => Listen(_xrefBeginAttached, value);
            remove => _xrefBeginAttached.Remove(value);
        }

        /// <summary>Raised after the deep clone of a reference, for what comes with it, with no file named, as AutoCAD 2021.</summary>
        public event XrefBeginOperationEventHandler XrefBeginOtherAttached
        {
            add => Listen(_xrefBeginOtherAttached, value);
            remove => _xrefBeginOtherAttached.Remove(value);
        }

        /// <summary>Never raised: the references of a drawing that is opened raise nothing yet.</summary>
        public event XrefBeginOperationEventHandler XrefBeginRestore
        {
            add => Listen(_xrefBeginRestore, value);
            remove => _xrefBeginRestore.Remove(value);
        }

        /// <summary>Never raised: a reference's records are not told one by one.</summary>
        public event XrefRedirectedEventHandler XrefRedirected
        {
            add => Listen(_xrefRedirected, value);
            remove => _xrefRedirected.Remove(value);
        }

        /// <summary>Raised when the reference is attached or read again.</summary>
        public event EventHandler XrefAttachEnded
        {
            add => Listen(_xrefAttachEnded, value);
            remove => _xrefAttachEnded.Remove(value);
        }

        /// <summary>Never raised, as <see cref="XrefBeginRestore"/>.</summary>
        public event EventHandler XrefRestoreEnded
        {
            add => Listen(_xrefRestoreEnded, value);
            remove => _xrefRestoreEnded.Remove(value);
        }

        /// <summary>Never raised, as <see cref="XrefBeginRestore"/>.</summary>
        public event EventHandler XrefRestoreAborted
        {
            add => Listen(_xrefRestoreAborted, value);
            remove => _xrefRestoreAborted.Remove(value);
        }

        /// <summary>Raised when XREF starts an operation.</summary>
        public event XrefSubCommandStartEventHandler XrefSubCommandStart
        {
            add => Listen(_xrefSubCommandStart, value);
            remove => _xrefSubCommandStart.Remove(value);
        }

        /// <summary>Raised when the operation is done.</summary>
        public event XrefSubCommandEndEventHandler XrefSubCommandEnd
        {
            add => Listen(_xrefSubCommandEnd, value);
            remove => _xrefSubCommandEnd.Remove(value);
        }

        /// <summary>Raised where the operation did nothing.</summary>
        public event XrefSubCommandAbortedEventHandler XrefSubCommandAborted
        {
            add => Listen(_xrefSubCommandAborted, value);
            remove => _xrefSubCommandAborted.Remove(value);
        }

        /// <summary>Raised before the drawing is written as a DXF copy: DXFOUT and <c>DxfOut</c>.</summary>
        public event EventHandler BeginDxfOut
        {
            add => Listen(_beginDxfOut, value);
            remove => _beginDxfOut.Remove(value);
        }

        /// <summary>Raised once the DXF is written.</summary>
        public event EventHandler DxfOutComplete
        {
            add => Listen(_dxfOutComplete, value);
            remove => _dxfOutComplete.Remove(value);
        }

        /// <summary>Raised where the DXF could not be written.</summary>
        public event EventHandler AbortDxfOut
        {
            add => Listen(_abortDxfOut, value);
            remove => _abortDxfOut.Remove(value);
        }

        /// <summary>Raised before <c>DxfIn</c> reads a file into the drawing.</summary>
        public event EventHandler BeginDxfIn
        {
            add => Listen(_beginDxfIn, value);
            remove => _beginDxfIn.Remove(value);
        }

        /// <summary>Raised once it is read.</summary>
        public event EventHandler DxfInComplete
        {
            add => Listen(_dxfInComplete, value);
            remove => _dxfInComplete.Remove(value);
        }

        /// <summary>Raised where it could not be read.</summary>
        public event EventHandler AbortDxfIn
        {
            add => Listen(_abortDxfIn, value);
            remove => _abortDxfIn.Remove(value);
        }

        /// <summary>Raised once <c>ReadDwgFile</c> has read a file into the drawing.</summary>
        public event DatabaseIOEventHandler DwgFileOpened
        {
            add => Listen(_dwgFileOpened, value);
            remove => _dwgFileOpened.Remove(value);
        }

        /// <summary>Raised as the drawing goes, after <see cref="DatabaseToBeDestroyed"/>.</summary>
        public event EventHandler Disposed
        {
            add => Listen(_disposed, value);
            remove => _disposed.Remove(value);
        }

        // ---- Made and let go ----

        private static readonly EventList _constructed = new EventList();

        /// <summary>Raised for each drawing a tool makes or is first given: <c>new Database</c>, a wblock, a document's.</summary>
        public static event EventHandler DatabaseConstructed
        {
            add => _constructed.Add(value);
            remove => _constructed.Remove(value);
        }

        private void Constructed() => _constructed.Invoke(h => ((EventHandler)h)(this, EventArgs.Empty));

        private static readonly EventList _xrefAttachAborted = new EventList();

        /// <summary>Raised where an attach stopped; of every drawing, as AutoCAD's.</summary>
        public static event EventHandler XrefAttachAborted
        {
            add => _xrefAttachAborted.Add(value);
            remove => _xrefAttachAborted.Remove(value);
        }

        // ---- The variables ----

        private readonly EventList _variableWillChange = new EventList();
        private readonly EventList _variableChanged = new EventList();
        private CadCommandSession _watched;

        /// <summary>Raised before a variable of the drawing's command line is given another value: SETVAR, a command, a tool.</summary>
        public event SystemVariableChangingEventHandler SystemVariableWillChange
        {
            add
            {
                _variableWillChange.Add(value);
                WatchVariables();
            }
            remove => _variableWillChange.Remove(value);
        }

        /// <summary>Raised once the variable has it.</summary>
        public event SystemVariableChangedEventHandler SystemVariableChanged
        {
            add
            {
                _variableChanged.Add(value);
                WatchVariables();
            }
            remove => _variableChanged.Remove(value);
        }

        // A drawing in the background has no command line, and tells of none.
        private void WatchVariables()
        {
            if (!IsShown || HostApplicationServices.SessionFor(_document) is not CadCommandSession session)
            {
                return;
            }

            if (ReferenceEquals(session, _watched))
            {
                return;
            }

            _watched = session;
            session.SystemVariableChanging += (s, e) =>
            {
                if (ReferenceEquals(session.Document, _document) && !_variableWillChange.IsEmpty)
                {
                    Tell(() =>
                        _variableWillChange.Invoke(h =>
                            ((SystemVariableChangingEventHandler)h)(this, new SystemVariableChangingEventArgs(e.Name))
                        )
                    );
                }
            };
            session.SystemVariableChanged += (s, name) =>
            {
                if (ReferenceEquals(session.Document, _document) && !_variableChanged.IsEmpty)
                {
                    Tell(() =>
                        _variableChanged.Invoke(h =>
                            ((SystemVariableChangedEventHandler)h)(this, new SystemVariableChangedEventArgs(name, true))
                        )
                    );
                }
            };
        }

        // ---- Copies ----

        private void Raise(EventList list) => list.Invoke(h => ((EventHandler)h)(this, EventArgs.Empty));

        private void Raise(EventList list, IdMapping mapping) =>
            list.Invoke(h => ((IdMappingEventHandler)h)(this, new IdMappingEventArgs(mapping)));

        private IdMapping NewMapping(DeepCloneType context, Database from) =>
            new IdMapping
            {
                DeepCloneContext = context,
                OriginalDatabase = from,
                DestinationDatabase = this,
            };

        // Whether an insert, a wblock or an attach is under way, by which the deep clone inside it is told.
        private bool _inserting;
        private bool _wblocking;
        private bool _attaching;

        private DeepCloneType CloneContext =>
            _inserting ? DeepCloneType.Insert
            : _wblocking ? DeepCloneType.Wblock
            : _attaching ? DeepCloneType.SymbolTableMerge
            : DeepCloneType.Copy;

        internal void TellDeepCloneBegins(IdMapping mapping) => Tell(() => Raise(_beginDeepClone, mapping));

        // The pairs are made: the translation, and the Copied of each object that has a handler.
        internal void TellTranslation(IdMapping mapping) => Tell(() => Translated(mapping));

        private void Translated(IdMapping mapping)
        {
            if (_inserting)
            {
                Raise(_insertMappingAvailable, mapping);
            }

            if (_wblocking)
            {
                Raise(_wblockMappingAvailable, mapping);
            }

            Raise(_beginDeepCloneTranslation, mapping);

            foreach (IdPair pair in mapping.Cast<IdPair>().Where(p => p.IsCloned && p.IsPrimary).ToArray())
            {
                if (
                    ReferenceEquals(pair.Key.Database, this)
                    && Listeners(pair.Key.Number) is ObjectListeners own
                    && !own.Copied.IsEmpty
                    && pair.Value.Database?.Given(pair.Value.Number) is DBObject copy
                )
                {
                    Copied(pair.Key.Number, copy);
                }
            }
        }

        internal void TellDeepCloneEnded() => Tell(Ended);

        private void Ended()
        {
            Raise(_deepCloneEnded);

            if (_attaching)
            {
                _xrefBeginOtherAttached.Invoke(h =>
                    ((XrefBeginOperationEventHandler)h)(this, new XrefBeginOperationEventArgs(null, null))
                );
            }
        }

        internal void TellDeepCloneAborted() => Tell(() => Raise(_deepCloneAborted));

        // Around a tool's Insert.
        internal void Inserting(Database from, Action<Action> insert)
        {
            _inserting = true;
            bool done = false;

            try
            {
                Tell(() =>
                    _beginInsert.Invoke(h => ((BeginInsertEventHandler)h)(this, new BeginInsertEventArgs(() => from)))
                );
                IdMapping mapping = NewMapping(DeepCloneType.Insert, from);
                TellDeepCloneBegins(mapping);
                // The insert says when its block is made: the pairs are told before the step that appends is.
                insert(() => TellTranslation(mapping));
                TellDeepCloneEnded();
                done = true;
            }
            finally
            {
                Tell(() => Raise(done ? _insertEnded : _insertAborted));
                _inserting = false;
            }
        }

        internal void TellWblockNotice(Database to) =>
            Tell(() => _wblockNotice.Invoke(h => ((WblockNoticeEventHandler)h)(this, new WblockNoticeEventArgs(to))));

        internal void TellWblockObjects(IdMapping mapping) =>
            Tell(() =>
                _beginWblockObjects.Invoke(h =>
                    ((BeginWblockObjectsEventHandler)h)(this, new BeginWblockObjectsEventArgs(this, mapping))
                )
            );

        private static Database Read(string fileName)
        {
            if (string.IsNullOrEmpty(fileName) || !File.Exists(fileName))
            {
                return null;
            }

            var read = new Database(false, true);
            read.ReadDwgFile(fileName, FileOpenMode.OpenForReadAndAllShare, true, null);
            return read;
        }

        // What the app's commands copy, as OpenCAD2D.Core tells it.
        private IdMapping _cloning;

        private void OnTransfer(CadTransferEvent which, EventArgs arguments) => Tell(() => Transfer(which, arguments));

        private IdMapping Paired(CadIdMappingEventArgs e)
        {
            IdMapping mapping = _cloning ?? NewMapping(CloneContext, this);

            for (int i = 0; i < Math.Min(e.SourceHandles.Count, e.CloneHandles.Count); i++)
            {
                mapping.Add(
                    new IdPair(IdOfHandle(e.SourceHandles[i]), IdOfHandle(e.CloneHandles[i]), true, true, true)
                );
            }

            return mapping;
        }

        // The references of the operation under way, taken as it starts: a detach takes their blocks away.
        private (ObjectIdCollection Ids, string[] Names, string[] Paths) _operated;

        private void Transfer(CadTransferEvent which, EventArgs arguments)
        {
            switch (which)
            {
                case CadTransferEvent.BeginDeepClone:
                    _cloning = NewMapping(CloneContext, this);
                    Raise(_beginDeepClone, _cloning);
                    break;
                case CadTransferEvent.BeginDeepCloneTranslation:
                    Translated(Paired((CadIdMappingEventArgs)arguments));
                    break;
                case CadTransferEvent.DeepCloneEnded:
                    _cloning = null;
                    Ended();
                    break;
                case CadTransferEvent.DeepCloneAborted:
                    _cloning = null;
                    Raise(_deepCloneAborted);
                    break;
                case CadTransferEvent.BeginInsert:
                    _inserting = true;
                    string inserted = ((CadInsertEventArgs)arguments).FileName;
                    _beginInsert.Invoke(h =>
                        ((BeginInsertEventHandler)h)(this, new BeginInsertEventArgs(() => Read(inserted)))
                    );
                    break;
                case CadTransferEvent.InsertEnded:
                    Raise(_insertEnded);
                    _inserting = false;
                    break;
                case CadTransferEvent.InsertAborted:
                    Raise(_insertAborted);
                    _inserting = false;
                    break;
                case CadTransferEvent.WblockNotice:
                    _wblocking = true;
                    _wblockNotice.Invoke(h => ((WblockNoticeEventHandler)h)(this, new WblockNoticeEventArgs(this)));
                    break;
                case CadTransferEvent.BeginWblockBlock:
                    _wblocking = true;
                    string block = ((CadWblockEventArgs)arguments).BlockName;
                    ObjectId blockId =
                        block != null && Drawing.BlockTable.Has(block)
                            ? IdOf(Drawing.BlockTable[block])
                            : ObjectId.Null;
                    _beginWblockBlock.Invoke(h =>
                        ((BeginWblockBlockEventHandler)h)(this, new BeginWblockBlockEventArgs(this, blockId))
                    );
                    break;
                case CadTransferEvent.BeginWblockEntireDatabase:
                    _wblocking = true;
                    _beginWblockEntireDatabase.Invoke(h =>
                        ((BeginWblockEntireDatabaseEventHandler)h)(this, new BeginWblockEntireDatabaseEventArgs(this))
                    );
                    break;
                case CadTransferEvent.BeginWblockSelectedObjects:
                    _wblocking = true;
                    var point = ((CadWblockEventArgs)arguments).BasePoint;
                    _beginWblockSelectedObjects.Invoke(h =>
                        ((BeginWblockSelectedObjectsEventHandler)h)(
                            this,
                            new BeginWblockSelectedObjectsEventArgs(this, new Point3d(point.X, point.Y, point.Z))
                        )
                    );
                    break;
                case CadTransferEvent.WblockEnded:
                    Raise(_wblockEnded);
                    _wblocking = false;
                    break;
                case CadTransferEvent.WblockAborted:
                    Raise(_wblockAborted);
                    _wblocking = false;
                    break;
                case CadTransferEvent.XrefBeginAttached:
                    _attaching = true;
                    string file = ((CadXrefEventArgs)arguments).FileName;
                    _xrefBeginAttached.Invoke(h =>
                        ((XrefBeginOperationEventHandler)h)(
                            this,
                            new XrefBeginOperationEventArgs(file, () => Read(file))
                        )
                    );
                    break;
                case CadTransferEvent.XrefAttachEnded:
                    Raise(_xrefAttachEnded);
                    _attaching = false;
                    break;
                case CadTransferEvent.XrefAttachAborted:
                    Raise(_xrefAttachAborted);
                    _attaching = false;
                    break;
                case CadTransferEvent.XrefSubCommandStart:
                    var started = (CadXrefSubCommandEventArgs)arguments;
                    _operated = (
                        new ObjectIdCollection(
                            started
                                .Names.Where(Drawing.BlockTable.Has)
                                .Select(n => IdOf(Drawing.BlockTable[n]))
                                .ToArray()
                        ),
                        started.Names.ToArray(),
                        started.Paths.ToArray()
                    );
                    _xrefSubCommandStart.Invoke(h =>
                        ((XrefSubCommandStartEventHandler)h)(
                            this,
                            new XrefVetoableSubCommandEventArgs(
                                Operation(started.Operation),
                                _operated.Ids,
                                _operated.Names,
                                _operated.Paths
                            )
                        )
                    );
                    break;
                case CadTransferEvent.XrefSubCommandEnd:
                    var ended = new XrefSubCommandEventArgs(
                        Operation(((CadXrefSubCommandEventArgs)arguments).Operation),
                        _operated.Ids,
                        _operated.Names,
                        _operated.Paths
                    );
                    _xrefSubCommandEnd.Invoke(h => ((XrefSubCommandEndEventHandler)h)(this, ended));
                    break;
                case CadTransferEvent.XrefSubCommandAborted:
                    _attaching = false;
                    var aborted = new XrefSubCommandEventArgs(
                        Operation(((CadXrefSubCommandEventArgs)arguments).Operation),
                        _operated.Ids,
                        _operated.Names,
                        _operated.Paths
                    );
                    _xrefSubCommandAborted.Invoke(h => ((XrefSubCommandAbortedEventHandler)h)(this, aborted));
                    break;
            }
        }

        private static XrefOperation Operation(CadXrefOperation operation) =>
            operation switch
            {
                CadXrefOperation.Attach => XrefOperation.XrefAttachOperation,
                CadXrefOperation.Overlay => XrefOperation.XrefOverlayOperation,
                CadXrefOperation.Detach => XrefOperation.XrefDetachOperation,
                CadXrefOperation.Reload => XrefOperation.XrefReloadOperation,
                CadXrefOperation.Unload => XrefOperation.XrefUnloadOperation,
                CadXrefOperation.Bind => XrefOperation.XrefBindOperation,
                _ => XrefOperation.XrefPathOperation,
            };

        // ---- DXF ----

        private void OnCopyingOut(string fileName, bool? written) =>
            Tell(() =>
                Raise(
                    written == null ? _beginDxfOut
                    : written == true ? _dxfOutComplete
                    : _abortDxfOut
                )
            );

        // Around DxfOut and DxfIn of a tool.
        internal void Exchanging(bool output, Action exchange)
        {
            Tell(() => Raise(output ? _beginDxfOut : _beginDxfIn));
            bool done = false;

            try
            {
                exchange();
                done = true;
            }
            finally
            {
                Tell(() =>
                    Raise(
                        output ? (done ? _dxfOutComplete : _abortDxfOut)
                        : done ? _dxfInComplete
                        : _abortDxfIn
                    )
                );
            }
        }
    }
}
