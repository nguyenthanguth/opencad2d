using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Asks whether the server of a folder answers before the window looks into it: Windows gives up on a share that is gone
    /// after some 20 seconds, and a menu or a dialog that looks into such a folder holds the window so long. A path on a
    /// share or a network drive is asked on a thread of its own, which the window waits half a second for, once; while the
    /// server has not answered, its folders count as absent and no second thread is started. A local path is not asked.
    /// </summary>
    internal sealed class CadShareProbe
    {
        /// <summary>The probe of the menus and dialogs, which asks a server again 10 seconds after it answered.</summary>
        internal static readonly CadShareProbe Shared = new CadShareProbe(TimeSpan.FromSeconds(10));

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

        /// <summary>Gives the server a path lies on, null for a local one; a test names a slow one of its own.</summary>
        internal Func<string, string> ServerOf { get; set; } = NetworkRootOf;

        /// <summary>Whether a server answers, which may take some 20 seconds; a test answers slowly here.</summary>
        internal Func<string, bool> Reach { get; set; } = Directory.Exists;

        /// <summary>Gets whether a folder or a file may be looked into without the window being held: true for a local path.</summary>
        /// <param name="path">The path.</param>
        /// <returns>False while its server does not answer.</returns>
        internal bool Answers(string path)
        {
            string server = string.IsNullOrEmpty(path) ? null : ServerOf(path);

            if (server == null)
            {
                return true;
            }

            Task<bool> asking;

            lock (_servers)
            {
                if (_servers.TryGetValue(server, out Asked asked))
                {
                    if (!asked.Answer.IsCompleted)
                    {
                        return false;
                    }

                    if (asked.Answer.Status == TaskStatus.RanToCompletion && asked.Answer.Result)
                    {
                        if (_keep == TimeSpan.MaxValue || asked.Since.Elapsed < _keep)
                        {
                            return true;
                        }
                    }
                }

                Func<string, bool> reach = Reach;
                var since = new Stopwatch();
                asking = Task.Factory.StartNew(
                    () =>
                    {
                        bool there = reach(server);

                        // An answer stands from when it is given, however long the server took over it.
                        since.Restart();
                        return there;
                    },
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default
                );
                _servers[server] = new Asked(asking, since);
            }

            try
            {
                return asking.Wait(500) && asking.Result;
            }
            catch (AggregateException)
            {
                return false;
            }
        }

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
            catch (ArgumentException)
            {
                return null;
            }
        }

        private sealed class Asked
        {
            public Asked(Task<bool> answer, Stopwatch since)
            {
                Answer = answer;
                Since = since;
            }

            public Task<bool> Answer { get; }

            public Stopwatch Since { get; }
        }
    }
}
