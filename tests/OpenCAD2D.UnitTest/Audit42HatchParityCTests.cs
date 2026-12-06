using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Parity tests against AutoCAD 2021 for audit42 package hat42c: AREA on hatches, hatch/gradient system variables,
    /// HPNAME parsing, -HATCHEDIT prompts, LIST on hatches, HATCH from AutoLISP, GRADIENT prompt, and EXPLODE messages.
    /// </summary>
    public class Audit42HatchParityCTests
    {
        private static CadDocument Blank() => CadDocument.From(new DxfDatabase("AC1027"), "hat42c.dxf");

        private static CadCommandSession StartSession(CadDocument document = null)
        {
            CadCommandSession session = Session(document ?? Blank());
            session.Tolerance = Tolerance.Default;
            return session;
        }

        private static object LispGet(CadCommandSession session, string name) =>
            session.Registry.FindVariable(name).ValueForLisp(session);

        #region Row 3: AREA on hatches

        [Theory]
        [InlineData(0, "Area = 7300.0000, Perimeter = 760.0000", 7300.0, 760.0)]
        [InlineData(1, "Area = 6400.0000, Perimeter = 640.0000", 6400.0, 640.0)]
        [InlineData(2, "Area = 10000.0000, Perimeter = 400.0000", 10000.0, 400.0)]
        public void Row03_AreaObjectOnHatch_RespectsIslandStyle_AndSetsVariables(
            int islandStyle,
            string expectedLine,
            double expectedArea,
            double expectedPerimeter
        )
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);
            Run(session, "RECTANG", "0,0", "100,100");
            Run(session, "RECTANG", "20,20", "80,80");
            Run(session, "RECTANG", "35,35", "65,65");
            Run(session, "SETVAR", "HPISLANDDETECTION", islandStyle.ToString());
            Run(session, "-HATCH", "10,10", Enter);

            DxfHatch hatch = document.ModelSpace.Block.OfType<DxfHatch>().Single();
            Run(session, "AREA", "O", new[] { hatch.Handle });

            Assert.False(session.IsRunning);
            Assert.Equal(expectedLine, session.History.Last());
            Assert.Equal(expectedArea, (double)LispGet(session, "AREA"), 4);
            Assert.Equal(expectedPerimeter, (double)LispGet(session, "PERIMETER"), 4);
        }

        [Fact]
        public void Row03_AreaObjectOnCircleHatch_AndAddSubtractModes_MatchAutoCad()
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);
            Run(session, "CIRCLE", "50,50", "20");
            Run(session, "RECTANG", "0,0", "10,10");
            Run(session, "-HATCH", "50,50", Enter);
            DxfHatch circleHatch = document.ModelSpace.Block.OfType<DxfHatch>().Single();
            Run(session, "-HATCH", "5,5", Enter);
            DxfHatch squareHatch = document.ModelSpace.Block.OfType<DxfHatch>().Last();

            // AutoCAD 2021 reports "Perimeter" (not "Circumference") even when the hatch boundary is a circle.
            Run(session, "AREA", "O", new[] { circleHatch.Handle });
            Assert.Equal("Area = 1256.6371, Perimeter = 125.6637", session.History.Last());

            // Add and subtract modes accept hatches and update Total area + AREA sysvar.
            Run(
                session,
                "AREA",
                "A",
                "O",
                new[] { circleHatch.Handle },
                Enter,
                "S",
                "O",
                new[] { squareHatch.Handle },
                Enter,
                Enter
            );
            Assert.False(session.IsRunning);
            Assert.Contains("Total area = 1156.6371", session.History);
            Assert.Equal(Math.PI * 400.0 - 100.0, (double)LispGet(session, "AREA"), 4);
        }

        #endregion
    }
}
