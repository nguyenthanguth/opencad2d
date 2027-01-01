using System.Collections.Generic;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// GROUPEDIT, as AutoCAD 2021 asks it: "Select group or [Name]:" (an object of the group, or the group by name), then
    /// "Enter an option [Add objects/Remove objects/REName]:" once, exiting after the chosen option finishes. Add keeps
    /// PICKSTYLE expansion while Remove picks objects individually and filters non-members; REName asks
    /// "Enter a new name for group or [?] &lt;currentName&gt;:". A pick that is in no group is told so and the group asked
    /// again. An object in more than one group asks "Object is a member of more than one group [Accept/Next] &lt;Accept&gt;",
    /// as UNGROUP does (checked in accoreconsole), and the one reached is edited.
    /// </summary>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> GroupEdit(CadCommandContext c)
        {
            string name = null;

            while (name == null)
            {
                yield return CadPrompt
                    .ForEntity(CadTexts.Get("cmd.group-edit.select-group"), new[] { "Name" })
                    .Hiding("Previous")
                    .Expecting("Previous");

                if (c.Input.Is("Name"))
                {
                    DxfGroup chosen = null;

                    foreach (
                        CadPrompt prompt in AskGroup(c, CadTexts.Get("cmd.group-edit.enter-a-group-name-or"), g =>
                            chosen = g
                        )
                    )
                    {
                        yield return prompt;
                    }

                    if (chosen == null)
                    {
                        yield break;
                    }

                    name = chosen.Name;
                }
                else if (c.Input.Is("Previous") || c.Input.Kind == CadInputKind.Selection)
                {
                    bool fromPrevious = c.Input.Is("Previous");
                    List<string> held = fromPrevious
                        ? GroupsFromPrevious(c, out bool onePicked)
                        : GroupsToUngroup(c, c.Input.Handles, out onePicked);

                    if (held.Count == 0)
                    {
                        if (!fromPrevious)
                        {
                            c.Write(CadTexts.Get("cmd.group-edit.object-is-not-a-member-of"));
                        }

                        continue;
                    }

                    name = held[0];

                    if (held.Count > 1 && onePicked)
                    {
                        string accepted = null;

                        foreach (CadPrompt prompt in ChooseGroup(c, held, g => accepted = g))
                        {
                            yield return prompt;
                        }

                        if (accepted == null)
                        {
                            yield break;
                        }

                        name = accepted;
                    }
                }
                else
                {
                    yield break;
                }
            }

            DxfGroup target = FindGroup(c, name);

            if (target == null)
            {
                yield break;
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.common.enter-an-option"),
                new[] { "Add objects", "Remove objects", "REName" }
            );

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            IEnumerable<CadPrompt> rest;

            if (c.Input.Is("REName"))
            {
                rest = RenameKnownGroup(c, name, null, defaultName: IsUnnamed(target) ? null : name);
            }
            else
            {
                rest = PickMembers(c, name, c.Input.Is("Add objects"));
            }

            foreach (CadPrompt prompt in rest)
            {
                yield return prompt;
            }
        }
    }
}
