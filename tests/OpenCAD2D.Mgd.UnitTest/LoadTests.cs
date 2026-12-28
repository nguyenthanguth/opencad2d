using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Hosting;
using OpenCAD2D.Plugins;
using OpenCAD2D.Wpf.Plugins;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>A tool loaded from its .dll by NETLOAD, unloaded and reloaded, as any plugin.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class LoadTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "mgd-" + Guid.NewGuid().ToString("N"));
        private readonly string _dll;

        public LoadTests()
        {
            MgdHost.Register();
            string from = Path.Combine(_folder, "from");
            Directory.CreateDirectory(from);
            _dll = Path.Combine(from, "SampleNetload.dll");
            // Built beside the tests and kept out of their folder, where the runtime would take it for one of its own.
            File.Copy(
                Path.Combine(
                    AppContext.BaseDirectory.Replace("OpenCAD2D.Mgd.UnitTest", "OpenCAD2D.Mgd.SampleNetload"),
                    "SampleNetload.dll"
                ),
                _dll
            );
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (System.Exception exception)
                when (exception is IOException || exception is UnauthorizedAccessException)
            {
                // A copy the runtime still holds goes with the temporary folder.
            }
        }

        private CadPluginManager Manager(bool trusted) =>
            new CadPluginManager(
                new CadPluginAssemblyLoader(Path.Combine(_folder, "cache")),
                Path.Combine(_folder, "Plugins"),
                Path.Combine(_folder, "plugins.json"),
                Path.Combine(_folder, "copies")
            )
            {
                ConfirmUntrusted = _ => trusted,
            };

        private static CadCommandSession Session(CadPluginManager manager)
        {
            var registry = CadCommandRegistry.CreateDefault();
            manager.Attach(registry);
            return new CadCommandSession(CadDocument.From(new DxfDatabase("AC1032"), "load.dxf"), registry);
        }

        [Fact]
        public void Netload_GivesItsCommands_AndUnloadTakesThem()
        {
            using CadPluginManager manager = Manager(true);
            CadCommandSession session = Session(manager);

            string said = Tool.Type(session, "NETLOAD", _dll);

            Assert.True(said.Contains("Sample tool loaded."), said);
            Assert.Contains("Loaded SampleNetload", said);
            Assert.NotNull(session.Registry.Find("TT"));
            Assert.Contains("Got (1,2,0)", Tool.Type(session, "TT", "1,2"));

            Assert.True(manager.Unload("SampleNetload").Succeeded);
            Assert.Null(session.Registry.Find("TT"));
            Assert.True(manager.Reload("SampleNetload").Succeeded);
            Assert.Contains("Got (3,4,0)", Tool.Type(session, "TT", "3,4"));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void UnloadWhileACommandWaits_EndsIt()
        {
            using CadPluginManager manager = Manager(true);
            CadCommandSession session = Session(manager);
            manager.Load(_dll);

            session.Feed("TT");
            manager.Unload("SampleNetload");
            string said = Tool.Type(session, "1,2");

            Assert.Contains("was unloaded while TT ran", said);
            Tool.AssertEnded(session);
        }

        [Fact]
        public void AnUntrustedTool_IsNotLoaded()
        {
            using CadPluginManager manager = Manager(false);
            CadCommandSession session = Session(manager);

            CadPluginResult result = manager.Load(_dll);

            Assert.False(result.Succeeded);
            Assert.Null(session.Registry.Find("TT"));
        }
    }
}
