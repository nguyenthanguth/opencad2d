using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenCAD2D.UnitTest;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The system variables a dialog changes are told once each, after OK or Apply, and none where nothing is applied: Point
    /// Style, Drafting Settings, Options, the Dimension Style Manager and Properties with nothing selected. Driven with no window.
    /// </summary>
    public sealed class DialogVariableTests
    {
        private static void WithModel(Action<MainViewModel, List<string>> test)
        {
            using var folder = new TestFolder();
            var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
            model.ShowMissingShx = null;
            Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            var told = new List<string>();
            model.Session.SystemVariableChanged += (sender, name) => told.Add(name);
            test(model, told);
        }

        [Fact]
        public void PointStyle_TellsPdmodeAndPdsizeOnceAfterApply_AndNothingWithoutIt() =>
            WithModel(
                (model, told) =>
                {
                    PointStyleViewModel dialog = model.CreatePointStyle();
                    dialog.Tiles.Single(t => t.Mode == 3).IsSelected = true;
                    dialog.IsAbsolute = true;
                    dialog.PointSize = "4";
                    Assert.Empty(told);

                    Assert.True(dialog.Apply().Succeeded);
                    Assert.Equal(new[] { "PDMODE", "PDSIZE" }, told);

                    told.Clear();
                    Assert.Null(model.CreatePointStyle().Apply());
                    Assert.Empty(told);
                }
            );

        [Fact]
        public void DraftingSettings_TellsEachSwitchOnceAfterApply() =>
            WithModel(
                (model, told) =>
                {
                    DraftingSettingsViewModel dialog = model.CreateDraftingSettings();
                    dialog.IsGridOn = !dialog.IsGridOn;
                    dialog.GridX = "25";
                    Assert.Empty(told);

                    Assert.True(dialog.Apply());

                    Assert.Single(told, "GRIDMODE");
                    Assert.Single(told, "GRIDUNIT");
                    Assert.Equal(told.Count, told.Distinct().Count());

                    told.Clear();
                    Assert.True(dialog.Apply());
                    Assert.Empty(told);
                }
            );

        [Fact]
        public void Options_TellsTheVariableOfARowChanged_Once() =>
            WithModel(
                (model, told) =>
                {
                    GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Selection");
                    GlobalSettingRow row = dialog.Row("Appearance", "Pickbox");
                    row.Value = row.Value == "7" ? "8" : "7";
                    Assert.Empty(told);

                    Assert.True(dialog.Apply());

                    Assert.Single(told, "PICKBOX");
                    Assert.Equal(told.Count, told.Distinct().Count());

                    told.Clear();
                    Assert.True(dialog.Apply());
                    Assert.Empty(told);
                }
            );

        [Fact]
        public void DimensionStyle_TellsTheVariablesOfTheStyleChanged_OnceAtOk() =>
            WithModel(
                (model, told) =>
                {
                    DimStyleEditViewModel dialog = model.CreateDimStyleManager().CreateModify();
                    DimFieldViewModel text = dialog.FieldsOf("Text").First(f => f.Variable == "DIMTXT");
                    text.Text = "7";
                    Assert.Empty(told);

                    Assert.True(dialog.Ok(), dialog.Notice);

                    Assert.Single(told, "DIMTXT");
                    Assert.Equal(told.Count, told.Distinct().Count());
                }
            );

        [Fact]
        public void Properties_WithNothingSelected_TellsTheCurrentColourAndLinetypeScale() =>
            WithModel(
                (model, told) =>
                {
                    Row(model, "Color").Value = "Red";
                    Assert.Single(told, "CECOLOR");

                    told.Clear();
                    Row(model, "Linetype scale").Value = "3";
                    Assert.Equal(new[] { "CELTSCALE" }, told);
                }
            );

        private static PropertyRowViewModel Row(MainViewModel model, string label) =>
            model.PropertyGroups.SelectMany(g => g.Rows).First(r => r.Label == label);
    }
}
