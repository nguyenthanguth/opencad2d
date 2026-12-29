using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The items the reviews of the main view model, the dialogs and the sheet set palette left parked (P5): the recall list kept
    /// to a number of lines, the old file's row kept in the list after Save As to another folder, the polar increment kept as it
    /// was set, an Attach scale that is no number refused, and a sheet set operation on a row the file no longer has said in
    /// words.
    /// </summary>
    public sealed class ParkedP5WpfTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        // ----- The recall list (Up and Down) is kept to a number of lines -----

        [Fact]
        public void TheRecallList_KeepsTheLastLinesOnly_NotEveryLineOfALongSession()
        {
            var model = new MainViewModel();
            int most = MainViewModel.RecallLinesMost;
            int typed = most * 2 + 7;

            for (int i = 1; i <= typed; i++)
            {
                model.Execute("L" + i);
            }

            string oldest = null;

            for (int i = 0; i < typed; i++)
            {
                model.RecallPrevious();
                oldest = model.CommandText;
            }

            // Up past the oldest line kept stays on it: it is the line the list begins with now.
            Assert.Equal("L" + (typed - most + 1), oldest);

            model.RecallNext();
            Assert.Equal("L" + (typed - most + 2), model.CommandText);
        }

        // ----- Save As to another folder keeps the old file's row -----

        [Fact]
        public void SaveAsToAnotherFolder_LeavesTheOldFilesRowInTheListOfAllTheFiles()
        {
            string old = _folder.Write("a.dxf", TestFiles.Room(out _, out _));
            string other = Path.Combine(_folder.FullPath, "other");
            Directory.CreateDirectory(other);
            string saved = Path.Combine(other, "a2.dxf");
            var model = new MainViewModel { IsFileListShown = true, DrawingsShowOpenOnly = false };
            Assert.True(model.Open(old));

            Assert.True(model.SaveAs(saved));

            string[] paths = model.FileRows.Where(r => !r.IsHeader).Select(r => r.Path).ToArray();
            Assert.Contains(old, paths);
            Assert.Contains(saved, paths);
            Assert.True(model.FileRows.Single(r => r.Path == saved).IsOpen);
            Assert.False(model.FileRows.Single(r => r.Path == old).IsOpen);
        }

        // ----- The polar increment is not rounded to four places by an OK that did not touch it -----

        [Fact]
        public void DraftingSettings_OkLeavesAPolarAngleOfMoreThanFourPlacesAsItWas()
        {
            var model = new MainViewModel();
            model.SetPolarAngle(22.123456);
            DraftingSettingsViewModel dialog = model.CreateDraftingSettings(DraftingSettingsViewModel.PolarTrackingTab);

            Assert.Equal("22.1235", dialog.IncrementAngle);
            Assert.True(dialog.Ok());

            Assert.Equal(22.123456 * Math.PI / 180.0, model.Snap.PolarAngle, 12);

            // Typed over, it is what was typed.
            dialog = model.CreateDraftingSettings(DraftingSettingsViewModel.PolarTrackingTab);
            dialog.IncrementAngle = "15";
            Assert.True(dialog.Ok());
            Assert.Equal(15.0 * Math.PI / 180.0, model.Snap.PolarAngle, 12);
        }

        [Theory]
        [InlineData(30.0)]
        [InlineData(15.0)]
        [InlineData(60.0)]
        [InlineData(7.5)]
        [InlineData(22.123456)]
        public void DraftingSettings_OkThatTouchesNothing_LeavesPOLARANGExactlyAsItWas(double degrees)
        {
            var model = new MainViewModel();
            model.SetPolarAngle(degrees);

            Assert.True(model.CreateDraftingSettings(DraftingSettingsViewModel.PolarTrackingTab).Ok());

            // Degrees to radians and back does not come back for 30 (29.999999999999996): the stored degrees stand.
            Assert.Equal(degrees, model.Settings.PolarAngle);
        }

        // ----- An Attach scale that is no number is refused, not read as 1 -----

        private static CadDocument DocumentIn(DxfUnits units)
        {
            var database = new DxfDatabase("AC1032") { Insunits = units };
            return CadDocument.From(database, Path.Combine(Path.GetTempPath(), "p5-target.dxf"));
        }

        [Fact]
        public void AttachDialog_AScaleThatIsNoNumberIsRefusedInWords_AndNothingIsWritten()
        {
            var request = new CadAttachRequest(DocumentIn(DxfUnits.Millimeters), CadAttachKind.Xref)
            {
                Action = CadDialogAction.PickPoint,
            };
            var dialog = new AttachReferenceViewModel(request) { SpecifyPointOnScreen = false };
            dialog.SpecifyScaleOnScreen = false;
            dialog.X = "10";
            dialog.ScaleX = "2,5x";

            Assert.False(dialog.Close(CadDialogAction.Ok));
            Assert.Equal("Invalid scale factor. Please enter non-zero numbers.", dialog.Error);
            Assert.Equal(CadDialogAction.PickPoint, request.Action);
            Assert.Equal(0.0, request.Point.X, 12);
            Assert.Equal(1.0, request.Scale.X, 12);

            // A box left empty is no number either.
            dialog.ScaleX = string.Empty;
            Assert.False(dialog.Close(CadDialogAction.Ok));
            Assert.Equal("Invalid scale factor. Please enter non-zero numbers.", dialog.Error);

            // Typing a number takes the words away, and OK goes through.
            dialog.ScaleX = "2";
            Assert.Equal(string.Empty, dialog.Error);
            Assert.True(dialog.Close(CadDialogAction.Ok));
            Assert.Equal(2.0, request.Scale.X, 12);

            // Not uniform: a Y that is no number is refused the same way; Cancel is never refused.
            dialog.UniformScale = false;
            dialog.ScaleY = "abc";
            Assert.False(dialog.Close(CadDialogAction.Ok));
            Assert.Equal("Invalid scale factor. Please enter non-zero numbers.", dialog.Error);
            Assert.True(dialog.Close(CadDialogAction.Cancel));
        }

        // AutoCAD 2021's resources: the external reference dialog (acadres.dll) says "Invalid scale factor. Please enter non-zero
        // numbers."; the image dialog (acISMuiRes.dll) and the underlay dialogs (AcUnderlay.resources.dll) say "Invalid scale factor."
        [Theory]
        [InlineData(CadAttachKind.Image, "abc")]
        [InlineData(CadAttachKind.Image, "0")]
        [InlineData(CadAttachKind.Pdf, "abc")]
        [InlineData(CadAttachKind.Pdf, "0")]
        public void AttachDialog_ForAnImageOrAPdf_RefusesAScaleInTheShorterWordsOfItsOwnDialog(
            CadAttachKind kind,
            string scale
        )
        {
            var request = new CadAttachRequest(DocumentIn(DxfUnits.Millimeters), kind)
            {
                Action = CadDialogAction.PickPoint,
            };
            var dialog = new AttachReferenceViewModel(request) { SpecifyPointOnScreen = false };
            dialog.SpecifyScaleOnScreen = false;
            dialog.ScaleX = scale;

            Assert.False(dialog.Close(CadDialogAction.Ok));
            Assert.Equal("Invalid scale factor.", dialog.Error);
            Assert.Equal(CadDialogAction.PickPoint, request.Action);
        }

        [Fact]
        public void AttachDialog_APointOrAnAngleThatIsNoNumberIsRefusedInWords_AndNothingIsWritten()
        {
            var request = new CadAttachRequest(DocumentIn(DxfUnits.Millimeters), CadAttachKind.Xref)
            {
                Action = CadDialogAction.PickPoint,
            };
            var dialog = new AttachReferenceViewModel(request)
            {
                SpecifyPointOnScreen = false,
                SpecifyRotationOnScreen = false,
                SpecifyScaleOnScreen = false,
            };
            dialog.X = "10x";

            Assert.False(dialog.Close(CadDialogAction.Ok));
            Assert.Equal("Invalid insertion point.", dialog.Error);
            Assert.Equal(CadDialogAction.PickPoint, request.Action);
            Assert.Equal(0.0, request.Point.X, 12);

            dialog.X = "10";
            Assert.Equal(string.Empty, dialog.Error);
            dialog.Z = string.Empty;
            Assert.False(dialog.Close(CadDialogAction.Ok));
            Assert.Equal("Invalid insertion point.", dialog.Error);

            dialog.Z = "0";
            dialog.Angle = "abc";
            Assert.False(dialog.Close(CadDialogAction.Ok));
            Assert.Equal("Invalid rotation setting.", dialog.Error);
            Assert.Equal(CadDialogAction.PickPoint, request.Action);
            Assert.Equal(0.0, request.Rotation, 12);

            // Typing numbers takes the words away, and OK goes through; Cancel is never refused.
            dialog.Angle = "90";
            Assert.Equal(string.Empty, dialog.Error);
            Assert.True(dialog.Close(CadDialogAction.Ok));
            Assert.Equal(10.0, request.Point.X, 12);
            Assert.Equal(Math.PI / 2.0, request.Rotation, 12);

            dialog.Angle = "abc";
            Assert.True(dialog.Close(CadDialogAction.Cancel));
        }

        // ----- A sheet set operation on a row the file no longer has says so -----

        /// <summary>A drawing with one layout named Sheet, saved as a DWG, and its path.</summary>
        private string SheetDrawing(string name)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.Layouts.Single(l => l.LayoutName == "Layout1").LayoutName = "Sheet";
            string path = Path.Combine(_folder.FullPath, name);
            CadDocument.From(database, path).SaveAs(path);
            return path;
        }

        private string Dst => Path.Combine(_folder.FullPath, "Pair.dst");

        /// <summary>A set Pair with the sheets A-101 and A-102, each a layout of its own drawing, open in a palette whose publish is stubbed.</summary>
        private SheetSetManagerViewModel PairOpen(out MainViewModel model, List<CadPublishList> runs)
        {
            CadSheetSetFile file = CadSheetSetFile.Create(Dst, "Pair", null);
            file.Change(set =>
            {
                CadSheetSubset subset = set.NewSubset("Architectural", null, false);
                CadSheetSetSheet a = subset.ImportLayouts(SheetDrawing("a101.dwg"), new[] { "Sheet" }, false)[0];
                a.Number = "A-101";
                a.Title = "Ground";
                CadSheetSetSheet b = subset.ImportLayouts(SheetDrawing("a102.dwg"), new[] { "Sheet" }, false)[0];
                b.Number = "A-102";
                b.Title = "First";
            });
            model = new MainViewModel { IsFileListShown = true };
            model.RunSheetSetPublish = (list, printers) =>
            {
                runs.Add(list);
                return new CadPublishResult();
            };
            var palette = new SheetSetManagerViewModel(model);
            Assert.True(palette.OpenSet(Dst));
            return palette;
        }

        /// <summary>Another program takes the sheet A-102 out of the set's file; the palette's set reads the file again, its rows not yet.</summary>
        private void SheetTakenOutBehindThePalettesBack(SheetSetManagerViewModel palette)
        {
            CadSheetSetFile.Open(Dst).Change(set => set.Remove(set.AllSheets().Single(s => s.Number == "A-102")));
            File.SetLastWriteTimeUtc(Dst, DateTime.UtcNow.AddMinutes(1));
            palette.Current.ReloadIfChanged();
        }

        [Fact]
        public void PublishOfARowTheFileNoLongerHas_PublishesNothing_AndSaysTheRowIsGone_NotTheWholeSet()
        {
            var runs = new List<CadPublishList>();
            SheetSetManagerViewModel palette = PairOpen(out MainViewModel model, runs);
            SheetSetNodeViewModel row = palette.Rows.Single(r => r.Text == "A-102 - First");
            row.IsSelected = true;
            SheetTakenOutBehindThePalettesBack(palette);

            palette.PublishToPdf();

            Assert.Empty(runs);
            Assert.Contains(
                "The part A-102 - First is no longer in the sheet set: refresh the palette.",
                model.History
            );
        }

        [Fact]
        public void OpenSheetById_OfASheetTheTreeNoLongerHas_SaysSo()
        {
            SheetSetManagerViewModel palette = PairOpen(out MainViewModel model, new List<CadPublishList>());
            string id = palette.Rows.Single(r => r.Text == "A-102 - First").Id;
            CadSheetSetFile.Open(Dst).Change(set => set.Remove(set.AllSheets().Single(s => s.Number == "A-102")));
            File.SetLastWriteTimeUtc(Dst, DateTime.UtcNow.AddMinutes(1));
            palette.Refresh();

            Assert.False(palette.OpenSheetById(id));

            // The palette was just refreshed and the file has no such sheet either: no word about refreshing.
            Assert.Contains("The sheet is no longer in the sheet set.", model.History);
            Assert.DoesNotContain("The sheet is no longer in the sheet set: refresh the palette.", model.History);
        }

        // ----- The other tiles of model space wait for the edits to settle once a pass over them was slow -----

        [Fact]
        public void TheOtherTiles_AfterASlowPass_WaitForTheEditsToSettle_AndThenAreDrawnOnce()
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    var database = new DxfDatabase("AC1027");
                    database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
                    database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(300, 0, 0), GeoVector3.ZAxis, 25));
                    var model = new MainViewModel();
                    Assert.True(model.Open(_folder.Write("tiles.dxf", database)));
                    model.SetCanvasSize(400, 300);
                    model.Execute("-VPORTS");
                    model.Execute("3");
                    model.Execute("H");
                    var tilesView = new CadTilesView
                    {
                        // Any pass is slow, and the wait is short.
                        SlowAfter = TimeSpan.Zero,
                        SettleFor = TimeSpan.FromMilliseconds(80),
                    };
                    tilesView.Attach(model, new CanvasOptions());
                    tilesView.Measure(new Size(800, 600));
                    tilesView.Arrange(new Rect(0, 0, 800, 600));
                    var target = new RenderTargetBitmap(800, 600, 96, 96, PixelFormats.Pbgra32);
                    void Draw()
                    {
                        tilesView.Measure(new Size(800, 600));
                        tilesView.Arrange(new Rect(0, 0, 800, 600));
                        target.Render(tilesView);
                    }

                    Draw();
                    Assert.Equal(2, tilesView.PicturesMade);

                    // Three edits one after the other: the tiles are not drawn for any of them, they wait.
                    for (int edit = 0; edit < 3; edit++)
                    {
                        model.Execute("CIRCLE");
                        model.Execute((20 + edit * 30) + ",20");
                        model.Execute("10");
                        tilesView.RefreshIfChanged();
                        Assert.True(tilesView.IsWaiting);
                    }

                    Assert.Equal(2, tilesView.PicturesMade);

                    // Once the edits have settled the wait is over and the tiles are drawn, all three edits in one pass.
                    var frame = new DispatcherFrame();
                    var poll = new DispatcherTimer(
                        TimeSpan.FromMilliseconds(20),
                        DispatcherPriority.Normal,
                        (s, e) => frame.Continue = tilesView.IsWaiting,
                        Dispatcher.CurrentDispatcher
                    );
                    var giveUp = DateTime.UtcNow.AddSeconds(10);
                    poll.Tick += (s, e) => frame.Continue &= DateTime.UtcNow < giveUp;
                    Dispatcher.PushFrame(frame);
                    poll.Stop();

                    Assert.False(tilesView.IsWaiting);
                    Draw();
                    Assert.Equal(4, tilesView.PicturesMade);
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
