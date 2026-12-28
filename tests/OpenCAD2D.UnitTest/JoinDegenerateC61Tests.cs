using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// JOIN with a line of no length or an arc of no radius among the objects joins the rest and leaves it, as AutoCAD 2021's
    /// console did, where the whole command ended with an error before; a line of no length picked as the source is refused
    /// with AutoCAD's words.
    /// </summary>
    public sealed class JoinDegenerateC61Tests
    {
        private static DxfLine Line(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        private static DxfArc Speck(double x, double y) => new DxfArc(new GeoPoint3(x, y, 0), 1E-12, 0, 1);

        private static CadCommandSession Join(params DxfEntity[] entities)
        {
            CadDocument document = Blank();

            foreach (DxfEntity entity in entities)
            {
                document.Database.ModelSpace.AppendEntity(entity);
            }

            CadCommandSession session = Session(document);
            Run(session, "JOIN", entities.Select(e => e.Handle).ToArray(), Enter);
            Assert.DoesNotContain(session.History, line => line.Contains("*Error*"));
            return session;
        }

        private static string[] Left(CadCommandSession session) =>
            session
                .Document.ModelSpace.Block.Where(e => !e.IsErased)
                .Select(e => e.GetType().Name)
                .OrderBy(n => n, System.StringComparer.Ordinal)
                .ToArray();

        [Fact]
        public void ALineOfNoLengthApart_IsDiscarded_AndTheMeetingLinesBecomeAPolyline()
        {
            CadCommandSession session = Join(Line(50, 50, 50, 50), Line(0, 0, 10, 0), Line(10, 0, 10, 10));

            Assert.Contains(
                "2 objects converted to 1 polyline, 1 object discarded from the operation",
                session.History
            );
            Assert.Equal(new[] { "DxfLine", "DxfPolyline" }, Left(session));
        }

        [Fact]
        public void ALineOfNoLengthOnALine_IsTakenIntoIt()
        {
            CadCommandSession session = Join(Line(5, 0, 5, 0), Line(0, 0, 10, 0), Line(10, 0, 30, 0));

            Assert.Contains("3 lines joined into 1 line", session.History);
            Assert.Equal(new[] { "DxfLine" }, Left(session));
        }

        [Fact]
        public void TwoLinesOfNoLength_JoinNothing()
        {
            CadCommandSession session = Join(Line(10, 0, 10, 0), Line(10, 0, 10, 0));

            Assert.Equal(new[] { "DxfLine", "DxfLine" }, Left(session));
        }

        [Fact]
        public void AnArcOfNoRadiusWhereLinesMeet_DoesNotStopThemBecomingAPolyline()
        {
            // AutoCAD 2021 discards it or takes it as a piece of no length by the order the objects were made in.
            CadCommandSession session = Join(Speck(10, 0), Line(0, 0, 10, 0), Line(10, 0, 10, 10));

            var joined = Assert.Single(session.Document.ModelSpace.Block.OfType<DxfPolyline>(), p => !p.IsErased);
            Assert.Equal(20.0, joined.Length, 6);
        }

        [Fact]
        public void AnArcOfNoRadius_AmongArcs_IsLeft()
        {
            CadCommandSession session = Join(
                Speck(10, 0),
                new DxfArc(GeoPoint3.Origin, 5, 0, 1),
                new DxfArc(GeoPoint3.Origin, 5, 2, 3)
            );

            Assert.Contains(session.Document.ModelSpace.Block, e => !e.IsErased && e is DxfArc a && a.Radius < 1E-9);
        }

        [Fact]
        public void APolylineOfNoLength_DoesNotEndTheCommand()
        {
            var speck = new DxfPolyline();
            speck.AddVertexAt(0, new GeoPoint2(10, 0), 0.0, 0.0, 0.0);
            speck.AddVertexAt(1, new GeoPoint2(10, 0), 0.0, 0.0, 0.0);

            CadCommandSession session = Join(speck, Line(0, 0, 10, 0), Line(10, 0, 10, 10));

            Assert.Contains(session.Document.ModelSpace.Block, e => !e.IsErased && e is DxfPolyline p && p.Length > 19);
        }

        [Fact]
        public void ALineOfNoLengthAsTheSource_IsRefusedInAutoCadsWords()
        {
            CadDocument document = Blank();
            var speck = Line(10, 0, 10, 0);
            document.Database.ModelSpace.AppendEntity(speck);
            CadCommandSession session = Session(document);

            Run(session, "JOIN", new[] { speck.Handle }, Enter);

            Assert.Contains("Source line has zero length.", session.History);
            Assert.DoesNotContain(session.History, line => line.Contains("*Error*"));
        }
    }
}
