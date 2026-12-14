using System;
using System.IO;
using System.Linq;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.Remote;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The event log of the window's drawings (EV-7): the events of the drawings coming and going, which the window raises, and the
    /// commands typed in a drawing, read through the remote channel; and the two hosts the window makes (for the app's server and
    /// for its tools') logging into one ring.
    /// </summary>
    public sealed class RemoteEventsHostTests
    {
        private sealed class InlineDispatcher : ICadRemoteDispatcher
        {
            public void Invoke(Action action) => action();
        }

        [Fact]
        public void ADrawingOpenedAndACommandTypedInIt_AreLoggedWithTheWindowsDocumentEvents()
        {
            using (var folder = new TestFolder())
            {
                string room = folder.Write("room.dxf", TestFiles.Room(out _, out _));
                string plan = folder.Write("plan.dxf", new DxfDatabase("AC1027"));
                var model = new MainViewModel();
                Assert.True(model.Open(room));
                var host = new CadAppRemoteHost(model, () => "room.dxf - OpenCAD2D", Dispatcher.CurrentDispatcher);

                using (
                    var server = new CadRemoteServer(
                        host,
                        new InlineDispatcher(),
                        Path.Combine(folder.FullPath, "remote"),
                        "wpf"
                    )
                )
                {
                    server.Start();

                    using (
                        var app = new CadApplication(
                            CadApplication.GetRunning(Path.Combine(folder.FullPath, "remote")).Single()
                        )
                    )
                    {
                        long start = app.GetEvents().Next;

                        CadRemoteDocument opened = app.Open(plan);
                        opened.SendCommand("LINE 0,10 500,10\n\n");
                        CadRemoteEvents read = app.GetEvents(start);

                        string[] kinds = read.Events.Select(e => e.Kind).ToArray();
                        Assert.Contains("documentCreated", kinds);
                        Assert.Contains("documentActivated", kinds);
                        Assert.Equal(
                            new[] { "commandWillStart", "objectAppended", "commandEnded" },
                            read.Events.Where(e => e.Kind.StartsWith("command") || e.Kind.StartsWith("object"))
                                .Select(e => e.Kind)
                                .ToArray()
                        );
                        Assert.All(
                            read.Events.Where(e =>
                                e.Kind == "documentCreated"
                                || e.Kind.StartsWith("command")
                                || e.Kind.StartsWith("object")
                            ),
                            e => Assert.Equal("plan.dxf", e.Document)
                        );
                        Assert.False(read.Dropped);
                        Assert.DoesNotContain("idle", kinds);
                    }
                }
            }
        }

        [Fact]
        public void TheHostsOfTheAppAndOfItsTools_LogIntoTheSameRing()
        {
            var model = new MainViewModel();

            CadEventRecorder first = CadEventRecorder.For(
                new CadAppRemoteHost(model, () => "OpenCAD2D", Dispatcher.CurrentDispatcher)
            );
            CadEventRecorder second = CadEventRecorder.For(
                new CadAppRemoteHost(model, () => "OpenCAD2D", Dispatcher.CurrentDispatcher)
            );

            Assert.Same(first, second);
            Assert.NotSame(
                first,
                CadEventRecorder.For(
                    new CadAppRemoteHost(new MainViewModel(), () => "OpenCAD2D", Dispatcher.CurrentDispatcher)
                )
            );
        }
    }
}
