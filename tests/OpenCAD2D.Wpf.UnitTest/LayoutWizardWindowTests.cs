using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Create Layout wizard (design boards LayoutWizard...): its eight steps, what each offers and holds off, Select
    /// location through the command, Finish in one undo step, and the window laid out offscreen.
    /// </summary>
    public sealed class LayoutWizardWindowTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder.FullPath, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private MainViewModel Open()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 50, 0)));
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Assert.True(model.Open(_folder.Write("plan.dxf", database)));
            return model;
        }

        private LayoutWizardViewModel Wizard(MainViewModel model, string templates = null) =>
            new LayoutWizardViewModel(new CadLayoutWizardRequest(model.Document), null, templates);

        private static void To(LayoutWizardViewModel wizard, LayoutWizardStep step)
        {
            while (wizard.Step != step)
            {
                LayoutWizardStep before = wizard.Step;
                wizard.Next();
                Assert.NotEqual(before, wizard.Step);
            }
        }

        private static string[] Spaces(MainViewModel model) => model.Document.Spaces.Select(s => s.Name).ToArray();

        [Theory]
        [InlineData("101")]
        [InlineData("4000")]
        public void MoreThanAHundredRowsAreSaidToBeTooMany(string rows)
        {
            LayoutWizardViewModel wizard = Wizard(Open());
            To(wizard, LayoutWizardStep.Viewports);
            wizard.IsArray = true;

            wizard.Rows = rows;

            Assert.False(wizard.CanNext);
            Assert.Equal("Rows and Columns are 100 at most.", wizard.Message);
        }

        [Fact]
        public void BeginOffersTheNextNameAndRefusesAnEmptyTakenOrBadOne()
        {
            LayoutWizardViewModel wizard = Wizard(Open());

            Assert.Equal("Create Layout - Begin", wizard.Title);
            Assert.Equal("Layout2", wizard.Name);
            Assert.False(wizard.CanBack);
            Assert.True(wizard.CanNext);
            Assert.Equal(
                new[]
                {
                    "Begin",
                    "Printer",
                    "Paper Size",
                    "Orientation",
                    "Title Block",
                    "Define Viewports",
                    "Pick Location",
                    "Finish",
                },
                wizard.Steps.Select(s => s.Title)
            );

            wizard.Name = "";
            Assert.False(wizard.CanNext);
            Assert.Equal("", wizard.Message);
            wizard.Name = "Layout1";
            Assert.False(wizard.CanNext);
            Assert.Equal("The drawing has a layout named Layout1 already.", wizard.Message);
            wizard.Name = "a*b";
            Assert.False(wizard.CanNext);
            Assert.StartsWith("A layout needs a name of 1 to 255 characters", wizard.Message);
            wizard.Name = "Plan";
            wizard.Next();
            Assert.Equal("Create Layout - Printer", wizard.Title);
            Assert.True(wizard.Steps[0].IsPassed);
            Assert.True(wizard.Steps[1].IsCurrent);
        }

        [Fact]
        public void ThePlotterGivesItsSheetsAndUnits()
        {
            LayoutWizardViewModel wizard = Wizard(Open());
            Assert.Equal(
                new[] { "None", "OpenCAD2D PDF", "OpenCAD2D PNG", "OpenCAD2D JPG" },
                wizard.Devices.Select(d => d.Name)
            );
            Assert.Equal("OpenCAD2D PDF", wizard.Device.Name);
            Assert.Equal("ISO A3", wizard.Paper.Name);
            Assert.True(wizard.IsMillimetres);
            Assert.Equal("420.00 mm", wizard.WidthText);
            wizard.IsInches = true;
            Assert.Equal("16.54 in", wizard.WidthText);
            wizard.IsPortrait = true;
            Assert.Equal("11.69 in", wizard.WidthText);
            Assert.Equal("ISO A3, Portrait", wizard.PaperText);
            Assert.Equal("11.69 x 16.54 in", wizard.SizeText);

            wizard.Device = wizard.Devices[2];
            Assert.True(wizard.IsRaster);
            Assert.False(wizard.IsInches);
            Assert.True(wizard.Paper.IsPixels);
            wizard.Device = wizard.Devices[1];
            Assert.Equal("ISO A3", wizard.Paper.Name);
        }

        [Fact]
        public void TheViewportStepHoldsOffWhatItsSetupHasNoUseForAndNoneSkipsThePick()
        {
            LayoutWizardViewModel wizard = Wizard(Open());
            To(wizard, LayoutWizardStep.Viewports);

            Assert.True(wizard.IsSingle);
            Assert.False(wizard.HasSpacing);
            Assert.True(wizard.HasScale);
            Assert.Equal("Scaled to Fit", wizard.Scale);
            Assert.Equal("Single, Scaled to Fit", wizard.ViewportsText);
            Assert.Single(wizard.Frames);
            wizard.IsEngineering = true;
            Assert.True(wizard.HasSpacing);
            Assert.False(wizard.IsArray);
            Assert.Equal(4, wizard.Frames.Count);
            wizard.IsArray = true;
            wizard.Scale = "1:50";
            Assert.Equal("Array, 2 x 2, 5 mm apart, 1:50", wizard.ViewportsText);
            wizard.Rows = "0";
            Assert.False(wizard.CanNext);
            Assert.Equal("Rows and Columns are whole numbers, 1 or more.", wizard.Message);
            wizard.Rows = "3";
            wizard.ColumnSpacing = "x";
            Assert.False(wizard.CanNext);
            wizard.ColumnSpacing = "1000";
            Assert.False(wizard.CanNext);
            wizard.ColumnSpacing = "5";
            Assert.True(wizard.CanNext);

            wizard.IsNone = true;
            Assert.False(wizard.HasScale);
            wizard.Next();
            Assert.Equal(LayoutWizardStep.Finish, wizard.Step);
            Assert.DoesNotContain(wizard.Summary, r => r.Name == "Location");
            wizard.Back();
            Assert.Equal(LayoutWizardStep.Viewports, wizard.Step);
        }

        [Fact]
        public void TheTitleBlocksAreThoseOfTheFolderElseOursAndOneTooLargeIsMarked()
        {
            string titles = Path.Combine(_folder.FullPath, "titles");
            Directory.CreateDirectory(titles);
            CadTitleBlocks.Create(CadPaper.Standard[1]).Save(Path.Combine(titles, "big.dxf"));
            CadTitleBlocks.Create(CadPaper.Default).Save(Path.Combine(titles, "fits.dxf"));
            File.WriteAllText(Path.Combine(titles, "other.txt"), "no");
            MainViewModel model = Open();
            LayoutWizardViewModel wizard = Wizard(model, titles);
            To(wizard, LayoutWizardStep.TitleBlock);

            Assert.Equal(new[] { "None", "big.dxf", "fits.dxf" }, wizard.TitleBlocks.Select(t => t.Name));
            Assert.Equal(new[] { false, true, false }, wizard.TitleBlocks.Select(t => t.IsTooLarge));
            Assert.False(wizard.HasTitleBlock);
            wizard.TitleBlock = wizard.TitleBlocks[1];
            Assert.True(wizard.HasTitleBlock);
            Assert.True(wizard.CanNext);

            // A folder with no drawing: ours, A1 and A3.
            LayoutWizardViewModel empty = Wizard(model, _folder.FullPath + "\\none");
            Assert.Equal(CadTitleBlocks.Folder, empty.TitleFolder);
            Assert.Equal(
                new[] { "None", "A1 title block.dwg", "A3 title block.dwg" },
                empty.TitleBlocks.Select(t => t.Name)
            );
        }

        [Fact]
        public void FinishThroughTheCommandMakesTheLayoutInOneStepAndCancelMakesNothing()
        {
            MainViewModel model = Open();
            string[] before = Spaces(model);
            model.ShowLayoutWizard = wizard => wizard.Cancel();
            model.Execute("LAYOUTWIZARD");
            Assert.Equal(before, Spaces(model));
            // The command is a step of its own, an empty one, as every command of AutoCAD's is.
            Assert.Equal("LAYOUTWIZARD", model.Document.NextUndo.Name);
            Assert.False(model.Session.IsRunning);

            model.ShowLayoutWizard = wizard =>
            {
                wizard.Name = "Plan";
                To(wizard, LayoutWizardStep.Finish);
                Assert.Equal("Finish", wizard.NextText);
                Assert.Equal("The new layout Plan is ready to be made.", wizard.FinishText);
                Assert.Equal(
                    new[] { "Layout", "Plotter", "Paper size", "Title block", "Viewports", "Location" },
                    wizard.Summary.Select(r => r.Name)
                );
                Assert.Equal("ISO A3, 420.00 x 297.00 mm, Landscape", wizard.Summary[2].Value);
                Assert.Equal("0.00, 0.00 to 410.00, 263.00", wizard.Summary[5].Value);
                wizard.Next();
            };
            model.Execute("LAYOUTWIZARD");

            Assert.Equal(before.Concat(new[] { "Plan" }), Spaces(model));
            Assert.Equal("Plan", model.Document.CurrentSpace.Name);
            model.Execute("U");
            Assert.Equal(before, Spaces(model));
            model.Execute("REDO");
            Assert.Equal(before.Concat(new[] { "Plan" }), Spaces(model));
        }

        [Fact]
        public void SelectLocationShowsTheSheetTakesTwoCornersAndComesBackAtItsStep()
        {
            MainViewModel model = Open();
            string[] before = Spaces(model);
            string[] shownWhilePicking = null;
            var shown = new List<LayoutWizardViewModel>();
            model.ShowLayoutWizard = wizard =>
            {
                shown.Add(wizard);

                if (shown.Count == 1)
                {
                    wizard.Name = "Plan";
                    To(wizard, LayoutWizardStep.Location);
                    Assert.Equal("", wizard.PickedText);
                    wizard.SelectLocation();
                }
                else
                {
                    Assert.Equal(before, Spaces(model));
                    Assert.Equal(LayoutWizardStep.Location, wizard.Step);
                    Assert.Equal("Picked: 45.00, 97.00 to 372.00, 263.00", wizard.PickedText);
                    wizard.Next();
                    wizard.Next();
                }
            };

            model.Execute("LAYOUTWIZARD");
            Assert.Equal("Specify first corner", model.Session.PromptText.TrimEnd(':'));
            shownWhilePicking = Spaces(model);
            Assert.Equal("Plan", model.Document.CurrentSpace.Name);
            model.Execute("372,263");
            model.Execute("45,97");

            Assert.Equal(before.Concat(new[] { "Plan" }), shownWhilePicking);
            Assert.Equal(2, shown.Count);
            Assert.Same(shown[0], shown[1]);
            DxfViewport viewport = model
                .Document.CurrentSpace.Block.OfType<DxfViewport>()
                .Single(v => !v.IsErased && v.Number != 1);
            Assert.Equal(327.0, viewport.Width, 6);
            Assert.Equal(166.0, viewport.Height, 6);
            model.Execute("U");
            Assert.Equal(before, Spaces(model));
        }

        [Fact]
        public void EscInThePickEndsTheCommandAndTakesTheSheetAway()
        {
            MainViewModel model = Open();
            string[] before = Spaces(model);
            int times = 0;
            model.ShowLayoutWizard = wizard =>
            {
                if (++times == 1)
                {
                    To(wizard, LayoutWizardStep.Location);
                    wizard.SelectLocation();
                }
                else
                {
                    wizard.Cancel();
                }
            };

            model.Execute("LAYOUTWIZARD");
            model.Session.Escape();

            // Esc ends the command, as it does at any prompt: the sheet shown for the pick is taken away.
            Assert.False(model.Session.IsRunning);
            Assert.Equal(before, Spaces(model));
        }

        [Fact]
        public void TheWindowIsLaidOutWithItsStepsAndButtonsOnEveryStep()
        {
            MainViewModel model = Open();
            LayoutWizardViewModel wizard = Wizard(model);
            TextWindowTextBoxTests.OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                var window = new LayoutWizardWindow(wizard);

                try
                {
                    Assert.Equal(660.0, window.Width);
                    Assert.Equal(470.0, window.Height);
                    FrameworkElement body = window.Body;
                    object context = window.DataContext;
                    window.Content = null;
                    body.DataContext = context;

                    foreach (LayoutWizardStep step in Enum.GetValues(typeof(LayoutWizardStep)))
                    {
                        To(wizard, step);
                        body.Measure(new Size(660, 470));
                        body.Arrange(new Rect(0, 0, 660, 470));
                        body.UpdateLayout();
                        List<Button> buttons = RibbonWave4Harness
                            .Descendants(body)
                            .OfType<Button>()
                            .Where(b => b.Content is string && b.IsVisibleInTree())
                            .ToList();
                        Assert.Contains(buttons, b =>
                            (string)b.Content == (step == LayoutWizardStep.Finish ? "Finish" : "Next >")
                        );
                        Assert.Contains(buttons, b => (string)b.Content == "Cancel");
                        Assert.Equal(
                            step != LayoutWizardStep.Begin,
                            buttons.Single(b => (string)b.Content == "< Back").IsEnabled
                        );
                        Assert.Contains(RibbonWave4Harness.Descendants(body).OfType<TextBlock>(), t =>
                            t.Text == wizard.Title
                        );
                    }
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }

    internal static class LayoutWizardTestTree
    {
        /// <summary>Whether neither the element nor anything above it is collapsed: it is not shown, being offscreen.</summary>
        internal static bool IsVisibleInTree(this UIElement element)
        {
            for (DependencyObject at = element; at != null; at = System.Windows.Media.VisualTreeHelper.GetParent(at))
            {
                if (at is UIElement shown && shown.Visibility != Visibility.Visible)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
