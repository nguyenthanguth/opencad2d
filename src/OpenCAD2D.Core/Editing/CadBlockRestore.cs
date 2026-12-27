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
    /// other record from the newer one. What those records name or point at and the newer drawing no longer holds, as a layer or
    /// a block purged in the editor, is taken too; what it holds under another name, as a layer renamed there, is named anew in
    /// them: a line on layer LX renamed LY goes back on LY.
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
        /// differs between the two, so that the older drawing read back is the answer as it is. Null too where the older drawing
        /// had a block named <paramref name="taking"/> and this one has not, the name BSAVEAS saves to: the older drawing is then
        /// read back whole, and the name is refused as one the drawing has.
        /// </summary>
        internal static byte[] Restore(byte[] now, byte[] then, string block, string taking = null)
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
                // A name the older drawing has goes too where its block is taken back under another handle.
                if (
                    currentBlocks.TryGetValue(name, out string handle)
                    && (
                        !olderBlocks.TryGetValue(name, out string was)
                        || (roots.Contains(was) && !both.Contains(handle))
                    )
                )
                {
                    both.Add(handle);
                }
            }

            Own(current, both);

            if (taking != null && olderBlocks.ContainsKey(taking) && !currentBlocks.ContainsKey(taking))
            {
                return null;
            }

            bool same = SameHeader(currentHeader, olderHeader) && SameRest(current, now, older, then);

            if (same)
            {
                return null;
            }

            var missing = new Missing(current, now, older, then, roots);
            missing.Follow();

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
                        missing.Write(result, record);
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

                // A group of the block's objects goes back with them.
                if (record.Type == "GROUP" && record.Root == null)
                {
                    CopyTo(record.Start);
                    missing.WriteGroup(result, record);
                    copied = record.End;
                    continue;
                }

                // An entry for what comes back into a dictionary that lost it.
                if (record.Handle != null && missing.Entries.TryGetValue(record.Handle, out List<string> entries))
                {
                    CopyTo(record.End);
                    byte[] added = Encoding.GetEncoding(28591).GetBytes(string.Concat(entries));
                    result.Write(added, 0, added.Length);
                    continue;
                }

                if (record.Type == "ENDTAB" || (record.Type == "ENDSEC" && record.Section == "OBJECTS"))
                {
                    CopyTo(record.Start);

                    foreach (Record back in missing.Alone(record.Type == "ENDTAB" ? table : "OBJECTS"))
                    {
                        missing.Write(result, back);
                    }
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

        // What the records taken name or point at, and what became of it in the drawing as it stands: still there, renamed, made
        // anew under its name, or gone, and then taken from the older drawing as well.
        private sealed class Missing
        {
            private readonly List<Record> _older;
            private readonly byte[] _then;
            private readonly byte[] _now;

            // The handles of the objects of the block as the drawing stands, and as it was.
            private readonly HashSet<string> _removed;
            private readonly HashSet<string> _back;
            private readonly HashSet<string> _roots;
            private readonly Dictionary<string, Record> _olderByHandle;
            private readonly Dictionary<string, Record> _currentByHandle;
            private readonly Dictionary<(string Table, string Name), Record> _olderByName;
            private readonly Dictionary<(string Table, string Name), Record> _currentByName;

            // The names and the handles to write anew in what is taken.
            private readonly Dictionary<(string Table, string Name), string> _renamed =
                new Dictionary<(string, string), string>();
            private readonly Dictionary<string, string> _handles = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase
            );

            // The records of no block taken, in the order found.
            private readonly List<Record> _alone = new List<Record>();
            private readonly List<Record> _queue = new List<Record>();
            private readonly HashSet<Record> _seen = new HashSet<Record>();

            public Missing(List<Record> current, byte[] now, List<Record> older, byte[] then, HashSet<string> roots)
            {
                _older = older;
                _then = then;
                _now = now;
                _roots = roots;
                _olderByHandle = ByHandle(older);
                _currentByHandle = ByHandle(current);
                _olderByName = ByName(older);
                _currentByName = ByName(current);
                _removed = Rooted(current);
                _back = Rooted(older);
            }

            private static HashSet<string> Rooted(List<Record> records) =>
                new HashSet<string>(
                    records.Where(r => r.Root != null && r.Handle != null).Select(r => r.Handle),
                    StringComparer.OrdinalIgnoreCase
                );

            // Whether a group of the older drawing holds an object taken back.
            private bool Holds(Record group) =>
                Pairs(_then, group).Any(p => p.Code == "340" && _back.Contains(p.Value));

            // A group as the drawing stands, written as it was where it held objects of the block, else without what was made
            // in the editor and goes with the block.
            public void WriteGroup(Stream result, Record group)
            {
                if (
                    group.Handle != null
                    && _olderByHandle.TryGetValue(group.Handle, out Record was)
                    && was.Type == "GROUP"
                    && Holds(was)
                )
                {
                    Write(result, was);
                    return;
                }

                int from = group.Start;
                int code = group.Start;

                foreach (var pair in Pairs(_now, group))
                {
                    int next = pair.To;
                    Line(_now, ref next, out _, out _);

                    if (pair.Code == "340" && _removed.Contains(pair.Value) && !_back.Contains(pair.Value))
                    {
                        result.Write(_now, from, code - from);
                        from = next;
                    }

                    code = next;
                }

                result.Write(_now, from, group.End - from);
            }

            // The text to add to each dictionary that lost an entry, by the dictionary's handle.
            public Dictionary<string, List<string>> Entries { get; } =
                new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            // The records of no block that go at the end of a table, or of the objects.
            public IEnumerable<Record> Alone(string end) =>
                _alone.Where(r => end == (r.Section == "TABLES" ? r.Type : r.Section));

            public void Follow()
            {
                _queue.AddRange(_older.Where(r => r.Root != null));

                // A group no longer in the drawing comes back with its objects.
                foreach (Record group in _older.Where(r => r.Type == "GROUP" && r.Root == null && Holds(r)))
                {
                    Need(group);
                }

                for (int i = 0; i < _queue.Count; i++)
                {
                    Record record = _queue[i];

                    foreach (var pair in Pairs(_then, record))
                    {
                        Record target = null;
                        string table = TableNamed(record, pair.Code);

                        if (table != null)
                        {
                            _olderByName.TryGetValue(Key(table, pair.Value), out target);
                        }
                        else if (Points(pair.Code))
                        {
                            _olderByHandle.TryGetValue(pair.Value, out target);
                        }

                        if (target != null)
                        {
                            Need(target);
                        }
                    }
                }
            }

            private void Need(Record target)
            {
                if (target.Root != null || target.Handle == null || !_seen.Add(target))
                {
                    return;
                }

                bool symbol = target.Section == "TABLES" && target.Type != "TABLE";

                if (!symbol && target.Section != "OBJECTS")
                {
                    return;
                }

                if (_currentByHandle.TryGetValue(target.Handle, out Record kept) && kept.Type == target.Type)
                {
                    if (symbol && kept.Name != target.Name)
                    {
                        _renamed[Key(target.Type, target.Name)] = kept.Name;
                    }

                    return;
                }

                if (symbol && _currentByName.TryGetValue(Key(target.Type, target.Name), out Record anew))
                {
                    _handles[target.Handle] = anew.Handle;
                    return;
                }

                if (target.Type == "BLOCK_RECORD")
                {
                    var before = new HashSet<Record>(_older.Where(r => r.Root != null));
                    _roots.Add(target.Handle);
                    Own(_older, _roots);
                    _queue.AddRange(_older.Where(r => r.Root != null && !before.Contains(r)));
                    return;
                }

                if (!symbol && target.Owner != null && _olderByHandle.TryGetValue(target.Owner, out Record owner))
                {
                    if (owner.Type == "DICTIONARY" && _currentByHandle.ContainsKey(owner.Handle))
                    {
                        if (!Enter(owner, target))
                        {
                            return;
                        }
                    }
                    else
                    {
                        Need(owner);
                    }
                }

                Take(target);
            }

            private void Take(Record record)
            {
                _alone.Add(record);
                _queue.Add(record);

                // What it owns, as its extension dictionary.
                foreach (Record owned in _older)
                {
                    if (
                        owned.Root == null
                        && owned.Section == "OBJECTS"
                        && string.Equals(owned.Owner, record.Handle, StringComparison.OrdinalIgnoreCase)
                        && !_currentByHandle.ContainsKey(owned.Handle ?? string.Empty)
                        && _seen.Add(owned)
                    )
                    {
                        Take(owned);
                    }
                }
            }

            // Puts the name the older dictionary had for an object back into the dictionary as it stands; false where another
            // object has the name now, which then takes the old one's place.
            private bool Enter(Record dictionary, Record target)
            {
                string name = Names(_then, dictionary)
                    .FirstOrDefault(e => string.Equals(e.Value, target.Handle, StringComparison.OrdinalIgnoreCase))
                    .Key;

                if (name == null)
                {
                    return true;
                }

                foreach (var entry in Names(_now, _currentByHandle[dictionary.Handle]))
                {
                    if (string.Equals(entry.Key, name, StringComparison.OrdinalIgnoreCase))
                    {
                        _handles[target.Handle] = entry.Value;
                        return false;
                    }
                }

                if (!Entries.TryGetValue(dictionary.Handle, out List<string> added))
                {
                    Entries.Add(dictionary.Handle, added = new List<string>());
                }

                added.Add("  3\r\n" + name + "\r\n350\r\n" + target.Handle + "\r\n");
                return true;
            }

            // A record of the older drawing written with the names and handles the drawing has now.
            public void Write(Stream result, Record record)
            {
                int from = record.Start;

                if (_renamed.Count > 0 || _handles.Count > 0)
                {
                    foreach (var pair in Pairs(_then, record))
                    {
                        string table = TableNamed(record, pair.Code);
                        string anew = null;

                        if (table != null)
                        {
                            _renamed.TryGetValue(Key(table, pair.Value), out anew);
                        }
                        else if (Points(pair.Code))
                        {
                            _handles.TryGetValue(pair.Value, out anew);
                        }

                        if (anew != null)
                        {
                            byte[] text = Encoding.GetEncoding(28591).GetBytes(anew);
                            result.Write(_then, from, pair.From - from);
                            result.Write(text, 0, text.Length);
                            from = pair.To;
                        }
                    }
                }

                result.Write(_then, from, record.End - from);
            }

            // The symbol table a group of a record of the blocks or of a layer names a record of; null where it names none.
            private static string TableNamed(Record record, string code)
            {
                if (record.Type == "LAYER" && record.Section == "TABLES")
                {
                    return code == "6" ? "LTYPE" : null;
                }

                if (record.Section != "BLOCKS")
                {
                    return null;
                }

                switch (code)
                {
                    case "8":
                    case "1003":
                        return "LAYER";
                    case "6":
                        return "LTYPE";
                    case "7":
                        return "STYLE";
                    case "1001":
                        return "APPID";
                    case "2" when record.Type == "INSERT" || record.Type == "DIMENSION" || record.Type == "ACAD_TABLE":
                        return "BLOCK_RECORD";
                    case "3" when record.Type == "DIMENSION" || record.Type == "LEADER" || record.Type == "TOLERANCE":
                        return "DIMSTYLE";
                    default:
                        return null;
                }
            }

            // The groups that hold a handle pointing at another object, its owner and its reactors (330) apart.
            private static bool Points(string code) =>
                int.TryParse(code, out int number)
                && (
                    (number >= 340 && number <= 369)
                    || (number >= 390 && number <= 399)
                    || number == 480
                    || number == 481
                    || number == 1005
                );

            private static (string, string) Key(string table, string name) => (table, name.Trim().ToUpperInvariant());

            private static Dictionary<string, Record> ByHandle(List<Record> records)
            {
                var found = new Dictionary<string, Record>(StringComparer.OrdinalIgnoreCase);

                // Only a record of the tables or of the objects is looked for: the entities are left out, for the time.
                foreach (Record record in records)
                {
                    if (record.Handle != null && (record.Section == "TABLES" || record.Section == "OBJECTS"))
                    {
                        found[record.Handle] = record;
                    }
                }

                return found;
            }

            private static Dictionary<(string, string), Record> ByName(List<Record> records)
            {
                var found = new Dictionary<(string, string), Record>();

                foreach (Record record in records)
                {
                    if (record.Section == "TABLES" && record.Type != "TABLE" && record.Name != null)
                    {
                        found[Key(record.Type, record.Name)] = record;
                    }
                }

                return found;
            }

            // The entries of a dictionary: each name (3) with the handle after it.
            private static IEnumerable<KeyValuePair<string, string>> Names(byte[] bytes, Record dictionary)
            {
                string name = null;

                foreach (var pair in Pairs(bytes, dictionary))
                {
                    if (pair.Code == "3")
                    {
                        name = pair.Value;
                    }
                    else if (name != null && (pair.Code == "350" || pair.Code == "360"))
                    {
                        yield return new KeyValuePair<string, string>(name, pair.Value);
                        name = null;
                    }
                }
            }
        }

        // The group codes and values of a record, each value with the bytes it lies in, its line end apart.
        private static IEnumerable<(string Code, string Value, int From, int To)> Pairs(byte[] bytes, Record record)
        {
            Encoding raw = Encoding.GetEncoding(28591);
            int at = record.Start;

            while (at < record.End)
            {
                Line(bytes, ref at, out int from, out int to);
                string code = raw.GetString(bytes, from, to - from).Trim();
                Line(bytes, ref at, out from, out to);
                yield return (code, raw.GetString(bytes, from, to - from), from, to);
            }
        }

        // Where the line at a place starts and ends, its line end apart; the place moved past it.
        private static void Line(byte[] bytes, ref int at, out int from, out int to)
        {
            from = at;
            int feed = Array.IndexOf(bytes, (byte)'\n', at);
            at = feed < 0 ? bytes.Length : feed;

            to = at > from && bytes[at - 1] == (byte)'\r' ? at - 1 : at;
            at = Math.Min(at + 1, bytes.Length);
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

        // Every record that is not taken from the older drawing; the counts of the tables and the classes a save registers
        // left out.
        private static IEnumerable<Record> Rest(List<Record> records) =>
            records
                .Where(r => r.Root == null && r.Type != "TABLE" && r.Section != "CLASSES")
                // The header is one record here: its variables are compared by name, those a save writes anew left out.
                .Where(r => r.Section != "THUMBNAILIMAGE" && r.Section != "HEADER");

        // Whether the two drawings hold the same records apart from the block's, letters of either case the same.
        private static bool SameRest(List<Record> current, byte[] now, List<Record> older, byte[] then)
        {
            Encoding raw = Encoding.GetEncoding(28591);

            using (IEnumerator<Record> one = Rest(current).GetEnumerator())
            using (IEnumerator<Record> other = Rest(older).GetEnumerator())
            {
                while (one.MoveNext())
                {
                    if (!other.MoveNext())
                    {
                        return false;
                    }

                    Record a = one.Current;
                    Record b = other.Current;
                    int length = a.End - a.Start;

                    if (length != b.End - b.Start)
                    {
                        return false;
                    }

                    int i = 0;

                    while (i < length && now[a.Start + i] == then[b.Start + i])
                    {
                        i++;
                    }

                    if (
                        i < length
                        && !string.Equals(
                            raw.GetString(now, a.Start, length),
                            raw.GetString(then, b.Start, length),
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                    {
                        return false;
                    }
                }

                return !other.MoveNext();
            }
        }

        private static bool SameHeader(Dictionary<string, string> one, Dictionary<string, string> other) =>
            one
                .Keys.Union(other.Keys)
                .Where(name => !Volatile.Contains(name))
                .All(name => one.TryGetValue(name, out string a) && other.TryGetValue(name, out string b) && a == b);

        // Where the group 0 ENDSEC that closes a section starts, read pair by pair from a place; the end where there is none.
        private static int SectionEnd(byte[] bytes, int at)
        {
            while (at < bytes.Length)
            {
                int start = at;
                Line(bytes, ref at, out int from, out int to);

                // The code 0, spaces about it, and the value ENDSEC.
                bool zero = false;

                for (int i = from; i < to; i++)
                {
                    if (bytes[i] != (byte)' ')
                    {
                        zero = bytes[i] == (byte)'0' && !zero;

                        if (!zero)
                        {
                            break;
                        }
                    }
                }

                Line(bytes, ref at, out from, out to);

                if (
                    zero
                    && to - from == 6
                    && bytes[from] == (byte)'E'
                    && bytes[from + 1] == (byte)'N'
                    && bytes[from + 2] == (byte)'D'
                    && bytes[from + 3] == (byte)'S'
                    && bytes[from + 4] == (byte)'E'
                    && bytes[from + 5] == (byte)'C'
                )
                {
                    return start;
                }
            }

            return bytes.Length;
        }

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

            string Next()
            {
                Line(bytes, ref at, out int from, out int to);
                return raw.GetString(bytes, from, to - from);
            }

            while (at < bytes.Length)
            {
                int start = at;
                string code = Next().Trim();
                string value = Next();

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

                    // The entities of the spaces are no block's the editor opens: the section is one record, kept as it is
                    // and not read, which in a drawing of 200,000 lines is most of it.
                    if (section == "ENTITIES")
                    {
                        record.End = at;
                        record = new Record
                        {
                            Start = at,
                            End = SectionEnd(bytes, at),
                            Type = "BODY",
                            Section = section,
                        };
                        records.Add(record);
                        at = record.End;
                    }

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
