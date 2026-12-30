using System;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Plugins.UnitTest
{
    /// <summary>
    /// NETLOAD with a name that has no folder, as AutoCAD 2021 looks for it at LEGACYCODESEARCH 0: on the support path, not in
    /// the current folder ("Unable to load zz.dll assembly."); at 1 there too.
    /// </summary>
    public sealed class BarePluginNameTests : IDisposable
    {
        private readonly PluginFiles _files = new PluginFiles();
        private readonly string _name = "c80" + Guid.NewGuid().ToString("N") + ".dll";

        public BarePluginNameTests() =>
            File.Copy(_files.Sample(), Path.Combine(Directory.GetCurrentDirectory(), _name));

        public void Dispose()
        {
            // .NET Framework holds no lock on the file: a plugin is loaded from a copy.
            File.Delete(Path.Combine(Directory.GetCurrentDirectory(), _name));
            _files.Dispose();
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheAssemblyOfTheCurrentFolder_IsLoadedOnlyAtLegacyCodeSearch1(bool legacy)
        {
            var registry = CadCommandRegistry.CreateDefault();

            using (CadPluginManager manager = _files.Manager(true))
            {
                manager.Attach(registry);
                CadCommandSession session = PluginFiles.Session(PluginFiles.Circles(), registry);
                session.LoadSecurity.SecureLoad = 0;
                session.LoadSecurity.LegacyCodeSearch = legacy;

                session.Feed("NETLOAD");
                session.Feed(_name);

                Assert.Equal(legacy, manager.Plugins.Any(p => p.IsLoaded));
                Assert.Equal(!legacy, session.History.Contains("Unable to load " + _name + " assembly."));
                manager.Detach(registry);
            }
        }
    }
}
