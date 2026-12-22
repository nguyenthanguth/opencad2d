using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The External References palette and the attach dialogs of C18b, driven with no window through their view models, and
    /// laid out on a thread of their own to see the design's parts: the orange-red close cross, the Attach menu of three
    /// kinds offered and four greyed, the right-click menu with Bind… on its command.
    /// </summary>
    public class XrefWindowTests
    {
        /// <summary>A drawing of a grid line on layer GRID and a circle, saved as xref\grid.dxf.</summary>
        private static string Grid(TestFolder folder)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "GRID" });
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)) { Layer = "GRID" }
            );
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 100.0));
            Directory.CreateDirectory(Path.Combine(folder.FullPath, "xref"));
            return folder.Write(Path.Combine("xref", "grid.dxf"), database);
        }

        /// <summary>A PNG of 40 by 30 pixels, a red disc on transparent, saved as logo.png.</summary>
        private static string Logo(TestFolder folder)
        {
            string path = Path.Combine(folder.FullPath, "logo.png");

            using (var bitmap = new SKBitmap(new SKImageInfo(40, 30, SKColorType.Rgba8888, SKAlphaType.Unpremul)))
            using (var canvas = new SKCanvas(bitmap))
            using (var red = new SKPaint { Color = SKColors.Red })
            {
                bitmap.Erase(SKColors.Transparent);
                canvas.DrawCircle(20, 15, 10, red);

                using (SKData data = bitmap.Encode(SKEncodedImageFormat.Png, 100))
                {
                    File.WriteAllBytes(path, data.ToArray());
                }
            }

            return path;
        }

        /// <summary>The window's view model over plan-level2.dxf with grid attached at the origin and the logo at (10, 20).</summary>
        private static MainViewModel Plan(TestFolder folder, out string grid, out string logo)
        {
            grid = Grid(folder);
            logo = Logo(folder);
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("plan-level2.dxf", CadTemplate.CreateMetric())));
            model.Execute("-XREF");
            model.Execute("A");
            model.Execute(grid);
            model.Execute("0,0");
            model.Execute(string.Empty);
            model.Execute(string.Empty);
            model.Execute(string.Empty);
            model.Execute("-IMAGE");
            model.Execute("A");
            model.Execute(logo);
            model.Execute("10,20");
            model.Execute(string.Empty);
            model.Execute(string.Empty);
            return model;
        }

        [Fact]
        public void ThePalette_ListsTheDrawingThenItsReferences_AndUnloadsReloadsChangesThePathAndDetachesThroughTheCommands()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Plan(folder, out string grid, out _);
                ExternalReferencesViewModel palette = null;
                model.ShowExternalReferences = shown => palette = shown;

                model.Execute("ER");

                Assert.NotNull(palette);
                Assert.Equal(new[] { "plan-level2", "grid", "logo" }, palette.Rows.Select(r => r.Name).ToArray());
                Assert.Equal(new[] { "Opened", "Loaded", "Loaded" }, palette.Rows.Select(r => r.StatusText).ToArray());
                Assert.Equal(new[] { "Current", "Attach", "PNG" }, palette.Rows.Select(r => r.TypeName).ToArray());
                Assert.EndsWith(" KB", palette.Rows[1].SizeText, StringComparison.Ordinal);

                palette.Selected = palette.Rows[1];
                Dictionary<string, string> details = palette.Details.ToDictionary(d => d.Key, d => d.Value);
                Assert.Equal(".\\xref\\grid.dxf", details["Saved Path"]);
                Assert.Equal(Path.GetFullPath(grid), details["Found At"]);
                Assert.Equal("Relative path", details["Path type"]);
                Assert.True(palette.OpenCommand.CanExecute(null));

                palette.UnloadCommand.Execute(null);
                Assert.Equal("Unloaded", palette.Rows[1].StatusText);
                palette.ReloadCommand.Execute(null);
                Assert.Equal("Loaded", palette.Rows[1].StatusText);

                palette.MakeAbsoluteCommand.Execute(null);
                Assert.Equal(Path.GetFullPath(grid), model.Document.Database.BlockTable["grid"].PathName);
                Assert.Equal("Full path", palette.Details.Single(d => d.Key == "Path type").Value);

                palette.Selected = palette.Rows[2];
                palette.IsPreview = true;
                Assert.NotNull(palette.Preview);
                palette.UnloadCommand.Execute(null);
                Assert.Equal("Unloaded", palette.Rows[2].StatusText);

                palette.Selected = palette.Rows[1];
                palette.DetachCommand.Execute(null);
                Assert.Equal(new[] { "plan-level2", "logo" }, palette.Rows.Select(r => r.Name).ToArray());
                Assert.False(model.Document.Database.BlockTable.Has("grid"));
                Assert.Equal("-XREF", model.Document.NextUndo.Name);
            }
        }

        [Fact]
        public void AReferencedFileChangedOnDisk_IsAnnouncedOnTheCommandLineOnce_AndAgainAfterItIsReloadedAndChanged()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Plan(folder, out string grid, out _);
                const string Line =
                    "External Reference Files Have Changed: grid needs reloading. Reload it with -XREF Reload or in the External References palette.";
                Assert.False(model.Document.Xrefs.WatchFiles);
                model.WatchReferenceFiles = true;
                Assert.True(model.Document.Xrefs.WatchFiles);
                model.WatchReferenceFiles = false;
                model.AnnounceChangedReferences(model.Document);
                Assert.DoesNotContain(Line, model.History);

                Grid(folder);
                File.SetLastWriteTimeUtc(grid, DateTime.UtcNow.AddMinutes(1));
                model.AnnounceChangedReferences(model.Document);
                model.AnnounceChangedReferences(model.Document);
                Assert.Single(model.History, l => l == Line);

                model.Execute("-XREF");
                model.Execute("R");
                model.Execute("grid");
                model.AnnounceChangedReferences(model.Document);
                Assert.Single(model.History, l => l == Line);

                File.SetLastWriteTimeUtc(grid, DateTime.UtcNow.AddMinutes(2));
                model.AnnounceChangedReferences(model.Document);
                Assert.Equal(2, model.History.Count(l => l == Line));
            }
        }

        [Fact]
        public void ThePalette_ListsANestedReferenceAsNested_AndTheTreeShowsItUnderItsParent()
        {
            using (var folder = new TestFolder())
            {
                Grid(folder);
                DxfDatabase plan = CadTemplate.CreateMetric();
                plan.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 5000, 0), plan.AttachXref("grid.dxf", "grid"))
                );
                string planPath = folder.Write(Path.Combine("xref", "plan.dxf"), plan);
                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("site.dxf", CadTemplate.CreateMetric())));
                foreach (
                    string answer in new[] { "-XREF", "A", planPath, "0,0", string.Empty, string.Empty, string.Empty }
                )
                {
                    model.Execute(answer);
                }

                ExternalReferencesViewModel palette = null;
                model.ShowExternalReferences = shown => palette = shown;
                model.Execute("ER");

                Assert.Equal(new[] { "site", "plan", "grid" }, palette.Rows.Select(r => r.Name).ToArray());
                Assert.Equal(new[] { "Opened", "Loaded", "Loaded" }, palette.Rows.Select(r => r.StatusText).ToArray());
                Assert.Equal(new[] { "Current", "Attach", "Nested" }, palette.Rows.Select(r => r.TypeName).ToArray());
                Assert.Equal(new[] { 0.0, 0.0, 0.0 }, palette.Rows.Select(r => r.Indent).ToArray());

                palette.IsTreeView = true;
                Assert.Equal(new[] { "Current", "Attach", "Attach" }, palette.Rows.Select(r => r.TypeName).ToArray());
                Assert.Equal(new[] { 0.0, 16.0, 32.0 }, palette.Rows.Select(r => r.Indent).ToArray());

                // A nested reference is opened, but not unloaded, reloaded, detached or given a path: the drawing does not place it.
                palette.Selected = palette.Rows[2];
                Assert.True(palette.OpenCommand.CanExecute(null));
                Assert.False(palette.DetachCommand.CanExecute(null));
                Assert.False(palette.UnloadCommand.CanExecute(null));
                Assert.False(palette.MakeAbsoluteCommand.CanExecute(null));

                palette.Selected = palette.Rows[1];
                palette.UnloadCommand.Execute(null);
                Assert.Equal(
                    new[] { "Opened", "Unloaded", "Orphaned" },
                    palette.Rows.Select(r => r.StatusText).ToArray()
                );
            }
        }

        [Fact]
        public void Xopen_OpensTheDrawingOfTheXrefPicked_InATabOfItsOwn()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Plan(folder, out string grid, out _);
                CadDocument host = model.Document;

                model.Execute("XOPEN");
                model.Execute("500,0");

                Assert.NotSame(host, model.Document);
                Assert.Equal(Path.GetFullPath(grid), model.Document.FileName, StringComparer.OrdinalIgnoreCase);
                Assert.Single(model.Document.Database.LayerTable, l => l.Name == "GRID");
            }
        }

        [Fact]
        public void TheAttachDialog_ReadsTheFileChosen_AndOkAttachesItAtThePointTyped_AsOverlay()
        {
            using (var folder = new TestFolder())
            {
                string grid = Grid(folder);
                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("plan-level2.dxf", CadTemplate.CreateMetric())));
                model.ShowAttachReference = dialog =>
                {
                    Assert.Equal("Attach External Reference", dialog.Title);
                    Assert.True(dialog.IsXref);
                    Assert.False(dialog.CanOk);
                    dialog.FileName = grid;
                    Assert.Equal("grid", dialog.Name);
                    Assert.Equal(".\\xref\\grid.dxf", dialog.SavedPath);
                    Assert.Equal(Path.GetFullPath(grid), dialog.FoundIn);
                    Assert.Equal("Block Unit", dialog.UnitTitle);
                    Assert.Equal("Millimeters", dialog.UnitText);
                    Assert.Equal("1.0000", dialog.UnitSecond);
                    Assert.NotNull(dialog.Preview);
                    dialog.PathType = "Full path";
                    Assert.Equal(Path.GetFullPath(grid), dialog.SavedPath);
                    dialog.IsOverlay = true;
                    dialog.SpecifyPointOnScreen = false;
                    dialog.X = "100";
                    dialog.Y = "200";
                    dialog.ScaleX = "2";
                    Assert.Equal("2", dialog.ScaleY);
                    Assert.True(dialog.CanOk);
                    dialog.Close(CadDialogAction.Ok);
                    return true;
                };

                model.Execute("XA");

                DxfBlockTableRecord block = model.Document.Database.BlockTable["grid"];
                Assert.True(block.IsFromOverlayReference);
                Assert.Equal(Path.GetFullPath(grid), block.PathName);
                DxfBlockReference insert = Assert.Single(model.Document.ModelSpace.Block.OfType<DxfBlockReference>());
                Assert.Equal(new GeoPoint3(100, 200, 0), insert.Position);
                Assert.Equal(2.0, insert.ScaleFactors.X, 12);
                Assert.Equal("XATTACH", model.Document.NextUndo.Name);
            }
        }

        [Fact]
        public void TheImageDialog_ShowsThePicturesSizeAndResolution()
        {
            using (var folder = new TestFolder())
            {
                string logo = Logo(folder);
                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("plan-level2.dxf", CadTemplate.CreateMetric())));
                var dialog = new AttachReferenceViewModel(new CadAttachRequest(model.Document, CadAttachKind.Image))
                {
                    FileName = logo,
                };

                Assert.Equal("Attach Image", dialog.Title);
                Assert.Equal("Resolution", dialog.UnitTitle);
                Assert.Equal("Scale:", dialog.ScaleLabel);
                Assert.Equal("40 × 30 px · width 1 unit", dialog.UnitSecond);
                Assert.NotNull(dialog.Preview);

                dialog.FileName = Path.Combine(folder.FullPath, "plan-level2.dxf");
                Assert.Equal(
                    "Only BMP, DIB, GIF, JPEG, PCX, PNG, RLE, TGA and TIFF pictures are attached.",
                    dialog.Error
                );
                Assert.False(dialog.CanOk);
            }
        }

        [Fact]
        public void TheImageDialog_UsesInsunits_AndSyncsLegacyGroup72ZeroOnOpen()
        {
            using (var folder = new TestFolder())
            {
                string png254 = Path.Combine(folder.FullPath, "dpi254.png");
                var source = BitmapSource.Create(
                    40,
                    30,
                    254.0,
                    254.0,
                    PixelFormats.Bgr24,
                    null,
                    new byte[40 * 30 * 3],
                    40 * 3
                );
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(source));

                using (FileStream stream = File.Create(png254))
                {
                    encoder.Save(stream);
                }

                // Legacy saved metric drawing: INSUNITS = Millimeters (4) with RASTERVARIABLES group 72 = 0.
                // AutoCAD 2021 (pe.utf8.txt:36-122) syncs group 72 to Millimeter (1) on open and uses Millimeters.
                DxfDatabase legacyDb = CadTemplate.CreateMetric();
                DxfRasterVariables.GetRasterVariables(legacyDb).UserScale = DxfUnit.None;
                string legacyPath = folder.Write("legacy-dpi.dxf", legacyDb);

                var model = new MainViewModel();
                Assert.True(model.Open(legacyPath));
                Assert.Equal(
                    DxfUnit.Millimeter,
                    DxfRasterVariables.GetRasterVariables(model.Document.Database).UserScale
                );

                var legacy = new AttachReferenceViewModel(new CadAttachRequest(model.Document, CadAttachKind.Image))
                {
                    FileName = png254,
                };
                Assert.Equal("Millimeters", legacy.UnitText);
                Assert.Equal("40 × 30 px · 1 px = 0.1 mm", legacy.UnitSecond);

                // Even if group 72 is stale (0) in memory while INSUNITS is Centimeters (5), the dialog uses INSUNITS
                model.Document.Database.Insunits = DxfUnits.Centimeters;
                DxfRasterVariables.GetRasterVariables(model.Document.Database).UserScale = DxfUnit.None;
                var inCm = new AttachReferenceViewModel(new CadAttachRequest(model.Document, CadAttachKind.Image))
                {
                    FileName = png254,
                };
                Assert.Equal("Centimeters", inCm.UnitText);
                Assert.Equal("40 × 30 px · 1 px = 0.01 cm", inCm.UnitSecond);

                // INSUNITS = Undefined (0) shows Unitless with width 1 unit
                model.Document.Database.Insunits = DxfUnits.Undefined;
                var inUnitless = new AttachReferenceViewModel(new CadAttachRequest(model.Document, CadAttachKind.Image))
                {
                    FileName = png254,
                };
                Assert.Equal("Unitless", inUnitless.UnitText);
                Assert.Equal("40 × 30 px · width 1 unit", inUnitless.UnitSecond);
            }
        }

        [Fact]
        public void ThePaletteAndTheDialog_AreDrawnAsTheDesign_TheCrossOrangeRed_TheOtherKindsGreyed_AndBindOffered()
        {
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;

                using (var folder = new TestFolder())
                {
                    MainViewModel model = Plan(folder, out _, out _);
                    var windows = new List<(Window Window, FrameworkElement Body)>();

                    try
                    {
                        var palette = new ExternalReferencesWindow(new ExternalReferencesViewModel(model));
                        windows.Add((palette, palette.Body));
                        var dialog = new AttachReferenceWindow(
                            new AttachReferenceViewModel(new CadAttachRequest(model.Document, CadAttachKind.Image))
                        );
                        windows.Add((dialog, dialog.Body));

                        foreach ((Window window, FrameworkElement body) in windows)
                        {
                            Style title = (Style)window.FindResource("GhTitleCloseButton");
                            object context = window.DataContext;
                            window.Content = null;
                            body.DataContext = context;
                            Layout(body);
                            Button cross = Assert.Single(Descendants(body).OfType<Button>(), b => b.Style == title);
                            Assert.Equal(
                                Color.FromRgb(0xF2, 0x6B, 0x3A),
                                ((SolidColorBrush)Descendants(cross).OfType<IconView>().Single().Stroke).Color
                            );
                        }

                        List<string> texts = Descendants(palette.Body).OfType<TextBlock>().Select(t => t.Text).ToList();
                        Assert.Contains("EXTERNAL REFERENCES", texts);
                        Assert.Contains("File References", texts);
                        Assert.Contains("Reference Name", texts);

                        var attach = (ContextMenu)palette.FindResource("AttachMenu");
                        List<MenuItem> items = attach.Items.OfType<MenuItem>().ToList();
                        Assert.Equal(7, items.Count);
                        Assert.Equal(
                            4,
                            items.Count(i =>
                                !i.IsEnabled && ((string)i.Header).EndsWith("not offered", StringComparison.Ordinal)
                            )
                        );

                        var rowStyle = (Style)Descendants(palette.Body).OfType<ListBox>().Single().ItemContainerStyle;
                        var rowMenu = (ContextMenu)
                            rowStyle
                                .Setters.OfType<Setter>()
                                .Single(s => s.Property == FrameworkElement.ContextMenuProperty)
                                .Value;
                        Assert.Equal(
                            new[] { "Open", "Attach…", "Unload", "Reload", "Detach", "Bind…" },
                            rowMenu.Items.OfType<MenuItem>().Select(i => (string)i.Header).ToArray()
                        );
                        Assert.Equal(
                            "BindCommand",
                            System
                                .Windows.Data.BindingOperations.GetBinding(
                                    rowMenu.Items.OfType<MenuItem>().Last(),
                                    MenuItem.CommandProperty
                                )
                                .Path.Path
                        );

                        List<string> dialogTexts = Descendants(dialog.Body)
                            .OfType<TextBlock>()
                            .Select(t => t.Text)
                            .ToList();
                        Assert.Contains("Attach Image", dialogTexts);
                        Assert.Contains("Resolution", dialogTexts);
                    }
                    finally
                    {
                        foreach ((Window window, _) in windows)
                        {
                            window.Close();
                        }
                    }
                }
            });
        }

        private static void Layout(FrameworkElement element)
        {
            element.Measure(new Size(1000, 800));
            element.Arrange(new Rect(0, 0, 1000, 800));
            element.UpdateLayout();
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                yield return child;

                foreach (DependencyObject below in Descendants(child))
                {
                    yield return below;
                }
            }
        }

        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
        }
    }
}
