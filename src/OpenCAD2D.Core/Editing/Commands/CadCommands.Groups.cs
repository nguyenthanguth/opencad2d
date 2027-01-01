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
                yield return CadPrompt
                    .ForSelection(CadTexts.Get("cmd.common.select-objects"), new[] { "Name", "Description" })
                    .WhenFound(c.ReportLocked)
                    .LeavingOutLocked();

                if (c.Input.Is("Name"))
                {
                    foreach (
                        CadPrompt prompt in AskNewGroupName(c, CadTexts.Get("cmd.groups.enter-a-group-name-or"), n =>
                            name = n
                        )
                    )
                    {
                        yield return prompt;
                    }

                    // With objects picked already the name makes the group at once, as AutoCAD 2021's (ss3).
                    handles = c.Session.TakeGathered();
                    continue;
                }

                if (c.Input.Is("Description"))
                {
                    yield return CadPrompt
                        .ForString(CadTexts.Get("cmd.groups.enter-a-group-description"))
                        .AllowingSpaces();

                    if (c.Input.Kind == CadInputKind.Text)
                    {
                        description = c.Input.Text.Trim();
                    }

                    handles = c.Session.TakeGathered();
                    continue;
                }

                if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
                {
                    c.Write(CadTexts.Get("cmd.groups.nothing-selected-no-group-created"));
                    yield break;
                }

                handles = c.Input.Handles;
            }

            c.ClearsSelection = true;

            if (HasGroupWithSameObjects(c, handles))
            {
                yield return CadPrompt
                    .ForKeyword(
                        CadTexts.Get("cmd.groups.a-group-with-same-objects-already"),
                        new[] { "Yes", "No" },
                        "N"
                    )
                    .WithWordsAfterKeywords(":")
                    .Refusing(CadTexts.Get("cmd.common.yes-or-no"));

                if (!c.Input.Is("Yes"))
                {
                    yield break;
                }
            }

            MakeGroup(c, name, description, handles);
        }

        /// <summary>
        /// -GROUP: "Enter a group option [?/Order/Add/Remove/Explode/REName/Selectable/Create] &lt;Create&gt;:", each option asking
        /// its group by name as AutoCAD's does; Create takes * for an unnamed group.
        /// </summary>
        private static IEnumerable<CadPrompt> GroupTyped(CadCommandContext c)
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.groups.enter-a-group-option"),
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

                if (groups.Count == 0)
                {
                    c.Write(CadTexts.Get("cmd.groups.object-is-not-a-member-of"));
                }
            }

            while (groups.Count == 0)
            {
                yield return CadPrompt
                    .ForEntity(CadTexts.Get("cmd.groups.select-group"), new[] { "Name" })
                    .Hiding("All", "Previous")
                    .Expecting("ALL/Previous");

                if (c.Input.Is("All"))
                {
                    IReadOnlyList<string> unlocked = c.Unlocked(
                        c.Session.SelectableWorkingSpaceHandles(),
                        out int locked
                    );

                    for (int i = 0; i < locked; i++)
                    {
                        c.Write(CadTexts.Get("cmd.common.on-locked-layer"));
                    }

                    List<string> allGroups = GroupsHolding(c, unlocked, selectableOnly: true);

                    if (allGroups.Count == 0)
                    {
                        c.Write(CadTexts.Get("cmd.groups.no-groups-found"));
                        yield break;
                    }

                    yield return CadPrompt.ForKeyword(
                        CadTexts.Plural("cmd.groups.explode-groups", allGroups.Count),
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
                    DxfGroup named = null;

                    foreach (
                        CadPrompt prompt in AskGroup(c, CadTexts.Get("cmd.groups.enter-a-group-name-or"), g =>
                            named = g
                        )
                    )
                    {
                        yield return prompt;
                    }

                    if (named == null)
                    {
                        yield break;
                    }

                    groups.Add(named.Name);
                    break;
                }

                if (c.Input.Is("Previous"))
                {
                    groups.AddRange(GroupsFromPrevious(c, out onePicked));
                    continue;
                }

                if (c.Input.Kind == CadInputKind.Selection)
                {
                    groups.AddRange(GroupsToUngroup(c, c.Input.Handles, out onePicked));

                    if (groups.Count == 0)
                    {
                        c.Write(CadTexts.Get("cmd.groups.object-is-not-a-member-of"));
                    }

                    continue;
                }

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
                yield return CadPrompt
                    .ForKeyword(
                        CadTexts.Get("cmd.groups.object-is-a-member-of-more"),
                        new[] { "Accept", "Next" },
                        "Accept"
                    )
                    .WithoutColon();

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

        private static IEnumerable<CadPrompt> AskNewGroupName(
            CadCommandContext c,
            string message,
            Action<string> take,
            string defaultName = null,
            bool spaceBeforeColon = false,
            bool exitOnExisting = false
        )
        {
            while (true)
            {
                CadPrompt prompt = CadPrompt.ForKeywordOrText(message, new[] { "?" }, defaultName);

                if (spaceBeforeColon && string.IsNullOrEmpty(defaultName))
                {
                    prompt = prompt.WithSpaceBeforeColon();
                }

                yield return prompt;

                if (c.Input.Is("?"))
                {
                    foreach (CadPrompt listPrompt in ListGroups(c))
                    {
                        yield return listPrompt;
                    }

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
                    c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                    continue;
                }

                if (FindGroup(c, typed) != null)
                {
                    if (exitOnExisting)
                    {
                        yield break;
                    }

                    c.Write(CadTexts.Format("cmd.groups.group-already-exists", typed));
                    continue;
                }

                take(typed);
                yield break;
            }
        }

        private static IEnumerable<CadPrompt> CreateGroupTyped(CadCommandContext c)
        {
            bool given = false;
            bool redefine = false;
            string name = null;

            while (!given)
            {
                yield return CadPrompt.ForKeywordOrText(
                    CadTexts.Get("cmd.groups.enter-a-group-name-or"),
                    new[] { "?" },
                    null
                );

                if (c.Input.Is("?"))
                {
                    foreach (CadPrompt listPrompt in ListGroups(c))
                    {
                        yield return listPrompt;
                    }

                    continue;
                }

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                string typed = c.Input.Text.Trim();

                if (typed == "*")
                {
                    name = null;
                    given = true;
                    break;
                }

                if (!IsGroupName(typed))
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                    continue;
                }

                if (FindGroup(c, typed) != null)
                {
                    c.Write(CadTexts.Format("cmd.groups.group-already-exists", typed));
                    yield return CadPrompt
                        .ForKeyword(CadTexts.Get("cmd.groups.redefine-it"), Array.Empty<string>(), "N")
                        .Hiding("Yes", "No")
                        .WithoutColon();

                    if (!c.Input.Is("Yes"))
                    {
                        yield break;
                    }

                    redefine = true;
                }

                name = typed;
                given = true;
            }

            yield return CadPrompt.ForString(CadTexts.Get("cmd.groups.enter-a-group-description")).AllowingSpaces();
            string description = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count > 0)
            {
                MakeGroup(c, name, description, c.Selected, announce: false, redefine: redefine);
            }
        }

        private static IEnumerable<CadPrompt> ListGroups(CadCommandContext c)
        {
            yield return CadPrompt.ForString(CadTexts.Get("cmd.groups.enter-group-name-s-to-list"), "*");
            WriteGroups(
                c,
                c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text.Trim() : "*"
            );
        }

        private static IEnumerable<CadPrompt> RenameGroup(CadCommandContext c)
        {
            DxfGroup group = null;

            foreach (
                CadPrompt prompt in AskGroup(c, CadTexts.Get("cmd.groups.enter-a-group-name-to-rename"), g => group = g)
            )
            {
                yield return prompt;
            }

            if (group == null)
            {
                yield break;
            }

            foreach (CadPrompt prompt in RenameKnownGroup(c, group.Name, null, defaultName: null, exitOnExisting: true))
            {
                yield return prompt;
            }
        }

        /// <summary>Asks the new name of a group ("Enter a new name for group or [?] :") and renames it; <paramref name="renamed"/> is told the name it has then.</summary>
        private static IEnumerable<CadPrompt> RenameKnownGroup(
            CadCommandContext c,
            string old,
            Action<string> renamed,
            string defaultName = null,
            bool exitOnExisting = false
        )
        {
            string name = null;

            foreach (
                CadPrompt prompt in AskNewGroupName(
                    c,
                    CadTexts.Get("cmd.groups.enter-a-new-name-for-group"),
                    n => name = n,
                    defaultName: defaultName,
                    spaceBeforeColon: string.IsNullOrEmpty(defaultName),
                    exitOnExisting: exitOnExisting
                )
            )
            {
                yield return prompt;
            }

            if (name == null)
            {
                yield break;
            }

            CadEditResult result = c.Apply(
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Group", old, name) { DrawsNothing = true },
                },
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

            foreach (CadPrompt prompt in AskGroup(c, CadTexts.Get("cmd.groups.enter-a-group-name-or"), g => group = g))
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
                ExplodeGroups(c, new[] { name }, announce: false);
                yield break;
            }

            if (option == "Selectable")
            {
                bool selectable = group.Selectable;
                string question = selectable
                    ? CadTexts.Get("cmd.groups.this-group-is-selectable-do-you")
                    : CadTexts.Get("cmd.groups.this-group-is-not-selectable-do");
                yield return CadPrompt
                    .ForKeyword(question, new[] { "Yes", "No" }, "Y")
                    .WithWordsAfterKeywords("?")
                    .WithoutColon();

                if (c.Input.Is("Yes"))
                {
                    c.Apply(
                        new[]
                        {
                            new CadEditRecord(
                                CadEditRecordKind.TableChanged,
                                null,
                                "Group selectable", // not translated: the name of an edit, read by programs
                                name,
                                YesNoText(!selectable)
                            )
                            {
                                DrawsNothing = true,
                            },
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
            c.Write(
                add
                    ? CadTexts.Get("cmd.groups.select-objects-to-add-to-group")
                    : CadTexts.Get("cmd.groups.select-objects-to-remove-from-group")
            );
            DxfGroup target = FindGroup(c, name);
            var inGroup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (target != null)
            {
                foreach (DxfEntity member in target.GetAllEntityIds())
                {
                    if (member.Handle != null)
                    {
                        inGroup.Add(member.Handle);
                    }
                }
            }

            if (add)
            {
                // AutoCAD 2021 keeps PICKSTYLE bit 1 active while adding objects to a group and counts existing members as duplicates immediately.
                yield return CadPrompt.ForSelection(CadTexts.Get("cmd.common.select-objects")).AddingToGroup(inGroup);
            }
            else
            {
                // Removing picks individual members (PICKSTYLE bit 1 cleared) and filters out non-members per pick.
                int pickStyle = c.Document.PickStyle;
                c.Document.PickStyle = pickStyle & ~1;

                try
                {
                    yield return CadPrompt
                        .ForSelection(CadTexts.Get("cmd.groups.remove-objects"))
                        .FilteringFound(found => found.FindAll(h => inGroup.Contains(h)))
                        .RemovingFromGroup(inGroup);
                }
                finally
                {
                    c.Document.PickStyle = pickStyle;
                }
            }

            if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.common.nothing-selected"));
                yield break;
            }

            c.ClearsSelection = true;
            ChangeMembers(c, name, add, c.Input.Handles);
        }

        /// <summary>Adds objects to a group, or removes them from it, one edit: those it holds already, or does not, passed over.</summary>
        private static void ChangeMembers(CadCommandContext c, string name, bool add, IReadOnlyList<string> picked)
        {
            DxfGroup existing = FindGroup(c, name);
            var handles = new List<string>();

            foreach (string handle in picked)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity != null && existing != null && existing.Has(entity) != add)
                {
                    handles.Add(handle);
                }
            }

            if (handles.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.common.nothing-selected"));
                return;
            }

            handles.Sort(StringComparer.OrdinalIgnoreCase);
            c.Apply(
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        "Group " + (add ? "add" : "remove"), // not translated: the name of an edit, read by programs
                        name,
                        string.Join(",", handles)
                    )
                    {
                        DrawsNothing = true,
                    },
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
                        CadLeaderNotes.FollowKept(s, entities);
                    }
                    else
                    {
                        target.Remove(entities);
                    }
                }
            );
        }

        /// <summary>-GROUP Order: reverses member order via Reverse order or transfers a range between positions.</summary>
        private static IEnumerable<CadPrompt> OrderGroup(CadCommandContext c, string name)
        {
            int count = FindGroup(c, name).NumEntities;

            if (count < 2)
            {
                c.Write(CadTexts.Get("cmd.groups.less-than-2-members-nothing-to"));
                yield break;
            }

            string last = (count - 1).ToString(CultureInfo.InvariantCulture);
            int from;

            while (true)
            {
                yield return CadPrompt
                    .ForInteger(
                        CadTexts.Format("cmd.groups.enter-position-number-of-the-object", last),
                        new[] { "Reverse order" }
                    )
                    .BreakingBeforeKeywords();

                if (c.Input.Is("Reverse order"))
                {
                    CadEditResult reversed = c.Apply(
                        new[]
                        {
                            new CadEditRecord(CadEditRecordKind.TableChanged, null, "Group order", name, "Reverse") // not translated: the name of an edit, read by programs
                            {
                                DrawsNothing = true,
                            },
                        },
                        s => FindGroup(c, name).Reverse()
                    );

                    if (reversed.Succeeded)
                    {
                        c.Write(CadTexts.Get("cmd.groups.object-order-has-been-reversed"));
                    }

                    yield break;
                }

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                from = (int)c.Input.Number;

                if (from >= 0 && from < count)
                {
                    break;
                }

                c.Write(CadTexts.Format("cmd.groups.requires-a-value-of-0-to", last));
            }

            int to;

            while (true)
            {
                yield return CadPrompt.ForInteger(
                    CadTexts.Format("cmd.groups.enter-new-position-number-for-the", last)
                );

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                to = (int)c.Input.Number;

                if (to >= 0 && to < count)
                {
                    break;
                }

                c.Write(CadTexts.Format("cmd.groups.requires-a-value-of-0-to", last));
            }

            int maxMany = count - Math.Max(from, to);
            string maxManyText = maxMany.ToString(CultureInfo.InvariantCulture);
            int many;

            while (true)
            {
                yield return CadPrompt.ForInteger(
                    CadTexts.Format("cmd.groups.enter-number-of-objects-to-reorder", maxManyText)
                );

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                many = (int)c.Input.Number;

                if (many >= 1 && many <= maxMany)
                {
                    break;
                }

                c.Write(CadTexts.Format("cmd.groups.requires-a-value-of-1-to", maxManyText));
            }

            c.Apply(
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Group order", name, Values(from, to, many)) // not translated: the name of an edit, read by programs
                    {
                        DrawsNothing = true,
                    },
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
                    foreach (CadPrompt listPrompt in ListGroups(c))
                    {
                        yield return listPrompt;
                    }

                    continue;
                }

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                string typed = c.Input.Text.Trim();
                DxfGroup group = FindGroup(c, typed);

                if (group != null)
                {
                    take(group);
                    yield break;
                }

                if (!IsGroupName(typed))
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                    continue;
                }

                c.Write(CadTexts.Format("cmd.groups.group-is-not-defined", typed));
            }
        }

        private static void MakeGroup(
            CadCommandContext c,
            string name,
            string description,
            IReadOnlyList<string> handles,
            bool selectable = true,
            bool announce = true,
            bool redefine = false
        )
        {
            var sorted = new List<string>(handles);
            sorted.Sort(StringComparer.OrdinalIgnoreCase);
            string made = null;
            c.Document.EnsureNamedObjectsDictionary();
            CadEditResult result = c.Apply(
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Group", null, name ?? "*")
                    {
                        DrawsNothing = true,
                    },
                },
                s =>
                {
                    DxfDBDictionary dictionary = s.Database.GroupDictionary;

                    if (dictionary == null)
                    {
                        (
                            s.Database.NamedObjectsDictionary
                            ?? throw new InvalidOperationException(CadTexts.Get("cmd.groups.a-drawing-of-r12-has-no"))
                        ).SetAt("ACAD_GROUP", new DxfDBDictionary());
                        dictionary = s.Database.GroupDictionary;
                    }

                    if (redefine && name != null)
                    {
                        FindGroup(c, name)?.Erase();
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

                    // AutoCAD 2021 makes the leader of a note put in a group again.
                    CadLeaderNotes.FollowKept(s, entities);
                }
            );

            if (result.Succeeded && announce)
            {
                c.Write(
                    name == null
                        ? CadTexts.Get("cmd.groups.unnamed-group-has-been-created")
                        : CadTexts.Format("cmd.groups.group-has-been-created", made)
                );
            }
        }

        /// <summary>
        /// Creates a new anonymous selectable group (<c>*A1</c>, <c>*A2</c>, ...) with an empty description for every
        /// selectable group whose entire non-empty member set was copied together, preserving member order (matching
        /// AutoCAD 2021 for COPY, COPY Array, COPYTOLAYER/-COPYTOLAYER, MIRROR, ROTATE Copy, SCALE Copy, grip copies,
        /// <see cref="CadEditor.Copy{T}"/> and Remote copy).
        /// </summary>
        internal static void TieCopiedGroups(CadEditScope s, IReadOnlyDictionary<string, DxfEntity> copies)
        {
            if (copies == null || copies.Count == 0)
            {
                return;
            }

            DxfDBDictionary dictionary = s.Database.GroupDictionary;

            if (dictionary == null || dictionary.Count == 0)
            {
                return;
            }

            List<KeyValuePair<DxfGroup, List<DxfEntity>>> matched = null;

            foreach (DxfGroup source in s.Document.Groups())
            {
                if (!source.Selectable)
                {
                    continue;
                }

                DxfEntity[] members = source.GetAllEntityIds();

                if (members.Length == 0 || members.Length > copies.Count)
                {
                    continue;
                }

                bool allCopied = true;

                foreach (DxfEntity member in members)
                {
                    if (
                        member == null
                        || string.IsNullOrEmpty(member.Handle)
                        || !copies.TryGetValue(member.Handle, out DxfEntity copied)
                        || copied == null
                        || copied.IsErased
                    )
                    {
                        allCopied = false;
                        break;
                    }
                }

                if (!allCopied)
                {
                    continue;
                }

                var copiedMembers = new List<DxfEntity>(members.Length);

                foreach (DxfEntity member in members)
                {
                    copiedMembers.Add(copies[member.Handle]);
                }

                (matched ?? (matched = new List<KeyValuePair<DxfGroup, List<DxfEntity>>>())).Add(
                    new KeyValuePair<DxfGroup, List<DxfEntity>>(source, copiedMembers)
                );
            }

            if (matched == null)
            {
                return;
            }

            matched.Sort(
                (a, b) =>
                {
                    int byHandle = HandleNumber(a.Key.Handle).CompareTo(HandleNumber(b.Key.Handle));

                    if (byHandle != 0)
                    {
                        return byHandle;
                    }

                    int byName = StringComparer.OrdinalIgnoreCase.Compare(a.Key.Name, b.Key.Name);
                    return byName != 0 ? byName : string.CompareOrdinal(a.Key.Name, b.Key.Name);
                }
            );

            foreach (KeyValuePair<DxfGroup, List<DxfEntity>> pair in matched)
            {
                var group = new DxfGroup(string.Empty, selectable: true);
                dictionary.SetAt("*", group);
                group.Append(pair.Value);
            }
        }

        /// <summary>Whether any existing group in the drawing holds the exact same set of live entities as <paramref name="handles"/>.</summary>
        private static bool HasGroupWithSameObjects(CadCommandContext c, IReadOnlyList<string> handles)
        {
            var wanted = new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase);

            foreach (DxfGroup group in c.Document.Groups())
            {
                DxfEntity[] members = group.GetAllEntityIds();

                if (members.Length != wanted.Count)
                {
                    continue;
                }

                bool match = true;

                foreach (DxfEntity member in members)
                {
                    if (member.Handle == null || !wanted.Contains(member.Handle))
                    {
                        match = false;
                        break;
                    }
                }

                if (match)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Resolves the <c>Previous</c> hidden option for <c>UNGROUP</c> and <c>GROUPEDIT</c>: inspects only the first live
        /// handle in the previous selection and returns its group(s) with <paramref name="onePick"/> set true.
        /// Writes <c>No previous selection set.</c> when empty or <c>Object is not a member of a group.</c> when that first
        /// object is in no group.
        /// </summary>
        private static List<string> GroupsFromPrevious(CadCommandContext c, out bool onePick)
        {
            List<string> previous = c.Session.PreviousWorkingSpaceHandles();

            if (previous.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.groups.no-previous-selection-set"));
                onePick = false;
                return new List<string>();
            }

            List<string> held = GroupsToUngroup(c, new[] { previous[0] }, out onePick);

            if (held.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.groups.object-is-not-a-member-of"));
            }

            return held;
        }

        private static bool IsUnnamed(DxfGroup group) =>
            group.IsAnonymous || group.Name.StartsWith("*", StringComparison.Ordinal);

        private static void ExplodeGroups(
            CadCommandContext c,
            IReadOnlyList<string> names,
            bool writeCount = false,
            bool announce = true
        )
        {
            var anonymous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string name in names)
            {
                DxfGroup group = FindGroup(c, name);

                if (group != null && IsUnnamed(group))
                {
                    anonymous.Add(name);
                }
            }

            CadEditResult result = c.Apply(
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Ungroup", string.Join(",", names), null)
                    {
                        DrawsNothing = true,
                    },
                },
                s =>
                {
                    foreach (string name in names)
                    {
                        FindGroup(c, name)?.Erase();
                    }
                }
            );

            if (result.Succeeded && announce)
            {
                if (writeCount)
                {
                    c.Write(CadTexts.Plural("cmd.groups.groups-exploded", names.Count));
                }
                else
                {
                    foreach (string name in names)
                    {
                        c.Write(
                            anonymous.Contains(name)
                                ? CadTexts.Get("cmd.groups.group-exploded")
                                : CadTexts.Line("cmd.groups.group-exploded-2", name)
                        );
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
            c.Write(CadTexts.Get("cmd.groups.defined-groups-selectable"));
            List<DxfGroup> named = c.Document.Groups().FindAll(g => !IsUnnamed(g));
            named.Sort((a, b) => CompareGroupNames(a.Name, b.Name));

            foreach (DxfGroup group in named)
            {
                if (!CadWildcard.IsMatch(group.Name, pattern, true))
                {
                    continue;
                }

                string label = group.Name.Length < 32 ? group.Name.PadRight(32) : group.Name + " ";
                c.Write("  " + label + YesNoText(group.Selectable));

                if (group.Description.Length > 0)
                {
                    c.Write(CadTexts.Line("cmd.groups.description", group.Description));
                }
            }
        }

        /// <summary>
        /// Runtime-independent group name sort matching AutoCAD 2021's <c>-GROUP ?</c> order (lowercase-folded ordinal per
        /// character, e.g. <c>$ &lt; - &lt; 0..9 &lt; _ &lt; a..z</c>, so <c>G_NODE</c> precedes <c>GEMPTY</c> and
        /// <c>A-B</c> precedes <c>AA</c> identically on .NET Framework 4.8 and .NET 8, with original-string ordinal tie-break).
        /// </summary>
        private static int CompareGroupNames(string a, string b)
        {
            int min = Math.Min(a.Length, b.Length);

            for (int i = 0; i < min; i++)
            {
                char ca = char.ToLowerInvariant(a[i]);
                char cb = char.ToLowerInvariant(b[i]);

                if (ca != cb)
                {
                    return ca.CompareTo(cb);
                }
            }

            if (a.Length != b.Length)
            {
                return a.Length.CompareTo(b.Length);
            }

            return string.CompareOrdinal(a, b);
        }

        private static bool IsGroupName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 31)
            {
                return false;
            }

            for (int i = 0; i < name.Length; i++)
            {
                char ch = name[i];

                if (!char.IsLetterOrDigit(ch) && ch != '$' && ch != '-' && ch != '_')
                {
                    return false;
                }
            }

            return true;
        }

        private static string YesNoText(bool value) => value ? "Yes" : "No";
    }
}
