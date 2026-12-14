using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// The copies in the event log a program polls (EV-5): the deep clone, insert, wblock and external reference kinds, in the order
    /// of the command's start and end, with the words of their kind.
    /// </summary>
    public class RemoteTransferEventsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "gk", "ev5-" + Guid.NewGuid().ToString("N"));

        public RemoteTransferEventsTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file a watcher still holds is left for the system to clear.
            }
        }

        private static readonly string[] CopyKinds =
        {
            "commandWillStart",
            "beginDeepClone",
            "deepCloneEnded",
            "deepCloneAborted",
            "beginInsert",
            "insertEnded",
            "insertAborted",
            "beginWblock",
            "wblockEnded",
            "wblockAborted",
            "xrefSubCommandStart",
            "xrefSubCommandEnd",
            "xrefSubCommandAborted",
            "commandEnded",
        };

        private static CadRemoteEvents Run(string typed, out CadRemoteDocument drawing, Harness harness)
        {
            var host = new TestHost();
            host.Add(CadDocument.From(new DxfDatabase("AC1027"), "A-101.dxf"));
            harness.Serve(host);
            CadApplication app = harness.Connect();
            drawing = app.Documents.Single();
            drawing.SendCommand("LINE 0,0 100,0\n\n");
            long start = app.GetEvents().Next;

            drawing.SendCommand(typed);
            return app.GetEvents(start, 1000, CopyKinds);
        }

        [Fact]
        public void ACopy_IsLoggedAsBeginDeepCloneAndDeepCloneEnded_BetweenTheCommandsStartAndEnd()
        {
            using (var harness = new Harness())
            {
                CadRemoteEvents read = Run("COPY\nALL\n\n0,0\n5,5\n\n", out _, harness);

                Assert.Equal(
                    new[] { "commandWillStart", "beginDeepClone", "deepCloneEnded", "commandEnded" },
                    read.Events.Select(e => e.Kind).ToArray()
                );
                Assert.Equal("COPY", read.Events[0].Command);
            }
        }

        [Fact]
        public void AWblock_IsLoggedWithItsFileAndWhatItWrote_AndTheDeepCloneInsideIt()
        {
            using (var harness = new Harness())
            {
                string file = Path.Combine(_folder, "out.dwg");

                CadRemoteEvents read = Run("-WBLOCK\n" + file + "\n\n0,0\nALL\n\n", out _, harness);

                Assert.Equal(
                    new[]
                    {
                        "commandWillStart",
                        "beginDeepClone",
                        "beginWblock",
                        "deepCloneEnded",
                        "wblockEnded",
                        "commandEnded",
                    },
                    read.Events.Select(e => e.Kind).ToArray()
                );
                Assert.Equal("objects", read.Events[2].Text);
                Assert.Equal(file, read.Events[2].File);
                Assert.Equal(file, read.Events[4].File);
            }
        }

        [Fact]
        public void AnInsertOfAFile_IsLoggedWithTheBlockAndTheFile()
        {
            using (var harness = new Harness())
            {
                DxfDatabase database = CadTemplate.CreateMetric();
                string file = Path.Combine(_folder, "grid.dxf");
                database.Save(file);

                CadRemoteEvents read = Run("-INSERT\n" + file + "\n0,0\n1\n1\n0\n", out _, harness);

                Assert.Equal(
                    new[]
                    {
                        "commandWillStart",
                        "beginInsert",
                        "beginDeepClone",
                        "deepCloneEnded",
                        "insertEnded",
                        "commandEnded",
                    },
                    read.Events.Select(e => e.Kind).ToArray()
                );
                Assert.Equal("grid", read.Events[1].Name);
                Assert.Equal(Path.GetFullPath(file), Path.GetFullPath(read.Events[1].File));
            }
        }

        [Fact]
        public void AnXrefAttached_IsLoggedAsTheOperationWithItsNameAndFile()
        {
            using (var harness = new Harness())
            {
                DxfDatabase database = CadTemplate.CreateMetric();
                string file = Path.Combine(_folder, "grid.dxf");
                database.Save(file);

                CadRemoteEvents read = Run("-XREF\nA\n" + file + "\n0,0\n1\n1\n0\n", out _, harness);

                Assert.Contains(read.Events, e =>
                    e.Kind == "xrefSubCommandStart" && e.Text == "attach" && e.Name == "grid"
                );
                Assert.Contains(read.Events, e => e.Kind == "xrefSubCommandEnd" && e.Text == "attach");
                CadRemoteEvent started = read.Events.First(e => e.Kind == "xrefSubCommandStart");
                Assert.Equal(Path.GetFullPath(file), Path.GetFullPath(started.File));
            }
        }

        [Fact]
        public void TheNewKindsAreListedInTheRefusalOfAnUnknownKind()
        {
            using (var harness = new Harness())
            {
                harness.Serve(new TestHost());
                CadApplication app = harness.Connect();

                CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                    app.GetEvents(0, 10, new[] { "idle" })
                );

                Assert.Contains("beginDeepClone", refused.Message);
                Assert.Contains("wblockEnded", refused.Message);
                Assert.Contains("xrefSubCommandAborted", refused.Message);
            }
        }
    }
}
