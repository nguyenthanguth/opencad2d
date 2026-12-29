using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The style forms of C10 with no window: the Text Style dialog, the Dimension Style Manager with its New, Modify,
    /// Override and Compare dialogs, the style boxes of the ribbon, and STYLE and DIMSTYLE asking the window.
    /// </summary>
    public sealed class StyleDialogsTests
    {
        [Fact]
        public void TheTextStyleDialog_ListsTheStyles_AndApplyWritesAChangeAsOneUndoStep()
        {
            MainViewModel model = Opened(out CadDocument document);
            string before = document.Database.ToText();
            TextStyleViewModel dialog = model.CreateTextStyle();

            Assert.Equal(new[] { "Standard" }, dialog.Styles.Select(s => s.Name));
            Assert.Equal("Current text style:  Standard", dialog.CurrentStyleText);
            Assert.False(dialog.IsDirty);
            Assert.False(dialog.ApplyCommand.CanExecute(null));

            dialog.WidthFactor = "0.75";
            dialog.ObliqueAngle = "15";
            dialog.Backwards = true;
            dialog.UpsideDown = true;

            Assert.True(dialog.IsDirty);
            Assert.True(dialog.Apply());
            Assert.False(dialog.IsDirty);
            DxfTextStyleTableRecord standard = document.Database.TextStyleTable["Standard"];
            Assert.Equal(0.75, standard.XScale, 12);
            Assert.Equal(15.0, standard.ObliquingAngle * 180.0 / Math.PI, 9);
            Assert.Equal(6, standard.FlagBits);

            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void NewOffersStyle1_RefusesATakenName_AndDeleteRefusesAStyleInUse()
        {
            MainViewModel model = Opened(out CadDocument document);
            TextStyleViewModel dialog = model.CreateTextStyle();
            var offered = new List<string>();
            dialog.AskName = (title, name) =>
            {
                offered.Add(name);
                return name;
            };

            dialog.NewCommand.Execute(null);
            Assert.False(dialog.New("STYLE1"));

            Assert.Equal(new[] { "style1" }, offered);
            Assert.Equal("Text style \"STYLE1\" already exists.", dialog.Notice);
            Assert.Equal(new[] { "Standard", "style1" }, dialog.Styles.Select(s => s.Name));
            Assert.Equal("style1", dialog.SelectedStyle.Name);

            Assert.True(dialog.SetCurrent());
            model.Execute("DT");
            model.Execute("0,0");
            model.Execute("2.5");
            model.Execute("0");
            model.Execute("PLATE");
            model.Execute(string.Empty);
            Assert.True(CadTextStyleEditor.SetCurrent(document, "Standard").Succeeded);
            dialog = model.CreateTextStyle();
            dialog.SelectedStyle = dialog.Styles.Single(s => s.Name == "style1");

            Assert.False(dialog.Delete());
            Assert.Equal("Style \"style1\" is in use by 1 text, and cannot be deleted.", dialog.Notice);
            dialog.Filter = TextStyleViewModel.StylesInUse;
            Assert.Equal(new[] { "Standard", "style1" }, dialog.Styles.Select(s => s.Name));
        }

        [Fact]
        public void AChangeNotApplied_IsAskedAbout_YesAppliesIt_NoDropsIt_CancelStays()
        {
            MainViewModel model = Opened(out CadDocument document);
            Assert.True(CadTextStyleEditor.Add(document, "OC_NOTES", "Standard").Succeeded);
            TextStyleViewModel dialog = model.CreateTextStyle();
            dialog.SelectedStyle = dialog.Styles.Single(s => s.Name == "Standard");
            bool? answer = null;
            var asked = new List<string>();
            dialog.AskSave = question =>
            {
                asked.Add(question);
                return answer;
            };

            dialog.Height = "3.5";
            dialog.SelectedStyle = dialog.Styles.Single(s => s.Name == "OC_NOTES");
            Assert.Equal("Standard", dialog.SelectedStyle.Name);
            Assert.False(dialog.Close());

            answer = false;
            dialog.SelectedStyle = dialog.Styles.Single(s => s.Name == "OC_NOTES");
            Assert.Equal("OC_NOTES", dialog.SelectedStyle.Name);
            Assert.Equal(0.0, document.Database.TextStyleTable["Standard"].TextSize);

            answer = true;
            dialog.Height = "5";
            bool closed = false;
            dialog.CloseRequested += (s, ok) => closed = true;
            Assert.True(dialog.Close());

            Assert.True(closed);
            Assert.Equal(5.0, document.Database.TextStyleTable["OC_NOTES"].TextSize);
            Assert.Equal(4, asked.Count);
            Assert.Equal("The current style has been modified.\nDo you want to save your changes?", asked[0]);
        }

        [Fact]
        public void ATrueTypeFontChosen_IsWrittenWithItsFileAndBoldItalic_AndVerticalIsNotOffered()
        {
            MainViewModel model = Opened(out CadDocument document);
            TextStyleViewModel dialog = model.CreateTextStyle();
            Assert.Contains(dialog.FontNames, f => f.IsTrueType && f.Name == "Arial");

            dialog.FontName = "Arial";
            dialog.FontStyle = "Bold Italic";

            Assert.True(dialog.IsTrueType);
            Assert.False(dialog.IsVerticalEnabled);
            Assert.True(dialog.Apply());
            DxfTextStyleTableRecord standard = document.Database.TextStyleTable["Standard"];
            Assert.Equal(CadTrueTypeFonts.FileOf("Arial"), standard.FileName);
            Assert.Equal(new DxfFontDescriptor("Arial", true, true, 0, 34), standard.Font);
            Assert.Contains("1000\nArial\n1071\n50331682\n", document.Database.ToText(), StringComparison.Ordinal);
        }

        [Fact]
        public void TheManager_MakesANewStyleThroughItsDialog_ModifiesIt_AndComparesItWithItsStart()
        {
            MainViewModel model = Opened(out CadDocument document);
            DimStyleManagerViewModel manager = model.CreateDimStyleManager();
            string start = manager.SelectedStyle.Name;
            manager.AskName = ask =>
            {
                Assert.Equal("Copy of " + start, ask.Name);
                Assert.True(ask.AsksStartWith);
                ask.Name = "OC_25";
                return ask.Ok() ? ask.Name : null;
            };
            manager.ShowEditor = editor =>
            {
                Assert.Equal("New dimension style: OC_25", editor.Title);
                editor.Tab = "Symbols and arrows";
                editor.Fields.Single(f => f.Label == "First").SelectedChoice = editor
                    .Fields.Single(f => f.Label == "First")
                    .Choices.Single(c => c.Label == "Architectural tick");
                editor.Fields.Single(f => f.Label == "Arrow size").Text = "3";
                editor.Tab = "Primary units";
                editor.Fields.Single(f => f.Label == "Precision" && f.Variable == "DIMDEC").SelectedChoice = editor
                    .Fields.Single(f => f.Variable == "DIMDEC")
                    .Choices[1];
                return editor.Ok();
            };

            manager.NewCommand.Execute(null);

            Assert.Equal("OC_25", manager.SelectedStyle.Name);
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["OC_25"];
            Assert.Equal("_ArchTick", style.Dimblk.Name);
            Assert.Equal(3.0, style.Dimasz);
            Assert.Equal(1, style.Dimdec);
            DimStyleCompareViewModel compare = manager.CreateCompare();
            compare.Second = start;
            Assert.Equal(new[] { "DIMASZ", "DIMBLK", "DIMBLK1", "DIMBLK2", "DIMDEC" }, compare.Rows.Select(r => r[0]));
            Assert.Equal("Found 5 differences:", compare.Summary);

            DimStyleEditViewModel modify = manager.CreateModify();
            modify.Tab = "Text";
            modify.Fields.Single(f => f.Label == "Draw frame around text").IsChecked = true;
            Assert.True(modify.Ok());
            Assert.True(document.Database.DimStyleTable["OC_25"].Dimgap < 0.0);
        }

        [Fact]
        public void AStyleNamedGhModel_IsAnyOtherStyle_AndOverrideWritesIntoTheDimensionsSelected()
        {
            MainViewModel model = Opened(out CadDocument document);
            string start = CadDimStyleEditor.Current(document.Database);
            Assert.True(CadDimStyleEditor.Add(document, "OC_MODEL_10", start, null).Succeeded);
            model.Execute("DLI");
            model.Execute("0,0");
            model.Execute("300,0");
            model.Execute("150,-30");
            string handle = document.Database.ModelSpace.OfType<DxfRotatedDimension>().Single().Handle;
            DimStyleManagerViewModel manager = model.CreateDimStyleManager();

            manager.SelectedStyle = manager.Styles.Single(s => s.Name == "OC_MODEL_10");
            Assert.False(manager.HasNotice);
            Assert.Equal(string.Empty, manager.Notice);
            Assert.StartsWith(
                "The preview redraws as a value changes.",
                manager.CreateModify().Notice,
                StringComparison.Ordinal
            );

            DimStyleEditViewModel nothingSelected = manager.CreateOverride();
            Assert.StartsWith(
                "OK sets the changes as overrides of the current style",
                nothingSelected.Notice,
                StringComparison.Ordinal
            );
            document.Selection.Add(new[] { handle });
            DimStyleEditViewModel editor = manager.CreateOverride();
            Assert.Equal("Override current style: " + start, editor.Title);
            editor.Tab = "Symbols and arrows";
            editor.Fields.Single(f => f.Label == "Arrow size").Text = "6";
            Assert.True(editor.Ok());

            Assert.Equal(6.0, ((DxfRotatedDimension)document.FindEntity(handle)).Dimasz);
            Assert.NotEqual(6.0, document.Database.DimStyleTable[start].Dimasz);
        }

        [Fact]
        public void TheStyleBoxes_ShowAndSetTheCurrentStyles_TheirLastItemAsksForTheDialog()
        {
            MainViewModel model = Opened(out CadDocument document);
            Assert.True(CadTextStyleEditor.Add(document, "OC_NOTES", "Standard").Succeeded);
            var asked = new List<string>();
            model.StyleDialogRequested += (s, name) => asked.Add(name);

            Assert.Equal(new[] { "Standard", "OC_NOTES", MainViewModel.ManageTextStyles }, model.TextStyleNames);
            model.CurrentTextStyle = "OC_NOTES";
            Assert.Equal("OC_NOTES", document.Database.Textstyle);
            model.CurrentTextStyle = MainViewModel.ManageTextStyles;
            Assert.Equal("OC_NOTES", model.CurrentTextStyle);
            model.CurrentDimStyle = MainViewModel.ManageDimensionStyles;
            model.TextHeight = "3.5";
            Assert.Equal(3.5, document.Database.Textsize, 6);
            model.TextHeight = "-1";
            Assert.Equal(3.5, document.Database.Textsize, 6);

            model.Execute("ST");
            model.Execute("DDIM");

            Assert.Equal(new[] { "STYLE", "DIMSTYLE", "STYLE", "DIMSTYLE" }, asked);

            // The ST and DDIM only asked for their dialogs: two steps of no edits (AutoCAD 2021 makes one of every command), taken back
            // first. The height box set TEXTSIZE, the last step of the drawing that edits; the style came before it.
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.Equal(3.5, document.Database.Textsize, 6);
            Assert.True(document.Undo());
            Assert.Equal(2.5, document.Database.Textsize, 6);
            Assert.Equal("OC_NOTES", model.CurrentTextStyle);
            Assert.True(document.Undo());
            Assert.Equal("Standard", model.CurrentTextStyle);
        }

        [Fact]
        public void ThePreviews_AreDrawn()
        {
            MainViewModel model = Opened(out _);

            Assert.NotNull(model.CreateTextStyle().Preview);
            Assert.NotNull(model.CreateDimStyleManager().Preview);
        }

        [Fact]
        public void TheTextHeightBox_SetsTextsizeOfTheDrawing_OneUndoStepAndTheBoxFollowsIt()
        {
            MainViewModel model = Opened(out CadDocument document);
            double start = document.Database.Textsize;
            Assert.Equal(2.5, start, 6);

            model.TextHeight = "25";

            // The drawing holds it (and so does the file saved), TEXT offers it, and one step of undo takes it back.
            Assert.Equal(25.0, document.Database.Textsize, 6);
            Assert.Equal("25", model.TextHeight);
            Assert.True(document.Undo());
            Assert.Equal(start, document.Database.Textsize, 6);
            Assert.Equal("2.5", model.TextHeight);
            Assert.True(document.Redo());
            Assert.Equal("25", model.TextHeight);

            // A height not above nought, or not a number, changes nothing.
            model.TextHeight = "0";
            model.TextHeight = "abc";
            Assert.Equal(25.0, document.Database.Textsize, 6);
            Assert.Equal("25", model.TextHeight);
        }

        [Fact]
        public void TheTextHeightBox_FollowsTextsizeTyped_AndUndone_AndEachDrawingKeepsItsOwn()
        {
            MainViewModel model = Opened(out CadDocument first);
            model.Execute("TEXTSIZE");
            model.Execute("40");
            Assert.Equal("40", model.TextHeight);
            Assert.True(first.Undo());
            Assert.Equal("2.5", model.TextHeight);

            model.TextHeight = "7";
            var second = CadDocument.From(new DxfDatabase("AC1027"), "second.dxf");
            model.OpenDocument(second);
            Assert.Equal("2.5", model.TextHeight);
            model.TextHeight = "12";
            Assert.Equal(12.0, second.Database.Textsize, 6);

            model.Activate(model.FileRows.Single(r => r.Label == "styles.dxf"));
            Assert.Equal("7", model.TextHeight);
            Assert.Equal(7.0, first.Database.Textsize, 6);
            model.Activate(model.FileRows.Single(r => r.Label == "second.dxf"));
            Assert.Equal("12", model.TextHeight);
        }

        [Fact]
        public void TheTextHeightBox_ShowsTheDrawingsHeightOnOpen_AndEnterOnAnUnchangedBoxWritesNothing()
        {
            var database = new DxfDatabase("AC1027") { Textsize = 2.55555 };
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(database, "height.dxf"));

            // The box shows 4 places; the same words given back are no change, so the height is not rounded to them.
            Assert.Equal("2.5556", model.TextHeight);
            model.TextHeight = model.TextHeight;

            Assert.Equal(2.55555, model.Document.Database.Textsize, 9);
            Assert.False(model.Document.CanUndo);
        }

        [Fact]
        public void TheTextHeightBox_ChangesNothingWhileACommandRuns_SoItJoinsNoUndoGroup()
        {
            MainViewModel model = Opened(out CadDocument document);
            double start = document.Database.Textsize;

            model.Execute("LINE");
            model.TextHeight = "9";

            Assert.Equal(start, document.Database.Textsize, 9);
            Assert.False(document.CanUndo);
            Assert.Equal(start.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture), model.TextHeight);
            model.Escape();

            model.TextHeight = "9";
            Assert.Equal(9.0, document.Database.Textsize, 9);
        }

        [Fact]
        public void TextStyleDialogModel_HeaderlessStandard_SkipsTextstyleSetterWhenAlreadyCurrent()
        {
            const string dxf =
                "0\nSECTION\n2\nTABLES\n"
                + "0\nTABLE\n2\nLTYPE\n70\n1\n0\nLTYPE\n2\nCONTINUOUS\n70\n0\n3\nSolid line\n72\n65\n73\n0\n40\n0\n0\nENDTAB\n"
                + "0\nTABLE\n2\nLAYER\n70\n1\n0\nLAYER\n2\n0\n70\n0\n62\n7\n6\nCONTINUOUS\n0\nENDTAB\n"
                + "0\nTABLE\n2\nSTYLE\n70\n1\n0\nSTYLE\n2\nSTANDARD\n70\n0\n40\n0\n41\n1\n50\n0\n71\n0\n42\n2.5\n3\ntxt\n4\n\n0\nENDTAB\n"
                + "0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n";
            CadDocument document = CadDocument.From(DxfDatabase.Parse(dxf), "headerless.dxf");
            string before = document.Database.ToText();

            var dialog = new TextStyleViewModel(document);
            Assert.Equal("Current text style:  STANDARD", dialog.CurrentStyleText);
            Assert.True(dialog.SetCurrent());
            Assert.False(document.CanUndo);
            Assert.Equal(before, document.Database.ToText());
        }

        private static MainViewModel Opened(out CadDocument document)
        {
            var model = new MainViewModel { IsFileListShown = true };
            document = CadDocument.From(new DxfDatabase("AC1027"), "styles.dxf");
            model.OpenDocument(document);
            return model;
        }
    }
}
