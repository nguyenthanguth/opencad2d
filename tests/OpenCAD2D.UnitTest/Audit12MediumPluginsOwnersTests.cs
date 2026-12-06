using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Plugins;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Red-first verification tests for audit12 MEDIUM findings in Owners and Plugin Settings (rows 54, 56, 58).
    /// </summary>
    public sealed class Audit12MediumPluginsOwnersTests
    {
        private sealed class SelfUnregisteringOwner : ICadEntityOwner
        {
            private readonly CadOwnerRegistry _registry;

            public SelfUnregisteringOwner(CadOwnerRegistry registry)
            {
                _registry = registry;
            }

            public string Name => "SelfDrop";

            public CadEditRule GetEditRule(DxfEntity entity)
            {
                _registry.Unregister(Name);
                return CadEditRule.Edit;
            }

            public bool TryApply(CadDocument document, CadEdit edit) => true;
        }

        [Fact]
        public void Row54_OwnerRegistryTryApply_ReturnsFalseIfOwnerUnregistersDuringGetEditRule()
        {
            CadDocument document = Blank();
            var line = new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0));
            document.Database.ModelSpace.AppendEntity(line);
            new CadOwnerTag("SelfDrop", "1").WriteTo(line);

            var registry = new CadOwnerRegistry();
            registry.Register(new SelfUnregisteringOwner(registry));

            bool applied = registry.TryApply(document, new CadEdit(line.Handle, CadEditKind.Erase));

            Assert.False(applied);
        }

        [Fact]
        public void Row55_DuplicateSameInstanceRibbonTabAndCustomSnap_AreDetectedAndRemoved()
        {
            string asmName = "GhDupSame_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            AssemblyBuilder ab = AppDomain.CurrentDomain.DefineDynamicAssembly(
                new AssemblyName(asmName),
                AssemblyBuilderAccess.Run
            );
            ModuleBuilder mb = ab.DefineDynamicModule(asmName);
            TypeBuilder tb = mb.DefineType(
                "DupApp",
                TypeAttributes.Public | TypeAttributes.Class,
                typeof(object),
                new[] { typeof(ICadPluginApplication) }
            );
            MethodBuilder init = tb.DefineMethod(
                "Initialize",
                MethodAttributes.Public | MethodAttributes.Virtual,
                typeof(void),
                new[] { typeof(CadPluginHost) }
            );
            ILGenerator il = init.GetILGenerator();
            LocalBuilder tabLocal = il.DeclareLocal(typeof(CadRibbonTab));
            il.Emit(OpCodes.Ldstr, "T1");
            il.Emit(OpCodes.Ldstr, "Tab");
            il.Emit(OpCodes.Newobj, typeof(CadRibbonTab).GetConstructor(new[] { typeof(string), typeof(string) }));
            il.Emit(OpCodes.Stloc, tabLocal);
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Ldloc, tabLocal);
            il.Emit(OpCodes.Callvirt, typeof(CadPluginHost).GetMethod(nameof(CadPluginHost.AddRibbonTab)));
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Ldloc, tabLocal);
            il.Emit(OpCodes.Callvirt, typeof(CadPluginHost).GetMethod(nameof(CadPluginHost.AddRibbonTab)));
            il.Emit(OpCodes.Ret);

            MethodBuilder term = tb.DefineMethod(
                "Terminate",
                MethodAttributes.Public | MethodAttributes.Virtual,
                typeof(void),
                Type.EmptyTypes
            );
            term.GetILGenerator().Emit(OpCodes.Ret);
            tb.CreateType();

            CadPlugin plugin = CadPlugin.FromAssemblies("DupSame", new[] { ab });
            plugin.LeaveOutClashes(Array.Empty<CadPlugin>());

            Assert.Single(plugin.Host.RibbonTabs);
            Assert.Contains(plugin.Problems, p => p.Contains("T1"));
        }

        [Fact]
        public void Row56_ManifestIntegerDefault_AcceptsIntMinValue()
        {
            CadPluginManifest manifest = CadPluginManifest.Parse(
                "{\"name\":\"MinInt\",\"settings\":[{\"name\":\"x\",\"kind\":\"integer\",\"default\":-2147483648}]}"
            );

            CadPluginSettingEntry entry = Assert.Single(manifest.Settings);
            Assert.Equal(int.MinValue, entry.Default);
        }

        private sealed class ValidatingHolder
        {
            private int _count = 1;

            public int Count
            {
                get => _count;
                set
                {
                    if (value % 2 == 0)
                    {
                        throw new ArgumentException("Count must be odd.");
                    }

                    _count = value;
                }
            }
        }

        [Fact]
        public void Row58_SettingStoreApply_CatchesArgumentExceptionFromPropertySetter()
        {
            var settings = new GlobalSettings { PluginSettings = new List<string> { "Odd/Count=4" } };
            var store = new CadPluginSettingStore(() => settings);
            var holder = new ValidatingHolder();
            var prop = new CadPluginSetting(
                typeof(ValidatingHolder).GetProperty(nameof(ValidatingHolder.Count)),
                holder,
                new CadSettingAttribute("Count"),
                CadSettingKind.Integer
            );

            store.Apply("Odd", new[] { prop });

            Assert.Equal(1, holder.Count);
            Assert.Empty(settings.PluginSettings);
        }

        [Fact]
        public void Row58_PluginSettingStore_HandlesPluginNameWithSlashAndEquals()
        {
            var settings = new GlobalSettings();
            var store = new CadPluginSettingStore(() => settings);
            CadPluginManifest manifest = CadPluginManifest.Parse(
                "{\"name\":\"A/B=C\",\"settings\":[{\"name\":\"Size\",\"kind\":\"integer\",\"default\":1}]}"
            );
            IReadOnlyList<CadPluginSetting> declared = store.Declare("A/B=C", manifest.Settings);

            store.Set("A/B=C", declared[0], 10);

            Assert.Equal(new[] { "A%2FB=C/Size=10" }, settings.PluginSettings);
            Assert.Equal(10, declared[0].Value);
        }

        [Fact]
        public void Row58_InvalidSettingRangeAndDuplicateSettingName_AreRejectedWithProblems()
        {
            string asmName = "GhRow58_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            AssemblyBuilder ab = AppDomain.CurrentDomain.DefineDynamicAssembly(
                new AssemblyName(asmName),
                AssemblyBuilderAccess.Run
            );
            ModuleBuilder mb = ab.DefineDynamicModule(asmName);

            // Type 1: command + NaN min + Inverted range + Shared setting
            TypeBuilder t1 = mb.DefineType("ClassA", TypeAttributes.Public | TypeAttributes.Class);
            EmitCommand(t1, "ROW58CMD");
            EmitSetting(t1, "NanMin", typeof(double), "NaN min", double.NaN, double.PositiveInfinity);
            EmitSetting(t1, "Inverted", typeof(double), "Inverted", 10.0, 5.0);
            EmitSetting(t1, "Shared", typeof(int), "Shared one", double.NegativeInfinity, double.PositiveInfinity);
            t1.CreateType();

            // Type 2: duplicate Shared setting
            TypeBuilder t2 = mb.DefineType("ClassB", TypeAttributes.Public | TypeAttributes.Class);
            EmitSetting(t2, "Shared", typeof(int), "Shared two", double.NegativeInfinity, double.PositiveInfinity);
            t2.CreateType();

            CadPlugin plugin = CadPlugin.FromAssemblies("Row58", new[] { ab });

            // Only the first Shared setting should survive; NanMin, Inverted, and the duplicate Shared must be left out with Problems.
            CadPluginSetting surviving = Assert.Single(plugin.Settings);
            Assert.Equal("Shared", surviving.Name);
            Assert.Equal("Shared one", surviving.Label);
            Assert.Contains(plugin.Problems, p => p.Contains("NaN min"));
            Assert.Contains(plugin.Problems, p => p.Contains("Inverted"));
            Assert.Contains(plugin.Problems, p => p.Contains("Shared two"));
        }

        private static void EmitCommand(TypeBuilder tb, string commandName)
        {
            MethodBuilder m = tb.DefineMethod(
                "Run",
                MethodAttributes.Public | MethodAttributes.Static,
                typeof(IEnumerable<CadPrompt>),
                new[] { typeof(CadCommandContext) }
            );
            m.SetCustomAttribute(
                new CustomAttributeBuilder(
                    typeof(CadCommandAttribute).GetConstructor(new[] { typeof(string) }),
                    new object[] { commandName }
                )
            );
            ILGenerator il = m.GetILGenerator();
            il.Emit(OpCodes.Call, typeof(Array).GetMethod(nameof(Array.Empty)).MakeGenericMethod(typeof(CadPrompt)));
            il.Emit(OpCodes.Ret);
        }

        private static void EmitSetting(
            TypeBuilder tb,
            string propName,
            Type propType,
            string label,
            double min,
            double max
        )
        {
            FieldBuilder field = tb.DefineField("_" + propName, propType, FieldAttributes.Private);
            PropertyBuilder prop = tb.DefineProperty(propName, PropertyAttributes.None, propType, null);
            MethodBuilder getter = tb.DefineMethod(
                "get_" + propName,
                MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig,
                propType,
                Type.EmptyTypes
            );
            ILGenerator gil = getter.GetILGenerator();
            gil.Emit(OpCodes.Ldarg_0);
            gil.Emit(OpCodes.Ldfld, field);
            gil.Emit(OpCodes.Ret);

            MethodBuilder setter = tb.DefineMethod(
                "set_" + propName,
                MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig,
                null,
                new[] { propType }
            );
            ILGenerator sil = setter.GetILGenerator();
            sil.Emit(OpCodes.Ldarg_0);
            sil.Emit(OpCodes.Ldarg_1);
            sil.Emit(OpCodes.Stfld, field);
            sil.Emit(OpCodes.Ret);

            prop.SetGetMethod(getter);
            prop.SetSetMethod(setter);
            prop.SetCustomAttribute(
                new CustomAttributeBuilder(
                    typeof(CadSettingAttribute).GetConstructor(new[] { typeof(string) }),
                    new object[] { label },
                    new[]
                    {
                        typeof(CadSettingAttribute).GetProperty(nameof(CadSettingAttribute.Minimum)),
                        typeof(CadSettingAttribute).GetProperty(nameof(CadSettingAttribute.Maximum)),
                    },
                    new object[] { min, max }
                )
            );
        }
    }
}
