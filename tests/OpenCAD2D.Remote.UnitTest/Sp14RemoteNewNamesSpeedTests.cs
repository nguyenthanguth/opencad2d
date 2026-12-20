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
    /// The frame drawn after a program adds an object on a layer the drawing lacks, or brings the styles, linetypes and blocks of a
    /// small drawing of its own, on a plan of 300 000 lines: each new name was a plain change of a table, which dropped the index
    /// of handles and drew every space again at the next frame. Now the list of model space is the one it was, with the object
    /// added, and the frame is the display list and the pick index of model space, as the canvas asks them. The plan is built
    /// and drawn, and the commit made, before the clock starts.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class Sp14RemoteNewNamesSpeedTests : IDisposable
    {
        private readonly ITestOutputHelper _output;

        public Sp14RemoteNewNamesSpeedTests(ITestOutputHelper output) => _output = output;

        private const int Lines = 300000;
        private readonly List<Harness> _harnesses = new List<Harness>();

        public void Dispose()
        {
            foreach (Harness harness in _harnesses)
            {
                harness.Dispose();
            }
        }

        /// <summary>A plan of 300 000 lines on layer 0 and a block BOX placed once, drawn once, with a program connected to it.</summary>
        private (CadDocument Document, CadRemoteDocument Remote) Drawn()
        {
            var db = new DxfDatabase("AC1027");
            var box = new DxfBlockTableRecord { Name = "BOX", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(box);
            box.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));

            for (int i = 0; i < Lines; i++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(
                        new GeoPoint3((i % 500) * 10.0, (i / 500) * 10.0 + 1000.0, 0),
                        new GeoPoint3((i % 500) * 10.0 + 8.0, (i / 500) * 10.0 + 1003.0, 0)
                    )
                );
            }

            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), box));
            CadDocument document = CadDocument.From(db, "sp14-speed.dxf");
            document.Regen();
            Frame(document);
            var harness = new Harness();
            _harnesses.Add(harness);
            var host = new TestHost();
            host.Add(document);
            harness.Serve(host);
            return (document, harness.Connect().Documents.Single());
        }

        private void Within<T>(double seconds, Func<T> prepare, Action<T> work) =>
            _output.WriteLine(
                "best of the runs: "
                    + SpeedGuard.AssertWithin(seconds, prepare, work).TotalMilliseconds.ToString("0.0")
                    + " ms"
            );

        private static void Frame(CadDocument document)
        {
            document.GetDisplay(document.ModelSpace);
            document.GetPickIndex(document.ModelSpace);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheFrameAfterAnObjectOnANewLayer_DoesNotDrawThe300000LinesAgain() =>
            Within(
                0.15,
                () =>
                {
                    var (document, remote) = Drawn();
                    remote.Insert(new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(50, 5, 0)) { Layer = "Fresh" });
                    remote.CommitChanges();
                    Assert.True(document.Database.LayerTable.Has("Fresh"));
                    return document;
                },
                Frame
            );

        [Fact]
        [Trait("Category", "Timing")]
        public void TheFrameAfterNewStylesLinetypesAndBlocks_DoesNotDrawThe300000LinesAgain() =>
            Within(
                0.07,
                () =>
                {
                    var (document, remote) = Drawn();
                    var records = new DxfDatabase("AC1027");
                    records.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "FRESH", FileName = "romans.shx" });
                    var dashed = new DxfLinetypeTableRecord { Name = "ZIGZAG", NumDashes = 2 };
                    dashed.SetDashLengthAt(0, 12.0);
                    dashed.SetDashLengthAt(1, -6.0);
                    records.LinetypeTable.Add(dashed);
                    var bolt = new DxfBlockTableRecord { Name = "BOLT", Origin = new GeoPoint3(0, 0, 0) };
                    records.BlockTable.Add(bolt);
                    bolt.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
                    remote.AddRecords(records);
                    remote.CommitChanges();
                    Assert.True(document.Database.BlockTable.Has("BOLT"));
                    return document;
                },
                Frame
            );
    }
}
