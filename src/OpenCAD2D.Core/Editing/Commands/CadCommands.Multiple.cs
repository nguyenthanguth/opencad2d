using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D
{
    /// <summary>
    /// MULTIPLE: asks "Enter command name to repeat:" and starts that command again each time it ends, until Esc ends it. A
    /// command that ends having asked nothing, or by an error, ends the repetition too, as a command of the wrong name does
    /// with AutoCAD's own "Unknown command".
    /// </summary>
    internal static partial class CadCommands
    {
        private static IEnumerable<CadPrompt> Multiple(CadCommandContext c)
        {
            while (true)
            {
                yield return CadPrompt.ForString("Enter command name to repeat");

                if (
                    c.Input.Kind == CadInputKind.None
                    || (c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length == 0)
                )
                {
                    c.Write("MULTIPLE");
                    continue;
                }

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                break;
            }

            string name = c.Input.Text.Trim();
            string stripped = name.TrimStart('_', '.');
            bool known =
                stripped.Length > 0
                && (
                    c.Session.Registry.Find(stripped) != null
                    || c.Session.Registry.FindVariable(stripped) != null
                    || c.Session.LispCommandNames.Any(n =>
                        string.Equals(n, stripped, StringComparison.OrdinalIgnoreCase)
                    )
                );

            if (!known)
            {
                c.Write("Unknown command \"" + name + "\".  Press F1 for help.");
                yield break;
            }

            c.Session.Repeat(name);
        }
    }
}
