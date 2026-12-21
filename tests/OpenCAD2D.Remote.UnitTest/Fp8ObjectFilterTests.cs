using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// <see cref="CadObjectFilter.DxfType"/>: the app answers the objects of one DXF name alone, so that a client that wants the
    /// circles of a drawing of thousands of lines is not sent the lines. The drawing: two lines, a circle and a polyline.
    /// </summary>
    public class Fp8ObjectFilterTests
    {
        private sealed class Scene : IDisposable
        {
            private readonly Harness _harness = new Harness();
            public readonly CadRemoteDocument Remote;

            public Scene()
            {
                var host = new TestHost();
                var db = new DxfDatabase("AC1027");
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel" });
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(100, 10, 0)) { Layer = "Steel" }
                );
                db.ModelSpace.AppendEntity(new DxfCircle { Center = new GeoPoint3(50, 50, 0), Radius = 5 });
                db.ModelSpace.AppendEntity(
                    new DxfCircle
                    {
                        Center = new GeoPoint3(80, 50, 0),
                        Radius = 5,
                        Layer = "Steel",
                    }
                );
                var polyline = new DxfPolyline();
                polyline.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
                polyline.AddVertexAt(1, new GeoPoint2(10, 10), 0, 0, 0);
                db.ModelSpace.AppendEntity(polyline);
                host.Add(CadDocument.From(db, "A-101.dxf"));
                _harness.Serve(host);
                Remote = _harness.Connect().Documents.Single();
            }

            public void Dispose() => _harness.Dispose();
        }

        [Fact]
        public void TheDxfTypeOfAFilter_IsAnswerByTheAppWithTheObjectsOfThatNameAlone()
        {
            using (var scene = new Scene())
            {
                var circles = scene.Remote.GetObjects(new CadObjectFilter { DxfType = "CIRCLE" });
                Assert.Equal(2, circles.Count);
                Assert.All(circles, c => Assert.IsType<DxfCircle>(c));

                // Either case, and the name of the library's polyline is LWPOLYLINE.
                Assert.Single(scene.Remote.GetObjects(new CadObjectFilter { DxfType = "lwpolyline" }));
                Assert.Empty(scene.Remote.GetObjects(new CadObjectFilter { DxfType = "ARC" }));
            }
        }

        [Fact]
        public void GetObjectsWithBlocks_GivesTheObjectsInTheOrderAskedAndLeavesOutAHandleWithNoObject()
        {
            using (var scene = new Scene())
            {
                var all = scene.Remote.GetObjects();
                string circle = scene.Remote.HandleOf(all.OfType<DxfCircle>().First());
                string polyline = scene.Remote.HandleOf(all.OfType<DxfPolyline>().Single());

                var found = scene.Remote.GetObjectsWithBlocks(new[] { polyline, "FFFFF", circle });

                Assert.Equal(2, found.Count);
                Assert.IsType<DxfPolyline>(found[0]);
                Assert.IsType<DxfCircle>(found[1]);
                Assert.Empty(scene.Remote.GetObjectsWithBlocks(new string[0]));
                Assert.Throws<ArgumentNullException>(() => scene.Remote.GetObjectsWithBlocks(null));
            }
        }

        [Fact]
        public void GetObjectsWithBlocks_TakesMoreHandlesThanOneRequestHolds()
        {
            using (var scene = new Scene())
            {
                string circle = scene.Remote.HandleOf(scene.Remote.GetObjects().OfType<DxfCircle>().First());

                var found = scene.Remote.GetObjectsWithBlocks(Enumerable.Repeat(circle, 1200));

                Assert.Equal(1200, found.Count);
            }
        }

        [Fact]
        public void TheDxfTypeNarrowsWhatTheLayerAndTheKindLetThrough()
        {
            using (var scene = new Scene())
            {
                var onSteel = scene.Remote.GetObjects(new CadObjectFilter { DxfType = "CIRCLE", Layer = "steel" });
                Assert.Equal(80.0, Assert.IsType<DxfCircle>(Assert.Single(onSteel)).Center.X);

                Assert.Equal(
                    2,
                    scene.Remote.GetObjects(new CadObjectFilter { DxfType = "LINE", Kind = typeof(DxfLine) }).Count
                );
            }
        }
    }
}
