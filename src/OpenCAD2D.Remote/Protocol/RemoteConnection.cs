using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace OpenCAD2D.Remote
{
    /// <summary>
    /// The servers of this process, by pipe, that can say whether the calling thread is the one they run their requests on. A
    /// client on that thread waits for the answer of a thread it holds: it is refused before it sends anything.
    /// </summary>
    internal static class RemoteSelf
    {
        private static readonly ConcurrentDictionary<string, Func<bool>> Servers = new ConcurrentDictionary<
            string,
            Func<bool>
        >(StringComparer.Ordinal);

        /// <summary>Gives a server's answer to whether the calling thread is its own.</summary>
        internal static void Register(string pipe, Func<bool> onOwnerThread) => Servers[pipe] = onOwnerThread;

        /// <summary>Takes a server out, as it stops.</summary>
        internal static void Unregister(string pipe) => Servers.TryRemove(pipe, out _);

        /// <summary>Gets whether the pipe is a server of this process and the calling thread is the one it runs its requests on.</summary>
        internal static bool IsOwnerThread(string pipe) => Servers.TryGetValue(pipe, out Func<bool> own) && own();
    }

    /// <summary>
    /// A client's connection to one app: its pipe, opened on the first request and again after it broke, one request at a
    /// time, until it is disposed: a request after that is an <see cref="ObjectDisposedException"/>, not a new pipe. A request
    /// that the app refuses is a <see cref="CadRemoteException"/> with the app's words.
    /// </summary>
    internal sealed class RemoteConnection : IDisposable
    {
        private readonly object _gate = new object();
        private readonly object _streamGate = new object();
        private readonly string _pipe;
        private readonly int _processId;
        private readonly string _token;
        private NamedPipeClientStream _stream;
        private long _nextId;
        private volatile bool _disposed;
        private int _connectTimeout = 5000;
        private int _readTimeout;
        private long _runId;

        /// <summary>Checks that a connected pipe belongs to the current user before any message or token is sent.</summary>
        internal Func<SafePipeHandle, bool> VerifyServerOwner { get; set; } = RemotePipeSecurity.IsOwnedByCurrentUser;

        /// <summary>The time a connection waits for the app to take it, in milliseconds.</summary>
        public int ConnectTimeout
        {
            get => Volatile.Read(ref _connectTimeout);
            set
            {
                if (value < -1)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(value),
                        value,
                        "A connect timeout is -1 (infinite) or nought or more milliseconds."
                    );
                }

                Volatile.Write(ref _connectTimeout, value);
            }
        }

        /// <summary>
        /// The time a request has to be sent and answered by the app, in milliseconds; 0, the default, waits for as long as the app
        /// takes (a long command is run before it answers). When it runs out, the pipe is closed and the request fails as a lost
        /// connection.
        /// </summary>
        public int ReadTimeout
        {
            get => Volatile.Read(ref _readTimeout);
            set => Volatile.Write(ref _readTimeout, value);
        }

        /// <summary>The run every request is made inside, as the tools channel names it; 0 for none.</summary>
        public long RunId
        {
            get => Interlocked.Read(ref _runId);
            set => Interlocked.Exchange(ref _runId, value);
        }

        /// <summary>Clears <see cref="RunId"/> if it still holds <paramref name="runId"/>.</summary>
        internal void ClearRunIdIf(long runId) => Interlocked.CompareExchange(ref _runId, 0, runId);

        public RemoteConnection(RemoteInstance instance)
            : this(instance.Pipe, instance.ProcessId, null) { }

        /// <summary>Makes the connection to a pipe by its name; the token is the one the channel of the tools asks in its hello, null for an app's own pipe.</summary>
        public RemoteConnection(string pipe, int processId, string token)
        {
            _pipe = pipe;
            _processId = processId;
            _token = token;
        }

        /// <summary>The name of the work the requests of the calling thread are, so that it is watched; null for none.</summary>
        [ThreadStatic]
        internal static string Work;

        /// <summary>Set where an answer to a request of <see cref="Work"/> on the calling thread says the app stopped it.</summary>
        [ThreadStatic]
        internal static bool Stopped;

        /// <summary>Where the warnings of the answers to requests along the calling flow are noted; null for nowhere.</summary>
        internal static readonly AsyncLocal<ICollection<string>> Heard = new AsyncLocal<ICollection<string>>();

        /// <summary>Gets what the answer to the last request had to say beside its result; null for nothing.</summary>
        internal string Warning { get; private set; }

        /// <summary>
        /// Gets or sets whether the pipe is opened with no hello, which the app answers only once no request of another
        /// connection is being done: the connection that asks of a work going on sends only what needs no such turn.
        /// </summary>
        internal bool Unannounced { get; set; }

        /// <summary>Sends a request and reads its answer, the app's refusal thrown as a <see cref="CadRemoteException"/>.</summary>
        public JsonObject Request(JsonObject request)
        {
            if (RemoteSelf.IsOwnerThread(_pipe))
            {
                throw new CadRemoteException(
                    "A script inside OpenCAD2D cannot drive the same app through CadApplication: use opencad2d.cad, which reaches the drawing directly."
                );
            }

            lock (_gate)
            {
                if (_disposed)
                {
                    throw Disposed();
                }

                EnsureConnected();
                request.Set("id", ++_nextId);
                long runId = RunId;

                if (runId != 0 && request.Get("run") == null)
                {
                    request.Set("run", runId);
                }

                if (Work != null && !Unannounced)
                {
                    request.Set("work", Work);
                }

                try
                {
                    JsonObject answer = Ask(request) ?? throw new IOException("The app closed the channel.");

                    if (answer.GetLong("id") != _nextId)
                    {
                        throw new IOException("The app answered another request.");
                    }

                    Warning = answer.GetString("warning");
                    ICollection<string> heard = Heard.Value;

                    if (Warning != null && heard != null)
                    {
                        lock (heard)
                        {
                            if (!heard.Contains(Warning))
                            {
                                heard.Add(Warning);
                            }
                        }
                    }

                    if (Work != null && answer.GetBool("stopped"))
                    {
                        Stopped = true;
                    }

                    if (!answer.GetBool("ok"))
                    {
                        throw new CadRemoteException(
                            answer.GetString("error") ?? "The app refused the request.",
                            answer.GetBool("cancelled")
                        )
                        {
                            Answer = answer,
                        };
                    }

                    return answer;
                }
                catch (IOException ex)
                {
                    Close();

                    if (_disposed)
                    {
                        throw Disposed();
                    }

                    throw new CadRemoteException(
                        "The connection to OpenCAD2D (process " + _processId + ") was lost: " + ex.Message,
                        ex
                    );
                }
            }
        }

        private ObjectDisposedException Disposed() =>
            new ObjectDisposedException(
                nameof(CadApplication),
                "The connection to OpenCAD2D (process "
                    + _processId
                    + ") was closed by Dispose, or by the end of the with block that held it: make a new CadApplication to work with the app again."
            );

        private void EnsureConnected()
        {
            NamedPipeClientStream existing;

            lock (_streamGate)
            {
                if (_disposed)
                {
                    throw Disposed();
                }

                existing = _stream;
            }

            if (existing != null && existing.IsConnected)
            {
                return;
            }

            Close();
            var stream = new NamedPipeClientStream(".", _pipe, PipeDirection.InOut, PipeOptions.Asynchronous);

            try
            {
                stream.Connect(ConnectTimeout);

                if (!(VerifyServerOwner?.Invoke(stream.SafePipeHandle) ?? true))
                {
                    stream.Dispose();
                    throw new CadRemoteException(
                        "OpenCAD2D (process "
                            + _processId
                            + ") did not take the connection: the pipe is not owned by the current user."
                    );
                }
            }
            catch (CadRemoteException)
            {
                stream.Dispose();
                throw;
            }
            catch (Exception ex) when (ex is TimeoutException || ex is IOException || ex is UnauthorizedAccessException)
            {
                stream.Dispose();

                if (_disposed)
                {
                    throw Disposed();
                }

                throw new CadRemoteException(
                    "OpenCAD2D (process " + _processId + ") did not take the connection: " + ex.Message,
                    ex
                );
            }
            catch
            {
                stream.Dispose();
                throw;
            }

            lock (_streamGate)
            {
                if (_disposed)
                {
                    stream.Dispose();
                    throw Disposed();
                }

                _stream = stream;
            }

            if (Unannounced)
            {
                return;
            }

            JsonObject hello;

            try
            {
                var ask = new JsonObject()
                    .Set("id", 0L)
                    .Set("op", RemoteOps.Hello)
                    .Set("protocol", (long)RemoteOps.Version);

                if (_token != null)
                {
                    ask.Set("token", _token);
                }

                hello = Ask(ask) ?? throw new IOException("The app closed the channel.");
            }
            catch (IOException ex)
            {
                Close();

                if (_disposed)
                {
                    throw Disposed();
                }

                throw new CadRemoteException(
                    "OpenCAD2D (process " + _processId + ") did not answer: " + ex.Message,
                    ex
                );
            }

            if (!hello.GetBool("ok") || hello.GetLong("protocol") != RemoteOps.Version)
            {
                Close();
                throw new CadRemoteException(
                    hello.GetBool("ok")
                        ? "OpenCAD2D speaks version "
                            + hello.GetLong("protocol")
                            + " of the remote protocol and this client version "
                            + RemoteOps.Version
                            + "."
                        : hello.GetString("error") ?? "The app refused the connection."
                );
            }
        }

        /// <summary>
        /// Sends a message and reads its answer, null where the app closed the channel. Where <see cref="ReadTimeout"/> is set the
        /// whole exchange has that long: a timer closes the pipe, which ends a read or a write that waits (the pipe is always opened
        /// for overlapped I/O so <see cref="ReadTimeout"/> can be raised after connecting).
        /// </summary>
        private JsonObject Ask(JsonObject message)
        {
            NamedPipeClientStream stream;

            lock (_streamGate)
            {
                if (_disposed || _stream == null)
                {
                    throw Disposed();
                }

                stream = _stream;
            }

            int timeout = ReadTimeout;

            if (timeout <= 0)
            {
                try
                {
                    RemoteFrames.Write(stream, message);
                    JsonObject answer = RemoteFrames.Read(stream);

                    if (answer == null && _disposed)
                    {
                        throw Disposed();
                    }

                    return answer;
                }
                catch (Exception ex)
                    when (ex is IOException
                        || ex is ObjectDisposedException
                        || ex is OperationCanceledException
                        || ex is InvalidOperationException
                    )
                {
                    if (_disposed)
                    {
                        throw Disposed();
                    }

                    if (ex is IOException)
                    {
                        throw;
                    }

                    throw new IOException(ex.Message, ex);
                }
            }

            var gate = new object();
            bool finished = false;
            int timedOut = 0;

            // The timer closes the pipe only while the exchange is on: once it has ended, under the same lock, a timer that is late
            // finds it so and leaves the pipe, good for the next request, alone.
            using (
                new Timer(
                    _ =>
                    {
                        lock (gate)
                        {
                            if (!finished)
                            {
                                Volatile.Write(ref timedOut, 1);
                                stream.Dispose();
                            }
                        }
                    },
                    null,
                    timeout,
                    Timeout.Infinite
                )
            )
            {
                try
                {
                    RemoteFrames.Write(stream, message);
                    JsonObject answer = RemoteFrames.Read(stream);

                    if (answer == null)
                    {
                        if (Volatile.Read(ref timedOut) != 0)
                        {
                            throw new IOException("It did not answer within " + timeout + " ms.");
                        }

                        if (_disposed)
                        {
                            throw Disposed();
                        }
                    }

                    return answer;
                }
                catch (Exception ex)
                    when (ex is IOException
                        || ex is ObjectDisposedException
                        || ex is OperationCanceledException
                        || ex is InvalidOperationException
                    )
                {
                    if (Volatile.Read(ref timedOut) != 0)
                    {
                        throw new IOException("It did not answer within " + timeout + " ms.", ex);
                    }

                    if (_disposed)
                    {
                        throw Disposed();
                    }

                    if (ex is IOException)
                    {
                        throw;
                    }

                    throw new IOException(ex.Message, ex);
                }
                finally
                {
                    lock (gate)
                    {
                        finished = true;
                    }
                }
            }
        }

        private void Close()
        {
            NamedPipeClientStream stream;

            lock (_streamGate)
            {
                stream = _stream;
                _stream = null;
            }

            stream?.Dispose();
        }

        /// <summary>Closes the pipe without waiting on an in-flight request, cancelling any blocked read or write.</summary>
        public void Dispose()
        {
            NamedPipeClientStream stream;

            lock (_streamGate)
            {
                _disposed = true;
                stream = _stream;
                _stream = null;
            }

            stream?.Dispose();
        }
    }
}
