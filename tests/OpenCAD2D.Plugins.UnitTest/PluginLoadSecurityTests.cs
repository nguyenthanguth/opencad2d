using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenCAD2D.Plugins;
using Xunit;

namespace OpenCAD2D.Plugins.UnitTest
{
    /// <summary>
    /// A plugin outside the Plugins folder obeys SECURELOAD and TRUSTEDPATHS as AutoCAD 2021's NETLOAD does (measured in
    /// accoreconsole): 0 loads from anywhere, 1 loads from a trusted folder and asks about any other, 2 loads from a trusted
    /// folder only; a TRUSTEDPATHS entry trusts its folder alone, and one ending in <c>\...</c> every folder below it too.
    /// </summary>
    public sealed class PluginLoadSecurityTests : IDisposable
    {
        private readonly PluginFiles _files = new PluginFiles();

        public void Dispose() => _files.Dispose();

        private CadPluginManager Secured(CadLoadSecurity security, string shadow = null)
        {
            var manager = new CadPluginManager(
                new Wpf.Plugins.CadPluginAssemblyLoader(_files.CacheFolder),
                _files.PluginFolder,
                _files.SettingsPath,
                shadow ?? _files.ShadowFolder
            )
            {
                LoadSecurity = security,

                // The old question is not the one asked once a gate is given.
                ConfirmUntrusted = p => throw new InvalidOperationException("ConfirmUntrusted is not to be asked."),
            };
            return manager;
        }

        private static CadLoadSecurity Gate(
            int secureLoad,
            string trustedPaths = "",
            Func<string, CadLoadAnswer> ask = null
        ) =>
            new CadLoadSecurity
            {
                SecureLoad = secureLoad,
                TrustedPaths = trustedPaths,
                Ask = ask,
            };

        [Fact]
        public void SecureLoad0LoadsAPluginFromAnywhereAndAsksNothing()
        {
            string path = _files.Sample();
            CadLoadSecurity security = Gate(0, ask: p => throw new InvalidOperationException("Not to be asked."));

            using (CadPluginManager manager = Secured(security))
            {
                CadPluginResult result = manager.Load(path);

                Assert.True(result.Succeeded, result.ToString());
                Assert.False(result.Plugin.IsTrusted);
            }
        }

        [Fact]
        public void SecureLoad1AsksAboutAPluginOutsideTheTrustedFoldersAndDoNotLoadRefusesIt()
        {
            string path = _files.Sample();
            var asked = new List<string>();
            CadLoadSecurity security = Gate(1, ask: p =>
            {
                asked.Add(p);
                return CadLoadAnswer.DoNotLoad;
            });

            using (CadPluginManager manager = Secured(security))
            {
                CadPluginResult refused = manager.Load(path);

                Assert.False(refused.Succeeded);
                Assert.Equal(
                    path + " is outside the trusted folders, and loading it was not confirmed.",
                    refused.Message
                );
                Assert.Equal(new[] { path }, asked);
                Assert.Null(manager.Find(PluginFiles.SampleName)?.Plugin);
            }
        }

        [Fact]
        public void SecureLoad1WithNothingToAskRefusesAPluginOutsideTheTrustedFolders()
        {
            string path = _files.Sample();

            using (CadPluginManager manager = Secured(Gate(1)))
            {
                CadPluginResult refused = manager.Load(path);

                Assert.False(refused.Succeeded);
                Assert.Equal(
                    path + " is outside the trusted folders, and loading it was not confirmed.",
                    refused.Message
                );
            }
        }

        [Fact]
        public void LoadOnceLoadsThePluginAndItsReloadAsksNothingMoreInThatRun()
        {
            string path = _files.Sample();
            var asked = new List<string>();
            CadLoadSecurity security = Gate(1, ask: p =>
            {
                asked.Add(p);
                return CadLoadAnswer.LoadOnce;
            });

            using (CadPluginManager manager = Secured(security))
            {
                Assert.True(manager.Load(path).Succeeded);
                Assert.True(manager.Reload(PluginFiles.SampleName).Succeeded);
                Assert.True(manager.Unload(PluginFiles.SampleName).Succeeded);
                Assert.True(manager.Load(path).Succeeded);
            }

            Assert.Equal(new[] { path }, asked);
        }

        [Fact]
        public void AlwaysLoadIsKeptForTheFileSoALaterLoadAsksNothingUntilItsBytesChange()
        {
            string path = _files.Sample();
            string other = _files.Sample("other");
            var asked = new List<string>();
            CadLoadSecurity security = Gate(1, ask: p =>
            {
                asked.Add(p);
                return CadLoadAnswer.AlwaysLoad;
            });

            using (CadPluginManager manager = Secured(security))
            {
                Assert.True(manager.Load(path).Succeeded);
                Assert.Equal(new[] { path }, asked);
                Assert.Single(security.AlwaysLoaded);
            }

            using (CadPluginManager again = Secured(security, Path.Combine(_files.ShadowFolder, "again")))
            {
                Assert.True(again.Load(path).Succeeded);
                Assert.Equal(new[] { path }, asked);

                // Always Load is for the file, not its folder: the sample copy in another folder is asked about.
                Assert.True(again.Unload(PluginFiles.SampleName).Succeeded);
                Assert.True(again.Load(other).Succeeded);
                Assert.Equal(new[] { path, other }, asked);
            }
        }

