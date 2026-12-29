using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.Plugins;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The review of C71: a drawing not yet saved is told to a plugin's menu on its tab as any other.</summary>
    public sealed class ReviewC71PluginMenuTests : IDisposable
    {
        private readonly PluginWindowKit _kit = new PluginWindowKit();

        public void Dispose() => _kit.Dispose();

        [Fact]
        public void ADrawingNotYetSavedIsSelectedByItsTabsOwnPath()
        {
            MainViewModel model = _kit.Opened(out _, out _, out _);
            model.NewDrawing();
            model.IsFileListShown = false;
            var asked = new List<CadDrawingsRequest>();
            _kit.LoadHook(model, host => host.AddDrawingsMenu(request =>
                {
                    asked.Add(request);
                    return new[] { new CadPluginMenuItem("Hook item", c => { }) };
                }));
            FileTabViewModel tab = model.FileTabs.Last(t => !t.IsStart);

            model.TabMenu(tab);

            Assert.False(string.IsNullOrEmpty(tab.Path));
            Assert.Equal(new[] { tab.Path }, Assert.Single(asked).SelectedPaths);
            Assert.NotNull(asked[0].Document);
        }
    }
}
