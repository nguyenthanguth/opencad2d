using System.ComponentModel;
using ModelContextProtocol.Server;

namespace OpenCAD2D.Mcp
{
    internal sealed partial class DrawingTools
    {
        [McpServerTool(
            Name = "list_drawings",
            ReadOnly = true,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Lists the open drawings, each with its name, file and whether it has unsaved changes; current is true for the one every other tool works on. Attached to an app, they are the app's drawings in the order it lists them; a server that works on a file holds one drawing at most."
        )]
        public DrawingListResult ListDrawings() => _session.RunWithout("list_drawings", () => _session.Drawings());

        [McpServerTool(
            Name = "switch_drawing",
            ReadOnly = false,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Makes another of the open drawings, given by its name or full path as list_drawings gives them, the drawing every other tool works on, and shows it in the app for a server attached to one. A server that works on a file holds one drawing: open_drawing opens another. Refused with --read-only."
        )]
        public DrawingResult SwitchDrawing(
            [Description("The name or the full path of an open drawing.")] string drawing
        ) => _session.RunReplacing("switch_drawing", () => Describe(_session.Switch(drawing)));

        [McpServerTool(
            Name = "close_drawing",
            ReadOnly = false,
            Destructive = true,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Closes the drawing the tools work on (switch_drawing chooses another first). One with unsaved changes is refused unless save is true (saved to its own file first; a drawing with no file is refused: call save with a path) or discard is true (the changes are thrown away). Afterwards a server that works on a file has no drawing open, and one attached to an app works on the drawing the app shows. Refused with --read-only."
        )]
        public ClosedDrawingResult CloseDrawing(
            [Description("True to save the drawing to its own file before it is closed.")] bool save = false,
            [Description("True to throw away unsaved changes.")] bool discard = false
        ) => _session.RunReplacing("close_drawing", () => _session.Close(save, discard));
    }
}
