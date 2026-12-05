using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using GeometryHelper.Dxf;
using OpenCAD2D.Plugins;
using Xunit;

namespace OpenCAD2D.Plugins.UnitTest
{
    /// <summary>
    /// Verification tests for audit2 findings in CadPlugin and CadPluginManifest (rows 25, 65, 66, 99, 100).
    /// </summary>
    public sealed class Audit2Misc52PluginTests
    {
        // ---- Row 25: ApiVersion 1.5 vs "1.5.0" / "1.5.0.0" -----------------------------------------------------------

        [Fact]
        public void Row25_ApiVersion15_AcceptsThreeAndFourPartZeroVersionsAndRefusesNewer()
        {
            string v3 = CadPlugin.ApiVersion.Major + "." + CadPlugin.ApiVersion.Minor + ".0";
            string v4 = v3 + ".0";
            string newer = CadPlugin.ApiVersion.Major + "." + CadPlugin.ApiVersion.Minor + ".1";

            Assembly a3 = EmittedPlugin.InMemory(
                EmittedPlugin.UniqueName("Api3"),
                v3,
                null,
                new EmittedClass("C") { Command = "CMD3" }
            );
            Assembly a4 = EmittedPlugin.InMemory(
                EmittedPlugin.UniqueName("Api4"),
                v4,
                null,
                new EmittedClass("C") { Command = "CMD4" }
            );
            Assembly aNewer = EmittedPlugin.InMemory(
                EmittedPlugin.UniqueName("ApiNew"),
                newer,
                null,
                new EmittedClass("C") { Command = "CMDN" }
            );

            CadPlugin p3 = CadPlugin.FromAssemblies("P3", new[] { a3 });
            CadPlugin p4 = CadPlugin.FromAssemblies("P4", new[] { a4 });
            Assert.Single(p3.Commands);
            Assert.Single(p4.Commands);
            Assert.Throws<CadPluginException>(() => CadPlugin.FromAssemblies("PNew", new[] { aNewer }));

            CadPluginManifest m3 = CadPluginManifest.Parse("{\"name\":\"M3\",\"minimumApiVersion\":\"" + v3 + "\"}");
            CadPluginManifest m4 = CadPluginManifest.Parse("{\"name\":\"M4\",\"minimumApiVersion\":\"" + v4 + "\"}");
            CadPluginManifest mNewer = CadPluginManifest.Parse(
                "{\"name\":\"MN\",\"minimumApiVersion\":\"" + newer + "\"}"
            );
            Assert.Null(m3.Refusal());
            Assert.Null(m4.Refusal());
            Assert.NotNull(mNewer.Refusal());
        }

        // ---- Row 65: Run checks IsEnabled before Body, and wraps GetEnumerator/Current/Dispose -----------------------

        [Fact]
        public void Row65_UnloadedPluginCommandReturningNull_DoesNotEditAndThrowsCadPluginException()
        {
            string folder = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "gk",
                "misc52-row65-" + Guid.NewGuid().ToString("N")
            );
            System.IO.Directory.CreateDirectory(folder);
            string dllName = EmittedPlugin.UniqueName("Row65Unloaded");
            string dllPath = System.IO.Path.Combine(folder, dllName + ".dll");

