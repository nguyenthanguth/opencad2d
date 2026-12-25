using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A user parameter of a block changed in the Block Editor moves the geometry and the constraint's dimension with it, as
    /// AutoCAD 2021's does.
    /// </summary>
    public class BlockUserParameterTests
    {
        // A block "B" of a line 56 long under a length d1 = wide*8 of a user parameter wide 7.
        private static CadDocument Blocked(string version, bool level, bool fix, string format = "0")
        {
            var database = new DxfDatabase(version);
            CadDocument document = CadDocument.From(database, "b.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "CONSTRAINTNAMEFORMAT", format, "LINE", P(0, 0), P(56, 0), Enter);

            if (level)
            {
                Run(session, "GCHORIZONTAL", P(10, 0));
            }

            if (fix)
            {
                Run(session, "GCFIX", P(0, 0));
            }

            Run(session, "DCHORIZONTAL", P(0, 0), P(56, 0), P(25, -10), Enter);
            Run(session, "-PARAMETERS", "New", "wide", "7", "-PARAMETERS", "Edit", "d1", "wide*8");
            string[] all = document.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();
            Run(session, "-BLOCK", "B", P(0, 0), all, Enter);
            return document;
        }

        private static DxfLine Line(CadDocument document) =>
            document.Database.BlockTable["B"].OfType<DxfLine>().Single(l => !l.IsErased);

        private static DxfDimension Dimension(CadDocument document) =>
            document.Database.BlockTable["B"].OfType<DxfDimension>().Single(d => !d.IsErased);

        private static void Holds(CadDocument document, double length, string words)
        {
            Assert.Equal(length, Line(document).Length, 6);
            var dimension = (DxfRotatedDimension)Dimension(document);
            Assert.Equal(length, dimension.Measurement, 6);
            Assert.Equal(Line(document).StartPoint.X, dimension.XLine1Point.X, 6);
            Assert.Equal(Line(document).EndPoint.X, dimension.XLine2Point.X, 6);
            Assert.Equal(words, dimension.DimensionText);
        }

        [Theory]
        [InlineData("AC1024", true, true)]
        [InlineData("AC1024", true, false)]
        [InlineData("AC1032", false, false)]
        [InlineData("AC1032", false, true)]
        public void AUserParameterChanged_MovesTheLineAndTheDimension(string version, bool level, bool fix)
        {
            CadDocument document = Blocked(version, level, fix);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-BEDIT", "B");

            CadEditResult result = CadParameters.Edit(document, "wide", "8");

            Assert.True(result.Succeeded, result.Message);
            Holds(document, 64.0, "64");
            // The line's start, the first point of the length, is where it was.
            Assert.Equal(0.0, Line(document).StartPoint.X, 6);

            document.Undo();
            Assert.Equal(56.0, Line(document).Length, 6);
            Assert.Equal(56.0, Dimension(document).Measurement, 6);
            document.Redo();
            Holds(document, 64.0, "64");

            Run(session, "BSAVE", "BCLOSE");
            Holds(document, 64.0, "64");
            Assert.Equal(8.0, document.Database.BlockTable["B"].UserParameters.Single().Value);

            Holds(CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "again.dxf"), 64.0, "64");
            string path = Path.Combine(Path.GetTempPath(), "parameter-" + Guid.NewGuid().ToString("N") + ".dwg");

            try
            {
                DwgWriter.Write(document.Database, path);
                Holds(CadDocument.From(DwgReader.Open(path), "back.dwg"), 64.0, "64");
            }
            finally
            {
                File.Delete(path);
            }

            Assert.Contains("Total errors found 0 fixed 0", Run(Session(document), "AUDIT", "N").History);
        }

        [Fact]
        public void TheTypedCommand_TakesTheParameterToo()
        {
            CadDocument document = Blocked("AC1027", true, false, "2");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "-BEDIT", "B", "-PARAMETERS", "Edit", "wide", "9");

            Holds(document, 72.0, "72");
        }

        [Fact]
        public void AUserParameterRenamed_IsRenamedInTheExpression_TheValueShownStaying()
        {
            CadDocument document = Blocked("AC1027", true, false, "2");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-BEDIT", "B");

            CadEditResult result = CadParameters.Rename(document, "wide", "across");

            Assert.True(result.Succeeded, result.Message);
            Holds(document, 56.0, "56");
            Assert.Equal(
                "across*8",
                CadConstraints.Open(document, document.CurrentSpace).Set.Parameter("d1").Expression
            );
        }

        [Fact]
        public void AValueTheConstraintsCannotTake_IsRefusedAndNothingMoves()
        {
            CadDocument document = Blocked("AC1027", true, true);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-BEDIT", "B");
            string before = document.Database.ToText();

            CadEditResult result = CadParameters.Edit(document, "wide", "-1");

            Assert.False(result.Succeeded);
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void TwoLengthsOfOneParameter_AndAnEndHeldFixed_MoveTogether()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-PARAMETERS", "New", "wide", "7", "LINE", P(0, 0), P(56, 0), Enter);
            Run(session, "LINE", P(0, 20), P(14, 20), Enter, "GCFIX", P(56, 0));
            Run(session, "DCHORIZONTAL", P(0, 0), P(56, 0), P(25, -10), Enter);
            Run(session, "DCHORIZONTAL", P(0, 20), P(14, 20), P(7, 30), Enter);
            Run(session, "-PARAMETERS", "Edit", "d1", "wide*8", "-PARAMETERS", "Edit", "d2", "wide*2");
            string[] all = document.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();
            Run(session, "-BLOCK", "B", P(0, 0), all, Enter, "-BEDIT", "B");

            CadEditResult result = CadParameters.Edit(document, "wide", "8");

            Assert.True(result.Succeeded, result.Message);
            DxfLine[] lines = document.Database.BlockTable["B"].OfType<DxfLine>().Where(l => !l.IsErased).ToArray();
            // The fixed end stands, the other moves.
            Assert.Equal(56.0, lines[0].EndPoint.X, 6);
            Assert.Equal(-8.0, lines[0].StartPoint.X, 6);
            Assert.Equal(0.0, lines[1].StartPoint.X, 6);
            Assert.Equal(16.0, lines[1].EndPoint.X, 6);
            Assert.Equal(
                new[] { "64", "16" },
                document
                    .Database.BlockTable["B"]
                    .OfType<DxfDimension>()
                    .Where(d => !d.IsErased)
                    .Select(d => d.DimensionText)
            );
        }

        [Fact]
        public void Block_LeavesNoPictureOfADimensionUnused()
        {
            CadDocument document = Blocked("AC1027", true, false);

            // The picture of the dimension erased, kept for UNDO, and the one of the block's own.
            string[] pictures = document
                .Database.BlockTable.Where(b => b.Name.StartsWith("*D", StringComparison.Ordinal))
                .Select(b => b.Name)
                .ToArray();
            Assert.Equal(2, pictures.Length);
            Assert.Contains(Dimension(document).DimBlock.Name, pictures);
        }

        // AutoCAD 2021's words of a length of 56 under CONSTRAINTNAMEFORMAT 1: by LUNITS, LUPREC and DIMZIN, whatever the
        // dimension style's places (accoreconsole, DCCONVERT then -PARAMETERS Edit).
        [Theory]
        [InlineData(2, 4, 0, "56.0000", "0.7500")]
        [InlineData(2, 2, 0, "56.00", "0.75")]
        [InlineData(2, 2, 4, "56.00", ".75")]
        [InlineData(2, 2, 8, "56", "0.75")]
        [InlineData(2, 2, 12, "56", ".75")]
        [InlineData(4, 4, 0, "4'-8\"", "3/4\"")]
        [InlineData(4, 4, 1, "4'-8\"", "0'-0 3/4\"")]
        [InlineData(1, 4, 0, "5.6000E+01", "7.5000E-01")]
        public void ALengthsValue_IsShownByTheDrawingsUnits(
            int lunits,
            int luprec,
            int dimzin,
            string made,
            string changed
        )
        {
            CadDocument document = Blank();
            document.Database.Lunits = (short)lunits;
            document.Database.Luprec = (short)luprec;
            document.Database.Dimzin = (short)dimzin;
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "CONSTRAINTNAMEFORMAT", "1", "LINE", P(0, 0), P(56, 0), Enter);
            Run(session, "DCHORIZONTAL", P(0, 0), P(56, 0), P(25, -10), Enter);
            DxfDimension length = document.ModelSpace.Block.OfType<DxfDimension>().Single(d => !d.IsErased);
            Assert.Equal(made, length.DimensionText);

            Run(session, "-PARAMETERS", "Edit", "d1", "0.75");

            Assert.Equal(changed, length.DimensionText);
        }

        [Theory]
        [InlineData(0, 0, 0, "45")]
        [InlineData(0, 2, 8, "45.00")]
        [InlineData(1, 4, 0, "45d0'0\"")]
        [InlineData(3, 4, 0, "0.7854r")]
        public void AnAnglesValue_IsShownByAunitsAndAuprec_DimzinLeftOut(
            int aunits,
            int auprec,
            int dimzin,
            string shown
        )
        {
            CadDocument document = Blank();
            document.Database.Aunits = (short)aunits;
            document.Database.Auprec = (short)auprec;
            document.Database.Dimzin = (short)dimzin;
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "CONSTRAINTNAMEFORMAT", "1", "LINE", P(0, 0), P(100, 0), Enter);
            Run(session, "LINE", P(0, 0), P(100, 100), Enter);

            Run(session, "DCANGULAR", P(50, 0), P(50, 50), P(80, 30), Enter);

            DxfDimension angle = document.ModelSpace.Block.OfType<DxfDimension>().Single(d => !d.IsErased);
            Assert.Equal(shown, angle.DimensionText);
        }

        [Theory]
        [InlineData(0, "64.0000")]
        [InlineData(8, "64")]
        public void TheBlocksLength_AndItsExplodedOne_ShowTheValueAlike(int dimzin, string shown)
        {
            var database = new DxfDatabase("AC1027") { Dimzin = (short)dimzin };
            CadDocument document = CadDocument.From(database, "b.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "CONSTRAINTNAMEFORMAT", "1", "LINE", P(0, 0), P(64, 0), Enter);
            Run(session, "DCHORIZONTAL", P(0, 0), P(64, 0), P(25, -10), Enter);
            string[] all = document.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();
            Run(session, "-BLOCK", "B", P(0, 0), all, Enter, "-INSERT", "B", P(100, 100), "1", "1", "0");
            string insert = document.ModelSpace.Block.OfType<DxfBlockReference>().Last(e => !e.IsErased).Handle;

            Run(session, "EXPLODE", new[] { insert }, Enter);

            Assert.Equal(shown, Dimension(document).DimensionText);
            DxfDimension exploded = document.ModelSpace.Block.OfType<DxfDimension>().Single(d => !d.IsErased);
            Assert.Equal(shown, exploded.DimensionText);
        }
    }
}
