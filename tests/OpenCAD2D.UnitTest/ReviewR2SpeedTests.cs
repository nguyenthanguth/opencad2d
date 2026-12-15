using System;
using System.Diagnostics;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// TRIM of a polyline of many vertices keeping the tail, which keeps the polyline's handle: the piece is written in one
    /// go, so the time grows with the vertices and not with their square (on the first fix, 8 000 vertices took 6.7 s and
    /// 16 000 took 24.6 s, where the erase and add before it took 0.04 s and 0.13 s).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class ReviewR2SpeedTests
    {
        private readonly ITestOutputHelper _output;

        public ReviewR2SpeedTests(ITestOutputHelper output) => _output = output;

        [Trait("Category", "Timing")]
        [Theory]
        [InlineData(8000)]
        [InlineData(16000)]
        public void TrimOfAZigzagKeepingItsTail_IsNotQuadraticInTheVertices_AndKeepsTheHandle(int vertices)
        {
            var zigzag = new DxfPolyline();

            for (int i = 0; i < vertices; i++)
            {
                zigzag.AddVertexAt(i, P(i, i % 2 * 10), 0.0, 0.0, 0.0);
            }

            var wall = new DxfLine(new GeoPoint3(2.5, -5, 0), new GeoPoint3(2.5, 15, 0));
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(zigzag);
            database.ModelSpace.AppendEntity(wall);
            CadDocument document = CadDocument.From(database, "zigzag.dxf");
            string handle = zigzag.Handle;

            var watch = Stopwatch.StartNew();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "TR", P(0.5, 5), Enter);
            watch.Stop();
            _output.WriteLine(vertices + " vertices: " + watch.Elapsed.TotalSeconds.ToString("0.000") + " s");

            DxfPolyline tail = Entity<DxfPolyline>(document, handle);

            // AutoCAD 2021: the zigzag is its own edge, so the first side, which the wall does not meet, goes between its vertices.
            Assert.Equal(vertices - 1, tail.NumberOfVertices);
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), "TRIM took " + watch.Elapsed.TotalSeconds + " s");
        }
    }
}
