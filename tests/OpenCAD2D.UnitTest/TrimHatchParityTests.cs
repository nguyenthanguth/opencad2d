using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// TRIM and EXTEND with a HATCH, as AutoCAD 2021's accoreconsole does them (package cmd10c, BUG-07): a hatch picked
    /// to trim or to extend is refused ("Cannot TRIM this object." / "Cannot EXTEND this object.", Quick and Standard,
    /// solid and ANSI31; measured on hatches whose box was erased, the associative cases follow the same rule, since in
    /// AutoCAD the box takes a pick on the shared edge), is no cutting edge (a line picked against a hatch alone says
    /// "Does not intersect with the cutting edge." in Standard and is erased in Quick), and a fence over its boundary picks
    /// nothing; trimming the boundary polyline of an associative hatch leaves the hatch as it was, loses its association
    /// and says so.
    /// </summary>
    public sealed class TrimHatchParityTests
    {
        private static DxfPolyline ClosedRect(double x1, double y1, double x2, double y2)
        {
            var poly = new DxfPolyline { Closed = true };
            poly.AddVertexAt(0, new GeoPoint2(x1, y1), 0.0, 0.0, 0.0);
            poly.AddVertexAt(1, new GeoPoint2(x2, y1), 0.0, 0.0, 0.0);
            poly.AddVertexAt(2, new GeoPoint2(x2, y2), 0.0, 0.0, 0.0);
            poly.AddVertexAt(3, new GeoPoint2(x1, y2), 0.0, 0.0, 0.0);
            return poly;
        }

        /// <summary>A box 100 by 60 hatched, then a line from (50, -10) to (50, 70) drawn across it.</summary>
        private static CadCommandSession Hatched(
            string pattern,
            out CadDocument document,
            out DxfPolyline box,
            out DxfHatch hatch,
            out DxfLine line
        )
        {
            document = Blank();
            box = ClosedRect(0, 0, 100, 60);
            document.Database.ModelSpace.AppendEntity(box);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(
                session,
                pattern == "SOLID"
                    ? new object[] { "-HATCH", "P", "SOLID", P(50, 30), Enter }
                    : new object[] { "-HATCH", "P", pattern, "1", "0", P(50, 30), Enter }
            );
            hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Run(session, "LINE", P(50, -10), P(50, 70), Enter);
            line = All<DxfLine>(document.ModelSpace).Single();
            return session;
        }

        [Theory]
        [InlineData("SOLID", true)]
        [InlineData("SOLID", false)]
        [InlineData("ANSI31", true)]
        [InlineData("ANSI31", false)]
        public void AHatchPickedToTrimOrExtendIsRefusedAndLeftAsItWas(string pattern, bool quick)
        {
            CadCommandSession session = Hatched(
                pattern,
                out CadDocument document,
                out _,
                out DxfHatch hatch,
                out DxfLine line
            );
            string before = document.Database.ToText();
            int mark = session.History.Count;

            Run(
                session,
                quick
                    ? new object[] { "TRIM", new[] { hatch.Handle }, Enter }
                    : new object[]
                    {
                        "TRIM",
                        "O",
                        "S",
                        "T",
                        new[] { line.Handle },
                        Enter,
                        new[] { hatch.Handle },
                        Enter,
                    }
            );
            Assert.Equal(1, session.History.Skip(mark).Count(l => l == "Cannot TRIM this object."));
            Assert.Equal(before, document.Database.ToText());

            mark = session.History.Count;
            Run(
                session,
                quick
                    ? new object[] { "EXTEND", new[] { hatch.Handle }, Enter }
                    : new object[]
                    {
                        "EXTEND",
                        "O",
                        "S",
                        "B",
                        new[] { line.Handle },
                        Enter,
                        new[] { hatch.Handle },
                        Enter,
                    }
            );
            Assert.Equal(1, session.History.Skip(mark).Count(l => l == "Cannot EXTEND this object."));
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void AHatchIsNoCuttingEdge_AStandardTrimAgainstItAloneMeetsNothingAndAQuickOneErasesTheLine()
        {
            CadCommandSession session = Hatched(
                "SOLID",
                out CadDocument document,
                out DxfPolyline box,
                out DxfHatch hatch,
                out DxfLine line
            );
            Run(session, "ERASE", new[] { box.Handle }, Enter);
            Assert.False(hatch.Associative);
            int mark = session.History.Count;

            Run(session, "TRIM", "O", "S", "T", new[] { hatch.Handle }, Enter, new[] { line.Handle }, Enter);
            Assert.Contains("Does not intersect with the cutting edge.", session.History.Skip(mark));
            Assert.False(document.FindEntity(line.Handle).IsErased);

            Run(session, "TRIM", "O", "Q", new[] { line.Handle }, Enter);
            Assert.True(document.FindEntity(line.Handle) == null || document.FindEntity(line.Handle).IsErased);
            Assert.Single(All<DxfHatch>(document.ModelSpace));
        }

        [Fact]
        public void AFenceThatCrossesOnlyAHatchPicksNothingAndSaysNothing()
        {
            CadCommandSession session = Hatched(
                "ANSI31",
                out CadDocument document,
                out DxfPolyline box,
                out DxfHatch hatch,
                out DxfLine line
            );
            Run(session, "ERASE", new[] { box.Handle }, Enter);
            Run(session, "ERASE", new[] { line.Handle }, Enter);
            string before = document.Database.ToText();
            int mark = session.History.Count;

            Run(session, "TRIM", "O", "S", "T", Enter, "F", P(90, 40), P(110, 40), Enter, Enter);

            Assert.Contains(session.History.Skip(mark), l => l.StartsWith("Specify next fence point"));
            Assert.DoesNotContain("Cannot TRIM this object.", session.History.Skip(mark));
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void TrimmingTheBoxOfAnAssociativeHatchLeavesTheHatchAsItWasAndDropsItsAssociation()
        {
            CadCommandSession session = Hatched(
                "SOLID",
                out CadDocument document,
                out DxfPolyline box,
                out DxfHatch hatch,
                out DxfLine line
            );
            Assert.True(hatch.Associative);
            string loops = LoopsOf(hatch);
            int mark = session.History.Count;

            Run(session, "TRIM", P(100, 40), Enter);

            DxfHatch after = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.False(after.Associative);
            Assert.Equal(loops, LoopsOf(after));
            Assert.Contains("Hatch boundary associativity removed.", session.History.Skip(mark));
            Assert.True(document.Undo());
            Assert.True(Entity<DxfHatch>(document, hatch.Handle).Associative);
        }

        private static string LoopsOf(DxfHatch hatch) =>
            hatch.NumberOfLoops + ":" + hatch.Area.ToString("F6", CultureInfo.InvariantCulture);
    }
}
