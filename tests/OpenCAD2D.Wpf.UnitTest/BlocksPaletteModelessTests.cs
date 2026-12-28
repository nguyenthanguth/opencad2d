using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Blocks palette left open beside the drawing, as AutoCAD 2021's: INSERT and BLOCKSPALETTE show it, a tile clicked
    /// starts an INSERT, and it follows the drawing shown. It is given a window handle and never shown.
    /// </summary>
    public sealed class BlocksPaletteModelessTests
    {
        /// <summary>A metric drawing with the block GB, a circle of radius 10, saved under a name and opened.</summary>
        private static string Drawing(TestFolder folder, string name, params string[] blocks)
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            foreach (string block in blocks)
            {
                var record = new DxfBlockTableRecord { Name = block, Units = DxfUnits.Millimeters };
                database.BlockTable.Add(record);
                record.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 10.0));
            }

            return folder.Write(name, database);
        }

        private sealed class Host : IDisposable
        {
            private readonly TestFolder _folder = new TestFolder();

            public Host()
            {
                Model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
                Model.ShowBlocksPalette = palette =>
                {
                    Shown++;
                    Window = BlocksPaletteWindow.Open(null, Model, palette, w =>
                        new WindowInteropHelper(w).EnsureHandle()
                    );
                    Window.Closed += (s, e) => Window = null;
                    return true;
                };
                Model.CloseBlocksPalette = BlocksPaletteWindow.ClosePalette;
                Assert.True(Model.Open(Drawing(_folder, "plan.dxf", "GB")));
            }

            public MainViewModel Model { get; }

            public BlocksPaletteWindow Window { get; private set; }

            public int Shown { get; private set; }

            public TestFolder Folder => _folder;

            public DxfBlockReference[] Inserts => Model.Document.ModelSpace.Block.OfType<DxfBlockReference>().ToArray();

            /// <summary>Runs what is queued on the window's thread, as the palette's refresh is.</summary>
            public static void Pump() =>
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            public void Type(params string[] lines)
            {
                foreach (string line in lines)
                {
                    Model.Execute(line);
                }

                Pump();
            }

            public BlockTileViewModel Tile(string name) => Window.Model.Tiles.Single(t => t.Name == name);

            public void Click(string block)
            {
                var root = (FrameworkElement)Window.Content;
                root.Measure(new Size(440, 800));
                root.Arrange(new Rect(0, 0, 440, 800));
                root.UpdateLayout();
                Button tile = RibbonWave4Harness
                    .Descendants(root)
                    .OfType<Button>()
                    .Single(b => (b.DataContext as BlockTileViewModel)?.Name == block);
                tile.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            }

            public void Dispose()
            {
                BlocksPaletteWindow.ClosePalette();
                _folder.Dispose();
            }
        }

        private static void With(Action<Host> test) =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var host = new Host())
                {
                    test(host);
                }
            });

        [Fact]
        public void InsertShowsThePaletteAndEnds_AndAgainBringsTheSameOneForward() =>
            With(host =>
            {
                host.Model.Execute("I");

                Assert.False(host.Model.IsCommandRunning);
                BlocksPaletteWindow first = host.Window;
                Assert.NotNull(first);

                host.Model.Execute("INSERT");

                Assert.False(host.Model.IsCommandRunning);
                Assert.Same(first, host.Window);
                Assert.Empty(host.Inserts);
            });

        [Fact]
        public void ATileClickedStartsItsInsertion_AndThePaletteStays() =>
            With(host =>
            {
                host.Model.Execute("I");
                BlocksPaletteWindow palette = host.Window;
                palette.Model.Scale = "2";
                palette.Model.Rotation = "90";

                host.Click("GB");

                Assert.True(host.Model.IsCommandRunning);
                host.Model.Execute("500,400");
                DxfBlockReference placed = Assert.Single(host.Inserts);
                Assert.Equal(new GeoVector3(2, 2, 2), placed.ScaleFactors);
                Assert.Equal(Math.PI / 2.0, placed.Rotation, 9);
                Assert.Same(palette, host.Window);
                Assert.Equal(new[] { "GB" }, host.Model.RecentBlocks.ToArray());

                host.Click("GB");
                host.Model.Execute("0,0");
                Assert.Equal(2, host.Inserts.Length);
            });

        [Fact]
        public void ATileClickedWhileACommandRuns_EndsItAndInserts() =>
            With(host =>
            {
                host.Model.Execute("BLOCKSPALETTE");
                host.Model.Execute("LINE");

                host.Click("GB");
                host.Model.Execute("10,10");

                Assert.False(host.Model.IsCommandRunning);
                Assert.Single(host.Inserts);
            });

        [Fact]
        public void TheInsertionOptions_PlaceAtOnceWithNoPointAsked_RepeatAndExplode() =>
            With(host =>
            {
                host.Model.Execute("I");
                host.Window.Model.SpecifyPointOnScreen = false;
                host.Click("GB");
                Assert.False(host.Model.IsCommandRunning);
                Assert.Equal(new GeoPoint3(0, 0, 0), Assert.Single(host.Inserts).Position);

                host.Window.Model.SpecifyPointOnScreen = true;
                host.Window.Model.Repeat = true;
                host.Click("GB");
                host.Model.Execute("10,0");
                host.Model.Execute("20,0");
                Assert.True(host.Model.IsCommandRunning);
                host.Model.Execute(string.Empty);
                Assert.Equal(3, host.Inserts.Length);

                host.Window.Model.Repeat = false;
                host.Window.Model.Explode = true;
                host.Click("GB");
                host.Model.Execute("30,0");
                Assert.Equal(3, host.Inserts.Length);
                Assert.Single(host.Model.Document.ModelSpace.Block.OfType<DxfCircle>());
            });

        [Fact]
        public void ThePaletteFollowsTheDrawingShownAndItsBlocks_KeepingItsFilterAndOptions() =>
            With(host =>
            {
                host.Model.Execute("I");
                BlocksPaletteWindow palette = host.Window;
                palette.Model.Filter = "d";
                palette.Model.ScaleKind = "Scale";
                palette.Model.ScaleY = "3";
                palette.Model.Explode = true;

                Assert.True(host.Model.Open(Drawing(host.Folder, "other.dxf", "DOOR", "WINDOW")));

                Assert.Equal(new[] { "DOOR", "WINDOW" }, palette.Model.Tiles.Select(t => t.Name).ToArray());
                Assert.Same(host.Model.Document, palette.Model.Request.Document);
                Assert.Equal("d", palette.Model.Filter);
                Assert.Equal("Scale", palette.Model.ScaleKind);
                Assert.Equal("3", palette.Model.ScaleY);
                Assert.True(palette.Model.Explode);

                // A block made in the drawing shown is listed.
                host.Type("CIRCLE", "0,0", "5", "-BLOCK", "DESK", "0,0", "ALL", "");

                Assert.Contains("DESK", palette.Model.Tiles.Select(t => t.Name));
                Assert.Same(palette, host.Window);
            });

        [Fact]
        public void BlocksPaletteCloseClosesIt_AndSoDoesClosingTheLastDrawing() =>
            With(host =>
            {
                host.Model.Execute("BLOCKSPALETTE");
                Assert.NotNull(host.Window);

                host.Model.Execute("BLOCKSPALETTECLOSE");
                Assert.Null(host.Window);

                host.Model.Execute("BLOCKSPALETTE");
                Assert.True(host.Model.CloseDocument(host.Model.Document));
                Assert.Null(host.Window);
            });

        [Fact]
        public void WithFiledia0_BrowseAsksTheDrawingOnTheCommandLine_AndThePaletteShowsIt() =>
            With(host =>
            {
                string other = Drawing(host.Folder, "library.dxf", "SINK");
                Assert.True(host.Model.Open(Path.Combine(host.Folder.FullPath, "plan.dxf")));
                host.Model.Execute("FILEDIA");
                host.Model.Execute("0");
                host.Model.Execute("I");
                host.Window.Model.Tab = "Other drawing";

                Button browse = null;
                var root = (FrameworkElement)host.Window.Content;
                root.Measure(new Size(440, 800));
                root.Arrange(new Rect(0, 0, 440, 800));
                root.UpdateLayout();
                browse = RibbonWave4Harness.Descendants(root).OfType<Button>().Single(b => "Browse…".Equals(b.Content));
                browse.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

                Assert.True(host.Model.IsCommandRunning);
                host.Model.Execute(other);

                Assert.False(host.Model.IsCommandRunning);
                Assert.Equal(other, host.Window.Model.OtherFile);
                Assert.Contains("SINK", host.Window.Model.Tiles.Select(t => t.Name));
            });

        [Fact]
        public void AScriptOrAProgram_AndLispsCommand_AreShownNoPalette() =>
            With(host =>
            {
                host.Model.Session.FeedForProgram(() => host.Model.Session.FeedLine("INSERT"));

                Assert.True(host.Model.IsCommandRunning);
                Assert.StartsWith("Enter block name or [?]", host.Model.Session.PromptText);
                host.Model.Execute("GB");
                host.Model.Execute("1,1");
                host.Model.Execute("1");
                host.Model.Execute("1");
                host.Model.Execute("0");
                host.Model.Execute("(command \"_.INSERT\" \"GB\" \"5,5\" 1 1 0)");

                Assert.Equal(0, host.Shown);
                Assert.Equal(2, host.Inserts.Length);
            });

        [Fact]
        public void ABlockRedefinedFromAFile_IsDrawnAgain() =>
            With(host =>
            {
                string file = Drawing(host.Folder, "gbfile.dxf", "Z");
                host.Type("I");
                BlockTileViewModel before = host.Tile("GB");

                host.Type("-INSERT", "GB=" + file, "Yes");
                host.Model.Session.EndCommands(CadEndReason.Cancel);
                Host.Pump();

                Assert.NotSame(before, host.Tile("GB"));
            });

        [Theory]
        [InlineData("-BLOCK")]
        [InlineData("BSAVE")]
        public void ADynamicBlockRedefined_IsDrawnAgain(string how) =>
            With(host =>
            {
                Assert.True(host.Model.Open(Dynamic(host.Folder)));
                host.Type("I");
                BlockTileViewModel before = host.Tile("DYN");

                if (how == "-BLOCK")
                {
                    host.Type("CIRCLE", "0,0", "5", "-BLOCK", "DYN", "Yes", "0,0", "L", "");
                }
                else
                {
                    host.Type("-BEDIT", "DYN", "CIRCLE", "0,0", "7", "BSAVE", "BCLOSE");
                }

                Assert.False(host.Model.IsCommandRunning);
                Assert.NotSame(before, host.Tile("DYN"));
            });

        [Fact]
        public void EscDoesNotCloseThePalette_WhichHasNoCancelButton() =>
            With(host =>
            {
                host.Type("I");
                var root = (FrameworkElement)host.Window.Content;
                root.Measure(new Size(440, 800));
                root.Arrange(new Rect(0, 0, 440, 800));
                root.UpdateLayout();

                Assert.DoesNotContain(RibbonWave4Harness.Descendants(root).OfType<Button>(), b => b.IsCancel);
            });

        /// <summary>A drawing with the dynamic block DYN, a line its visibility state shows or hides.</summary>
        private static string Dynamic(TestFolder folder)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "DYN", Units = DxfUnits.Millimeters };
            database.BlockTable.Add(block);
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            block.AppendEntity(line);
            block.AddVisibilityParameter(
                "Mark",
                string.Empty,
                new GeoPoint3(50, -30, 0),
                new[]
                {
                    new DxfBlockVisibilityState("Line", new DxfEntity[] { line }),
                    new DxfBlockVisibilityState("Blank", new DxfEntity[0]),
                }
            );
            Assert.True(block.IsDynamicBlock);
            return folder.Write("dynamic.dxf", database);
        }
    }
}
