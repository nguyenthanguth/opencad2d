using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What a review of the Create Layout wizard and of the Favorites of the Blocks palette tried: imperial drawings, the
    /// preview and the boxes held off, saving while a location is picked, a server that does not answer and blocks that
    /// must not be overwritten.
    /// </summary>
    public sealed class UiaReviewTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder.FullPath, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static DxfDatabase Database(double radius, params string[] blocks)
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            foreach (string block in blocks)
            {
                var record = new DxfBlockTableRecord { Name = block, Units = DxfUnits.Millimeters };
                database.BlockTable.Add(record);
                record.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), radius));
            }

            return database;
        }

        private MainViewModel Open(string name, DxfDatabase database)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Assert.True(model.Open(_folder.Write(name, database)));
            return model;
        }

        private static LayoutWizardViewModel Wizard(MainViewModel model) =>
            new LayoutWizardViewModel(new CadLayoutWizardRequest(model.Document), null, null);

        private static void To(LayoutWizardViewModel wizard, LayoutWizardStep step)
        {
            while (wizard.Step != step)
            {
                LayoutWizardStep before = wizard.Step;
                wizard.Next();
                Assert.NotEqual(before, wizard.Step);
            }
        }

        private static string[] Spaces(CadDocument document) => document.Spaces.Select(s => s.Name).ToArray();

        private static double Radius(MainViewModel model, string block) =>
            model.Document.Database.BlockTable[block].OfType<DxfCircle>().Single().Radius;

        // ---- The wizard

        [Fact]
        public void ATitleBlockIsTooLargeByTheSizeItIsPlacedAt()
        {
            LayoutWizardViewModel wizard = Wizard(Open("imperial.dxf", CadTemplate.CreateImperial()));
            Assert.True(wizard.IsInches);
            To(wizard, LayoutWizardStep.TitleBlock);

            // Ours are in millimetres and are placed scaled into inches: A1 passes an A3 sheet, A3 does not.
            Assert.Equal(new[] { false, true, false }, wizard.TitleBlocks.Select(t => t.IsTooLarge));
        }

        [Fact]
        public void TheSpacingOfferedFollowsTheSheetsUnitUnlessTyped()
        {
            LayoutWizardViewModel wizard = Wizard(Open("plan.dxf", CadTemplate.CreateMetric()));
            wizard.IsInches = true;
            Assert.Equal("0.2", wizard.RowSpacing);
            Assert.Equal("0.2", wizard.ColumnSpacing);
            wizard.IsMillimetres = true;
            Assert.Equal("5", wizard.RowSpacing);
            wizard.RowSpacing = "7";
            wizard.IsInches = true;
            Assert.Equal("7", wizard.RowSpacing);
            Assert.Equal("0.2", wizard.ColumnSpacing);
        }

        [Fact]
        public void ThePreviewStandsInTheMiddleOfItsBox()
        {
            LayoutWizardViewModel wizard = Wizard(Open("plan.dxf", CadTemplate.CreateMetric()));
            Rect frame = Assert.Single(wizard.Frames);

            // The box is 150 by 106; the margins of the sheet are alike on the two sides of each axis.
            Assert.Equal(75.0, frame.X + frame.Width / 2.0, 0);
            Assert.Equal(53.0, frame.Y + frame.Height / 2.0, 0);
        }

        [Fact]
        public void TheWordsOfABoxHeldOffAreGreyed()
        {
            LayoutWizardViewModel wizard = Wizard(Open("plan.dxf", CadTemplate.CreateMetric()));
            To(wizard, LayoutWizardStep.Viewports);
            TextWindowTextBoxTests.OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                var window = new LayoutWizardWindow(wizard);

                try
                {
                    FrameworkElement body = window.Body;
                    object context = window.DataContext;
                    window.Content = null;
                    body.DataContext = context;

                    Color Words(string words)
                    {
                        body.Measure(new Size(660, 470));
                        body.Arrange(new Rect(0, 0, 660, 470));
                        body.UpdateLayout();
                        TextBlock label = RibbonWave4Harness
                            .Descendants(body)
                            .OfType<TextBlock>()
                            .Single(t => t.Text == words);
                        return ((SolidColorBrush)label.Foreground).Color;
                    }

                    var off = (Color)ColorConverter.ConvertFromString("#6B7480");

                    foreach (string words in new[] { "Rows:", "Columns:", "Spacing between rows:" })
                    {
                        wizard.IsSingle = true;
                        Assert.Equal(off, Words(words));
                        wizard.IsArray = true;
                        Assert.NotEqual(off, Words(words));
                    }

                    wizard.IsNone = true;
                    Assert.Equal(off, Words("Viewport scale:"));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        private MainViewModel Picking()
        {
            MainViewModel model = Open("plan.dxf", CadTemplate.CreateMetric());
            model.Execute("LINE");
            model.Execute("0,0");
            model.Execute("10,10");
            model.Execute(string.Empty);
            model.ShowLayoutWizard = wizard =>
            {
                wizard.Name = "Plan";
                To(wizard, LayoutWizardStep.TitleBlock);
                wizard.TitleBlock = wizard.TitleBlocks[2];
                To(wizard, LayoutWizardStep.Location);
                wizard.SelectLocation();
            };
            model.Execute("LAYOUTWIZARD");
            Assert.True(model.Session.IsRunning);
            return model;
        }

        [Fact]
        public void SaveAllWhileALocationIsPickedIsRefusedAndWritesNothing()
        {
            MainViewModel model = Picking();
            Assert.False(model.SaveAllDocuments());

            CadDocument saved = CadDocument.Open(model.Document.FileName);
            Assert.DoesNotContain(saved.Spaces, s => s.Name == "Plan");
            Assert.False(saved.Database.BlockTable.Has("A3 title block"));
            model.Session.Escape();
            Assert.DoesNotContain("Plan", Spaces(model.Document));
        }

        [Fact]
        public void SaveWhileALocationIsPickedWritesNothingOfThePreview()
        {
            MainViewModel model = Picking();
            Assert.True(model.Save());

            CadDocument saved = CadDocument.Open(model.Document.FileName);
            Assert.DoesNotContain(saved.Spaces, s => s.Name == "Plan");
            Assert.False(model.Session.IsRunning);
        }

        [Fact]
        public void EscInThePickLeavesTheDrawingAsItWas()
        {
            MainViewModel model = Open("plan.dxf", CadTemplate.CreateMetric());
            string[] before = Spaces(model.Document);
            string shown = model.Document.CurrentSpace.Name;
            model.ShowLayoutWizard = wizard =>
            {
                To(wizard, LayoutWizardStep.TitleBlock);
                wizard.TitleBlock = wizard.TitleBlocks[2];
                wizard.IsXrefType = true;
                To(wizard, LayoutWizardStep.Location);
                wizard.SelectLocation();
            };

            model.Execute("LAYOUTWIZARD");
            model.Session.Escape();

            Assert.Equal(before, Spaces(model.Document));
            Assert.Equal(shown, model.Document.CurrentSpace.Name);
            Assert.False(model.Document.IsModified);
            Assert.False(model.Document.IsInGroup);
            Assert.False(model.Document.Database.BlockTable.Has("A3 title block"));
        }

        [Fact]
        public void ADrawingClosedWhileALocationIsPickedKeepsNothingOfThePreview()
        {
            MainViewModel model = Open("plan.dxf", CadTemplate.CreateMetric());
            string file = model.Document.FileName;
            byte[] before = File.ReadAllBytes(file);
            model.ShowLayoutWizard = wizard =>
            {
                To(wizard, LayoutWizardStep.Location);
                wizard.SelectLocation();
            };
            model.Execute("LAYOUTWIZARD");
            // The sheet shown for the pick counts as a change, so the close asks; Don't save.
            model.AskSaveChanges = _ => CadSaveChoice.DontSave;

            Assert.True(model.CloseDocument());
            Assert.Equal(before, File.ReadAllBytes(file));
        }

        // ---- Favorites

        [Fact]
        public void InsertOfAFavoriteAsksBeforeItOverwritesAndARedefineDoesNotChangeThat()
        {
            string library = _folder.Write("lib.dxf", Database(7.0, "GB"));
            MainViewModel model = Open("plan.dxf", Database(10.0, "GB"));
            model.ChangeSettings(s => s.AddFavoriteBlock(library, "GB"), "a test");
            var asked = new List<string>();
            model.AskRedefineBlock = block =>
            {
                asked.Add(block);
                return false;
            };

            void Insert()
            {
                BlocksPaletteViewModel palette = model.NewBlocksPalette();
                palette.Tab = "Favorites";
                Assert.True(palette.Choose(palette.Tiles[0]));
                model.InsertFromPalette(palette.Request);
                model.Execute("0,0");
            }

            Insert();
            Assert.Equal(new[] { "GB" }, asked);
            Assert.Equal(10.0, Radius(model, "GB"), 9);

            model.RedefineFromFavorite(library, "GB");
            Assert.Equal(7.0, Radius(model, "GB"), 9);
            model.Execute("U");
            Insert();
            Assert.Equal(new[] { "GB", "GB" }, asked);
            Assert.Equal(10.0, Radius(model, "GB"), 9);
        }

        [Fact]
        public void RedefineKeepsTheDrawingsOwnBlocksInsideAsAutoCadDoes()
        {
            DxfDatabase source = Database(5.0, "INNER", "OUTER");
            source
                .BlockTable["OUTER"]
                .AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), source.BlockTable["INNER"]));
            string library = _folder.Write("lib.dxf", source);
            MainViewModel model = Open("plan.dxf", Database(1.0, "INNER", "OUTER"));

            model.RedefineFromFavorite(library, "OUTER");

            Assert.Equal(5.0, Radius(model, "OUTER"), 9);
            Assert.Equal(1.0, Radius(model, "INNER"), 9);
        }

        [Fact]
        public void RedefineFromAFileGoneSinceTheTabWasListedChangesNothing()
        {
            MainViewModel model = Open("plan.dxf", Database(10.0, "GB"));
            model.RedefineFromFavorite(Path.Combine(_folder.FullPath, "gone.dxf"), "GB");

            Assert.False(model.Session.IsRunning);
            Assert.Equal(10.0, Radius(model, "GB"), 9);
            Assert.False(model.Document.IsModified);
        }

        // ---- Copy Selected Sheets

        [Fact]
        public void ACopyOfACopyIsNamedAfterItAndEveryCopyIsPublished()
        {
            MainViewModel model = Open("Plan.dxf", CadTemplate.CreateMetric());
            var list = new CadPublishList(model.Document);
            list.AddCurrentDrawing();
            var publish = new PublishViewModel(list);
            publish.Select(publish.Rows.Where(r => r.Name == "Plan-Layout1").ToList());
            publish.CopySelected();
            publish.CopySelected();

            Assert.Equal(
                new[] { "Plan-Model", "Plan-Layout1", "Plan-Layout1-Copy(1)", "Plan-Layout1-Copy(1)-Copy(1)" },
                publish.Rows.Select(r => r.Name)
            );
            IReadOnlyList<CadPublishStep> steps = list.Plan(null);
            Assert.Equal(4, steps.Count(s => s.Skipped == null));
            Assert.Equal(4, list.Sheets.Select(list.SheetFile).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }

        // ---- What needs a window, its events raised with none shown

        private static void Laid(FrameworkElement root, double width, double height)
        {
            root.Measure(new Size(width, height));
            root.Arrange(new Rect(0, 0, width, height));
            root.UpdateLayout();
        }

        private static void Pump(double seconds)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
            timer.Tick += (sender, e) =>
            {
                timer.Stop();
                frame.Continue = false;
            };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        [Fact]
        public void TheWordCopiedGoesAfterTwoSeconds()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                var copied = new List<string>();
                var window = new AboutWindow(new AboutViewModel(copied.Add));

                try
                {
                    var root = (FrameworkElement)window.Body;
                    Laid(root, 520, 580);
                    Button copy = RibbonWave4Harness
                        .Descendants(root)
                        .OfType<Button>()
                        .Single(b => (b.Content as string) == "Copy");
                    copy.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

                    Assert.Single(copied);
                    Assert.True(window.Model.IsCopied);
                    Pump(1.0);
                    Assert.True(window.Model.IsCopied);
                    Pump(1.6);
                    Assert.False(window.Model.IsCopied);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void AboutsListWrapsTheLicenceOnceAndItsThumbCanBeTaken()
        {
            var about = new AboutViewModel(null);

            // The file breaks the sentence after OR: the list joins it, what is copied keeps the file's lines.
            // In our own licence, which stands first; some of the notices have the words on one line already.
            Assert.Contains("EXPRESS OR IMPLIED", about.ListText.Substring(0, 1500));
            Assert.Contains("EXPRESS OR\r\nIMPLIED", about.CopyText);
            Assert.Contains("\n\nCopyright (c) 2026", about.ListText);
            Assert.Equal(
                about.Text.Count(c => !char.IsWhiteSpace(c)),
                about.ListText.Count(c => !char.IsWhiteSpace(c))
            );

            TextWindowTextBoxTests.OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                var window = new AboutWindow(about);

                try
                {
                    var root = (FrameworkElement)window.Body;
                    Laid(root, 520, 580);
                    Thumb thumb = RibbonWave4Harness.Descendants(root).OfType<Thumb>().First();
                    // The room the track gives it: ActualHeight keeps to MinHeight and is clipped.
                    Assert.InRange(LayoutInformation.GetLayoutSlot(thumb).Height, 20.0, 100.0);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void TheCopysNameIsChosenWholeInItsBox()
        {
            MainViewModel model = Open("Plan.dxf", CadTemplate.CreateMetric());
            var list = new CadPublishList(model.Document);
            list.AddCurrentDrawing();
            var publish = new PublishViewModel(list);
            TextWindowTextBoxTests.OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                var window = new PublishWindow(publish);

                try
                {
                    var root = (FrameworkElement)window.Content;
                    Laid(root, 800, 670);
                    publish.Select(publish.Rows.Take(1).ToList());
                    publish.CopySelected();
                    TextBox box = RibbonWave4Harness
                        .Descendants(root)
                        .OfType<TextBox>()
                        .Single(t => t.Text == "Plan-Model-Copy(1)");
                    Assert.Equal(box.Text, box.SelectedText);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void TheKeysAndTheMenuOfATileDoWhatTheySay()
        {
            string library = _folder.Write("lib.dxf", Database(5.0, "GB"));
            TextWindowTextBoxTests.OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                MainViewModel model = Open("plan.dxf", Database(10.0, "GB"));
                BlocksPaletteViewModel palette = model.NewBlocksPalette();
                // As the app opens it, so that the menu reaches the window's view model; nothing is shown.
                BlocksPaletteWindow window = BlocksPaletteWindow.Open(null, model, palette, w => { });

                using (var source = new HwndSource(new HwndSourceParameters("UiaReviewTests") { WindowStyle = 0 }))
                {
                    try
                    {
                        var root = (FrameworkElement)window.Content;

                        Button Tile()
                        {
                            Laid(root, 440, 800);
                            return RibbonWave4Harness.Descendants(root).OfType<Button>().Single(b => b.Name == "Tile");
                        }

                        ToggleButton Star() =>
                            RibbonWave4Harness.Descendants(root).OfType<ToggleButton>().Single(b => b.Name == "Star");

                        bool Press(Key key)
                        {
                            var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
                            {
                                RoutedEvent = Keyboard.KeyDownEvent,
                            };
                            Tile().RaiseEvent(args);
                            return args.Handled;
                        }

                        Assert.True(Press(Key.S));
                        Laid(root, 440, 800);
                        Assert.True(Star().IsChecked);
                        Assert.Equal("Remove GB from Favorites", Star().ToolTip);
                        Assert.Single(model.Settings.FavoriteBlocks);
                        // Del takes a favorite off on the Favorites tab alone.
                        Assert.False(Press(Key.Delete));
                        palette.Tab = "Favorites";
                        Assert.True(Press(Key.Delete));
                        Assert.Empty(model.Settings.FavoriteBlocks);

                        model.ChangeSettings(s => s.AddFavoriteBlock(library, "GB"), "a test");
                        palette.Tab = "Current drawing";
                        palette.Tab = "Favorites";
                        var menu = new ContextMenu();
                        window.Fill(menu, palette.Tiles[0]);
                        menu.Items.OfType<MenuItem>()
                            .Single(i => (string)i.Header == "Redefine")
                            .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                        Assert.Equal(5.0, Radius(model, "GB"), 9);
                        menu.Items.OfType<MenuItem>()
                            .Single(i => (string)i.Header == "Remove from Favorites")
                            .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                        Assert.Empty(palette.Tiles);
                    }
                    finally
                    {
                        window.Close();
                    }
                }
            });
        }
    }

    /// <summary>
    /// 500 favorites of a drawing of 2,000 blocks: the Favorites tab is listed at once; a server that does not answer does not
    /// hold it.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class UiaReviewSpeedTests
    {
        [Fact]
        [Trait("Category", "Timing")]
        public void AFavoriteOnAServerThatDoesNotAnswerKeepsTheWindowsThreadNoLongerThanASecond()
        {
            // An address of the block 10.255.255 that nothing answers; Windows takes some 20 s to give it up.
            int host = 2 + Math.Abs(Guid.NewGuid().GetHashCode() % 250);
            string gone = @"\\10.255.255." + host + @"\share\";
            using var folder = new TestFolder();
            var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
            Assert.True(model.Open(folder.Write("plan.dxf", CadTemplate.CreateMetric())));
            model.ChangeSettings(
                s =>
                {
                    s.AddFavoriteFolder(gone + "library");

                    for (int i = 0; i < 20; i++)
                    {
                        s.AddFavoriteBlock(gone + "lib" + i + ".dwg", "A");
                    }
                },
                "a test"
            );
            BlocksPaletteViewModel palette = model.NewBlocksPalette();

            var clock = Stopwatch.StartNew();
            palette.Tab = "Favorites";
            palette.Tab = "Current drawing";
            palette.Tab = "Favorites";

            Assert.InRange(clock.ElapsedMilliseconds, 0, 3000);
            Assert.Equal(21, palette.Tiles.Count);
            Assert.All(palette.Tiles, t => Assert.True(t.IsMissing));
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheFavoritesTabOfFiveHundredBlocksSpeed()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase database = CadTemplate.CreateMetric();

                for (int i = 0; i < 2000; i++)
                {
                    database.BlockTable.Add(new DxfBlockTableRecord { Name = "B" + i });
                }

                var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                Assert.True(model.Open(folder.Write("many.dxf", database)));
                string file = model.Document.FileName;
                model.ChangeSettings(
                    s =>
                    {
                        for (int i = 0; i < 500; i++)
                        {
                            s.AddFavoriteBlock(file, "B" + (i * 4));
                        }
                    },
                    "a test"
                );
                BlocksPaletteViewModel palette = model.NewBlocksPalette();
                var clock = Stopwatch.StartNew();

                palette.Tab = "Favorites";

                // Some 10 ms; 3 s where each favorite was looked for in the list of all the blocks.
                Assert.InRange(clock.ElapsedMilliseconds, 0, 1000);
                Assert.Equal(500, palette.Tiles.Count);
                Assert.DoesNotContain(palette.Tiles, t => t.IsMissing);
            }
        }
    }
}
