using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Plugins;
using OpenCAD2D.Remote;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for audit23 findings in <see cref="MainViewModel"/> (rows 12, 13, 40-46, and 70).
    /// </summary>
    public sealed class Audit23MainViewModelFixesTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        // ---- Row 12: InsertRibbonViewModel._gallery leaks closed/switched drawing ----

        [Fact]
        public void Row12_InsertRibbonGallery_ClearsOnDocumentCloseAndSwitch()
        {
            string roomA = _folder.Write("roomA.dxf", TestFiles.Room(out _, out _));
            string emptyB = _folder.Write("emptyB.dxf", new DxfDatabase("AC1027"));

            var model = new MainViewModel();
            Assert.True(model.Open(roomA));
            model.Execute("-B");
            model.Execute("DOOR_900");
            model.Execute("0,0");
            model.Execute(string.Empty);

            var insert = (InsertRibbonViewModel)model.InsertTab.TabContent;
            insert.IsGalleryOpen = true;
            Assert.True(insert.HasGallery);
            Assert.Contains(insert.Gallery, t => t.Name == "DOOR_900");

            // Switching to another drawing clears the previous drawing's tiles immediately.
            Assert.True(model.Open(emptyB));
            Assert.False(insert.IsGalleryOpen);
            Assert.False(insert.HasGallery);
            Assert.Empty(insert.Gallery);

            // Re-open gallery on roomA, close popup, then close roomA: tiles must still be released.
            Assert.True(model.Open(roomA));
            insert.IsGalleryOpen = true;
            Assert.True(insert.HasGallery);
            insert.IsGalleryOpen = false;

            model.AskSaveChanges = _ => CadSaveChoice.DontSave;
            Assert.True(model.CloseDocument());
            Assert.False(insert.HasGallery);
            Assert.Empty(insert.Gallery);
        }

        // ---- Row 13: ConfirmExit() must cancel in-flight background opening ----

        [Fact]
        public void Row13_ConfirmExit_CancelsInFlightOpeningAndQueuedFiles()
        {
            string roomA = _folder.Write("roomA.dxf", TestFiles.Room(out _, out _));
            string roomB = _folder.Write("roomB.dxf", TestFiles.Room(out _, out _));

            OnStaWithShutdown(() =>
            {
                var allowDisplay = new ManualResetEventSlim(false);
                var displayStarted = new ManualResetEventSlim(false);
                var model = new MainViewModel
                {
                    PrepareOpeningDisplay = (doc, space, progress, stop) =>
                    {
                        displayStarted.Set();
                        allowDisplay.Wait(TimeSpan.FromSeconds(10));
                        stop.ThrowIfCancellationRequested();
                        doc.PrepareDisplay(space, progress, stop);
                    },
                };

                Task<bool> first = model.OpenAsync(roomA);
                Task<bool> queued = model.OpenAsync(roomB);

                // Pump until the first file has entered PrepareOpeningDisplay.
                PumpUntil(() => displayStarted.IsSet);
                Assert.True(model.IsOpening);

                Assert.True(model.ConfirmExit());

                allowDisplay.Set();
                PumpUntil(() => first.IsCompleted && queued.IsCompleted);

                Assert.False(first.Result);
                Assert.False(queued.Result);
                Assert.False(model.IsOpening);
                Assert.Null(model.Document);
                Assert.False(model.HasDocument);
            });
        }

        // ---- Row 40: LWEIGHT dialog Default lineweight must Regen the active drawing ----

        [Fact]
        public void Row40_LineweightDialog_ChangingDefaultWeight_RegensActiveDrawingDisplay()
        {
            var model = new MainViewModel();
            model.NewDrawing();
            CadDocument doc = model.Document;
            model.Execute("LINE");
            model.Execute("0,0");
            model.Execute("100,0");
            model.Execute(string.Empty);
            DxfLine line = doc.ModelSpace.Block.OfType<DxfLine>().Single();
            doc.ApplyEdit("LW", Array.Empty<CadEditRecord>(), _ => line.LineWeight = DxfLineWeight.ByLineWeightDefault);

            // Prime the cached display list at the initial 0.25 mm default lineweight.
            DisplayList2 before = doc.GetDisplay(doc.CurrentSpace);
            DisplayItem2 beforeItem = before.Items.Single(e => e.Handle == line.Handle);
            Assert.Equal(0.25, beforeItem.Style.LineWeight, 6);

            model.ShowLineweightSettings = dialog =>
            {
                dialog.DefaultText = "1.00 mm";
                return true;
            };
            model.Execute("LWEIGHT");

            Assert.Equal(1.0, doc.DefaultLineWeight, 6);
            DisplayList2 after = doc.GetDisplay(doc.CurrentSpace);
            DisplayItem2 afterItem = after.Items.Single(e => e.Handle == line.Handle);
            Assert.Equal(1.0, afterItem.Style.LineWeight, 6);
        }

        // ---- Row 41: _calcWaiting must not hijack later CAL commands after Esc or drawing switch ----

        [Fact]
        public void Row41_QuickCalcPick_CanceledWithEsc_DoesNotHijackSubsequentCal()
        {
            var model = new MainViewModel();
            model.NewDrawing();

            QuickCalcViewModel calc = null;
            model.ShowQuickCalc = vm => calc = vm;
            model.Execute("QUICKCALC");
            Assert.NotNull(calc);

            // Start a pick from QuickCalc, then press Esc to cancel CAL.
            calc.Distance();
            Assert.True(model.IsCommandRunning);
            model.Escape();
            Assert.False(model.IsCommandRunning);

            // Now user runs CAL directly at the command line: QuickCalc must not steal the result.
            calc.Input = "keep";
            model.Execute("CAL");
            model.Execute("2+2");

            Assert.Equal("keep", calc.Input);
            Assert.Empty(calc.History);

            // Also verify switching drawings clears pending QuickCalc pick.
            calc.Distance();
            Assert.True(model.IsCommandRunning);
            model.NewDrawing();
            Assert.False(model.IsCommandRunning);

            model.Execute("CAL");
            model.Execute("3+3");
            Assert.Equal("keep", calc.Input);
            Assert.Empty(calc.History);
        }

        // ---- Row 42: _hatchKept must not leak across drawings ----

        [Fact]
        public void Row42_HatchEditor_PendingKeptHandles_DoNotClearOtherDrawingsSelection()
        {
            string roomA = _folder.Write("roomA.dxf", TestFiles.Room(out _, out _));
            string roomB = _folder.Write("roomB.dxf", TestFiles.Room(out _, out _));
            string roomC = _folder.Write("roomC.dxf", TestFiles.Room(out _, out _));

            OnStaWithShutdown(() =>
            {
                var allowDisplay = new ManualResetEventSlim(false);
                var displayStarted = new ManualResetEventSlim(false);
                var model = new MainViewModel
                {
                    PrepareOpeningDisplay = (doc, space, progress, stop) =>
                    {
                        displayStarted.Set();
                        allowDisplay.Wait(TimeSpan.FromSeconds(10));
                        stop.ThrowIfCancellationRequested();
                    },
                };

                Assert.True(model.Open(roomA));
                CadDocument docA = model.Document;
                model.Execute("RECTANG");
                model.Execute("0,0");
                model.Execute("10,10");
                model.Execute("-HATCH");
                model.Execute("S");
                model.Execute("LAST");
                model.Execute(string.Empty);
                model.Execute(string.Empty);
                DxfHatch hatchA = docA.ModelSpace.Block.OfType<DxfHatch>().Single();

                Assert.True(model.Open(roomB));
                CadDocument docB = model.Document;
                string lineB = docB.ModelSpace.Block.OfType<DxfLine>().First().Handle;
                docB.Selection.Set(new[] { lineB });

                // Switch back to A, start a background opening so StartCommand is refused, and invoke RunHatchEdit.
                Assert.True(model.ShowDocument(docA));
                Task<bool> opening = model.OpenAsync(roomC);
                PumpUntil(() => displayStarted.IsSet);

                model.RunHatchEdit(new[] { hatchA.Handle }, new[] { "AD" });

                // Switch to B: B's selection must remain intact.
                Assert.True(model.ShowDocument(docB));
                Assert.Equal(new[] { lineB }, docB.Selection.Handles.ToList());

                model.CancelOpening();
                allowDisplay.Set();
                PumpUntil(() => opening.IsCompleted);
            });
        }

        // ---- Row 43: NEW/OPEN (FILEDIA 0) and SaveAs template path/order bugs ----

        [Fact]
        public void Row43_NewWithFiledia0_AcceptsUppercaseBuiltInTemplateAndInvalidPath()
        {
            var model = new MainViewModel();
            model.NewDrawing();
            model.Execute("FILEDIA");
            model.Execute("0");

            // Uppercase built-in template name must work on Windows.
            int beforeCount = model.OpenDocuments.Count;
            model.Execute("NEW");
            model.Execute("ACADISO.DWT");
            Assert.Equal(beforeCount + 1, model.OpenDocuments.Count);
            Assert.Equal(DxfMeasurementValue.Metric, model.Document.Database.Measurement);

            // Invalid path characters must not throw ArgumentException on net48 (FILEDIA is per drawing).
            model.Execute("FILEDIA");
            model.Execute("0");
            int historyBefore = model.History.Count;
            model.Execute("NEW");
            model.Execute("bad|name");
            Assert.Contains(model.History.Skip(historyBefore), l => l.Contains("Can't find file."));
        }

        [Fact]
        public void Row43_SaveAsTemplate_RefusesInRefEditBeforeDialogAndHandlesInvalidPath()
        {
            var model = new MainViewModel();
            model.NewDrawing();

            // Create a block and insert it, then enter REFEDIT.
            model.Execute("LINE");
            model.Execute("0,0");
            model.Execute("10,0");
            model.Execute(string.Empty);
            model.Execute("-B");
            model.Execute("BLK1");
            model.Execute("0,0");
            model.Execute("ALL");
            model.Execute(string.Empty);
            model.Execute("-INSERT");
            model.Execute("BLK1");
            model.Execute("0,0");
            model.Execute("1");
            model.Execute("1");
            model.Execute("0");

            DxfBlockReference blockRef = model.Document.ModelSpace.Block.OfType<DxfBlockReference>().Single();
            model.Execute("-REFEDIT");
            model.Session.FeedSelection(new[] { blockRef.Handle });
            model.Execute("O");
            model.Execute("A");
            model.Execute("N");
            Assert.NotNull(model.Document.RefEdit);

            int dialogShown = 0;
            model.ShowTemplateOptions = _ =>
            {
                dialogShown++;
                return true;
            };

            Assert.False(model.SaveAs(Path.Combine(_folder.FullPath, "foo.dwt"), CadExportJob.Template));
            Assert.Equal(0, dialogShown);

            // Close REFEDIT and test SaveAs with invalid path characters.
            model.Execute("REFCLOSE");
            model.Execute("D");
            Assert.Null(model.Document.RefEdit);

            int historyBefore = model.History.Count;
            Assert.False(model.SaveAs("bad|name.dwt", CadExportJob.Template));
            Assert.Contains(model.History.Skip(historyBefore), l =>
                l.StartsWith("Cannot save ", StringComparison.Ordinal)
            );
        }

        [Fact]
        public void Row43_OpenWithFiledia0_InvalidPathWritesNotFoundWithoutThrowing()
        {
            var model = new MainViewModel();
            model.NewDrawing();
            model.Execute("FILEDIA");
            model.Execute("0");

            int historyBefore = model.History.Count;
            model.Execute("OPEN");
            model.Execute("bad|name");

            Assert.Contains(model.History.Skip(historyBefore), l => l == "Cannot find the specified drawing file.");
        }

        // ---- Row 44: Missing IsOpening / IsBlockEditing / IsCommandRunning guards ----

        [Fact]
        public void Row44_NewLayoutInBlockEditor_DoesNotFeedUnknownNOrRepeatLastCommand()
        {
            var model = new MainViewModel();
            model.NewDrawing();
            model.Execute("-B");
            model.Execute("B1");
            model.Execute("0,0");
            model.Execute(string.Empty);

            // Run a command so Enter() on idle would repeat it.
            model.Execute("LINE");
            model.Escape();

            // Enter Block Editor.
            model.Execute("-BEDIT");
            model.Execute("B1");
            Assert.True(model.IsBlockEditing);

            int historyBefore = model.History.Count;
            model.NewLayoutCommand.Execute(null);

            List<string> added = model.History.Skip(historyBefore).ToList();
            Assert.DoesNotContain(added, l => l.Contains("Unknown command \"N\""));
            Assert.False(model.IsCommandRunning);
        }

        [Fact]
        public void Row44_LayoutTabsXrefsDesignCenterAndObjectMenus_RefuseWhileOpening()
        {
            string roomA = _folder.Write("roomA.dxf", TestFiles.Room(out _, out _));
            string openingFile = _folder.Write("opening.dxf", TestFiles.Room(out _, out _));
            var sourceDb = new DxfDatabase("AC1027");
            sourceDb.LayerTable.Add(new DxfLayerTableRecord { Name = "DC_LAYER" });
            string sourceFile = _folder.Write("source.dxf", sourceDb);

            OnStaWithShutdown(() =>
            {
                var allowDisplay = new ManualResetEventSlim(false);
                var displayStarted = new ManualResetEventSlim(false);
                var model = new MainViewModel
                {
                    PrepareOpeningDisplay = (doc, space, progress, stop) =>
                    {
                        displayStarted.Set();
                        allowDisplay.Wait(TimeSpan.FromSeconds(10));
                        stop.ThrowIfCancellationRequested();
                    },
                };

                Assert.True(model.Open(roomA));

                // Add a dimension so Save as New Style is offered in the object menu.
                model.Execute("DIMLINEAR");
                model.Execute("0,0");
                model.Execute("10,0");
                model.Execute("5,5");
                DxfDimension dim = model.Document.ModelSpace.Block.OfType<DxfDimension>().Single();

                SpaceTabViewModel layoutTab = model.SpaceTabs.First(t => !t.IsModel);
                string originalLayoutName = layoutTab.Name;
                int layoutCountBefore = model.Document.Spaces.Count(s => !s.IsModel);

                Task<bool> opening = model.OpenAsync(openingFile);
                PumpUntil(() => displayStarted.IsSet);
                Assert.True(model.IsOpening);

                int historyBefore = model.History.Count;

                // 1. NewLayout (+)
                model.NewLayoutCommand.Execute(null);
                Assert.Equal(layoutCountBefore, model.Document.Spaces.Count(s => !s.IsModel));

                // 2. CommitRenameTab / DeleteLayoutTabs / MoveLayoutTabs / CopyLayoutTabs
                Assert.False(model.CommitRenameTab(layoutTab, "Renamed"));
                Assert.Equal(originalLayoutName, layoutTab.Space.Layout.LayoutName);
                Assert.False(model.DeleteLayoutTabs(layoutTab));
                Assert.Equal(layoutCountBefore, model.Document.Spaces.Count(s => !s.IsModel));
                Assert.False(model.CopyLayoutTabs(new[] { originalLayoutName }, null));
                Assert.Equal(layoutCountBefore, model.Document.Spaces.Count(s => !s.IsModel));
                Assert.False(model.MoveLayoutTabs(new[] { originalLayoutName }, null));

                // 3. Xrefs.RunWithAnswers
                model.RunWithAnswers("-XREF", "?");
                Assert.False(model.IsCommandRunning);

                // 4. DropFromDesignCenter (layer copy)
                string dragText = DesignCenterDrag.Write(sourceFile, CadDesignCenterKind.Layers, new[] { "DC_LAYER" });
                Assert.False(model.DropFromDesignCenter(dragText, null));
                Assert.DoesNotContain(model.Document.Database.LayerTable, l => l.Name == "DC_LAYER");

                // 5. ObjectMenus: SaveDimensionStyleOf
                model.Document.Selection.Set(new[] { dim.Handle });
                IReadOnlyList<CadMenuItemViewModel> menu = model.CanvasMenu();
                CadMenuItemViewModel dimStyleMenu = menu.First(i => i.Header == "Dimension Style");
                CadMenuItemViewModel saveNewStyle = dimStyleMenu.Items.First(i => i.Header == "Save as New Style...");
                saveNewStyle.Command.Execute(null);

                List<string> added = model.History.Skip(historyBefore).ToList();
                Assert.DoesNotContain(added, l => l.Contains("Unknown command"));
                Assert.False(model.IsCommandRunning);

                model.CancelOpening();
                allowDisplay.Set();
                PumpUntil(() => opening.IsCompleted);
            });
        }

        // ---- Row 45: RunTitleSearchResult(null) header skip + PickIsoplane single undo step ----

        [Fact]
        public void Row45_RunTitleSearchResultNull_SkipsSystemVariablesHeader()
        {
            var model = new MainViewModel();
            model.NewDrawing();
            model.ApplySettings(new GlobalSettings { SeparateSystemVariables = true });

            model.TitleSearchText = "AUNIT";
            Assert.NotEmpty(model.TitleSearchResults);
            Assert.True(model.TitleSearchResults[0].IsHeader);

            Assert.True(model.RunTitleSearchResult(null));
            Assert.True(model.IsCommandRunning);
            Assert.Equal(string.Empty, model.TitleSearchText);
        }

        [Fact]
        public void Row45_PickIsoplaneFromRectangularSnap_UndoesInOneStep()
        {
            var model = new MainViewModel();
            model.NewDrawing();

            Assert.Equal("0", model.Session.Registry.FindVariable("SNAPSTYL").GetValue(model.Session));
            Assert.Equal("0", model.Session.Registry.FindVariable("SNAPISOPAIR").GetValue(model.Session));

            IReadOnlyList<CadMenuItemViewModel> menu = model.IsoDraftMenu();
            menu.Single(i => i.Header == "Isoplane Right").Command.Execute(null);

            Assert.Equal("1", model.Session.Registry.FindVariable("SNAPSTYL").GetValue(model.Session));
            Assert.Equal("2", model.Session.Registry.FindVariable("SNAPISOPAIR").GetValue(model.Session));

            // One single Undo must restore both SNAPSTYL and SNAPISOPAIR.
            model.UndoCommand.Execute(null);

            Assert.Equal("0", model.Session.Registry.FindVariable("SNAPSTYL").GetValue(model.Session));
            Assert.Equal("0", model.Session.Registry.FindVariable("SNAPISOPAIR").GetValue(model.Session));
        }

        // ---- Row 46: MainViewModel.PluginSettings multithreaded races ----

        [Fact]
        public void Row46_SetPluginSettings_WhenSecondSettingThrows_SetsNoneAndSaysWhich()
        {
            string settingsPath = Path.Combine(_folder.FullPath, "settings.json");
            var model = new MainViewModel { SettingsPath = settingsPath };
            var target = new ThrowingSecondSettingTarget();
            CadPluginSetting first = MakePropertySetting(target, nameof(ThrowingSecondSettingTarget.First));
            CadPluginSetting second = MakePropertySetting(target, nameof(ThrowingSecondSettingTarget.Second));

            // lo1 (the partial apply this test pinned until then): the first value is put back when the second is refused
            PluginSettingRefusedException refusal = Assert.Throws<PluginSettingRefusedException>(() =>
                model.SetPluginSettings(
                    "Demo",
                    new[]
                    {
                        new KeyValuePair<CadPluginSetting, object>(first, "updated"),
                        new KeyValuePair<CadPluginSetting, object>(second, "boom"),
                    }
                )
            );

            Assert.Same(second, refusal.Setting);
            Assert.Equal("The setting Second refused its value: refused on write", refusal.Message);
            Assert.Equal("initial", target.First);
            Assert.Equal("ok", target.Second);
            Assert.DoesNotContain("Demo/First=updated", model.Settings.PluginSettings);
            Assert.DoesNotContain("Demo/First=updated", GlobalSettings.Load(settingsPath).PluginSettings);
        }

        [Fact]
        public void Row46_SetPluginSettings_WhenALaterSettingThrows_PutsBackWhatTheSettingsHeldBefore()
        {
            string settingsPath = Path.Combine(_folder.FullPath, "settings.json");
            var model = new MainViewModel { SettingsPath = settingsPath };
            var target = new ThrowingSecondSettingTarget();
            CadPluginSetting first = MakePropertySetting(target, nameof(ThrowingSecondSettingTarget.First));
            CadPluginSetting second = MakePropertySetting(target, nameof(ThrowingSecondSettingTarget.Second));
            model.SetPluginSettings(
                "Demo",
                new[]
                {
                    new KeyValuePair<CadPluginSetting, object>(first, "kept"),
                    new KeyValuePair<CadPluginSetting, object>(second, "fine"),
                }
            );

            Assert.Throws<PluginSettingRefusedException>(() =>
                model.SetPluginSettings(
                    "Demo",
                    new[]
                    {
                        new KeyValuePair<CadPluginSetting, object>(first, "changed"),
                        new KeyValuePair<CadPluginSetting, object>(second, "boom"),
                    }
                )
            );

            Assert.Equal("kept", target.First);
            Assert.Equal("fine", target.Second);
            Assert.Contains("Demo/First=kept", model.Settings.PluginSettings);
            Assert.DoesNotContain("Demo/First=changed", model.Settings.PluginSettings);
            Assert.Contains("Demo/First=kept", GlobalSettings.Load(settingsPath).PluginSettings);
        }

        [Fact]
        public void Row46_SetPluginSettings_WhenASetterThrowsAnythingButAFatalError_IsARefusalToo()
        {
            string settingsPath = Path.Combine(_folder.FullPath, "settings.json");
            var model = new MainViewModel { SettingsPath = settingsPath };
            var target = new InvalidSecondSettingTarget();
            CadPluginSetting first = MakePropertySetting(target, nameof(InvalidSecondSettingTarget.First));
            CadPluginSetting second = MakePropertySetting(target, nameof(InvalidSecondSettingTarget.Second));

            // an exception that is no ArgumentException is the same refusal, in its own words, and sets none
            PluginSettingRefusedException refusal = Assert.Throws<PluginSettingRefusedException>(() =>
                model.SetPluginSettings(
                    "Demo",
                    new[]
                    {
                        new KeyValuePair<CadPluginSetting, object>(first, "updated"),
                        new KeyValuePair<CadPluginSetting, object>(second, "boom"),
                    }
                )
            );

            Assert.Same(second, refusal.Setting);
            Assert.Equal("The setting Second refused its value: the plugin is busy", refusal.Message);
            Assert.Equal("initial", target.First);
            Assert.DoesNotContain("Demo/First=updated", model.Settings.PluginSettings);

            // and OK in the dialog shows it on its row, never throwing
            using (var dialog = new PluginSettingsViewModel(model, "Demo", "A test plugin", new[] { first, second }))
            {
                dialog.Rows[0].Text = "updated";
                dialog.Rows[1].Text = "boom";

                Assert.False(dialog.Apply());
                Assert.Equal("The setting Second refused its value: the plugin is busy", dialog.Rows[1].Error);
            }
        }

        [Fact]
        public void Row46_PluginSettingsOk_WhenAPluginRefusesAValue_ShowsItOnItsRowAndKeepsTheDialogOpen()
        {
            string settingsPath = Path.Combine(_folder.FullPath, "settings.json");
            var model = new MainViewModel { SettingsPath = settingsPath };
            var target = new ThrowingSecondSettingTarget();
            CadPluginSetting first = MakePropertySetting(target, nameof(ThrowingSecondSettingTarget.First));
            CadPluginSetting second = MakePropertySetting(target, nameof(ThrowingSecondSettingTarget.Second));

            using (var dialog = new PluginSettingsViewModel(model, "Demo", "A test plugin", new[] { first, second }))
            {
                dialog.Rows[0].Text = "updated";
                dialog.Rows[1].Text = "boom";
                Assert.True(dialog.CanApply);

                Assert.False(dialog.Apply());

                Assert.False(dialog.CanApply);
                Assert.Equal(string.Empty, dialog.Rows[0].Error);
                Assert.Equal("The setting Second refused its value: refused on write", dialog.Rows[1].Error);
                Assert.Equal("initial", target.First);

                // a value the plugin takes clears it, and OK applies both
                dialog.Rows[1].Text = "fine";
                Assert.True(dialog.CanApply);
                Assert.True(dialog.Apply());
                Assert.Equal("updated", target.First);
                Assert.Equal("fine", target.Second);
            }
        }

        [Fact]
        public void Row46_BackgroundPluginSettingWrite_ConcurrentWithApplySettings_IsNotLost()
        {
            string settingsPath = Path.Combine(_folder.FullPath, "settings.json");

            OnStaWithShutdown(() =>
            {
                var model = new MainViewModel { SettingsPath = settingsPath };
                FieldInfo dispatcherField = typeof(MainViewModel).GetField(
                    "_pythonDispatcher",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );
                Assert.NotNull(dispatcherField);
                dispatcherField.SetValue(model, Dispatcher.CurrentDispatcher);

                CadPluginSettingEntry entry = CadPluginSettingEntry.From(
                    RemoteJson.Parse("{\"name\":\"height\",\"kind\":\"number\",\"default\":2.5}"),
                    1,
                    new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                );
                CadPluginSetting setting = model.PluginSettingStore.Declare("ToolA", new[] { entry })[0];

                // Simulate GlobalSettingsViewModel.Apply(): clone settings BEFORE background tool writes,
                // then background tool writes on a worker thread (posting SavePluginSettings to dispatcher),
                // then UI thread calls ApplySettings(staleClone) before the posted Background callback runs.
                GlobalSettings staleClone = model.Settings.Clone();
                staleClone.PickboxPixels = 9;

                var wrote = new ManualResetEventSlim(false);
                var worker = new Thread(() =>
                {
                    setting.Value = 7.5;
                    wrote.Set();
                });
                worker.Start();
                Assert.True(wrote.Wait(TimeSpan.FromSeconds(5)));
                WpfTestSync.JoinOrFail(worker);

                // ApplySettings runs on UI thread before the Background-priority save callback runs.
                model.ApplySettings(staleClone);

                Assert.Equal(9, model.Settings.PickboxPixels);
                Assert.Contains("ToolA/height=7.5", model.Settings.PluginSettings);

                // Concurrent loop: background tool writes while UI repeatedly calls ApplySettings.
                const int Iterations = 40;
                using (var startGate = new ManualResetEventSlim(false))
                {
                    var writer = new Thread(() =>
                    {
                        startGate.Wait(WpfTestSync.GenerousTimeout);

                        for (int i = 1; i <= Iterations; i++)
                        {
                            setting.Value = 10.0 + i;
                        }
                    });
                    writer.Start();
                    startGate.Set();

                    for (int i = 0; i < Iterations; i++)
                    {
                        GlobalSettings next = model.Settings.Clone();
                        next.PickboxPixels = 5 + (i % 4);
                        model.ApplySettings(next);
                    }

                    WpfTestSync.JoinOrFail(writer);
                }

                string expectedFinal =
                    "ToolA/height=" + (10 + Iterations).ToString(System.Globalization.CultureInfo.InvariantCulture);
                Assert.Contains(expectedFinal, model.Settings.PluginSettings);
            });
        }

        // ---- Row 70: ShowDocument(null) NRE + deterministic OrderBy tie-break ----

        [Fact]
        public void Row70_ShowDocumentNull_AfterClosingSavedFile_ReturnsFalseWithoutThrowing()
        {
            string room = _folder.Write("room.dxf", TestFiles.Room(out _, out _));
            var model = new MainViewModel();
            Assert.True(model.Open(room));
            Assert.True(model.CloseDocument());

            // Closed on-disk file stays in _files with Document == null; ShowDocument(null) must not match it.
            Assert.False(model.ShowDocument(null));
            Assert.Null(model.Document);
        }

        // ---- Helpers ----

        private sealed class ThrowingSecondSettingTarget
        {
            private string _second = "ok";

            [CadSetting("First")]
            public string First { get; set; } = "initial";

            [CadSetting("Second")]
            public string Second
            {
                get => _second;
                set
                {
                    if (value == "boom")
                    {
                        throw new ArgumentException("refused on write");
                    }

                    _second = value;
                }
            }
        }

        private sealed class InvalidSecondSettingTarget
        {
            private string _second = "ok";

            [CadSetting("First")]
            public string First { get; set; } = "initial";

            [CadSetting("Second")]
            public string Second
            {
                get => _second;
                set
                {
                    if (value == "boom")
                    {
                        throw new InvalidOperationException("the plugin is busy");
                    }

                    _second = value;
                }
            }
        }

        private static CadPluginSetting MakePropertySetting(object target, string propertyName)
        {
            PropertyInfo prop = target.GetType().GetProperty(propertyName);
            var attr = prop.GetCustomAttribute<CadSettingAttribute>();
            return new CadPluginSetting(prop, target, attr, CadSettingKind.Text);
        }

        private static void OnStaWithShutdown(Action test) =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                try
                {
                    test();
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });

        private static void PumpUntil(Func<bool> condition)
        {
            DateTime end = DateTime.UtcNow.AddSeconds(15);

            while (!condition() && DateTime.UtcNow < end)
            {
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(
                    DispatcherPriority.Background,
                    new Action(() => frame.Continue = false)
                );
                Dispatcher.PushFrame(frame);
                Thread.Sleep(5);
            }

            Assert.True(condition(), "Condition did not become true within 15 seconds.");
        }
    }
}
