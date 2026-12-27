using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An edit places the records of blocks made in code together at its end; what the drawing writes is what it wrote when
    /// each was placed alone.
    /// </summary>
    public class PlaceTogetherEditTests
    {
        // The handles of the records of model and paper space as a saved text has them.
        private static List<string> Written(CadDocument document, string type)
        {
            string[] lines = document.Database.ToText().Replace("\r", string.Empty).Split('\n');
            var handles = new List<string>();

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (lines[i].Trim() != "0" || lines[i + 1] != type)
                {
                    continue;
                }

                for (int j = i + 2; j + 1 < lines.Length && lines[j].Trim() != "0"; j += 2)
                {
                    if (lines[j].Trim() == "5")
                    {
                        handles.Add(lines[j + 1].Trim());
                        break;
                    }
                }
            }

            return handles;
        }

        [Theory]
        [InlineData(1)]
        [InlineData(3)]
        public void OopsInALayoutMadeThisSessionWritesEachEntityOnce(int erased)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYOUT", "N", "Plan", "(setvar \"CTAB\" \"Plan\")");

            for (int i = 0; i < 3; i++)
            {
                Run(session, "LINE", P(0, i), P(10, i), Enter);
            }

            List<string> drawn = Written(document, "LINE");
            Assert.Equal(3, drawn.Count);
            string[] taken = drawn.Take(erased).ToArray();

            Run(session, "ERASE", taken, Enter);
            Assert.Equal(3 - erased, Written(document, "LINE").Count);
            Run(session, "OOPS");

            Assert.Equal(drawn, Written(document, "LINE"));
            Run(session, "U");
            Assert.Equal(3 - erased, Written(document, "LINE").Count);
            Run(session, "REDO");
            Assert.Equal(drawn, Written(document, "LINE"));
        }
    }
}
