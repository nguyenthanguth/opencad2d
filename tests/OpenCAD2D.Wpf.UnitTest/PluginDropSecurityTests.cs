using System;
using System.Collections.Generic;
using System.IO;
using OpenCAD2D.Plugins;
using OpenCAD2D.Wpf.Plugins;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A .dll dropped on the window from a folder that is not trusted gets the warning APPLOAD gives.</summary>
    public sealed class PluginDropSecurityTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void ADllOutsideTheTrustedFoldersIsAskedAbout()
        {
            var manager = new CadPluginManager(
                new CadPluginAssemblyLoader(),
                Path.Combine(_folder.FullPath, "plugins"),
                Path.Combine(_folder.FullPath, "plugins.json"),
                Path.Combine(_folder.FullPath, "copies")
            );
            using (manager)
            {
                var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
                manager.LoadSecurity = model.LoadSecurity; // as the app host does
                model.UsePlugins(manager, loadAtStart: false);
                model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _)));
                var asked = new List<string>();
                model.LoadSecurity.Ask = path =>
                {
                    asked.Add(path);
                    return CadLoadAnswer.DoNotLoad;
                };
                string dll = Path.Combine(_folder.FullPath, "tool.dll");
                File.WriteAllText(dll, "x");

                model.DropFiles(new[] { dll });

                Assert.Equal(new[] { dll }, asked);
            }
        }
    }
}
