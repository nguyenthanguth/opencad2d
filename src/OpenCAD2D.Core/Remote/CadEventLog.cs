using System;
using System.Collections.Generic;

namespace OpenCAD2D
{
    /// <summary>
    /// One entry of the event log: what happened in the app, in which drawing, when, and a few words about it. Which of the
    /// words are filled depends on the kind: a command event has <see cref="Command"/>, a variable event <see cref="Variable"/>,
    /// an object event <see cref="Handle"/> with either <see cref="Entity"/> (the DXF name, <c>LINE</c>) or <see cref="Table"/> and
    /// <see cref="Name"/> (a layer record) and, for an entity inside a block definition, <see cref="Block"/>.
    /// </summary>
    internal sealed class CadLoggedEvent
    {
        /// <summary>Gets or sets the number the log gave it: 1 for the first event ever logged, then one more each; set by <see cref="CadEventLog.Add"/>.</summary>
        public long Sequence { get; set; }

        /// <summary>Gets or sets the time the log took it in, in UTC; set by <see cref="CadEventLog.Add"/>.</summary>
        public DateTime Time { get; set; }

        /// <summary>Gets or sets the kind, one of <see cref="CadEventKinds"/>.</summary>
        public string Kind { get; set; }

        /// <summary>Gets or sets the title of the drawing it happened in (<c>A-101.dwg</c>); empty where it belongs to the app (<c>beginQuit</c>).</summary>
        public string Document { get; set; }

        /// <summary>Gets or sets the drawing's file, as the <c>documents</c> request gives it: the full path where it has one, otherwise empty (as <see cref="Document"/>, empty for <c>beginQuit</c>).</summary>
        public string Path { get; set; }

        /// <summary>Gets or sets the command's name, in capitals; for the command events.</summary>
        public string Command { get; set; }

        /// <summary>Gets or sets the name of the system variable; for <c>systemVariableChanged</c>.</summary>
        public string Variable { get; set; }

        /// <summary>Gets or sets the handle of the object; for the object events.</summary>
        public string Handle { get; set; }

        /// <summary>
        /// Gets or sets the DXF name of the entity (<c>LINE</c>); for an object event about an entity of a space or of a block definition,
        /// and null where the entity is no longer there to read (an erase by U, an entity taken out of a block definition) or for a table record.
        /// </summary>
        public string Entity { get; set; }

        /// <summary>Gets or sets the table a record belongs to (<c>LAYER</c>); for an object event about a table record.</summary>
        public string Table { get; set; }

        /// <summary>Gets or sets the name of the table record; for an object event about a table record.</summary>
        public string Name { get; set; }

        /// <summary>Gets or sets the name of the block definition the entity is inside; for an object event about such an entity.</summary>
        public string Block { get; set; }

        /// <summary>Gets or sets what changed the drawing (<c>edit</c>, <c>undo</c>, <c>redo</c>, <c>rollback</c>); for the object events.</summary>
        public string Cause { get; set; }

        /// <summary>Gets or sets whether the object was erased (true) or brought back (false); for <c>objectErased</c>.</summary>
        public bool? Erased { get; set; }

        /// <summary>Gets or sets the file's full path; for the save events and for <c>documentDestroyed</c>.</summary>
        public string File { get; set; }

        /// <summary>Gets or sets the first line of the form of AutoLISP, cut at <see cref="CadEventLog.MostTextLength"/> characters; for <c>lispWillStart</c>.</summary>
        public string Text { get; set; }
    }

    /// <summary>
    /// A ring of the app's recent events with a number for each, as the last of them is read by a program that polls: it keeps the
    /// newest <see cref="Capacity"/> and counts every one it was ever given, so that a reader that holds the number of the last it
    /// saw gets exactly the ones after it, and is told where the ring went round and some were lost. Every member may be called
    /// from any thread.
    /// </summary>
    internal sealed class CadEventLog
    {
        /// <summary>How many events the app's log keeps.</summary>
        public const int DefaultCapacity = 10000;

        /// <summary>The longest line of AutoLISP an entry keeps.</summary>
        public const int MostTextLength = 200;

        private readonly object _gate = new object();
        private readonly CadLoggedEvent[] _ring;
        private long _last;

        /// <summary>Makes an empty log.</summary>
        /// <param name="capacity">How many events it keeps: 1 or more.</param>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the capacity is below 1.</exception>
        public CadEventLog(int capacity = DefaultCapacity)
        {
            if (capacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "The log keeps 1 event or more.");
            }

            _ring = new CadLoggedEvent[capacity];
        }

        /// <summary>Gets how many events the log keeps before it drops the oldest.</summary>
        public int Capacity => _ring.Length;

        /// <summary>Gets the number of the last event taken in, 0 where none was.</summary>
        public long Last
        {
            get
            {
                lock (_gate)
                {
                    return _last;
                }
            }
        }

        /// <summary>Takes an event in: it is given the next number and the time now, and the oldest event is dropped where the ring is full.</summary>
        /// <param name="entry">The event, whose <see cref="CadLoggedEvent.Sequence"/> and <see cref="CadLoggedEvent.Time"/> are set here.</param>
        /// <returns>The number it was given.</returns>
        public long Add(CadLoggedEvent entry)
        {
            lock (_gate)
            {
                entry.Sequence = ++_last;
                entry.Time = DateTime.UtcNow;
                _ring[(int)((entry.Sequence - 1) % _ring.Length)] = entry;
                return entry.Sequence;
            }
        }

        /// <summary>
        /// Reads the events after a number, oldest first, with the number to ask from next time. A reader that asked for events
        /// the ring has dropped (it went round since its last look) is given the oldest kept and told so; so is one that is ahead of
        /// the log (the app was started again since it looked), which is given them all.
        /// </summary>
        /// <param name="since">The number of the last event the reader has seen, 0 for none.</param>
        /// <param name="max">The most events to give: 1 or more.</param>
        /// <param name="kinds">The kinds wanted, or null for every kind; an event of another kind is passed over and counted as seen.</param>
        /// <param name="dropped">True where events after <paramref name="since"/> were lost, or <paramref name="since"/> is past the last event.</param>
        /// <param name="next">The number to ask from next time: that of the last event given where <paramref name="max"/> was reached, otherwise the last event of the log.</param>
        /// <returns>The events, in the order of their numbers.</returns>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="since"/> is below 0 or <paramref name="max"/> is below 1.</exception>
        public IReadOnlyList<CadLoggedEvent> Read(
            long since,
            int max,
            ISet<string> kinds,
            out bool dropped,
            out long next
        )
        {
            if (since < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(since), "since is 0 or more.");
            }

            if (max < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(max), "max is 1 or more.");
            }

            var events = new List<CadLoggedEvent>();

            lock (_gate)
            {
                long oldest = Math.Max(1, _last - _ring.Length + 1);
                long first = since + 1;
                dropped = false;

                if (since > _last)
                {
                    dropped = true;
                    first = oldest;
                }
                else if (first < oldest)
                {
                    dropped = true;
                    first = oldest;
                }

                next = _last;

                for (long number = first; number <= _last; number++)
                {
                    CadLoggedEvent entry = _ring[(int)((number - 1) % _ring.Length)];

                    if (kinds != null && !kinds.Contains(entry.Kind))
                    {
                        continue;
                    }

                    events.Add(entry);

                    if (events.Count == max)
                    {
                        next = number;
                        break;
                    }
                }
            }

            return events;
        }
    }
}
