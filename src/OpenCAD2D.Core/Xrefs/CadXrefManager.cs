using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The external references and images of a document as the presenter shows them: each file found where AutoCAD looks
    /// for it, an external reference read once and drawn as the content of its block, and what was unloaded. Nothing it reads
    /// is written into the drawing but by -XREF Bind (<see cref="DxfDatabase.BindXref(DxfBlockTableRecord, DxfDatabase, bool)"/>): an external reference is shown, and
    /// saving writes its block and INSERTs alone, as AutoCAD writes them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A file is looked for as AutoCAD looks: the path the drawing saved, from the folder of the drawing that names it where
    /// the path is not full; then the file's name in that folder; then in the folder of the document's drawing; then in each
    /// of the document's <see cref="CadDocument.SupportFolders"/>. The reference <c>..\xref\grid.dxf</c> of a drawing in
    /// <c>D:\Plans\Workshop A</c> is found at <c>D:\Plans\xref\grid.dxf</c>, and where that is gone, at
    /// <c>D:\Plans\Workshop A\grid.dxf</c>.
    /// </para>
    /// <para>
    /// An external reference read keeps the time and size its file had, so that one changed on disk since stands as
    /// <see cref="CadReferenceStatus.NeedsReloading"/> until Reload reads it again. For external references (BLOCK group 71 = 1),
    /// raster images (IMAGEDEF group 280) and PDF underlays (PDFDEFINITION extended data <c>ACAD</c> / <c>NOLOAD</c>),
    /// unloading is written to the drawing and saved with it.
    /// </para>
    /// </remarks>
    public sealed class CadXrefManager : IDisposable
    {
        private readonly CadDocument _document;

        /// <summary>The document whose external references these are, which measures the words of their texts in its fonts.</summary>
        internal CadDocument Document => _document;

        // Read files by full path, and the names unloaded: looked up only, never listed.
        private readonly Dictionary<string, CadXrefContent> _loaded = new Dictionary<string, CadXrefContent>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly object _loadedLock = new object();
        private readonly HashSet<string> _unloadedXrefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // The files being drawn, the outermost first, so that a reference to a drawing being drawn is passed over.
        private readonly List<string> _drawing = new List<string>();

        // A watcher of each folder a file read is in: looked up only, never listed.
        private readonly Dictionary<string, FileSystemWatcher> _watchers = new Dictionary<string, FileSystemWatcher>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly object _watchLock = new object();
        private bool _watch;
        private bool _disposed;

        internal CadXrefManager(CadDocument document)
        {
            _document = document;
        }

        /// <summary>
        /// Raised when a file an external reference was read from, or an image shows, changes on disk, while
        /// <see cref="WatchFiles"/> is on; raised on a thread of the watcher, not the window's.
        /// </summary>
        public event EventHandler FilesChanged;

        /// <summary>Gets or sets whether the folders of the files read are watched, so that <see cref="FilesChanged"/> is raised; off until set, as in a test.</summary>
        public bool WatchFiles
        {
            get
            {
                lock (_watchLock)
                {
                    return _watch;
                }
            }
            set
            {
                List<FileSystemWatcher> toDispose = null;

                lock (_watchLock)
                {
                    if (_disposed)
                    {
                        return;
                    }

                    Volatile.Write(ref _watch, value);

                    if (!value)
                    {
                        toDispose = TakeWatchersLocked();
                    }
                }

                if (!value)
                {
                    DisposeWatchers(toDispose);
                    return;
                }

                List<string> paths;

                lock (_loadedLock)
                {
                    paths = _loaded
                        .Values.Select(c => c.FullPath)
                        .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                }

                DxfDBDictionary images = Images(_document.Database);

                if (images != null)
                {
                    foreach (DxfDBDictionaryEntry entry in images)
                    {
                        if (entry.Value is DxfRasterImageDef definition)
                        {
                            string found = Locate(definition.SourceFileName, _document.DrawingFolder);

                            if (found != null)
                            {
                                paths.Add(found);
                            }
                        }
                    }
                }

                foreach (string path in paths)
                {
                    Watch(path);
                }
            }
        }

        /// <summary>
        /// Gets the external references of the drawing, then its images, each in ordinal order of its name, letters of either
        /// case alike first, with where it stands: an external reference no INSERT places is Unreferenced, one whose file is not
        /// found Not Found, and so on. An external reference not yet read is read here. Each one the drawing places is followed
        /// by the references its drawing attaches, nested, as the palette's tree shows them (<see cref="CadExternalReference.Depth"/>,
        /// <see cref="CadExternalReference.ParentName"/>), each in the order of its name; a nested overlay is not, as AutoCAD
        /// shows none. A nested reference whose parent is unloaded, not found or unresolved is Orphaned. The record AutoCAD
        /// keeps in the drawing of a nested reference, which no INSERT of the drawing places, is listed under its parent alone,
        /// not as an Unreferenced reference of its own.
        /// </summary>
        /// <returns>The rows of the palette.</returns>
        public IReadOnlyList<CadExternalReference> GetReferences()
        {
            var references = new List<CadExternalReference>();
            DxfDatabase database = _document.Database;
            var blocks = new List<DxfBlockTableRecord>();

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                if (block.IsFromExternalReference && !block.IsLayout)
                {
                    blocks.Add(block);
                }
            }

            blocks.Sort((a, b) => ByName(a.Name, b.Name));
            var rows = new List<KeyValuePair<CadExternalReference, List<CadExternalReference>>>();
            var nestedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfBlockTableRecord block in blocks)
            {
                string found = Locate(block.PathName, _document.DrawingFolder);
                var row = new CadExternalReference(
                    block.Name,
                    false,
                    block.IsFromOverlayReference,
                    block.PathName,
                    found,
                    StatusOf(block, found)
                );
                var nested = new List<CadExternalReference>();

                if (row.Status != CadReferenceStatus.Unreferenced && found != null)
                {
                    var chain = new List<string>();
                    string hostFile = HostFilePath();

                    if (hostFile != null)
                    {
                        chain.Add(hostFile);
                    }

                    if (!chain.Contains(found, StringComparer.OrdinalIgnoreCase))
                    {
                        chain.Add(found);
                        AddNested(nested, block.Name, found, row.Status, 1, chain);
                    }
                }

                foreach (CadExternalReference child in nested)
                {
                    nestedNames.Add(child.Name);
                }

                rows.Add(new KeyValuePair<CadExternalReference, List<CadExternalReference>>(row, nested));
            }

            foreach (KeyValuePair<CadExternalReference, List<CadExternalReference>> row in rows)
            {
                if (row.Key.Status == CadReferenceStatus.Unreferenced && nestedNames.Contains(row.Key.Name))
                {
                    continue;
                }

                references.Add(row.Key);
                references.AddRange(row.Value);
            }

            var images = new List<KeyValuePair<string, DxfRasterImageDef>>();
            DxfDBDictionary dictionary = Images(database);

            if (dictionary != null)
            {
                foreach (DxfDBDictionaryEntry entry in dictionary)
                {
                    if (entry.Value is DxfRasterImageDef definition)
                    {
                        images.Add(new KeyValuePair<string, DxfRasterImageDef>(entry.Key, definition));
                    }
                }
            }

            images.Sort((a, b) => ByName(a.Key, b.Key));

            foreach (KeyValuePair<string, DxfRasterImageDef> image in images)
            {
                string found = Locate(image.Value.SourceFileName, _document.DrawingFolder);

                if (found != null && WatchFiles)
                {
                    Watch(found);
                }

                CadReferenceStatus status =
                    image.Value.GetEntityCount(out _) == 0 ? CadReferenceStatus.Unreferenced
                    : !image.Value.IsLoaded ? CadReferenceStatus.Unloaded
                    : found == null ? CadReferenceStatus.NotFound
                    : CadReferenceStatus.Loaded;
                references.Add(
                    new CadExternalReference(image.Key, true, false, image.Value.SourceFileName, found, status)
                );
            }

            // The PDF underlays, each page a definition of its own, after the images.
            DxfDBDictionary pdfs = Pdfs(database);

            if (pdfs != null)
            {
                var underlays = new List<KeyValuePair<string, DxfPdfDefinition>>();

                foreach (DxfDBDictionaryEntry entry in pdfs)
                {
                    if (entry.Value is DxfPdfDefinition definition)
                    {
                        underlays.Add(new KeyValuePair<string, DxfPdfDefinition>(entry.Key, definition));
                    }
                }

                underlays.Sort((a, b) => ByName(a.Key, b.Key));

                foreach (KeyValuePair<string, DxfPdfDefinition> pdf in underlays)
                {
                    string found = Locate(pdf.Value.SourceFileName, _document.DrawingFolder);
                    CadReferenceStatus status =
                        pdf.Value.GetEntityCount() == 0 ? CadReferenceStatus.Unreferenced
                        : !pdf.Value.IsLoaded ? CadReferenceStatus.Unloaded
                        : found == null ? CadReferenceStatus.NotFound
                        : CadPdfCache.Get(found, out _) == null ? CadReferenceStatus.Unresolved
                        : CadReferenceStatus.Loaded;
                    references.Add(
                        new CadExternalReference(
                            pdf.Key,
                            false,
                            false,
                            pdf.Value.SourceFileName,
                            found,
                            status,
                            isPdf: true
                        )
                    );
                }
            }

            return references;
        }

        /// <summary>Sets whether a PDF underlay definition is loaded (<c>ACAD</c> / <c>NOLOAD</c> extended data), so undo, redo and save keep the state.</summary>
        internal static void SetPdfLoaded(DxfPdfDefinition definition, bool loaded)
        {
            if (definition != null)
            {
                definition.IsLoaded = loaded;
            }
        }

        /// <summary>The dictionary of PDF underlays of a drawing; null where it has none.</summary>
        internal static DxfDBDictionary Pdfs(DxfDatabase database)
        {
            try
            {
                return DxfPdfDefinition.GetPdfDictionary(database);
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        /// <summary>
        /// Gets the blocks the external references that are loaded bring into the drawing, as AutoCAD lists them in its block
        /// table while they are: <c>grid|TAG</c> for the block TAG of the drawing <c>grid</c>, each a copy with its objects, in
        /// the order of their names. A reference unloaded, not found or not read brings none; AutoCAD writes none of them to a
        /// DXF or a DWG, and the drawing's own <see cref="DxfDatabase.BlockTable"/> holds none (<see cref="DxfSymbolTableRecord.IsDependent"/>
        /// is true of each). They are not to be inserted or changed: changing a copy changes nothing.
        /// </summary>
        /// <remarks>
        /// A drawing of the reference <c>grid</c> with the blocks TAG and PLAN gives <c>grid|PLAN</c> and <c>grid|TAG</c>, each
        /// flagged 48; the objects are the drawing's own, naming their layers and blocks as that drawing does (a line of TAG on
        /// WALL is on WALL, not on <c>grid|WALL</c>).
        /// </remarks>
        /// <returns>The blocks.</returns>
        public IReadOnlyList<DxfBlockTableRecord> GetDependentBlocks() => CadRemoteServer.DependentBlocks(_document);

        /// <summary>Finds the file a saved path names, as AutoCAD looks for it from the document's drawing (see the remarks of the class).</summary>
        /// <param name="savedPath">The path as the drawing writes it.</param>
        /// <returns>The full path of the file found; null where none was.</returns>
        public string Locate(string savedPath) => Locate(savedPath, _document.DrawingFolder);

        /// <summary>Gets whether an external reference of a name is unloaded.</summary>
        /// <param name="name">The name of its block.</param>
        /// <returns>True where -XREF Unload or the palette unloaded it, or its BLOCK carries DXF group 71 = 1.</returns>
        public bool IsUnloaded(string name) =>
            name != null && (_unloadedXrefs.Contains(name) || CadXrefLayers.IsBlockUnloaded(_document.Database, name));

        /// <summary>
        /// Gets the path to write for a file, as AutoCAD's Path type writes it: Full the full path; None the file's name; Relative
        /// the way from the drawing's folder, <c>.\grid.dxf</c> beside it and <c>..\xref\grid.dxf</c> up one, the full path
        /// where the drawing has no folder yet (it is not saved) or the file is on another drive, server or share
        /// (<c>\\serverB\share\x.dwg</c> from a drawing on <c>\\serverA\share</c> stays as it is).
        /// </summary>
        /// <param name="fullPath">The full path of the file.</param>
        /// <param name="type">How the path is to be written.</param>
        /// <param name="drawingFolder">The folder of the drawing; null for a drawing not saved.</param>
        /// <returns>The path.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        public static string PathFor(string fullPath, CadPathType type, string drawingFolder)
        {
            if (fullPath == null)
            {
                throw new ArgumentNullException(nameof(fullPath));
            }

            try
            {
                if (type == CadPathType.None)
                {
                    return Path.GetFileName(fullPath);
                }

                if (type == CadPathType.Full || string.IsNullOrEmpty(drawingFolder))
                {
                    return fullPath;
                }

                string fromFull = Path.GetFullPath(drawingFolder);
                string toFull = Path.GetFullPath(fullPath);
                string[] from = fromFull.TrimEnd('\\', '/').Split('\\', '/');
                string[] to = toFull.Split('\\', '/');

                // The root is the drive (D:\) or the server and share (\\server\share): a path is only relative within one.
                if (!CadPaths.SameRoot(fromFull, toFull))
                {
                    return fullPath;
                }

                int same = 0;

                while (
                    same < from.Length
                    && same < to.Length - 1
                    && string.Equals(from[same], to[same], StringComparison.OrdinalIgnoreCase)
                )
                {
                    same++;
                }

                var parts = new List<string>();

                for (int i = same; i < from.Length; i++)
                {
                    parts.Add("..");
                }

                if (parts.Count == 0)
                {
                    parts.Add(".");
                }

                for (int i = same; i < to.Length; i++)
                {
                    parts.Add(to[i]);
                }

                return string.Join("\\", parts);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                return fullPath;
            }
        }

        /// <summary>Whether a path is fully qualified on Windows: drive with root (<c>C:\...</c>) or UNC (<c>\\server\share</c>), not drive-root-relative (<c>\a</c>) or drive-relative (<c>C:a</c>).</summary>
        internal static bool IsFullPath(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Length < 2)
            {
                return false;
            }

            if ((path[0] == '\\' && path[1] == '\\') || (path[0] == '/' && path[1] == '/'))
            {
                return true;
            }

            return path.Length >= 3
                && ((path[0] >= 'A' && path[0] <= 'Z') || (path[0] >= 'a' && path[0] <= 'z'))
                && path[1] == ':'
                && (path[2] == '\\' || path[2] == '/');
        }

        /// <summary>Gets how a saved path is written: Full where it is fully qualified, None for a file's name alone, Relative otherwise.</summary>
        /// <param name="savedPath">The path.</param>
        /// <returns>The path type.</returns>
        public static CadPathType PathTypeOf(string savedPath)
        {
            if (string.IsNullOrEmpty(savedPath))
            {
                return CadPathType.None;
            }

            if (IsFullPath(savedPath))
            {
                return CadPathType.Full;
            }

            return savedPath.IndexOf('\\') >= 0 || savedPath.IndexOf('/') >= 0 || savedPath.IndexOf(':') >= 0
                ? CadPathType.Relative
                : CadPathType.None;
        }

        /// <summary>Whether the references have been let go, their folders watched no more.</summary>
        internal bool IsDisposed => Volatile.Read(ref _disposed);

        /// <summary>Stops watching every folder.</summary>
        public void Dispose()
        {
            List<FileSystemWatcher> toDispose;

            lock (_watchLock)
            {
                Volatile.Write(ref _disposed, true);
                Volatile.Write(ref _watch, false);
                toDispose = TakeWatchersLocked();
            }

            DisposeWatchers(toDispose);
        }

        /// <summary>Unloads an external reference of a name, or loads it again; the display is to be made again after.</summary>
        internal void SetUnloaded(string name, bool unloaded)
        {
            if (unloaded)
            {
                _unloadedXrefs.Add(name);
            }
            else
            {
                _unloadedXrefs.Remove(name);
            }
        }

        /// <summary>Forgets a file read, so that it is read again when next drawn: Reload.</summary>
        internal void Forget(string fullPath)
        {
            if (fullPath != null)
            {
                lock (_loadedLock)
                {
                    _loaded.Remove(fullPath);
                }
            }
        }

        /// <summary>
        /// The files of the external references the drawing attaches and of those read besides, nested ones too, each once
        /// and in no order: what a sheet list weighs a drawing with. Nothing is read.
        /// </summary>
        internal IReadOnlyCollection<string> ReferenceFiles()
        {
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfBlockTableRecord block in _document.Database.BlockTable)
            {
                if (block.IsFromExternalReference && !block.IsLayout && !IsUnloaded(block.Name))
                {
                    string found = Locate(block.PathName, DrawingFolder);

                    if (found != null)
                    {
                        files.Add(found);
                    }
                }
            }

            lock (_loadedLock)
            {
                files.UnionWith(_loaded.Values.Where(c => c.Database != null).Select(c => c.FullPath));
            }

            return files;
        }

        /// <summary>Gets a file already read without reading it from disk; false where it has not been read yet.</summary>
        internal bool TryGetLoaded(string fullPath, out CadXrefContent content)
        {
            content = null;

            if (fullPath == null)
            {
                return false;
            }

            lock (_loadedLock)
            {
                return _loaded.TryGetValue(fullPath, out content);
            }
        }

        private bool _readingForStyles;

        /// <summary>
        /// Runs what makes the records of the references' styles (<see cref="CadDocument.EnsureReferenceStyles"/>): a file it
        /// is the first to read counts as not loaded to Reload, which then says it loaded it, as nothing has shown it yet.
        /// </summary>
        internal void ReadForStyles(Action bring)
        {
            _readingForStyles = true;

            try
            {
                bring();
            }
            finally
            {
                _readingForStyles = false;
            }
        }

        /// <summary>Snapshot of the full paths currently cached as loaded (with a valid database).</summary>
        internal HashSet<string> LoadedPaths()
        {
            lock (_loadedLock)
            {
                return new HashSet<string>(
                    _loaded.Where(kv => kv.Value.Database != null && !kv.Value.ForStylesAlone).Select(kv => kv.Key),
                    StringComparer.OrdinalIgnoreCase
                );
            }
        }

        /// <summary>Sets whether an image definition is loaded (group 280 of its IMAGEDEF), so undo, redo and save keep the state.</summary>
        internal static void SetImageLoaded(DxfRasterImageDef definition, bool loaded)
        {
            if (definition != null)
            {
                definition.IsLoaded = loaded;
            }
        }

        /// <summary>The dictionary of images of a drawing; null where it has none.</summary>
        internal static DxfDBDictionary Images(DxfDatabase database)
        {
            try
            {
                return DxfRasterImageDef.GetImageDictionary(database);
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        internal static bool HasNormalBlock(DxfDatabase database, string name) =>
            database.BlockTable.Has(name)
            && !database.BlockTable[name].IsFromExternalReference
            && !database.BlockTable[name].IsLayout;

        /// <summary>
        /// Returns the name of the first nested external reference (non-overlay, placed by an INSERT, at any depth)
        /// in <paramref name="database"/> whose name conflicts with a normal block in this document; null when none conflicts.
        /// </summary>
        internal string FindNestedBlockConflict(DxfDatabase database, string folder)
        {
            foreach ((DxfBlockTableRecord block, string _) in NestedReferences(database, folder, false, null))
            {
                if (HasNormalBlock(_document.Database, block.Name))
                {
                    return block.Name;
                }
            }

            return null;
        }

        /// <summary>
        /// The drawings the external references nested in a drawing name, at any depth, each with the name its block has in the
        /// drawing that places it and the path that block holds there, in the order <see cref="NestedReferences"/> gives them: those of which the host holds no
        /// normal block of the name and has not unloaded it (AutoCAD 2021's console left the records of an unloaded nb as they were when
        /// na, placing it, was attached), whose file is found and read, and whose name comes first (a name is taken once, the
        /// reference passed in by <paramref name="own"/> never). These are the references whose layers a host takes in with the
        /// reference that places them.
        /// </summary>
        /// <param name="database">The drawing the references are nested in.</param>
        /// <param name="folder">The folder of its file.</param>
        /// <param name="own">The name of the reference that names the drawing, never listed.</param>
        /// <param name="overlays">Where given, takes the levels of the drawings that overlay a reference, 1 for the drawing itself, 2 for one it places, and so on.</param>
        internal List<(string Name, DxfDatabase Database, string SavedPath)> NestedDrawings(
            DxfDatabase database,
            string folder,
            string own,
            SortedSet<int> overlays = null
        )
        {
            var found = new List<(string Name, DxfDatabase Database, string SavedPath)>();
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { own };

            foreach (
                (DxfBlockTableRecord block, string file) in NestedReferences(database, folder, true, null, 1, overlays)
            )
            {
                DxfDatabase nested = file == null ? null : Read(file).Database;

                if (
                    nested != null
                    && !HasNormalBlock(_document.Database, block.Name)
                    && !IsUnloaded(block.Name)
                    && taken.Add(block.Name)
                )
                {
                    found.Add((block.Name, nested, block.PathName));
                }
            }

            return found;
        }

        /// <summary>
        /// The names of the references nested in the drawing a reference of the name <paramref name="name"/> names (its file
        /// <paramref name="file"/>), which no other reference the drawing holds loaded, and no reference placed by one, names
        /// too: the ones whose layers go with the reference when it is unloaded or detached. Those named by
        /// <paramref name="except"/> are taken as no longer there.
        /// </summary>
        internal List<string> NestedOnlyIn(string file, string name, ICollection<string> except)
        {
            DxfDatabase database = file == null ? null : Read(file).Database;

            if (database == null)
            {
                return new List<string>();
            }

            HashSet<string> inUse = NamesInUse(except);
            return NestedDrawings(database, Path.GetDirectoryName(file), name)
                .Select(n => n.Name)
                .Where(n => !inUse.Contains(n))
                .ToList();
        }

        private HashSet<string> NamesInUse(ICollection<string> except)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // The record of a nested reference that the drawing keeps, as AutoCAD 2021 writes it with the reference that places it
            // (no INSERT of the drawing places it), is no hold on it where the references taken as gone are those that place it.
            var recordsOfGone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfBlockTableRecord gone in _document.Database.BlockTable)
            {
                if (
                    gone.IsFromExternalReference
                    && !gone.IsLayout
                    && !gone.IsErased
                    && except.Contains(gone.Name, StringComparer.OrdinalIgnoreCase)
                )
                {
                    string file = Locate(gone.PathName);
                    DxfDatabase database = file == null ? null : Read(file).Database;

                    if (database != null)
                    {
                        foreach (
                            (string name, DxfDatabase _, string _) in NestedDrawings(
                                database,
                                Path.GetDirectoryName(file),
                                gone.Name
                            )
                        )
                        {
                            recordsOfGone.Add(name);
                        }
                    }
                }
            }

            foreach (DxfBlockTableRecord block in _document.Database.BlockTable)
            {
                if (
                    !block.IsFromExternalReference
                    || block.IsLayout
                    || block.IsErased
                    || except.Contains(block.Name, StringComparer.OrdinalIgnoreCase)
                    || (recordsOfGone.Contains(block.Name) && block.GetBlockReferences(true).Count == 0)
                )
                {
                    continue;
                }

                // A reference the drawing holds is in use though it is unloaded, its records kept; those it places are only while it
                // is loaded.
                names.Add(block.Name);

                if (IsUnloaded(block.Name))
                {
                    continue;
                }

                string file = Locate(block.PathName);
                DxfDatabase database = file == null ? null : Read(file).Database;

                if (database != null)
                {
                    foreach (
                        (string name, DxfDatabase _, string _) in NestedDrawings(
                            database,
                            Path.GetDirectoryName(file),
                            block.Name
                        )
                    )
                    {
                        names.Add(name);
                    }
                }
            }

            return names;
        }

        /// <summary>
        /// Walks the references nested in a drawing, those it places loaded, and forgets the files that changed on disk since they
        /// were read, so that they are read anew: AutoCAD 2021's console, reloading na.dwg, said <c>Reload Xref "nb"</c> and
        /// <c>"nb" loaded</c> for the nested nb.dwg changed or not. A reference the drawing holds unloaded is left as it is, with
        /// what it places.
        /// </summary>
        /// <returns>The references found, each by its name, the path its block holds, the file and whether the file changed and
        /// was forgotten.</returns>
        internal List<(string Name, string SavedPath, string File, bool Changed)> ForgetChangedNested(
            DxfDatabase database,
            string folder
        )
        {
            var walked = new List<(string Name, string SavedPath, string File, bool Changed)>();

            foreach ((DxfBlockTableRecord block, string file) in NestedReferences(database, folder, false, null))
            {
                if (file == null || IsUnloaded(block.Name))
                {
                    continue;
                }

                // Forgotten as it comes, before the walk reads it to go into it.
                bool changed = TryGetLoaded(file, out CadXrefContent content) && content.HasChanged;

                if (changed)
                {
                    Forget(file);
                }

                walked.Add((block.Name, block.PathName, file, changed));
            }

            return walked;
        }

        /// <summary>
        /// The external references nested in a drawing, depth first in the order of their names: those it attaches (not overlays)
        /// and an INSERT places, each with the file its path names from the folder of the drawing that holds it, null where it
        /// is not found; a file already gone into (the host's own too) is not gone into again, so that a reference two
        /// references place is walked once. With <paramref name="skipUnloaded"/> one the drawing that holds it has unloaded
        /// (AutoCAD 2021's console, na.dwg saved with nb unloaded and attached to a host, brought no layer of nb) is left out
        /// with what it places. Given <paramref name="overlays"/>, takes the level (<paramref name="level"/> for the drawing
        /// passed in, one more for each drawing a reference leads to) of every drawing that holds an overlay, placed or not.
        /// </summary>
        private IEnumerable<(DxfBlockTableRecord Block, string Found)> NestedReferences(
            DxfDatabase database,
            string folder,
            bool skipUnloaded,
            HashSet<string> visited,
            int level = 1,
            SortedSet<int> overlays = null
        )
        {
            if (database == null)
            {
                yield break;
            }

            if (visited == null)
            {
                visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string host = HostFilePath();

                if (host != null)
                {
                    visited.Add(host);
                }
            }

            var blocks = new List<DxfBlockTableRecord>();

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                if (
                    overlays != null
                    && block.IsFromExternalReference
                    && !block.IsLayout
                    && block.IsFromOverlayReference
                )
                {
                    overlays.Add(level);
                }

                if (
                    block.IsFromExternalReference
                    && !block.IsLayout
                    && !block.IsFromOverlayReference
                    && block.GetBlockReferences(true).Count > 0
                    && !(skipUnloaded && CadXrefLayers.IsBlockUnloaded(database, block.Name))
                )
                {
                    blocks.Add(block);
                }
            }

            blocks.Sort((a, b) => ByName(a.Name, b.Name));

            foreach (DxfBlockTableRecord block in blocks)
            {
                string found = Locate(block.PathName, folder);
                yield return (block, found);

                if (found != null && visited.Add(found))
                {
                    DxfDatabase nestedDb = Read(found).Database;

                    foreach (
                        (DxfBlockTableRecord, string) inner in NestedReferences(
                            nestedDb,
                            Path.GetDirectoryName(found),
                            skipUnloaded,
                            visited,
                            level + 1,
                            overlays
                        )
                    )
                    {
                        yield return inner;
                    }
                }
            }
        }

        /// <summary>
        /// The drawing an INSERT of an external reference shows: its file found from the folder of the drawing that names it and
        /// read once; null where it is unloaded, not found or cannot be read, <paramref name="missing"/> then the path to show
        /// for one not found or not read, null for one unloaded.
        /// </summary>
        internal CadXrefContent ContentOf(DxfBlockTableRecord block, string referrerFolder, out string missing)
        {
            missing = null;

            if (IsUnloaded(block.Name) || HasNormalBlock(_document.Database, block.Name))
            {
                return null;
            }

            string found = Locate(block.PathName, referrerFolder);

            if (found == null)
            {
                missing = block.PathName;
                return null;
            }

            CadXrefContent content = Read(found);

            if (content.Database == null)
            {
                missing = block.PathName;
                return null;
            }

            return content;
        }

        /// <summary>Marks a file as being drawn; false where it is being drawn already, or is the host drawing itself, as a reference to a drawing that references it back.</summary>
        internal bool Enter(CadXrefContent content)
        {
            string host = HostFilePath();

            if (
                (host != null && string.Equals(content.FullPath, host, StringComparison.OrdinalIgnoreCase))
                || _drawing.Contains(content.FullPath, StringComparer.OrdinalIgnoreCase)
            )
            {
                return false;
            }

            _drawing.Add(content.FullPath);
            return true;
        }

        /// <summary>Marks the file drawn last as drawn.</summary>
        internal void Leave() => _drawing.RemoveAt(_drawing.Count - 1);

        /// <summary>The folder of the document's drawing, which a file named from another folder is also looked for in.</summary>
        internal string DrawingFolder => _document.DrawingFolder;

        /// <summary>The full path of the document's own file when it has one; null otherwise.</summary>
        internal string HostFilePath()
        {
            if (!_document.HasFile || string.IsNullOrEmpty(_document.FileName))
            {
                return null;
            }

            try
            {
                return Path.GetFullPath(_document.FileName);
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                return null;
            }
        }

        /// <summary>The content of a file, read once, or again once it changed after failing or was forgotten.</summary>
        internal CadXrefContent Read(string fullPath)
        {
            CadXrefContent stale = null;

            lock (_loadedLock)
            {
                if (_loaded.TryGetValue(fullPath, out CadXrefContent existing))
                {
                    if (existing.Database != null || !existing.HasChanged)
                    {
                        // Asked for by what shows or lists it now, so read for that too.
                        existing.ForStylesAlone &= _readingForStyles;
                        return existing;
                    }

                    stale = existing;
                }
            }

            var fresh = new CadXrefContent(fullPath) { ForStylesAlone = _readingForStyles };
            CadXrefContent kept;

            lock (_loadedLock)
            {
                if (!_loaded.TryGetValue(fullPath, out kept) || ReferenceEquals(kept, stale))
                {
                    _loaded[fullPath] = fresh;
                    kept = fresh;
                }
            }

            Watch(fullPath);
            return kept;
        }

        /// <summary>
        /// The references the drawing of a file attaches, each followed by its own, depth first: Orphaned under a parent not
        /// shown, else as its file is found and read. A file already on the way down is not followed again.
        /// </summary>
        private void AddNested(
            List<CadExternalReference> rows,
            string parent,
            string parentFile,
            CadReferenceStatus parentStatus,
            int depth,
            List<string> chain
        )
        {
            DxfDatabase database = Read(parentFile).Database;

            if (database == null)
            {
                return;
            }

            bool shown = parentStatus == CadReferenceStatus.Loaded || parentStatus == CadReferenceStatus.NeedsReloading;
            string folder = Path.GetDirectoryName(parentFile);
            var blocks = new List<DxfBlockTableRecord>();

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                if (
                    block.IsFromExternalReference
                    && !block.IsLayout
                    && !block.IsFromOverlayReference
                    && block.GetBlockReferences(true).Count > 0
                )
                {
                    blocks.Add(block);
                }
            }

            blocks.Sort((a, b) => ByName(a.Name, b.Name));

            foreach (DxfBlockTableRecord block in blocks)
            {
                if (HasNormalBlock(_document.Database, block.Name))
                {
                    continue;
                }

                string found = Locate(block.PathName, folder);
                CadXrefContent content = found == null ? null : Read(found);
                CadReferenceStatus status =
                    !shown ? CadReferenceStatus.Orphaned
                    : IsUnloaded(block.Name) ? CadReferenceStatus.Unloaded
                    : found == null ? CadReferenceStatus.NotFound
                    : content.Database == null ? CadReferenceStatus.Unresolved
                    : content.HasChanged ? CadReferenceStatus.NeedsReloading
                    : CadReferenceStatus.Loaded;
                rows.Add(
                    new CadExternalReference(block.Name, false, false, block.PathName, found, status, parent, depth)
                );

                if (
                    found != null
                    && content.Database != null
                    && !chain.Contains(found, StringComparer.OrdinalIgnoreCase)
                )
                {
                    chain.Add(found);
                    AddNested(rows, block.Name, found, status, depth + 1, chain);
                    chain.RemoveAt(chain.Count - 1);
                }
            }
        }

        private CadReferenceStatus StatusOf(DxfBlockTableRecord block, string found)
        {
            if (block.GetBlockReferences(true).Count == 0)
            {
                return CadReferenceStatus.Unreferenced;
            }

            if (IsUnloaded(block.Name))
            {
                return CadReferenceStatus.Unloaded;
            }

            if (found == null)
            {
                return CadReferenceStatus.NotFound;
            }

            CadXrefContent content = Read(found);

            if (content.Database == null)
            {
                return CadReferenceStatus.Unresolved;
            }

            return content.HasChanged ? CadReferenceStatus.NeedsReloading : CadReferenceStatus.Loaded;
        }

        /// <summary>Finds a file as the remarks of the class say: the path saved, then its name in the folder of the drawing that names it, the document's folder and the support folders.</summary>
        internal string Locate(string savedPath, string referrerFolder)
        {
            if (string.IsNullOrWhiteSpace(savedPath))
            {
                return null;
            }

            string name;

            try
            {
                name = Path.GetFileName(savedPath);
            }
            catch (ArgumentException)
            {
                return null;
            }

            string anchor = referrerFolder ?? _document.DrawingFolder;

            if (IsFullPath(savedPath))
            {
                string direct = TryExisting(savedPath);

                if (direct != null)
                {
                    return direct;
                }
            }
            else if (savedPath[0] == '\\' || savedPath[0] == '/')
            {
                // Drive-root-relative path (\xref\grid.dxf): resolve against the drawing's drive root, not process CWD.
                if (anchor != null)
                {
                    string root = TryRoot(anchor);

                    if (root != null)
                    {
                        string rooted = TryCombineExisting(root, savedPath.TrimStart('\\', '/'));

                        if (rooted != null)
                        {
                            return rooted;
                        }
                    }
                }
            }
            else if (savedPath.Length >= 2 && savedPath[1] == ':')
            {
                // Drive-relative path (C:grid.dxf): resolve against anchor if on the same drive.
                string rest = savedPath.Substring(2);

                if (
                    anchor != null
                    && anchor.Length >= 2
                    && char.ToUpperInvariant(anchor[0]) == char.ToUpperInvariant(savedPath[0])
                    && anchor[1] == ':'
                )
                {
                    string sameDrive = TryCombineExisting(anchor, rest);

                    if (sameDrive != null)
                    {
                        return sameDrive;
                    }
                }
            }
            else if (referrerFolder != null)
            {
                string relative = TryCombineExisting(referrerFolder, savedPath);

                if (relative != null)
                {
                    return relative;
                }
            }

            if (referrerFolder != null)
            {
                string inReferrer = TryCombineExisting(referrerFolder, name);

                if (inReferrer != null)
                {
                    return inReferrer;
                }
            }

            string own = _document.DrawingFolder;

            if (own != null)
            {
                string inOwn = TryCombineExisting(own, name);

                if (inOwn != null)
                {
                    return inOwn;
                }
            }

            foreach (string folder in _document.SupportFolders)
            {
                if (string.IsNullOrWhiteSpace(folder))
                {
                    continue;
                }

                string inSupport = TryCombineExisting(folder, name);

                if (inSupport != null)
                {
                    return inSupport;
                }
            }

            return null;
        }

        private static string TryRoot(string path)
        {
            try
            {
                return Path.GetPathRoot(Path.GetFullPath(path));
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                return null;
            }
        }

        private static string TryCombineExisting(string folder, string file)
        {
            try
            {
                return TryExisting(Path.Combine(folder, file));
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        private static string TryExisting(string candidate)
        {
            try
            {
                return CadShareProbe.Shared.Answers(candidate, CadShareProbe.CommandWait) && File.Exists(candidate)
                    ? Path.GetFullPath(candidate)
                    : null;
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                    || exception is IOException
                    || exception is UnauthorizedAccessException
                )
            {
                return null;
            }
        }

        internal static int ByName(string a, string b)
        {
            int byName = string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            return byName != 0 ? byName : string.CompareOrdinal(a, b);
        }

        internal void Watch(string fullPath)
        {
            string folder = CadSettingsFile.DirectoryOf(fullPath);

            if (string.IsNullOrEmpty(folder))
            {
                return;
            }

            lock (_watchLock)
            {
                if (!_watch || _disposed || _watchers.ContainsKey(folder))
                {
                    return;
                }

                FileSystemWatcher watcher = null;

                try
                {
                    watcher = new FileSystemWatcher(CadSettingsFile.LongDirectoryIfNeeded(folder))
                    {
                        NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                    };
                    watcher.Changed += OnFileChanged;
                    watcher.Created += OnFileChanged;
                    watcher.Renamed += OnFileChanged;
                    watcher.Error += OnWatcherError;
                    watcher.EnableRaisingEvents = true;
                    _watchers[folder] = watcher;
                    watcher = null;
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is IOException
                        || exception is UnauthorizedAccessException
                        || exception is PlatformNotSupportedException
                    )
                {
                    watcher?.Dispose();
                    GeometryHelperLog.Warn("CadXrefManager: the folder " + folder + " cannot be watched.", exception);
                }
            }
        }

        private void OnWatcherError(object sender, ErrorEventArgs e)
        {
            var broken = sender as FileSystemWatcher;
            GeometryHelperLog.Warn(
                "CadXrefManager: file watcher failed; dropping it so it can be re-created.",
                e?.GetException()
            );

            if (broken != null)
            {
                lock (_watchLock)
                {
                    string key = null;

                    foreach (KeyValuePair<string, FileSystemWatcher> pair in _watchers)
                    {
                        if (ReferenceEquals(pair.Value, broken))
                        {
                            key = pair.Key;
                            break;
                        }
                    }

                    if (key != null)
                    {
                        _watchers.Remove(key);
                    }
                }

                try
                {
                    broken.EnableRaisingEvents = false;
                    broken.Dispose();
                }
                catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException) { }
            }

            if (Volatile.Read(ref _watch) && !Volatile.Read(ref _disposed))
            {
                FilesChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private void OnFileChanged(object sender, FileSystemEventArgs e)
        {
            if (!Volatile.Read(ref _watch) || Volatile.Read(ref _disposed))
            {
                return;
            }

            if (CadDrawingFile.IsDrawingName(e.FullPath) || CadImageFile.IsPicture(e.FullPath))
            {
                FilesChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private List<FileSystemWatcher> TakeWatchersLocked()
        {
            var list = new List<FileSystemWatcher>(_watchers.Values);
            _watchers.Clear();
            return list;
        }

        private static void DisposeWatchers(List<FileSystemWatcher> watchers)
        {
            if (watchers == null)
            {
                return;
            }

            foreach (FileSystemWatcher watcher in watchers)
            {
                watcher.EnableRaisingEvents = false;
                watcher.Dispose();
            }
        }
    }

    /// <summary>A file an external reference was read from: its drawing, or null with why where it could not be read, and its time and size then.</summary>
    internal sealed class CadXrefContent
    {
        private readonly bool _failedTransiently;
        private readonly object _boxesLock = new object();
        private List<(DxfEntity Entity, GeoAabb3? Box)> _boxed;

        internal CadXrefContent(string fullPath)
        {
            FullPath = fullPath;

            try
            {
                var info = new FileInfo(CadSettingsFile.LongIfNeeded(fullPath));
                WriteTime = info.LastWriteTimeUtc;
                Length = info.Length;
                Database = CadDrawingFile.Open(fullPath);
                GeometryHelperLog.Info("CadXrefManager: read the external reference " + fullPath + ".");
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                // A file that cannot be read stands unresolved, as AutoCAD's "Unable to load".
                // Transient I/O / sharing errors must be retried on the next Read even if mtime/size did not change.
                _failedTransiently = exception is IOException || exception is UnauthorizedAccessException;
                Error = exception.Message;
                Database = null;
                GeometryHelperLog.Warn(
                    "CadXrefManager: the external reference " + fullPath + " cannot be read.",
                    exception
                );
            }
        }

        internal string FullPath { get; }

        internal DxfDatabase Database { get; }

        // Read for the records of its styles and shown or listed by nothing since (CadXrefManager.ReadForStyles).
        internal bool ForStylesAlone { get; set; }

        /// <summary>
        /// The objects of the model space a pick can reach (not erased, with a handle, no attribute definition), each with its box
        /// in the drawing's own coordinates, worked out once: null for an object whose box cannot be taken (a reference to an
        /// external reference of its own, whose block holds no shape here). The drawing is read once and not changed.
        /// </summary>
        internal IReadOnlyList<(DxfEntity Entity, GeoAabb3? Box)> BoxedObjects()
        {
            lock (_boxesLock)
            {
                if (_boxed == null)
                {
                    var boxed = new List<(DxfEntity Entity, GeoAabb3? Box)>();

                    foreach (DxfEntity entity in Database.ModelSpace)
                    {
                        if (entity.IsErased || entity.Handle == null || entity is DxfAttributeDefinition)
                        {
                            continue;
                        }

                        GeoAabb3? box;

                        try
                        {
                            box = CadSolids.ExtentsOf(entity);
                        }
                        catch (Exception exception)
                            when (exception is ArgumentException
                                || exception is InvalidOperationException
                                || exception is NotSupportedException
                            )
                        {
                            box = null;
                        }

                        boxed.Add((entity, box));
                    }

                    _boxed = boxed;
                }

                return _boxed;
            }
        }

        /// <summary>
        /// The box of the whole model space in the drawing's own coordinates; empty for none; null where the box of some object
        /// cannot be taken, so that the space has no box that is known to hold it.
        /// </summary>
        internal GeoAabb3? ModelBox()
        {
            GeoAabb3 whole = GeoAabb3.Empty;

            foreach ((DxfEntity _, GeoAabb3? box) in BoxedObjects())
            {
                if (box == null)
                {
                    return null;
                }

                whole = whole.Union(box.Value);
            }

            return whole;
        }

        internal string Error { get; }

        internal DateTime WriteTime { get; }

        internal long Length { get; }

        /// <summary>Whether the file's time or size differs from those it had when read, or the previous read failed transiently.</summary>
        internal bool HasChanged
        {
            get
            {
                if (_failedTransiently)
                {
                    return true;
                }

                try
                {
                    var info = new FileInfo(CadSettingsFile.LongIfNeeded(FullPath));
                    return !info.Exists || info.LastWriteTimeUtc != WriteTime || info.Length != Length;
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    return true;
                }
            }
        }
    }
}