            try
            {
                AssemblyBuilder assembly = AppDomain.CurrentDomain.DefineDynamicAssembly(
                    new AssemblyName(dllName),
                    AssemblyBuilderAccess.RunAndSave,
                    folder
                );
                ModuleBuilder module = assembly.DefineDynamicModule(dllName, dllName + ".dll");
                TypeBuilder type = module.DefineType("UnloadedTools", TypeAttributes.Public | TypeAttributes.Class);
                MethodBuilder method = type.DefineMethod(
                    "EditAndReturnNull",
                    MethodAttributes.Public | MethodAttributes.Static,
                    typeof(IEnumerable<CadPrompt>),
                    new[] { typeof(CadCommandContext) }
                );
                method.SetCustomAttribute(
                    new CustomAttributeBuilder(
                        typeof(CadCommandAttribute).GetConstructor(new[] { typeof(string) }),
                        new object[] { "UNLOADEDIT" }
                    )
                );
                ILGenerator il = method.GetILGenerator();
                // CadLayerEditor.Add(context.Document, "ShouldNotExist"); return null;
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(
                    OpCodes.Callvirt,
                    typeof(CadCommandContext).GetProperty(nameof(CadCommandContext.Document)).GetGetMethod()
                );
                il.Emit(OpCodes.Ldstr, "ShouldNotExist");
                il.Emit(OpCodes.Call, typeof(CadLayerEditor).GetMethod(nameof(CadLayerEditor.Add)));
                il.Emit(OpCodes.Pop);
                il.Emit(OpCodes.Ldnull);
                il.Emit(OpCodes.Ret);
                type.CreateType();
                assembly.Save(dllName + ".dll");

                using (var files = new PluginFiles())
                using (CadPluginManager manager = files.Manager())
                {
                    manager.ConfirmUntrusted = _ => true;
                    CadPluginResult loaded = manager.Load(dllPath);
                    Assert.True(loaded.Succeeded, loaded.ToString());
                    CadPlugin plugin = loaded.Plugin.Plugin;
                    CadPluginCommand cmd = Assert.Single(plugin.Commands);
                    Assert.True(manager.Unload(loaded.Plugin.Name).Succeeded);
                    Assert.False(plugin.IsEnabled);

                    CadDocument document = PluginFiles.Circles();
                    CadCommandRegistry registry = CadCommandRegistry.CreateDefault();
                    registry.Add(cmd.Command);
                    CadCommandSession session = PluginFiles.Session(document, registry);

                    session.Feed("UNLOADEDIT");

                    Assert.Equal(CadCommandOutcome.Failed, session.LastOutcome);
                    Assert.False(document.Database.LayerTable.Has("ShouldNotExist"));
                }
            }
            finally
            {
                try
                {
                    System.IO.Directory.Delete(folder, true);
                }
                catch (System.IO.IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        [Fact]
        public void Row65_ExceptionsInGetEnumeratorCurrentAndDispose_AreWrappedAsCadPluginException()
        {
            Assembly assembly = EmitDynamicAssembly("Row65Wrap", module =>
            {
                TypeBuilder type = module.DefineType("WrapTools", TypeAttributes.Public | TypeAttributes.Class);
                EmitStaticDelegateCommand(type, "THROWENUM", nameof(Row65Helpers.ThrowInGetEnumerator));
                EmitStaticDelegateCommand(type, "THROWCURR", nameof(Row65Helpers.ThrowInCurrent));
                EmitStaticDelegateCommand(type, "THROWDISP", nameof(Row65Helpers.ThrowInDispose));
                type.CreateType();
            });

            CadPlugin plugin = CadPlugin.FromAssemblies("WrapTest", new[] { assembly });
            CadCommandRegistry registry = CadCommandRegistry.CreateDefault();
            plugin.AddTo(registry);

            foreach (string name in new[] { "THROWENUM", "THROWCURR", "THROWDISP" })
            {
                CadCommandSession session = PluginFiles.Session(PluginFiles.Circles(), registry);
                session.Feed(name);
                Assert.Equal(CadCommandOutcome.Failed, session.LastOutcome);
                Assert.Contains(session.History, line => line.Contains(name + " of the plugin WrapTest failed:"));
            }
        }

        // ---- Row 66: Command vs Alias collision independent of declaration order -------------------------------------

        [Fact]
        public void Row66_AliasDeclaredBeforeCommandOfSameName_DoesNotLeaveConflictingAlias()
        {
            Assembly assembly = EmitDynamicAssembly("Row66Order", module =>
            {
                TypeBuilder type = module.DefineType("ClashTools", TypeAttributes.Public | TypeAttributes.Class);
                MethodBuilder alpha = EmitStaticDelegateCommand(
                    type,
                    "ALPHA",
                    nameof(Row65Helpers.Empty),
                    alias: "BETA"
                );
                EmitStaticDelegateCommand(type, "BETA", nameof(Row65Helpers.Empty));
                type.CreateType();
            });

            CadPlugin plugin = CadPlugin.FromAssemblies("ClashTest", new[] { assembly });
            CadCommandRegistry registry = CadCommandRegistry.CreateDefault();
            IReadOnlyList<string> refused = plugin.AddTo(registry);

            Assert.Equal(new[] { "ALPHA", "BETA" }, plugin.Commands.Select(c => c.Name));
            Assert.Null(plugin.Commands.Single(c => c.Name == "ALPHA").Alias);
            Assert.Contains(plugin.Problems, p => p.Contains("BETA") && p.Contains("ALPHA"));
            Assert.False(registry.Shortcuts.Aliases.ContainsKey("BETA"));
            Assert.Empty(refused);
        }

        // ---- Row 99: Abstract class with public static command and private instance command --------------------------

        [Fact]
        public void Row99_AbstractClassWithStaticCommandAndPrivateInstanceCommand_StillLoadsStaticCommand()
        {
            Assembly assembly = EmitDynamicAssembly("Row99Abstract", module =>
            {
                TypeBuilder type = module.DefineType(
                    "AbstractTools",
                    TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Class
                );
                EmitStaticDelegateCommand(type, "GOODSTATIC", nameof(Row65Helpers.Empty));

                // Unusable private instance method marked [CadCommand]
                MethodBuilder bad = type.DefineMethod(
                    "BadPrivateInstance",
                    MethodAttributes.Private,
                    typeof(IEnumerable<CadPrompt>),
                    new[] { typeof(CadCommandContext) }
                );
                bad.SetCustomAttribute(
                    new CustomAttributeBuilder(
                        typeof(CadCommandAttribute).GetConstructor(new[] { typeof(string) }),
                        new object[] { "BADPRIV" }
                    )
                );
                ILGenerator il = bad.GetILGenerator();
                il.Emit(OpCodes.Ldnull);
                il.Emit(OpCodes.Ret);
                type.CreateType();
            });

            CadPlugin plugin = CadPlugin.FromAssemblies("AbstractTest", new[] { assembly });

            CadPluginCommand only = Assert.Single(plugin.Commands);
            Assert.Equal("GOODSTATIC", only.Name);
            Assert.Contains(plugin.Problems, p => p.Contains("BADPRIV") && p.Contains("not public"));
        }

        // ---- Row 100: RemoveFrom keeps alias reassigned by user to another command -----------------------------------

        [Fact]
        public void Row100_RemoveFrom_LeavesUserReassignedShortcutIntact()
        {
            Assembly assembly = EmitDynamicAssembly("Row100Alias", module =>
            {
                TypeBuilder type = module.DefineType("AliasTools", TypeAttributes.Public | TypeAttributes.Class);
                EmitStaticDelegateCommand(type, "NUMCIRCLES", nameof(Row65Helpers.Empty), alias: "NC");
                type.CreateType();
            });

            CadPlugin plugin = CadPlugin.FromAssemblies("AliasTest", new[] { assembly });
            CadCommandRegistry registry = CadCommandRegistry.CreateDefault();
            plugin.AddTo(registry);
            Assert.Equal("NUMCIRCLES", registry.Shortcuts.Aliases["NC"]);

            // User reassigns NC -> CIRCLE.
            var reassigned = registry
                .Shortcuts.Aliases.Where(kv => !string.Equals(kv.Key, "NC", StringComparison.OrdinalIgnoreCase))
                .Concat(new[] { new KeyValuePair<string, string>("NC", "CIRCLE") })
                .ToList();
            registry.Shortcuts = new CadShortcuts(reassigned, registry.Shortcuts.Keys);

            Assert.True(plugin.RemoveFrom(registry));
            Assert.True(registry.Shortcuts.Aliases.TryGetValue("NC", out string target));
            Assert.Equal("CIRCLE", target);
        }

        // ---- Helpers -------------------------------------------------------------------------------------------------

        private static Assembly EmitDynamicAssembly(string stem, Action<ModuleBuilder> build)
        {
            string name = EmittedPlugin.UniqueName(stem);
            AssemblyBuilder assembly = AppDomain.CurrentDomain.DefineDynamicAssembly(
                new AssemblyName(name),
                AssemblyBuilderAccess.Run
            );
            ModuleBuilder module = assembly.DefineDynamicModule(name);
            build(module);
            return assembly;
        }

        private static MethodBuilder EmitStaticDelegateCommand(
            TypeBuilder type,
            string commandName,
            string helperMethod,
            string alias = null
        )
        {
            MethodBuilder method = type.DefineMethod(
                "Cmd_" + commandName,
                MethodAttributes.Public | MethodAttributes.Static,
                typeof(IEnumerable<CadPrompt>),
                new[] { typeof(CadCommandContext) }
            );
            ConstructorInfo ctor = typeof(CadCommandAttribute).GetConstructor(new[] { typeof(string) });
            PropertyInfo aliasProp = typeof(CadCommandAttribute).GetProperty(nameof(CadCommandAttribute.Alias));
            CustomAttributeBuilder attr =
                alias == null
                    ? new CustomAttributeBuilder(ctor, new object[] { commandName })
                    : new CustomAttributeBuilder(
                        ctor,
                        new object[] { commandName },
                        new[] { aliasProp },
                        new object[] { alias }
                    );
            method.SetCustomAttribute(attr);
            ILGenerator il = method.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Call, typeof(Row65Helpers).GetMethod(helperMethod));
            il.Emit(OpCodes.Ret);
            return method;
        }
    }

