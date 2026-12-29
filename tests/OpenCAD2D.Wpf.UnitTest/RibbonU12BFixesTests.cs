using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Threading;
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
                    model.IsFileListShown = true;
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

                    void OpenPasteMenu()
                    {
                        pasteArrow.ContextMenu.IsOpen = false;
                        RibbonWave4Harness.Click(pasteArrow);
                        pasteArrow.ContextMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
                        Pump(workspace);
                    }

                    // Opening the Paste menu in the same drawing greys Paste to Original Coordinates only.
                    OpenPasteMenu();
                    Assert.False(model.CanPasteToOriginalCoordinates);
                    Assert.False(pasteOrig.IsEnabled);
                    Assert.True(pasteClip.IsEnabled);

                    // In another drawing, Paste to Original Coordinates is enabled.
                    model.NewDrawing();
                    OpenPasteMenu();
                    Assert.True(model.CanPasteToOriginalCoordinates);
                    Assert.True(pasteOrig.IsEnabled);

                    // Back in the first drawing, it is greyed again.
                    model.Activate(rowA);
                    OpenPasteMenu();
                    Assert.False(model.CanPasteToOriginalCoordinates);
                    Assert.False(pasteOrig.IsEnabled);

                    // With an empty clipboard, it is not greyed.
                    model.Clipboard = new CadMemoryClipboard();
                    OpenPasteMenu();
                    Assert.True(model.CanPasteToOriginalCoordinates);
                    Assert.True(pasteOrig.IsEnabled);
                    pasteArrow.ContextMenu.IsOpen = false;
                }
            );
        }

        [Fact]
        public void ExternalReferencesAttachMenu_LabelsXattachAsAttachDwg_AndDropsGreyedAttachDwgItem()
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    _ = PackUriHelper.UriSchemePack;
                    var model = new MainViewModel();
                    model.NewDrawing();
                    var palette = new ExternalReferencesWindow(new ExternalReferencesViewModel(model));

                    try
                    {
                        var attach = (ContextMenu)palette.FindResource("AttachMenu");
                        List<MenuItem> items = attach.Items.OfType<MenuItem>().ToList();

                        List<MenuItem> enabled = items.Where(i => i.IsEnabled).ToList();
                        string[] labels = enabled
                            .Select(i =>
                                ((DockPanel)i.Header)
                                    .Children.OfType<TextBlock>()
                                    .Where(t => DockPanel.GetDock(t) != Dock.Right)
                                    .Select(t => t.Text)
                                    .Single()
                            )
                            .ToArray();
                        string[] commands = enabled
                            .Select(i =>
                                ((DockPanel)i.Header)
                                    .Children.OfType<TextBlock>()
                                    .Where(t => DockPanel.GetDock(t) == Dock.Right)
                                    .Select(t => t.Text)
                                    .Single()
                            )
                            .ToArray();

                        Assert.Equal(new[] { "Attach DWG…", "Attach Image…", "Attach PDF…" }, labels);
                        Assert.Equal(new[] { "XATTACH", "IMAGEATTACH", "PDFATTACH" }, commands);

                        string[] disabled = items
                            .Where(i => !i.IsEnabled)
                            .Select(i => Assert.IsType<string>(i.Header))
                            .ToArray();
                        Assert.Equal(4, disabled.Length);
                        Assert.DoesNotContain(disabled, h =>
                            h.StartsWith("Attach DWG", StringComparison.OrdinalIgnoreCase)
                        );
                        Assert.All(disabled, h => Assert.EndsWith("not offered", h, StringComparison.Ordinal));
                    }
                    finally
                    {
                        palette.Close();
                    }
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

        [Fact]
        public void PasteMenuArrow_ReadsClipboardOncePerOpen()
        {
            OnTab(
                m => m.InsertTab,
                Full,
                (model, workspace, strip) =>
                {
                    var clipboard = new CountingClipboard();
                    model.Clipboard = clipboard;
                    model.SelectedTab = null;
                    Layout(workspace, 3200);
                    Pump(workspace);

                    RibbonStrip homeStrip = StripOf(workspace, model);
                    ButtonBase paste = BodyControls(Panel(homeStrip, "Clipboard")).OfType<ButtonBase>().First();
                    ButtonBase pasteArrow = SplitArrowOf(paste);
                    List<MenuItem> items = MenuOf(pasteArrow);
                    MenuItem pasteOrig = Assert.Single(items, i => (string)i.CommandParameter == "PASTEORIG");

                    // Copy a line inside the current drawing.
                    string handle = model.Document.ModelSpace.Block.First().Handle;
                    model.Document.Selection.Set(new[] { handle });
                    model.Execute("COPYCLIP");

                    // Opening the Paste menu (Click + ContextMenu.Opened) probes the clipboard header once and never calls full GetData().
                    clipboard.GetCalls = 0;
                    clipboard.SourceProbeCalls = 0;
                    RibbonWave4Harness.Click(pasteArrow);
                    pasteArrow.ContextMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
                    Pump(workspace);
                    Assert.Equal(0, clipboard.GetCalls);
                    Assert.Equal(1, clipboard.SourceProbeCalls);
                    Assert.False(model.CanPasteToOriginalCoordinates);
                    Assert.False(pasteOrig.IsEnabled);

                    // Closing and re-opening on another drawing also probes once and never calls full GetData().
                    pasteArrow.ContextMenu.IsOpen = false;
                    Pump(workspace);
                    model.NewDrawing();
                    clipboard.GetCalls = 0;
                    clipboard.SourceProbeCalls = 0;
                    RibbonWave4Harness.Click(pasteArrow);
                    pasteArrow.ContextMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
                    Pump(workspace);
                    Assert.Equal(0, clipboard.GetCalls);
                    Assert.Equal(1, clipboard.SourceProbeCalls);
                    Assert.True(model.CanPasteToOriginalCoordinates);
                    Assert.True(pasteOrig.IsEnabled);
                    pasteArrow.ContextMenu.IsOpen = false;
                }
            );
        }

        [Fact]
        public void RefusedPaletteToggleWhileDrawingOpens_DoesNotStayLit()
        {
            using (var folder = new TestFolder())
            {
                string openingPath = folder.Write("opening.dxf", TestFiles.Room(out _, out _));

                OnTab(
                    m => m.ViewTab,
                    Full,
                    (model, workspace, strip) =>
                    {
                        model.ShowToolPalettes = _ => model.NoteToolPalettesShown(true);
                        model.CloseToolPalettes = () => model.NoteToolPalettesShown(false);
                        model.ShowDesignCenter = _ => model.NoteDesignCenterShown(true);
                        model.CloseDesignCenter = () => model.NoteDesignCenterShown(false);
                        model.ShowQuickCalc = _ => model.NoteQuickCalcShown(true);
                        model.CloseQuickCalc = () => model.NoteQuickCalcShown(false);

                        RibbonPanel palettes = Panel(strip, "Palettes");
                        List<FrameworkElement> controls = BodyControls(palettes);
                        var toolPalettes = Assert.IsAssignableFrom<ToggleButton>(
                            Assert.Single(controls, c => NameOf(c) == "Tool Palettes")
                        );
                        var designCenter = Assert.IsAssignableFrom<ToggleButton>(
                            Assert.Single(controls, c => NameOf(c) == "Design Center")
                        );
                        var quickCalc = Assert.IsAssignableFrom<ToggleButton>(
                            Assert.Single(controls, c => NameOf(c) == "Quick Calculator")
                        );

                        Task<bool> opening = model.OpenAsync(openingPath);
                        Assert.True(model.IsOpening);
                        int before = model.History.Count;

                        // Invoke ToggleButton.OnClick directly without pumping the dispatcher, so the tiny opening.dxf
                        // cannot complete on the dispatcher between clicks.
                        void ClickWithoutPump(ToggleButton button)
                        {
                            MethodInfo onClick = typeof(ButtonBase).GetMethod(
                                "OnClick",
                                BindingFlags.Instance | BindingFlags.NonPublic,
                                null,
                                Type.EmptyTypes,
                                null
                            );
                            onClick.Invoke(button, null);
                        }

                        try
                        {
                            // Closed palettes clicked while another drawing is opening stay unlit.
                            ClickWithoutPump(toolPalettes);
                            ClickWithoutPump(designCenter);
                            ClickWithoutPump(quickCalc);

                            Assert.True(model.IsOpening);
                            Assert.False(model.IsToolPalettesShown);
                            Assert.False(model.IsDesignCenterShown);
                            Assert.False(model.IsQuickCalcShown);
                            Assert.False(toolPalettes.IsChecked);
                            Assert.False(designCenter.IsChecked);
                            Assert.False(quickCalc.IsChecked);
                            Assert.Equal(3, model.History.Skip(before).Count(l => l.Contains("not run:")));

                            // Open palettes clicked while another drawing is opening stay lit.
                            model.NoteToolPalettesShown(true);
                            model.NoteDesignCenterShown(true);
                            model.NoteQuickCalcShown(true);

                            ClickWithoutPump(toolPalettes);
                            ClickWithoutPump(designCenter);
                            ClickWithoutPump(quickCalc);

                            Assert.True(toolPalettes.IsChecked);
                            Assert.True(designCenter.IsChecked);
                            Assert.True(quickCalc.IsChecked);
                        }
                        finally
                        {
                            model.CancelOpeningCommand.Execute(null);
                            var frame = new DispatcherFrame();
                            opening.ContinueWith(
                                _ => frame.Continue = false,
                                TaskContinuationOptions.ExecuteSynchronously
                            );
                            Dispatcher.PushFrame(frame);
                        }
                    }
                );
            }
        }

        [Fact]
        public void PasteToOriginalCoordinates_IsAlsoGreyedInCanvasClipboardMenuAndPasteMenu()
        {
            var model = new MainViewModel { IsFileListShown = true, Clipboard = new CadMemoryClipboard() };
            CadDocument docA = model.NewDrawing();
            model.Execute("LINE");
            model.Execute("0,0");
            model.Execute("100,0");
            model.Execute(string.Empty);
            FileRowViewModel rowA = model.FileRows.Single(r => r.Label == "Drawing1.dwg");
            string handle = docA.ModelSpace.Block.First().Handle;

            docA.Selection.Set(new[] { handle });
            model.Execute("COPYCLIP");
            docA.Selection.Clear();

            Assert.True(CadCommands.CameFrom(model.Clipboard.GetData(), docA));

            // Default canvas menu (nothing selected): PASTEORIG is greyed, PASTECLIP stays enabled.
            CadMenuItemViewModel defaultClipboard = Assert.Single(model.CanvasMenu(), i => i.Header == "Clipboard");
            CadMenuItemViewModel defaultOrig = Assert.Single(defaultClipboard.Items, i =>
                i.Header == "Paste to Original Coordinates"
            );
            CadMenuItemViewModel defaultPaste = Assert.Single(defaultClipboard.Items, i => i.Header == "Paste");
            Assert.False(defaultOrig.IsEnabled);
            Assert.True(defaultPaste.IsEnabled);

            // Edit canvas menu (object selected): PASTEORIG is greyed too.
            docA.Selection.Set(new[] { handle });
            CadMenuItemViewModel editClipboard = Assert.Single(model.CanvasMenu(), i => i.Header == "Clipboard");
            Assert.False(
                Assert.Single(editClipboard.Items, i => i.Header == "Paste to Original Coordinates").IsEnabled
            );
            docA.Selection.Clear();

            // PasteMenu(): PASTEORIG is greyed, PASTECLIP stays enabled.
            IReadOnlyList<CadMenuItemViewModel> pasteMenuA = model.PasteMenu();
            Assert.False(Assert.Single(pasteMenuA, i => i.Header == "Paste to Original Coordinates").IsEnabled);
            Assert.True(Assert.Single(pasteMenuA, i => i.Header == "Paste").IsEnabled);

            // The command itself refuses using the same shared helper.
            model.Execute("PASTEORIG");
            Assert.Contains(
                "PASTEORIG pastes objects copied from another drawing: these were copied from this one.",
                model.History
            );

            // In another drawing, both menus offer Paste to Original Coordinates enabled.
            CadDocument docB = model.NewDrawing();
            Assert.False(CadCommands.CameFrom(model.Clipboard.GetData(), docB));
            CadMenuItemViewModel otherClipboard = Assert.Single(model.CanvasMenu(), i => i.Header == "Clipboard");
            Assert.True(
                Assert.Single(otherClipboard.Items, i => i.Header == "Paste to Original Coordinates").IsEnabled
            );
            Assert.True(Assert.Single(model.PasteMenu(), i => i.Header == "Paste to Original Coordinates").IsEnabled);

            // Back in doc A, both menus grey it again; clearing the clipboard re-enables both.
            model.Activate(rowA);
            Assert.False(
                Assert
                    .Single(Assert.Single(model.CanvasMenu(), i => i.Header == "Clipboard").Items, i =>
                        i.Header == "Paste to Original Coordinates"
                    )
                    .IsEnabled
            );
            Assert.False(Assert.Single(model.PasteMenu(), i => i.Header == "Paste to Original Coordinates").IsEnabled);

            model.Clipboard = new CadMemoryClipboard();
            Assert.True(
                Assert
                    .Single(Assert.Single(model.CanvasMenu(), i => i.Header == "Clipboard").Items, i =>
                        i.Header == "Paste to Original Coordinates"
                    )
                    .IsEnabled
            );
            Assert.True(Assert.Single(model.PasteMenu(), i => i.Header == "Paste to Original Coordinates").IsEnabled);
        }

        [Fact]
        public void CanvasRightClickAndRibbonPasteMenu_NeverCallFullClipboardGetData()
        {
            OnTab(
                m => m.InsertTab,
                Full,
                (model, workspace, strip) =>
                {
                    var clipboard = new CountingClipboard();
                    model.Clipboard = clipboard;
                    model.SelectedTab = null;
                    Layout(workspace, 3200);
                    Pump(workspace);

                    RibbonStrip homeStrip = StripOf(workspace, model);
                    ButtonBase paste = BodyControls(Panel(homeStrip, "Clipboard")).OfType<ButtonBase>().First();
                    ButtonBase pasteArrow = SplitArrowOf(paste);
                    MenuItem pasteOrig = Assert.Single(MenuOf(pasteArrow), i =>
                        (string)i.CommandParameter == "PASTEORIG"
                    );

                    string handle = model.Document.ModelSpace.Block.First().Handle;
                    model.Document.Selection.Set(new[] { handle });
                    model.Execute("COPYCLIP");
                    model.Document.Selection.Clear();

                    // Canvas right-click (Default menu) probes once and never calls full GetData().
                    clipboard.GetCalls = 0;
                    clipboard.SourceProbeCalls = 0;
                    CadMenuItemViewModel defaultClipboard = Assert.Single(model.CanvasMenu(), i =>
                        i.Header == "Clipboard"
                    );
                    Assert.False(
                        Assert
                            .Single(defaultClipboard.Items, i => i.Header == "Paste to Original Coordinates")
                            .IsEnabled
                    );
                    Assert.Equal(0, clipboard.GetCalls);
                    Assert.Equal(1, clipboard.SourceProbeCalls);

                    // Canvas right-click (Edit menu) probes once and never calls full GetData().
                    clipboard.SourceProbeCalls = 0;
                    model.Document.Selection.Set(new[] { handle });
                    CadMenuItemViewModel editClipboard = Assert.Single(model.CanvasMenu(), i =>
                        i.Header == "Clipboard"
                    );
                    Assert.False(
                        Assert.Single(editClipboard.Items, i => i.Header == "Paste to Original Coordinates").IsEnabled
                    );
                    Assert.Equal(0, clipboard.GetCalls);
                    Assert.Equal(1, clipboard.SourceProbeCalls);
                    model.Document.Selection.Clear();

                    // Ribbon Paste menu refresh probes once and never calls full GetData().
                    clipboard.SourceProbeCalls = 0;
                    RibbonWave4Harness.Click(pasteArrow);
                    pasteArrow.ContextMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
                    Pump(workspace);
                    Assert.False(model.CanPasteToOriginalCoordinates);
                    Assert.False(pasteOrig.IsEnabled);
                    Assert.Equal(0, clipboard.GetCalls);
                    Assert.Equal(1, clipboard.SourceProbeCalls);
                    pasteArrow.ContextMenu.IsOpen = false;

                    // PasteMenu() probes once and never calls full GetData().
                    clipboard.SourceProbeCalls = 0;
                    Assert.False(
                        Assert.Single(model.PasteMenu(), i => i.Header == "Paste to Original Coordinates").IsEnabled
                    );
                    Assert.Equal(0, clipboard.GetCalls);
                    Assert.Equal(1, clipboard.SourceProbeCalls);
                }
            );
        }

        [Fact]
        public void WindowsClipboardSourceProbe_NeverReadsBitmapOrText_AndReadsOnlyFormatHeader()
        {
            var model = new MainViewModel();
            CadDocument docA = model.NewDrawing();
            string sourceA = CadCommands.SourceOf(docA);

            // 1. Bitmap-only clipboard: neither Bitmap nor UnicodeText is read or encoded.
            var bitmapOnly = new GuardedDataObject(hasBitmap: true, hasText: false, cadFormat: null);
            var windowsClipboard = new CadWindowsClipboard(_ => { }, () => bitmapOnly);
            model.Clipboard = windowsClipboard;

            Assert.Null(windowsClipboard.GetObjectsSource());
            Assert.Equal(new[] { CadClipboardData.Format }, bitmapOnly.PresentChecks);
            Assert.Empty(bitmapOnly.ReadFormats);

            bitmapOnly.PresentChecks.Clear();
            CadMenuItemViewModel bitmapMenu = Assert.Single(model.CanvasMenu(), i => i.Header == "Clipboard");
            Assert.True(Assert.Single(bitmapMenu.Items, i => i.Header == "Paste to Original Coordinates").IsEnabled);
            Assert.Equal(new[] { CadClipboardData.Format }, bitmapOnly.PresentChecks);
            Assert.Empty(bitmapOnly.ReadFormats);

            // 2. Private format + text + bitmap: reads only CadClipboardData.Format, never text or bitmap.
            string formatA = new CadClipboardData(
                "  0\nEOF\n",
                "plain text",
                source: sourceA,
                sourceName: "Drawing1.dwg",
                spaceName: "Model",
                count: 1
            ).ToFormat();
            var withObjects = new GuardedDataObject(hasBitmap: true, hasText: true, cadFormat: formatA);
            var objectsClipboard = new CadWindowsClipboard(_ => { }, () => withObjects);
            model.Clipboard = objectsClipboard;

            Assert.Equal(sourceA, objectsClipboard.GetObjectsSource());
            Assert.Equal(new[] { CadClipboardData.Format }, withObjects.PresentChecks);
            Assert.Equal(new[] { CadClipboardData.Format }, withObjects.ReadFormats);

            withObjects.PresentChecks.Clear();
            withObjects.ReadFormats.Clear();
            CadMenuItemViewModel sameDocMenu = Assert.Single(model.CanvasMenu(), i => i.Header == "Clipboard");
            Assert.False(Assert.Single(sameDocMenu.Items, i => i.Header == "Paste to Original Coordinates").IsEnabled);
            Assert.Equal(new[] { CadClipboardData.Format }, withObjects.ReadFormats);

            model.RefreshPasteMenu();
            Assert.False(model.CanPasteToOriginalCoordinates);

            // Switching to another drawing enables Paste to Original Coordinates using the same header probe.
            model.NewDrawing();
            withObjects.ReadFormats.Clear();
            CadMenuItemViewModel otherDocMenu = Assert.Single(model.CanvasMenu(), i => i.Header == "Clipboard");
            Assert.True(Assert.Single(otherDocMenu.Items, i => i.Header == "Paste to Original Coordinates").IsEnabled);
            Assert.Equal(new[] { CadClipboardData.Format }, withObjects.ReadFormats);

            // 3. Busy clipboard: retries no more than the existing cap (5) and leaves PASTEORIG enabled without throwing.
            int busyTries = 0;
            var busyClipboard = new CadWindowsClipboard(
                _ => { },
                () =>
                {
                    busyTries++;
                    throw new COMException("CLIPBRD_E_CANT_OPEN");
                }
            );
            model.Clipboard = busyClipboard;
            Assert.Null(busyClipboard.GetObjectsSource());
            Assert.Equal(5, busyTries);
        }

        private sealed class CountingClipboard : ICadClipboard, ICadClipboardSourceProbe
        {
            private readonly CadMemoryClipboard _inner = new CadMemoryClipboard();

            public int GetCalls { get; set; }

            public int SourceProbeCalls { get; set; }

            public void SetData(CadClipboardData data) => _inner.SetData(data);

            public CadClipboardData GetData()
            {
                GetCalls++;
                return _inner.GetData();
            }

            string ICadClipboardSourceProbe.GetObjectsSource()
            {
                SourceProbeCalls++;
                return _inner.GetObjectsSource();
            }
        }

        private sealed class GuardedDataObject : IDataObject
        {
            private readonly bool _hasBitmap;
            private readonly bool _hasText;
            private readonly string _cadFormat;

            public GuardedDataObject(bool hasBitmap, bool hasText, string cadFormat)
            {
                _hasBitmap = hasBitmap;
                _hasText = hasText;
                _cadFormat = cadFormat;
            }

            public List<string> PresentChecks { get; } = new List<string>();

            public List<string> ReadFormats { get; } = new List<string>();

            public bool GetDataPresent(string format) => GetDataPresent(format, true);

            public bool GetDataPresent(string format, bool autoConvert)
            {
                PresentChecks.Add(format);
                if (string.Equals(format, CadClipboardData.Format, StringComparison.Ordinal))
                {
                    return _cadFormat != null;
                }

                if (string.Equals(format, DataFormats.Bitmap, StringComparison.Ordinal))
                {
                    return _hasBitmap;
                }

                if (string.Equals(format, DataFormats.UnicodeText, StringComparison.Ordinal))
                {
                    return _hasText;
                }

                return false;
            }

            public bool GetDataPresent(Type format) => false;

            public object GetData(string format) => GetData(format, true);

            public object GetData(string format, bool autoConvert)
            {
                ReadFormats.Add(format);
                if (string.Equals(format, CadClipboardData.Format, StringComparison.Ordinal))
                {
                    return _cadFormat;
                }

                throw new InvalidOperationException("Unexpected clipboard format read: " + format);
            }

            public object GetData(Type format) => throw new InvalidOperationException("Unexpected typed read.");

            public string[] GetFormats() => GetFormats(true);

            public string[] GetFormats(bool autoConvert) => Array.Empty<string>();

            public void SetData(object data) => throw new NotSupportedException();

            public void SetData(string format, object data) => throw new NotSupportedException();

            public void SetData(Type format, object data) => throw new NotSupportedException();

            public void SetData(string format, object data, bool autoConvert) => throw new NotSupportedException();
        }
    }
}
