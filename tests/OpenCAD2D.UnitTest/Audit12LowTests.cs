using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Plugins;
using OpenCAD2D.Remote;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Red-first verification tests for audit12 Row 84 (LOW items in Plugins, Spatial, Standards, ToolPalettes).
    /// </summary>
    public sealed class Audit12LowTests
    {
        private static readonly Tolerance Tol = new Tolerance(0.001, 1E-5);

        [Fact]
        public void Row84_PluginIconFromFile_RefusesDriveRelativeAndRootRelativePaths()
        {
            Assert.Throws<ArgumentException>(() => CadPluginIcon.FromFile("C:icon.png"));
            Assert.Throws<ArgumentException>(() => CadPluginIcon.FromFile(@"\icon.png"));
        }

        [Fact]
        public void Row84_PluginCommandAndAlias_RejectTabsAndNewlines()
        {
            string asmName = "GhRow84Cmd_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            AssemblyBuilder ab = AppDomain.CurrentDomain.DefineDynamicAssembly(
                new AssemblyName(asmName),
                AssemblyBuilderAccess.Run
            );
            ModuleBuilder mb = ab.DefineDynamicModule(asmName);
            TypeBuilder tb = mb.DefineType("Cmds", TypeAttributes.Public | TypeAttributes.Class);

            MethodBuilder badName = tb.DefineMethod(
                "BadName",
                MethodAttributes.Public | MethodAttributes.Static,
                typeof(IEnumerable<CadPrompt>),
                new[] { typeof(CadCommandContext) }
            );
            badName.SetCustomAttribute(
                new CustomAttributeBuilder(
                    typeof(CadCommandAttribute).GetConstructor(new[] { typeof(string) }),
                    new object[] { "BAD\tCMD" }
                )
            );
            ILGenerator il1 = badName.GetILGenerator();
            il1.Emit(OpCodes.Call, typeof(Array).GetMethod(nameof(Array.Empty)).MakeGenericMethod(typeof(CadPrompt)));
            il1.Emit(OpCodes.Ret);

            MethodBuilder badAlias = tb.DefineMethod(
                "BadAlias",
                MethodAttributes.Public | MethodAttributes.Static,
                typeof(IEnumerable<CadPrompt>),
                new[] { typeof(CadCommandContext) }
            );
            badAlias.SetCustomAttribute(
                new CustomAttributeBuilder(
                    typeof(CadCommandAttribute).GetConstructor(new[] { typeof(string) }),
                    new object[] { "GOODCMD" },
                    new[] { typeof(CadCommandAttribute).GetProperty(nameof(CadCommandAttribute.Alias)) },
                    new object[] { "A\nB" }
                )
            );
            ILGenerator il2 = badAlias.GetILGenerator();
            il2.Emit(OpCodes.Call, typeof(Array).GetMethod(nameof(Array.Empty)).MakeGenericMethod(typeof(CadPrompt)));
            il2.Emit(OpCodes.Ret);

            tb.CreateType();

            CadPlugin plugin = CadPlugin.FromAssemblies("Row84Cmd", new[] { ab });

            CadPluginCommand cmd = Assert.Single(plugin.Commands);
            Assert.Equal("GOODCMD", cmd.Name);
            Assert.Null(cmd.Alias);
            Assert.Contains(plugin.Problems, p => p.Contains("BAD\tCMD"));
            Assert.Contains(plugin.Problems, p => p.Contains("A\nB"));
        }

        [Fact]
        public void Row84_EntityQuery_IgnoresNullFilterElementsAndSkipsPaperViewportWithNumberZero()
        {
            CadDocument document = Blank();
            document.Database.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0)));

            CadRemoteFindResult found = CadEntityQuery.Find(
                document,
                new CadRemoteFindRequest
                {
                    Kinds = new[] { "LINE", null },
                    Layers = new[] { "0", null },
                    Linetypes = new[] { "ByLayer", null },
                }
            );
            Assert.Equal(1, found.Total);

            CadRemoteFindResult dims = CadEntityQuery.Find(
                document,
                new CadRemoteFindRequest { Rows = "dimensions", Types = new[] { "Rotated", null } }
            );
            Assert.Equal(0, dims.Total);
        }

        [Fact]
        public void Row84_CadMeasure_RespectsOffOrFrozenStateOfLayerZero()
        {
            CadDocument document = Blank();
            document.Database.LayerTable["0"].IsOff = true;
            var dim = new DxfAlignedDimension(
                GeoPoint3.Origin,
                new GeoPoint3(100, 0, 0),
                new GeoPoint3(50, 20, 0),
                null,
                null
            )
            {
                Layer = "0",
            };

            CadMeasurement measured = CadMeasure.Of(document, dim);

            Assert.True(measured.Box.IsEmpty);
        }

        [Fact]
        public void Row84_StandardTextStyle_ChecksMLeaderWithMTextContent()
        {
            CadDocument document = BlankWithMLeaderStyle();
            document.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "NOTE" });
            document.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "BADSTYLE" });
            CadMLeaderStyleEditor.Find(document.Database, "Standard").TextStyle = document.Database.TextStyleTable[
                "BADSTYLE"
            ];
            Run(Session(document), "MLD", P(0, 0), P(30, 20), "B-12");

            CadStandard standard = CadStandard.Parse(
                "{\"schema\":\"opencad2d.standard\",\"version\":1,\"textStyles\":[{\"name\":\"NOTE\"}]}"
            );
            CadStandardResult result = CadStandards.Check(document, standard, 1.0, Tol);

            CadViolation found = Assert.Single(result.Violations, v => v.Rule == "text-style");
            Assert.Equal("BADSTYLE", found.Measured);
        }

        [Fact]
        public void Row84_ToolPalettes_CutEmptyCopySelfAddBlocksAtomicityAndExportNull()
        {
            var set = new CadToolPalettes();
            CadToolPalette p = set.Add("P");
            CadTool t1 = CadTool.ForCommand("T1", "LINE");
            p.Add(t1);
            set.Copy(new[] { t1 });

            // Copy(Clipboard) must not clear itself.
            set.Copy(set.Clipboard);
            Assert.Single(set.Clipboard);
            Assert.Equal("T1", set.Clipboard[0].Name);

            // Cut with no matching tools must not clear Clipboard or mark IsModified.
            string tempFile = Path.Combine(
                Path.GetTempPath(),
                "gk",
                "row84-tp-" + Guid.NewGuid().ToString("N") + ".json"
            );
            try
            {
                set.Save(tempFile);
                Assert.False(set.IsModified);
                set.Cut(p, new[] { CadTool.ForSeparator() });
                Assert.False(set.IsModified);
                Assert.Single(set.Clipboard);

                // Export with null palette must throw ArgumentException, not NullReferenceException.
                Assert.Throws<ArgumentException>(() => CadToolPalettes.Export(tempFile, new CadToolPalette[] { null }));
            }
            finally
            {
                if (File.Exists(tempFile))
                {
                    File.Delete(tempFile);
                }
            }

            // AddBlocks failing on null block name must not add an empty palette.
            int countBefore = set.Palettes.Count;
            Assert.Throws<ArgumentNullException>(() => set.AddBlocks("Bad", "a.dxf", new[] { "B1", null }));
            Assert.Equal(countBefore, set.Palettes.Count);
        }

        [Fact]
        public void Row84_ToolRunWords_SplitsCarriageReturnsAndLineFeeds()
        {
            IReadOnlyList<string> words = CadToolRun.Words("LINE\r\n0,0\n10,0");
            Assert.Equal(new[] { "LINE", "0,0", "10,0" }, words);
        }

        [Fact]
        public void Row84_HatchToolDroppedWhenHpdlgmodeIsOne_HatchesImmediatelyWithoutDialog()
        {
            var database = new DxfDatabase("AC1027");
            GeoPoint3[] corners =
            {
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                new GeoPoint3(100, 100, 0),
                new GeoPoint3(0, 100, 0),
            };
            for (int i = 0; i < 4; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
            }

            CadDocument document = CadDocument.From(database, "square-hpdlg.dxf");
            CadCommandSession session = Session(document);
            Run(session, "HPDLGMODE", "1");

            bool dialogAsked = false;
            session.UiRequested += (_, e) =>
            {
                if (e.Name == "HATCHSETTINGS")
                {
                    dialogAsked = true;
                    e.Handled = true;
                }
            };

            Assert.True(session.StartTool(CadTool.ForHatch("Solid", "SOLID"), P(40, 40)));
            Assert.False(dialogAsked);
            Assert.Single(document.Database.ModelSpace.OfType<DxfHatch>());
        }
    }
}