    public static class Row65Helpers
    {
        public static IEnumerable<CadPrompt> Empty(CadCommandContext context)
        {
            yield break;
        }

        public static IEnumerable<CadPrompt> EditAndReturnNull(CadCommandContext context)
        {
            CadLayerEditor.Add(context.Document, "ShouldNotExist");
            return null;
        }

        public static IEnumerable<CadPrompt> ThrowInGetEnumerator(CadCommandContext context) =>
            new FaultyEnumerable(throwInGetEnumerator: true, throwInCurrent: false, throwInDispose: false);

        public static IEnumerable<CadPrompt> ThrowInCurrent(CadCommandContext context) =>
            new FaultyEnumerable(throwInGetEnumerator: false, throwInCurrent: true, throwInDispose: false);

        public static IEnumerable<CadPrompt> ThrowInDispose(CadCommandContext context)
        {
            try
            {
                yield break;
            }
            finally
            {
                throw new InvalidOperationException("Boom in finally");
            }
        }

        private sealed class FaultyEnumerable : IEnumerable<CadPrompt>
        {
            private readonly bool _throwEnum;
            private readonly bool _throwCurrent;
            private readonly bool _throwDispose;

            public FaultyEnumerable(bool throwInGetEnumerator, bool throwInCurrent, bool throwInDispose)
            {
                _throwEnum = throwInGetEnumerator;
                _throwCurrent = throwInCurrent;
                _throwDispose = throwInDispose;
            }

            public IEnumerator<CadPrompt> GetEnumerator()
            {
                if (_throwEnum)
                {
                    throw new InvalidOperationException("Boom in GetEnumerator");
                }

                return new FaultyEnumerator(_throwCurrent, _throwDispose);
            }

            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        private sealed class FaultyEnumerator : IEnumerator<CadPrompt>
        {
            private readonly bool _throwCurrent;
            private readonly bool _throwDispose;
            private bool _moved;

            public FaultyEnumerator(bool throwCurrent, bool throwDispose)
            {
                _throwCurrent = throwCurrent;
                _throwDispose = throwDispose;
            }

            public CadPrompt Current => _throwCurrent ? throw new InvalidOperationException("Boom in Current") : null;

            object System.Collections.IEnumerator.Current => Current;

            public bool MoveNext()
            {
                if (_moved)
                {
                    return false;
                }

                _moved = true;
                return _throwCurrent;
            }

            public void Reset() { }

            public void Dispose()
            {
                if (_throwDispose)
                {
                    throw new InvalidOperationException("Boom in Dispose");
                }
            }
        }
    }
}
