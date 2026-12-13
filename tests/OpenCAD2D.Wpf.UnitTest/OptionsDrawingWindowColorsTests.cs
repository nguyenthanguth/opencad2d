using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Drawing Window Colors, as AutoCAD 2021's dialog (package 2 of 4): the contexts and interface elements of AutoCAD's with the
    /// ones OpenCAD2D draws in a colour of its own enabled and the rest grey, each colour reaching the setting the canvas draws with
    /// (the canvas, the paper and the Block Editor's background, the crosshairs, the tracking vector and the autosnap marker of each
    /// space, the area round the paper of a layout, the ground of the plot preview), the four Restore buttons, and Cancel giving back
    /// everything the dialog changed.
    /// </summary>
    public sealed class OptionsDrawingWindowColorsTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Model(GlobalSettings settings = null)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.ApplySettings(settings ?? new GlobalSettings());
            return model;
        }

        private static DrawingWindowColorsViewModel Colors(GlobalSettingsViewModel dialog)
        {
            dialog.BeginSubDialog(OptionsSubDialog.DrawingWindowColors);
            return dialog.WindowColors;
        }

        private static void Choose(DrawingWindowColorsViewModel colors, string context, string element)
        {
            colors.SelectedContext = colors.Contexts.Single(c => c.Name == context);
            colors.SelectedElement = colors.Elements.Single(e => e.Name == element);
        }

        [Fact]
        public void TheContextsAreAutoCADsInItsOrder_The3DOnesGrey()
        {
            DrawingWindowColorsViewModel colors = Colors(Model().CreateGlobalSettings("Display"));

            Assert.Equal(
                new[]
                {
                    "2D model space",
                    "Sheet / layout",
                    "3D parallel projection",
                    "3D perspective projection",
                    "Block editor",
                    "Command line",
                    "Plot preview",
                },
                colors.Contexts.Select(c => c.Name).ToArray()
            );
            Assert.Equal(
                new[] { "3D parallel projection", "3D perspective projection" },
                colors.Contexts.Where(c => !c.IsAvailable).Select(c => c.Name).ToArray()
            );
            Assert.Equal("2D model space", colors.SelectedContext.Name);
            colors.SelectedContext = colors.Contexts.Single(c => c.Name == "3D parallel projection");
            Assert.Equal("2D model space", colors.SelectedContext.Name);
        }

        [Fact]
        public void TheElementsOf2DModelSpace_AreAutoCADsFourteen_AutoCADsFourEnabled()
        {
            DrawingWindowColorsViewModel colors = Colors(Model().CreateGlobalSettings("Display"));

            Assert.Equal(
                new[]
                {
                    "Uniform background",
                    "Crosshairs",
                    "Grid major lines",
                    "Grid minor lines",
                    "Grid axis lines",
                    "Autotrack vector",
                    "2d Autosnap marker",
                    "Dynamic dimension lines",
                    "Drafting tool tip",
                    "Drafting tool tip contour",
                    "Drafting tool tip background",
                    "Control vertices hull",
                    "Light glyphs",
                    "Camera glyphs color",
                },
                colors.Elements.Select(e => e.Name).ToArray()
            );
            Assert.Equal(
                new[] { "Uniform background", "Crosshairs", "Autotrack vector", "2d Autosnap marker" },
                colors.Elements.Where(e => e.IsAvailable).Select(e => e.Name).ToArray()
            );
        }

        [Fact]
        public void TheOtherContexts_HaveTheirElements()
        {
            DrawingWindowColorsViewModel colors = Colors(Model().CreateGlobalSettings("Display"));

            colors.SelectedContext = colors.Contexts.Single(c => c.Name == "Sheet / layout");
            Assert.Equal(
                new[]
                {
                    "Uniform background",
                    "Paper background",
                    "Crosshairs",
                    "Autotrack vector",
                    "2d Autosnap marker",
                },
                colors.Elements.Where(e => e.IsAvailable).Select(e => e.Name).ToArray()
            );

            colors.SelectedContext = colors.Contexts.Single(c => c.Name == "Block editor");
            Assert.Equal(
                new[] { "Uniform background", "Crosshairs", "Autotrack vector", "2d Autosnap marker" },
                colors.Elements.Where(e => e.IsAvailable).Select(e => e.Name).ToArray()
            );

            colors.SelectedContext = colors.Contexts.Single(c => c.Name == "Command line");
            Assert.All(colors.Elements, e => Assert.False(e.IsAvailable));
            Assert.False(colors.IsColorEnabled);

            colors.SelectedContext = colors.Contexts.Single(c => c.Name == "Plot preview");
            Assert.Equal(new[] { "Uniform background" }, colors.Elements.Select(e => e.Name).ToArray());
        }

        [Fact]
        public void TheBackgrounds_AreTheCanvasPaperAndBlockEditorSettingsTheWindowAlwaysHad()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Display");
            DrawingWindowColorsViewModel colors = Colors(dialog);

            Assert.Equal(0x000000, colors.Rgb);
            colors.Rgb = 0x112233;
            Assert.Equal(0x112233, dialog.Working.CanvasBackground);
            dialog.EndSubDialog(true);
            Assert.Equal("#112233", dialog.Row("Appearance", "Canvas background").Value);
            dialog.BeginSubDialog(OptionsSubDialog.DrawingWindowColors);
            colors = dialog.WindowColors;

            Choose(colors, "Sheet / layout", "Paper background");
            Assert.Equal(0xFFFFFF, colors.Rgb);
            colors.Rgb = 0xEEEEEE;
            Assert.Equal(0xEEEEEE, dialog.Working.Paper);

            Choose(colors, "Block editor", "Uniform background");
            Assert.Equal(0x3B4049, colors.Rgb);
            colors.Rgb = 0x101010;
            Assert.Equal(0x101010, dialog.Working.BlockEditorBackground);
        }

        [Fact]
        public void TheCrosshairsTrackingVectorAndAutosnapMarker_AreKeptByContext()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Display");
            DrawingWindowColorsViewModel colors = Colors(dialog);

            Choose(colors, "2D model space", "Crosshairs");
            Assert.Equal(0xE6E9ED, colors.Rgb);
            colors.Rgb = 0xFF0000;
            Choose(colors, "2D model space", "Autotrack vector");
            colors.Rgb = 0x00FF00;
            Choose(colors, "2D model space", "2d Autosnap marker");
            colors.Rgb = 0x0000FF;
            Choose(colors, "Sheet / layout", "Crosshairs");
            colors.Rgb = 0x123456;
            Choose(colors, "Block editor", "2d Autosnap marker");
            colors.Rgb = 0x654321;

            Assert.Equal(0xFF0000, Chosen(dialog, GlobalSettings.ModelCrosshairs));
            Assert.Equal(0x00FF00, Chosen(dialog, GlobalSettings.ModelAutotrack));
            Assert.Equal(0x0000FF, Chosen(dialog, GlobalSettings.ModelAutosnap));
            Assert.Equal(0x123456, Chosen(dialog, GlobalSettings.LayoutCrosshairs));
            Assert.Equal(0x654321, Chosen(dialog, GlobalSettings.BlockAutosnap));
            Assert.False(dialog.Working.TryGetWindowColor(GlobalSettings.LayoutAutotrack, out _));
        }

        private static int Chosen(GlobalSettingsViewModel dialog, string key)
        {
            Assert.True(dialog.Working.TryGetWindowColor(key, out int rgb), key);
            return rgb;
        }

        [Fact]
        public void TheAreaRoundThePaperOfALayout_FollowsTheCanvasBackgroundUntilOneIsChosen()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Display");
            DrawingWindowColorsViewModel colors = Colors(dialog);
            Choose(colors, "2D model space", "Uniform background");
            colors.Rgb = 0x202020;

            Choose(colors, "Sheet / layout", "Uniform background");
            Assert.Equal(0x202020, colors.Rgb);
            Assert.Equal(0x202020, colors.PreviewBackground);
            Assert.False(dialog.Working.TryGetWindowColor(GlobalSettings.LayoutUniform, out _));

            colors.Rgb = 0x303030;
            Assert.Equal(0x303030, Chosen(dialog, GlobalSettings.LayoutUniform));
            Assert.Equal(0x303030, colors.PreviewBackground);
        }

        [Fact]
        public void ThePlotPreviewsGround_StartsAsTheGreyItAlwaysWas()
        {
            DrawingWindowColorsViewModel colors = Colors(Model().CreateGlobalSettings("Display"));

            Choose(colors, "Plot preview", "Uniform background");

            Assert.Equal(0x5B6573, colors.Rgb);
            colors.Rgb = 0x404040;
            Assert.Equal(0x404040, colors.PreviewBackground);
        }

        [Fact]
        public void TheColorList_IsAutoCADsEightThenSelectColor_AndAColourOutsideItIsListedFirst()
        {
            DrawingWindowColorsViewModel colors = Colors(Model().CreateGlobalSettings("Display"));

            Assert.Equal(
                new[] { "Black", "Red", "Yellow", "Green", "Cyan", "Blue", "Magenta", "White", "Select Color..." },
                colors.ColorOptions.ToArray()
            );
            Assert.Equal("Black", colors.ColorName);

            colors.ColorName = "Yellow";
            Assert.Equal(0xFFFF00, colors.Rgb);
            colors.Rgb = 0x123456;
            Assert.Equal("#123456", colors.ColorName);
            Assert.Equal("#123456", colors.ColorOptions[0]);
            colors.ColorName = "#ABCDEF";
            Assert.Equal(0xABCDEF, colors.Rgb);
        }

        [Fact]
        public void SelectColor_AsksTheWindowForAColour_AndAColourNotGivenLeavesItAsItWas()
        {
            DrawingWindowColorsViewModel colors = Colors(Model().CreateGlobalSettings("Display"));
            var given = new List<int>();
            colors.PickColor = current =>
            {
                given.Add(current);
                return 0x223344;
            };

            colors.ColorName = DrawingWindowColorsViewModel.SelectColor;
            Assert.Equal(new[] { 0x000000 }, given.ToArray());
            Assert.Equal(0x223344, colors.Rgb);

            colors.PickColor = current => null;
            colors.ColorName = DrawingWindowColorsViewModel.SelectColor;
            Assert.Equal(0x223344, colors.Rgb);
        }

        [Fact]
        public void AGreyElementsColour_CannotBeChanged()
        {
            DrawingWindowColorsViewModel colors = Colors(Model().CreateGlobalSettings("Display"));
            colors.SelectedElement = colors.Elements.Single(e => e.Name == "Grid major lines");

            Assert.False(colors.SelectedElement.IsAvailable);
            Assert.Equal("Uniform background", colors.Elements.First().Name);
            colors.Rgb = 0xFF0000;
            Assert.Equal(0, colors.Rgb);
            Assert.False(((System.Windows.Input.ICommand)colors.RestoreElementCommand).CanExecute(null));
        }

        [Fact]
        public void TintForXYZ_IsShownTickedAndGrey()
        {
            Assert.True(Colors(Model().CreateGlobalSettings("Display")).TintForXyz);
        }

        [Fact]
        public void RestoreCurrentElement_PutsOneColourBack()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Display");
            DrawingWindowColorsViewModel colors = Colors(dialog);
            Choose(colors, "2D model space", "Crosshairs");
            colors.Rgb = 0xFF0000;
            Choose(colors, "2D model space", "Autotrack vector");
            colors.Rgb = 0x00FF00;
            Choose(colors, "2D model space", "Uniform background");
            colors.Rgb = 0x445566;

            Choose(colors, "2D model space", "Crosshairs");
            colors.RestoreElementCommand.Execute(null);

            Assert.False(dialog.Working.TryGetWindowColor(GlobalSettings.ModelCrosshairs, out _));
            Assert.True(dialog.Working.TryGetWindowColor(GlobalSettings.ModelAutotrack, out _));
            Assert.Equal(0x445566, dialog.Working.CanvasBackground);
        }

        [Fact]
        public void RestoreCurrentContext_PutsTheColoursOfTheContextBack_AndOnlyThose()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Display");
            DrawingWindowColorsViewModel colors = Colors(dialog);
            Choose(colors, "2D model space", "Crosshairs");
            colors.Rgb = 0xFF0000;
            Choose(colors, "2D model space", "Uniform background");
            colors.Rgb = 0x445566;
            Choose(colors, "Block editor", "Crosshairs");
            colors.Rgb = 0x00FF00;
            colors.SelectedContext = colors.Contexts.Single(c => c.Name == "2D model space");

            colors.RestoreContextCommand.Execute(null);

            Assert.False(dialog.Working.TryGetWindowColor(GlobalSettings.ModelCrosshairs, out _));
            Assert.Equal(0x000000, dialog.Working.CanvasBackground);
            Assert.True(dialog.Working.TryGetWindowColor(GlobalSettings.BlockCrosshairs, out _));
        }

        [Fact]
        public void RestoreAllContexts_PutsEveryColourBack()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Display");
            DrawingWindowColorsViewModel colors = Colors(dialog);
            Choose(colors, "2D model space", "Crosshairs");
            colors.Rgb = 0xFF0000;
            Choose(colors, "Sheet / layout", "Paper background");
            colors.Rgb = 0xEEEEEE;
            Choose(colors, "Block editor", "Uniform background");
            colors.Rgb = 0x101010;
            Choose(colors, "Plot preview", "Uniform background");
            colors.Rgb = 0x404040;

            colors.RestoreAllCommand.Execute(null);

            Assert.Empty(dialog.Working.WindowColors);
            Assert.Equal(0xFFFFFF, dialog.Working.Paper);
            Assert.Equal(0x3B4049, dialog.Working.BlockEditorBackground);
            Assert.Equal(0x000000, dialog.Working.CanvasBackground);
        }

        [Fact]
        public void RestoreClassicColors_IsABlackModelSpaceAndAWhiteSheet_ButKeepsTheBlockEditorsAndThePreviewsGround()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Display");
            DrawingWindowColorsViewModel colors = Colors(dialog);
            Choose(colors, "2D model space", "Uniform background");
            colors.Rgb = 0x445566;
            Choose(colors, "Sheet / layout", "Paper background");
            colors.Rgb = 0xEEEEEE;
            Choose(colors, "2D model space", "Crosshairs");
            colors.Rgb = 0xFF0000;
            Choose(colors, "Block editor", "Uniform background");
            colors.Rgb = 0x101010;
            Choose(colors, "Plot preview", "Uniform background");
            colors.Rgb = 0x404040;

            colors.RestoreClassicCommand.Execute(null);

            Assert.Equal(0x000000, dialog.Working.CanvasBackground);
            Assert.Equal(0xFFFFFF, dialog.Working.Paper);
            Assert.False(dialog.Working.TryGetWindowColor(GlobalSettings.ModelCrosshairs, out _));
            Assert.Equal(0x101010, dialog.Working.BlockEditorBackground);
            Assert.Equal(0x404040, Chosen(dialog, GlobalSettings.PreviewUniform));
        }

        [Fact]
        public void CancelOfDrawingWindowColors_GivesBackEveryColourItChanged()
        {
            GlobalSettings settings = new GlobalSettings { CanvasBackground = 0x0A0A0A };
            settings.SetWindowColor(GlobalSettings.ModelCrosshairs, 0xAA0000);
            MainViewModel model = Model(settings);
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Display");
            DrawingWindowColorsViewModel colors = Colors(dialog);
            Choose(colors, "2D model space", "Uniform background");
            colors.Rgb = 0x445566;
            Choose(colors, "2D model space", "Crosshairs");
            colors.Rgb = 0x00FF00;
            Choose(colors, "Sheet / layout", "Paper background");
            colors.Rgb = 0xEEEEEE;
            Choose(colors, "Block editor", "2d Autosnap marker");
            colors.Rgb = 0x123456;

            dialog.EndSubDialog(false);

            Assert.Equal(0x0A0A0A, dialog.Working.CanvasBackground);
            Assert.Equal(0xFFFFFF, dialog.Working.Paper);
            Assert.Equal(0xAA0000, Chosen(dialog, GlobalSettings.ModelCrosshairs));
            Assert.False(dialog.Working.TryGetWindowColor(GlobalSettings.BlockAutosnap, out _));
            Assert.Equal("#0A0A0A", dialog.Row("Appearance", "Canvas background").Value);
        }

        [Fact]
        public void OKOfDrawingWindowColors_KeepsTheColoursUntilApply_ThenTheSettingsAndTheCanvasHaveThem()
        {
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Display");
            DrawingWindowColorsViewModel colors = Colors(dialog);
            Choose(colors, "2D model space", "Crosshairs");
            colors.Rgb = 0xFF0000;
            Choose(colors, "Sheet / layout", "Uniform background");
            colors.Rgb = 0x303030;
            Choose(colors, "2D model space", "Uniform background");
            colors.Rgb = 0x112233;

            dialog.EndSubDialog(true);
            Assert.Empty(model.Settings.WindowColors);

            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal(0x112233, model.Settings.CanvasBackground);
            Assert.Equal(0xFF0000, model.Settings.WindowColors[GlobalSettings.ModelCrosshairs]);
            Assert.Equal(0x303030, model.Settings.WindowColors[GlobalSettings.LayoutUniform]);
        }

        [Fact]
        public void ARestoredColour_IsTakenOutOfTheSettingsFileToo()
        {
            MainViewModel model = Model();
            GlobalSettings settings = model.Settings.Clone();
            settings.SetWindowColor(GlobalSettings.ModelCrosshairs, 0xFF0000);
            model.ApplySettings(settings);
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Display");
            DrawingWindowColorsViewModel colors = Colors(dialog);
            Choose(colors, "2D model space", "Crosshairs");

            colors.RestoreElementCommand.Execute(null);
            dialog.EndSubDialog(true);
            Assert.True(dialog.Ok(), dialog.Notice);

            Assert.Empty(model.Settings.WindowColors);
            Assert.Empty(GlobalSettings.Load(model.SettingsPath).WindowColors);
        }

        [Fact]
        public void TheColorsButtonOfTheDisplayTab_AsksForDrawingWindowColors_On2DModelSpace()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Display");
            var asked = new List<OptionsSubDialog>();
            dialog.SubDialogRequested += (s, d) => asked.Add(d);

            dialog.ColorsCommand.Execute(null);
            dialog.BeginSubDialog(asked.Single());

            Assert.Equal(OptionsSubDialog.DrawingWindowColors, asked.Single());
            Assert.Equal("2D model space", dialog.WindowColors.SelectedContext.Name);
            Assert.Equal("Uniform background", dialog.WindowColors.SelectedElement.Name);
        }

        [Fact]
        public void TheAutoSnapColorsButtonOfTheDraftingTab_OpensOnThe2dAutosnapMarker()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Drafting");
            var asked = new List<OptionsSubDialog>();
            dialog.SubDialogRequested += (s, d) => asked.Add(d);
            GlobalSettingButton colors = dialog
                .Tabs.Single(t => t.Name == "Drafting")
                .Rows.SelectMany(r => r.Buttons)
                .Single(b => b.Caption == "Colors...");

            colors.Command.Execute(null);
            dialog.BeginSubDialog(asked.Single());

            Assert.Equal("2D model space", dialog.WindowColors.SelectedContext.Name);
            Assert.Equal("2d Autosnap marker", dialog.WindowColors.SelectedElement.Name);
        }

        [Fact]
        public void TheDialogOpenedByAHostOnAContext_ShowsThatContext()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Display");

            dialog.BeginDrawingWindowColors("Sheet / layout");

            Assert.Equal("Sheet / layout", dialog.WindowColors.SelectedContext.Name);
            Assert.Equal("Uniform background", dialog.WindowColors.SelectedElement.Name);
        }

        [Fact]
        public void ThePreview_ShowsTheColoursChosen_OrTheOnesThatShowOnTheBackground()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Display");
            DrawingWindowColorsViewModel colors = Colors(dialog);

            Assert.Equal(0x000000, colors.PreviewBackground);
            Assert.Equal(0xE6E9ED, colors.PreviewCrosshair);
            Assert.Equal(0xFFFF00, colors.PreviewAutotrack);
            Assert.Equal(0xFFFF00, colors.PreviewAutosnap);
            Assert.Equal(0xE6E9ED, colors.PreviewInk);

            colors.Rgb = 0xFFFFFF;

            Assert.Equal(0xFFFFFF, colors.PreviewBackground);
            Assert.Equal(0x1A1A1A, colors.PreviewCrosshair);
            Assert.Equal(0x1A1A1A, colors.PreviewAutotrack);
            Assert.Equal(0x1A1A1A, colors.PreviewInk);

            Choose(colors, "2D model space", "Crosshairs");
            colors.Rgb = 0xFF0000;
            Assert.Equal(0xFF0000, colors.PreviewCrosshair);
        }

        [Fact]
        public void ThePreviewOfALayout_ShowsTheSheetOfPaper_AndTheSketchIsInkedForIt()
        {
            DrawingWindowColorsViewModel colors = Colors(Model().CreateGlobalSettings("Display"));

            Assert.False(colors.ShowsPaper);

            colors.SelectedContext = colors.Contexts.Single(c => c.Name == "Sheet / layout");

            Assert.True(colors.ShowsPaper);
            Assert.Equal(0xFFFFFF, colors.PreviewPaper);
            Assert.Equal(0x1A1A1A, colors.PreviewInk);
            Assert.Equal(0x1A1A1A, colors.PreviewCrosshair);
            Assert.Equal(0x000000, colors.PreviewBackground);
        }

        [Fact]
        public void ThePlotPreviewTakesTheGroundChosen()
        {
            MainViewModel model = Model(new GlobalSettings());
            GlobalSettings settings = model.Settings.Clone();
            settings.SetWindowColor(GlobalSettings.PreviewUniform, 0x404040);
            model.ApplySettings(settings);
            Assert.True(model.Open(_folder.Write("plan.dxf", PlotPdfTests.Plan().Database)));
            PlotPreviewViewModel preview = null;
            model.ShowPlotPreview = shown =>
            {
                preview = shown;
                return false;
            };

            model.Execute("PREVIEW");

            Assert.NotNull(preview);
            Assert.Equal(0x404040, preview.GroundRgb);
        }

        [Fact]
        public void TheCanvasDrawsTheCrosshairsAndMarkersInTheColoursChosenForTheSpaceShown()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadDocument document = PlotPdfTests.Plan();
                var canvas = new CadCanvas { Document = document };
                canvas.Options.WindowColors = new Dictionary<string, int>
                {
                    [GlobalSettings.ModelCrosshairs] = 0xFF0000,
                    [GlobalSettings.ModelAutotrack] = 0x00FF00,
                    [GlobalSettings.ModelAutosnap] = 0x0000FF,
                    [GlobalSettings.LayoutCrosshairs] = 0x123456,
                };
                canvas.Space = document.ModelSpace;

                Assert.Equal(Color.FromRgb(0xFF, 0, 0), ((SolidColorBrush)canvas.CrosshairPenOn(0x000000).Brush).Color);
                Assert.Equal(Color.FromRgb(0, 0xFF, 0), ((SolidColorBrush)canvas.MarkerPenOf("autotrack").Brush).Color);
                Assert.Equal(Color.FromRgb(0, 0, 0xFF), ((SolidColorBrush)canvas.MarkerPenOf("autosnap").Brush).Color);

                canvas.Space = document.Spaces.First(s => !s.IsModel);
                Assert.Equal(
                    Color.FromRgb(0x12, 0x34, 0x56),
                    ((SolidColorBrush)canvas.CrosshairPenOn(0xFFFFFF).Brush).Color
                );
                Assert.Equal(
                    Color.FromRgb(0xFF, 0xFF, 0x00),
                    ((SolidColorBrush)canvas.MarkerPenOf("autosnap").Brush).Color
                );
            });
        }

        [Fact]
        public void TheMarkersOfALayout_AreColouredForTheGroundRoundThePaperChosenForIt()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadDocument document = PlotPdfTests.Plan();
                var canvas = new CadCanvas { Document = document };
                canvas.Options.WindowColors = new Dictionary<string, int> { [GlobalSettings.LayoutUniform] = 0xFFFFFF };
                canvas.Space = document.Spaces.First(s => !s.IsModel);

                Assert.Equal(
                    Color.FromRgb(0x1A, 0x1A, 0x1A),
                    ((SolidColorBrush)canvas.MarkerPenOf("autosnap").Brush).Color
                );

                canvas.Space = document.ModelSpace;
                Assert.Equal(
                    Color.FromRgb(0xFF, 0xFF, 0x00),
                    ((SolidColorBrush)canvas.MarkerPenOf("autosnap").Brush).Color
                );
            });
        }

        [Fact]
        public void ThePreviewMarkersOfALayout_FollowTheGroundChosenForIt()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Display");
            DrawingWindowColorsViewModel colors = Colors(dialog);
            Choose(colors, "Sheet / layout", "Uniform background");
            colors.Rgb = 0xFFFFFF;

            Assert.Equal(0x1A1A1A, colors.PreviewAutosnap);
            colors.SelectedContext = colors.Contexts.Single(c => c.Name == "2D model space");
            Assert.Equal(0xFFFF00, colors.PreviewAutosnap);
        }

        [Fact]
        public void TheCanvasDrawsTheCrosshairsAsItAlwaysDid_WhereNoColourIsChosen()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadDocument document = PlotPdfTests.Plan();
                var canvas = new CadCanvas { Document = document };
                canvas.Space = document.ModelSpace;

                Assert.Equal(
                    Color.FromRgb(0xE6, 0xE9, 0xED),
                    ((SolidColorBrush)canvas.CrosshairPenOn(0x000000).Brush).Color
                );
                Assert.Equal(
                    Color.FromRgb(0x1A, 0x1A, 0x1A),
                    ((SolidColorBrush)canvas.CrosshairPenOn(0xFFFFFF).Brush).Color
                );
                Assert.Equal(
                    Color.FromRgb(0xFF, 0xFF, 0x00),
                    ((SolidColorBrush)canvas.MarkerPenOf("autosnap").Brush).Color
                );
            });
        }
    }
}
