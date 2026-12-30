using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using OpenCAD2D.UnitTest;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Review of C76: every other way a dialog of the window changes a system variable tells it once too (the layer palette, the
    /// content browser, the style and linetype managers, Lineweight Settings), and a handler that sets a variable of its own
    /// is not told of it twice. Driven with no window.
    /// </summary>
    public sealed class ReviewC76DialogVariableTests
    {
        private static void WithModel(Action<MainViewModel, List<string>> test)
        {
            using var folder = new TestFolder();
            var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
            model.ShowMissingShx = null;
            model.NewDrawing();
            var told = new List<string>();
            model.Session.SystemVariableChanged += (sender, name) => told.Add(name);
            test(model, told);
        }

        [Fact]
        public void LayerPalette_SetCurrent_TellsClayerOnce() =>
            WithModel(
                (model, told) =>
                {
                    Assert.True(CadLayerEditor.Add(model.Document, "Walls").Succeeded);
                    LayerManagerViewModel palette = model.CreateLayerManager();
                    palette.SelectedRow = palette.Rows.Single(r => r.Name == "Walls");
                    told.Clear();

                    palette.SetCurrent();

                    Assert.Equal(new[] { "CLAYER" }, told);
                    palette.Dispose();
                }
            );

        [Fact]
        public void ContentBrowser_DimStylePicked_TellsDimstyleOnce() =>
            WithModel(
                (model, told) =>
                {
                    Assert.True(
                        CadDimStyleEditor
                            .Add(model.Document, "Arch", "Standard", new Dictionary<string, object>())
                            .Succeeded
                    );
                    told.Clear();

                    typeof(MainViewModel)
                        .GetMethod("ActOnContent", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(model, new object[] { "Dim Style", "Arch" });

                    Assert.Single(told, "DIMSTYLE");
                    Assert.Equal(told.Count, told.Distinct().Count());
                }
            );

        [Fact]
        public void TextStyleDialog_SetCurrent_TellsTextstyleOnce() =>
            WithModel(
                (model, told) =>
                {
                    Assert.True(CadTextStyleEditor.Add(model.Document, "Notes", "Standard").Succeeded);
                    TextStyleViewModel dialog = model.CreateTextStyle();
                    dialog.SelectedStyle = dialog.Styles.Single(s => s.Name == "Notes");
                    told.Clear();

                    Assert.True(dialog.SetCurrent(), dialog.Notice);

                    Assert.Equal(new[] { "TEXTSTYLE" }, told);
                }
            );

        [Fact]
        public void MultileaderStyleManager_SetCurrent_TellsCmleaderstyleOnce() =>
            WithModel(
                (model, told) =>
                {
                    Assert.True(CadMLeaderStyleEditor.Add(model.Document, "Notes", "Standard").Succeeded);
                    MLeaderStyleManagerViewModel dialog = model.CreateMLeaderStyleManager();
                    dialog.SelectedStyle = dialog.Styles.Single(s => s.Name == "Notes");
                    told.Clear();

                    Assert.True(dialog.SetCurrent(), dialog.Notice);

                    Assert.Equal(new[] { "CMLEADERSTYLE" }, told);
                }
            );

        [Fact]
        public void TableStyleManager_SetCurrent_TellsCtablestyleOnce() =>
            WithModel(
                (model, told) =>
                {
                    Assert.True(CadTableStyleEditor.AddStandard(model.Document).Succeeded);
                    Assert.True(CadTableStyleEditor.Add(model.Document, "Notes", "Standard").Succeeded);
                    TableStyleManagerViewModel dialog = model.CreateTableStyleManager();
                    dialog.SelectedStyle = dialog.Styles.Single(s => s.Name == "Notes");
                    told.Clear();

                    dialog.SetCurrent();

                    Assert.Equal(new[] { "CTABLESTYLE" }, told);
                }
            );

        [Fact]
        public void LinetypeManager_Apply_TellsTheLinetypeAndItsScalesOnce() =>
            WithModel(
                (model, told) =>
                {
                    LinetypeManagerViewModel manager = model.CreateLinetypeManager();
                    manager.SelectedRow = manager.Rows.Single(r => r.Name == "Continuous");
                    manager.MakeCurrent();
                    manager.GlobalScale = "3";
                    manager.CurrentObjectScale = "2";
                    Assert.Empty(told);

                    Assert.True(manager.Apply().Succeeded);

                    Assert.Equal(new[] { "CELTSCALE", "CELTYPE", "LTSCALE" }, told);
                }
            );

        [Fact]
        public void LineweightSettings_Ok_TellsCelweightAndLwdisplayOnce() =>
            WithModel(
                (model, told) =>
                {
                    typeof(MainViewModel)
                        .GetMethod("EditLineweightSettings", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(
                            model,
                            new object[]
                            {
                                new Func<LineweightSettingsViewModel, bool>(dialog =>
                                {
                                    dialog.Selected = dialog.Items.Last();
                                    dialog.DisplayLineweight = !dialog.DisplayLineweight;
                                    return true;
                                }),
                            }
                        );

                    Assert.Single(told, "CELWEIGHT");
                    Assert.Single(told, "LWDISPLAY");
                    Assert.Equal(told.Count, told.Distinct().Count());
                }
            );

        [Fact]
        public void TextHeightBox_TellsTextsizeOnce() =>
            WithModel(
                (model, told) =>
                {
                    model.TextHeight = "7";

                    Assert.Equal(new[] { "TEXTSIZE" }, told);
                }
            );

        [Fact]
        public void AnnotationVisibilitySwitch_TellsAnnoallvisibleOnce() =>
            WithModel(
                (model, told) =>
                {
                    model.IsAnnotationVisibilityOn = !model.IsAnnotationVisibilityOn;

                    Assert.Equal(new[] { "ANNOALLVISIBLE" }, told);
                }
            );

        [Fact]
        public void AHandlerThatSetsAVariableOfItsOwn_IsToldOfItOnce() =>
            WithModel(
                (model, told) =>
                {
                    Assert.True(CadLayerEditor.Add(model.Document, "Walls").Succeeded);
                    told.Clear();
                    model.Session.SystemVariableChanged += (sender, name) =>
                    {
                        if (name == "CELTSCALE")
                        {
                            model.Session.Editor.SetVariable("LTSCALE", 5.0);
                        }
                    };

                    model.Document.TellingVariables(() =>
                    {
                        model.Session.Editor.Document.Database.Celtscale = 2.0;
                    });

                    Assert.Equal(new[] { "CELTSCALE", "LTSCALE" }, told);
                }
            );

        [Fact]
        public void MultilineStyleDialog_SetCurrentAndOk_TellsCmlstyleOnce() =>
            WithModel(
                (model, told) =>
                {
                    model.ShowMlineStyle = dialog =>
                    {
                        dialog.AskNewStyle = naming =>
                        {
                            naming.Name = "Notes";
                            return naming.TryContinue();
                        };
                        dialog.EditStyle = editing => editing.TryAccept();
                        Assert.True(dialog.New());
                        dialog.SetCurrent();
                        return true;
                    };
                    told.Clear();

                    model.Execute("MLSTYLE");

                    Assert.Equal(new[] { "CMLSTYLE" }, told);
                }
            );

        [Fact]
        public void AutoScaleSwitch_TellsAnnoautoscaleOnce() =>
            WithModel(
                (model, told) =>
                {
                    model.IsAutoScaleOn = !model.IsAutoScaleOn;

                    Assert.Equal(new[] { "ANNOAUTOSCALE" }, told);
                }
            );

        [Theory]
        [InlineData("GRID", "GRIDMODE")]
        [InlineData("SNAP", "SNAPMODE")]
        [InlineData("ORTHO", "ORTHOMODE")]
        [InlineData("OSNAP", "OSMODE")]
        [InlineData("LWT", "LWDISPLAY")]
        public void AStatusBarSwitch_TellsItsVariableOnce(string toggle, string variable) =>
            WithModel(
                (model, told) =>
                {
                    StatusToggleViewModel found = model.Toggles.Single(t => t.Name == toggle);

                    found.IsOn = !found.IsOn;
                    Assert.Single(told, variable);
                    Assert.Equal(told.Count, told.Distinct().Count());

                    told.Clear();
                    found.IsOn = !found.IsOn;
                    Assert.Single(told, variable);
                    Assert.Equal(told.Count, told.Distinct().Count());
                }
            );

        [Fact]
        public void DimensionStyleManager_SetCurrent_TellsDimstyleOnce() =>
            WithModel(
                (model, told) =>
                {
                    Assert.True(
                        CadDimStyleEditor
                            .Add(model.Document, "Arch", "Standard", new Dictionary<string, object>())
                            .Succeeded
                    );
                    DimStyleManagerViewModel dialog = model.CreateDimStyleManager();
                    dialog.SelectedStyle = dialog.Styles.Single(s => s.Name == "Arch");
                    told.Clear();

                    Assert.True(dialog.SetCurrent());

                    Assert.Single(told, "DIMSTYLE");
                    Assert.Equal(told.Count, told.Distinct().Count());
                }
            );
    }
}
