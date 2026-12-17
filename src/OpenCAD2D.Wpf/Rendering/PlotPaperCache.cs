using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The sheets each printer listed, kept for as long as the process runs: a driver is asked for the margins of each of its
    /// sheets one by one, which takes 0.51 seconds for "Microsoft Print to PDF" and less for a printer with fewer
    /// sheets, and the Plot dialog, PUBLISH and -PLOT each asked again. A printer is asked once, when its sheets are first
    /// wanted; a printer that is no longer listed, or whose port has changed, is forgotten, <see cref="Forget"/> forgets one and
    /// <see cref="Clear"/> all.
    /// </summary>
    internal sealed class PlotPaperCache
    {
        private readonly Dictionary<string, Entry> _printers = new Dictionary<string, Entry>(
            StringComparer.OrdinalIgnoreCase
        );

        private sealed class Entry
        {
            public string Port;
            public IReadOnlyList<CadPaper> Papers;
        }

        /// <summary>
        /// The sheets of a printer: those kept where it was asked before on the same port, else those <paramref name="read"/>
        /// gives, which are kept when it gives some. A printer that listed none, or could not be read, is asked again at the
        /// next call.
        /// </summary>
        /// <param name="name">The name Windows gives the printer.</param>
        /// <param name="port">The port it prints to; a printer moved to another port is asked again.</param>
        /// <param name="read">Asks the driver; null for a list when it cannot say.</param>
        /// <returns>The sheets; empty where there are none.</returns>
        internal IReadOnlyList<CadPaper> Get(string name, string port, Func<IReadOnlyList<CadPaper>> read)
        {
            lock (_printers)
            {
                if (
                    _printers.TryGetValue(name, out Entry kept)
                    && string.Equals(kept.Port, port, StringComparison.Ordinal)
                )
                {
                    return kept.Papers;
                }
            }

            IReadOnlyList<CadPaper> papers = read();

            if (papers == null)
            {
                return Array.Empty<CadPaper>();
            }

            var listed = new ReadOnlyCollection<CadPaper>(new List<CadPaper>(papers));

            if (listed.Count > 0)
            {
                lock (_printers)
                {
                    _printers[name] = new Entry { Port = port, Papers = listed };
                }
            }

            return listed;
        }

        /// <summary>Forgets the printers that are not in the list given: they were removed from Windows.</summary>
        /// <param name="names">The names of the printers Windows lists now.</param>
        internal void Keep(IEnumerable<string> names)
        {
            var present = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);

            lock (_printers)
            {
                var gone = new List<string>();

                foreach (string name in _printers.Keys)
                {
                    if (!present.Contains(name))
                    {
                        gone.Add(name);
                    }
                }

                foreach (string name in gone)
                {
                    _printers.Remove(name);
                }
            }
        }

        /// <summary>Forgets one printer, so that its driver is asked again when its sheets are next wanted.</summary>
        /// <param name="name">The name Windows gives the printer.</param>
        internal void Forget(string name)
        {
            lock (_printers)
            {
                _printers.Remove(name);
            }
        }

        /// <summary>Forgets every printer, so that each is asked again when its sheets are wanted.</summary>
        internal void Clear()
        {
            lock (_printers)
            {
                _printers.Clear();
            }
        }
    }
}
