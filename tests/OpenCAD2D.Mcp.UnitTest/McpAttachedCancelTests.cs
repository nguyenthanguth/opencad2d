using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using ModelContextProtocol;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>A server attached to an app: the app's percent comes back as progress, and a cancel stops its work.</summary>
    public class McpAttachedCancelTests
    {
        private sealed class Heard : IProgress<ProgressNotificationValue>
        {
            private readonly Action<float> _told;

            public Heard(Action<float> told) => _told = told;

            public void Report(ProgressNotificationValue value) => _told(value.Progress);
        }

        // Lines, one with no number for a coordinate, which AUDIT fixes.
        private static string Damaged(string folder)
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < 300000; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0)));
            }

            string path = Path.Combine(folder, "bad.dxf");
            database.Save(path);
            string text = File.ReadAllText(path);
            int at = text.IndexOf("\nAcDbLine\n 10\n0", StringComparison.Ordinal);
            Assert.True(at > 0);
            File.WriteAllText(path, text.Insert(at + "\nAcDbLine\n 10\n".Length, "nan"));
            return path;
        }

        [Fact]
        public void AnAttachedAuditFix_TellsTheAppsPercent_AndACancelStopsItThere()
        {
            string folder = TestFolder.Make("attach-cancel");
            string path = Damaged(folder);

            using (TestApp app = TestApp.Start())
            using (var session = new McpSession(new McpOptions { Attach = true, RemoteFolder = app.Folder }))
            {
                session.Start();
                var tools = new DrawingTools(session);
                tools.OpenDrawing(path, true);
                var told = new List<float>();
                using var cancel = new CancellationTokenSource();
                bool modified = session.Run("info", false, drawing => drawing.IsModified);

                Assert.ThrowsAny<OperationCanceledException>(() =>
                    tools.Audit(
                        true,
                        new Heard(v =>
                        {
                            told.Add(v);
                            cancel.Cancel();
                        }),
                        cancel.Token
                    )
                );

                // Told by the app while it checked, before the check was over.
                Assert.InRange(told.First(), 0f, 39f);
                Assert.Equal(modified, session.Run("info", false, drawing => drawing.IsModified));
                // The line is still to be fixed.
                Assert.True(tools.Audit(false).Found > 0);
            }
        }

        // 300 000 lines take seconds to plot: the cancel comes while the app draws them, or before it starts.
        [Fact]
        public void AnAttachedPlotCancelled_IsStoppedInTheApp_AndLeavesTheOldFile()
        {
            string folder = TestFolder.Make("attach-plot-cancel");
            string path = Damaged(folder);
            string pdf = Path.Combine(folder, "kept.pdf");
            byte[] before = { 1, 2, 3, 4 };
            File.WriteAllBytes(pdf, before);

            using (TestApp app = TestApp.Start())
            using (var session = new McpSession(new McpOptions { Attach = true, RemoteFolder = app.Folder }))
            {
                session.Start();
                var tools = new DrawingTools(session);
                tools.OpenDrawing(path, true);
                using var cancel = new CancellationTokenSource(400);

                Assert.ThrowsAny<OperationCanceledException>(() =>
                    tools.PlotPdf(pdf, overwrite: true, cancel: cancel.Token)
                );

                // Answered once the app is free again: the plot has ended by then.
                Assert.False(session.Run("info", false, drawing => drawing.IsModified));
                Assert.Equal(before, File.ReadAllBytes(pdf));
                Assert.Single(Directory.GetFiles(folder, "*.pdf*"));
            }
        }

        [Fact]
        public void AnAttachedPictureCancelled_IsStoppedInTheApp()
        {
            string folder = TestFolder.Make("attach-png-cancel");
            string path = Damaged(folder);

            using (TestApp app = TestApp.Start())
            using (var session = new McpSession(new McpOptions { Attach = true, RemoteFolder = app.Folder }))
            {
                session.Start();
                var tools = new DrawingTools(session);
                tools.OpenDrawing(path, true);
                using var cancel = new CancellationTokenSource(200);

                Assert.ThrowsAny<OperationCanceledException>(() =>
                    tools.RenderPng(new[] { 0.0, 0, 300000, 300000 }, width: 8000, cancel: cancel.Token)
                );
                Assert.False(session.Run("info", false, drawing => drawing.IsModified));
            }
        }
    }
}
