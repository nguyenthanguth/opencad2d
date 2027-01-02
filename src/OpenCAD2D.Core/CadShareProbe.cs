using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace OpenCAD2D
{
    /// <summary>
    /// Asks whether the server of a folder answers before anything looks into it: Windows gives up on a share that is gone
    /// after some 20 seconds, and a command, a menu or a dialog that looks into such a folder holds the window so long. A
    /// path on a share or a network drive is asked on a thread of its own, which the caller waits for once: half a second for
    /// a menu or a dialog, 3 seconds for a command that reads a file the user named. While the server has not answered, its
    /// folders count as absent and no second thread is started; a server found silent is waited for half a second only the
    /// next time. A server that has answered before is waited for half a second longer than it took then, 3 seconds at most:
    /// one that takes 600 milliseconds is left out of a menu the first time only. A local path is not asked.
    /// </summary>
    internal sealed class CadShareProbe
    {
        /// <summary>How long a menu or a dialog waits for a server the first time, in milliseconds.</summary>
        internal const int WindowWait = 500;

        /// <summary>How long a command that reads a file waits for a server the first time, in milliseconds.</summary>
        internal const int CommandWait = 3000;

        /// <summary>The probe of commands, menus and dialogs, which asks a server again 10 seconds after it answered.</summary>
        internal static readonly CadShareProbe Shared = new CadShareProbe(TimeSpan.FromSeconds(10));

        // Where what was found silent is noted for whoever answers a program's request, along the flow of that request.
        private static readonly AsyncLocal<ICollection<string>> Listener = new AsyncLocal<ICollection<string>>();

        private readonly Dictionary<string, Asked> _servers = new Dictionary<string, Asked>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly TimeSpan _keep;

        /// <summary>Makes a probe that keeps a server's answer for so long.</summary>
        /// <param name="keep">How long an answer stands; <see cref="TimeSpan.MaxValue"/> for as long as the probe lives.</param>
        internal CadShareProbe(TimeSpan keep)
        {
            _keep = keep;
        }

        /// <summary>
        /// Notes in a list, each sentence once, every server found silent from here until what is returned is disposed of,
        /// as "The server \\plans\drawings has not answered yet.": what a template, a font or a reference that was left
        /// out has to say to the program that asked.
        /// </summary>
        /// <param name="heard">The list the sentences are added to.</param>
        /// <returns>What ends the listening, the list listened with before heard again.</returns>
        internal static IDisposable Listen(ICollection<string> heard) => new Listening(heard);

        /// <summary>Gives the server a path lies on, null for a local one; a test names a slow one of its own.</summary>
        internal Func<string, string> ServerOf { get; set; } = NetworkRootOf;

        /// <summary>Whether a server answers, which may take some 20 seconds; a test answers slowly here.</summary>
        internal Func<string, bool> Reach { get; set; } = Directory.Exists;

        /// <summary>Gets whether a menu or a dialog may look into a folder or a file without the window being held: true for a local path.</summary>
        /// <param name="path">The path.</param>
        /// <returns>False while its server does not answer.</returns>
        internal bool Answers(string path) => Answers(path, WindowWait);

        /// <summary>As <see cref="Answers(string)"/>, waiting so long for a server asked for the first time.</summary>
        /// <param name="path">The path.</param>
        /// <param name="first">The wait, in milliseconds: <see cref="CommandWait"/> for a command that reads a file.</param>
        /// <returns>False while its server does not answer.</returns>
        internal bool Answers(string path, int first)
        {
            string server = string.IsNullOrEmpty(path) ? null : ServerOf(path);

            if (server == null)
            {
                return true;
            }

            Task<bool> asking;
            long wait = first;

            lock (_servers)
            {
                _servers.TryGetValue(server, out Asked asked);

                if (asked != null && !asked.Answer.IsCompleted)
                {
                    asking = asked.Answer;
                    wait = Math.Min(first, asked.Most) - asked.Waited.ElapsedMilliseconds;
                }
                else
                {
                    if (asked != null)
                    {
                        if (asked.Answer.Status == TaskStatus.RanToCompletion && asked.Answer.Result)
                        {
                            if (_keep == TimeSpan.MaxValue || asked.Since.Elapsed < _keep)
                            {
                                return true;
                            }

                            wait = Math.Max(first, Math.Min(CommandWait, WindowWait + asked.Took));
                        }
                        else
                        {
                            wait = Math.Min(first, WindowWait);
                        }
                    }

                    Func<string, bool> reach = Reach;

                    // Where the question before went unanswered, none of the callers of this one waits longer than a menu does.
                    bool silent =
                        asked != null && !(asked.Answer.Status == TaskStatus.RanToCompletion && asked.Answer.Result);
                    var made = new Asked { Waited = Stopwatch.StartNew(), Most = silent ? WindowWait : int.MaxValue };
                    made.Answer = asking = Task.Factory.StartNew(
                        () =>
                        {
                            var clock = Stopwatch.StartNew();
                            bool there = reach(server);
                            made.Took = clock.ElapsedMilliseconds;

                            // An answer stands from when it is given, however long the server took over it.
                            made.Since = Stopwatch.StartNew();
                            return there;
                        },
                        CancellationToken.None,
                        TaskCreationOptions.LongRunning,
                        TaskScheduler.Default
                    );
                    _servers[server] = made;
                }
            }

            try
            {
                // Answered at all: where the answer is that there is nothing, the caller's own look finds that at once.
                if (asking.Wait((int)Math.Max(0L, wait)))
                {
                    return true;
                }
            }
            catch (AggregateException)
            {
                // A look that failed is no answer.
            }

            Note(path);
            return false;
        }

        private void Note(string path)
        {
            ICollection<string> heard = Listener.Value;

            if (heard == null)
            {
                return;
            }

            string sentence = NotAnswered(path);

            lock (heard)
            {
                if (!heard.Contains(sentence))
                {
                    heard.Add(sentence);
                }
            }
        }

        /// <summary>
        /// Gets what to say of the first of some paths whose server does not answer, as "The server \\plans\drawings has not
        /// answered yet."; null where every one answers.
        /// </summary>
        /// <param name="paths">The files and folders; a null one is passed over.</param>
        /// <returns>The sentence, or null.</returns>
        internal string Silence(params string[] paths)
        {
            foreach (string path in paths)
            {
                if (!Answers(path, CommandWait))
                {
                    return NotAnswered(path);
                }
            }

            return null;
        }

        /// <summary>
        /// Gets whether a file is there, its server asked first: false while the server does not answer, and at once for a
        /// local path, which is only looked for.
        /// </summary>
        /// <param name="path">The file; false for null.</param>
        /// <returns>Whether it is there.</returns>
        internal bool FileExists(string path) => Answers(path, CommandWait) && File.Exists(path);

        /// <summary>Refuses, as a file that cannot be read, a path whose server does not answer.</summary>
        /// <param name="path">The path.</param>
        /// <exception cref="IOException">Thrown while the server does not answer, saying so.</exception>
        internal void Demand(string path)
        {
            string silent = Silence(path);

            if (silent != null)
            {
                throw new IOException(silent);
            }
        }

        /// <summary>Gets what to say of a path on a server that has not answered.</summary>
        /// <param name="path">The path, on a share or a network drive.</param>
        /// <returns>The sentence, as "The server \\plans\drawings has not answered yet."</returns>
        internal string NotAnswered(string path) =>
            CadTexts.Format("cmd.share-probe.the-server-has-not-answered-yet", ServerOf(path).TrimEnd('\\'));

        // The root of a path on a share (\\server\share) or on a network drive; null for any other.
        private static string NetworkRootOf(string path)
        {
            try
            {
                string root = Path.GetPathRoot(path);

                return
                    string.IsNullOrEmpty(root)
                    || (
                        !root.StartsWith(@"\\", StringComparison.Ordinal)
                        && new DriveInfo(root).DriveType != DriveType.Network
                    )
                    ? null
                    : root;
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is IOException)
            {
                return null;
            }
        }

        private sealed class Listening : IDisposable
        {
            private readonly ICollection<string> _before = Listener.Value;

            public Listening(ICollection<string> heard) => Listener.Value = heard;

            public void Dispose() => Listener.Value = _before;
        }

        // Since and Took are written by the asking thread before the answer is complete, and read only after it is.
        private sealed class Asked
        {
            public Task<bool> Answer { get; set; }

            public Stopwatch Waited { get; set; }

            public int Most { get; set; }

            public Stopwatch Since { get; set; }

            public long Took { get; set; }
        }
    }
}
