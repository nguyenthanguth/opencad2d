using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace OpenCAD2D
{
    /// <summary>The words an event of the log is called by, as the Remote answer, the MCP tool and the Python call give them.</summary>
    internal static class CadEventKinds
    {
        public const string CommandWillStart = "commandWillStart";
        public const string CommandEnded = "commandEnded";
        public const string CommandCancelled = "commandCancelled";
        public const string CommandFailed = "commandFailed";
        public const string UnknownCommand = "unknownCommand";
        public const string LispWillStart = "lispWillStart";
        public const string LispEnded = "lispEnded";
        public const string LispCancelled = "lispCancelled";
        public const string SystemVariableChanged = "systemVariableChanged";
        public const string ObjectAppended = "objectAppended";
        public const string ObjectModified = "objectModified";
        public const string ObjectErased = "objectErased";
        public const string BeginSave = "beginSave";
        public const string SaveComplete = "saveComplete";
        public const string AbortSave = "abortSave";
        public const string BeginDeepClone = "beginDeepClone";
        public const string DeepCloneEnded = "deepCloneEnded";
        public const string DeepCloneAborted = "deepCloneAborted";
        public const string BeginInsert = "beginInsert";
        public const string InsertEnded = "insertEnded";
        public const string InsertAborted = "insertAborted";
        public const string BeginWblock = "beginWblock";
        public const string WblockEnded = "wblockEnded";
        public const string WblockAborted = "wblockAborted";
        public const string XrefSubCommandStart = "xrefSubCommandStart";
        public const string XrefSubCommandEnd = "xrefSubCommandEnd";
        public const string XrefSubCommandAborted = "xrefSubCommandAborted";
        public const string DocumentCreated = "documentCreated";
        public const string DocumentToBeActivated = "documentToBeActivated";
        public const string DocumentActivated = "documentActivated";
        public const string DocumentToBeDeactivated = "documentToBeDeactivated";
        public const string DocumentToBeDestroyed = "documentToBeDestroyed";
        public const string DocumentDestroyed = "documentDestroyed";
        public const string BeginQuit = "beginQuit";

        /// <summary>Every kind, in the order the guide lists them: the commands, AutoLISP, the variables, the objects, the saves, the copies, the drawings.</summary>
        public static readonly string[] All =
        {
            CommandWillStart,
            CommandEnded,
            CommandCancelled,
            CommandFailed,
            UnknownCommand,
            LispWillStart,
            LispEnded,
            LispCancelled,
            SystemVariableChanged,
            ObjectAppended,
            ObjectModified,
            ObjectErased,
            BeginSave,
            SaveComplete,
            AbortSave,
            BeginDeepClone,
            DeepCloneEnded,
            DeepCloneAborted,
            BeginInsert,
            InsertEnded,
            InsertAborted,
            BeginWblock,
            WblockEnded,
            WblockAborted,
            XrefSubCommandStart,
            XrefSubCommandEnd,
            XrefSubCommandAborted,
            DocumentCreated,
            DocumentToBeActivated,
            DocumentActivated,
            DocumentToBeDeactivated,
            DocumentToBeDestroyed,
            DocumentDestroyed,
            BeginQuit,
        };
    }

    /// <summary>
    /// What the host can add to a <see cref="CadRemoteServer"/> to let it log the coming and going of the drawings: the object the
    /// window raises <see cref="CadDocuments.DocumentCreated"/> and the others on. A host that does not implement it (a test's) has
    /// its drawings looked at whenever a request is answered, so a drawing is logged from the first request after it is listed.
    /// </summary>
    internal interface ICadRemoteDocumentEvents
    {
        /// <summary>Gets the object the window raises the events of the drawings on; null where there is none.</summary>
        CadDocuments DocumentEvents { get; }
    }

    /// <summary>
    /// Puts the events of an app into a <see cref="CadEventLog"/>: the command, AutoLISP and system variable events of every drawing's
    /// command line, the object and save events of every drawing, and the events of the drawings coming and going. It listens to
    /// nothing until <see cref="Start"/>, so that an app nobody asks about pays for nothing: the object events in particular make
    /// a drawing keep a copy of its tables to work out what a step touched. There is one for each host, shared by the app's server and
    /// the server of its tools.
    /// </summary>
    internal sealed class CadEventRecorder
    {
        private static readonly ConditionalWeakTable<object, CadEventRecorder> Recorders =
            new ConditionalWeakTable<object, CadEventRecorder>();

        private readonly ICadRemoteHost _host;
        private readonly ConditionalWeakTable<CadDocument, object> _listening =
            new ConditionalWeakTable<CadDocument, object>();
        private readonly object _marker = new object();
        private volatile bool _started;

        private CadEventRecorder(ICadRemoteHost host, CadEventLog log)
        {
            _host = host;
            Log = log;
        }

        /// <summary>Gets the log the events go into.</summary>
        public CadEventLog Log { get; }

        /// <summary>Gets whether <see cref="Start"/> has been called.</summary>
        public bool IsStarted => _started;

        /// <summary>
        /// Gets the recorder of an app, made on the first call, so that the app's server and the server of its tools log into one ring: the app
        /// is known by the object its window raises the events of the drawings on where the host has one (the window makes a host for each
        /// of the two servers, over one set of drawings), by the host itself otherwise.
        /// </summary>
        /// <param name="host">The app's host.</param>
        /// <returns>The recorder, not started.</returns>
        public static CadEventRecorder For(ICadRemoteHost host) =>
            Recorders.GetValue(
                (host as ICadRemoteDocumentEvents)?.DocumentEvents ?? (object)host,
                _ => new CadEventRecorder(host, new CadEventLog())
            );

        /// <summary>
        /// Starts listening to the drawings open and to the ones that open later. Call it on the thread of the drawings. Does
        /// nothing once started.
        /// </summary>
        public void Start()
        {
            if (_started)
            {
                return;
            }

            _started = true;
            CadDocuments documents = (_host as ICadRemoteDocumentEvents)?.DocumentEvents;

            if (documents != null)
            {
                ListenToDocuments(documents);
            }

            Sync();
        }

        /// <summary>
        /// Listens to every drawing of the host not listened to yet. Call it on the thread of the drawings, before and after work the server
        /// does there, so that a drawing a test's host makes is heard from its first command; the window's drawings are met by
        /// <see cref="CadDocuments.DocumentCreated"/> as they come.
        /// </summary>
        public void Sync()
        {
            if (!_started)
            {
                return;
            }

            foreach (CadDocument document in _host.Documents)
            {
                Listen(document);
            }
        }

        private void Listen(CadDocument document)
        {
            if (document == null || _listening.TryGetValue(document, out _))
            {
                return;
            }

            CadCommandSession session = SessionOf(document);

            // A drawing with no session yet is looked at again by the next Sync, not marked as listened to.
            if (session == null)
            {
                return;
            }

            _listening.Add(document, _marker);
            ListenToSession(session, document);
            ListenToDocument(document);
        }

        private CadCommandSession SessionOf(CadDocument document)
        {
            try
            {
                return _host.SessionOf(document);
            }
            catch (KeyNotFoundException)
            {
                return null;
            }
        }

        private void Add(string kind, CadDocument document, Action<CadLoggedEvent> fill = null)
        {
            var entry = new CadLoggedEvent
            {
                Kind = kind,
                Document = document?.Title ?? string.Empty,
                Path = document != null && document.HasFile ? RootedPath(document.FileName) : string.Empty,
            };
            fill?.Invoke(entry);
            Log.Add(entry);
        }

        private void ListenToSession(CadCommandSession session, CadDocument document)
        {
            session.CommandWillStart += (s, e) =>
                Add(CadEventKinds.CommandWillStart, document, x => x.Command = e.GlobalCommandName);
            session.CommandEnded += (s, e) =>
                Add(CadEventKinds.CommandEnded, document, x => x.Command = e.GlobalCommandName);
            session.CommandCancelled += (s, e) =>
                Add(CadEventKinds.CommandCancelled, document, x => x.Command = e.GlobalCommandName);
            session.CommandFailed += (s, e) =>
                Add(CadEventKinds.CommandFailed, document, x => x.Command = e.GlobalCommandName);
            session.UnknownCommand += (s, e) =>
                Add(CadEventKinds.UnknownCommand, document, x => x.Command = e.GlobalCommandName);
            session.LispWillStart += (s, e) =>
                Add(CadEventKinds.LispWillStart, document, x => x.Text = Cut(e.FirstLine));
            session.LispEnded += (s, e) => Add(CadEventKinds.LispEnded, document);
            session.LispCancelled += (s, e) => Add(CadEventKinds.LispCancelled, document);
            session.SystemVariableChanged += (s, name) =>
                Add(CadEventKinds.SystemVariableChanged, document, x => x.Variable = name);
        }

        private void ListenToDocument(CadDocument document)
        {
            document.ObjectAppended += (s, e) => AddObject(CadEventKinds.ObjectAppended, document, e, null);
            document.ObjectModified += (s, e) => AddObject(CadEventKinds.ObjectModified, document, e, null);
            document.ObjectErased += (s, e) => AddObject(CadEventKinds.ObjectErased, document, e, e.Erased);
            document.BeginSave += (s, e) => Add(CadEventKinds.BeginSave, document, x => x.File = e.FileName);
            document.SaveComplete += (s, e) => Add(CadEventKinds.SaveComplete, document, x => x.File = e.FileName);
            document.AbortSave += (s, e) => Add(CadEventKinds.AbortSave, document);
            document.BeginDeepClone += (s, e) => Add(CadEventKinds.BeginDeepClone, document);
            document.DeepCloneEnded += (s, e) => Add(CadEventKinds.DeepCloneEnded, document);
            document.DeepCloneAborted += (s, e) => Add(CadEventKinds.DeepCloneAborted, document);
            document.BeginInsert += (s, e) => AddInsert(CadEventKinds.BeginInsert, document, e);
            document.InsertEnded += (s, e) => AddInsert(CadEventKinds.InsertEnded, document, e);
            document.InsertAborted += (s, e) => AddInsert(CadEventKinds.InsertAborted, document, e);
            document.BeginWblockBlock += (s, e) => AddWblock(CadEventKinds.BeginWblock, document, e, "block");
            document.BeginWblockSelectedObjects += (s, e) =>
                AddWblock(CadEventKinds.BeginWblock, document, e, "objects");
            document.BeginWblockEntireDatabase += (s, e) =>
                AddWblock(CadEventKinds.BeginWblock, document, e, "drawing");
            document.WblockEnded += (s, e) => AddWblock(CadEventKinds.WblockEnded, document, e, null);
            document.WblockAborted += (s, e) => AddWblock(CadEventKinds.WblockAborted, document, e, null);
            document.XrefSubCommandStart += (s, e) => AddXref(CadEventKinds.XrefSubCommandStart, document, e);
            document.XrefSubCommandEnd += (s, e) => AddXref(CadEventKinds.XrefSubCommandEnd, document, e);
            document.XrefSubCommandAborted += (s, e) => AddXref(CadEventKinds.XrefSubCommandAborted, document, e);
        }

        private void AddInsert(string kind, CadDocument document, CadInsertEventArgs e) => Add(kind, document, x =>
            {
                x.Name = e.BlockName;
                x.File = e.FileName;
            });

        private void AddWblock(string kind, CadDocument document, CadWblockEventArgs e, string what) =>
            Add(kind, document, x =>
            {
                x.Name = e.BlockName;
                x.File = e.FileName;
                x.Text = what;
            });

        private void AddXref(string kind, CadDocument document, CadXrefSubCommandEventArgs e) =>
            Add(kind, document, x =>
            {
                x.Text = e.Operation.ToString().ToLowerInvariant();
                x.Name = string.Join(",", e.Names);
                x.File = e.Paths.Count > 0 ? e.Paths[0] : null;
            });

        private void AddObject(string kind, CadDocument document, CadObjectEventArgs e, bool? erased) =>
            Add(kind, document, x =>
            {
                x.Handle = e.Handle;
                x.Table = e.Table;
                x.Name = e.Name;
                x.Block = e.Block;
                x.Entity = e.Table == null ? e.Entity?.DxfName : null;
                x.Cause = e.Cause.ToString().ToLowerInvariant();
                x.Erased = erased;
            });

        private void ListenToDocuments(CadDocuments documents)
        {
            documents.DocumentCreated += (s, e) =>
            {
                // The drawing is listed now, so it is listened to from here on; its session may be made a moment later, and Sync meets it then.
                Listen(e.Document);
                Add(CadEventKinds.DocumentCreated, e.Document);
            };
            documents.DocumentToBeActivated += (s, e) => Add(CadEventKinds.DocumentToBeActivated, e.Document);
            documents.DocumentActivated += (s, e) =>
            {
                // A drawing whose session was not there when it was created is listened to now it is shown.
                Sync();
                Add(CadEventKinds.DocumentActivated, e.Document);
            };
            documents.DocumentToBeDeactivated += (s, e) => Add(CadEventKinds.DocumentToBeDeactivated, e.Document);
            documents.DocumentToBeDestroyed += (s, e) => Add(CadEventKinds.DocumentToBeDestroyed, e.Document);
            documents.DocumentDestroyed += (s, e) =>
                Log.Add(
                    new CadLoggedEvent
                    {
                        Kind = CadEventKinds.DocumentDestroyed,
                        Document = CadDocument.TitleOf(e.FileName),
                        Path = RootedPath(e.FileName),
                        File = e.FileName,
                    }
                );
            documents.BeginQuit += (s, e) => Add(CadEventKinds.BeginQuit, null);
        }

        /// <summary>The file name where it is a full path, otherwise empty, as <c>documents</c> gives a drawing's path.</summary>
        private static string RootedPath(string fileName)
        {
            try
            {
                return !string.IsNullOrEmpty(fileName) && System.IO.Path.IsPathRooted(fileName)
                    ? fileName
                    : string.Empty;
            }
            catch (ArgumentException)
            {
                return string.Empty;
            }
        }

        /// <summary>The line cut at <see cref="CadEventLog.MostTextLength"/> characters, a pair of surrogates not split.</summary>
        private static string Cut(string line)
        {
            if (line == null || line.Length <= CadEventLog.MostTextLength)
            {
                return line;
            }

            int length = CadEventLog.MostTextLength;

            if (char.IsHighSurrogate(line[length - 1]))
            {
                length--;
            }

            return line.Substring(0, length);
        }
    }
}
