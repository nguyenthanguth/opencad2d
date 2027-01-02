using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// What PLOTSTYLE hands the window: the dialog Current Plot Style (no objects selected) or Select Plot Style (objects
    /// selected), which the window fills and closes with an action. The command then makes the changes, one undo step.
    /// </summary>
    public sealed class CadPlotStyleRequest
    {
        internal CadPlotStyleRequest(CadDocument document, IReadOnlyList<string> handles)
        {
            Document = document;
            Handles = handles;
        }

        /// <summary>Gets the drawing, one of named plot styles.</summary>
        public CadDocument Document { get; }

        /// <summary>Gets the handles of the objects selected before PLOTSTYLE, whose plot style is set; none where CPLOTSTYLE is.</summary>
        public IReadOnlyList<string> Handles { get; }

        /// <summary>Gets or sets how the dialog closed: OK makes the changes, Cancel none.</summary>
        public CadDialogAction Action { get; set; } = CadDialogAction.Cancel;

        /// <summary>Gets or sets the plot style chosen, as ByLayer, Normal or a style's name; null to leave it as it is.</summary>
        public string PlotStyle { get; set; }

        /// <summary>Gets or sets the plot style table chosen for the current layout, a file name as <c>office.stb</c>, empty for none; null to leave it.</summary>
        public string StyleSheet { get; set; }
    }

    /// <summary>
    /// CPLOTSTYLE, the plot style new objects take, and the commands PLOTSTYLE and -PLOTSTYLE that set it. A drawing of named
    /// plot styles reads ByLayer until it is set to ByBlock, Normal or a style of the layout's plot style table
    /// (<see cref="CadCurrentPlotStyle"/>); one plotted by colour reads ByColor and refuses every change.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string PlotStyleReadOnlyReason = CadTexts.Get(
            "cmd.plot-style.cannot-change-cplotstyle-while-in-color"
        );

        private static readonly string[] PlotStyleColorDependentNote =
        {
            CadTexts.Get("cmd.plot-style.plot-styles-are-mapped-to-an"),
            CadTexts.Get("cmd.plot-style.plot-style-mode-change-the-color"),
            CadTexts.Get("cmd.plot-style.style-editor-to-change-the-properties"),
            CadTexts.Get("cmd.plot-style.plot-style-table-attached-to-your"),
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
                return CadTexts.Format(
                    "cmd.plot-style.is-not-defined-in-active-plot",
                    typed,
                    table.Length == 0 ? CadTexts.Get("ui.common.none") : table
                );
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
        /// PLOTSTYLE: in a drawing of named plot styles the window's Current Plot Style dialog, or Select Plot Style with objects
        /// selected. OK changes the current layout's plot style table and the plot style, one undo step. With no window, FILEDIA
        /// or CMDDIA 0, or run by a routine, a script or a program, and in a drawing plotted by colour, -PLOTSTYLE's prompts.
        /// </summary>
        private static IEnumerable<CadPrompt> PlotStyleDialog(CadCommandContext c)
        {
            if (!c.Database.PlotStyleMode && c.Session.FileDialogs && Kept(c.Session, "cmddia", 1.0) != 0.0)
            {
                var request = new CadPlotStyleRequest(c.Document, c.PreSelected);

                if (c.Session.Request("PLOTSTYLE", c.Document, request))
                {
                    if (request.Action == CadDialogAction.Ok)
                    {
                        ApplyPlotStyle(c, request);
                    }

                    yield break;
                }
            }

            foreach (CadPrompt prompt in PlotStyleTyped(c))
            {
                yield return prompt;
            }
        }

        /// <summary>The changes of the PLOTSTYLE dialog's OK: the table first, so that its styles can be taken.</summary>
        private static void ApplyPlotStyle(CadCommandContext c, CadPlotStyleRequest request)
        {
            CadSpace space = c.Document.CurrentSpace;
            string table = request.StyleSheet;
            c.Session.OpenUndoStep();

            if (
                table != null
                && CadPlotSettings.LayoutOf(c.Document, space) != null
                && !string.Equals(table, CadCurrentPlotStyle.TableName(c.Document), StringComparison.OrdinalIgnoreCase)
            )
            {
                c.Apply(CadPlotSettings.Planned(space), s =>
                    CadPlotSettings.LayoutOf(s.Document, s.Document.CurrentSpace).CurrentStyleSheet = table
                );
            }

            if (request.PlotStyle == null)
            {
                return;
            }

            if (request.Handles.Count == 0)
            {
                string refused = CurrentPlotStyleTyped(c, request.PlotStyle);

                if (refused != null)
                {
                    c.Write(refused);
                }

                return;
            }

            IReadOnlyList<string> open = c.Unlocked(request.Handles);

            // With every object on a locked layer there is none left to set, and none is not the drawing's own setting.
            if (open.Count > 0)
            {
                CadEditResult result = CadPropertyEditor.Set(c.Document, open, "Plot style", request.PlotStyle); // not translated: a property's name, handed to the editor

                if (!result.Succeeded)
                {
                    c.Write(result.Message);
                }
            }
        }

        /// <summary>
        /// -PLOTSTYLE, and PLOTSTYLE where there is no dialog: says the current plot style and asks "Enter an option [?/Current]:", ? listing
        /// ByLayer, ByBlock, Normal and the styles of the layout's table, Current asking "Set current plot style:" until a name
        /// is taken or Enter is pressed. Enter at the option ends it. A drawing plotted by colour only says why it has none.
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
                c.Write(CadTexts.Line("cmd.plot-style.current-plot-style-is", CadCurrentPlotStyle.Text(c.Database)));
                yield return CadPrompt.ForKeyword(CadTexts.Get("cmd.common.enter-an-option"), new[] { "?", "Current" });

                if (c.Input.Is("?"))
                {
                    c.Write(CadTexts.Get("cmd.plot-style.plot-styles"));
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
                    yield return CadPrompt
                        .ForString(CadTexts.Get("cmd.plot-style.set-current-plot-style"))
                        .AllowingSpaces();

                    if (c.Input.Kind != CadInputKind.Text)
                    {
                        break;
                    }

                    if (!CadCurrentPlotStyle.Find(c.Document, c.Input.Text, out string name))
                    {
                        c.Write(CadTexts.Get("cmd.common.unknown-plot-style"));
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
