using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Regression tests for audit39 findings in Dimension text overrides/tolerances/prefixes, DIMEDIT/DIMTEDIT, and -TABLE.</summary>
    public sealed class Audit39DimTableTests
    {
        private static CadDocument DimDoc()
        {
            var db = new DxfDatabase("AC1032");
            db.Dimdec = 4;
            db.Dimtdec = 4;
            db.Dimzin = 0;
            db.Dimtzin = 0;
            db.Dimdsep = '.';
            db.Dimaltf = 25.4;
            db.Dimaltd = 2;
            db.Dimaltz = 0;
            return CadDocument.From(db, "dim39.dxf");
        }

        [Fact]
        public void Row03_DimensionOverridesSpaceSuppressionAltBracketsFirstAngleSplitXAndTolerances()
        {
            CadDocument doc = DimDoc();
            CadCommandSession session = Session(doc);

            // (a) Single space " " suppresses MTEXT completely and leaves dimension line unbroken.
            Run(session, "DIMLINEAR", P(0, 0), P(10, 0), "T", " ", P(5, 30));
            DxfDimension spaceDim = doc.Database.ModelSpace.OfType<DxfDimension>().Last();
            Assert.Empty(spaceDim.DimBlock.OfType<DxfMText>());

            // (c) "<> and <>" replaces only the first "<>".
            Run(session, "DIMLINEAR", P(0, 0), P(10, 0), "T", "<> and <>", P(5, 35));
            DxfDimension twoAngles = doc.Database.ModelSpace.OfType<DxfDimension>().Last();
            Assert.Equal("10.0000 and <>", twoAngles.DimBlock.OfType<DxfMText>().Single().Contents);

            // (b) DIMALT=1 with "<> (alt: [])" puts primary in <> and " [254.00]" in [].
            doc.Database.Dimalt = true;
            Run(session, "DIMLINEAR", P(0, 0), P(10, 0), "T", "<> (alt: [])", P(5, 40));
            DxfDimension altBrackets = doc.Database.ModelSpace.OfType<DxfDimension>().Last();
            Assert.Equal("10.0000 (alt:  [254.00])", altBrackets.DimBlock.OfType<DxfMText>().Single().Contents);
            doc.Database.Dimalt = false;

            // (d) "<>\XBelow" splits into 2 MTEXTs: above and below the dimension line.
            Run(session, "DIMLINEAR", P(0, 0), P(10, 0), "T", "<>\\XBelow", P(5, 15));
            DxfDimension splitX = doc.Database.ModelSpace.OfType<DxfDimension>().Last();
            DxfMText[] splitTexts = splitX.DimBlock.OfType<DxfMText>().OrderByDescending(m => m.Location.Y).ToArray();
            Assert.Equal(2, splitTexts.Length);
            Assert.Equal("10.0000", splitTexts[0].Contents);
            Assert.Equal("Below", splitTexts[1].Contents);
            Assert.True(splitTexts[0].Location.Y > 15.0);
            Assert.True(splitTexts[1].Location.Y < 15.0);

            // (e) DIMTOL=1 symmetric, deviation, and DIMLIM=1 limits.
            doc.Database.Dimtol = true;
            doc.Database.Dimtp = 0.2;
            doc.Database.Dimtm = 0.2;
            doc.Database.Dimtfac = 1.0;
            Run(session, "DIMLINEAR", P(0, 0), P(10, 0), P(5, 65));
            DxfDimension tolSym = doc.Database.ModelSpace.OfType<DxfDimension>().Last();
            Assert.Contains("10.0000\u00B10.2000", tolSym.DimBlock.OfType<DxfMText>().Single().Contents);

            doc.Database.Dimtp = 0.2;
            doc.Database.Dimtm = 0.1;
            doc.Database.Dimtfac = 0.7;
            Run(session, "DIMLINEAR", P(0, 0), P(10, 0), P(5, 60));
            DxfDimension tolDev = doc.Database.ModelSpace.OfType<DxfDimension>().Last();
            string devText = tolDev.DimBlock.OfType<DxfMText>().Single().Contents;
            Assert.Contains("10.0000", devText);
            Assert.Contains("\\S+0.2000^-0.1000;", devText);

            doc.Database.Dimtol = false;
            doc.Database.Dimlim = true;
            Run(session, "DIMLINEAR", P(0, 0), P(10, 0), P(5, 70));
            DxfDimension limDim = doc.Database.ModelSpace.OfType<DxfDimension>().Last();
            Assert.Contains("\\S10.2000^9.9000;", limDim.DimBlock.OfType<DxfMText>().Single().Contents);
            doc.Database.Dimlim = false;
        }

        [Fact]
        public void Row16_DashTableMatchesAutoCadBannerPromptsAndPositiveValidationLoops()
        {
            CadDocument doc = DimDoc();
            CadCommandSession session = Session(doc);

            Run(session, "-TABLE", "0");
            Assert.Contains(session.History, l =>
                l.Contains("Current table style: Standard  Cell width: 63.5000  Cell height: 1 line(s)")
            );
            Assert.Contains(session.History, l => l.Contains("Value must be positive and nonzero."));
            Assert.Contains("Enter number of columns", session.PromptText);

            Run(session, "-1");
            Assert.Contains("Enter number of columns", session.PromptText);

            Run(session, "3", "0");
            Assert.Contains("Enter number of rows", session.PromptText);

            Run(session, "4", "W", "0");
            Assert.Contains(session.History, l => l.Contains("Value must be positive and nonzero."));
            Assert.Contains("Enter cell width", session.PromptText);

            Run(session, "-5");
            Assert.Contains("Enter cell width", session.PromptText);

            Run(session, "20", "H", "0");
            Assert.Contains("Enter minimum cell height", session.PromptText);

            Run(session, "2", P(0, 0));
            Assert.False(session.IsRunning);
            DxfTable table = Assert.Single(doc.Database.ModelSpace.OfType<DxfTable>());
            Assert.Equal(3, table.NumColumns);
            Assert.Equal(20.0, table.ColumnWidth(0), 6);
        }

        [Fact]
        public void Row23_DimensionAltSpaceDiameterSymbolAndRadiusDiameterConsoleOutput()
        {
            CadDocument doc = DimDoc();
            doc.Database.Dimalt = true;
            CadCommandSession session = Session(doc);

            // (a) DIMALT=1 separates primary and [alternate] with a space.
            Run(session, "DIMLINEAR", P(0, 0), P(10, 0), P(5, 5));
            DxfDimension altDim = doc.Database.ModelSpace.OfType<DxfDimension>().Last();
            Assert.Equal("10.0000 [254.00]", altDim.DimBlock.OfType<DxfMText>().Single().Contents);
            doc.Database.Dimalt = false;

            // (b) & (c) DIMRADIUS / DIMDIAMETER console prints pure measurement; DIMDIAMETER block uses U+2205.
            var circle = new DxfCircle(new GeoPoint3(50, 0, 0), new GeoVector3(0, 0, 1), 10.0);
            doc.Database.ModelSpace.AppendEntity(circle);

            int beforeRad = session.History.Count;
            Run(session, "DIMRADIUS", new[] { circle.Handle }, P(65, 5));
            Assert.Contains(session.History.Skip(beforeRad), l => l == "Dimension text = 10.0000");

            int beforeDia = session.History.Count;
            Run(session, "DIMDIAMETER", new[] { circle.Handle }, P(65, 15));
            Assert.Contains(session.History.Skip(beforeDia), l => l == "Dimension text = 20.0000");
            DxfDiametricDimension dia = doc.Database.ModelSpace.OfType<DxfDiametricDimension>().Single();
            Assert.Equal("\u220520.0000", dia.DimBlock.OfType<DxfMText>().Single().Contents);
        }

        [Fact]
        public void Row24_DimTEditRetriesAfterNonDimensionAndInvalidAngle()
        {
            CadDocument doc = DimDoc();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0));
            doc.Database.ModelSpace.AppendEntity(line);
            CadCommandSession session = Session(doc);

            Run(session, "DIMLINEAR", P(0, 10), P(10, 10), P(5, 15));
            DxfDimension dim = doc.Database.ModelSpace.OfType<DxfDimension>().Single();

            // Selecting a LINE must write error and loop "Select dimension:" instead of exiting.
            Run(session, "DIMTEDIT", new[] { line.Handle });
            Assert.True(session.IsRunning);
            Assert.Contains("Select dimension", session.PromptText);

            // Selecting the dimension then Angle -> invalid text -> valid angle succeeds.
            Run(session, new[] { dim.Handle }, "A", "abc");
            Assert.True(session.IsRunning);
            Assert.Contains("Specify angle for dimension text", session.PromptText);

            Run(session, "30");
            Assert.False(session.IsRunning);
            Assert.Equal(Math.PI / 6.0, Entity<DxfDimension>(doc, dim.Handle).TextRotation, 4);
        }
    }
}
