using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>The per-op request counter on <see cref="CadRemoteServer"/>, read in-process and over the debug op.</summary>
    public class RemoteDebugOpCountsTests
    {
        [Fact]
        public void The_server_counts_every_answered_op_and_reset_clears_the_counts()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                var database = new DxfDatabase("AC1027");
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0)));
                host.Add(CadDocument.From(database, "A.dxf"));
                CadRemoteServer server = harness.Serve(host);
                CadApplication app = harness.Connect();

                // Connect sends hello; reset starts a clean window for the next ops.
                IReadOnlyDictionary<string, long> before = app.GetOpCounts(reset: true);
                Assert.True(before.TryGetValue(RemoteOps.Hello, out long hellos) && hellos >= 1);
                Assert.Empty(server.OpCounts());

                CadRemoteDocument document = app.ActiveDocument;
                _ = document.GetDatabase();

                IReadOnlyDictionary<string, long> overPipe = app.GetOpCounts();
                IReadOnlyDictionary<string, long> inProcess = server.OpCounts();

                Assert.Equal(1, server.OpCount(RemoteOps.Database));
                Assert.Equal(1, overPipe[RemoteOps.Database]);
                Assert.Equal(1, inProcess[RemoteOps.Database]);
                Assert.False(overPipe.ContainsKey(RemoteDebugOps.OpCounts));
                Assert.True(overPipe[RemoteOps.Documents] >= 1);

                // Reading without reset leaves the counts intact; reading with reset clears them.
                Assert.Equal(1, app.GetOpCounts(reset: true)[RemoteOps.Database]);
                Assert.Equal(0, server.OpCount(RemoteOps.Database));
                Assert.Empty(app.GetOpCounts());
            }
        }

        [Fact]
        public void Distinct_op_names_past_the_cap_fold_into_one_bucket_so_the_counter_stays_bounded()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(CadDocument.From(new DxfDatabase("AC1027"), "A.dxf"));
                CadRemoteServer server = harness.Serve(host);
                CadApplication app = harness.Connect();
                _ = app.GetOpCounts(reset: true);

                const int Overflow = 15;

                for (int i = 0; i < CadRemoteServer.MaxTrackedOps + Overflow; i++)
                {
                    string name = "unknown_op_" + i;
                    Assert.Throws<CadRemoteException>(() => app.Connection.Request(new JsonObject().Set("op", name)));
                }

                // A name already recorded still increments its own slot without spilling into the overflow bucket.
                Assert.Throws<CadRemoteException>(() =>
                    app.Connection.Request(new JsonObject().Set("op", "unknown_op_0"))
                );

                IReadOnlyDictionary<string, long> counts = app.GetOpCounts();

                Assert.Equal(CadRemoteServer.MaxTrackedOps + 1, counts.Count);
                Assert.Equal(2, counts["unknown_op_0"]);
                Assert.False(counts.ContainsKey("unknown_op_" + CadRemoteServer.MaxTrackedOps));
                Assert.Equal(Overflow, counts[CadRemoteServer.OtherOpsKey]);
                Assert.Equal(Overflow, server.OpCount(CadRemoteServer.OtherOpsKey));
            }
        }
    }
}
