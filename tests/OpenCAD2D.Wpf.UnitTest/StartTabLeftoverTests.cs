using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A word typed on the Start tab, REVERT's place among the tabs, and the template menu read off the window's thread.</summary>
    public sealed class StartTabLeftoverTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c29-" + Guid.NewGuid().ToString("N"));

        public StartTabLeftoverTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        private MainViewModel Opened(params string[] names)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder, "settings.json") };

            foreach (string name in names)
            {
                string path = Path.Combine(_folder, name);
                var database = new DxfDatabase("AC1027");
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
                database.Save(path);
                Assert.True(model.Open(path));
            }

            return model;
        }

        private static string[] Names(MainViewModel model) =>
            model.FileTabs.Where(t => !t.IsStart).Select(t => t.Name).ToArray();

        [Fact]
        public void AVariableTypedOnTheStartTabIsRefusedAsByTheStartTab()
        {
            MainViewModel model = Opened("a.dxf");
            model.ActivateTab(model.FileTabs[0]);
            Assert.True(model.IsStartShown);

            model.Execute("LTSCALE");

            Assert.Equal(
                "The Start tab takes no commands: click a drawing's tab, or type NEW or OPEN.",
                model.History.Last()
            );
        }

        [Fact]
        public void RevertLeavesTheTabWhereItIs()
        {
            MainViewModel model = Opened("a.dxf", "b.dxf", "c.dxf");
            model.ActivateTab(model.FileTabs.Single(t => t.Name == "b.dxf"));

            Assert.True(model.RevertDocument());

            Assert.Equal(new[] { "a.dxf", "b.dxf", "c.dxf" }, Names(model));
            Assert.Equal("b.dxf", model.FileTabs.Single(t => t.IsCurrent).Name);
        }

        [Fact]
        public void RevertLeavesADraggedTabWhereItIs()
        {
            MainViewModel model = Opened("a.dxf", "b.dxf", "c.dxf");
            model.MoveTab(model.FileTabs.Single(t => t.Name == "c.dxf"), 0);

            Assert.True(model.RevertDocument());

            Assert.Equal(new[] { "c.dxf", "a.dxf", "b.dxf" }, Names(model));
        }

        [Fact]
        public void TheTemplateMenuIsReadOffTheWindowsThread()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder, "settings.json") };
            File.WriteAllText(Path.Combine(_folder, "mm.dwt"), string.Empty);
            GlobalSettings settings = model.Settings.Clone();
            settings.TemplateFolder = _folder;
            model.ApplySettings(settings);

            // A thread of its own, as the window's is, that waits: the thread of a test belongs to the pool, which may give it
            // the reading while the test awaits.
            int asking = 0;
            IReadOnlyList<CadMenuItemViewModel> items = null;
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    asking = Environment.CurrentManagedThreadId;
                    items = model.StartTemplateMenuAsync().GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            Assert.Null(failure);
            Assert.Contains(items, i => i.Header == "mm.dwt");
            Assert.NotEqual(asking, model.TemplatesReadOnThread);
        }
    }
}
