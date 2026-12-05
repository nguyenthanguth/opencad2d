using System;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Threading;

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
        private readonly string _pipe;
        private readonly int _processId;
        private readonly string _token;
        private NamedPipeClientStream _stream;
        private long _nextId;
        private bool _disposed;

        /// <summary>The time a connection waits for the app to take it, in milliseconds.</summary>
        public int ConnectTimeout { get; set; } = 5000;

        /// <summary>
        /// The time a request has to be sent and answered by the app, in milliseconds; 0, the default, waits for as long as the app
        /// takes (a long command is run before it answers). When it runs out, the pipe is closed and the request fails as a lost
        /// connection.
        /// </summary>
        public int ReadTimeout { get; set; }

        /// <summary>The run every request is made inside, as the tools channel names it; 0 for none.</summary>
        public long RunId { get; set; }

        public RemoteConnection(RemoteInstance instance)
            : this(instance.Pipe, instance.ProcessId, null) { }

        /// <summary>Makes the connection to a pipe by its name; the token is the one the channel of the tools asks in its hello, null for an app's own pipe.</summary>
        public RemoteConnection(string pipe, int processId, string token)
        {
            _pipe = pipe;
            _processId = processId;
            _token = token;
        }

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
                    throw new ObjectDisposedException(
                        nameof(CadApplication),
                        "The connection to OpenCAD2D (process "
                            + _processId
                            + ") was closed by Dispose, or by the end of the with block that held it: make a new CadApplication to work with the app again."
                    );
                }

                EnsureConnected();
                request.Set("id", ++_nextId);

                if (RunId != 0 && request.Get("run") == null)
                {
                    request.Set("run", RunId);
                }

                try
                {
                    JsonObject answer = Ask(request) ?? throw new IOException("The app closed the channel.");

                    if (answer.GetLong("id") != _nextId)
                    {
                        throw new IOException("The app answered another request.");
                    }

                    if (!answer.GetBool("ok"))
                    {
                        throw new CadRemoteException(
                            answer.GetString("error") ?? "The app refused the request.",
                            answer.GetBool("cancelled")
                        );
                    }

                    return answer;
                }
                catch (IOException ex)
                {
                    Close();
                    throw new CadRemoteException(
                        "The connection to OpenCAD2D (process " + _processId + ") was lost: " + ex.Message,
                        ex
                    );
                }
            }
        }

        private void EnsureConnected()
        {
            if (_stream != null && _stream.IsConnected)
            {
                return;
            }

            Close();
            var stream = new NamedPipeClientStream(".", _pipe, PipeDirection.InOut, PipeOptions.Asynchronous);

            try
            {
                stream.Connect(ConnectTimeout);
            }
            catch (Exception ex) when (ex is TimeoutException || ex is IOException || ex is UnauthorizedAccessException)
            {
                stream.Dispose();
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

            _stream = stream;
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
            int timeout = ReadTimeout;

            if (timeout <= 0)
            {
                RemoteFrames.Write(_stream, message);
                return RemoteFrames.Read(_stream);
            }

            NamedPipeClientStream stream = _stream;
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
                                Interlocked.Exchange(ref timedOut, 1);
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

                    if (answer == null && Volatile.Read(ref timedOut) != 0)
                    {
                        throw new IOException("It did not answer within " + timeout + " ms.");
                    }

                    return answer;
                }
                catch (Exception ex)
                    when (Volatile.Read(ref timedOut) != 0
                        && (ex is IOException || ex is ObjectDisposedException || ex is OperationCanceledException)
                    )
                {
                    throw new IOException("It did not answer within " + timeout + " ms.", ex);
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
            _stream?.Dispose();
            _stream = null;
        }

        /// <summary>Closes the pipe.</summary>
        public void Dispose()
        {
            lock (_gate)
            {
                _disposed = true;
                Close();
            }
        }
    }
}
