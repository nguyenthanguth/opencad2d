using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Layer - Current Layer Off, asked where the window turns the current layer off (the Layer manager's On box and Isolate,
    /// the light bulb of the Layer box), with the answer given here in place of the window.
    /// </summary>
    public sealed class LayerCurrentOffTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();
        private int _asked;
        private bool? _answer = false;
        private bool _always;

        public void Dispose() => _folder.Dispose();

        /// <summary>A drawing of the layers 0, the current one, WALLS and DOORS.</summary>
        private MainViewModel Opened()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLS", ColorIndex = 1 });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "DOORS", ColorIndex = 2 });
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Assert.True(model.Open(_folder.Write("layers.dxf", db)));
            model.AskTurnCurrentLayerOff = question =>
            {
                _asked++;
                question.AlwaysPerform = _always;
                return _answer;
            };
            return model;
        }

        private static bool IsOn(MainViewModel model, string name) => !model.Document.Database.LayerTable[name].IsOff;

        private static LayerRowViewModel Row(LayerManagerViewModel manager, string name) =>
            manager.Rows.Single(r => r.Name == name);

        [Theory]
        [InlineData(false)]
        [InlineData(null)]
        public void TheOnBoxOfTheCurrentLayer_KeptOn_ChangesNothing(bool? answer)
        {
            MainViewModel model = Opened();
            _answer = answer;
            using (LayerManagerViewModel manager = model.CreateLayerManager())
            {
                LayerRowViewModel row = Row(manager, "0");
                int raised = 0;
                row.PropertyChanged += (s, e) => raised += e.PropertyName == nameof(row.IsOn) ? 1 : 0;

                row.IsOn = false;

                Assert.Equal(1, _asked);
                Assert.True(IsOn(model, "0"));
                Assert.Equal(1, raised);
                Assert.False(model.Document.CanUndo);
            }
        }

        [Fact]
        public void TheOnBoxOfTheCurrentLayer_TurnedOff_AndNotAskedToTurnItOnAgain()
        {
            MainViewModel model = Opened();
            _answer = true;
            using (LayerManagerViewModel manager = model.CreateLayerManager())
            {
                Row(manager, "0").IsOn = false;
                Assert.False(IsOn(model, "0"));

                Row(manager, "0").IsOn = true;
                Row(manager, "WALLS").IsOn = false;

                Assert.Equal(1, _asked);
                Assert.True(IsOn(model, "0"));
                Assert.False(IsOn(model, "WALLS"));
            }
        }

        [Theory]
        [InlineData("0")]
        [InlineData("WALLS")]
        public void SeveralChosen_KeptOn_TurnsTheOthersOff_InOneUndoStep(string clicked)
        {
            MainViewModel model = Opened();
            using (LayerManagerViewModel manager = model.CreateLayerManager())
            {
                Row(manager, "0").IsChosen = true;
                Row(manager, "WALLS").IsChosen = true;
                Row(manager, "DOORS").IsChosen = true;

                Row(manager, clicked).IsOn = false;

                Assert.Equal(1, _asked);
                Assert.True(IsOn(model, "0"));
                Assert.False(IsOn(model, "WALLS"));
                Assert.False(IsOn(model, "DOORS"));
                Assert.True(model.Document.Undo());
                Assert.True(IsOn(model, "WALLS"));
                Assert.True(IsOn(model, "DOORS"));
                Assert.False(model.Document.CanUndo);
            }
        }

        [Fact]
        public void TwoChosen_KeptOn_TurnsTheOtherOff()
        {
            MainViewModel model = Opened();
            using (LayerManagerViewModel manager = model.CreateLayerManager())
            {
                Row(manager, "0").IsChosen = true;
                Row(manager, "WALLS").IsChosen = true;

                Row(manager, "0").IsOn = false;

                Assert.True(IsOn(model, "0"));
                Assert.False(IsOn(model, "WALLS"));
                Assert.True(IsOn(model, "DOORS"));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void KeptOn_WithTheOthersAlreadyOff_LeavesNoUndoStep(bool third)
        {
            MainViewModel model = Opened();
            model.Document.Database.LayerTable["WALLS"].IsOff = true;
            model.Document.Database.LayerTable["DOORS"].IsOff = true;
            using (LayerManagerViewModel manager = model.CreateLayerManager())
            {
                Row(manager, "0").IsChosen = true;
                Row(manager, "WALLS").IsChosen = true;
                Row(manager, "DOORS").IsChosen = third;

                Row(manager, "0").IsOn = false;

                Assert.Equal(1, _asked);
                Assert.True(IsOn(model, "0"));
                Assert.False(model.Document.CanUndo);
            }
        }

        [Fact]
        public void TheQuestion_ShowsTheFocusedChoiceAlone_AndNamesItsControls()
        {
            OnSta(() =>
            {
                var window = new LayerCurrentOffWindow(new LayerCurrentOffViewModel());
                var off = (Button)window.FindName("OffButton");
                var keep = (Button)window.FindName("KeepButton");

                string Frame(Button button)
                {
                    var root = (FrameworkElement)window.Content;
                    root.Measure(new Size(480, double.PositiveInfinity));
                    root.Arrange(new Rect(root.DesiredSize));
                    root.UpdateLayout();
                    var chrome = (Border)button.Template.FindName("Chrome", button);
                    return ((SolidColorBrush)chrome.BorderBrush).Color.ToString();
                }

                const string accent = "#FF3D9BFF";
                Assert.Same(keep, FocusManager.GetFocusedElement(window));
                Assert.Equal(accent, Frame(keep));
                Assert.NotEqual(accent, Frame(off));

                FocusManager.SetFocusedElement(window, off);
                Assert.Equal(accent, Frame(off));
                Assert.NotEqual(accent, Frame(keep));

                Assert.Equal("Turn the current layer off", AutomationProperties.GetName(off));
                Assert.Equal("Keep the current layer on", AutomationProperties.GetName(keep));
                Assert.Equal(
                    "Always perform my current choice",
                    AutomationProperties.GetName((CheckBox)window.FindName("AlwaysBox"))
                );

                var unsaved = new MTextUnsavedChangesWindow(new MTextUnsavedChangesViewModel());
                Assert.Equal(
                    "Always perform my current choice",
                    AutomationProperties.GetName((CheckBox)unsaved.FindName("AlwaysBox"))
                );
            });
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
                catch (Exception e)
                {
                    failure = e;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                throw new Exception("The STA test failed.", failure);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void IsolatingOtherLayers_AsksAboutTheCurrentOne(bool turnOff)
        {
            MainViewModel model = Opened();
            _answer = turnOff;
            using (LayerManagerViewModel manager = model.CreateLayerManager())
            {
                Row(manager, "WALLS").IsChosen = true;

                manager.IsolateCommand.Execute(null);

                Assert.Equal(1, _asked);
                Assert.Equal(!turnOff, IsOn(model, "0"));
                Assert.True(IsOn(model, "WALLS"));
                Assert.False(IsOn(model, "DOORS"));
            }
        }

        [Fact]
        public void TheBulbOfTheLayerBox_AsksForTheCurrentLayerOnly()
        {
            MainViewModel model = Opened();

            model.ToggleLayerOnCommand.Execute(model.Layers.Single(l => l.Name == "0"));
            Assert.Equal(1, _asked);
            Assert.True(IsOn(model, "0"));
            Assert.False(model.Document.CanUndo);

            model.ToggleLayerOnCommand.Execute(model.Layers.Single(l => l.Name == "WALLS"));
            Assert.Equal(1, _asked);
            Assert.False(IsOn(model, "WALLS"));

            _answer = true;
            model.ToggleLayerOnCommand.Execute(model.Layers.Single(l => l.Name == "0"));
            Assert.Equal(2, _asked);
            Assert.False(IsOn(model, "0"));

            // Turning it back on asks nothing.
            model.ToggleLayerOnCommand.Execute(model.Layers.Single(l => l.Name == "0"));
            Assert.Equal(2, _asked);
            Assert.True(IsOn(model, "0"));
        }

        [Theory]
        [InlineData(true, "Yes")]
        [InlineData(false, "No")]
        public void AlwaysPerformMyCurrentChoice_IsKeptAndSaved_AndNotAskedAgain(bool turnOff, string kept)
        {
            MainViewModel model = Opened();
            _answer = turnOff;
            _always = true;

            model.ToggleLayerOnCommand.Execute(model.Layers.Single(l => l.Name == "0"));

            Assert.Equal(kept, model.Settings.CurrentLayerOff);
            Assert.Equal(kept, GlobalSettings.Load(model.SettingsPath).CurrentLayerOff);
            Assert.True(model.Document.CanUndo == turnOff);

            if (turnOff)
            {
                model.Document.Undo();
            }

            model.ToggleLayerOnCommand.Execute(model.Layers.Single(l => l.Name == "0"));
            Assert.Equal(1, _asked);
            Assert.Equal(!turnOff, IsOn(model, "0"));
        }

        [Fact]
        public void ClosingTheQuestion_IsNeverRemembered()
        {
            MainViewModel model = Opened();
            _answer = null;
            _always = true;

            model.ToggleLayerOnCommand.Execute(model.Layers.Single(l => l.Name == "0"));

            Assert.True(IsOn(model, "0"));
            Assert.Equal("Ask", model.Settings.CurrentLayerOff);
            Assert.False(File.Exists(model.SettingsPath));
        }

        [Fact]
        public void HiddenMessages_ListTheAnswerKept_TickingAsksAgain_AndCancelKeepsIt()
        {
            MainViewModel model = Opened();
            GlobalSettings settings = model.Settings.Clone();
            settings.CurrentLayerOff = "No";
            model.ApplySettings(settings);
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("System");

            dialog.BeginSubDialog(OptionsSubDialog.HiddenMessages);
            HiddenMessageNode node = dialog.HiddenMessages.Messages.Single(m => m.Title == "Current Layer Off");
            Assert.Equal("Layer", node.Group.Title);
            Assert.Equal(false, node.IsChecked);
            Assert.Equal("hidden: always keep the current layer on", node.Detail);
            node.IsChecked = true;
            Assert.Equal("Ask", dialog.Working.CurrentLayerOff);

            dialog.EndSubDialog(false);
            Assert.Equal("No", dialog.Working.CurrentLayerOff);
        }
    }
}
