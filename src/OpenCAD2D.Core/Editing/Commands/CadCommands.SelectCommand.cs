using System;
using System.Collections.Generic;

namespace OpenCAD2D
{
    /// <summary>
    /// SELECT: asks "Select objects:" with every way the prompt has (a pick, a window, a crossing, a fence, ALL, Last, Previous,
    /// Remove and Add) until Enter, and keeps what it took as the Previous selection set, for the next command's Previous and
    /// <c>(ssget "_P")</c> (AutoCAD 2021, the L8 measurements m/entmod s1 and s2). Objects on locked layers are kept without a
    /// locked-layer warning (the editing command that later uses Previous reports them). Typed with PICKADD 2, it leaves the
    /// objects selected as the implied set; with PICKADD 0, 1 or 3, or when run by a routine, it leaves nothing selected.
    /// </summary>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> SelectObjectsOnly(CadCommandContext c)
        {
            IReadOnlyList<string> handles;

            if (c.HasPreSelection)
            {
                handles = c.TakePreSelection();
            }
            else
            {
                yield return CadPrompt.ForSelection();
                handles = c.Input.Handles ?? Array.Empty<string>();
            }

            if (!c.Session.RunsForLisp && c.Document.PickAdd == 2)
            {
                c.ClearsSelection = false;
                c.Document.Selection.Set(handles);
            }
            else
            {
                c.ClearsSelection = true;
            }
        }
    }
}
