using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// <c>entmod</c> of an object that is in no space and is no record <see cref="ModifyRecord"/> changes: a layout, a page setup,
    /// a group, a style or another object of a dictionary, and the BLOCK_RECORD of a block (AutoCAD 2021). The list is that of
    /// <c>entget</c>: its subclass markers are those of the object (a LAYOUT list with none at all is given back with nothing
    /// changed). Each group takes the place of the object's own group of the same code after the same marker, so that
    /// <c>(7 . "monochrome.ctb")</c> after <c>(100 . "AcDbPlotSettings")</c> sets the plot style table of a layout; a group the
    /// list leaves out keeps its value and one the object has not is not added. A GROUP takes the members (340) the list gives in
    /// the place of its own. Group 2 of a BLOCK_RECORD and group 1 after <c>(100 . "AcDbLayout")</c> rename, and are nil for a
    /// name that is taken or that the drawing cannot hold, and for Model. The owner, the handle and the handles that tie a layout
    /// and its block to each other are left as they are.
    /// </summary>
    internal static partial class LispDrawing
    {
        /// <summary>Changes an object to the groups of an entity list; the list as given, or nil where the change is refused.</summary>
        private static object ModifyObject(
            LispInterpreter lisp,
            CadCommandSession session,
            DrawingState state,
            DxfItem item,
            List<KeyValuePair<int, object>> given,
            object list
        )
        {
            if (
                // Group 5 is the object's handle before the first marker only: after it a SORTENTSTABLE has its sort handles.
                !MatchesItemHandle(given.TakeWhile(p => p.Key != 100).ToList(), item.Type, item.Handle)
                || given.Exists(p => p.Key == 999 || p.Key == -4 || p.Key == -5)
            )
            {
                return null;
            }

            CadDocument document = session.Document;
            RejectInvalidNegativeGroups(given);

            // What entget adds to a BLOCK_RECORD, the block's beginning and its references, is the drawing's: entmod leaves it.
            if (item.Type == "BLOCK_RECORD")
            {
                given = given
                    .Where(p => p.Key != 360 && p.Key != 331 && !(p.Key == 102 && p.Value is "{BLKREFS" or "}"))
                    .ToList();
            }

            if (!TryXdata(lisp, document, given, out XdataChange xdata))
            {
                return null;
            }

            if (xdata != null && XdataExceedsLimit(lisp, MergedXdata(item.File, item, xdata)))
            {
                return null;
            }

            // What the object holds, from its first subclass marker to its extended data.
            List<DxfTypedValue> own = item
                .Groups.SkipWhile(g => g.TypeCode != 100)
                .TakeWhile(g => g.TypeCode < 1000)
                .ToList();
            int from = item.Groups.TakeWhile(g => g.TypeCode != 100).Count();
            var body = new List<KeyValuePair<int, object>>();

            foreach (KeyValuePair<int, object> pair in given.SkipWhile(p => p.Key != 100))
            {
                if (pair.Key < 0)
                {
                    continue;
                }

                body.Add(
                    pair.Value is LispEntityName name
                        ? LispEntityData.Pair(pair.Key, new LispEntityName(state.Resolve(name.Handle, document)))
                        : KeptFlag(item.Type, pair)
                );
            }

            if (body.Count == 0 && own.Count > 0 && item.Type == "LAYOUT")
            {
                return list;
            }

            IEnumerable<string> markers = body.Where(p => p.Key == 100).Select(p => p.Value as string);

            if (
                !markers.SequenceEqual(
                    own.Where(g => g.TypeCode == 100).Select(g => g.Value),
                    StringComparer.OrdinalIgnoreCase
                ) || !LispEntityData.CanWrite(item.Type, body)
            )
            {
                return null;
            }

            // The object's own groups as a list would write them, to tell a value given anew from one written otherwise in the file.
            List<KeyValuePair<int, string>> written = LispEntityData.ToGroups(
                item.Type,
                LispEntityData.Read(own, item.Type)
            );
            var wanted = new Dictionary<(int Section, int Code), Queue<string>>();
            int section = 0;

            foreach (KeyValuePair<int, string> group in LispEntityData.ToGroups(item.Type, body))
            {
                section += group.Key == 100 ? 1 : 0;

                if (!wanted.TryGetValue((section, group.Key), out Queue<string> values))
                {
                    wanted.Add((section, group.Key), values = new Queue<string>());
                }

                values.Enqueue(group.Value);
            }

            var tail = own.Select(g => new KeyValuePair<int, string>(g.TypeCode, g.Value)).ToList();
            bool changed = false;
            string newName = null;
            section = 0;

            for (int i = 0; i < own.Count; i++)
            {
                int code = own[i].TypeCode;
                section += code == 100 ? 1 : 0;

                if (
                    code == 100
                    || code == 330
                    || (code == 340 && (item.Type == "GROUP" || item.Type == "BLOCK_RECORD"))
                    || !wanted.TryGetValue((section, code), out Queue<string> values)
                    || values.Count == 0
                )
                {
                    continue;
                }

                string value = values.Dequeue();

                if (string.Equals(value, written[i].Value, StringComparison.Ordinal))
                {
                    continue;
                }

                // A multiline style is not renamed by entmod (nil); its name in other letters is left as it is spelt.
                if (item.Type == "MLINESTYLE" && code == 2)
                {
                    if (!string.Equals(value, written[i].Value, StringComparison.OrdinalIgnoreCase))
                    {
                        return null;
                    }

                    continue;
                }

                // The name of a block or a layout is given through the library, which renames what goes by it.
                if ((item.Type == "BLOCK_RECORD" && code == 2) || (item.Type == "LAYOUT" && code == 1 && section == 2))
                {
                    newName = value;
                    continue;
                }

                // Explodable and scaling are flags: AutoCAD leaves a 5 as it was.
                if (item.Type == "BLOCK_RECORD" && (code == 280 || code == 281) && value != "0" && value != "1")
                {
                    continue;
                }

                tail[i] = new KeyValuePair<int, string>(code, value);
                changed = true;
            }

            // A style of multilines with more or fewer elements than it has is not made of them here: nil, nothing changed.
            if (
                item.Type == "MLINESTYLE"
                && (body.Count(p => p.Key == 49) != own.Count(g => g.TypeCode == 49) || !MlineAnglesInRange(body))
            )
            {
                return null;
            }

            List<DxfEntity> members = null;

            if (item.Type == "GROUP" && !TryGroupMembers(document, own, body, out members))
            {
                return null;
            }

            DxfBlockTableRecord block = null;
            DxfLayout layout = null;

            if (newName != null && !TryNewName(document, item, newName, out block, out layout))
            {
                return null;
            }

            session.OpenLispStep();
            var record = new CadEditRecord(CadEditRecordKind.TableChanged, null, "Modify " + item.Type, null, item.Type)
            {
                // A group draws nothing, and neither does an object written as it was.
                DrawsNothing = item.Type == "GROUP" || (!changed && newName == null && xdata == null),
                KeepsNames = newName == null,
            };

            Action<CadEditScope> action = s =>
            {
                if (changed)
                {
                    item.File.ReplaceTail(item, from, tail);
                }

                if (members != null)
                {
                    DxfGroup group = s
                        .Database.GroupDictionary.Select(e => e.Value)
                        .OfType<DxfGroup>()
                        .FirstOrDefault(g => g.Handle == item.Handle);

                    if (group == null)
                    {
                        ReplaceMembers(s.Document, item, from, tail, members);
                    }
                    else
                    {
                        group.Clear();
                        group.Append(members);
                    }
                }

                if (block != null)
                {
                    block.Name = newName;
                }

                if (layout != null)
                {
                    CadNotices.RenameLayout(s.Database, layout, newName);
                }

                if (xdata != null)
                {
                    WriteXdata(item.File, item, xdata);
                }

                foreach (CadSpace space in s.Document.Spaces)
                {
                    if (space.Layout?.Handle == item.Handle)
                    {
                        space.ForgetPaper();
                    }
                }
            };

            return session.Apply("ENTMOD", new[] { record }, action).Succeeded ? list : null;
        }

        // The members of a group that entmake made and no dictionary holds yet, which the library has no group of: written to the
        // record, and the reactors of the old and new members with them.
        private static void ReplaceMembers(
            CadDocument document,
            DxfItem item,
            int from,
            List<KeyValuePair<int, string>> tail,
            List<DxfEntity> members
        )
        {
            DxfFile file = item.File;

            foreach (KeyValuePair<int, string> old in tail.Where(g => g.Key == 340))
            {
                DxfEntity member = document.FindEntity(old.Value.Trim());

                if (member != null)
                {
                    file.SetReactor(member.Item, item.Handle, false);
                }
            }

            List<KeyValuePair<int, string>> groups = tail.Where(g => g.Key != 340).ToList();
            groups.AddRange(members.Select(m => new KeyValuePair<int, string>(340, m.Handle)));
            file.ReplaceTail(item, from, groups);

            foreach (DxfEntity member in members)
            {
                file.SetReactor(member.Item, item.Handle, true);
            }
        }

        /// <summary>
        /// The members a list gives a GROUP, in <paramref name="members"/>: null where the group keeps those it has, which it does too
        /// where one of the list is erased or is given twice (AutoCAD 2021 gives the list back); false for a group 340 that is no
        /// entity name or names an object that is no entity.
        /// </summary>
        private static bool TryGroupMembers(
            CadDocument document,
            List<DxfTypedValue> own,
            List<KeyValuePair<int, object>> body,
            out List<DxfEntity> members
        )
        {
            members = null;
            List<string> wanted = body.Where(p => p.Key == 340)
                .Select(p => (p.Value as LispEntityName)?.Handle)
                .ToList();

            if (
                wanted.SequenceEqual(
                    own.Where(g => g.TypeCode == 340).Select(g => g.Value),
                    StringComparer.OrdinalIgnoreCase
                )
            )
            {
                return true;
            }

            if (wanted.Contains(null))
            {
                return false;
            }

            List<DxfEntity> found = wanted.Select(document.FindEntity).ToList();

            if (wanted.Where((h, i) => found[i] == null && FindItem(document, h) != null).Any())
            {
                return false;
            }

            if (!found.Contains(null) && wanted.Distinct(StringComparer.OrdinalIgnoreCase).Count() == wanted.Count)
            {
                members = found;
            }

            return true;
        }

        /// <summary>
        /// The block or layout a new name renames; false for a name the drawing cannot hold or has already, for a block of the
        /// drawing's own (a name with *) and for Model.
        /// </summary>
        private static bool TryNewName(
            CadDocument document,
            DxfItem item,
            string name,
            out DxfBlockTableRecord block,
            out DxfLayout layout
        )
        {
            block = null;
            layout = null;

            if (item.Type == "BLOCK_RECORD")
            {
                block = document.Database.BlockTable.FirstOrDefault(b => b.Handle == item.Handle);
                return block != null
                    && !block.Name.StartsWith("*", StringComparison.Ordinal)
                    && CadLayerEditor.IsLayerName(name)
                    && (
                        string.Equals(name, block.Name, StringComparison.OrdinalIgnoreCase)
                        || !document.Database.BlockTable.Has(name)
                    );
            }

            CadSpace space = document.Spaces.FirstOrDefault(s => !s.IsModel && s.Layout?.Handle == item.Handle);
            layout = space?.Layout;
            return layout != null
                && name.Length > 0
                && name.Length <= 255
                && name[0] != ' '
                && name[name.Length - 1] != ' '
                && name.IndexOfAny(CadCommands.LayoutBadCharacters.ToCharArray()) < 0
                && !name.Any(char.IsControl)
                && !document.Spaces.Any(s =>
                    s != space && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)
                );
        }
    }
}
