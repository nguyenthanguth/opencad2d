using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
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
    /// Red-first verification tests for audit26 findings in ToolPalettes, Spatial, Standards, Plugins and Hatches
    /// (rows 6, 7, 22, 23, 24, 28, 29, 30, 31, 32, 33, 61, 62, 71).
    /// </summary>
    public sealed class Audit26PlugTests
    {
        private static readonly Tolerance Tol = new Tolerance(0.001, 1E-5);

        private sealed class NullableLayerHolder
        {
            public string Layer { get; set; } = "0";
        }

        [Fact]
        public void Row06_FirstToolRunWithExistingLayerOverride_UndoRestoresOriginalClayerAndCecolor()
        {
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "Outline" });
            Assert.Equal("0", document.Database.Clayer);
            Assert.True(document.Database.Cecolor.IsByLayer);

            CadCommandSession session = Session(document);
            CadTool tool = CadTool.ForCommand("Outline Line", "LINE");
            tool.Layer = "Outline";
            tool.Color = "1";

            Assert.True(session.StartTool(tool));
            Run(session, P(0, 0), P(10, 0), Enter);

            Assert.Equal("0", document.Database.Clayer);
            Assert.True(document.Database.Cecolor.IsByLayer);

            Assert.True(document.Undo());
            Assert.Equal("0", document.Database.Clayer);
            Assert.True(document.Database.Cecolor.IsByLayer);
        }

        [Fact]
        public void Row07_NaNItemInDisplayList_DoesNotPoisonRTreeOrHandleBox()
        {
            var list = new DisplayList2();
            var style = new DisplayStyle(0xFFFFFF, 0.25, null);

            for (int i = 0; i < 16; i++)
            {
                list.Add(new DisplayPolyline2(0, i * 20.0, 50, i * 20.0, style, "L" + i, "0"));
            }

            list.Add(new DisplayText2("HIT", 10, -1, 5.0, 0.0, 1.0, 0, 0, style, "T1", "0", null, 0.0));
            list.Add(new DisplayPolyline2(new[] { double.NaN, 0.0, 10.0, 0.0 }, false, style, "NAN1", "0"));

            // Multi-item handle with one valid segment and one NaN segment must keep the valid finite HandleBox.
            list.Add(new DisplayPolyline2(200, 0, 210, 10, style, "MIX1", "0"));
            list.Add(new DisplayPolyline2(new[] { double.NaN, 0.0, 220.0, 0.0 }, false, style, "MIX1", "0"));

            CadSpatialIndex index = CadSpatialIndex.Of(list);
            var hits = new List<int>();
            index.Tree.Search(-1, -5, 60, 350, hits);

            // All 16 valid lines + T1 + the valid segment of MIX1 (if in range) must not be hidden by the NaN leaf.
            Assert.True(hits.Count >= 17, "NaN leaf poisoned R-tree node; hits=" + hits.Count);

            int mixSlot = index.Find("MIX1");
            Assert.True(mixSlot >= 0 && index.HasBox(mixSlot), "NaN item poisoned multi-item HandleBox.");
        }

        [Fact]
        public void Row22_PluginNameWithSlashAndEquals_DoesNotCollideWithShorterPluginPrefix()
        {
            var settings = new GlobalSettings();
            var store = new CadPluginSettingStore(() => settings);

            CadPluginManifest manifestLong = CadPluginManifest.Parse(
                "{\"name\":\"A/B=C\",\"settings\":[{\"name\":\"Size\",\"kind\":\"integer\",\"default\":1}]}"
            );
            CadPluginManifest manifestShortText = CadPluginManifest.Parse(
                "{\"name\":\"A\",\"settings\":[{\"name\":\"B\",\"kind\":\"text\",\"default\":\"def\"}]}"
            );
            CadPluginManifest manifestShortInt = CadPluginManifest.Parse(
                "{\"name\":\"A\",\"settings\":[{\"name\":\"B\",\"kind\":\"integer\",\"default\":2}]}"
            );

            IReadOnlyList<CadPluginSetting> longSettings = store.Declare("A/B=C", manifestLong.Settings);
            IReadOnlyList<CadPluginSetting> shortTextSettings = store.Declare("A", manifestShortText.Settings);
            IReadOnlyList<CadPluginSetting> shortIntSettings = store.Declare("A", manifestShortInt.Settings);

            store.Set("A/B=C", longSettings[0], 10);

            Assert.Equal("def", shortTextSettings[0].Value);

            store.Apply("A", shortIntSettings);
            Assert.Equal(10, longSettings[0].Value);

            store.Set("A", shortTextSettings[0], "other");
            Assert.Equal(10, longSettings[0].Value);
            Assert.Equal("other", shortTextSettings[0].Value);
        }

        [Fact]
        public void Row23_TextSettingSetToNull_RoundTripsAsNullDistinctFromEmptyString()
        {
            var settings = new GlobalSettings();
            var store = new CadPluginSettingStore(() => settings);
            var holder = new NullableLayerHolder();
            var prop = new CadPluginSetting(
                typeof(NullableLayerHolder).GetProperty(nameof(NullableLayerHolder.Layer)),
                holder,
                new CadSettingAttribute("Layer"),
                CadSettingKind.Text
            );

            store.Set("MyPlugin", prop, null);
            Assert.Null(holder.Layer);
            Assert.Null(store.Value("MyPlugin", prop));

            var reloaded = new NullableLayerHolder();
            var reloadedProp = new CadPluginSetting(
                typeof(NullableLayerHolder).GetProperty(nameof(NullableLayerHolder.Layer)),
                reloaded,
                new CadSettingAttribute("Layer"),
                CadSettingKind.Text
            );
            store.Apply("MyPlugin", new[] { reloadedProp });
            Assert.Null(reloaded.Layer);

            store.Set("MyPlugin", prop, string.Empty);
            Assert.Equal(string.Empty, store.Value("MyPlugin", prop));
        }

        [Theory]
        [InlineData("FRO")]
        [InlineData("TK")]
        [InlineData("TRACK")]
        [InlineData("TRACKING")]
        public void Row24_AddObjectSnap_RefusesBuiltInPointModifierKeywords(string keyword)
        {
            var host = new CadPluginHost("Snaps", null);
            var snap = new CadCustomSnap("Custom", keyword, r => Array.Empty<GeoPoint2>());

            Assert.Throws<ArgumentException>(() => host.AddObjectSnap(snap));
        }

        [Fact]
        public void Row28_SpatialIndexKindsOf_AcrossTwoSpacesConcurrentlyWithFindEntity_DoesNotRace()
        {
            for (int run = 0; run < 20; run++)
            {
                CadDocument document = Blank();
                CadSpace layout = document.Spaces.First(s => !s.IsModel);
                var modelHandles = new List<string>();
                var layoutHandles = new List<string>();

                for (int i = 0; i < 80; i++)
                {
                    var ml = new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0));
                    document.Database.ModelSpace.AppendEntity(ml);
                    modelHandles.Add(ml.Handle);

                    var pl = new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0));
                    layout.Block.AppendEntity(pl);
                    layoutHandles.Add(pl.Handle);
                }

                // Fresh document with _byHandle == null.
                DisplayList2 modelList = document.GetDisplay(document.ModelSpace);
                DisplayList2 layoutList = document.GetDisplay(layout);
                CadSpatialIndex modelIndex = CadSpatialIndex.Of(modelList);
                CadSpatialIndex layoutIndex = CadSpatialIndex.Of(layoutList);

                string[] modelKinds = null;
                string[] layoutKinds = null;
                DxfEntity found = null;

                Parallel.Invoke(
                    () => modelKinds = modelIndex.KindsOf(document),
                    () => layoutKinds = layoutIndex.KindsOf(document),
                    () => found = document.FindEntity(modelHandles[40])
                );

                Assert.NotNull(found);
                Assert.Equal(80, modelKinds.Length);
                Assert.All(modelKinds, k => Assert.Equal("LINE", k));
                Assert.Equal(80, layoutKinds.Length);
                Assert.All(layoutKinds, k => Assert.Equal("LINE", k));
            }
        }

        [Fact]
        public void Row29_TextFrameWithOverflowingTransformedCorners_IsNotUsableAndDoesNotCrashCadMeasure()
        {
            var overflowing = new CadTextFrame
            {
                X = -1E308,
                Y = 0.0,
                Cos = 1.0,
                Sin = 0.0,
                X0 = -1.2E308,
                X1 = 0.0,
                Y0 = 0.0,
                Y1 = 1E308,
            };

            Assert.False(overflowing.IsUsable);

            CadDocument document = Blank();
            var text = new DxfDBText
            {
                TextString = "AA",
                Position = new GeoPoint3(-1E308, 0.0, 0.0),
                AlignmentPoint = new GeoPoint3(-1E308, 0.0, 0.0),
                HorizontalMode = DxfTextHorizontalMode.TextRight,
                Height = 1E308,
            };
            CadMeasurement measured = CadMeasure.Of(document, text);
            Assert.NotNull(measured);
        }

        [Fact]
        public void Row30_PartiallyClippedMTextInXClippedBlock_ExcludesClippedOutLinesFromStandardsAndSpatial()
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            var block = new DxfBlockTableRecord { Name = "CLIPBLK", Origin = GeoPoint3.Origin };
            db.BlockTable.Add(block);

            // Two paragraphs: top line at y~50 (height 9.0, outside clip [0,20]x[0,20]),
            // bottom line near y~10 (height 2.5, inside clip [0,20]x[0,20]).
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(5, 55, 0),
                Attachment = DxfAttachmentPoint.TopLeft,
                TextHeight = 2.5,
                Contents = "{\\H9;OUTSIDE}\\P\\P\\P\\P\\P\\P\\P\\P\\P\\P{\\H2.5;INSIDE}",
            };
            block.AppendEntity(mtext);

            var insert = new DxfBlockReference(GeoPoint3.Origin, block);
            db.ModelSpace.AppendEntity(insert);

            // Apply XCLIP [0, 20] x [0, 20] via the real XCLIP command.
            Run(Session(document), "XCLIP", new[] { insert.Handle }, Enter, "N", "R", P(0, 0), P(20, 20));

            // Sanity: ensure the MTEXT really produced two text parts, one inside and one outside the clip.
            DisplayText2 parent = document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().Single();
            Assert.NotNull(parent.Parts);
            Assert.NotNull(parent.BlockClip);
            DisplayText2 outsidePart = parent
                .Parts.OfType<DisplayText2>()
                .Single(p => p.Text.IndexOf("OUTSIDE", StringComparison.Ordinal) >= 0);
            DisplayText2 insidePart = parent
                .Parts.OfType<DisplayText2>()
                .Single(p => p.Text.IndexOf("INSIDE", StringComparison.Ordinal) >= 0);
            Assert.True(outsidePart.Bounds.MinY > 20.0, "Outside line should lie above clip Y=20.");
            Assert.True(
                insidePart.Bounds.MaxY < 20.0 && insidePart.Bounds.MinY > 0.0,
                "Inside line should lie inside clip."
            );

            CadStandard standard = CadStandard.Parse(
                "{\"schema\":\"opencad2d.standard\",\"version\":1,\"textHeights\":{\"paper\":[2.5]}}"
            );
            CadStandardResult checkedResult = CadStandards.Check(document, standard, 1.0, Tol);
            Assert.Empty(checkedResult.Violations);

            // Place a line directly through the clipped-out OUTSIDE text at y=50: Overlaps must not report it.
            var throughOutside = new DxfLine(
                new GeoPoint3(0, (outsidePart.Bounds.MinY + outsidePart.Bounds.MaxY) / 2.0, 0),
                new GeoPoint3(80, (outsidePart.Bounds.MinY + outsidePart.Bounds.MaxY) / 2.0, 0)
            );
            db.ModelSpace.AppendEntity(throughOutside);
            document = CadDocument.From(db, "row30.dxf");

            CadOverlapTable overlaps = CadSpatial.Overlaps(document, document.ModelSpace, null, Tol);
            Assert.Equal(0, overlaps.Count);
        }

        [Fact]
        public void Row31_CadToolFromObject_HandlesOverflowingHatchGradientAngle()
        {
            CadDocument document = Blank();
            var hatch = new DxfHatch();
            hatch.SetGradient(DxfGradientPatternType.PreDefinedGradient, "LINEAR");
            // Finite in radians, but multiplying by 180 / pi in CadHatchSettings.Of overflows to +Infinity.
            hatch.GradientAngle = 1E307;
            document.Database.ModelSpace.AppendEntity(hatch);

            CadTool hatchTool = CadTool.FromObject(document, hatch);

            Assert.Equal(0.0, hatchTool.Angle);
        }

        [Theory]
        [InlineData("   ")]
        [InlineData("C:\\")]
        [InlineData("/")]
        public void Row32_CadStandardParse_RejectsBlankOrDirectoryOnlyFontNames(string font)
        {
            string escaped = font.Replace("\\", "\\\\");
            string json =
                "{\"schema\":\"opencad2d.standard\",\"version\":1,\"textStyles\":[{\"name\":\"*\",\"font\":\""
                + escaped
                + "\"}]}";

            Assert.Throws<ArgumentException>(() => CadStandard.Parse(json));
        }

        [Fact]
        public void Row61_CadStandardParse_RejectsNullLayerColor()
        {
            string json =
                "{\"schema\":\"opencad2d.standard\",\"version\":1,\"layers\":{\"allowed\":[{\"name\":\"WALL\",\"color\":null}]}}";

            Assert.Throws<ArgumentException>(() => CadStandard.Parse(json));
        }

        [Fact]
        public void Row62_CadMeasureOfOverflowingCircleBounds_ReturnsEmptyBoxNotInfinity()
        {
            CadDocument document = Blank();
            var circle = new DxfCircle(new GeoPoint3(1E308, 0.0, 0.0), new GeoVector3(0.0, 0.0, 1.0), 1E308);

            CadMeasurement measured = CadMeasure.Of(document, circle);

            Assert.True(
                measured.Box.IsEmpty,
                "CadMeasure.Of must return DisplayBox.Empty for non-finite bounds, not ["
                    + measured.Box.MinX
                    + ", "
                    + measured.Box.MaxX
                    + "]."
            );
        }

        private sealed class PendingDownloadLoader : CadPluginLoader
        {
            private readonly System.Reflection.Assembly _assembly;
            private readonly string _dll;
            private readonly string _pdb;

            public PendingDownloadLoader(System.Reflection.Assembly assembly, string dll, string pdb)
            {
                _assembly = assembly;
                _dll = dll;
                _pdb = pdb;
            }

            public override bool CanUnload => true;

            public override bool CanCompile => true;

            public bool DeferNext { get; set; }

            public override IReadOnlyList<System.Reflection.Assembly> Load(
                string name,
                IReadOnlyList<string> files,
                string probeFolder
            ) => new[] { _assembly };

            public override void Unload(IReadOnlyList<System.Reflection.Assembly> assemblies) { }

            public override CadPluginBuild Compile(string name, string projectPath)
            {
                if (Download == CadDownloadMode.Defer && DeferNext)
                {
                    throw new CadPluginDownloadPending(
                        new[] { name + " needs these packages from nuget.org:", "  Foo 1.0.0" }
                    );
                }

                return new CadPluginBuild(_dll, _pdb, false, Array.Empty<string>());
            }
        }

        [Fact]
        public void Row60_PluginReloadCancelledAtDownloadPrompt_LogsRefusalAndNotifiesAfterCommandLoad()
        {
            string root = Path.Combine(Path.GetTempPath(), "gk", "a26-r60-" + Guid.NewGuid().ToString("N"));

            try
            {
                string builtDir = Path.Combine(root, "built");
                Directory.CreateDirectory(builtDir);
                string dll = Path.Combine(builtDir, "Stairs.dll");
                string pdb = Path.Combine(builtDir, "Stairs.pdb");
                File.WriteAllText(dll, string.Empty);
                File.WriteAllText(pdb, string.Empty);

                string asmName = "GhRow60Stairs_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                var ab = AppDomain.CurrentDomain.DefineDynamicAssembly(
                    new System.Reflection.AssemblyName(asmName),
                    System.Reflection.Emit.AssemblyBuilderAccess.Run
                );
                var mb = ab.DefineDynamicModule(asmName);
                var tb = mb.DefineType(
                    "StairsCmd",
                    System.Reflection.TypeAttributes.Public | System.Reflection.TypeAttributes.Class
                );
                var m = tb.DefineMethod(
                    "Run",
                    System.Reflection.MethodAttributes.Public | System.Reflection.MethodAttributes.Static,
                    typeof(IEnumerable<CadPrompt>),
                    new[] { typeof(CadCommandContext) }
                );
                m.SetCustomAttribute(
                    new System.Reflection.Emit.CustomAttributeBuilder(
                        typeof(CadCommandAttribute).GetConstructor(new[] { typeof(string) }),
                        new object[] { "STAIRSR60CMD" }
                    )
                );
                var il = m.GetILGenerator();
                il.Emit(
                    System.Reflection.Emit.OpCodes.Call,
                    typeof(Array).GetMethod(nameof(Array.Empty)).MakeGenericMethod(typeof(CadPrompt))
                );
                il.Emit(System.Reflection.Emit.OpCodes.Ret);
                tb.CreateType();

                string pluginsDir = Path.Combine(root, "plugins");
                string srcDir = Path.Combine(pluginsDir, "Stairs");
                Directory.CreateDirectory(srcDir);
                File.WriteAllText(Path.Combine(srcDir, "Stairs.csproj"), "<Project />");

                var loader = new PendingDownloadLoader(ab, dll, pdb);

                using (
                    var manager = new CadPluginManager(
                        loader,
                        pluginsDir,
                        Path.Combine(root, "plugins.json"),
                        Path.Combine(root, "shadow")
                    )
                )
                {
                    CadPluginResult first = manager.Load(srcDir);
                    Assert.True(first.Succeeded, first.ToString());
                    Assert.True(first.Plugin.IsLoaded);

                    var registry = CadCommandRegistry.CreateDefault();
                    manager.Attach(registry);
                    CadDocument doc = Blank();
                    var session = new CadCommandSession(doc, registry);
                    session.Remembered["filedia"] = 0.0;

                    int logBefore = manager.Log.Count;
                    CadPluginResult notified = null;
                    manager.AfterCommandLoad = (p, r) => notified = r;

                    loader.DeferNext = true;
                    Run(session, "PLUGINRELOAD", "Stairs");
                    Assert.NotNull(session.Prompt);
                    Assert.Contains("Download these packages?", session.Prompt.Text);

                    Run(session, Esc);

                    Assert.False(first.Plugin.IsLoaded);
                    Assert.True(
                        manager.Log.Count > logBefore,
                        "Esc at reload download prompt must still log the refusal."
                    );
                    Assert.NotNull(notified);
                    Assert.False(notified.Succeeded);
                }
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        [Fact]
        public void Row71_ShippedOpenCad2dPatFile_KeepsEveryLineWithin80Characters()
        {
            string path = Path.Combine(CadSupportFolders.Default.FolderOf(CadSupportKind.Hatches), "OpenCAD2D.pat");
            string[] lines = File.ReadAllLines(path);

            for (int i = 0; i < lines.Length; i++)
            {
                Assert.True(
                    lines[i].Length <= 80,
                    "Line " + (i + 1) + " of OpenCAD2D.pat is " + lines[i].Length + " chars (> 80): " + lines[i]
                );
            }
        }
    }
}
