using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// A commit of 3 000 changed objects on a drawing of 1 000 layers and 1 000 blocks: each object written over was preceded by a
    /// look at the records of the five tables, so as to tell the layers, linetypes, styles and blocks its copy brought, which cost
    /// 3.5 ms an object here: 14 s for the commit, 3.7 s now that the names are taken once for the commit. The bound is 8 s, which
    /// the commit with the names taken for each object does not meet. The drawing is made, and the objects read and changed,
    /// before the clock starts.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class Sp14RemoteManyChangesSpeedTests : IDisposable
    {
        private const int Changes = 3000;
        private readonly ITestOutputHelper _output;
        private readonly List<Harness> _harnesses = new List<Harness>();

        public Sp14RemoteManyChangesSpeedTests(ITestOutputHelper output) => _output = output;

        public void Dispose()
        {
            foreach (Harness harness in _harnesses)
            {
                harness.Dispose();
            }
        }

        /// <summary>The layers and blocks of a line each that are asked for, and 3 000 lines; every line read and moved, the commit queued.</summary>
        private (CadDocument Document, CadRemoteDocument Remote) Queued(int tables)
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < tables; i++)
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "L" + i });
                var block = new DxfBlockTableRecord { Name = "B" + i, Origin = new GeoPoint3(0, 0, 0) };
                db.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));
            }

            for (int i = 0; i < Changes; i++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 10, 0)) { Layer = "L" + (i % 1000) }
                );
            }

            CadDocument document = CadDocument.From(db, "sp14-many.dxf");
            var harness = new Harness();
            _harnesses.Add(harness);
            var host = new TestHost();
            host.Add(document);
            harness.Serve(host);
            CadRemoteDocument remote = harness.Connect().Documents.Single();
            List<string> handles = document.Database.ModelSpace.Select(e => e.Handle).ToList();

            foreach (DxfEntity entity in remote.GetObjectsByHandle(handles))
            {
                ((DxfLine)entity).EndPoint = new GeoPoint3(((DxfLine)entity).StartPoint.X, 20, 0);
                remote.Modify(entity);
            }

            return (document, remote);
        }

        private static void Commit((CadDocument Document, CadRemoteDocument Remote) state)
        {
            state.Remote.CommitChanges();
            Assert.All(state.Document.Database.ModelSpace.OfType<DxfLine>().Take(5), line =>
                Assert.Equal(20.0, line.EndPoint.Y, 6)
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ACommitOf3000ChangesOnADrawingOfAThousandLayersAndBlocks_DoesNotLookAtEveryTableForEachObject()
        {
            TimeSpan best = SpeedGuard.AssertWithin(8.0, () => Queued(1000), Commit);
            _output.WriteLine("best of the runs: " + best.TotalMilliseconds.ToString("0") + " ms");
        }
    }
}
