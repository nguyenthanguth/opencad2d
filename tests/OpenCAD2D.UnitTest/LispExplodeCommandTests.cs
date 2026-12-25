using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// EXPLODE called by <c>(command)</c>, as AutoCAD 2021 runs it (accoreconsole): "Select object:", the first one taken ends
    /// the command, the last of a selection set given; with QAFLAGS 1 it gathers until Enter, as typed.
    /// </summary>
    public class LispExplodeCommandTests
    {
        // Two rectangles, 10 by 10, at y 0 and y 20.
        private static CadCommandSession Session(out CadDocument document)
        {
            document = CadDocument.From(new DxfDatabase("AC1032"));

            foreach (double y in new[] { 0.0, 20.0 })
            {
                var rectangle = new DxfPolyline { Closed = true };
                rectangle.AddVertexAt(0, new GeoPoint2(0, y), 0, 0, 0);
                rectangle.AddVertexAt(1, new GeoPoint2(10, y), 0, 0, 0);
                rectangle.AddVertexAt(2, new GeoPoint2(10, y + 10), 0, 0, 0);
                rectangle.AddVertexAt(3, new GeoPoint2(0, y + 10), 0, 0, 0);
                document.ModelSpace.Block.AppendEntity(rectangle);
            }

            var session = new CadCommandSession(document);
            Run(session, "(setq a (ssname (ssget \"_X\") 0) b (ssname (ssget \"_X\") 1))");
            return session;
        }

        private static void Run(CadCommandSession session, params string[] lines)
        {
            foreach (string line in lines)
            {
                session.Feed(line);
            }
        }

        private static string Left(CadDocument document) =>
            string.Join(
                " ",
                document
                    .ModelSpace.Block.GroupBy(e => e.GetType().Name)
                    .OrderBy(g => g.Key, System.StringComparer.Ordinal)
                    .Select(g => g.Key + " " + g.Count())
            );

        [Theory]
        [InlineData("(command \"_.EXPLODE\" a)")]
        [InlineData("(command \"_.EXPLODE\" (list a (list 5.0 0.0 0.0)))")]
        [InlineData("(progn (command \"_.EXPLODE\") (command a))")]
        [InlineData("(command \"_.EXPLODE\" (ssadd a (ssadd b)))")]
        [InlineData("(command \"_.EXPLODE\" \"L\")")]
        public void OneValue_ExplodesOneObject_AndEndsTheCommand(string form)
        {
            CadCommandSession session = Session(out CadDocument document);

            Run(session, form);

            Assert.Null(session.Prompt);
            Assert.Equal("DxfLine 4 DxfPolyline 1", Left(document));
        }

        [Fact]
        public void WithQaflags1_ASetIsExplodedWhole_AfterItsEnter()
        {
            CadCommandSession session = Session(out CadDocument document);

            Run(session, "(setvar \"QAFLAGS\" 1)", "(command \"_.EXPLODE\" (ssadd a (ssadd b)) \"\")");

            Assert.Null(session.Prompt);
            Assert.Equal("DxfLine 8", Left(document));
        }

        [Fact]
        public void Typed_ItStillGathersUntilEnter()
        {
            CadCommandSession session = Session(out CadDocument document);

            Run(session, "EXPLODE", "L");

            Assert.Equal("Select objects:", session.PromptText);
            Run(session, string.Empty);
            Assert.Equal("DxfLine 4 DxfPolyline 1", Left(document));
        }
    }
}
