using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Review R10, the view models of the dialogs: a number a box shows rounded is still the exact one until it is edited (the
    /// PDF and xref Attach dialogs, BLOCK and WBLOCK), a scale of 0 is refused, Find and Replace does not act on an old result,
    /// Global settings keeps what was recorded while it was open, and the sheet set dialogs refuse in words.
    /// </summary>
    public sealed class ReviewR10WpfTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private static CadDocument DocumentIn(DxfUnits units)
        {
            var database = new DxfDatabase("AC1032") { Insunits = units };
            return CadDocument.From(database, Path.Combine(Path.GetTempPath(), "r10-target.dxf"));
        }

        [Fact]
        public void PdfAttach_TheUnitBoxKeepsTheFactorUnderOne_NotRoundedToTwoPlaces()
        {
            var request = new CadAttachRequest(DocumentIn(DxfUnits.Meters), CadAttachKind.Pdf);
            var dialog = new AttachReferenceViewModel(request) { SpecifyPointOnScreen = false };
            dialog.SpecifyScaleOnScreen = false;

            // Millimetres in a drawing of metres: 0.001, which two places show as 0.00 and read back as the fallback, 1.
            dialog.SelectedUnit = "Millimeter";
            Assert.Equal("0.001", dialog.ScaleX);
            Assert.True(dialog.Close(CadDialogAction.Ok));
            Assert.Equal(0.001, request.Scale.X, 12);
            Assert.Equal(0.001, request.Scale.Z, 12);

            // Inches in the same drawing: 0.0254, not 0.03.
            dialog.SelectedUnit = "Inch";
            Assert.Equal("0.0254", dialog.ScaleX);
            Assert.True(dialog.Close(CadDialogAction.Ok));
            Assert.Equal(0.0254, request.Scale.X, 12);

            // Feet and inches: 1/12 is kept whole although the box shows four places.
            request = new CadAttachRequest(DocumentIn(DxfUnits.Feet), CadAttachKind.Pdf);
            dialog = new AttachReferenceViewModel(request) { SpecifyPointOnScreen = false };
            dialog.SpecifyScaleOnScreen = false;
            dialog.SelectedUnit = "Inch";
            Assert.True(dialog.Close(CadDialogAction.Ok));
            Assert.Equal(1.0 / 12.0, request.Scale.X, 12);

            // A number typed over it is read as typed.
            dialog.ScaleX = "0.5";
            Assert.True(dialog.Close(CadDialogAction.Ok));
            Assert.Equal(0.5, request.Scale.X, 12);
        }

        [Fact]
        public void XrefAttach_APointOrScaleOfTheRequestIsKeptWhole_UntilTheBoxIsEdited()
        {
            var request = new CadAttachRequest(DocumentIn(DxfUnits.Millimeters), CadAttachKind.Xref)
            {
                Point = new GeoPoint3(1234.5678, 987.6543, 0.0),
                Scale = new GeoVector3(0.001, 0.001, 0.001),
            };
            var dialog = new AttachReferenceViewModel(request);

            Assert.Equal("1234.57", dialog.X);
            Assert.True(dialog.Close(CadDialogAction.Ok));
            Assert.Equal(1234.5678, request.Point.X, 12);
            Assert.Equal(987.6543, request.Point.Y, 12);
            Assert.Equal(0.001, request.Scale.X, 12);

            dialog.X = "5";
            Assert.True(dialog.Close(CadDialogAction.Ok));
            Assert.Equal(5.0, request.Point.X, 12);
            Assert.Equal(987.6543, request.Point.Y, 12);
        }

        [Fact]
        public void AttachDialog_AScaleTypedAsZeroIsRefusedWithAutoCadsWords_AndNothingIsWritten()
        {
            var request = new CadAttachRequest(DocumentIn(DxfUnits.Millimeters), CadAttachKind.Xref)
            {
                Action = CadDialogAction.PickPoint,
            };
            var dialog = new AttachReferenceViewModel(request) { SpecifyPointOnScreen = false };
            dialog.SpecifyScaleOnScreen = false;
            dialog.X = "10";
            dialog.ScaleX = "0";

            Assert.False(dialog.Close(CadDialogAction.Ok));
            Assert.Equal("Invalid scale factor. Please enter non-zero numbers.", dialog.Error);
            Assert.Equal(CadDialogAction.PickPoint, request.Action);
            Assert.Equal(0.0, request.Point.X, 12);
            Assert.Equal(1.0, request.Scale.X, 12);

            // Typing a number takes the words away, and OK goes through.
            dialog.ScaleX = "2";
            Assert.Equal(string.Empty, dialog.Error);
            Assert.True(dialog.Close(CadDialogAction.Ok));
            Assert.Equal(CadDialogAction.Ok, request.Action);
            Assert.Equal(2.0, request.Scale.X, 12);
            Assert.Equal(10.0, request.Point.X, 12);

            // Not uniform: a zero along Y is refused the same way.
            dialog.UniformScale = false;
            dialog.ScaleY = "0";
            Assert.False(dialog.Close(CadDialogAction.Ok));
            Assert.Equal("Invalid scale factor. Please enter non-zero numbers.", dialog.Error);

            // Cancel is never refused.
            Assert.True(dialog.Close(CadDialogAction.Cancel));
            Assert.Equal(CadDialogAction.Cancel, request.Action);
        }

        [Fact]
        public void BlockAndWblock_AKeptBasePointIsNotRoundedToTwoPlaces_UntilTheBoxIsEdited()
        {
            CadDocument document = DocumentIn(DxfUnits.Meters);
            var point = new GeoPoint3(1234.5678, 987.6543, 0.0);

            var block = new BlockDefinitionViewModel(new CadBlockDefinitionRequest(document) { BasePoint = point });
            Assert.Equal("1234.57", block.BaseX);
            block.Name = "P";
            block.Close(CadDialogAction.Ok);
            Assert.Equal(1234.5678, block.Request.BasePoint.X, 12);
            Assert.Equal(987.6543, block.Request.BasePoint.Y, 12);

            block.BaseY = "3";
            block.Close(CadDialogAction.Ok);
            Assert.Equal(1234.5678, block.Request.BasePoint.X, 12);
            Assert.Equal(3.0, block.Request.BasePoint.Y, 12);

            var write = new WriteBlockViewModel(new CadWriteBlockRequest(document) { BasePoint = point });
            write.Close(CadDialogAction.Ok);
            Assert.Equal(1234.5678, write.Request.BasePoint.X, 12);
            Assert.Equal(987.6543, write.Request.BasePoint.Y, 12);

            write.BaseX = "7";
            write.Close(CadDialogAction.Ok);
            Assert.Equal(7.0, write.Request.BasePoint.X, 12);
            Assert.Equal(987.6543, write.Request.BasePoint.Y, 12);
        }

        [Fact]
        public void Block_APickedPointShownAgainAndThenOk_MakesTheBlockAtThePointPicked()
        {
            var database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(1234.5678, 987.6543, 0), new GeoPoint3(1300, 1000, 0))
            );
            var model = new MainViewModel();
            Assert.True(model.Open(_folder.WriteText("pick.dxf", database.ToText())));
            int shown = 0;
            model.ShowBlockDefinition = dialog =>
            {
                shown++;
                dialog.Name = "P";
                dialog.Close(shown == 1 ? CadDialogAction.PickPoint : CadDialogAction.Ok);
                return true;
            };

            model.Execute("SELECTALL");
            model.Execute("B");
            model.Execute("1234.5678,987.6543");

            Assert.Equal(2, shown);

            // The point picked is the base point: the block holds the line from nought, as AutoCAD stores it, and the INSERT
            // that replaces the line stands at the point picked.
            DxfBlockTableRecord block = model.Document.Database.BlockTable["P"];
            Assert.Equal(0.0, block.Origin.X, 9);
            Assert.Equal(0.0, block.Origin.Y, 9);
            DxfLine line = Assert.Single(block.OfType<DxfLine>());
            Assert.Equal(0.0, line.StartPoint.X, 9);
            Assert.Equal(0.0, line.StartPoint.Y, 9);
            Assert.Equal(1300 - 1234.5678, line.EndPoint.X, 9);
            DxfBlockReference insert = Assert.Single(model.Document.ModelSpace.Block.OfType<DxfBlockReference>());
            Assert.Equal(1234.5678, insert.Position.X, 9);
            Assert.Equal(987.6543, insert.Position.Y, 9);
        }

        private FindReplaceViewModel Finding(out CadDocument document, params string[] texts)
        {
            var database = CadTemplate.CreateMetric();
            double y = 0.0;

            foreach (string text in texts)
            {
                database.ModelSpace.AppendEntity(
                    new DxfMText
                    {
                        Contents = text,
                        Location = new GeoPoint3(0, y, 0),
                        TextHeight = 2.5,
                    }
                );
                y += 10.0;
            }

            document = CadDocument.From(database, Path.Combine(_folder.FullPath, "find.dxf"));
            return new FindReplaceViewModel(document, null, null, null);
        }

        [Fact]
        public void FindAndReplace_ChangingFindWhatClearsTheResultHighlighted_SoReplaceActsOnTheNewMatch()
        {
            FindReplaceViewModel find = Finding(out CadDocument document, "A1 B2", "C3");
            find.FindWhat = "A1";
            Assert.True(find.FindNext());
            Assert.NotNull(find.Current);

            find.FindWhat = "C3";
            Assert.Null(find.Current);
            find.ReplaceWith = "ZZ";
            Assert.True(find.Replace().Succeeded);

            string[] texts = document.ModelSpace.Block.OfType<DxfMText>().Select(t => t.Contents).ToArray();
            Assert.Equal(new[] { "A1 B2", "ZZ" }, texts);
        }

        [Fact]
        public void FindAndReplace_ReplaceWithNoMatchForTheNewText_RecordsNoStepAndLeavesTheDrawingUnmodified()
        {
            FindReplaceViewModel find = Finding(out CadDocument document, "A1 B2", "C3");
            find.FindWhat = "A1";
            Assert.True(find.FindNext());

            find.FindWhat = "nothing here";
            find.ReplaceWith = "ZZ";

            Assert.Null(find.Replace());
            Assert.False(document.IsModified);
            Assert.NotEqual("FIND", document.NextUndo?.Name);
            Assert.Equal(new[] { "A1 B2", "C3" }, document.ModelSpace.Block.OfType<DxfMText>().Select(t => t.Contents));
        }

        [Fact]
        public void GlobalSettings_OkKeepsTheRecordsAndPluginValuesMadeWhileTheDialogWasOpen()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            var model = new MainViewModel { SettingsPath = path };
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings();

            // What a Remote or MCP request records while the dialog is open.
            string opened = Path.Combine(_folder.FullPath, "a.dxf");
            model.Settings.NoteFileOpened(opened, new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc));
            model.Settings.CountCommandUse("LINE");
            model.Settings.PluginSettings.Add("Circles/textHeight=3");

            dialog.Row("Appearance", "Pickbox").Value = "8";
            Assert.True(dialog.Ok());

            Assert.Equal(8, model.Settings.PickboxPixels);
            Assert.Contains(model.Settings.RecentFiles, f => f.Path == opened);
            Assert.Equal(1, model.Settings.CommandUses["LINE"]);
            Assert.Equal(new[] { "Circles/textHeight=3" }, model.Settings.PluginSettings);

            GlobalSettings saved = GlobalSettings.Load(path);
            Assert.Contains(saved.RecentFiles, f => f.Path == opened);
            Assert.Equal(new[] { "Circles/textHeight=3" }, saved.PluginSettings);
        }

        [Fact]
        public void SheetProperties_ASheetTakenOutOfTheSetMeanwhile_IsRefusedInWords_NotAnException()
        {
            using (var kit = new SheetSetDialogKit())
            {
                CadSheetSetFile file = kit.Make();
                var dialog = new SheetSetSheetPropertiesViewModel(file, kit.Sheet("A-102"));
                CadSheetSetFile other = kit.Reopen();
                other.Change(set => set.Remove(set.AllSheets().Single(s => s.Number == "A-102")));

                dialog.Row("Description").Text = "Plan at first floor";

                Assert.False(dialog.Apply());
                Assert.Equal("The sheet is no longer in the sheet set.", dialog.Error);
            }
        }

        [Fact]
        public void SheetSetDialog_AFileThatCannotBeReadAgain_OpensOverTheSetAsLastRead_WithANotice()
        {
            using (var kit = new SheetSetDialogKit())
            {
                CadSheetSetFile file = kit.Make();
                CadSheetSetSheet sheet = kit.Sheet("A-101");
                File.WriteAllText(
                    kit.Dst,
                    "this is not a sheet set data file, and it is longer than the one it replaced"
                );

                var dialog = new SheetSetSheetPropertiesViewModel(file, sheet);

                Assert.True(dialog.HasNotice);
                Assert.StartsWith("The sheet set file could not be read again", dialog.Notice);
                Assert.Equal("A-101", dialog.Row("Number").Text);
            }
        }

        [Fact]
        public void SheetSetDialog_TheNoticeOfAFileNotReadAgain_StaysWhereADialogSetsItsOwn()
        {
            using (var kit = new SheetSetDialogKit())
            {
                CadSheetSetFile file = kit.Make();
                CadSheetSetSheet sheet = kit.Sheet("A-101");
                File.WriteAllText(
                    kit.Dst,
                    "this is not a sheet set data file, and it is longer than the one it replaced"
                );

                var dialog = new SheetSetRenameViewModel(file, sheet);
                dialog.LayoutName = "Another name";

                Assert.True(dialog.HasNotice);
                Assert.StartsWith("The sheet set file could not be read again", dialog.Notice);
            }
        }

        [Fact]
        public void FindAndReplace_ARowClickedAfterFindWhatChanged_IsOfTheOldSearch_SoReplaceSearchesAgain()
        {
            FindReplaceViewModel find = Finding(out CadDocument document, "A1 B2", "C3");
            find.FindWhat = "A1";
            Assert.True(find.FindNext());
            FindResultRowViewModel old = find.Current;

            find.FindWhat = "C3";
            Assert.Empty(find.Results);
            find.Current = old;
            find.ReplaceWith = "ZZ";
            Assert.True(find.Replace().Succeeded);

            Assert.Equal(new[] { "A1 B2", "ZZ" }, document.ModelSpace.Block.OfType<DxfMText>().Select(t => t.Contents));
        }

        [Fact]
        public void AttachDialog_AScaleTypedAsZeroWithTheScaleAskedOnScreen_IsOneAlongEveryAxis_AsBefore()
        {
            var request = new CadAttachRequest(DocumentIn(DxfUnits.Millimeters), CadAttachKind.Xref)
            {
                SpecifyScaleOnScreen = true,
                UniformScale = false,
            };
            var dialog = new AttachReferenceViewModel(request);
            dialog.ScaleX = "0";
            dialog.ScaleY = "0";
            dialog.ScaleZ = "abc";

            Assert.True(dialog.Close(CadDialogAction.Ok));
            Assert.Equal(new GeoVector3(1, 1, 1), request.Scale);
        }
    }
}
