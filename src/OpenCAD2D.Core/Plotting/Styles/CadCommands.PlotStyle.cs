using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// CPLOTSTYLE, the plot style new objects take, and the commands PLOTSTYLE and -PLOTSTYLE that set it. A drawing of named
    /// plot styles reads ByLayer until it is set to ByBlock, Normal or a style of the layout's plot style table
    /// (<see cref="CadCurrentPlotStyle"/>); one plotted by colour reads ByColor and refuses every change.
    /// </summary>
    internal static partial class CadCommands
    {
        private const string PlotStyleReadOnlyReason = "Cannot change CPLOTSTYLE while in color-dependent mode.";

        private static readonly string[] PlotStyleColorDependentNote =
        {
            "Plot styles are mapped to an object's color property when in color-dependent",
            "plot style mode.  Change the color to change the plot style, or use the plot",
            "style editor to change the properties of color dependent plot styles in the",
            "plot style table attached to your drawing.",
        };

        private static CadSystemVariable CurrentPlotStyleVariable() =>
            CadSystemVariable
                .Text("CPLOTSTYLE", true, s => CadCurrentPlotStyle.Text(s.Document.Database), CurrentPlotStyleTyped)
                .AllowingSpaces()
                .ReadOnlyWhen(s => s.Document.Database.PlotStyleMode, PlotStyleReadOnlyReason);

        /// <summary>
        /// CPLOTSTYLE set by SETVAR: ByLayer, ByBlock, Normal or a style of the layout's plot style table, letters of either case
        /// the same. A name that is none is refused as AutoCAD refuses it, naming the table.
        /// </summary>
        private static string CurrentPlotStyleTyped(CadCommandContext c, string typed)
        {
            if (c.Database.PlotStyleMode)
            {
                return PlotStyleReadOnlyReason;
            }

            if (!CadCurrentPlotStyle.Find(c.Document, typed, out string name))
            {
                string table = CadCurrentPlotStyle.TableName(c.Document);
                return "\""
                    + typed
                    + "\" is not defined in active plot style table <\""
                    + (table.Length == 0 ? "None" : table)
                    + "\">.\nCannot set CPLOTSTYLE to that value.\n*Invalid*";
            }

            if (!string.Equals(name, CadCurrentPlotStyle.Text(c.Database), StringComparison.Ordinal))
            {
                c.Apply(new[] { CadCurrentPlotStyle.Record(c.Database, name) }, s =>
                    CadCurrentPlotStyle.Write(s.Database, name)
                );
            }

            return null;
        }

        /// <summary>
        /// -PLOTSTYLE, and PLOTSTYLE for now: says the current plot style and asks "Enter an option [?/Current]:", ? listing
        /// ByLayer, ByBlock, Normal and the styles of the layout's table, Current asking "Set current plot style:" until a name
        /// is taken or Enter is pressed. Enter at the option ends it. A drawing plotted by colour only says why it has none.
        /// AutoCAD's PLOTSTYLE shows the Current Plot Style dialog instead; the dialog is not built yet, so PLOTSTYLE asks the same.
        /// </summary>
        private static IEnumerable<CadPrompt> PlotStyleTyped(CadCommandContext c)
        {
            if (c.Database.PlotStyleMode)
            {
                foreach (string line in PlotStyleColorDependentNote)
                {
                    c.Write(line);
                }

                yield break;
            }

            while (true)
            {
                c.Write("Current plot style is \"" + CadCurrentPlotStyle.Text(c.Database) + "\"");
                yield return CadPrompt.ForKeyword("Enter an option", new[] { "?", "Current" });

                if (c.Input.Is("?"))
                {
                    c.Write("Plot Styles:");
                    c.Write("-----------------");

                    foreach (string listed in CadCurrentPlotStyle.Names(c.Document))
                    {
                        c.Write(listed);
                    }

                    continue;
                }

                if (!c.Input.Is("Current"))
                {
                    yield break;
                }

                while (true)
                {
                    yield return CadPrompt.ForString("Set current plot style").AllowingSpaces();

                    if (c.Input.Kind != CadInputKind.Text)
                    {
                        break;
                    }

                    if (!CadCurrentPlotStyle.Find(c.Document, c.Input.Text, out string name))
                    {
                        c.Write("Unknown plot style.");
                        continue;
                    }

                    if (!string.Equals(name, CadCurrentPlotStyle.Text(c.Database), StringComparison.Ordinal))
                    {
                        c.Apply(new[] { CadCurrentPlotStyle.Record(c.Database, name) }, s =>
                            CadCurrentPlotStyle.Write(s.Database, name)
                        );
                    }

                    break;
                }
            }
        }
    }
}
