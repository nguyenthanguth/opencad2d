using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using OpenCAD2D.Plugins;
using OpenCAD2D.Wpf.Plugins;
using Xunit;

namespace OpenCAD2D.Plugins.UnitTest
{
    /// <summary>
    /// Red-first verification tests for audit26 findings in CadPluginManager (rows 25, 26, 57, 58, 59).
    /// </summary>
    public sealed class Audit26PluginManagerTests
    {
        private sealed class FixedAssemblyLoader : CadPluginLoader
        {
            private readonly bool _canUnload;
            private readonly Func<IReadOnlyList<Assembly>> _factory;

            public FixedAssemblyLoader(bool canUnload, Func<IReadOnlyList<Assembly>> factory)
            {
                _canUnload = canUnload;
                _factory = factory;
            }

            public override bool CanUnload => _canUnload;

            public override IReadOnlyList<Assembly> Load(
                string name,
                IReadOnlyList<string> files,
                string probeFolder
            ) => _factory();

            public override void Unload(IReadOnlyList<Assembly> assemblies) { }
        }

        [Fact]
        public void Row25_PluginWithEmptyFileNameStem_UsesResolvedPluginNameForFindUnloadAndRemove()
        {
            using (var files = new PluginFiles())
            {
                string folder = Path.Combine(files.Root, "stemless");
                string asmName = EmittedPlugin.UniqueName("RootTool");
                string emitted = EmittedPlugin.ToFile(
                    folder,
                    asmName,
                    null,
                    null,
                    new EmittedClass("Tools") { Command = "ROOTTOOLCMD" }
                );
                string dotDll = Path.Combine(folder, ".dll");
                File.Move(emitted, dotDll);

                using (CadPluginManager manager = files.Manager(confirm: true))
                {
                    CadPluginResult loaded = manager.Load(dotDll);
                    Assert.True(loaded.Succeeded, loaded.ToString());
                    Assert.Equal(asmName, loaded.Plugin.Name);
                    Assert.NotNull(manager.Find(asmName));

                    CadPluginResult unloaded = manager.Unload(asmName);
                    Assert.True(unloaded.Succeeded, unloaded.ToString());
                    Assert.True(manager.Remove(asmName));
                }
            }
        }

        [Fact]
        public void Row26_ShadowFolderNestedInsidePluginFolder_DoesNotRecurseInfinitely()
        {
            using (var files = new PluginFiles())
            {
                string pluginDir = Path.Combine(files.Root, "self-shadow-plugin");
                EmittedPlugin.ToFile(
                    pluginDir,
                    EmittedPlugin.UniqueName("SelfShadow"),
                    null,
                    null,
                    new EmittedClass("Tools") { Command = "SELFSHADOWCMD" }
                );
                File.WriteAllText(Path.Combine(pluginDir, "note.txt"), "hello");
                string nestedShadow = Path.Combine(pluginDir, "shadow");

                using (
                    var manager = new CadPluginManager(
                        new CadPluginAssemblyLoader(files.CacheFolder),
                        files.PluginFolder,
                        files.SettingsPath,
                        nestedShadow
                    )
                )
                {
                    manager.ConfirmUntrusted = _ => true;
                    CadPluginResult loaded = manager.Load(pluginDir);

                    Assert.True(loaded.Succeeded, loaded.ToString());
                    string copyDir = Assert.Single(Directory.GetDirectories(nestedShadow));
                    Assert.True(File.Exists(Path.Combine(copyDir, "note.txt")));
                    Assert.False(Directory.Exists(Path.Combine(copyDir, "shadow")));
                }
            }
        }

        [Fact]
        public void Row57_SettingsPathAtDriveRoot_DoesNotThrowArgumentNullExceptionOnWrite()
        {
            using (var files = new PluginFiles())
            {
                string driveRoot = Path.GetPathRoot(files.Root);

                using (
                    var manager = new CadPluginManager(
                        new CadPluginAssemblyLoader(files.CacheFolder),
                        files.PluginFolder,
                        driveRoot,
                        files.ShadowFolder
                    )
                )
                {
                    string extra = Path.Combine(files.Root, "trusted-extra");
                    Directory.CreateDirectory(extra);

                    bool added = manager.AddTrustedFolder(extra);
                    Assert.True(added);
                }
            }
        }

