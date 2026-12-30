using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// U to the start gives the first drawing to the byte and REDO to the end the last, where a first step switched to a layout:
    /// the switch writes the tile mode and the paper limits a new drawing's header does not hold, which U of a step of settings
    /// left there (LINE, U to the start was right; the switch alone, or a form of AutoLISP joined to it, was not).
    /// </summary>
    public class UndoToStartTests
    {
        /// <summary>The drawing as a DXF writes it, but what a save writes of its own: the times, the GUIDs and the handles' seed.</summary>
        private static string Text(CadDocument document)
        {
            var bytes = new MemoryStream();
            document.Database.Save(bytes);
            string[] lines = Encoding.UTF8.GetString(bytes.ToArray()).Replace("\r", "").Split('\n');

            for (int i = 0; i + 2 < lines.Length; i++)
            {
                string name = lines[i].Trim();

                if (
                    name
                    is "$TDCREATE"
                        or "$TDUCREATE"
                        or "$TDUPDATE"
                        or "$TDUUPDATE"
                        or "$TDINDWG"
                        or "$TDUSRTIMER"
                        or "$FINGERPRINTGUID"
                        or "$VERSIONGUID"
                        or "$HANDSEED"
                )
                {
                    lines[i + 2] = string.Empty;
                }
            }

            return string.Join("\n", lines);
        }

        private static void Feed(CadCommandSession session, string lines)
        {
            foreach (string line in lines.Split('|'))
            {
                if (line.Length == 0)
                {
                    session.Enter();
                }
                else
                {
                    session.Feed(line);
                }
            }
        }

        [Theory]
        [InlineData("(setvar \"CTAB\" \"Layout1\")")]
        [InlineData("(command \"_.LAYOUT\" \"_S\" \"Layout1\")")]
        [InlineData("CTAB|Layout1")]
        [InlineData("(setvar \"CTAB\" \"Layout1\")|(setvar \"LTSCALE\" 6)")]
        [InlineData("UNDO|BE|(setvar \"CTAB\" \"Layout1\")|ORTHOMODE|1|UNDO|E")]
        [InlineData("(setvar \"CTAB\" \"Layout1\")|(if (entlast) (entdel (entlast)))")]
        [InlineData(
            "LINE|0,0|1,1||(setvar \"CTAB\" \"Layout1\")|(setvar \"CTAB\" \"Model\")|(setvar \"CTAB\" \"Layout1\")"
        )]
        [InlineData(
            "UNDO|BE|(entmake '((0 . \"LINE\") (10 1.0 2.0 0.0) (11 4.0 5.0 0.0)))|(setvar \"CTAB\" \"Layout1\")|UNDO|E"
        )]
        public void UToTheStart_GivesTheFirstDrawing_AndRedoTheLast(string typed)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            string start = Text(document);

            Feed(session, typed);
            string end = Text(document);
            int undone = 0;

            while (document.CanUndo)
            {
                Assert.True(document.Undo());
                undone++;
            }

            Assert.Equal(start, Text(document));

            for (int i = 0; i < undone; i++)
            {
                Assert.True(document.Redo());
            }

            Assert.Equal(end, Text(document));
        }
    }
}
