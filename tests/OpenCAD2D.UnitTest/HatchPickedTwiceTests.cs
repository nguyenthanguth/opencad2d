using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An area picked or selected twice in one HATCH, as AutoCAD 2021 takes it (accoreconsole): a second point in it is refused
    /// with "This area has already been specified.", and an object selected twice is one loop.
    /// </summary>
    public sealed class HatchPickedTwiceTests
    {
        private static (CadDocument Doc, CadCommandSession Session, DxfPolyline Square) Drawing()
        {
            var database = new DxfDatabase("AC1027");
            var square = new DxfPolyline { Closed = true };
            square.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            square.AddVertexAt(1, new GeoPoint2(100, 0), 0.0, 0.0, 0.0);
            square.AddVertexAt(2, new GeoPoint2(100, 100), 0.0, 0.0, 0.0);
            square.AddVertexAt(3, new GeoPoint2(0, 100), 0.0, 0.0, 0.0);
            square.Closed = true;
            database.ModelSpace.AppendEntity(square);
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(50, 50, 0), new GeoVector3(0, 0, 1), 15.0));
            CadDocument document = CadDocument.From(database, "twice.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return (document, session, square);
        }

        [Theory]
        [InlineData("HATCH")]
        [InlineData("-HATCH")]
        public void APointInAnAreaAlreadyPickedIsRefused(string command)
        {
            (CadDocument document, CadCommandSession session, _) = Drawing();

            Run(session, command, P(10, 10), P(10, 12), Enter);

            DxfHatch hatch = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Equal(2, hatch.NumberOfLoops);
            Assert.Contains(session.History, line => line.Contains("This area has already been specified."));
        }

        [Theory]
        [InlineData("HATCH")]
        [InlineData("-HATCH")]
        public void AnObjectSelectedTwiceIsOneLoop(string command)
        {
            (CadDocument document, CadCommandSession session, DxfPolyline square) = Drawing();
            var pick = new[] { square.Handle };
            object[] inputs =
                command == "HATCH"
                    ? new object[] { command, "Select objects", pick, Enter, "Select objects", pick, Enter, Enter }
                    : new object[] { command, "S", pick, Enter, "S", pick, Enter, Enter };

            Run(session, inputs);

            DxfHatch hatch = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Equal(1, hatch.NumberOfLoops);
        }

        [Fact]
        public void APointAfterTheSelectionOfItsObjectIsTaken()
        {
            (CadDocument document, CadCommandSession session, DxfPolyline square) = Drawing();

            Run(session, "-HATCH", "S", new[] { square.Handle }, Enter, P(10, 10), Enter);

            DxfHatch hatch = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Equal(3, hatch.NumberOfLoops);
        }
    }
}
