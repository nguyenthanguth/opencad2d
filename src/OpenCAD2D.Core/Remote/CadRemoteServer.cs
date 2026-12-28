using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using GeometryHelper;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>
    /// The side of the remote channel that lives in the app: it listens on a named pipe for the programs that drive the
    /// app (<see cref="CadApplication"/> of OpenCAD2D.Remote), announces itself in a file so that they find it, and
    /// answers each request on the thread of the drawings through the dispatcher it is given. It has no UI and is started
    /// by the app's host; where nothing starts it, nothing listens.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The pipe is <c>OpenCAD2D.&lt;process id&gt;</c>, open to the current Windows user alone (see
    /// <see cref="CadRemotePipe"/>). The file <c>%LocalAppData%\OpenCAD2D\Remote\&lt;process id&gt;.json</c> holds the
    /// process id, the window's title and the time the app was last activated; it is deleted when the server stops, and a
    /// file left by a process that died is ignored and removed by the next client that finds it.
    /// </para>
    /// <para>
    /// Messages are a length and UTF-8 JSON. The entities of the drawings travel as the DXF text of the library, so the
    /// client has the library's own types. A request is run on the dispatcher's thread, one at a time for the whole app: a
    /// second client's request waits for the first to finish.
    /// </para>
    /// </remarks>
    public sealed partial class CadRemoteServer : IDisposable
    {
        private readonly ICadRemoteHost _host;
        private readonly ICadRemoteDispatcher _dispatcher;
        private readonly CadEventRecorder _events;
        private readonly string _folder;
        private readonly string _instance;
        private readonly object _requests = new object();
        private readonly object _gate = new object();
        private readonly object _announceGate = new object();

        // How long Stop waits for the clients' threads to let go of their pipes, all together, in milliseconds.
        private const int ConnectionsEndWithin = 2000;

        // How long Stop wakes the listener and waits for it to end, in milliseconds.
        private const int ListenerEndsWithin = 2000;
        private readonly List<Connection> _connections = new List<Connection>();

        /// <summary>Gets how many clients are connected: a client counts until the server has let go of what it held (its dry runs and undo groups).</summary>
        internal int ConnectionCount
        {
            get
            {
                lock (_gate)
                {
                    return _connections.Count;
                }
            }
        }

        /// <summary>Called on a client's thread once it has left the list <see cref="Stop"/> takes; a test holds it there.</summary>
        internal Action ConnectionLeft { get; set; }

        private Thread _listener;
        private RemoteInstance _announced;
        private volatile bool _listening;
        private volatile bool _stopping;
        private volatile string _title = string.Empty;

        /// <summary>Makes a server for an app; nothing listens until <see cref="Start"/>.</summary>
        /// <param name="host">The app's drawings and their commands.</param>
        /// <param name="dispatcher">Runs work on the thread the drawings belong to.</param>
        /// <exception cref="ArgumentNullException">Thrown when the host or the dispatcher is null.</exception>
        public CadRemoteServer(ICadRemoteHost host, ICadRemoteDispatcher dispatcher)
            : this(host, dispatcher, RemoteInstance.DefaultFolder(), null) { }

        /// <summary>
        /// Makes a server that announces itself in a folder of its own, and under an instance name when a process runs more
        /// than one server (<c>OpenCAD2D.&lt;process id&gt;.&lt;instance&gt;</c>, <c>&lt;process id&gt;.&lt;instance&gt;.json</c>): how the tests keep to
        /// themselves while the real app is open.
        /// </summary>
        internal CadRemoteServer(ICadRemoteHost host, ICadRemoteDispatcher dispatcher, string folder, string instance)
            : this(host, dispatcher, folder ?? throw new ArgumentNullException(nameof(folder)), instance, false) { }

        /// <summary>
        /// Makes a server either of the app's own channel (announced in <paramref name="folder"/>) or, with
        /// <paramref name="forTools"/>, of the channel of the tools, which has no folder: it is announced nowhere and takes a
        /// client only with a token.
        /// </summary>
        private CadRemoteServer(
            ICadRemoteHost host,
            ICadRemoteDispatcher dispatcher,
            string folder,
            string instance,
            bool forTools
        )
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            _events = CadEventRecorder.For(host);
            _folder = folder;
            _instance = instance;
            _forTools = forTools;
            int process = System.Diagnostics.Process.GetCurrentProcess().Id;
            PipeName = RemoteInstance.PipeName(process, instance);

            if (!forTools)
            {
                _announced = new RemoteInstance
                {
                    ProcessId = process,
                    ProcessStarted = System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime(),
                    Pipe = PipeName,
                    FilePath = Path.Combine(_folder, RemoteInstance.FileName(process, instance)),
                };
            }
        }

        /// <summary>Gets the name of the pipe the server listens on.</summary>
        public string PipeName { get; }

        /// <summary>Gets whether the server is listening.</summary>
        public bool IsRunning => _listening && !_stopping;

        /// <summary>
        /// Opens the pipe, writes the instance file and starts listening. Call it on the thread of the drawings: it reads the
        /// window's title.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown when the server is running already or was stopped.</exception>
        /// <exception cref="IOException">Thrown when the pipe cannot be made, or the instance file cannot be written.</exception>
        public void Start()
        {
            string title = _host.Title ?? string.Empty;

            lock (_gate)
            {
                if (_listener != null || _stopping)
                {
                    throw new InvalidOperationException("The remote server has been started already.");
                }

                _title = title;
                NamedPipeServerStream first = CadRemotePipe.Create(PipeName, true);
                _listening = true;
                _listener = new Thread(() => Listen(first))
                {
                    IsBackground = true,
                    Name = "CadRemoteServer " + PipeName,
                };
                _listener.Start();

                // A client of this process on the thread the dispatcher owns would wait for itself: it is refused (RemoteSelf).
                if (_dispatcher is ICadRemoteOwnerThread owner)
                {
                    RemoteSelf.Register(PipeName, owner.IsOwnerThread);
                }
            }

            try
            {
                Announce(true, title);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Stop();
                throw new IOException(
                    "The instance file " + _announced.FilePath + " could not be written: " + ex.Message,
                    ex
                );
            }

            GeometryHelperLog.Info("CadRemoteServer: listening on " + PipeName + ".");
        }

        /// <summary>
        /// Writes the instance file again with the window's title and the time now as the time the app was last activated.
        /// The host calls it when the user activates the window, on the thread of the drawings.
        /// </summary>
        public void NoteActivated() => Reannounce(true);

        /// <summary>
        /// Writes the instance file again with the window's title as it is now, and the time the app was last activated as it
        /// was: the title of a window that opens its drawing after the server starts, or a drawing saved under another name, is
        /// not the one announced at the start, and a program that lists the apps reads it. The host calls it when its title
        /// changes, on the thread of the drawings.
        /// </summary>
        public void NoteTitleChanged() => Reannounce(false);

        private void Reannounce(bool activated)
        {
            try
            {
                Announce(activated);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                GeometryHelperLog.Warn("CadRemoteServer: the instance file could not be written.", ex);
            }
        }

        private void Announce(bool activated = true, string title = null)
        {
            string currentTitle = title ?? _host.Title ?? string.Empty;

            lock (_announceGate)
            {
                if (!_listening || _stopping)
                {
                    return;
                }

                _title = currentTitle;

                // The channel of the tools is announced nowhere: a tool is given its pipe's name.
                if (_announced == null)
                {
                    return;
                }

                _announced.Title = _title;

                if (activated)
                {
                    _announced.LastActivated = DateTime.UtcNow;
                }

                _announced.Write();
            }
        }

        /// <summary>Stops listening, closes the connections and deletes the instance file. Calling it again does nothing.</summary>
        public void Stop()
        {
            Thread listener;

            lock (_gate)
            {
                if (_stopping)
                {
                    return;
                }

                _stopping = true;
                listener = _listener;
                RemoteSelf.Unregister(PipeName);
            }

            if (listener != null)
            {
                // The listener waits in a blocking call for the next client: one that connects and leaves wakes it. It may not have
                // made the pipe for the next client yet, or may be on its way out and make none: a connection waits a short time, and
                // is tried again for as long as the listener is there, instead of waiting a long time for a pipe that may never come.
                var waking = Stopwatch.StartNew();

                while (!listener.Join(20) && waking.ElapsedMilliseconds < ListenerEndsWithin)
                {
                    try
                    {
                        using (var wake = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut))
                        {
                            wake.Connect(50);
                        }
                    }
                    catch (Exception ex)
                        when (ex is TimeoutException || ex is IOException || ex is UnauthorizedAccessException)
                    {
                        GeometryHelperLog.Debug("CadRemoteServer: the listener was not woken: " + ex.Message);
                    }
                }
            }

            // The connections are copied only now: one the listener took while it was being woken is in the list, and the
            // listener takes no more.
            List<Connection> open;

            lock (_gate)
            {
                open = new List<Connection>(_connections);
            }

            // A client's thread waits in a read that closing the handle does not end, and the pipe stays as long as the read does:
            // the read is cancelled first, and again while the thread is waited for (one not scheduled yet has not left its read),
            // so that the name is free when this returns. Only a thread in a call on the pipe is waited for: one waiting for the
            // drawings' thread, which is this one, has nothing pending, and closing its pipe frees the name. A thread that
            // starts a read after the flag was set does not: Receive looks at it under the lock the flag was set under.
            // The wait is bounded as a whole, as a backstop.
            foreach (Connection connection in open)
            {
                CadRemotePipe.CancelPending(connection.Pipe);
            }

            var waited = Stopwatch.StartNew();

            foreach (Connection connection in open)
            {
                while (
                    connection.InPipeCall
                    && connection.Thread != Thread.CurrentThread
                    && !connection.Thread.Join(50)
                    && waited.ElapsedMilliseconds < ConnectionsEndWithin
                )
                {
                    CadRemotePipe.CancelPending(connection.Pipe);
                }
            }

            foreach (Connection connection in open)
            {
                connection.Close();
            }

            lock (_announceGate)
            {
                _announced?.Delete();
            }

            ReleaseAllSnapshots();
            GeometryHelperLog.Info("CadRemoteServer: stopped " + PipeName + ".");
        }

        /// <summary>Gets whether any client thread is currently inside <see cref="Receive"/> waiting for the next request.</summary>
        internal bool HasClientInRead()
        {
            lock (_gate)
            {
                foreach (Connection connection in _connections)
                {
                    if (connection.InRead)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>Returns a snapshot of the threads currently serving connected clients.</summary>
        internal Thread[] SnapshotClientThreads()
        {
            lock (_gate)
            {
                var threads = new Thread[_connections.Count];

                for (int i = 0; i < _connections.Count; i++)
                {
                    threads[i] = _connections[i].Thread;
                }

                return threads;
            }
        }

        /// <summary>Stops the server.</summary>
        public void Dispose() => Stop();

        private void Listen(NamedPipeServerStream pipe)
        {
            try
            {
                Accept(pipe);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                // A thread of the pipe must never take the app down with it.
                GeometryHelperLog.Warn("CadRemoteServer: listening stopped.", ex);
            }
            finally
            {
                _listening = false;
            }
        }

        private void Accept(NamedPipeServerStream pipe)
        {
            while (!_stopping)
            {
                try
                {
                    pipe.WaitForConnection();
                }
                catch (IOException ex)
                {
                    GeometryHelperLog.Debug("CadRemoteServer: a client left before it was taken: " + ex.Message);
                    pipe.Dispose();
                    pipe = Next();

                    if (pipe == null)
                    {
                        return;
                    }

                    continue;
                }

                if (_stopping)
                {
                    pipe.Dispose();
                    return;
                }

                NamedPipeServerStream connected = pipe;
                var connection = new Connection(connected);
                connection.Thread = new Thread(() => Serve(connection))
                {
                    IsBackground = true,
                    Name = "CadRemoteServer client",
                };

                lock (_gate)
                {
                    // Stop has set the flag under this lock: a client taken after it is not served, and one taken before is in
                    // the list Stop copies.
                    if (_stopping)
                    {
                        connected.Dispose();
                        return;
                    }

                    _connections.Add(connection);
                    connection.Thread.Start();
                }

                pipe = Next();

                if (pipe == null)
                {
                    return;
                }
            }

            pipe.Dispose();
        }

        private NamedPipeServerStream Next()
        {
            try
            {
                return CadRemotePipe.Create(PipeName, false);
            }
            catch (IOException ex)
            {
                GeometryHelperLog.Warn(
                    "CadRemoteServer: no pipe could be made for the next client; listening stops.",
                    ex
                );
                return null;
            }
        }

        private void Serve(Connection connection)
        {
            NamedPipeServerStream pipe = connection.Pipe;

            try
            {
                string token = null;

                while (!_stopping)
                {
                    JsonObject request = Receive(connection);

                    if (request == null)
                    {
                        break;
                    }

                    // The channel of the tools takes a client whose first message is a hello with a token it knows, and goes on
                    // taking it while the token is good: anything else is refused and the connection closed.
                    if (_forTools)
                    {
                        string offered = token ?? request.GetString("token");

                        if ((token == null && request.GetString("op") != RemoteOps.Hello) || !HasToken(offered))
                        {
                            Send(
                                connection,
                                Failure(
                                    request.GetLong("id"),
                                    "This is the channel OpenCAD2D gives the tools it starts: it takes a client only with the token of a tool."
                                )
                            );
                            break;
                        }

                        token = offered;
                    }

                    JsonObject answer = Answer(connection, request, token);
                    NoteOp(request.GetString("op"));

                    try
                    {
                        Send(connection, answer);
                    }
                    catch (Exception ex) when (ex is CadRemoteException || ex is ArgumentException)
                    {
                        // An answer too long for the channel, or holding a number it cannot write: told as a refusal instead.
                        Send(connection, Failure(request.GetLong("id"), ex.Message));
                    }
                }
            }
            catch (Exception ex)
                when (ex is IOException
                    || ex is ObjectDisposedException
                    || ex is InvalidOperationException
                    // Stop cancels the read or write the thread is in, and again while it waits for the thread, which ends it so.
                    || (ex is OperationCanceledException && _stopping)
                )
            {
                GeometryHelperLog.Debug("CadRemoteServer: a client's connection ended: " + ex.Message);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                // A thread of the pipe must never take the app down with it.
                GeometryHelperLog.Warn("CadRemoteServer: a client's connection failed.", ex);
            }
            finally
            {
                ReleaseConnectionHolds(connection);

                // Closed before it leaves the list: a Stop that no longer finds it must find the name free.
                connection.Close();

                lock (_gate)
                {
                    _connections.RemoveAll(connection => connection.Pipe == pipe);
                }

                ConnectionLeft?.Invoke();
            }
        }

        /// <summary>
        /// Reads the next request of a client, null where it has left or the server is stopping. The connection is marked as in a
        /// pipe call, under the lock that Stop sets its flag under, so that Stop either sees the read it has to cancel or the thread
        /// does not start one.
        /// </summary>
        private JsonObject Receive(Connection connection)
        {
            lock (_gate)
            {
                if (_stopping)
                {
                    return null;
                }

                connection.InPipeCall = true;
                connection.InRead = true;
            }

            try
            {
                return RemoteFrames.Read(connection.Pipe);
            }
            finally
            {
                connection.InRead = false;
                connection.InPipeCall = false;
            }
        }

        private void Send(Connection connection, JsonObject message)
        {
            lock (_gate)
            {
                if (_stopping)
                {
                    return;
                }

                connection.InPipeCall = true;
            }

            try
            {
                RemoteFrames.Write(connection.Pipe, message);
            }
            finally
            {
                connection.InPipeCall = false;
            }
        }

        /// <summary>A client's end of the pipe with the thread that serves it, which Stop waits for while it is in a call on the pipe.</summary>
        private sealed class Connection
        {
            public Connection(NamedPipeServerStream pipe)
            {
                Pipe = pipe;
            }

            public NamedPipeServerStream Pipe { get; }

            public Thread Thread { get; set; }

            /// <summary>The work of the request being done, where the client watches it; null otherwise.</summary>
            public Watched Work { get; set; }

            /// <summary>Closes the server end; a second caller returns once the first has closed it.</summary>
            public void Close()
            {
                lock (this)
                {
                    try
                    {
                        Pipe.Dispose();
                    }
                    catch (IOException) { }
                }
            }

            /// <summary>Whether the thread is in a read or write on the pipe, the only calls that keep the pipe's name after it is closed.</summary>
            public volatile bool InPipeCall;

            /// <summary>Whether the thread is currently inside <see cref="Receive"/> waiting for the next client frame.</summary>
            public volatile bool InRead;

            /// <summary>Drawings this connection entered dry run on and has not yet ended, cleaned up on disconnect.</summary>
            public List<WeakReference<CadDocument>> DryRuns;

            /// <summary>The groups of undo steps this connection began and has not yet ended, with the number of each, closed on disconnect where still open.</summary>
            public List<KeyValuePair<WeakReference<CadDocument>, int>> UndoGroups;
        }
    }
}
