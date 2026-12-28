using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// A plot or a picture a program asks for, cancelled while the app draws it or stopped by Esc there: nothing is written, a
    /// file of the name stays as it was, the drawing has no step, and the next call is done.
    /// </summary>
    public class RemotePlotStoppedTests
    {
        private static readonly byte[] Before = { 1, 2, 3, 4 };

        private static CadDocument Lines(DrawingHost host, Func<bool> poll)
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < 3000; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(100, i + 1, 0)));
            }

            CadDocument document = CadDocument.From(database, "A-101.dxf");
            host.Inner.Add(document);
            CadCommandSession session = host.SessionOf(document);
            int now = 0;
            session.Progress.Clock = () => now += 100;
            session.Progress.CancelPoll = poll;
            return document;
        }

        [Theory]
        [InlineData("plot")]
        [InlineData("publish")]
        [InlineData("svg")]
        public void ACallCancelledWhileTheAppDrawsIt_WritesNothing(string kind)
        {
            using (var harness = new Harness())
            using (var cancel = new CancellationTokenSource())
            {
                string folder = Path.Combine(Path.GetTempPath(), "c47r-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                var host = new DrawingHost();
                // The app's thread cancels the client while it draws, and gives the stop time to reach it.
                CadDocument document = Lines(host, () =>
                {
                    if (!cancel.IsCancellationRequested)
                    {
                        cancel.Cancel();
                        Thread.Sleep(1000);
                    }

                    return false;
                });
                using CadRemoteServer server = Serve(harness, host);
                CadApplication app = harness.Connect();
                CadRemoteDocument drawing = app.Documents.Single();
                string path = Path.Combine(folder, kind == "svg" ? "kept.svg" : "kept.pdf");
                File.WriteAllBytes(path, Before);

                Assert.ThrowsAny<OperationCanceledException>(() =>
                    app.Watched(
                        () =>
                        {
                            if (kind == "plot")
                            {
                                drawing.PlotPdf(path, true, new CadRemotePlotRequest());
                            }
                            else if (kind == "publish")
                            {
                                drawing.PublishPdf(path, true, new[] { new CadRemotePlotRequest() });
                            }
                            else
                            {
                                drawing.ExportSvg(path, true, new CadRemoteRenderRequest());
                            }

                            return 0;
                        },
                        null,
                        cancel.Token
                    )
                );

                Assert.Equal(Before, File.ReadAllBytes(path));
                Assert.Equal(new[] { path }, Directory.GetFiles(folder));
                Assert.Null(document.NextUndo);
                Assert.True(drawing.SendCommand("LINE 0,0 1,1\n\n").Completed);
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void EscInTheAppWhileItPlotsForAProgram_WritesNothing()
        {
            using (var harness = new Harness())
            {
                string folder = Path.Combine(Path.GetTempPath(), "c47r-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                var host = new DrawingHost();
                Lines(host, () => true);
                using CadRemoteServer server = Serve(harness, host);
                CadRemoteDocument drawing = harness.Connect().Documents.Single();
                string path = Path.Combine(folder, "kept.pdf");
                File.WriteAllBytes(path, Before);

                // Told as the program is told of any Esc, not as a request the app could not do.
                CadRemoteException stopped = Assert.Throws<CadRemoteException>(() =>
                    drawing.PlotPdf(path, true, new CadRemotePlotRequest())
                );
                Assert.True(stopped.IsCancelled, stopped.Message);

                Assert.Equal(Before, File.ReadAllBytes(path));
                Assert.Equal(new[] { path }, Directory.GetFiles(folder));
                Directory.Delete(folder, true);
            }
        }

        private static CadRemoteServer Serve(Harness harness, DrawingHost host)
        {
            var server = new CadRemoteServer(
                host,
                new InlineDispatcher(host.Inner.Gate),
                harness.Folder,
                Guid.NewGuid().ToString("N").Substring(0, 8)
            );
            server.Start();
            return server;
        }

        // An app that draws: it asks the meter of the work as the writers of OpenCAD2D.Rendering do, and writes its file at the
        // end. The server is what gives the work its meter.
        [Theory]
        [InlineData("plot")]
        [InlineData("publish")]
        public void WhatAPlotHadToSayOfAPage_ReachesTheClient(string kind)
        {
            using (var harness = new Harness())
            {
                var host = new DrawingHost { Warning = "The plot style table mine.ctb is not read." };
                Lines(host, null);
                using CadRemoteServer server = Serve(harness, host);
                CadRemoteDocument drawing = harness.Connect().Documents.Single();
                string path = Path.Combine(harness.Folder, "a.pdf");

                CadRemotePlotResult result =
                    kind == "plot"
                        ? drawing.PlotPdf(path, false, new CadRemotePlotRequest())
                        : drawing.PublishPdf(path, false, new[] { new CadRemotePlotRequest() });

                Assert.Equal(host.Warning, Assert.Single(result.Pages).Warning);
            }
        }

        private sealed class DrawingHost : ICadRemoteHost, ICadRemoteOutput
        {
            public TestHost Inner { get; } = new TestHost();

            /// <summary>What a plot of this host says of its page.</summary>
            public string Warning { get; set; }

            public string Title => Inner.Title;
            public IReadOnlyList<CadDocument> Documents => Inner.Documents;
            public CadDocument ActiveDocument => Inner.ActiveDocument;

            public CadDocument Open(string path) => Inner.Open(path);

            public CadDocument New(string template) => Inner.New(template);

            public void Activate(CadDocument document) => Inner.Activate(document);

            public CadCommandSession SessionOf(CadDocument document) => Inner.SessionOf(document);

            public void Type(CadDocument document, string line) => Inner.Type(document, line);

            public void Save(CadDocument document) => Inner.Save(document);

            public void SaveAs(CadDocument document, string path, string version) =>
                Inner.SaveAs(document, path, version);

            public void Close(CadDocument document) => Inner.Close(document);

            private static void Draw(string path)
            {
                for (int i = 0; i < 20; i++)
                {
                    CadProgressMeter.Current?.ThrowIfCancelled();
                }

                File.WriteAllText(path, "drawn");
            }

            public CadRemotePicture RenderPng(CadDocument document, CadRemoteRenderRequest request) =>
                throw new NotSupportedException();

            public void WriteSvg(CadDocument document, string path, CadRemoteRenderRequest request) => Draw(path);

            public CadPlotPage PlotPdf(CadDocument document, string path, CadRemotePlotRequest request)
            {
                Draw(path);
                CadPlotPage page = CadPlotPage.Compute(
                    document,
                    document.ModelSpace,
                    new CadPlotSettings(),
                    DisplayBox.Empty
                );
                page.Warning = Warning;
                return page;
            }

            public IReadOnlyList<CadPlotPage> PublishPdf(
                CadDocument document,
                string path,
                IReadOnlyList<CadRemotePlotRequest> sheets
            ) => new[] { PlotPdf(document, path, sheets[0]) };
        }
    }
}
