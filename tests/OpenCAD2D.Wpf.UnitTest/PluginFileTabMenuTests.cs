using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.Plugins;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>What a plugin's DRAWINGS menu is told of the rows selected when it is asked for a file tab.</summary>
    public sealed class PluginFileTabMenuTests : IDisposable
    {
        private readonly PluginWindowKit _kit = new PluginWindowKit();

        public void Dispose() => _kit.Dispose();

        private (MainViewModel Model, List<CadDrawingsRequest> Asked) Two(bool listShown)
        {
            MainViewModel model = _kit.Opened(out _, out _, out _);
            Assert.True(model.Open(_kit.Folder.Write("other.dxf", TestFiles.Columns(out _, out _, out _))));
            model.IsFileListShown = listShown;
            var asked = new List<CadDrawingsRequest>();
            _kit.LoadHook(model, host => host.AddDrawingsMenu(request =>
                {
                    asked.Add(request);
                    return new[] { new CadPluginMenuItem("Hook item", c => { }) };
                }));
            return (model, asked);
        }

        private static FileTabViewModel Tab(MainViewModel model, string name) =>
            model.FileTabs.Single(t => !t.IsStart && t.Name == name);

        [Theory]
        [InlineData("columns.dxf")]
        [InlineData("other.dxf")]
        public void WithTheListClosedATabsMenuSelectsTheTabsOwnPath(string name)
        {
            (MainViewModel model, List<CadDrawingsRequest> asked) = Two(false);
            FileTabViewModel tab = Tab(model, name);

            model.TabMenu(tab);

            Assert.Equal(new[] { tab.Path }, Assert.Single(asked).SelectedPaths);
            Assert.Equal(tab.Path, asked[0].Path);
        }

        [Fact]
        public void WithTheListOpenATabWhoseRowIsNotSelectedSelectsItsOwnPathAlone()
        {
            (MainViewModel model, List<CadDrawingsRequest> asked) = Two(true);
            model.SelectFileRow(model.FileRows.Single(r => r.Label == "other.dxf"), false, false);
            FileTabViewModel tab = Tab(model, "columns.dxf");

            model.TabMenu(tab);

            Assert.Equal(new[] { tab.Path }, Assert.Single(asked).SelectedPaths);
        }

        [Fact]
        public void TheRowsSelectedAreStillGivenWhereTheTabsIsAmongThem()
        {
            (MainViewModel model, List<CadDrawingsRequest> asked) = Two(true);
            model.SelectFileRow(model.FileRows.Single(r => r.Label == "columns.dxf"), false, false);
            model.SelectFileRow(model.FileRows.Single(r => r.Label == "other.dxf"), true, false);

            model.TabMenu(Tab(model, "columns.dxf"));

            Assert.Equal(2, Assert.Single(asked).SelectedPaths.Count);
        }
    }
}
