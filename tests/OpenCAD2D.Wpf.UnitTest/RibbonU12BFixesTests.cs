using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonTabHarness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for the U12-B ribbon fixes: separate gallery state with the hidden tab's gallery unloaded (U12-02),
    /// distinct labels/icons and DWG wording on Insert › Reference › Attach (U12-11), Home › Block › Attribute Display
    /// matching Insert's state-following split (U12-09), Quick Calculator, Tool Palettes and Design Center toggles reflecting
    /// their palettes' open state (U12-10 and U4 L2), and Paste to Original Coordinates greyed when clipboard objects came
    /// from the same drawing (U12-12).
    /// </summary>
    public sealed class RibbonU12BFixesTests
    {
        [Fact]
        public void InsertGalleryPopups_KeepOnlyActiveTabsPopupLoaded_AndDoNotShareOpenFlag()
        {
            OnTab(
                m => m.InsertTab,
                Full,
                (model, workspace, strip) =>
                {
                    var insert = (InsertRibbonViewModel)model.InsertTab.TabContent;

                    // While Insert is selected, Home's gallery popup must not be loaded in the visual tree.
                    List<Popup> popupsOnInsert = Descendants(workspace)
                        .OfType<Popup>()
                        .Where(p => p.Name != "PART_Popup" && ReferenceEquals(p.DataContext, insert))
                        .ToList();
                    Assert.Single(popupsOnInsert);
                    Assert.Equal(
                        "IsGalleryOpen",
                        BindingOperations.GetBinding(popupsOnInsert[0], Popup.IsOpenProperty)?.Path.Path
                    );

                    insert.IsGalleryOpen = true;
                    Pump(workspace);

                    RibbonStrip homeStrip = StripOf(workspace, model);
                    List<Popup> homePopupsWhileHidden = Descendants(homeStrip)
                        .OfType<Popup>()
                        .Where(p => p.Name != "PART_Popup" && ReferenceEquals(p.DataContext, insert))
                        .ToList();
                    Assert.Empty(homePopupsWhileHidden);

                    // Switching to Home closes Insert's gallery and loads only Home's own popup with its own flag.
                    model.SelectedTab = null;
                    Layout(workspace, 3200);
                    Pump(workspace);

                    Assert.False(insert.IsGalleryOpen);

                    List<Popup> popupsOnHome = Descendants(workspace)
                        .OfType<Popup>()
                        .Where(p => p.Name != "PART_Popup" && ReferenceEquals(p.DataContext, insert))
                        .ToList();
                    Assert.Single(popupsOnHome);
                    Assert.Equal(
                        "IsHomeGalleryOpen",
                        BindingOperations.GetBinding(popupsOnHome[0], Popup.IsOpenProperty)?.Path.Path
                    );

                    ButtonBase homeInsert = BodyControls(Panel(homeStrip, "Block")).OfType<ButtonBase>().First();
                    ButtonBase homeArrow = SplitArrowOf(homeInsert);
                    Assert.Same(insert.OpenHomeGalleryCommand, homeArrow.Command);
                    homeArrow.Command.Execute(null);
                    Pump(workspace);

                    Assert.True(insert.IsHomeGalleryOpen);
                    Assert.False(insert.IsGalleryOpen);

                    // Opening the Insert gallery closes the Home gallery, and inserting a block closes both.
                    insert.IsGalleryOpen = true;
                    Assert.False(insert.IsHomeGalleryOpen);
                    insert.IsHomeGalleryOpen = true;
                    Assert.False(insert.IsGalleryOpen);
                    insert.InsertBlockCommand.Execute(null);
                    Assert.False(insert.IsHomeGalleryOpen);
                    Assert.False(insert.IsGalleryOpen);
                }
            );
        }

        [Fact]
        public void InsertReferenceAttachSplit_GivesEachItemItsOwnLabelAndIcon_AndXattachSaysDwg()
        {
            OnTab(
                m => m.InsertTab,
                Full,
                (model, workspace, strip) =>
                {
                    RibbonPanel reference = Panel(strip, "Reference");
                    ButtonBase attach = BodyControls(reference).OfType<ButtonBase>().First();
                    List<MenuItem> items = MenuOf(SplitArrowOf(attach));

                    Assert.Equal(new[] { "Attach DWG", "Attach Image", "Attach PDF" }, items.Select(Norm));
                    Assert.Equal(
                        new[] { "XATTACH", "IMAGEATTACH", "PDFATTACH" },
                        items.Select(i => (string)i.CommandParameter)
                    );
                    Assert.Contains("DWG", Assert.IsType<string>(attach.ToolTip), StringComparison.Ordinal);
                    Assert.Contains("DWG", Assert.IsType<string>(items[0].ToolTip), StringComparison.Ordinal);

                    // Every Attach choice has its own icon resource.
                    Assert.All(items, i => Assert.IsType<RibbonIcon>(i.Tag));
                    Assert.Equal(3, items.Select(i => i.Tag).Distinct().Count());

                    // Picking Attach Image updates both the top button's label and its icon.
                    object dwgIcon = attach.Tag;
                    Pick(items[1]);
                    model.Escape();
                    Assert.Equal("IMAGEATTACH", attach.CommandParameter);
                    Assert.Equal("Attach\nImage", attach.Content);
                    Assert.NotSame(dwgIcon, attach.Tag);
                    Assert.Same(items[1].Tag, attach.Tag);

                    // Picking Attach PDF updates to its own label and icon.
                    object imageIcon = attach.Tag;
                    Pick(items[2]);
                    model.Escape();
                    Assert.Equal("PDFATTACH", attach.CommandParameter);
                    Assert.Equal("Attach\nPDF", attach.Content);
                    Assert.NotSame(dwgIcon, attach.Tag);
                    Assert.NotSame(imageIcon, attach.Tag);
                    Assert.Same(items[2].Tag, attach.Tag);

                    // Picking Attach DWG brings back DWG's label and icon.
                    Pick(items[0]);
                    model.Escape();
                    Assert.Equal("XATTACH", attach.CommandParameter);
                    Assert.Equal("Attach\nDWG", attach.Content);
                    Assert.Same(dwgIcon, attach.Tag);
                }
            );
        }

        [Fact]
        public void HomeAttributeDisplaySplit_FollowsAttmodeAndMatchesInsertChoices()
        {
            OnTab(
                m => m.InsertTab,
                Full,
                (model, workspace, strip) =>
                {
                    model.SelectedTab = null;
                    Layout(workspace, 3200);
                    Pump(workspace);

                    RibbonStrip homeStrip = StripOf(workspace, model);
                    RibbonPanel block = Panel(homeStrip, "Block");
                    OpenSlideOut(block);
                    ButtonBase display = Assert.Single(Descendants(block.SlideOut).OfType<ButtonBase>(), b =>
                        CommandWord(b) == "ATTDISP"
                    );

                    List<MenuItem> items = MenuOf(SplitArrowOf(display));
                    Assert.Equal(
                        new[] { "Retain Attribute Display", "Display All Attributes", "Hide All Attributes" },
                        items.Select(Norm)
                    );
                    Assert.Equal(
                        new[] { "ATTDISP Normal", "ATTDISP ON", "ATTDISP OFF" },
                        items.Select(i => (string)i.CommandParameter)
                    );

                    // ATTMODE starts at 1 (Normal): the tile binds to the shared CurrentAttributeDisplay / AttributeDisplayOption.
                    Assert.Equal("Retain Attribute Display", display.Content);
                    Assert.Equal("ATTDISP Normal", display.CommandParameter);

                    Pick(items[1]);
                    Pump(workspace);
                    Assert.Equal(2, model.Document.Database.Attmode);
                    Assert.Equal("Display All Attributes", display.Content);
                    Assert.Equal("ATTDISP ON", display.CommandParameter);

                    Assert.True(model.Undo());
                    Pump(workspace);
                    Assert.Equal(1, model.Document.Database.Attmode);
                    Assert.Equal("Retain Attribute Display", display.Content);
                    Assert.Equal("ATTDISP Normal", display.CommandParameter);
                }
            );
        }

        [Fact]
        public void QuickCalcShownFlag_IsPublicAndNotifiesOnOpenAndClose()
        {
            var model = new MainViewModel();
            PropertyInfo property = typeof(MainViewModel).GetProperty(
                "IsQuickCalcShown",
                BindingFlags.Public | BindingFlags.Instance
            );
            Assert.NotNull(property);

            var raised = new List<string>();
            model.PropertyChanged += (s, e) => raised.Add(e.PropertyName);

            model.NoteQuickCalcShown(true);
            Assert.Equal(true, property.GetValue(model));
            Assert.Contains("IsQuickCalcShown", raised);

            raised.Clear();
            model.NoteQuickCalcShown(false);
            Assert.Equal(false, property.GetValue(model));
            Assert.Contains("IsQuickCalcShown", raised);
        }

        [Fact]
        public void QuickCalculatorToolPalettesAndDesignCenter_AreTogglesReflectingPaletteState()
        {
            OnTab(
                m => m.ViewTab,
                Full,
                (model, workspace, strip) =>
                {
                    int calcOpened = 0;
                    int calcClosed = 0;
                    model.ShowQuickCalc = _ =>
                    {
                        calcOpened++;
                        model.NoteQuickCalcShown(true);
                    };
                    model.CloseQuickCalc = () =>
                    {
                        calcClosed++;
                        model.NoteQuickCalcShown(false);
                    };

                    int tpOpened = 0;
                    int tpClosed = 0;
                    model.ShowToolPalettes = _ =>
                    {
                        tpOpened++;
                        model.NoteToolPalettesShown(true);
                    };
                    model.CloseToolPalettes = () =>
                    {
                        tpClosed++;
                        model.NoteToolPalettesShown(false);
                    };

                    int dcOpened = 0;
                    int dcClosed = 0;
                    model.ShowDesignCenter = _ =>
                    {
                        dcOpened++;
                        model.NoteDesignCenterShown(true);
                    };
                    model.CloseDesignCenter = () =>
                    {
                        dcClosed++;
                        model.NoteDesignCenterShown(false);
                    };

                    RibbonPanel palettes = Panel(strip, "Palettes");
                    List<FrameworkElement> controls = BodyControls(palettes);
                    var toolPalettes = Assert.IsAssignableFrom<ToggleButton>(
                        Assert.Single(controls, c => NameOf(c) == "Tool Palettes")
                    );
                    var designCenter = Assert.IsAssignableFrom<ToggleButton>(
                        Assert.Single(controls, c => NameOf(c) == "Design Center")
                    );
                    var viewCalc = Assert.IsAssignableFrom<ToggleButton>(
                        Assert.Single(controls, c => NameOf(c) == "Quick Calculator")
                    );

                    Assert.False(toolPalettes.IsChecked);
                    Assert.False(designCenter.IsChecked);
                    Assert.False(viewCalc.IsChecked);

                    RibbonWave4Harness.Click(toolPalettes);
                    Assert.Equal((1, 0), (tpOpened, tpClosed));
                    Assert.True(toolPalettes.IsChecked);
                    RibbonWave4Harness.Click(toolPalettes);
                    Assert.Equal((1, 1), (tpOpened, tpClosed));
                    Assert.False(toolPalettes.IsChecked);

                    RibbonWave4Harness.Click(designCenter);
                    Assert.Equal((1, 0), (dcOpened, dcClosed));
                    Assert.True(designCenter.IsChecked);
                    RibbonWave4Harness.Click(designCenter);
                    Assert.Equal((1, 1), (dcOpened, dcClosed));
                    Assert.False(designCenter.IsChecked);

                    RibbonWave4Harness.Click(viewCalc);
                    Assert.Equal((1, 0), (calcOpened, calcClosed));
                    Assert.True(viewCalc.IsChecked);

                    // Home › Utilities › Quick Calculator is also a toggle sharing the same open state.
                    model.SelectedTab = null;
                    Layout(workspace, 3200);
                    Pump(workspace);

                    RibbonStrip homeStrip = StripOf(workspace, model);
                    var homeCalc = Assert.IsAssignableFrom<ToggleButton>(
                        Assert.Single(BodyControls(Panel(homeStrip, "Utilities")), c => NameOf(c) == "Quick Calculator")
                    );
                    Assert.True(homeCalc.IsChecked);

                    // Second click closes QuickCalc and unchecks the toggle.
                    RibbonWave4Harness.Click(homeCalc);
                    Assert.Equal((1, 1), (calcOpened, calcClosed));
                    Assert.False(homeCalc.IsChecked);

                    // External close (such as clicking the palette's X) unchecks it too.
                    RibbonWave4Harness.Click(homeCalc);
                    Assert.True(homeCalc.IsChecked);
                    model.NoteQuickCalcShown(false);
                    Pump(homeCalc);
                    Assert.False(homeCalc.IsChecked);

                    // With no window handler, clicking does not leave the toggle stuck checked.
                    model.ShowQuickCalc = null;
                    RibbonWave4Harness.Click(homeCalc);
                    Assert.False(homeCalc.IsChecked);
                }
            );
        }

        [Fact]
        public void PasteToOriginalCoordinates_IsGreyedWhenClipboardObjectsCameFromSameDrawing()
        {
            OnTab(
                m => m.InsertTab,
                Full,
                (model, workspace, strip) =>
                {
                    model.Clipboard = new CadMemoryClipboard();
                    model.SelectedTab = null;
                    Layout(workspace, 3200);
                    Pump(workspace);

                    RibbonStrip homeStrip = StripOf(workspace, model);
                    ButtonBase paste = BodyControls(Panel(homeStrip, "Clipboard")).OfType<ButtonBase>().First();
                    ButtonBase pasteArrow = SplitArrowOf(paste);
                    List<MenuItem> items = MenuOf(pasteArrow);
                    MenuItem pasteOrig = Assert.Single(items, i => (string)i.CommandParameter == "PASTEORIG");
                    MenuItem pasteClip = Assert.Single(items, i => (string)i.CommandParameter == "PASTECLIP");

                    // Copy a line inside the current drawing.
                    CadDocument docA = model.Document;
                    FileRowViewModel rowA = model.FileRows.Single(r => r.Label == "room.dxf");
                    string handle = docA.ModelSpace.Block.First().Handle;
                    docA.Selection.Set(new[] { handle });
                    model.Execute("COPYCLIP");
                    Assert.False(model.IsCommandRunning);

                    // Opening the Paste menu in the same drawing greys Paste to Original Coordinates only.
                    RibbonWave4Harness.Click(pasteArrow);
                    Assert.False(model.CanPasteToOriginalCoordinates);
                    Assert.False(pasteOrig.IsEnabled);
                    Assert.True(pasteClip.IsEnabled);

                    // In another drawing, Paste to Original Coordinates is enabled.
                    model.NewDrawing();
                    RibbonWave4Harness.Click(pasteArrow);
                    Assert.True(model.CanPasteToOriginalCoordinates);
                    Assert.True(pasteOrig.IsEnabled);

                    // Back in the first drawing, it is greyed again.
                    model.Activate(rowA);
                    RibbonWave4Harness.Click(pasteArrow);
                    Assert.False(model.CanPasteToOriginalCoordinates);
                    Assert.False(pasteOrig.IsEnabled);

                    // With an empty clipboard, it is not greyed.
                    model.Clipboard = new CadMemoryClipboard();
                    RibbonWave4Harness.Click(pasteArrow);
                    Assert.True(model.CanPasteToOriginalCoordinates);
                    Assert.True(pasteOrig.IsEnabled);
                }
            );
        }
    }
}
