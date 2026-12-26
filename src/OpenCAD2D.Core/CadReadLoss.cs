using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// What the DWG reader left out of the one file read between making this and disposing of it, on this thread, in the
    /// sentences the command line writes. The reader tells it only to <see cref="GeometryHelperLog"/>, on the thread that
    /// reads, before it returns, so what a thread hears is of its own file, however many are read at once. It is heard at
    /// <see cref="Trace"/>, where the default writer of the log and the app's both write; a host whose writer does not is
    /// told nothing.
    /// </summary>
    internal sealed class CadReadLoss : IDisposable
    {
        private const string Broken = "DwgReader: ";
        private const string BrokenEnd = " broken objects were left out";
        private const string Types = "DwgReader: types that are not read yet were left out:";
        private const string LeftOut = " left out";
        private const string DataStore = "DwgReader: the data store of the ACIS data was left out";

        // What the library says of a dynamic block reshaped without the entities of its definition that are not read.
        private const string Reshape = "Entities of the DWG that are not read are not in the reshaped block ";

        [ThreadStatic]
        private static CadReadLoss _hearing;

        private readonly CadReadLoss _outer;
        private readonly List<string> _types = new List<string>();
        private int _count;
        private int _broken;
        private bool _solids;
        private readonly List<string> _others = new List<string>();
        private readonly List<string> _reshaped = new List<string>();

        static CadReadLoss() => Trace.Listeners.Add(new Listener());

        public CadReadLoss()
        {
            _outer = _hearing;
            _hearing = this;
        }

        /// <summary>
        /// What was said of dynamic blocks reshaped meanwhile without entities that are not read, each sentence once: a
        /// MESH in the block "Door".
        /// </summary>
        public IReadOnlyList<string> Reshaped => _reshaped;

        public void Dispose()
        {
            _hearing = _outer;

            // What an edit's own listening heard is heard by the one around it too, as an answer to a program is.
            foreach (string line in _reshaped)
            {
                _outer?.Add(line);
            }
        }

        private void Add(string reshaped)
        {
            if (!_reshaped.Contains(reshaped))
            {
                _reshaped.Add(reshaped);
            }
        }

        /// <summary>The sentences of what was lost; empty where the file was read whole.</summary>
        public IReadOnlyList<string> Sentences()
        {
            var said = new List<string>();
            int count = _count + _broken;

            if (count > 0)
            {
                var kinds = new List<string>(_types);

                if (_broken > 0)
                {
                    kinds.Add("damaged " + _broken.ToString(CultureInfo.InvariantCulture));
                }

                said.Add(
                    count.ToString(CultureInfo.InvariantCulture)
                        + (count == 1 ? " object" : " objects")
                        + " of this drawing could not be read ("
                        + string.Join(", ", kinds)
                        + "). Saving the drawing over the file loses "
                        + (count == 1 ? "it." : "them.")
                );
            }

            if (_solids)
            {
                said.Add(
                    "The data of this drawing's 3D solids could not be read. Saving the drawing over the file loses it."
                );
            }

            foreach (string other in _others)
            {
                said.Add(other.TrimEnd('.') + ". Saving the drawing over the file loses it.");
            }

            return said;
        }

        private void Hear(string line)
        {
            int reshape = line.IndexOf(Reshape, StringComparison.Ordinal);

            if (reshape >= 0)
            {
                Add(line.Substring(reshape));
                return;
            }

            int types = line.IndexOf(Types, StringComparison.Ordinal);

            if (types >= 0)
            {
                // " NAME count" for each type, a name with spaces in it among them.
                bool told = false;

                foreach (Match pair in Regex.Matches(line.Substring(types + Types.Length), @"(.+?) (\d+)(?= |$)"))
                {
                    if (
                        int.TryParse(
                            pair.Groups[2].Value,
                            NumberStyles.None,
                            CultureInfo.InvariantCulture,
                            out int count
                        )
                    )
                    {
                        string name = pair.Groups[1].Value.Trim();
                        _types.Add((name.Length == 0 ? "unnamed" : name) + " " + pair.Groups[2].Value);
                        _count += count;
                        told = true;
                    }
                }

                if (told)
                {
                    return;
                }
            }

            if (line.IndexOf(DataStore, StringComparison.Ordinal) >= 0)
            {
                _solids = true;
                return;
            }

            int end = line.IndexOf(BrokenEnd, StringComparison.Ordinal);
            int start = line.IndexOf(Broken, StringComparison.Ordinal);

            if (
                start >= 0
                && end > start
                && int.TryParse(
                    line.Substring(start + Broken.Length, end - start - Broken.Length),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int broken
                )
            )
            {
                _broken += broken;
            }
            else if (start >= 0 && line.IndexOf(LeftOut, StringComparison.Ordinal) > start)
            {
                // A loss worded in a way not known here is given as the reader words it.
                _others.Add(line.Substring(start + Broken.Length));
            }
        }

        private sealed class Listener : TraceListener
        {
            public override void Write(string message) { }

            public override void WriteLine(string message) { }

            public override void WriteLine(string message, string category)
            {
                if (category == GeometryHelperLog.TraceCategory && message != null)
                {
                    _hearing?.Hear(message);
                }
            }
        }
    }
}
