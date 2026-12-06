using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The groups, in AutoCAD's words: GROUP makes one of the objects selected, named or unnamed; -GROUP lists, orders, adds
    /// to, removes from, explodes, renames and makes selectable or not a group named; UNGROUP explodes the group of an object
    /// picked; PICKSTYLE says whether a pick takes a group whole. The groups are GROUP objects of the drawing's ACAD_GROUP
    /// dictionary, as AutoCAD writes them, and each change is one undo step.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>GROUP: "Select objects or [Name/Description]:" until Enter, then the group made of them, unnamed where no name was given.</summary>
        private static IEnumerable<CadPrompt> Group(CadCommandContext c)
        {
            string name = null;
            string description = string.Empty;
            IReadOnlyList<string> handles = c.TakePreSelection();

            while (handles.Count == 0)
            {
                yield return CadPrompt.ForSelection("Select objects", new[] { "Name", "Description" });

                if (c.Input.Is("Name"))
                {
                    foreach (CadPrompt prompt in AskNewGroupName(c, "Enter a group name or", n => name = n))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Is("Description"))
                {
                    yield return CadPrompt.ForString("Enter a group description").AllowingSpaces();

                    if (c.Input.Kind == CadInputKind.Text)
                    {
                        description = c.Input.Text.Trim();
                    }

                    continue;
                }

                if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
                {
                    yield break;
                }

                handles = c.Input.Handles;
            }

            c.ClearsSelection = true;
            MakeGroup(c, name, description, handles);
        }

        /// <summary>
        /// -GROUP: "Enter a group option [?/Order/Add/Remove/Explode/REName/Selectable/Create] &lt;Create&gt;:", each option asking
        /// its group by name as AutoCAD's does; Create takes * for an unnamed group.
        /// </summary>
        private static IEnumerable<CadPrompt> GroupTyped(CadCommandContext c)
        {
            yield return CadPrompt.ForKeyword(
                "Enter a group option",
                new[] { "?", "Order", "Add", "Remove", "Explode", "REName", "Selectable", "Create" },
                "Create"
            );

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            string option = c.Input.Text;
            IEnumerable<CadPrompt> rest;

            switch (option)
            {
                case "?":
                    rest = ListGroups(c);
                    break;
                case "Create":
                    rest = CreateGroupTyped(c);
                    break;
                case "REName":
                    rest = RenameGroup(c);
                    break;
                default:
                    rest = ChangeGroup(c, option);
                    break;
            }

            foreach (CadPrompt prompt in rest)
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// UNGROUP: "Select group or [Name]:", the group of the object picked, or the group named, exploded. An object picked
        /// that is in more than one group asks "Object is a member of more than one group [Accept/Next] &lt;Accept&gt;", as AutoCAD
        /// 2021 does (checked in accoreconsole: with the line in A and B, Accept exploded A alone): Next goes on to the next
        /// group, round again, and Accept explodes the one reached.
        /// </summary>
        private static IEnumerable<CadPrompt> Ungroup(CadCommandContext c)
        {
            var groups = new List<string>();
            bool onePicked = false;

            if (c.PreSelected.Count > 0)
            {
                groups.AddRange(GroupsToUngroup(c, NewestFirst(c.PreSelected), out onePicked));
            }
            else
            {
                yield return CadPrompt.ForEntity("Select group", new[] { "Name" }).Hiding("All");

                if (c.Input.Is("All"))
                {
                    IReadOnlyList<string> unlocked = c.Unlocked(
                        c.Session.SelectableWorkingSpaceHandles(),
                        out int locked
                    );

                    for (int i = 0; i < locked; i++)
                    {
                        c.Write("The object is on a locked layer.");
                    }

                    List<string> allGroups = GroupsHolding(c, unlocked, selectableOnly: true);

                    if (allGroups.Count == 0)
                    {
                        c.Write("No groups found.");
                        yield break;
                    }

                    yield return CadPrompt.ForKeyword(
                        "Explode " + allGroups.Count.ToString(CultureInfo.InvariantCulture) + " groups?",
                        new[] { "Yes", "No" },
                        "N"
                    );

                    if (!c.Input.Is("Yes"))
                    {
                        yield break;
                    }

                    c.ClearsSelection = true;
                    ExplodeGroups(c, allGroups, writeCount: true);
                    yield break;
                }

                if (c.Input.Is("Name"))
                {
                    yield return CadPrompt.ForString("Enter a group name");
                    DxfGroup named = c.Input.Kind == CadInputKind.Text ? FindGroup(c, c.Input.Text.Trim()) : null;

                    if (named == null)
                    {
                        c.Write("Group not found.");
                        yield break;
                    }

                    groups.Add(named.Name);
                }
                else if (c.Input.Kind == CadInputKind.Selection)
                {
                    groups.AddRange(GroupsToUngroup(c, c.Input.Handles, out onePicked));
                }
                else
                {
                    yield break;
                }
            }

            if (groups.Count == 0)
            {
                c.Write("Object is not a member of any group.");
                yield break;
            }

            if (groups.Count > 1 && onePicked)
            {
                string accepted = null;

                foreach (CadPrompt prompt in ChooseGroup(c, groups, g => accepted = g))
                {
                    yield return prompt;
                }

                if (accepted == null)
                {
                    yield break;
                }

                groups = new List<string> { accepted };
            }

            c.ClearsSelection = true;
            ExplodeGroups(c, groups);
        }

        /// <summary>
        /// "Object is a member of more than one group [Accept/Next] &lt;Accept&gt;", as UNGROUP and GROUPEDIT ask it of an object in
        /// several groups: Next goes on to the next of <paramref name="groups"/>, round again, and Accept (or Enter) takes the one
        /// reached, handed to <paramref name="chosen"/>; any other answer takes none.
        /// </summary>
        private static IEnumerable<CadPrompt> ChooseGroup(
            CadCommandContext c,
            List<string> groups,
            Action<string> chosen
        )
        {
            int at = 0;

            while (true)
            {
                yield return CadPrompt.ForKeyword(
                    "Object is a member of more than one group",
                    new[] { "Accept", "Next" },
                    "Accept"
                );

                if (c.Input.Is("Next"))
                {
                    at = (at + 1) % groups.Count;
                    continue;
                }

                if (c.Input.Is("Accept") || c.Input.IsNone)
                {
                    chosen(groups[at]);
                }

                yield break;
            }
        }

        private static IEnumerable<CadPrompt> AskNewGroupName(CadCommandContext c, string message, Action<string> take)
        {
            while (true)
            {
                yield return CadPrompt.ForKeywordOrText(message, new[] { "?" }, null);

                if (c.Input.Is("?"))
                {
                    WriteGroups(c, "*");
                    continue;
                }

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                string typed = c.Input.Text.Trim();

                if (typed == "*")
                {
                    take(null);
                    yield break;
                }

                if (!IsGroupName(typed))
                {
                    c.Write("Invalid group name.");
                    continue;
                }

                if (FindGroup(c, typed) != null)
                {
                    c.Write("Group \"" + typed + "\" already exists.");
                    continue;
                }

                take(typed);
                yield break;
            }
        }

        private static IEnumerable<CadPrompt> CreateGroupTyped(CadCommandContext c)
        {
            bool given = false;
            string name = null;

            foreach (CadPrompt prompt in AskNewGroupName(c, "Enter a group name or", n =>
                {
                    name = n;
                    given = true;
                }))
            {
                yield return prompt;
            }

            if (!given)
            {
                yield break;
            }

            yield return CadPrompt.ForString("Enter a group description").AllowingSpaces();
            string description = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count > 0)
            {
                MakeGroup(c, name, description, c.Selected);
            }
        }

        private static IEnumerable<CadPrompt> ListGroups(CadCommandContext c)
        {
            yield return CadPrompt.ForString("Enter group name(s) to list", "*");
            WriteGroups(
                c,
                c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text.Trim() : "*"
            );
        }

        private static IEnumerable<CadPrompt> RenameGroup(CadCommandContext c)
        {
            DxfGroup group = null;

            foreach (CadPrompt prompt in AskGroup(c, "Enter a group name to rename or", g => group = g))
            {
                yield return prompt;
            }

            if (group == null)
            {
                yield break;
            }

            foreach (CadPrompt prompt in RenameKnownGroup(c, group.Name, null))
            {
                yield return prompt;
            }
        }

        /// <summary>Asks the new name of a group ("Enter a new name for group or [?]:") and renames it; <paramref name="renamed"/> is told the name it has then.</summary>
        private static IEnumerable<CadPrompt> RenameKnownGroup(CadCommandContext c, string old, Action<string> renamed)
        {
            string name = null;

            foreach (CadPrompt prompt in AskNewGroupName(c, "Enter a new name for group or", n => name = n))
            {
                yield return prompt;
            }

            if (name == null)
            {
                yield break;
            }

            CadEditResult result = c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Group", old, name) },
                s => FindGroup(c, old).Name = name
            );

            if (result.Succeeded)
            {
                renamed?.Invoke(name);
            }
        }

        /// <summary>-GROUP Order, Add, Remove, Explode and Selectable, each of a group asked by name.</summary>
        private static IEnumerable<CadPrompt> ChangeGroup(CadCommandContext c, string option)
        {
            DxfGroup group = null;

            foreach (CadPrompt prompt in AskGroup(c, "Enter a group name or", g => group = g))
            {
                yield return prompt;
            }

            if (group == null)
            {
                yield break;
            }

            string name = group.Name;

            if (option == "Explode")
            {
                ExplodeGroups(c, new[] { name });
                yield break;
            }

            if (option == "Selectable")
            {
                bool selectable = group.Selectable;
                yield return CadPrompt.ForKeyword(
                    "This group is "
                        + (selectable ? "selectable" : "unselectable")
                        + ". Do you want to make it "
                        + (selectable ? "unselectable" : "selectable")
                        + "?",
                    new[] { "Yes", "No" },
                    "Yes"
                );

                if (c.Input.Is("Yes"))
                {
                    c.Apply(
                        new[]
                        {
                            new CadEditRecord(
                                CadEditRecordKind.TableChanged,
                                null,
                                "Group selectable",
                                name,
                                YesNoText(!selectable)
                            ),
                        },
                        s => FindGroup(c, name).Selectable = !selectable
                    );
                }

                yield break;
            }

            if (option == "Order")
            {
                foreach (CadPrompt prompt in OrderGroup(c, name))
                {
                    yield return prompt;
                }

                yield break;
            }

            foreach (CadPrompt prompt in PickMembers(c, name, option == "Add"))
            {
                yield return prompt;
            }
        }

        /// <summary>Asks for the objects to add to a group, or to remove from it ("Select objects to add to group..."), and makes the edit.</summary>
        private static IEnumerable<CadPrompt> PickMembers(CadCommandContext c, string name, bool add)
        {
            c.Write(add ? "Select objects to add to group..." : "Select objects to remove from group...");

            // The objects are picked one by one here, as AutoCAD's: a group taken whole would add or remove every member.
            int pickStyle = c.Document.PickStyle;
            c.Document.PickStyle = pickStyle & ~1;

            try
            {
                yield return CadPrompt.ForSelection(add ? "Select objects" : "Remove objects");
            }
            finally
            {
                c.Document.PickStyle = pickStyle;
            }

            if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
            {
                yield break;
            }

            c.ClearsSelection = true;
            ChangeMembers(c, name, add, c.Input.Handles);
        }

        /// <summary>Adds objects to a group, or removes them from it, one edit: those it holds already, or does not, passed over.</summary>
        private static void ChangeMembers(CadCommandContext c, string name, bool add, IReadOnlyList<string> picked)
        {
            var handles = new List<string>(picked);
            handles.Sort(StringComparer.OrdinalIgnoreCase);
            c.Apply(
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        "Group " + (add ? "add" : "remove"),
                        name,
                        string.Join(",", handles)
                    ),
                },
                s =>
                {
                    DxfGroup target = FindGroup(c, name);
                    var entities = new List<DxfEntity>();

                    foreach (string handle in handles)
                    {
                        DxfEntity entity = c.Document.FindEntity(handle);

                        if (entity != null && target.Has(entity) != add)
                        {
                            entities.Add(entity);
                        }
                    }

                    if (add)
                    {
                        target.Append(entities);
                    }
                    else
                    {
                        target.Remove(entities);
                    }
                }
            );
        }

        /// <summary>-GROUP Order: "Replace objects at position number:", "Enter new position number for the objects", "Number of objects to re-order".</summary>
        private static IEnumerable<CadPrompt> OrderGroup(CadCommandContext c, string name)
        {
            int count = FindGroup(c, name).NumEntities;

            if (count == 0)
            {
                c.Write("Group contains no objects.");
                yield break;
            }

            string last = (count - 1).ToString(CultureInfo.InvariantCulture);
            yield return CadPrompt.ForInteger("Replace objects at position number (0-" + last + ")");

            if (c.Input.Kind != CadInputKind.Number)
            {
                yield break;
            }

            int from = (int)c.Input.Number;
            yield return CadPrompt.ForInteger("Enter new position number for the objects (0-" + last + ")");

            if (c.Input.Kind != CadInputKind.Number)
            {
                yield break;
            }

            int to = (int)c.Input.Number;
            yield return CadPrompt.ForInteger("Number of objects to re-order", null, "1");
            int many = c.Input.Kind == CadInputKind.Number ? (int)c.Input.Number : 1;

            if (from < 0 || to < 0 || many < 1 || (long)from + many > count || (long)to + many > count)
            {
                c.Write("Invalid position number.");
                yield break;
            }

            c.Apply(
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        "Group order",
                        name,
                        Values(from, to, many)
                    ),
                },
                s => FindGroup(c, name).Transfer(from, to, many)
            );
        }

        private static IEnumerable<CadPrompt> AskGroup(CadCommandContext c, string message, Action<DxfGroup> take)
        {
            while (true)
            {
                yield return CadPrompt.ForKeywordOrText(message, new[] { "?" }, null);

                if (c.Input.Is("?"))
                {
                    WriteGroups(c, "*");
                    continue;
                }

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                DxfGroup group = FindGroup(c, c.Input.Text.Trim());

                if (group == null)
                {
                    c.Write("Group not found.");
                    continue;
                }

                take(group);
                yield break;
            }
        }

        private static void MakeGroup(
            CadCommandContext c,
            string name,
            string description,
            IReadOnlyList<string> handles,
            bool selectable = true
        )
        {
            var sorted = new List<string>(handles);
            sorted.Sort(StringComparer.OrdinalIgnoreCase);
            string made = null;
            c.Document.EnsureNamedObjectsDictionary();
            CadEditResult result = c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Group", null, name ?? "*") },
                s =>
                {
                    DxfDBDictionary dictionary = s.Database.GroupDictionary;

                    if (dictionary == null)
                    {
                        (
                            s.Database.NamedObjectsDictionary
                            ?? throw new InvalidOperationException("A drawing of R12 has no dictionary to hold groups.")
                        ).SetAt("ACAD_GROUP", new DxfDBDictionary());
                        dictionary = s.Database.GroupDictionary;
                    }

                    var group = new DxfGroup(description, selectable);
                    dictionary.SetAt(name ?? "*", group);
                    var entities = new List<DxfEntity>();

                    foreach (string handle in sorted)
                    {
                        DxfEntity entity = c.Document.FindEntity(handle);

                        if (entity != null)
                        {
                            entities.Add(entity);
                        }
                    }

                    group.Append(entities);
                    made = group.Name;
                }
            );

            if (result.Succeeded)
            {
                c.Write("Group \"" + made + "\" has been created.");
            }
        }

        private static void ExplodeGroups(CadCommandContext c, IReadOnlyList<string> names, bool writeCount = false)
        {
            CadEditResult result = c.Apply(
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Ungroup", string.Join(",", names), null),
                },
                s =>
                {
                    foreach (string name in names)
                    {
                        FindGroup(c, name)?.Erase();
                    }
                }
            );

            if (result.Succeeded)
            {
                if (writeCount)
                {
                    c.Write(names.Count.ToString(CultureInfo.InvariantCulture) + " groups exploded.");
                }
                else
                {
                    foreach (string name in names)
                    {
                        c.Write("Group \"" + name + "\" has been exploded.");
                    }
                }
            }
        }

        /// <summary>
        /// The objects selected before a command, newest first (the highest handle first, as a number). AutoCAD gives the objects of a
        /// selection made before UNGROUP in that order (probed: four lines a, b, c, d made in turn, all selected, the group of d is
        /// offered first); the selection the session keeps has no order of its own, since the app's keeps a set.
        /// </summary>
        private static List<string> NewestFirst(IReadOnlyList<string> handles)
        {
            var ordered = new List<string>(handles);
            ordered.Sort(
                (a, b) =>
                {
                    int byNumber = HandleNumber(b).CompareTo(HandleNumber(a));
                    return byNumber != 0 ? byNumber : string.CompareOrdinal(b, a);
                }
            );
            return ordered;
        }

        private static ulong HandleNumber(string handle) =>
            ulong.TryParse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong number)
                ? number
                : 0UL;

        /// <summary>
        /// The groups UNGROUP may explode for the objects picked or selected before, and whether they came of one pick (so that
        /// several groups are chosen between, not all exploded). With PICKSTYLE taking a group whole, a pick is the object and
        /// the members of its groups, so a group counts only where every member is in the selection: another group that holds
        /// just one of the members added is not the pick's.
        /// </summary>
        private static List<string> GroupsToUngroup(
            CadCommandContext c,
            IReadOnlyList<string> handles,
            out bool onePick
        )
        {
            List<string> held = GroupsHolding(c, handles);
            bool whole = (c.Document.PickStyle & 1) != 0;
            onePick = handles.Count == 1 || whole;

            if (whole && handles.Count > 1)
            {
                var selected = new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase);
                List<string> complete = held.FindAll(name =>
                    FindGroup(c, name).GetAllEntityIds().All(m => m.Handle == null || selected.Contains(m.Handle))
                );

                if (complete.Count > 0)
                {
                    held = complete;
                }
            }

            // In the order of the objects selected, as AutoCAD offers them (probed: lines a, b in G1 and c, d in G2, the selection
            // d, c, b, a, offers G2 first): each group by the first of the selected objects it holds, whatever order
            // the dictionary keeps.
            var place = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int i = handles.Count - 1; i >= 0; i--)
            {
                place[handles[i]] = i;
            }

            var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (string name in held)
            {
                int first = int.MaxValue;

                foreach (DxfEntity member in FindGroup(c, name).GetAllEntityIds())
                {
                    if (member.Handle != null && place.TryGetValue(member.Handle, out int at) && at < first)
                    {
                        first = at;
                    }
                }

                rank[name] = first;
            }

            // Within one object the group made last first, whatever the names or the other members (probed: a line c in GA made
            // first and in GZ made second is offered GZ, and with the names the other way round GA again): the group's handle, the
            // highest first, a tie by name.
            held.Sort(
                (a, b) =>
                {
                    if (rank[a] != rank[b])
                    {
                        return rank[a].CompareTo(rank[b]);
                    }

                    int byHandle = HandleNumber(FindGroup(c, b).Handle).CompareTo(HandleNumber(FindGroup(c, a).Handle));

                    if (byHandle != 0)
                    {
                        return byHandle;
                    }

                    int byName = StringComparer.OrdinalIgnoreCase.Compare(a, b);
                    return byName != 0 ? byName : string.CompareOrdinal(a, b);
                }
            );
            return held;
        }

        /// <summary>The names of the groups that hold any of some entities, in the order of the group dictionary.</summary>
        private static List<string> GroupsHolding(
            CadCommandContext c,
            IReadOnlyList<string> handles,
            bool selectableOnly = false
        )
        {
            var wanted = new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase);
            var names = new List<string>();

            foreach (DxfGroup group in c.Document.Groups())
            {
                if (selectableOnly && !group.Selectable)
                {
                    continue;
                }

                foreach (DxfEntity member in group.GetAllEntityIds())
                {
                    if (member.Handle != null && wanted.Contains(member.Handle))
                    {
                        names.Add(group.Name);
                        break;
                    }
                }
            }

            return names;
        }

        private static DxfGroup FindGroup(CadCommandContext c, string name)
        {
            DxfDBDictionary dictionary = c.Database.GroupDictionary;
            return name != null && name.Length > 0 && dictionary != null && dictionary.Contains(name)
                ? dictionary.GetAt(name) as DxfGroup
                : null;
        }

        private static void WriteGroups(CadCommandContext c, string pattern)
        {
            c.Write("Defined groups.");

            foreach (DxfGroup group in c.Document.Groups())
            {
                if (CadWildcard.IsMatch(group.Name, pattern, true))
                {
                    c.Write(group.Description.Length > 0 ? group.Name + "  " + group.Description : group.Name);
                }
            }
        }

        private static bool IsGroupName(string name) =>
            name.Length > 0 && name.Length <= 255 && name.IndexOfAny("<>/\\\":;?*|,=`".ToCharArray()) < 0;

        private static string YesNoText(bool value) => value ? "Yes" : "No";
    }
}
