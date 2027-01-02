using System.Collections.Generic;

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
                yield return CadPrompt.ForString(CadTexts.Get("cmd.multiple.enter-command-name-to-repeat"));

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

            if (!c.Session.IsKnownCommand(name, out string unknown))
            {
                c.Write(unknown);
                yield break;
            }

            c.Session.Repeat(name);
        }
    }
}
