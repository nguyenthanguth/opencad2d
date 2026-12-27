using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenCAD2D.Plugins;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The start-up window of a start that hands its file to the app running is not made, and a line of it names each plugin
    /// loading.
    /// </summary>
    public sealed class StartUpHandOverTests
    {
        [Fact]
        public void AStartWithAFileHandsOverOnlyWhereTheChannelIsTaken()
        {
            string app = "OpenCAD2D-test-" + Guid.NewGuid().ToString("N");
            string name = CadLaunchChannel.NameFor(app);

            Assert.False(CadLaunchChannel.IsClaimed(name));
            Assert.False(CadAppHost.HandsOver(new[] { "plan.dxf" }, app));

            using (CadLaunchChannel owner = CadLaunchChannel.TryClaim(name, _ => { }))
            {
                Assert.NotNull(owner);
                Assert.True(CadLaunchChannel.IsClaimed(name));
                Assert.True(CadAppHost.HandsOver(new[] { "plan.dxf" }, app));
                Assert.False(CadAppHost.HandsOver(Array.Empty<string>(), app));
                Assert.False(CadAppHost.HandsOver(new[] { "--register" }, app));
            }
        }

        [Fact]
        public void EachPluginLoadingIsALineAtThePluginsPlaceOnTheBar()
        {
            var seen = new List<CadStartStep>();
            var steps = new CadStartSteps(seen.Add, "OpenCAD2D");

            steps.Plugins();
            steps.Plugin("DrawRandom");
            steps.Plugin("HelloWorld");
            steps.Python();

            Assert.Equal(
                new[] { "Loading plugins…", "Loading DrawRandom…", "Loading HelloWorld…", "Preparing Python…" },
                seen.Select(s => s.Text).ToArray()
            );
            Assert.Equal(new[] { 50, 50, 50, 75 }, seen.Select(s => s.Percent).ToArray());
        }

        [Fact]
        public void EachPluginOfTheFolderIsAnnouncedBeforeItLoads()
        {
            string folder = Path.Combine(Path.GetTempPath(), "plugins-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(folder, "plugins"));

            try
            {
                File.WriteAllText(Path.Combine(folder, "plugins", "Bolts.dll"), "not a plugin");
                File.WriteAllText(Path.Combine(folder, "plugins", "Axes.dll"), "not a plugin");
                var announced = new List<string>();

                using (
                    var plugins = new CadPluginManager(
                        new OpenCAD2D.Wpf.Plugins.CadPluginAssemblyLoader(),
                        Path.Combine(folder, "plugins"),
                        Path.Combine(folder, "plugins.json"),
                        Path.Combine(folder, "copies")
                    )
                )
                {
                    plugins.LoadingAtStart = announced.Add;
                    plugins.LoadAtStart();
                }

                Assert.Equal(new[] { "Axes", "Bolts" }, announced);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
