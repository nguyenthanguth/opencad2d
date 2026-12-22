using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What is left of the styles of dimensions and multileaders, as AutoCAD 2021 has it (accoreconsole,
    /// <c>.claude/tmp/ds1/ac</c>): a drawing of R12 is dimensioned and reads MEASUREMENT 0, -DIMSTYLE ? lists every name,
    /// and a new multileader style starts from the current one.
    /// </summary>
    public sealed class Ds1StyleLeftoverTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>A drawing of R12 with the tables AutoCAD writes: the dimension styles STANDARD and ABC (arrowheads 4, words 5), no MEASUREMENT unless given.</summary>
        private static CadDocument R12(string header = "", string version = "AC1009") =>
            CadDocument.From(
                DxfDatabase.Parse(
                    string.Join(
                        "\n",
                        (
                            "0 SECTION 2 HEADER 9 $ACADVER 1 "
                            + version
                            + " 9 $DIMSTYLE 2 STANDARD "
                            + header
                            + "0 ENDSEC 0 SECTION 2 TABLES 0 TABLE 2 LTYPE 70 1 "
                            + "0 LTYPE 2 CONTINUOUS 70 0 3 Solid 72 65 73 0 40 0.0 0 ENDTAB 0 TABLE 2 STYLE 70 1 "
                            + "0 STYLE 2 STANDARD 70 0 40 0.0 41 1.0 50 0.0 71 0 42 0.2 3 txt 4 x.shx 0 ENDTAB "
                            + "0 TABLE 2 DIMSTYLE 70 2 0 DIMSTYLE 2 STANDARD 70 0 140 0.18 "
                            + "0 DIMSTYLE 2 ABC 70 0 140 5.0 41 4.0 0 ENDTAB 0 ENDSEC "
                            + "0 SECTION 2 BLOCKS 0 ENDSEC "
                            + "0 SECTION 2 ENTITIES 0 LINE 8 0 10 0 20 0 11 9 21 0 0 ENDSEC 0 EOF"
                        ).Split(' ')
                    )
                ),
                "r12.dxf"
            );

        private static string History(CadCommandSession session) => string.Join(Environment.NewLine, session.History);

        [Fact]
        public void ADrawingOfR12_IsDimensionedAfterRestoreOfAStyle()
        {
            CadDocument document = R12();

            CadCommandSession session = Run(
                Session(document),
                "-DIMSTYLE",
                "R",
                "ABC",
                "DIMLINEAR",
                P(0, 0),
                P(100, 0),
                P(50, 20)
            );

            Assert.DoesNotContain("no dimension style", History(session), StringComparison.Ordinal);
            DxfDimension made = Assert.Single(document.Database.ModelSpace.OfType<DxfDimension>());
            Assert.Equal("ABC", made.DimensionStyleName);
            Assert.Equal(5.0, made.DimBlock.OfType<DxfDBText>().Single().Height, 9);

            DxfDatabase written = DxfDatabase.Parse(document.Database.ToText());
            Assert.Equal("ABC", written.ModelSpace.OfType<DxfDimension>().Single().DimensionStyleName);
        }

        [Fact]
        public void ADrawingOfR12_TakesTheOtherCommandsThatDrawInAStyle()
        {
            CadDocument document = R12();
            var circle = new DxfCircle(new GeoPoint3(300, 0, 0), GeoVector3.ZAxis, 40);
            document.Database.ModelSpace.AppendEntity(circle);

            CadCommandSession session = Run(
                Session(document),
                "-DIMSTYLE",
                "R",
                "ABC",
                "DIMRADIUS",
                P(340, 0),
                P(360, 30),
                "DIMANGULAR",
                Enter,
                P(0, 100),
                P(50, 100),
                P(0, 150),
                P(30, 130),
                "DIMORDINATE",
                P(10, 10),
                P(10, 60)
            );

            Assert.False(session.IsRunning, History(session));
            Assert.DoesNotContain("no dimension style", History(session), StringComparison.Ordinal);
            Assert.Equal(3, document.Database.ModelSpace.OfType<DxfDimension>().Count(d => !d.IsErased));
        }

        [Fact]
        public void ADrawingOfR12_ReadsMeasurement0_AndLoadsTheImperialLinetypes()
        {
            CadDocument document = R12();

            CadCommandSession session = Run(
                Session(document),
                "MEASUREMENT",
                Enter,
                "-LINETYPE",
                "L",
                "CENTER",
                "OpenCAD2D.lin",
                Enter
            );

            Assert.Contains("<0>", History(session), StringComparison.Ordinal);

            // AutoCAD 2021 loads CENTER of acad.lin into it: 1.25, -0.25, 0.25, -0.25.
            DxfLinetypeTableRecord center = document.Database.LinetypeTable["CENTER"];
            Assert.Equal(2.0, center.PatternLength, 9);
        }

        [Fact]
        public void ADrawingOfR12_ThatSaysMeasurement1_KeepsIt()
        {
            CadDocument document = R12("9 $MEASUREMENT 70 1 ");

            CadCommandSession session = Run(Session(document), "MEASUREMENT", Enter);

            Assert.Contains("<1>", History(session), StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("AC1012")]
        [InlineData("AC1014")]
        public void ADrawingOlderThanR2000_ReadsMeasurement0_AndLoadsTheImperialLinetypes(string version)
        {
            CadDocument document = R12(version: version);

            AssertImperial(document);
        }

        [Fact]
        public void AFileWithNoHeader_ReadsMeasurement0_AndLoadsTheImperialLinetypes()
        {
            CadDocument document = CadDocument.From(
                DxfDatabase.Parse(
                    string.Join(
                        "\n",
                        (
                            "0 SECTION 2 TABLES 0 TABLE 2 LTYPE 70 1 0 LTYPE 2 CONTINUOUS 70 0 3 Solid 72 65 73 0 40 0.0 "
                            + "0 ENDTAB 0 ENDSEC 0 SECTION 2 ENTITIES 0 LINE 8 0 10 0 20 0 11 9 21 0 0 ENDSEC 0 EOF"
                        ).Split(' ')
                    )
                ),
                "bare.dxf"
            );

            AssertImperial(document);
        }

        private static void AssertImperial(CadDocument document)
        {
            CadCommandSession session = Run(
                Session(document),
                "MEASUREMENT",
                Enter,
                "-LINETYPE",
                "L",
                "CENTER",
                "OpenCAD2D.lin",
                Enter
            );

            Assert.Contains("<0>", History(session), StringComparison.Ordinal);
            Assert.Equal(2.0, document.Database.LinetypeTable["CENTER"].PatternLength, 9);
        }

        [Fact]
        public void DimreassociateSelectObject_InADrawingOfR12_SaysThatItCannotTie()
        {
            CadDocument document = R12();
            CadCommandSession session = Run(Session(document), "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            string dimension = Assert.Single(document.Database.ModelSpace.OfType<DxfDimension>()).Handle;
            string line = Assert.Single(document.Database.ModelSpace.OfType<DxfLine>()).Handle;

            Run(session, "DIMREASSOCIATE", new[] { dimension }, Enter, "S", new[] { line });

            Assert.Contains(
                "A drawing of R12 cannot tie a dimension to an object: save it in a later version first.",
                session.History
            );
            Assert.False(session.IsRunning, History(session));
            Assert.Null(Assert.Single(document.Database.ModelSpace.OfType<DxfDimension>()).DimAssoc);
        }

        [Fact]
        public void DimstyleQuestion_ListsEveryNameWithADollar()
        {
            CadDocument document = Blank();
            string[] names = { "ABC", "ABC$0", "ABC$1", "A$B", "A$9", "NOP$0", "X$" };

            foreach (string name in names)
            {
                document.Database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = name });
            }

            CadCommandSession session = Run(Session(document), "-DIMSTYLE", "?", "*");

            foreach (string name in names)
            {
                Assert.Contains("  " + name, session.History);
            }
        }

        [Theory]
        [InlineData(true, 4.0)]
        [InlineData(false, 0.18)]
        public void ANewMultileaderStyle_InADrawingWithNone_StartsFromTheStandardOfItsUnits(bool metric, double size)
        {
            var database = new DxfDatabase("AC1027");
            database.Measurement = metric ? DxfMeasurementValue.Metric : DxfMeasurementValue.English;
            CadDocument document = CadDocument.From(database, "none.dxf");

            Assert.True(CadMLeaderStyleEditor.Add(document, "NEW", null).Succeeded);

            CadMLeaderStyleSettings made = CadMLeaderStyleSettings.Of(CadMLeaderStyleEditor.Find(database, "NEW"));
            Assert.Equal(size, made.TextHeight, 9);
            Assert.Equal(size, made.ArrowSize, 9);
        }

        [Fact]
        public void ANewMultileaderStyle_FromStandardTheDrawingLacks_StartsFromTheStandardOfItsUnits()
        {
            var database = new DxfDatabase("AC1027");
            database.Measurement = DxfMeasurementValue.Metric;
            CadDocument document = CadDocument.From(database, "none.dxf");
            Assert.True(CadMLeaderStyleEditor.Add(document, "BIG", null).Succeeded);
            CadMLeaderStyleSettings big = CadMLeaderStyleSettings.Of(CadMLeaderStyleEditor.Find(database, "BIG"));
            big.TextHeight = 7.0;
            Assert.True(CadMLeaderStyleEditor.Apply(document, "BIG", big).Succeeded);
            Assert.True(CadMLeaderStyleEditor.SetCurrent(document, "BIG").Succeeded);
            Assert.Null(CadMLeaderStyleEditor.Find(database, "Standard"));

            Assert.True(CadMLeaderStyleEditor.Add(document, "COPY", "standard").Succeeded);

            Assert.Equal(4.0, CadMLeaderStyleEditor.Find(database, "COPY").TextHeight, 9);
        }

        [Fact]
        public void ANewMultileaderStyle_WithNoStartNamed_StartsFromTheCurrentStyle()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "new.dxf");
            Assert.True(CadMLeaderStyleEditor.Add(document, "BIG", null).Succeeded);
            CadMLeaderStyleSettings big = CadMLeaderStyleSettings.Of(
                CadMLeaderStyleEditor.Find(document.Database, "BIG")
            );
            Assert.Equal(4.0, big.TextHeight, 9);
            big.TextHeight = 7.0;
            Assert.True(CadMLeaderStyleEditor.Apply(document, "BIG", big).Succeeded);
            Assert.True(CadMLeaderStyleEditor.SetCurrent(document, "BIG").Succeeded);

            Assert.True(CadMLeaderStyleEditor.Add(document, "COPY", null).Succeeded);

            DxfMLeaderStyle copy = CadMLeaderStyleEditor.Find(document.Database, "COPY");
            Assert.Equal(7.0, copy.TextHeight, 9);
        }
    }
}
