using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Buttons and menu items bound to a <see cref="DelegateCommand"/> update <see cref="UIElement.IsEnabled"/> when the state
    /// read by the command's CanExecute changes, without relying on <see cref="CommandManager.RequerySuggested"/> (UI-01).
    /// </summary>
    public sealed class CommandCanExecuteChangedTests
    {
        [Fact]
        public void DesignCenter_BackForwardAndUpButtons_FollowNavigationState()
        {
            OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    string sub = Path.Combine(folder.FullPath, "sub");
                    Directory.CreateDirectory(Path.Combine(sub, "deeper"));
                    var model = new MainViewModel();
                    var dc = new DesignCenterViewModel(model, new[] { folder.FullPath });

                    var back = BoundButton(dc, nameof(DesignCenterViewModel.BackCommand));
                    var forward = BoundButton(dc, nameof(DesignCenterViewModel.ForwardCommand));
                    var up = BoundButton(dc, nameof(DesignCenterViewModel.UpCommand));

                    Assert.False(dc.BackCommand.CanExecute(null));
                    Assert.False(back.IsEnabled);
                    Assert.False(forward.IsEnabled);
                    Assert.False(up.IsEnabled);

                    Assert.True(dc.NavigateTo(folder.FullPath, null));
                    Pump();
                    Assert.False(dc.BackCommand.CanExecute(null));
                    Assert.False(back.IsEnabled);
                    Assert.True(dc.UpCommand.CanExecute(null));
                    Assert.True(up.IsEnabled);

                    Assert.True(dc.NavigateTo(sub, null));
                    Pump();
                    Assert.True(dc.BackCommand.CanExecute(null));
                    Assert.True(back.IsEnabled);
                    Assert.False(forward.IsEnabled);

                    dc.Back();
                    Pump();
                    Assert.False(dc.BackCommand.CanExecute(null));
                    Assert.False(back.IsEnabled);
                    Assert.True(dc.ForwardCommand.CanExecute(null));
                    Assert.True(forward.IsEnabled);

                    dc.Forward();
                    Pump();
                    Assert.True(dc.BackCommand.CanExecute(null));
                    Assert.True(back.IsEnabled);
                    Assert.False(dc.ForwardCommand.CanExecute(null));
                    Assert.False(forward.IsEnabled);

                    dc.Tab = "Open Drawings";
                    Pump();
                    Assert.False(dc.UpCommand.CanExecute(null));
                    Assert.False(up.IsEnabled);
                }
            });
        }

        [Fact]
        public void VisibilityStates_NewRenameDeleteMoveAndSetCurrentButtons_FollowNameSelectionAndOrder()
        {
            OnSta(() =>
            {
                CadDocument document = BlockDocument();
                var model = new MainViewModel();
                model.OpenDocument(document);
                model.Execute("-BEDIT");
                model.Execute("DOOR_900");

                var vsNoStates = new VisibilityStatesViewModel(document);
                var newNoStates = BoundButton(vsNoStates, nameof(VisibilityStatesViewModel.NewCommand));
                Assert.Empty(vsNoStates.States);
                Assert.False(newNoStates.IsEnabled);

                vsNoStates.Name = "State1";
                Pump();
                Assert.True(vsNoStates.NewCommand.CanExecute(null));
                Assert.True(newNoStates.IsEnabled);

                model.StartCommand("BPARAMETER");
                model.Execute("Visibility");
                model.Execute("50,-20");

                var vs = new VisibilityStatesViewModel(document);
                var newButton = BoundButton(vs, nameof(VisibilityStatesViewModel.NewCommand));
                var renameButton = BoundButton(vs, nameof(VisibilityStatesViewModel.RenameCommand));
                var deleteButton = BoundButton(vs, nameof(VisibilityStatesViewModel.DeleteCommand));
                var moveUpButton = BoundButton(vs, nameof(VisibilityStatesViewModel.MoveUpCommand));
                var moveDownButton = BoundButton(vs, nameof(VisibilityStatesViewModel.MoveDownCommand));
                var setCurrentButton = BoundButton(vs, nameof(VisibilityStatesViewModel.SetCurrentCommand));

                Assert.Equal(new[] { "VisibilityState0" }, vs.States);
                Assert.True(newButton.IsEnabled);
                Assert.True(renameButton.IsEnabled);
                Assert.True(deleteButton.IsEnabled);
                Assert.True(setCurrentButton.IsEnabled);
                Assert.False(moveUpButton.IsEnabled);
                Assert.False(moveDownButton.IsEnabled);

                vs.Name = "State2";
                Pump();
                vs.NewCommand.Execute(null);
                Pump();
                Assert.Equal(new[] { "VisibilityState0", "State2" }, vs.States);
                Assert.Equal("State2", vs.Selected);
                Assert.True(vs.MoveUpCommand.CanExecute(null));
                Assert.True(moveUpButton.IsEnabled);
                Assert.False(moveDownButton.IsEnabled);

                vs.MoveUpCommand.Execute(null);
                Pump();
                Assert.Equal(new[] { "State2", "VisibilityState0" }, vs.States);
                Assert.False(moveUpButton.IsEnabled);
                Assert.True(moveDownButton.IsEnabled);

                vs.Name = "";
                Pump();
                Assert.False(newButton.IsEnabled);
                Assert.False(renameButton.IsEnabled);
            });
        }

        [Fact]
        public void Paragraph_AddModifyAndRemoveButtons_FollowPositionTextAndSelectedStop()
        {
            OnSta(() =>
            {
                var editor = new CadMTextEditor("Hello", 2.5, CadMTextFrame.Of(100.0));
                var vm = new ParagraphViewModel(editor, 100.0);

                var addButton = BoundButton(vm, nameof(ParagraphViewModel.AddCommand));
                var modifyButton = BoundButton(vm, nameof(ParagraphViewModel.ModifyCommand));
                var removeButton = BoundButton(vm, nameof(ParagraphViewModel.RemoveCommand));

                Assert.False(addButton.IsEnabled);
                Assert.False(modifyButton.IsEnabled);
                Assert.False(removeButton.IsEnabled);

                vm.PositionText = "25";
                Pump();
                Assert.True(vm.AddCommand.CanExecute(null));
                Assert.True(addButton.IsEnabled);
                Assert.False(modifyButton.IsEnabled);
                Assert.False(removeButton.IsEnabled);

                vm.AddCommand.Execute(null);
                Pump();
                Assert.Single(vm.Stops);
                Assert.NotNull(vm.SelectedStop);
                Assert.True(vm.ModifyCommand.CanExecute(null));
                Assert.True(modifyButton.IsEnabled);
                Assert.True(vm.RemoveCommand.CanExecute(null));
                Assert.True(removeButton.IsEnabled);

                vm.SelectedStop = null;
                vm.PositionText = "";
                Pump();
                Assert.False(addButton.IsEnabled);
                Assert.False(modifyButton.IsEnabled);
                Assert.False(removeButton.IsEnabled);

                vm.SelectedStop = vm.Stops[0];
                Pump();
                Assert.True(addButton.IsEnabled);
                Assert.True(modifyButton.IsEnabled);
                Assert.True(removeButton.IsEnabled);
            });
        }

        [Fact]
        public void ExternalReferences_ToolbarButtonsAndChangePathMenuItems_FollowSelectionAndDocument()
        {
            OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    DxfDatabase child = CadTemplate.CreateMetric();
                    child.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
                    string childPath = folder.Write("child.dxf", child);

                    var model = new MainViewModel();
                    Assert.True(model.Open(folder.Write("host.dxf", CadTemplate.CreateMetric())));
                    foreach (
                        string answer in new[]
                        {
                            "-XREF",
                            "A",
                            childPath,
                            "0,0",
                            string.Empty,
                            string.Empty,
                            string.Empty,
                        }
                    )
                    {
                        model.Execute(answer);
                    }

                    var xref = new ExternalReferencesViewModel(model);
                    xref.Selected = xref.Rows[0];

                    var openBtn = BoundButton(xref, nameof(ExternalReferencesViewModel.OpenCommand));
                    var unloadBtn = BoundButton(xref, nameof(ExternalReferencesViewModel.UnloadCommand));
                    var reloadBtn = BoundButton(xref, nameof(ExternalReferencesViewModel.ReloadCommand));
                    var detachBtn = BoundButton(xref, nameof(ExternalReferencesViewModel.DetachCommand));
                    var bindBtn = BoundButton(xref, nameof(ExternalReferencesViewModel.BindCommand));
                    var attachBtn = BoundButton(xref, nameof(ExternalReferencesViewModel.AttachDxfCommand));
                    var absItem = BoundMenuItem(xref, nameof(ExternalReferencesViewModel.MakeAbsoluteCommand));
                    var relItem = BoundMenuItem(xref, nameof(ExternalReferencesViewModel.MakeRelativeCommand));
                    var noneItem = BoundMenuItem(xref, nameof(ExternalReferencesViewModel.RemovePathCommand));

                    Assert.False(openBtn.IsEnabled);
                    Assert.False(unloadBtn.IsEnabled);
                    Assert.False(reloadBtn.IsEnabled);
                    Assert.False(detachBtn.IsEnabled);
                    Assert.False(bindBtn.IsEnabled);
                    Assert.False(absItem.IsEnabled);
                    Assert.False(relItem.IsEnabled);
                    Assert.False(noneItem.IsEnabled);
                    Assert.True(attachBtn.IsEnabled);

                    xref.Selected = xref.Rows[1];
                    Pump();
                    Assert.True(openBtn.IsEnabled);
                    Assert.True(unloadBtn.IsEnabled);
                    Assert.True(reloadBtn.IsEnabled);
                    Assert.True(detachBtn.IsEnabled);
                    Assert.True(bindBtn.IsEnabled);
                    Assert.True(absItem.IsEnabled);
                    Assert.True(relItem.IsEnabled);
                    Assert.True(noneItem.IsEnabled);

                    xref.Selected = xref.Rows[0];
                    Pump();
                    Assert.False(absItem.IsEnabled);
                    Assert.False(relItem.IsEnabled);
                    Assert.False(noneItem.IsEnabled);
                    Assert.False(bindBtn.IsEnabled);

                    model.AskSaveChanges = _ => CadSaveChoice.DontSave;
                    Assert.True(model.CloseDocument(model.Document));
                    xref.Refresh();
                    Pump();
                    Assert.False(attachBtn.IsEnabled);
                }
            });
        }

        [Fact]
        public void ParametricRibbon_SettingsButton_BecomesEnabledWhenDrawingOpens()
        {
            OnSta(() =>
            {
                var model = new MainViewModel();
                var ribbon = (ParametricRibbonViewModel)model.ParametricTab.TabContent;
                var settingsBtn = BoundButton(ribbon, nameof(ParametricRibbonViewModel.SettingsCommand));

                Assert.False(ribbon.SettingsCommand.CanExecute(null));
                Assert.False(settingsBtn.IsEnabled);

                CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "plan.dxf");
                model.OpenDocument(document);
                Pump();

                Assert.True(ribbon.SettingsCommand.CanExecute(null));
                Assert.True(settingsBtn.IsEnabled);

                model.AskSaveChanges = _ => CadSaveChoice.DontSave;
                Assert.True(model.CloseDocument(document));
                Pump();

                Assert.False(ribbon.SettingsCommand.CanExecute(null));
                Assert.False(settingsBtn.IsEnabled);
            });
        }

        [Fact]
        public void ParametersPalette_NewAndDeleteButtons_FollowDocumentAndSelection_AndNewWithNullDocumentIsSafe()
        {
            OnSta(() =>
            {
                var palette = new ParametersPaletteViewModel();
                var newBtn = BoundButton(palette, nameof(ParametersPaletteViewModel.NewCommand));
                var deleteBtn = BoundButton(palette, nameof(ParametersPaletteViewModel.DeleteCommand));

                Assert.False(newBtn.IsEnabled);
                Assert.False(deleteBtn.IsEnabled);
                palette.NewCommand.Execute(null);

                CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "params.dxf");
                palette.Document = document;
                Pump();
                Assert.True(palette.NewCommand.CanExecute(null));
                Assert.True(newBtn.IsEnabled);
                Assert.False(deleteBtn.IsEnabled);

                palette.NewCommand.Execute(null);
                palette.Selected = palette.Rows.Single();
                Pump();
                Assert.True(deleteBtn.IsEnabled);

                palette.Document = null;
                Pump();
                Assert.False(palette.NewCommand.CanExecute(null));
                Assert.False(newBtn.IsEnabled);
                Assert.False(palette.DeleteCommand.CanExecute(null));
                Assert.False(deleteBtn.IsEnabled);
            });
        }

        [Fact]
        public void PropertiesLauncher_Button_FollowsHasDocument()
        {
            OnSta(() =>
            {
                var model = new MainViewModel();
                var launcherBtn = BoundButton(model, nameof(MainViewModel.PropertiesLauncherCommand));

                Assert.False(model.PropertiesLauncherCommand.CanExecute(null));
                Assert.False(launcherBtn.IsEnabled);

                CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "props.dxf");
                model.OpenDocument(document);
                Pump();

                Assert.True(model.PropertiesLauncherCommand.CanExecute(null));
                Assert.True(launcherBtn.IsEnabled);

                model.AskSaveChanges = _ => CadSaveChoice.DontSave;
                Assert.True(model.CloseDocument(document));
                Pump();

                Assert.False(model.PropertiesLauncherCommand.CanExecute(null));
                Assert.False(launcherBtn.IsEnabled);
            });
        }

        [Fact]
        public void TableStyleModify_FormatButton_BecomesEnabledWhenShowDataFormatIsSet()
        {
            OnSta(() =>
            {
                var model = new MainViewModel();
                var document = CadDocument.From(CadTemplate.CreateMetric(), "tables.dxf");
                model.OpenDocument(document);
                model.ShowInsertTable = dialog =>
                {
                    dialog.Ok();
                    return true;
                };
                model.Execute("TABLE");
                model.Execute("0,0");
                model.Escape();

                var modify = new TableStyleModifyViewModel(document, "Standard", false);
                var formatBtn = BoundButton(modify, nameof(TableStyleModifyViewModel.FormatCommand));

                Assert.False(modify.FormatCommand.CanExecute(null));
                Assert.False(formatBtn.IsEnabled);

                modify.ShowDataFormat = _ => false;
                Pump();

                Assert.True(modify.FormatCommand.CanExecute(null));
                Assert.True(formatBtn.IsEnabled);
            });
        }

        private static CadDocument BlockDocument()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var door = new DxfBlockTableRecord { Name = "DOOR_900", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(door);
            door.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(900, 0, 0)));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(1000, 0, 0), door));
            return CadDocument.From(database, "plan.dxf");
        }

        private static Button BoundButton(object dataContext, string commandProperty)
        {
            var button = new Button { DataContext = dataContext };
            button.SetBinding(Button.CommandProperty, new Binding(commandProperty));
            return button;
        }

        private static MenuItem BoundMenuItem(object dataContext, string commandProperty)
        {
            var item = new MenuItem { DataContext = dataContext };
            item.SetBinding(MenuItem.CommandProperty, new Binding(commandProperty));
            return item;
        }

        private static void Pump() =>
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));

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

            if (failure != null)
            {
                throw new Xunit.Sdk.XunitException(failure.ToString());
            }
        }
    }
}
