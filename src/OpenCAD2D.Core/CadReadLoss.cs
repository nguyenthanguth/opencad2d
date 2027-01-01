using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// What a read left out of a drawing, in the sentences the command line writes, from <see cref="DxfDatabase.Unread"/>.
    /// Made and disposed of round an edit, it also hears what a dynamic block reshaped meanwhile on this thread lost, which the
    /// library tells only to <see cref="GeometryHelperLog"/>. It is heard at <see cref="Trace"/>, where the default writer of
    /// the log and the app's both write; a host whose writer does not is told nothing.
    /// </summary>
    internal sealed class CadReadLoss : IDisposable
    {
        // What the library says of a dynamic block reshaped without the entities of its definition that are not read.
        private const string Reshape = "Entities of the DWG that are not read are not in the reshaped block "; // not translated: the library's own words, compared with

        // How Unread words a type that is not read, and the name it gives the data of the 3D solids.
        private const string NotReadYet = "its type is not read yet"; // not translated: the library's own words, compared with
        private const string DataStore = "ACDSDATA";

        [ThreadStatic]
        private static CadReadLoss _hearing;

        private readonly CadReadLoss _outer;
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

        /// <summary>
        /// The sentences of what reading a drawing lost; empty where it was read whole. Of the drawing opened itself the
        /// sentences say what saving over the file loses; of another one read into it, named by <paramref name="other"/>,
        /// they say only what could not be read.
        /// </summary>
        /// <param name="database">The drawing read.</param>
        /// <param name="other">The name of the other file, null for the drawing opened.</param>
        /// <returns>The sentences.</returns>
        public static IReadOnlyList<string> Sentences(DxfDatabase database, string other = null) =>
            Sentences(
                database.Unread.Select(u => (u.ObjectType, u.Reason)),
                database.BrokenObjects.Values.Sum(),
                other
            );

        /// <summary>
        /// The sentences for a drawing <c>Recover</c> read, whose broken objects the report lists as lost data, one for each
        /// handle, where the drawing opened counts them in <see cref="DxfDatabase.BrokenObjects"/>. A loss the report gives no
        /// handle, a section of a DWG that was passed over, counts as one more: a drawing with one lost object and one broken
        /// section reads "2 objects of this drawing could not be read (damaged 2)".
        /// </summary>
        /// <param name="database">The drawing recovered.</param>
        /// <param name="report">The report of the recovery.</param>
        /// <returns>The sentences.</returns>
        public static IReadOnlyList<string> Sentences(DxfDatabase database, DxfRepairReport report) =>
            Sentences(database.Unread.Select(u => (u.ObjectType, u.Reason)), Broken(report.Repairs));

        /// <summary>How many the lost data of a recovery comes to: one for each handle, and one for each loss with none.</summary>
        /// <param name="repairs">The repairs of the report.</param>
        /// <returns>The count.</returns>
        internal static int Broken(IEnumerable<DxfRepair> repairs)
        {
            var handles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int unnamed = 0;

            foreach (DxfRepair repair in repairs)
            {
                if (repair.Kind != DxfRepairKind.LostData || repair.ObjectType == DataStore)
                {
                    continue;
                }

                if (repair.Handle == null)
                {
                    unnamed++;
                }
                else
                {
                    handles.Add(repair.Handle);
                }
            }

            return handles.Count + unnamed;
        }

        /// <summary>The sentences for the entries of <see cref="DxfDatabase.Unread"/> and the count of broken objects.</summary>
        /// <param name="unread">The kind and the reason of each entry.</param>
        /// <param name="broken">How many objects were broken.</param>
        /// <param name="other">The name of the other file, null for the drawing opened.</param>
        /// <returns>The sentences.</returns>
        internal static IReadOnlyList<string> Sentences(
            IEnumerable<(string Type, string Reason)> unread,
            int broken,
            string other = null
        )
        {
            var types = new SortedDictionary<string, int>(StringComparer.Ordinal);
            bool solids = false;

            foreach ((string type, string reason) in unread)
            {
                if (type == DataStore)
                {
                    solids = true;
                }
                else if (reason.StartsWith(NotReadYet, StringComparison.Ordinal))
                {
                    string name = string.IsNullOrEmpty(type) ? CadTexts.Get("error.read-loss.unnamed") : type;
                    types.TryGetValue(name, out int held);
                    types[name] = held + 1;
                }
            }

            var said = new List<string>();
            int count = types.Values.Sum() + broken;
            string drawing = other ?? CadTexts.Get("cmd.read-loss.this-drawing");

            if (count > 0)
            {
                List<string> kinds = types
                    .Select(kind => kind.Key + " " + kind.Value.ToString(CultureInfo.InvariantCulture))
                    .ToList();

                if (broken > 0)
                {
                    kinds.Add(CadTexts.Format("cmd.read-loss.damaged", broken.ToString(CultureInfo.InvariantCulture)));
                }

                string listed = kinds.Count == 0 ? string.Empty : kinds.Aggregate((a, b) => CadTexts.Join(a, ", ", b));
                // The drawing holds the sentences (CadDocument.ReadLosses) for as long as it is open.
                said.Add(
                    CadTexts.Lasting(
                        other != null
                            ? CadTexts.Plural("error.read-loss.objects-of-could-not-be-read", count, drawing, listed)
                            : CadTexts.Plural("error.read-loss.objects-lost-on-save", count, drawing, listed)
                    )
                );
            }

            if (solids)
            {
                said.Add(
                    other == null
                        ? CadTexts.Get("error.read-loss.the-solids-of-this-drawing")
                        : CadTexts.Lasting(CadTexts.Format("error.read-loss.the-solids-of", other))
                );
            }

            return said;
        }

        private sealed class Listener : TraceListener
        {
            public override void Write(string message) { }

            public override void WriteLine(string message) { }

            public override void WriteLine(string message, string category)
            {
                if (category == GeometryHelperLog.TraceCategory && message != null)
                {
                    int reshape = message.IndexOf(Reshape, StringComparison.Ordinal);

                    if (reshape >= 0)
                    {
                        _hearing?.Add(message.Substring(reshape));
                    }
                }
            }
        }
    }
}
