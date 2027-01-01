using System.Collections.Generic;

namespace OpenCAD2D
{
    /// <summary>HELP, which F1 runs: the guide, opened by the window at the page of the command running.</summary>
    internal static partial class CadCommands
    {
        private static void AddHelpTo(CadCommandRegistry registry) => registry.Add(new CadCommand("HELP", Help));

        /// <summary>HELP: asks the window to open the guide; with no window, writes its address.</summary>
        private static IEnumerable<CadPrompt> Help(CadCommandContext c)
        {
            if (!c.Session.ShowHelp())
            {
                c.Write(CadTexts.Format("cmd.help.the-guide-is-at", c.Session.HelpAddress()));
            }

            yield break;
        }
    }
}
