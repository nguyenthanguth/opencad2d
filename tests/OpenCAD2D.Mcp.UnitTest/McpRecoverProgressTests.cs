using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using OpenCAD2D.TestSupport;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>RECOVER and AUDIT through MCP on a drawing file give progress and can be cancelled.</summary>
    public class McpRecoverProgressTests
    {
        private sealed class Heard : IProgress<ProgressNotificationValue>
        {
            private readonly Action<float> _told;

            public Heard(Action<float> told) => _told = told;

            public void Report(ProgressNotificationValue value) => _told(value.Progress);
        }

        [Fact]
        public async Task Recover_TellsItsProgressToTheClient()
        {
            string folder = TestFolder.Make("recover-progress");
            string path = Path.Combine(folder, "plan.dwg");
            LostDwgMap.Write(path);
            var told = new ConcurrentQueue<float>();

            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());

            // Heard for as long as the client lives: a call's own listener ends with its answer, which can overtake the
            // progress of a recovery of some milliseconds.
            await using IAsyncDisposable heard = harness.Client.RegisterNotificationHandler(
                NotificationMethods.ProgressNotification,
                (notification, _) =>
                {
                    told.Enqueue(notification.Params["progress"].GetValue<float>());
                    return default;
                }
            );
            CallToolResult result = await harness.Client.CallToolAsync(
                "open_drawing",
                new System.Collections.Generic.Dictionary<string, object> { ["path"] = path, ["recover"] = true },
                new Progress<ProgressNotificationValue>()
            );

            Assert.False(result.IsError == true);
            SpinWait.SpinUntil(() => !told.IsEmpty, TimeSpan.FromSeconds(10));
            Assert.NotEmpty(told);
            Assert.All(told, v => Assert.InRange(v, 0f, 100f));
        }

        [Fact]
        public void Recover_Cancelled_KeepsTheDrawingThatWasOpen()
        {
            string folder = TestFolder.Make("recover-cancel");
            string path = Path.Combine(folder, "plan.dwg");
            LostDwgMap.Write(path);

            using (var session = new McpSession(new McpOptions()))
            {
                session.Start();
                var tools = new DrawingTools(session);
                string plate = Drawings.Plate(folder);
                tools.OpenDrawing(plate, true);
                using var cancel = new CancellationTokenSource();

                Assert.ThrowsAny<OperationCanceledException>(() =>
                    tools.OpenDrawing(path, true, true, new Heard(_ => cancel.Cancel()), cancel.Token)
                );
                Assert.True(cancel.IsCancellationRequested);
                Assert.Equal(plate, session.Run("info", false, drawing => drawing.Path));
            }
        }

        [Fact]
        public void AuditFix_Cancelled_LeavesTheDrawingAndItsUndoAsTheyWere()
        {
            string folder = TestFolder.Make("audit-cancel");
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < 2000; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0)));
            }

            string path = Path.Combine(folder, "bad.dxf");
            database.Save(path);
            string text = File.ReadAllText(path);
            text = text.Replace("\n 40\n", "\n 40\n", StringComparison.Ordinal);
            int at = text.IndexOf("\nAcDbLine\n 10\n0", StringComparison.Ordinal);
            Assert.True(at > 0);
            File.WriteAllText(path, text.Insert(at + "\nAcDbLine\n 10\n".Length, "nan"));

            using (var session = new McpSession(new McpOptions()))
            {
                session.Start();
                var tools = new DrawingTools(session);
                tools.OpenDrawing(path, true);
                var told = new ConcurrentQueue<float>();
                using var cancel = new CancellationTokenSource();
                bool modified = session.Run("info", false, drawing => drawing.IsModified);

                Assert.ThrowsAny<OperationCanceledException>(() =>
                    tools.Audit(
                        true,
                        new Heard(v =>
                        {
                            told.Enqueue(v);
                            cancel.Cancel();
                        }),
                        cancel.Token
                    )
                );
                Assert.NotEmpty(told);
                Assert.Equal(modified, session.Run("info", false, drawing => drawing.IsModified));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Audit_OfACleanDrawing_EndsItsProgressAtTheTotal_NeverGoingBack(bool fix)
        {
            string folder = TestFolder.Make("audit-clean");

            using (var session = new McpSession(new McpOptions()))
            {
                session.Start();
                var tools = new DrawingTools(session);
                tools.OpenDrawing(Drawings.Plate(folder), true);
                var told = new ConcurrentQueue<float>();

                Assert.Equal(0, tools.Audit(fix, new Heard(told.Enqueue)).Found);

                Assert.Equal(100f, told.Last());
                Assert.Equal(told.OrderBy(v => v), told);
            }
        }

        [Fact]
        public void Recover_EndsItsProgressAtTheTotal_NeverGoingBack()
        {
            string folder = TestFolder.Make("recover-total");
            string path = Path.Combine(folder, "plan.dwg");
            LostDwgMap.Write(path);

            using (var session = new McpSession(new McpOptions()))
            {
                session.Start();
                var tools = new DrawingTools(session);
                var told = new ConcurrentQueue<float>();

                tools.OpenDrawing(path, true, true, new Heard(told.Enqueue));

                Assert.Equal(100f, told.Last());
                Assert.Equal(told.OrderBy(v => v), told);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void OpenDrawing_CancelledBeforeItStarts_LeavesTheDrawingThatWasOpen(bool recover)
        {
            string folder = TestFolder.Make("open-cancelled");

            using (var session = new McpSession(new McpOptions()))
            {
                session.Start();
                var tools = new DrawingTools(session);
                string plate = Drawings.Plate(folder);
                tools.OpenDrawing(plate, true);
                string other = Path.Combine(folder, "other.dxf");
                File.Copy(plate, other);
                using var cancel = new CancellationTokenSource();
                cancel.Cancel();
                cancel.Cancel();

                Assert.ThrowsAny<OperationCanceledException>(() =>
                    tools.OpenDrawing(other, true, recover, null, cancel.Token)
                );

                Assert.Equal(plate, session.Run("info", false, drawing => drawing.Path));

                // Nothing is left held of the file not opened.
                File.Delete(other);
                Assert.False(File.Exists(other));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Audit_CancelledBeforeItStarts_ChangesNothing(bool fix)
        {
            string folder = TestFolder.Make("audit-before");

            using (var session = new McpSession(new McpOptions()))
            {
                session.Start();
                var tools = new DrawingTools(session);
                tools.OpenDrawing(Drawings.Plate(folder), true);
                using var cancel = new CancellationTokenSource();
                cancel.Cancel();

                Assert.ThrowsAny<OperationCanceledException>(() => tools.Audit(fix, null, cancel.Token));

                Assert.False(session.Run("info", false, drawing => drawing.IsModified));
            }
        }
    }
}
