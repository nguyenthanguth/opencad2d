using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The name format of a dimensional constraint (CONSTRAINTNAMEFORMAT: 0 the name, 1 the value, 2 the name and the value):
    /// a new constraint shows the words the setting asks, each one keeps its own once changed, and the format of a drawing read
    /// back is that of the words its dimension shows.
    /// </summary>
    public class ConstraintNameFormatTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static CadDocument LineOfTen(int format, out CadCommandSession session)
        {
            CadDocument document = Blank();
            session = Start(document, "CONSTRAINTNAMEFORMAT", format.ToString());
            Run(session, "LINE", P(0, 0), P(10, 1), Enter, "DCHORIZONTAL", P(0, 0), P(10, 1), P(5, 4), Enter);
            return document;
        }

        private static DxfDimension DimensionOf(CadDocument document) =>
            All<DxfDimension>(document.ModelSpace).Single();

        [Theory]
        [InlineData(0, "d1")]
        [InlineData(1, "10")]
        [InlineData(2, "d1=10")]
        public void ANewConstraint_ShowsTheWordsOfTheNameFormatSet(int format, string words)
        {
            CadDocument document = LineOfTen(format, out _);

            Assert.Equal(words, DimensionOf(document).DimensionText);
            Assert.Equal(
                format,
                CadConstraints.Open(document, document.ModelSpace).Set.Dimensional.Single().NameFormat
            );
        }

        // AutoCAD 2021 writes the words of every constraint again when LUNITS, LUPREC, AUNITS or AUPREC changes, DIMZIN as it
        // then is; DIMZIN changed alone leaves them as they were.
        [Fact]
        public void TheWords_FollowTheUnitsAndPrecisionWhenTheyChange_AndUndoTakesThemBack()
        {
            CadDocument document = Blank();
            document.Database.Luprec = 4;
            document.Database.Dimzin = 0;
            CadCommandSession session = Start(document, "CONSTRAINTNAMEFORMAT", "2");
            Run(session, "LINE", P(0, 0), P(50.5, 0), Enter, "DCHORIZONTAL", P(0, 0), P(50.5, 0), P(25, -10), Enter);
            string Words() => DimensionOf(document).DimensionText;
            Assert.Equal("d1=50.5000", Words());

            Run(Session(document), "LUPREC", "2");
            Assert.Equal("d1=50.50", Words());

            Run(Session(document), "DIMZIN", "8");
            Assert.Equal("d1=50.50", Words());

            Run(Session(document), "LUPREC", "3");
            Assert.Equal("d1=50.5", Words());

            Run(Session(document), "LUNITS", "4");
            Assert.Equal("d1=4'-2 1/2\"", Words());

            Assert.True(document.Undo());
            Assert.Equal("d1=50.5", Words());
            Assert.True(document.Redo());
            Assert.Equal("d1=4'-2 1/2\"", Words());
        }

        [Theory]
        // AutoCAD 2021 writes an angle constraint's value as angtos does, DIMZIN and all: 30 at AUPREC 2, and 0.52 radians
        // without its leading zero where DIMZIN has bit 4.
        [InlineData(0, 2, 0, "ang1=30.00")]
        [InlineData(0, 2, 8, "ang1=30")]
        [InlineData(3, 2, 0, "ang1=0.52r")]
        [InlineData(3, 2, 4, "ang1=.52r")]
        public void AnAnglesValue_TakesDimzinAsAutoCadDoes(int aunits, int auprec, int dimzin, string words)
        {
            CadDocument document = Blank();
            document.Database.Aunits = aunits;
            document.Database.Auprec = auprec;
            document.Database.Dimzin = dimzin;
            CadCommandSession session = Start(document, "CONSTRAINTNAMEFORMAT", "2");
            Run(session, "LINE", P(0, 0), P(100, 0), Enter, "LINE", P(0, 0), P(86.60254038, 50), Enter);
            Run(session, "DCANGULAR", P(50, 0), "43.3,25", P(70, 20), Enter);

            Assert.Equal(words, DimensionOf(document).DimensionText);
        }

        [Fact]
        public void TheFormatOfAFileRead_IsThatOfTheWordsItsDimensionShows()
        {
            foreach (int format in new[] { 0, 1, 2 })
            {
                CadDocument document = LineOfTen(format, out _);
                var again = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "again.dxf");

                Assert.Equal(format, CadConstraints.Open(again, again.ModelSpace).Set.Dimensional.Single().NameFormat);
            }
        }

        [Fact]
        public void ANameFormatChanged_IsOneUndoStep_AndIsRefusedForADimensionThatIsNoConstraint()
        {
            CadDocument document = LineOfTen(2, out CadCommandSession session);
            string handle = DimensionOf(document).Handle;

            Assert.True(CadParameters.SetNameFormat(document, new[] { handle }, 0).Succeeded);
            Assert.Equal("d1", DimensionOf(document).DimensionText);
            Assert.Equal("d1", CadParameters.ConstraintNameOf(document, handle));

            CadEditResult same = CadParameters.SetNameFormat(document, new[] { handle }, 0);
            Assert.False(same.Succeeded);

            Run(session, "DIMLINEAR", P(0, 20), P(10, 20), P(5, 25));
            string plain = All<DxfDimension>(document.ModelSpace).Single(d => d.Handle != handle).Handle;
            Assert.Null(CadParameters.ConstraintNameOf(document, plain));
            Assert.False(CadParameters.SetNameFormat(document, new[] { plain }, 1).Succeeded);

            Assert.True(document.Undo());
            Assert.Equal("d1", DimensionOf(document).DimensionText);
            Assert.True(document.Undo());
            Assert.Equal("d1=10", DimensionOf(document).DimensionText);
        }

        [Fact]
        public void ARenamedParameter_KeepsTheFormatOfItsDimension()
        {
            CadDocument document = LineOfTen(0, out CadCommandSession session);

            Run(session, "-PARAMETERS", "Rename", "d1", "width");

            Assert.Equal("width", DimensionOf(document).DimensionText);
        }
    }
}
