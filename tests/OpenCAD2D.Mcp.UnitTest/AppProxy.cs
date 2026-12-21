using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// A pipe between an agent's server and the test app that writes down every request (its op and how many bytes the answer
    /// was), so that a test says "no whole drawing crossed the pipe" and "the answer did not grow with the block". It announces
    /// itself in a folder of its own, as an app does, so the server finds it there. With <c>stripFeatures</c> it also takes the
    /// <c>features</c> out of the hello answer, which is what an app of an older version sends: the server then takes the paths
    /// the earlier versions took. <see cref="FailOp"/> makes one op answer with an error, as an app does that cannot build a
    /// message the pipe takes.
    /// </summary>
    internal sealed class AppProxy : IDisposable
    {
        private readonly object _gate = new object();
        private readonly List<(string Op, int Bytes)> _answers = new List<(string, int)>();
        private readonly Dictionary<string, string> _failing = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly string _target;
        private readonly bool _strip;
        private volatile string _without;
        private readonly bool _olderBounds;
        private readonly string _name;
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private readonly Thread _accept;
        private readonly List<NamedPipeServerStream> _open = new List<NamedPipeServerStream>();

        private AppProxy(string folder, string target, string name, bool strip, bool olderBounds)
        {
            Folder = folder;
            _target = target;
            _name = name;
            _strip = strip;
            _olderBounds = olderBounds;
            _accept = new Thread(Accept) { IsBackground = true };
            _accept.Start();
        }

        /// <summary>Gets the folder the proxy announced itself in: the folder to give the server as its remote folder.</summary>
        public string Folder { get; }

        /// <summary>Starts a proxy in front of a test app.</summary>
        /// <param name="app">The test app.</param>
        /// <param name="stripFeatures">Whether the hello answer loses its <c>features</c>, as an older app's has none.</param>
        /// <param name="olderBounds">Whether <c>bounds</c> is asked as an app of an older version answers it: the request loses its <c>skip</c> and <c>take</c> and the answer has every row and no <c>total</c>.</param>
        public static AppProxy Start(TestApp app, bool stripFeatures = false, bool olderBounds = false)
        {
            string file = Directory.GetFiles(app.Folder, "*.json").Single();
            JsonObject instance = JsonNode.Parse(File.ReadAllText(file, Encoding.UTF8)).AsObject();
            string target = (string)instance["pipe"];
            string name = "OpenCAD2D." + app.ProcessId + ".proxy" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string folder = TestFolder.Make("proxy");
            instance["pipe"] = name;
            File.WriteAllText(
                Path.Combine(folder, Path.GetFileName(file)),
                instance.ToJsonString(),
                new UTF8Encoding(false)
            );
            return new AppProxy(folder, target, name, stripFeatures, olderBounds);
        }

        /// <summary>Takes one word out of the <c>features</c> of the hello answers that follow, as an app of a version before it has none of it.</summary>
        /// <param name="word">The feature word.</param>
        public void DropFeature(string word) => _without = word;

        /// <summary>Makes the app's answer to an op an error with a message, as an app that could not do it says.</summary>
        /// <param name="op">The op.</param>
        /// <param name="message">The words of the error.</param>
        public void FailOp(string op, string message)
        {
            lock (_gate)
            {
                _failing[op] = message;
            }
        }

        /// <summary>Gets how many times an op was asked.</summary>
        public int Count(string op)
        {
            lock (_gate)
            {
                return _answers.Count(a => a.Op == op);
            }
        }

        /// <summary>Gets the sizes in bytes of the answers to an op, in the order they were given.</summary>
        public int[] Bytes(string op)
        {
            lock (_gate)
            {
                return _answers.Where(a => a.Op == op).Select(a => a.Bytes).ToArray();
            }
        }

        /// <summary>Forgets what was counted so far.</summary>
        public void Reset()
        {
            lock (_gate)
            {
                _answers.Clear();
            }
        }

        private void Accept()
        {
            while (!_stop.IsCancellationRequested)
            {
                NamedPipeServerStream server;

                try
                {
                    server = new NamedPipeServerStream(
                        _name,
                        PipeDirection.InOut,
                        NamedPipeServerStream.MaxAllowedServerInstances
                    );

                    lock (_gate)
                    {
                        _open.Add(server);
                    }

                    server.WaitForConnection();
                }
                catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException)
                {
                    return;
                }

                new Thread(() => Relay(server)) { IsBackground = true }.Start();
            }
        }

        private void Relay(NamedPipeServerStream server)
        {
            try
            {
                using (var upstream = new NamedPipeClientStream(".", _target, PipeDirection.InOut))
                {
                    upstream.Connect(5000);
                    byte[] request;

                    while ((request = Read(server)) != null)
                    {
                        string op = (string)JsonNode.Parse(request)["op"];
                        string message;

                        lock (_gate)
                        {
                            _failing.TryGetValue(op, out message);
                        }

                        if (_olderBounds && op == "bounds")
                        {
                            JsonObject older = JsonNode.Parse(request).AsObject();
                            older.Remove("skip");
                            older.Remove("take");
                            request = Encoding.UTF8.GetBytes(older.ToJsonString());
                        }

                        byte[] answer;

                        if (message != null)
                        {
                            long id = (long)JsonNode.Parse(request)["id"];
                            var failure = new JsonObject
                            {
                                ["id"] = id,
                                ["ok"] = false,
                                ["error"] = message,
                            };
                            answer = Encoding.UTF8.GetBytes(failure.ToJsonString());
                        }
                        else
                        {
                            Write(upstream, request);
                            answer = Read(upstream);

                            if (answer == null)
                            {
                                return;
                            }

                            if (_olderBounds && op == "bounds")
                            {
                                JsonObject all = JsonNode.Parse(answer).AsObject();
                                all.Remove("total");
                                answer = Encoding.UTF8.GetBytes(all.ToJsonString());
                            }

                            if ((_strip || _without != null) && op == "hello")
                            {
                                JsonObject hello = JsonNode.Parse(answer).AsObject();
                                if (_strip)
                                {
                                    hello.Remove("features");
                                }
                                else if (hello["features"] is JsonArray words)
                                {
                                    foreach (JsonNode word in words.Where(w => (string)w == _without).ToList())
                                    {
                                        words.Remove(word);
                                    }
                                }

                                answer = Encoding.UTF8.GetBytes(hello.ToJsonString());
                            }
                        }

                        lock (_gate)
                        {
                            _answers.Add((op, answer.Length));
                        }

                        Write(server, answer);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException || ex is TimeoutException) { }
        }

        private static byte[] Read(Stream stream)
        {
            byte[] head = new byte[4];

            if (!ReadAll(stream, head))
            {
                return null;
            }

            byte[] body = new byte[head[0] | (head[1] << 8) | (head[2] << 16) | (head[3] << 24)];
            return ReadAll(stream, body) ? body : throw new IOException("A message ended inside.");
        }

        private static bool ReadAll(Stream stream, byte[] buffer)
        {
            int done = 0;

            while (done < buffer.Length)
            {
                int n = stream.Read(buffer, done, buffer.Length - done);

                if (n <= 0)
                {
                    return false;
                }

                done += n;
            }

            return true;
        }

        private static void Write(Stream stream, byte[] body)
        {
            stream.Write(
                new[]
                {
                    (byte)body.Length,
                    (byte)(body.Length >> 8),
                    (byte)(body.Length >> 16),
                    (byte)(body.Length >> 24),
                },
                0,
                4
            );
            stream.Write(body, 0, body.Length);
            stream.Flush();
        }

        public void Dispose()
        {
            _stop.Cancel();

            lock (_gate)
            {
                foreach (NamedPipeServerStream pipe in _open)
                {
                    try
                    {
                        pipe.Dispose();
                    }
                    catch (IOException) { }
                }
            }
        }
    }
}
