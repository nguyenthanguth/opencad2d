using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Colors;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using GeoTransform3 = GeometryHelper.Geometry.GeoTransform3;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A drawing, as AutoCAD's <c>Database</c>: that of a document of OpenCAD2D, or one a tool opens in the background with
    /// <c>new Database(false, true)</c> and reads a file into. A document's drawing is changed through transactions, one
    /// undo step each or part of the running command's; a background drawing has no undo, and, as in AutoCAD 2021, an abort
    /// there takes nothing back.
    /// </summary>
    public sealed partial class Database : RXObject
    {
        private static readonly ConditionalWeakTable<CadDocument, Database> Shown =
            new ConditionalWeakTable<CadDocument, Database>();

        // The objects met, by handle, all of the drawing _met: where it was read back they are looked up again together, so
        // that no drawing but the one before is kept for them. Walked only for that, in no order that shows.
        private readonly Dictionary<ulong, Met> _entries = new Dictionary<ulong, Met>();
        private DxfDatabase _met;

        // The document whose drawing this is; for one in the background that records undo, one of its own.
        private CadDocument _document;
        private DxfDatabase _own;
        private bool _read;
        private bool _recording;

        // The changes under way on the drawing's thread, and what they told meanwhile.
        private int _crossing;
        private List<Action> _told;
        private string _filename = string.Empty;

        /// <summary>Makes a drawing in the background with what a new drawing has, as <c>new Database(true, false)</c>.</summary>
        public Database()
            : this(true, false) { }

        /// <summary>Makes a drawing in the background.</summary>
        /// <param name="buildDefaultDrawing">True for a new drawing of layer 0, model space and paper space, in inches as AutoCAD makes it; false for one to read a file into.</param>
        /// <param name="noDocument">True where the drawing belongs to no document; it makes no difference here.</param>
        public Database(bool buildDefaultDrawing, bool noDocument)
            : base(true)
        {
            TransactionManager = new ApplicationServices.TransactionManager(this);

            if (buildDefaultDrawing)
            {
                _own = new DxfDatabase("AC1032")
                {
                    Measurement = DxfMeasurementValue.English,
                    Insunits = DxfUnits.Undefined,
                };
                CadAnnotationScale.EnsureList(_own);
                HoldStandardStyle(_own);
            }

            Constructed();
        }

        // AutoCAD 2021's drawings hold the multiline style STANDARD from the start, so that reading CMLSTYLE or the
        // dictionary of multiline styles writes nothing. A drawing of R12 has no dictionary to hold one.
        private static void HoldStandardStyle(DxfDatabase drawing)
        {
            if (drawing.NamedObjectsDictionary != null)
            {
                CadCommands.EnsureStandardMlineStyle(drawing);
            }
        }

        private Database(CadDocument document)
            : base(true)
        {
            TransactionManager = new ApplicationServices.TransactionManager(this);
            _document = document;
            _read = true;
        }

        /// <summary>Gets the transactions of the drawing.</summary>
        public TransactionManager TransactionManager { get; }

        /// <summary>Gets the path of the file read with <see cref="ReadDwgFile(string, FileOpenMode, bool, string)"/>, or the document's; empty for none.</summary>
        public string Filename => InDocument ? _document.FileName ?? string.Empty : _filename;

        /// <summary>Gets the id of the block of the space shown: model space, or paper space of the layout shown.</summary>
        public ObjectId CurrentSpaceId
        {
            get
            {
                if (IsEmpty)
                {
                    return ObjectId.Null;
                }

                if (_document != null)
                {
                    VerifyThread();
                    return IdOf(_document.WorkingSpace.Block);
                }

                return IdOf(Drawing.TileMode ? Drawing.ModelSpace : Drawing.PaperSpace);
            }
        }

        /// <summary>Gets the id of the table of applications, whose names extended data is kept under.</summary>
        public ObjectId RegAppTableId => IsEmpty ? ObjectId.Null : IdOf(CadRegApps.Table(Drawing));

        // Every application named in extended data about to be written is one of the table, and is written as the table
        // has it; a layer named is one of the drawing.
        internal void RequireRegistered(List<DxfTypedValue> groups)
        {
            IReadOnlyList<KeyValuePair<string, DxfDBObject>> applications = CadRegApps.Records(Drawing);

            for (int i = 0; i < groups.Count; i++)
            {
                if (groups[i].TypeCode == 1001)
                {
                    string given = groups[i].Value;
                    string found = applications
                        .Select(a => a.Key)
                        .FirstOrDefault(n => string.Equals(n, given, StringComparison.OrdinalIgnoreCase));
                    groups[i] = new DxfTypedValue(
                        1001,
                        found ?? throw new Exception(ErrorStatus.RegisteredApplicationIdNotFound)
                    );
                }
                else if (groups[i].TypeCode == 1003)
                {
                    groups[i] = Drawing.LayerTable.Has(groups[i].Value)
                        ? new DxfTypedValue(1003, Drawing.LayerTable[groups[i].Value].Name)
                        : throw new Exception(
                            ErrorStatus.InvalidInput,
                            "Extended data names a layer the drawing has not."
                        );
                }
            }
        }

        /// <summary>Gets the id of the block table; null in a drawing with nothing in it yet.</summary>
        public ObjectId BlockTableId => IsEmpty ? ObjectId.Null : IdOf(Drawing.BlockTable);

        /// <summary>Gets the id of the layer table; null in a drawing with nothing in it yet.</summary>
        public ObjectId LayerTableId => IsEmpty ? ObjectId.Null : IdOf(Drawing.LayerTable);

        /// <summary>Gets the id of layer 0.</summary>
        public ObjectId LayerZero => IsEmpty ? ObjectId.Null : LayerId("0");

        /// <summary>Gets or sets the current layer, which new entities take.</summary>
        public ObjectId Clayer
        {
            get => IsEmpty ? ObjectId.Null : LayerId(Drawing.Clayer);
            set
            {
                RefuseIfOver();

                if (value.IsNull)
                {
                    throw new Exception(ErrorStatus.NullObjectId);
                }

                if (!ReferenceEquals(value.Database, this))
                {
                    throw new Exception(ErrorStatus.WrongDatabase);
                }

                if (!(Find(value.Number) is DxfLayerTableRecord layer))
                {
                    throw new Exception(ErrorStatus.NotThatKindOfClass);
                }

                if (value.IsErased)
                {
                    throw new Exception(ErrorStatus.WasErased);
                }

                Write(new CadEditRecord(CadEditRecordKind.TableChanged, null) { DrawsNothing = true }, () =>
                    Drawing.Clayer = layer.Name
                );
            }
        }

        /// <summary>
        /// Gets or sets the colour new entities take: by layer, by block, of an index or red, green and blue of its own. None
        /// and a negative index are eOutOfRange, as in AutoCAD 2021.
        /// </summary>
        public Color Cecolor
        {
            get => Color.Of(Drawing.CurrentColor);
            set
            {
                EntityColor given = (value ?? throw new NullReferenceException()).EntityColor;

                if (
                    given.IsNone
                    || given.ColorMethod == ColorMethod.LayerOff
                    || (given.IsByAci && given.ColorIndex <= 0)
                )
                {
                    throw new Exception(ErrorStatus.OutOfRange);
                }

                DxfColor color = value.ToDxf();
                RefuseIfOver();
                Setting(() => Refusals.Run(() => Drawing.CurrentColor = color));
            }
        }

        /// <summary>
        /// Gets or sets the transparency new entities take. An alpha more than 90 per cent clear, below 25, is eInvalidInput, where AutoCAD 2021 takes
        /// it.
        /// </summary>
        public Transparency Cetransparency
        {
            get => Transparency.Of(Drawing.Cetransparency);
            set
            {
                DxfTransparency transparency = value.ToDxf();
                RefuseIfOver();
                Setting(() => Refusals.Run(() => Drawing.Cetransparency = transparency));
            }
        }

        // A variable of the drawing, a step U takes back.
        private void Setting(Action write) =>
            Write(new CadEditRecord(CadEditRecordKind.SettingChanged, null) { DrawsNothing = true }, write);

        internal CadDocument Document => _document;

        internal DxfDatabase Drawing
        {
            get
            {
                if (IsDisposed)
                {
                    throw new Exception(ErrorStatus.NotInDatabase, "The drawing is disposed.");
                }

                if (_document != null)
                {
                    VerifyThread();
                }

                return _document?.Database ?? _own ?? throw new Exception(ErrorStatus.NullObjectId);
            }
        }

        private bool IsEmpty => _document == null && _own == null && !IsDisposed;

        // Whether the drawing is a document's.
        internal bool IsShown => InDocument;

        // Whether the drawing is one the app shows, and not one a tool opened in the background.
        private bool InDocument => _document != null && !_recording;

        // The open edit of a document's drawing, told that a write is coming: the running command's undo step is opened
        // first, so that the edit is part of it.
        internal CadDocument.CadOpenEdit Edit
        {
            get
            {
                CadDocument.CadOpenEdit edit = _document?.OpenEdit;

                if (edit != null && !edit.Started)
                {
                    HostApplicationServices.SessionFor(_document)?.OpenUndoStep();
                }

                return edit;
            }
        }

        /// <summary>Gets the id of the object of a handle; eUnknownHandle where there is none.</summary>
        /// <param name="createIfNotFound">Ignored: no id is made for a handle no object has.</param>
        /// <param name="objHandle">The handle.</param>
        /// <param name="identifier">Ignored.</param>
        /// <returns>The id.</returns>
        public ObjectId GetObjectId(bool createIfNotFound, Handle objHandle, int identifier) =>
            TryGetObjectId(objHandle, out ObjectId id) ? id : throw new Exception(ErrorStatus.UnknownHandle);

        /// <summary>Gets the id of the object of a handle, an erased object among them.</summary>
        /// <param name="objHandle">The handle.</param>
        /// <param name="id">The id; null where there is none.</param>
        /// <returns>Whether there is one.</returns>
        public bool TryGetObjectId(Handle objHandle, out ObjectId id)
        {
            ulong number = (ulong)objHandle.Value;
            id = number != 0 && !IsEmpty && Find(number) != null ? new ObjectId(this, number) : ObjectId.Null;
            return !id.IsNull;
        }

        /// <summary>Reads a DWG into a new drawing; the file is read whole and let go.</summary>
        /// <param name="fileName">The file.</param>
        /// <param name="mode">
        /// Whether another program writing the file refuses the read (eFileSharingViolation), as AutoCAD's modes do; the file
        /// is not held afterwards.
        /// </param>
        /// <param name="allowCPConversion">Ignored: a DWG says its own code page.</param>
        /// <param name="password">Ignored: a drawing with a password is not read.</param>
        public void ReadDwgFile(string fileName, FileOpenMode mode, bool allowCPConversion, string password)
        {
            RequireShare(
                fileName,
                mode == FileOpenMode.OpenForReadAndReadShare || mode == FileOpenMode.OpenForReadAndWriteNoShare
                    ? FileShare.Read
                    : FileShare.ReadWrite | FileShare.Delete
            );
            ReadDwg(fileName);
        }

        /// <summary>Reads a DWG into a new drawing; the file is read whole and let go.</summary>
        /// <param name="fileName">The file.</param>
        /// <param name="fileSharing">How it is shared while read.</param>
        /// <param name="allowCPConversion">Ignored: a DWG says its own code page.</param>
        /// <param name="password">Ignored: a drawing with a password is not read.</param>
        public void ReadDwgFile(string fileName, FileShare fileSharing, bool allowCPConversion, string password) =>
            ReadDwg(fileName);

        // What ReadDwgFile does, told once the file is read.
        private void ReadDwg(string fileName)
        {
            Read(fileName, true);
            Told(_dwgFileOpened, _filename);
        }

        /// <summary>Reads a DXF into a new drawing.</summary>
        /// <param name="fileName">The file.</param>
        /// <param name="logFilename">Ignored: no log is written.</param>
        public void DxfIn(string fileName, string logFilename) => Exchanging(false, () => Read(fileName, false));

        /// <summary>Lets go of the file read. It is read whole by <see cref="ReadDwgFile(string, FileOpenMode, bool, string)"/>, so none is held.</summary>
        /// <param name="closeFile">Ignored.</param>
        public void CloseInput(bool closeFile)
        {
            if (IsDisposed)
            {
                throw new Exception(ErrorStatus.NotInDatabase, "The drawing is disposed.");
            }
        }

        /// <summary>Writes the drawing as a DWG, whatever the name ends in, as AutoCAD does.</summary>
        /// <param name="fileName">The file.</param>
        /// <param name="version">AC1015 (R2000) to AC1032 (2018).</param>
        public void SaveAs(string fileName, DwgVersion version)
        {
            ArgumentException.ThrowIfNullOrEmpty(fileName);

            string named = version switch
            {
                DwgVersion.AC1015 => "AC1015",
                DwgVersion.AC1800 => "AC1018",
                DwgVersion.AC1021 => "AC1021",
                DwgVersion.AC1024 => "AC1024",
                DwgVersion.AC1027 => "AC1027",
                DwgVersion.AC1032 => "AC1032",
                _ => throw new Exception(ErrorStatus.InvalidInput, "A DWG is written as R2000 to 2018 only."),
            };

            // A save that cannot begin tells nothing, as AutoCAD 2021's to a folder there is not.
            bool begun = Directory.Exists(Path.GetDirectoryName(Path.GetFullPath(fileName)));

            if (begun)
            {
                Told(_beginSave, fileName);
            }

            try
            {
                OnOwner(() =>
                {
                    // The drawing shown keeps its UCS and tiles beside it until it is saved: they are saved with it.
                    using IDisposable readied = InDocument ? _document.ReadiedForCopy() : null;
                    byte[] bytes = CadDrawingFile.EncodeDwg(Drawing, named, null, null, out _);
                    CadDrawingFile.WriteAtomically(fileName, temporary => File.WriteAllBytes(temporary, bytes), false);
                });
                Saved(named);
            }
            catch (System.Exception refused)
            {
                // A save that began is told as aborted whatever stopped it, the file system or the writer.
                if (begun)
                {
                    Told(_abortSave);
                }

                if (
                    refused is IOException
                    || refused is UnauthorizedAccessException
                    || refused is NotSupportedException
                )
                {
                    throw new Exception(ErrorStatus.FilerError, refused.Message);
                }

                throw;
            }

            if (begun)
            {
                Told(_saveComplete, fileName);
            }
        }

        // What Dispose does: a drawing opened in the background is closed, its transactions ended and its ids no longer
        // valid. A document's drawing is the document's to close.
        /// <inheritdoc/>
        protected override void Dispose(bool A_0)
        {
            // As AutoCAD 2021, the drawing of an external reference is its host's: a tool's dispose leaves it, and its ids.
            if (InDocument || IsDisposed || ReferencedBy != null)
            {
                return;
            }

            TransactionManager.End();
            Destroyed();
            Told(_disposed);
            IsDisposed = true;

            // A wrapper a tool still holds has its cell, and through an object in it would keep the drawing.
            foreach (Met met in _entries.Values)
            {
                met.Set(null, true);
            }

            _entries.Clear();
            _met = null;
            _own = null;
            _document = null;
        }

        // Every change of the drawing, and so what tells the window of it (the events of a commit or an abort), goes through
        // here: where a command runs off the thread that owns the drawing, the call is put on that thread, and a thread the
        // tool started is refused. Calls nest.
        internal void OnOwner(Action change)
        {
            _crossing++;
            bool made = false;

            try
            {
                if (ShownDocument is Document shown)
                {
                    shown.OnOwner(change);
                }
                else
                {
                    change();
                }

                made = true;
            }
            finally
            {
                // A change refused tells nothing.
                if (--_crossing == 0 && !made)
                {
                    _told = null;
                }
            }

            if (_crossing == 0 && _told != null)
            {
                List<Action> told = _told;
                _told = null;
                told.ForEach(raise => raise());
            }
        }

        // The one place an object's events are raised from (README.md, Events): on the thread that made the call, before the
        // call returns. What is told while a change is on the drawing's thread is kept until the change is back, so that a
        // handler never runs behind the back of the tool's thread, where it could ask nothing and no transaction of the
        // command would be its own.
        internal void Tell(Action raise)
        {
            if (_crossing > 0)
            {
                (_told ??= new List<Action>()).Add(raise);
            }
            else
            {
                raise();
            }
        }

        // What reads a document's drawing without changing it asks here: a thread the tool started is told so.
        internal void VerifyThread()
        {
            // The thread of a command is the drawing's own or takes turns with it: nothing to look up on every read.
            if (CadCodeRun.Current == null)
            {
                ShownDocument?.VerifyThread();
            }
        }

        // The document of a drawing the app shows, as a tool reaches it; null for a drawing opened in the background.
        private Document ShownDocument =>
            _document != null && HostApplicationServices.SessionFor(_document) is CadCommandSession session
                ? Application.DocumentManager.Of(session)
                : null;

        /// <summary>Gets whether the drawing's document was closed: its transactions are over and nothing more is written.</summary>
        internal bool IsClosed { get; private set; }

        /// <summary>Told that the document of the drawing is closed: a tool whose code goes on writes nothing into it.</summary>
        internal void Closed()
        {
            IsClosed = true;
            TransactionManager.Abandon("The drawing is closed.");
        }

        // Whether an abort gives the drawing back: a background drawing has no undo.
        internal bool RecordsUndo => _document != null;

        // Refuses a write where there is no drawing to write into any more.
        internal void RefuseIfOver()
        {
            // AutoCAD 2021 lets code that draws write; here the list being made would be taken apart under it.
            if (Hosting.OverruleDraw.Drawing)
            {
                throw new Exception(ErrorStatus.WasNotifying, "The drawing is not written while it is drawn.");
            }

            // A drawing the tool opened in the background is its own still.
            if (IsClosed || (InDocument && ToolRun.Current?.IsOver == true))
            {
                throw new Exception(
                    ErrorStatus.NotOpenForWrite,
                    IsClosed ? "The drawing is closed." : "The command has ended."
                );
            }
        }

        // A drawing the app shows that has no STANDARD is given it as a tool first reaches it: no step for U, and the
        // drawing is not marked as changed.
        internal static Database Of(CadDocument document)
        {
            if (Shown.TryGetValue(document, out Database known))
            {
                return known;
            }

            bool made = false;
            Database database = Shown.GetValue(document, d =>
            {
                d.HoldStandardMlineStyle();
                made = true;
                return new Database(d);
            });

            // Told once the drawing is known by its document, so that a handler that asks for it is given this one.
            if (made)
            {
                database.Constructed();
            }

            return database;
        }

        // Told of a document the app let go: a tool that still holds its drawing writes nothing into it.
        internal static void LetGo(CadDocument document)
        {
            if (Shown.TryGetValue(document, out Database database))
            {
                database.Closed();
            }
        }

        // The object of a handle, erased ones among them; null where the drawing never had one. An object gone from a
        // drawing read back (U, an abort) is kept as a copy of what it was.
        internal DxfDBObject Find(ulong handle) => Find(handle, out _);

        // As Find, also saying whether the object is gone from the drawing.
        internal DxfDBObject Find(ulong handle, out bool gone)
        {
            Meet();

            if (_entries.TryGetValue(handle, out Met entry))
            {
                // What a command put in the object's place (HandOverTo, AUDIT) is what the handle names now.
                if (!entry.Gone && !CadDocument.Stands(entry.Object) && Look(handle) is DxfDBObject now)
                {
                    entry.Set(now, false, entry.Block);
                }

                gone = entry.Gone;
                return entry.Object;
            }

            gone = false;
            DxfDBObject found = Look(handle);

            if (found != null)
            {
                _entries[handle] = new Met(found);
            }

            return found;
        }

        // The cell of a handle, for one who has just found its object in the drawing as it is now.
        internal Met MetOf(ulong handle, DxfDBObject found)
        {
            Meet(Current);

            if (!_entries.TryGetValue(handle, out Met met))
            {
                _entries[handle] = met = new Met(found);
            }

            return met;
        }

        // The drawing as it is now, without asking the thread: for one who has just found an object in it.
        internal DxfDatabase Current => _document?.Database ?? _own;

        // Whether the cell a wrapper kept holds what a look-up of its handle gives: the cells are of the drawing as it is,
        // and the object stands for its record there. The thread is asked once an open: the thread that asked is not asked
        // again, and another one is, by the look-up.
        internal bool Still(Met kept, int seen, int thread)
        {
            CadDocument document = _document;

            return kept.Changes == seen
                && ReferenceEquals(document?.Database ?? _own, _met)
                && (document == null || thread == Environment.CurrentManagedThreadId || CadCodeRun.Current != null)
                && CadDocument.Stands(kept.Object);
        }

        // Where the drawing was read back since it was last met, the objects met are looked up in it again.
        private void Meet() => Meet(Drawing);

        private void Meet(DxfDatabase drawing)
        {
            if (!ReferenceEquals(drawing, _met))
            {
                _met = drawing;

                foreach (ulong met in new List<ulong>(_entries.Keys))
                {
                    LookAgain(met);
                }
            }
        }

        private DxfDBObject Look(ulong handle)
        {
            string hex = handle.ToString("X", CultureInfo.InvariantCulture);
            return _met.TryGetObject(hex, out DxfDBObject live)
                ? live
                : CadRegApps.Records(_met).Select(r => r.Value).FirstOrDefault(r => r.Handle == hex)
                    ?? _document?.FindKept(hex);
        }

        private void LookAgain(ulong handle)
        {
            Met entry = _entries[handle];

            if (Look(handle) is DxfDBObject found)
            {
                entry.Set(found, false);
            }
            else if (!entry.Gone)
            {
                entry.Set(Copy(entry.Object), true);
            }
        }

        // What is kept of an object gone: a copy of no drawing where one can be made, so that the drawing it was in is let go.
        private static DxfDBObject Copy(DxfDBObject gone)
        {
            if (gone is DxfEntity { IsErased: false } entity)
            {
                try
                {
                    return entity.Clone();
                }
                catch (System.Exception refused)
                    when (refused is InvalidOperationException || refused is NotSupportedException)
                {
                    return entity;
                }
            }

            return gone;
        }

        // A handle whose object was replaced by another.
        internal void Replaced(ulong handle, DxfEntity made) => Meeting(handle, made);

        private void Meeting(ulong handle, DxfDBObject found, DxfBlockTableRecord block = null)
        {
            if (_entries.TryGetValue(handle, out Met met))
            {
                met.Set(found, false, block);
            }
            else
            {
                _entries[handle] = new Met(found) { Block = block };
            }
        }

        // Whether U or an abort took the object out of the drawing: what is found of it is a copy.
        internal bool IsGone(ulong handle) => Find(handle, out bool gone) == null || gone;

        internal bool IsErased(ulong handle)
        {
            DxfDBObject found = Find(handle, out bool gone);
            return found == null || gone || found.IsErased;
        }

        internal ObjectId IdOf(DxfDBObject found) => IdOfFound(found, null);

        // With the drawing where the caller has just asked for it, so that the thread is not checked a second time: a name is
        // looked up many times over.
        internal ObjectId IdOfFound(DxfDBObject found, DxfDatabase drawing)
        {
            if (found?.Handle == null)
            {
                return ObjectId.Null;
            }

            ulong handle = ulong.Parse(found.Handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

            // Met first, so that the objects of a drawing read back are not taken for this one's.
            Meet(drawing ?? Drawing);

            if (!_entries.TryGetValue(handle, out Met met) || !ReferenceEquals(met.Object, found) || met.Gone)
            {
                Meeting(handle, found);
            }

            return new ObjectId(this, handle);
        }

        internal ObjectId IdOfHandle(string hex) =>
            ulong.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong handle) && handle != 0
                ? new ObjectId(this, handle)
                : ObjectId.Null;

        // The wrapper of an object just found, which it keeps.
        internal DBObject Wrap(ulong handle, DxfDBObject found)
        {
            if (found == null)
            {
                throw new Exception(ErrorStatus.WasErased);
            }

            DBObject made = RegAppClass(found) switch
            {
                "AcDbRegAppTable" => new RegAppTable(this, handle),
                "AcDbRegAppTableRecord" => new RegAppTableRecord(this, handle),
                _ => IsWithDefault(found)
                    ? new DictionaryWithDefaultDictionary(this, handle)
                    : ObjectClasses.Wrap(this, handle, found),
            };
            made.Keep(found);
            return made;
        }

        internal RXClass ClassOf(ulong handle)
        {
            DxfDBObject found = Find(handle);
            return RegAppClass(found) is string name ? RXClasses.Named(name)
                : IsWithDefault(found) ? RXClasses.Named("AcDbDictionaryWithDefault")
                : RXClasses.Of(found);
        }

        private static bool IsWithDefault(DxfDBObject found) =>
            found is DxfDBDictionary && CadObjectRecords.TypeOf(found) == "ACDBDICTIONARYWDFLT";

        // The library has no class for the table of applications or its records, which are told by where they stand. Asked
        // of every object opened, so an entity is told at once.
        private string RegAppClass(DxfDBObject found) =>
            found == null || found is DxfEntity || found is DxfSymbolTable || found is DxfSymbolTableRecord ? null
            : CadRegApps.Table(Drawing)?.Handle == found.Handle ? "AcDbRegAppTable"
            : CadRegApps.Records(Drawing).Any(a => a.Value.Handle == found.Handle) ? "AcDbRegAppTableRecord"
            : null;

        internal ObjectId LayerId(string name) =>
            Drawing.LayerTable.Has(name) ? IdOf(Drawing.LayerTable[name]) : ObjectId.Null;

        internal ObjectId LinetypeId(string name) =>
            Drawing.LinetypeTable.Has(name) ? IdOf(Drawing.LinetypeTable[name]) : ObjectId.Null;

        // The material an entity names; by layer where it names none, as AutoCAD reads it.
        internal ObjectId MaterialOf(DxfEntity entity)
        {
            string handle = CadEntityMaterial.Of(entity);
            return handle != null ? IdOfHandle(handle) : Material("ByLayer");
        }

        internal string MaterialName(DxfEntity entity)
        {
            string handle = CadEntityMaterial.Of(entity);

            foreach (DxfDBDictionaryEntry entry in Materials)
            {
                if (string.Equals(entry.Value?.Handle, handle, StringComparison.OrdinalIgnoreCase))
                {
                    return entry.Key;
                }
            }

            return "ByLayer";
        }

        // Null for ByLayer in a drawing that has no materials at all.
        internal ObjectId MaterialNamed(string name) =>
            Material(name) is { IsNull: false } found ? found
            : Drawing.MaterialDictionary == null && string.Equals(name, "ByLayer", StringComparison.OrdinalIgnoreCase)
                ? ObjectId.Null
            : throw new Exception(ErrorStatus.KeyNotFound);

        // The handle an entity is to write for a material; none for by layer.
        internal string MaterialHandle(ObjectId id)
        {
            foreach (DxfDBDictionaryEntry entry in Materials)
            {
                if (entry.Value != null && IdOfHandle(entry.Value.Handle) == id)
                {
                    return string.Equals(entry.Key, "ByLayer", StringComparison.OrdinalIgnoreCase)
                        ? null
                        : entry.Value.Handle;
                }
            }

            throw new Exception(ErrorStatus.NotThatKindOfClass);
        }

        private IEnumerable<DxfDBDictionaryEntry> Materials =>
            Drawing.MaterialDictionary ?? Enumerable.Empty<DxfDBDictionaryEntry>();

        private ObjectId Material(string name) =>
            Drawing.MaterialDictionary is DxfDBDictionary materials && materials.Contains(name)
                ? IdOfHandle(materials.GetAt(name).Handle)
                : ObjectId.Null;

        // The name as the table writes it.
        internal string LayerName(string name) =>
            !string.IsNullOrEmpty(name) && Drawing.LayerTable.Has(name)
                ? Drawing.LayerTable[name].Name
                : throw new Exception(ErrorStatus.KeyNotFound);

        internal string LinetypeName(string name)
        {
            if (string.Equals(name, "ByLayer", StringComparison.OrdinalIgnoreCase))
            {
                return "ByLayer";
            }

            if (string.Equals(name, "ByBlock", StringComparison.OrdinalIgnoreCase))
            {
                return "ByBlock";
            }

            return !string.IsNullOrEmpty(name) && Drawing.LinetypeTable.Has(name)
                ? Drawing.LinetypeTable[name].Name
                : throw new Exception(ErrorStatus.KeyNotFound);
        }

        // An object of the drawing is about to be written.
        internal void Changing(DxfDBObject changed)
        {
            CadDocument.CadOpenEdit edit = Edit;

            if (changed is DxfEntity entity)
            {
                // What a tool's overrule writes while a command writes is part of the command's edit.
                if (edit == null && CadObjectOverrules.Writing is { } writing && writing.Document == _document)
                {
                    writing.Record(new CadEditRecord(CadEditRecordKind.Reshaped, Holder(entity).Handle));
                }

                // An attribute is drawn and taken back with its block reference.
                DxfEntity holder = Holder(entity);
                Writing(entity, holder);
                edit?.Changing(holder);
            }
            else
            {
                edit?.TableWritten();
            }
        }

        internal void Erase(DxfDBObject target, bool erasing)
        {
            if (target.IsErased == erasing)
            {
                return;
            }

            ulong handle = ulong.Parse(target.Handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

            if (erasing)
            {
                if (target is DxfEntity entity)
                {
                    var block = entity.Owner as DxfBlockTableRecord;

                    if (Holder(entity) != entity)
                    {
                        Changing(entity);
                    }
                    else
                    {
                        Edit?.Erasing(entity);
                    }

                    Refusals.Run(entity.Erase);
                    Meeting(handle, entity, block);
                }
                else
                {
                    if (target is DxfLayerTableRecord { Name: "0" })
                    {
                        throw new Exception(ErrorStatus.CannotBeErasedByCaller);
                    }

                    Changing(target);

                    try
                    {
                        if (target is DxfDBDictionary dictionary)
                        {
                            if (!CadObjectRecords.EraseDictionary(Drawing, dictionary))
                            {
                                throw new Exception(ErrorStatus.CannotBeErasedByCaller);
                            }
                        }
                        else
                        {
                            target.Erase();
                        }

                        if (target is DxfSymbolTableRecord record)
                        {
                            // Met before, so that its id stays what it was.
                            _erasedRecords ??= new List<ulong>();

                            if (!_erasedRecords.Contains(handle))
                            {
                                _erasedRecords.Add(handle);
                            }
                        }
                    }
                    catch (System.Exception refused)
                        when (refused is InvalidOperationException || refused is NotSupportedException)
                    {
                        throw new Exception(ErrorStatus.CannotBeErasedByCaller, refused.Message);
                    }
                }

                return;
            }

            // An erased entity is brought back where the drawing it was erased from is still the one shown.
            if (!(target is DxfEntity back) || !(_entries[handle].Block is DxfBlockTableRecord home))
            {
                throw new Exception(
                    ErrorStatus.NotImplementedYet,
                    "Only an entity erased since the drawing was read is brought back."
                );
            }

            CadDocument.CadOpenEdit edit = Edit;
            edit?.Start();
            Refusals.Run(() => Drawing.UneraseObjects(new[] { back }));
            edit?.Unerased(home, back);
        }

        // What a drawing cannot take is refused, and what was made for another drawing is made for this one: before an
        // entity of no drawing is appended, or takes another's place.
        internal void Admit(DBObject entity)
        {
            if (entity is Region { IsNull: true })
            {
                throw new Exception(ErrorStatus.NotImplementedYet, "A region of nothing is not kept in a drawing yet.");
            }

            if (entity is MPolygon)
            {
                throw new Exception(ErrorStatus.NotImplementedYet, "An MPolygon is not kept in a drawing yet.");
            }

            (entity as RasterImage)?.RequirePicture();
            (entity as PdfReference)?.RequireSheet();
            (entity as Region)?.MadeFor(Drawing);
        }

        // The style new multilines take: CMLSTYLE, STANDARD made where the drawing has none yet.
        internal ObjectId CurrentMlineStyle()
        {
            // A drawing of R12 has no dictionary to hold one.
            if (Drawing.CmlstyleID == null && Drawing.NamedObjectsDictionary != null)
            {
                Write(new CadEditRecord(CadEditRecordKind.TableChanged, null), () =>
                    CadCommands.EnsureStandardMlineStyle(Drawing)
                );
            }

            return Drawing.CmlstyleID is { } style ? IdOf(style) : ObjectId.Null;
        }

        // An edit of associative arrays by the app's own code: part of the open transaction where there is one, else a step
        // of its own. An entity it changes is named to the edit's gate.
        internal void ArrayEdit(DxfEntity changed, Action<CadDocument, CadEditScope> edit)
        {
            RefuseIfOver();
            OnOwner(() =>
            {
                CadDocument document = _document ?? CadDocument.From(Drawing);

                // A transaction that has written nothing yet takes this edit in, so that its abort takes it back.
                Edit?.Start();
                System.Exception thrown = null;
                CadEditResult result = document.ApplyEdit(
                    "ARRAY",
                    changed == null
                        ? null
                        : new[] { new CadEditRecord(CadEditRecordKind.Reshaped, changed.Handle, "ARRAY") },
                    scope =>
                    {
                        try
                        {
                            edit(document, scope);
                        }
                        catch (System.Exception failed)
                        {
                            thrown = failed;
                            throw;
                        }
                    }
                );

                if (thrown != null)
                {
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(thrown);
                }

                if (!result.Succeeded)
                {
                    throw new Exception(ErrorStatus.InvalidInput, result.Message);
                }
            });
        }

        // What the app does to an associative array after moving it; nothing for any other INSERT.
        internal void ArrayMoved(DxfBlockReference insert, GeoTransform3 by)
        {
            if (CadArrays.Find(Drawing, insert, collectModifyActions: false) != null)
            {
                OnOwner(() => Refusals.Run(() => Drawing.TransformAssociativeArrays(new DxfEntity[] { insert }, by)));
            }
        }

        // The network of associative actions of a space, or the drawing's for no block; null where there is none.
        internal ObjectId NetworkId(DxfBlockTableRecord block)
        {
            DxfDBObject owner = block == null ? Drawing.NamedObjectsDictionary : block.ExtensionDictionary;
            return
                owner is DxfDBDictionary root
                && root.Contains("ACAD_ASSOCNETWORK")
                && root["ACAD_ASSOCNETWORK"] is DxfDBDictionary wrapper
                && wrapper.Contains("ACAD_ASSOCNETWORK")
                ? IdOf(wrapper["ACAD_ASSOCNETWORK"])
                : ObjectId.Null;
        }

        // Makes the network of a space and lists it in the drawing's, a step U takes back.
        internal void MakeNetwork(DxfBlockTableRecord block)
        {
            RefuseIfOver();

            if (!CadConstraints.CanHold(Drawing))
            {
                throw new Exception(ErrorStatus.NotImplementedYet, "A drawing of before R2010 holds no network.");
            }

            Write(new CadEditRecord(CadEditRecordKind.TableChanged, null), () =>
                CadCenterMarks.MakeNetwork(Drawing, block)
            );
        }

        internal ObjectIdCollection ActionsOf(DxfDBObject network)
        {
            var ids = new ObjectIdCollection();

            foreach (string handle in CadCenterMarks.ActionsOf(Drawing, network))
            {
                if (Drawing.TryGetObject(handle, out DxfDBObject found) && !found.IsErased)
                {
                    ids.Add(IdOf(found));
                }
            }

            return ids;
        }

        // The parameter a variable holds, with the constraints of its space as they are read.
        internal (CadSpace Space, CadConstraints.Work Work, CadParameter Parameter) Parameter(string handle) =>
            CadParameters.Find(_document ?? CadDocument.From(Drawing), handle);

        // An edit of the parameters by the app's own code, part of the open transaction where there is one.
        internal CadEditResult ParameterEdit(Func<CadDocument, CadEditResult> edit)
        {
            RefuseIfOver();
            CadEditResult made = null;
            OnOwner(() =>
            {
                // A transaction that has written nothing yet takes this edit in, so that its abort takes it back.
                Edit?.Start();
                Refusals.Run(() => made = edit(_document ?? CadDocument.From(Drawing)));
            });
            return made;
        }

        internal void Append(DxfBlockTableRecord block, Entity entity)
        {
            Admit(entity);
            entity.TakeDefaults(this);
            entity.Appending(this);
            var made = (DxfEntity)entity.Dxf;
            CadDocument.CadOpenEdit edit = Edit;
            edit?.Start();
            Refusals.Run(() => block.AppendEntity(made));
            Adopt(entity, made);
            edit?.Added(block, made);
        }

        internal void Register(RegAppTableRecord record)
        {
            string name = record.Name;

            if (name.Length == 0)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            if (CadRegApps.Records(Drawing).Any(a => string.Equals(a.Key, name, StringComparison.OrdinalIgnoreCase)))
            {
                throw new Exception(ErrorStatus.DuplicateRecordName);
            }

            var change = new CadEditRecord(CadEditRecordKind.TableChanged, null, newValue: name);
            Write(change, () => Refusals.Run(() => CadRegApps.Add(Drawing, name)));
            Adopt(
                record,
                CadRegApps
                    .Records(Drawing)
                    .First(a => string.Equals(a.Key, name, StringComparison.OrdinalIgnoreCase))
                    .Value
            );
        }

        internal void Add(DxfSymbolTable table, SymbolTableRecord record)
        {
            var made = (DxfSymbolTableRecord)record.Dxf;
            string name = made.Name;

            if (!string.IsNullOrEmpty(name) && table.Has(name))
            {
                throw new Exception(ErrorStatus.DuplicateRecordName);
            }

            var change = new CadEditRecord(CadEditRecordKind.TableChanged, null, newValue: name)
            {
                AddsLayer = table is DxfLayerTable,
                AddsBlock = table is DxfBlockTable,
            };
            Write(change, () => Refusals.Run(() => table.Add(made)));
            Adopt(record, made);

            if (record is AbstractViewTableRecord view)
            {
                Write(new CadEditRecord(CadEditRecordKind.TableChanged, null), () => Refusals.Run(view.Added));
            }
        }

        internal void CheckRename(DxfSymbolTableRecord record, string name)
        {
            DxfSymbolTable table = TableOf(record);

            if (record is DxfLayerTableRecord { Name: "0" } && name != "0")
            {
                throw new Exception(ErrorStatus.InvalidInput, "Layer 0 keeps its name.");
            }

            if (table.Has(name) && !ReferenceEquals(table[name], record))
            {
                throw new Exception(ErrorStatus.DuplicateRecordName);
            }

            if (record is DxfLinetypeTableRecord { Name: var old } && IsKeptLinetype(old))
            {
                throw new Exception(ErrorStatus.DuplicateRecordName);
            }
        }

        private static bool IsKeptLinetype(string name) =>
            string.Equals(name, "ByLayer", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "ByBlock", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Continuous", StringComparison.OrdinalIgnoreCase);

        private DxfSymbolTable TableOf(DxfSymbolTableRecord record) =>
            record switch
            {
                DxfLayerTableRecord => Drawing.LayerTable,
                DxfLinetypeTableRecord => Drawing.LinetypeTable,
                DxfTextStyleTableRecord => Drawing.TextStyleTable,
                DxfDimStyleTableRecord => Drawing.DimStyleTable,
                DxfViewTableRecord => Drawing.ViewTable,
                DxfViewportTableRecord => Drawing.ViewportTable,
                DxfUcsTableRecord => Drawing.UcsTable,
                _ => Drawing.BlockTable,
            };

        // The records of a table erased since the drawing was read, which the library no longer keeps in it. One that U or
        // an abort brought back is not among them; one that REDO took away again is.
        internal IEnumerable<(ObjectId Id, DxfSymbolTableRecord Record)> ErasedRecords(DxfSymbolTable table)
        {
            foreach (ulong handle in _erasedRecords ?? Enumerable.Empty<ulong>())
            {
                if (
                    Find(handle, out bool gone) is DxfSymbolTableRecord record
                    && (gone || record.IsErased)
                    && ReferenceEquals(TableOf(record), table)
                )
                {
                    yield return (new ObjectId(this, handle), record);
                }
            }
        }

        private List<ulong> _erasedRecords;

        internal void Adopt(DBObject wrapper, DxfDBObject made)
        {
            ulong handle = IdOf(made).Number;
            wrapper.Bind(this, handle);
            TransactionManager.Appended(wrapper);

            // As AutoCAD 2021, an object appended is told opened as it enters the drawing, a deep clone's copy not.
            if (!_deepCopying && (!_openedForModify.IsEmpty || _listeners != null))
            {
                wrapper.OpeningTold();
                Tell(() => Opening(handle, false));
            }
        }

        // A change of the drawing's tables, in the open edit where there is one, else a step of its own.
        internal void Write(CadEditRecord record, Action write) => OnOwner(() => WriteHere(record, write));

        private void WriteHere(CadEditRecord record, Action write)
        {
            if (_document == null)
            {
                write();
                return;
            }

            CadDocument.CadOpenLevel alone = _document.OpenEdit == null ? _document.OpenForEdit("Database") : null;

            try
            {
                Edit.Table(record);
                write();
                alone?.Commit();
                alone = null;
            }
            finally
            {
                alone?.Abort();
            }
        }

        private static void RequireShare(string fileName, FileShare share)
        {
            if (!File.Exists(fileName))
            {
                return;
            }

            try
            {
                using (new FileStream(fileName, FileMode.Open, FileAccess.Read, share)) { }
            }
            catch (IOException refused)
            {
                throw new Exception(ErrorStatus.FileSharingViolation, refused.Message);
            }
            catch (UnauthorizedAccessException refused)
            {
                throw new Exception(ErrorStatus.FileAccessErr, refused.Message);
            }
        }

        private void Read(string fileName, bool dwg)
        {
            ArgumentException.ThrowIfNullOrEmpty(fileName);

            if (_read)
            {
                throw new Exception(ErrorStatus.RepeatedDwgRead);
            }

            if (Directory.Exists(fileName))
            {
                throw new Exception(ErrorStatus.FileAccessErr);
            }

            if (!File.Exists(fileName))
            {
                throw new Exception(ErrorStatus.FileNotFound);
            }

            if (dwg != CadDrawingFile.IsDwg(fileName))
            {
                throw new Exception(dwg ? ErrorStatus.BadDwgHeader : ErrorStatus.BadDxfFile);
            }

            try
            {
                _own = CadDocument.Open(fileName).Database;
                HoldStandardStyle(_own);
            }
            catch (System.Exception refused) when (refused is not OutOfMemoryException)
            {
                throw new Exception(ErrorStatus.FilerError, refused.Message);
            }

            _read = true;
            _entries.Clear();
            _met = null;
            _filename = Path.GetFullPath(fileName);
        }

        // What the drawing has of a handle: one cell a handle for as long as the drawing is open, changed in place, as the
        // wrappers of the handle hold it.
        internal sealed class Met
        {
            public Met(DxfDBObject found) => Object = found;

            public DxfDBObject Object { get; private set; }

            // Counts the times another object was put in the cell: a wrapper that saw the same count has seen the object.
            public int Changes { get; private set; }

            public bool Gone { get; private set; }

            // The block an erased entity was in.
            public DxfBlockTableRecord Block { get; set; }

            public void Set(DxfDBObject found, bool gone, DxfBlockTableRecord block = null)
            {
                if (!ReferenceEquals(found, Object))
                {
                    Changes++;
                }

                Object = found;
                Gone = gone;
                Block = block;
            }
        }
    }
}