        [Fact]
        public void ATrustedPathsFolderLoadsItsPluginsWithoutAskingAndTheLogSaysTrusted()
        {
            string path = _files.Sample();
            CadLoadSecurity security = Gate(1, Path.GetDirectoryName(path), p =>
                throw new InvalidOperationException("Not to be asked.")
            );

            using (CadPluginManager manager = Secured(security))
            {
                CadPluginResult result = manager.Load(path);

                Assert.True(result.Succeeded, result.ToString());
                Assert.True(result.Plugin.IsTrusted);
                Assert.All(manager.Log, l => Assert.True(l.Trusted));
            }
        }

        [Fact]
        public void SecureLoad2LoadsFromATrustedFolderOnlyAndNeverAsks()
        {
            string path = _files.Sample();
            string trusted = _files.Sample("trusted");

            CadLoadSecurity security = Gate(2, Path.GetDirectoryName(trusted), p =>
                throw new InvalidOperationException("Not to be asked.")
            );

            using (CadPluginManager manager = Secured(security))
            {
                CadPluginResult refused = manager.Load(path);
                CadPluginResult loaded = manager.Load(trusted);

                Assert.False(refused.Succeeded);
                Assert.Equal(
                    path
                        + " is outside the trusted folders, and SECURELOAD 2 loads from them only. Add its folder to TRUSTEDPATHS.",
                    refused.Message
                );
                Assert.True(loaded.Succeeded, loaded.ToString());
            }
        }

        [Fact]
        public void SecureLoad2RefusesAnAlwaysLoadAnsweredPluginOutsideTheTrustedFolders()
        {
            string path = _files.Sample();
            CadLoadSecurity security = Gate(1, ask: p => CadLoadAnswer.AlwaysLoad);

            using (CadPluginManager manager = Secured(security))
            {
                Assert.True(manager.Load(path).Succeeded);
                Assert.True(manager.Unload(PluginFiles.SampleName).Succeeded);
                security.SecureLoad = 2;

                Assert.False(manager.Load(path).Succeeded);
            }
        }

        [Fact]
        public void ATrustedPathsEntryTrustsItsFolderAloneAndOneEndingInThreeDotsTheFoldersBelowToo()
        {
            string below = _files.Sample(Path.Combine("tools", "labels"));
            string tools = Path.Combine(_files.Root, "tools");

            using (CadPluginManager manager = Secured(Gate(2, tools)))
            {
                Assert.False(manager.Load(below).Succeeded);
            }

            using (CadPluginManager manager = Secured(Gate(2, tools + @"\..."), Path.Combine(_files.ShadowFolder, "b")))
            {
                Assert.True(manager.Load(below).Succeeded);
            }
        }

        [Fact]
        public void APluginOfThePluginFolderLoadsAtSecureLoad2WithNoTrustedPaths()
        {
            string source = _files.Sample();
            Directory.CreateDirectory(_files.PluginFolder);
            string installed = Path.Combine(_files.PluginFolder, Path.GetFileName(source));
            File.Copy(source, installed);

            using (CadPluginManager manager = Secured(Gate(2)))
            {
                IReadOnlyList<CadPluginResult> results = manager.LoadAtStart();

                Assert.True(results.Single().Succeeded, results.Single().ToString());
                Assert.True(manager.Find(PluginFiles.SampleName).IsInstalled);
            }
        }

        [Fact]
        public void ATrustedFolderOfTheManagersOwnListStillLoadsItsPluginsUnderSecureLoad2()
        {
            string path = _files.Sample();

            using (CadPluginManager manager = Secured(Gate(2)))
            {
                Assert.False(manager.Load(path).Succeeded);
                Assert.True(manager.AddTrustedFolder(Path.GetDirectoryName(path)));
                Assert.True(manager.Load(path).Succeeded);
            }
        }

        [Fact]
        public void AFolderPluginIsAskedAboutByItsDllAndLoadsFromAFolderTrustedByItsOwnPath()
        {
            string folder = _files.SampleFolder(PluginFiles.Manifest());
            string dll = Path.Combine(folder, PluginFiles.SampleName + ".dll");
            var asked = new List<string>();
            CadLoadSecurity security = Gate(1, ask: p =>
            {
                asked.Add(p);
                return CadLoadAnswer.DoNotLoad;
            });

            using (CadPluginManager manager = Secured(security))
            {
                Assert.False(manager.Load(folder).Succeeded);
                Assert.Equal(new[] { dll }, asked);

                security.TrustedPaths = folder;

                Assert.True(manager.Load(folder).Succeeded);
                Assert.Equal(new[] { dll }, asked);
            }
        }

        [Fact]
        public void AManagerWithNoGateKeepsAskingTheOldQuestionOfItsTrustedFolders()
        {
            string path = _files.Sample();
            var asked = new List<string>();

            using (CadPluginManager manager = _files.Manager())
            {
                manager.ConfirmUntrusted = p =>
                {
                    asked.Add(p);
                    return true;
                };

                Assert.True(manager.Load(path).Succeeded);
                Assert.Equal(new[] { path }, asked);
            }
        }
    }
}
