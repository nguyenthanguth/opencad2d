using System;
using System.IO;
using System.Linq;
using System.Threading;
using OpenCAD2D.Plugins;
using OpenCAD2D.Wpf.Plugins;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A .bundle folder in the window (M19): read at the start, its AutoLISP in the drawing open, its parts in APPLOAD.</summary>
    public sealed class AppLoadBundleTests
    {
        [Fact]
        public void ABundleReadAtStart_LoadsIntoTheOpenDrawing_AndItsPartsAreListed()
        {
            Exception failure = null;
            Thread thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    Listed();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        private static void Listed()
        {
            string folder = Path.Combine(Path.GetTempPath(), "m19w-" + Guid.NewGuid().ToString("N"));
            string contents = Path.Combine(folder, "Bundles", "S.bundle", "Contents");
            Directory.CreateDirectory(contents);
            File.WriteAllText(Path.Combine(contents, "s.lsp"), "(defun c:BUNLSP () (princ))");
            File.WriteAllText(Path.Combine(contents, "lazy.dll"), "not read until BUNLAZY is typed");
            File.WriteAllText(Path.Combine(contents, "s.cuix"), "x");
            File.WriteAllText(
                Path.Combine(folder, "Bundles", "S.bundle", "PackageContents.xml"),
                "<ApplicationPackage Name=\"Stairs\"><Components>"
                    + "<ComponentEntry ModuleName=\"./Contents/s.lsp\"/>"
                    + "<ComponentEntry ModuleName=\"./Contents/lazy.dll\" LoadOnCommandInvocation=\"True\">"
                    + "<Commands><Command Global=\"BUNLAZY\"/></Commands></ComponentEntry>"
                    + "<ComponentEntry ModuleName=\"./Contents/s.cuix\"/>"
                    + "</Components></ApplicationPackage>"
            );
            var manager = new CadPluginManager(
                new CadPluginAssemblyLoader(),
                Path.Combine(folder, "Plugins"),
                Path.Combine(folder, "plugins.json"),
                Path.Combine(folder, "copies")
            );
            manager.BundleFolders.Add(Path.Combine(folder, "Bundles"));
            var model = new MainViewModel { SettingsPath = Path.Combine(folder, "settings.json") };
            GlobalSettings changed = model.Settings.Clone();
            changed.SecureLoad = 0;
            model.ApplySettings(changed);
            string room = Path.Combine(folder, "room.dxf");
            TestFiles.Room(out _, out _).Save(room);
            Assert.True(model.Open(room));

            try
            {
                model.UsePlugins(manager, loadAtStart: true);

                Assert.Contains("BUNLSP", model.Session.LispCommandNames);
                using var dialog = new AppLoadViewModel(model);
                AppLoadRow lisp = dialog.Rows.Single(r => r.Name == "s.lsp");
                AppLoadRow lazy = dialog.Rows.Single(r => r.Name == "lazy");
                AppLoadRow menus = dialog.Rows.Single(r => r.Name == "./Contents/s.cuix");
                Assert.Equal("Stairs: loaded", lisp.BadgeText);
                Assert.Equal("Stairs: loads with its command", lazy.BadgeText);
                Assert.Equal("BUNLAZY", lazy.Commands);
                Assert.False(lazy.IsOn);
                Assert.Equal("Stairs: left out", menus.BadgeText);
                Assert.False(menus.CanChangeOn);
                Assert.Equal("Lisp 1", dialog.LispChipText);

                // What cannot be loaded is left alone by the buttons.
                dialog.ChooseRows(new[] { menus });
                dialog.ReloadCommand.Execute(null);
                dialog.UnloadCommand.Execute(null);
                Assert.False(dialog.HasLoadError);
                Assert.Equal(3, dialog.Rows.Count);
            }
            finally
            {
                manager.Dispose();
                Directory.Delete(folder, true);
            }
        }
    }
}
