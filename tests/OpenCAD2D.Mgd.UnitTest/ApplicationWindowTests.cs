using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Wpf;
using Xunit;
using Application = OpenCAD2D.ApplicationServices.Core.Application;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The drawings of the app's own view model, on a thread with a real dispatcher and no window.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ApplicationWindowTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "m18w-" + Guid.NewGuid().ToString("N"));

        public ApplicationWindowTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            CadCodeHost.ActiveSession = null;
            CadCodeHost.Documents = null;
            Directory.Delete(_folder, true);
        }

        private MainViewModel Model()
        {
            Hosting.MgdHost.Register();
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder, "settings.json") };
            CadCodeHost.ActiveSession = () => model.Session;
            CadCodeHost.Documents = () => model.PluginDocuments;
            return model;
        }

        private string Drawing(string name)
        {
            string file = Path.Combine(_folder, name);
            new DxfDatabase("AC1032").Save(file);
            return file;
        }

        [Fact]
        public void A_handler_keeps_a_drawing_open_and_the_events_tell_what_comes_and_goes()
        {
            var told = new List<string>();
            MainViewModel model = null;
            Document second = null;
            DocumentCollectionEventHandler created = (s, e) => told.Add("created " + Name(e.Document));
            DocumentCollectionEventHandler activated = (s, e) => told.Add("activated " + Name(e.Document));
            DocumentCollectionEventHandler going = (s, e) => told.Add("going " + Name(e.Document));
            DocumentBeginCloseEventHandler veto = (s, e) => e.Veto();

            static string Name(Document d) => Path.GetFileName(d.Name);

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    model.Open(Drawing("a.dxf"));
                    Application.DocumentManager.DocumentCreated += created;
                    Application.DocumentManager.DocumentActivated += activated;
                    Application.DocumentManager.DocumentToBeDestroyed += going;
                },
                () =>
                {
                    model.Open(Drawing("b.dxf"));
                    second = Application.DocumentManager.MdiActiveDocument;
                    Assert.Equal(2, Application.DocumentManager.Count);
                    second.BeginDocumentClose += veto;
                    Assert.False(model.CloseDocument());
                    Assert.False(model.ConfirmExit());
                    Assert.Equal(2, Application.DocumentManager.Count);
                    second.BeginDocumentClose -= veto;
                    Assert.True(model.CloseDocument());
                },
                () =>
                {
                    Application.DocumentManager.DocumentCreated -= created;
                    Application.DocumentManager.DocumentActivated -= activated;
                    Application.DocumentManager.DocumentToBeDestroyed -= going;
                }
            );

            Assert.Equal(new[] { "created b.dxf", "activated b.dxf", "going b.dxf", "activated a.dxf" }, told);
        }

        [Fact]
        public void A_command_from_outside_waits_for_what_the_code_awaits()
        {
            var said = new List<string>();
            MainViewModel model = null;
            var later = new TaskCompletionSource<bool>();
            DocumentCollection.ExecutionResult result = null;

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    model.Open(Drawing("c.dxf"));
                },
                () =>
                    result = Application.DocumentManager.ExecuteInCommandContextAsync(
                        async _ =>
                        {
                            said.Add("in " + model.Session.IsRunning);
                            await later.Task;
                            said.Add("after " + model.Session.IsRunning);
                        },
                        null
                    ),
                () =>
                {
                    Assert.False(result.IsCompleted);
                    later.SetResult(true);
                },
                () => System.Threading.Thread.Sleep(200),
                () => System.Threading.Thread.Sleep(200),
                () =>
                {
                    Assert.True(result.IsCompleted);
                    Assert.False(model.Session.IsRunning);
                }
            );

            Assert.Equal(new[] { "in True", "after True" }, said);
        }
    }
}