        [Fact]
        public void Row58_Detach_PreservesHostRegisteredNetloadAlias()
        {
            using (var files = new PluginFiles())
            using (CadPluginManager manager = files.Manager())
            {
                var registry = new CadCommandRegistry();
                registry.Add(new CadCommand(CadPluginManager.LoadCommand, c => Array.Empty<CadPrompt>()));
                registry.Shortcuts = new CadShortcuts(
                    new[] { new KeyValuePair<string, string>("NETLOAD", CadPluginManager.LoadCommand) },
                    registry.Shortcuts.Keys
                );

                manager.Attach(registry);
                Assert.True(manager.Detach(registry));
                Assert.True(registry.Shortcuts.Aliases.ContainsKey("NETLOAD"));
            }
        }

        [Fact]
        public void Row59_FirstBuildKept_HandlesByteLoadedAndDynamicAssembliesWithoutFalseWarningOrCrash()
        {
            using (var files = new PluginFiles())
            {
                // Case 1: Assembly.Load(byte[]) has Location == "" — must not emit a false "loaded first" warning.
                string emittedDir = Path.Combine(files.Root, "mem");
                string dllPath = EmittedPlugin.ToFile(
                    emittedDir,
                    EmittedPlugin.UniqueName("MemPlug"),
                    null,
                    null,
                    new EmittedClass("Tools") { Command = "MEMPLUGCMD" }
                );
                byte[] bytes = File.ReadAllBytes(dllPath);
                Assembly memAssembly = Assembly.Load(bytes);
                Assert.Equal(string.Empty, memAssembly.Location);

                var memLoader = new FixedAssemblyLoader(canUnload: false, () => new[] { memAssembly });

                using (
                    var manager = new CadPluginManager(
                        memLoader,
                        files.PluginFolder,
                        files.SettingsPath,
                        Path.Combine(files.Root, "sh-mem")
                    )
                )
                {
                    manager.ConfirmUntrusted = _ => true;
                    CadPluginResult res = manager.Load(dllPath);
                    Assert.True(res.Succeeded, res.ToString());
                    Assert.Empty(res.Warnings);
                }

                // Case 2: Dynamic AssemblyBuilder — reading Location throws NotSupportedException on net48.
                string dynName = "GhRow59Dyn_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                AssemblyBuilder dynAsm = AppDomain.CurrentDomain.DefineDynamicAssembly(
                    new AssemblyName(dynName),
                    AssemblyBuilderAccess.Run
                );
                ModuleBuilder mb = dynAsm.DefineDynamicModule(dynName);
                TypeBuilder tb = mb.DefineType("DynCmds", TypeAttributes.Public | TypeAttributes.Class);
                MethodBuilder m = tb.DefineMethod(
                    "Run",
                    MethodAttributes.Public | MethodAttributes.Static,
                    typeof(IEnumerable<CadPrompt>),
                    new[] { typeof(CadCommandContext) }
                );
                m.SetCustomAttribute(
                    new CustomAttributeBuilder(
                        typeof(CadCommandAttribute).GetConstructor(new[] { typeof(string) }),
                        new object[] { "DYNROW59CMD" }
                    )
                );
                ILGenerator il = m.GetILGenerator();
                il.Emit(
                    OpCodes.Call,
                    typeof(Array).GetMethod(nameof(Array.Empty)).MakeGenericMethod(typeof(CadPrompt))
                );
                il.Emit(OpCodes.Ret);
                tb.CreateType();

                var dynLoader = new FixedAssemblyLoader(canUnload: false, () => new[] { dynAsm });

                using (
                    var manager = new CadPluginManager(
                        dynLoader,
                        files.PluginFolder,
                        files.SettingsPath,
                        Path.Combine(files.Root, "sh-dyn")
                    )
                )
                {
                    manager.ConfirmUntrusted = _ => true;
                    CadPluginResult res = manager.Load(dllPath);
                    Assert.True(res.Succeeded, res.ToString());
                    Assert.Empty(res.Warnings);
                }
            }
        }
    }
}
