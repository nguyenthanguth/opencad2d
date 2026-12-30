using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>The handles AutoCAD gives the entities of a drawing that writes none, on opening it.</summary>
    public sealed partial class CadDocument
    {
        // The records of the ENTITIES and BLOCKS sections that are not entities, given no handle here.
        private static readonly HashSet<string> NotEntities = new HashSet<string>(StringComparer.Ordinal)
        {
            "SECTION",
            "ENDSEC",
            "BLOCK",
            "ENDBLK",
            "EOF",
        };

        /// <summary>
        /// Gives each entity of a drawing that writes no handles, as one of R12 written by hand with neither header nor tables,
        /// a handle of its own, as AutoCAD gives one to each on opening such a file: the next above every handle of the file,
        /// in the order of the file, with <c>$HANDSEED</c> above them and, in a drawing of R12, <c>$HANDLING</c> 1, so that an
        /// entity added later is given one too. The document picks, snaps and edits by handle, and an undo reads the drawing
        /// back from its saved bytes, so the handles must be written to hold across it; the drawing is read anew with them,
        /// and saved with them, as AutoCAD saves it. A drawing that writes handles is given back as it is. Stopped by
        /// <paramref name="stop"/> at once, the drawing left behind.
        /// </summary>
        private static DxfDatabase WithHandles(DxfDatabase database, CancellationToken stop = default)
        {
            if (database.File.IsDetached || database.File.WritesHandles)
            {
                return database;
            }

            return AddHandles(database, stop);
        }

        /// <summary>
        /// What makes a drawing, or a document of one, just read, stopped at once. Some of its steps, as a drawing of R12
        /// brought to the current version, the text split into its lines where handles are added or the lists of the document
        /// made of 500 000 lines, take longer than an Esc may wait: where the reading can be stopped they are waited for on a
        /// thread of their own, which a stop leaves to end by itself. The drawing is this read's alone.
        /// </summary>
        internal static T StoppedAtOnce<T>(Func<T> make, CancellationToken stop)
        {
            if (!stop.CanBeCanceled)
            {
                return make();
            }

            Task<T> making = Task.Run(make, stop);

            try
            {
                making.Wait(stop);
            }
            catch (AggregateException)
            {
                // Thrown again below as it was.
            }

            return making.GetAwaiter().GetResult();
        }

        private static DxfDatabase AddHandles(DxfDatabase database, CancellationToken stop)
        {
            var raw = new MemoryStream();
            // The drawing as it is: a save would put in what AutoCAD needs, which opening a drawing does not.
            database.SaveState(raw, stop);
            stop.ThrowIfCancellationRequested();
            Encoding latin = Encoding.GetEncoding(28591);
            string text = latin.GetString(raw.GetBuffer(), 0, (int)raw.Length);
            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            string[] lines = text.Split('\n');
            var wanting = new List<int>();
            var used = new HashSet<ulong>();
            ulong top = 0;
            string section = null;
            string version = null;
            int header = -1;
            int handling = -1;
            int seed = -1;
            int record = -1;
            bool owned = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if ((i & 0xFFFF) == 0)
                {
                    stop.ThrowIfCancellationRequested();
                }

                string code = lines[i].Trim();
                string value = lines[i + 1].Trim();

                if (code == "0")
                {
                    if (record >= 0 && !owned)
                    {
                        wanting.Add(record);
                    }

                    record =
                        section != null
                        && (section == "ENTITIES" || section == "BLOCKS")
                        && !NotEntities.Contains(value)
                            ? i
                            : -1;
                    owned = false;

                    if (value == "ENDSEC")
                    {
                        section = null;
                    }
                }
                else if (code == "2" && section == null && i >= 2 && lines[i - 1].Trim() == "SECTION")
                {
                    section = value;
                    header = value == "HEADER" ? i : header;
                }
                else if (code == "9" && section == "HEADER")
                {
                    handling = value == "$HANDLING" ? i : handling;
                    seed = value == "$HANDSEED" ? i : seed;
                    version = value == "$ACADVER" && i + 3 < lines.Length ? lines[i + 3].Trim() : version;
                }
                else if (code == "5" || code == "105")
                {
                    owned = true;

                    if (ulong.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong handle))
                    {
                        used.Add(handle);

                        if (handle > top)
                        {
                            top = handle;
                        }
                    }
                }
            }

            bool r12 = version == null || string.CompareOrdinal(version, "AC1012") < 0;

            // A drawing with no entity and no $HANDSEED is given one too: what is drawn in it later would have no handle.
            if (wanting.Count == 0 && !r12 && seed >= 0)
            {
                return database;
            }

            // Each line, a handle put after the type of each entity that has none; the header's handles before the first line.
            ulong[] assigned = AllocateHandles(wanting.Count, top, used, out ulong nextHandle);
            string next = nextHandle.ToString("X", CultureInfo.InvariantCulture);
            var made = new StringBuilder(text.Length + wanting.Count * 16 + 128);
            int at = 0;

            if (header < 0)
            {
                made.Append(
                        string.Join(
                            newline,
                            "  0",
                            "SECTION",
                            "  2",
                            "HEADER",
                            "  9",
                            "$HANDLING",
                            " 70",
                            "     1",
                            "  9",
                            "$HANDSEED",
                            "  5",
                            next,
                            "  0",
                            "ENDSEC"
                        )
                    )
                    .Append(newline);
            }

            for (int i = 0; i < lines.Length; i++)
            {
                if ((i & 0xFFFF) == 0)
                {
                    stop.ThrowIfCancellationRequested();
                }

                made.Append(lines[i]);

                if (i < lines.Length - 1)
                {
                    made.Append('\n');
                }

                if (at < wanting.Count && wanting[at] + 1 == i)
                {
                    made.Append("  5")
                        .Append(newline)
                        .Append(assigned[at].ToString("X", CultureInfo.InvariantCulture))
                        .Append(newline);
                    at++;
                }
                else if (header >= 0 && i == header + 1 && (seed < 0 || (r12 && handling < 0)))
                {
                    if (seed < 0)
                    {
                        made.Append("  9")
                            .Append(newline)
                            .Append("$HANDSEED")
                            .Append(newline)
                            .Append("  5")
                            .Append(newline)
                            .Append(next)
                            .Append(newline);
                    }

                    if (r12 && handling < 0)
                    {
                        made.Append("  9")
                            .Append(newline)
                            .Append("$HANDLING")
                            .Append(newline)
                            .Append(" 70")
                            .Append(newline)
                            .Append("     1")
                            .Append(newline);
                    }
                }
                else if (i == seed + 3 && seed >= 0)
                {
                    // The value of $HANDSEED is the line after its group code: written again as the next handle.
                    int trail = i < lines.Length - 1 ? 1 : 0;
                    made.Length -= lines[i].Length + trail;
                    made.Append(next);

                    if (trail > 0)
                    {
                        made.Append(lines[i].EndsWith("\r", StringComparison.Ordinal) ? "\r\n" : "\n");
                    }
                }
                else if (r12 && i == handling + 3 && handling >= 0)
                {
                    int trail = i < lines.Length - 1 ? 1 : 0;
                    made.Length -= lines[i].Length + trail;
                    made.Append("     1");

                    if (trail > 0)
                    {
                        made.Append(lines[i].EndsWith("\r", StringComparison.Ordinal) ? "\r\n" : "\n");
                    }
                }
            }

            stop.ThrowIfCancellationRequested();
            byte[] bytes = latin.GetBytes(made.ToString());
            DxfDatabase read = DxfDatabase.OpenState(bytes, bytes.Length, stop);

            // The drawing is of the file it was read from: an external reference beside it is looked for there.
            read.Filename = database.Filename;
            return read;
        }

        private static ulong[] AllocateHandles(int count, ulong top, HashSet<ulong> used, out ulong nextHandle)
        {
            var assigned = new ulong[count];

            if (ulong.MaxValue - top > (ulong)count)
            {
                for (int k = 0; k < count; k++)
                {
                    assigned[k] = top + (ulong)k + 1;
                }

                nextHandle = top + (ulong)count + 1;
                return assigned;
            }

            // Overflow fallback when the drawing already holds handles at the top of the 64-bit range.
            ulong candidate = 1;

            for (int k = 0; k < count; k++)
            {
                while (used.Contains(candidate))
                {
                    candidate++;
                }

                assigned[k] = candidate;
                used.Add(candidate);
                candidate++;
            }

            while (used.Contains(candidate))
            {
                candidate++;
            }

            nextHandle = candidate;
            return assigned;
        }
    }
}
