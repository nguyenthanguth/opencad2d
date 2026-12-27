using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace OpenCAD2D
{
    /// <summary>
    /// Puts the definition of one block back as an older state of the drawing held it, into the drawing as it stands, for
    /// BCLOSE with Discard: AutoCAD 2021 takes back the block's definition alone, and the styles, layers and variables changed
    /// in the Block Editor stay.
    /// </summary>
    /// <remarks>
    /// Both drawings are the DXF text a step of undo keeps. The records of the block are its BLOCK_RECORD, its BLOCK, ENDBLK
    /// and entities and whatever they own (a 330 chain that leads to the block record), and the same of the anonymous blocks
    /// its dimensions and tables draw. Each is taken from the older text byte for byte, under the handle it had, and every
    /// other record from the newer one.
    /// </remarks>
    internal static class CadBlockRestore
    {
        // Variables a save writes anew, which tell no change the user made.
        private static readonly string[] Volatile =
        {
            "$HANDSEED",
            "$TDCREATE",
            "$TDUCREATE",
            "$TDUPDATE",
            "$TDUUPDATE",
            "$TDINDWG",
            "$TDUSRTIMER",
            "$EXTMIN",
            "$EXTMAX",
            "$VERSIONGUID",
        };

        private sealed class Record
        {
            public int Start;
            public int End;
            public string Section = string.Empty;
            public string Type = string.Empty;
            public string Handle;
            public string Owner;
            public string Name;

            // The BLOCK record its BLOCKS section holds it in; a drawing may write an entity there with no 330.
            public Record Within;

            // The block record the record belongs to, where it is one of those taken from the older drawing.
            public string Root;
        }

        /// <summary>
        /// The drawing as it stands with the block of a handle as the older one has it; null where nothing but that block
        /// differs between the two, so that the older drawing read back is the answer as it is.
        /// </summary>
        internal static byte[] Restore(byte[] now, byte[] then, string block)
        {
            List<Record> current = Read(now, out Dictionary<string, string> currentHeader);
            List<Record> older = Read(then, out Dictionary<string, string> olderHeader);

            var comparer = StringComparer.OrdinalIgnoreCase;
            var roots = new HashSet<string>(comparer) { block };

            // The anonymous blocks the older block draws its dimensions and tables with go back with it.
            Dictionary<string, string> olderBlocks = BlockRecords(older);
            Own(older, roots);

            foreach (string name in Drawn(older))
            {
                if (olderBlocks.TryGetValue(name, out string handle))
                {
                    roots.Add(handle);
                }
            }

            Own(older, roots);

            // Those made in the editor for what is taken back go with it.
            var both = new HashSet<string>(roots, comparer);
            Dictionary<string, string> currentBlocks = BlockRecords(current);
            Own(current, both);

            foreach (string name in Drawn(current))
            {
                if (currentBlocks.TryGetValue(name, out string handle) && !olderBlocks.ContainsKey(name))
                {
                    both.Add(handle);
                }
            }

            Own(current, both);

            bool same =
                SameHeader(currentHeader, olderHeader) && Rest(current, now).SequenceEqual(Rest(older, then), comparer);

            if (same)
            {
                return null;
            }

            var taken = new Dictionary<(string Section, string Root), List<Record>>();

            foreach (Record record in older.Where(r => r.Root != null))
            {
                var key = (record.Section, record.Root.ToUpperInvariant());

                if (!taken.TryGetValue(key, out List<Record> run))
                {
                    taken.Add(key, run = new List<Record>());
                }

                run.Add(record);
            }

            var written = new HashSet<(string, string)>();
            var result = new MemoryStream(now.Length + 4096);
            int copied = 0;
            string table = null;

            void CopyTo(int end)
            {
                result.Write(now, copied, end - copied);
                copied = end;
            }

            void Put((string Section, string Root) key)
            {
                if (written.Add(key) && taken.TryGetValue(key, out List<Record> run))
                {
                    foreach (Record record in run)
                    {
                        result.Write(then, record.Start, record.End - record.Start);
                    }
                }
            }

            foreach (Record record in current)
            {
                if (record.Root != null)
                {
                    CopyTo(record.Start);
                    Put((record.Section, record.Root.ToUpperInvariant()));
                    copied = record.End;
                    continue;
                }

                if (record.Type == "TABLE")
                {
                    table = record.Name;
                }

                // What the older drawing holds and this one no longer does ends its table or its section.
                bool endsBlocks = record.Type == "ENDTAB" && table == "BLOCK_RECORD";
                bool endsSection = record.Type == "ENDSEC" && record.Section != "TABLES";

                if (endsBlocks || endsSection)
                {
                    CopyTo(record.Start);

                    foreach (
                        var key in taken.Keys.Where(k => k.Section == record.Section).OrderBy(k => k.Root, comparer)
                    )
                    {
                        Put(key);
                    }

                    table = null;
                }
            }

            CopyTo(now.Length);
            return result.ToArray();
        }

        // Marks every record a chain of owners leads from to one of the block records, with that block record's handle.
        private static void Own(List<Record> records, HashSet<string> roots)
        {
            var owned = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> blocks = BlockRecords(records);

            foreach (Record record in records)
            {
                if (record.Owner == null && record.Within?.Name != null)
                {
                    blocks.TryGetValue(record.Within.Name, out record.Owner);
                }
            }

            foreach (Record record in records)
            {
                record.Root = null;

                if (record.Type == "BLOCK_RECORD" && record.Handle != null && roots.Contains(record.Handle))
                {
                    record.Root = record.Handle;
                    owned[record.Handle] = record.Handle;
                }
            }

            foreach (string root in roots)
            {
                owned[root] = root;
            }

            bool more = true;

            while (more)
            {
                more = false;

                foreach (Record record in records)
                {
                    if (record.Root == null && record.Owner != null && owned.TryGetValue(record.Owner, out string root))
                    {
                        record.Root = root;
                        more = true;

                        if (record.Handle != null)
                        {
                            owned[record.Handle] = root;
                        }
                    }
                }
            }
        }

        // The anonymous blocks the dimensions and tables among the records taken draw.
        private static IEnumerable<string> Drawn(List<Record> records) =>
            records
                .Where(r => r.Root != null && (r.Type == "DIMENSION" || r.Type == "ACAD_TABLE"))
                .Where(r => r.Name != null && r.Name.StartsWith("*", StringComparison.Ordinal))
                .Select(r => r.Name)
                .ToList();

        // The handle of each BLOCK_RECORD by its name.
        private static Dictionary<string, string> BlockRecords(List<Record> records)
        {
            var blocks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (Record record in records)
            {
                if (record.Type == "BLOCK_RECORD" && record.Handle != null && record.Name != null)
                {
                    blocks[record.Name] = record.Handle;
                }
            }

            return blocks;
        }

        // Every record that is not taken from the older drawing, as its bytes; the counts of the tables and the classes a
        // save registers left out.
        private static IEnumerable<string> Rest(List<Record> records, byte[] bytes)
        {
            Encoding raw = Encoding.GetEncoding(28591);
            return records
                .Where(r => r.Root == null && r.Type != "TABLE" && r.Section != "CLASSES")
                // The header is one record here: its variables are compared by name, those a save writes anew left out.
                .Where(r => r.Section != "THUMBNAILIMAGE" && r.Section != "HEADER")
                .Select(r => raw.GetString(bytes, r.Start, r.End - r.Start));
        }

        private static bool SameHeader(Dictionary<string, string> one, Dictionary<string, string> other) =>
            one
                .Keys.Union(other.Keys)
                .Where(name => !Volatile.Contains(name))
                .All(name => one.TryGetValue(name, out string a) && other.TryGetValue(name, out string b) && a == b);

        // The records of a DXF text, each from its group 0 to the next, and the values of its header's variables.
        private static List<Record> Read(byte[] bytes, out Dictionary<string, string> header)
        {
            Encoding raw = Encoding.GetEncoding(28591);
            var records = new List<Record>();
            var variables = new Dictionary<string, string>(StringComparer.Ordinal);
            header = variables;
            Record record = null;
            string section = string.Empty;
            string variable = null;
            Record block = null;
            int depth = 0;
            int at = 0;

            string Line()
            {
                int from = at;

                while (at < bytes.Length && bytes[at] != (byte)'\n')
                {
                    at++;
                }

                int to = at > from && bytes[at - 1] == (byte)'\r' ? at - 1 : at;
                at = Math.Min(at + 1, bytes.Length);
                return raw.GetString(bytes, from, to - from);
            }

            while (at < bytes.Length)
            {
                int start = at;
                string code = Line().Trim();
                string value = Line();

                if (code == "0")
                {
                    if (record != null)
                    {
                        record.End = start;
                    }

                    record = new Record
                    {
                        Start = start,
                        Type = value.Trim(),
                        Section = section,
                    };
                    records.Add(record);
                    depth = 0;
                    variable = null;

                    if (section == "BLOCKS" && record.Type == "BLOCK")
                    {
                        block = record;
                    }

                    record.Within = block;

                    if (record.Type == "ENDBLK")
                    {
                        block = null;
                    }

                    if (record.Type == "ENDSEC")
                    {
                        section = string.Empty;
                    }

                    continue;
                }

                if (record == null)
                {
                    continue;
                }

                if (record.Type == "SECTION" && code == "2" && section.Length == 0)
                {
                    section = value.Trim();
                    record.Section = section;
                    continue;
                }

                if (section == "HEADER")
                {
                    if (code == "9")
                    {
                        variable = value.Trim();
                        variables[variable] = string.Empty;
                    }
                    else if (variable != null)
                    {
                        variables[variable] += code + "\n" + value + "\n";
                    }

                    continue;
                }

                switch (code)
                {
                    case "102":
                        depth += value.StartsWith("{", StringComparison.Ordinal) ? 1 : -1;
                        break;
                    case "5" when record.Type != "DIMSTYLE" && record.Handle == null:
                    case "105" when record.Type == "DIMSTYLE":
                        record.Handle = value.Trim();
                        break;
                    case "330" when depth <= 0 && record.Owner == null:
                    case "320" when record.Type == "ACDSRECORD" && record.Owner == null:
                        record.Owner = value.Trim();
                        break;
                    case "2" when record.Name == null:
                        record.Name = value.Trim();
                        break;
                }
            }

            if (record != null)
            {
                record.End = bytes.Length;
            }

            return records;
        }
    }
}
