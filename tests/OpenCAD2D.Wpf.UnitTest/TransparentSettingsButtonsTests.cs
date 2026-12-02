using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Transparent settings and Match Properties buttons (STYLE, DIMSTYLE, PTYPE, BASE, MATCHPROP, Annotate launchers,
    /// and Application menu › Drawing Utilities › Units) and typed 'UNITS opening the Drawing Units dialog over a
    /// running command.
    /// </summary>
    public sealed class TransparentSettingsButtonsTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Opened()
        {
            var model = new MainViewModel();
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            model.SetCanvasSize(1000, 600);
            return model;
        }

        private static string StartLineWaiting(MainViewModel model)
        {
            model.Execute("LINE");
            model.Execute("0,500");
            string prompt = model.Prompt;
            Assert.StartsWith("Specify next point", prompt);
            return prompt;
        }

        private static string StartTextWaiting(MainViewModel model)
        {
            model.Execute("TEXT");
            model.Execute("0,500");
            model.Execute("100");
            model.Execute("0");
            string prompt = model.Prompt;
            Assert.StartsWith("Enter text", prompt);
            return prompt;
        }

        private static void ChooseAppMenuUnits(MainViewModel model)
        {
            AppMenuViewModel menu = model.CreateAppMenu();
            AppMenuItemViewModel units = menu
                .Items.Single(i => i.Key == "utilities")
                .Items.Single(i => i.Name == "Units");
            menu.Choose(units);
        }

        [Fact]
        public void StyleDimstylePtypeBaseAndMatchPropButtons_PressedDuringLine_RunTransparentlyAndResumeLine()
        {
            MainViewModel model = Opened();
            var annotate = (AnnotateRibbonViewModel)model.AnnotateTab.TabContent;
            var styleDialogs = new List<string>();
            int ptypeShown = 0;

            model.StyleDialogRequested += (s, name) =>
            {
                styleDialogs.Add(name);
                if (name == "STYLE" && !model.Document.Database.TextStyleTable.Has("NOTES"))
                {
                    Assert.True(CadTextStyleEditor.Add(model.Document, "NOTES", "Standard").Succeeded);
                }
                else if (name == "DIMSTYLE" && !model.Document.Database.DimStyleTable.Has("ARCH"))
                {
                    Assert.True(CadDimStyleEditor.Add(model.Document, "ARCH", "Standard", null).Succeeded);
                }
            };
            model.ShowPointStyle = dialog =>
            {
                ptypeShown++;
                dialog.Tiles.Single(t => t.Mode == 35).IsSelected = true;
                dialog.IsAbsolute = true;
                dialog.PointSize = "2.5";
                return true;
            };

            // Prepare two lines with distinct colours for MATCHPROP.
            DxfColor red = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            model.Execute("CECOLOR 1");
            model.Execute("LINE 0,0 50,0");
            model.Execute(string.Empty);
            string sourceHandle = model.Document.ModelSpace.Block.OfType<DxfLine>().Last().Handle;
            model.Execute("CECOLOR 5");
            model.Execute("LINE 0,100 50,100");
            model.Execute(string.Empty);
            string destHandle = model.Document.ModelSpace.Block.OfType<DxfLine>().Last().Handle;
            model.Execute("CECOLOR BYLAYER");

            string prompt = StartLineWaiting(model);
            int before = model.History.Count;

            // 1. STYLE via Home button and via Annotate › Text launcher.
            model.StartCommandCommand.Execute("STYLE");
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.True(model.Document.Database.TextStyleTable.Has("NOTES"));

            annotate.TextLauncherCommand.Execute(null);
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);

            // 2. DIMSTYLE via Home button and via Annotate › Dimensions launcher.
            model.StartCommandCommand.Execute("DIMSTYLE");
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.True(model.Document.Database.DimStyleTable.Has("ARCH"));

            annotate.DimensionsLauncherCommand.Execute(null);
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.Equal(new[] { "STYLE", "STYLE", "DIMSTYLE", "DIMSTYLE" }, styleDialogs);

            // 3. PTYPE via Home › Utilities slide-out.
            model.StartCommandCommand.Execute("PTYPE");
            Assert.Equal(1, ptypeShown);
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.Equal(35, model.Document.Database.Pdmode);
            Assert.Equal(2.5, model.Document.Database.Pdsize, 6);

            // 4. BASE via Home / Insert Set Base Point button.
            model.StartCommandCommand.Execute("BASE");
            Assert.True(model.IsCommandRunning);
            Assert.Contains("Enter base point", model.Prompt);
            model.Execute("15,25");
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.Equal(15.0, model.Document.Database.Insbase.X, 6);
            Assert.Equal(25.0, model.Document.Database.Insbase.Y, 6);

            // 5. MATCHPROP via Home › Properties › Match Properties button.
            model.StartCommandCommand.Execute("MATCHPROP");
            Assert.True(model.IsCommandRunning);
            Assert.Contains("Select source object", model.Prompt);
            model.Session.FeedSelection(new[] { sourceHandle });
            model.Session.FeedSelection(new[] { destHandle });
            model.Enter();
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.Equal(red, model.Document.FindEntity(destHandle).Color);

            // No *Cancel* anywhere, Resuming LINE command written, and LINE finishes cleanly.
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
            Assert.Contains(model.History.Skip(before), l =>
                l.StartsWith("Resuming LINE command.", StringComparison.Ordinal)
            );

            model.Execute("100,500");
            model.Execute(string.Empty);
            Assert.Contains(model.Document.ModelSpace.Block.OfType<DxfLine>(), l =>
                Math.Abs(l.StartPoint.X) < 1e-6
                && Math.Abs(l.StartPoint.Y - 500.0) < 1e-6
                && Math.Abs(l.EndPoint.X - 100.0) < 1e-6
                && Math.Abs(l.EndPoint.Y - 500.0) < 1e-6
            );
        }

        [Fact]
        public void UnitsTypedAndAppMenuUnits_DuringLine_OpenUnitsDialogAndResumeLine()
        {
            MainViewModel model = Opened();
            int shown = 0;
            model.ShowDrawingUnits = dialog =>
            {
                shown++;
                if (shown == 1)
                {
                    dialog.LengthType = "Engineering";
                    dialog.LengthPrecision = "0'-0.00\"";
                }
                else
                {
                    dialog.LengthType = "Decimal";
                    dialog.LengthPrecision = "0.0";
                }

                dialog.Close(CadDialogAction.Ok);
                return true;
            };

            string prompt = StartLineWaiting(model);
            int before = model.History.Count;

            // Typed 'UNITS opens the Drawing Units dialog over LINE instead of -UNITS prompts.
            model.Execute("'UNITS");
            Assert.Equal(1, shown);
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.Equal(3, model.Document.Database.Lunits);
            Assert.Equal(2, model.Document.Database.Luprec);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
            Assert.Contains(model.History.Skip(before), l =>
                l.StartsWith("Resuming LINE command.", StringComparison.Ordinal)
            );

            // Application menu › Drawing Utilities › Units also opens the dialog transparently over LINE.
            int beforeMenu = model.History.Count;
            ChooseAppMenuUnits(model);
            Assert.Equal(2, shown);
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.Equal(2, model.Document.Database.Lunits);
            Assert.Equal(1, model.Document.Database.Luprec);
            Assert.DoesNotContain(model.History.Skip(beforeMenu), l => l.Contains("*Cancel*"));
            Assert.Contains(model.History.Skip(beforeMenu), l =>
                l.StartsWith("Resuming LINE command.", StringComparison.Ordinal)
            );
        }

        [Fact]
        public void UnitsTyped_WhenHostHasNoUnitsDialog_FallsBackToMinusUnitsPrompts()
        {
            MainViewModel model = Opened();
            model.ShowDrawingUnits = null;
            StartLineWaiting(model);

            model.Execute("'UNITS");

            Assert.True(model.IsCommandRunning);
            Assert.Equal(">>Enter choice, 1 to 5 <2>:", model.Prompt);
        }

        [Fact]
        public void SettingsAndMatchPropButtonsWhenIdle_StartNormalCommand_RecordHistoryAndRepeatOnEnter()
        {
            MainViewModel model = Opened();
            int styleCount = 0;
            int dimStyleCount = 0;
            int ptypeCount = 0;
            int unitsCount = 0;
            model.StyleDialogRequested += (s, name) =>
            {
                if (name == "STYLE")
                {
                    styleCount++;
                }
                else if (name == "DIMSTYLE")
                {
                    dimStyleCount++;
                }
            };
            model.ShowPointStyle = _ =>
            {
                ptypeCount++;
                return false;
            };
            model.ShowDrawingUnits = dialog =>
            {
                unitsCount++;
                dialog.Close(CadDialogAction.Cancel);
                return true;
            };

            // Dialog buttons when idle: record "Command: <NAME>" and repeat on Enter.
            (Action press, string name, Func<int> count)[] dialogCases =
            {
                (() => model.StartCommandCommand.Execute("STYLE"), "STYLE", () => styleCount),
                (() => model.StartCommandCommand.Execute("DIMSTYLE"), "DIMSTYLE", () => dimStyleCount),
                (() => model.StartCommandCommand.Execute("PTYPE"), "PTYPE", () => ptypeCount),
                (() => ChooseAppMenuUnits(model), "UNITS", () => unitsCount),
            };

            foreach ((Action press, string name, Func<int> count) in dialogCases)
            {
                int beforeHistory = model.History.Count;
                int beforeCount = count();

                press();
                Assert.Equal(beforeCount + 1, count());
                Assert.Contains("Command: " + name, model.History.Skip(beforeHistory));
                Assert.Contains(name, model.RecentCommands);

                model.Enter();
                Assert.Equal(beforeCount + 2, count());
            }

            // BASE when idle starts normally and repeats on Enter.
            int beforeBase = model.History.Count;
            model.StartCommandCommand.Execute("BASE");
            Assert.Contains("Command: BASE", model.History.Skip(beforeBase));
            model.Execute("1,2");
            Assert.False(model.IsCommandRunning);
            model.Enter();
            Assert.True(model.IsCommandRunning);
            Assert.Contains("Enter base point", model.Prompt);
            model.Escape();

            // MATCHPROP when idle starts normally and repeats on Enter.
            int beforeMa = model.History.Count;
            model.StartCommandCommand.Execute("MATCHPROP");
            Assert.Contains("Command: MATCHPROP", model.History.Skip(beforeMa));
            Assert.Contains("Select source object", model.Prompt);
            model.Enter();
            Assert.False(model.IsCommandRunning);
            model.Enter();
            Assert.True(model.IsCommandRunning);
            Assert.Contains("Select source object", model.Prompt);
            model.Escape();
        }

        [Fact]
        public void SettingsButtons_AtTextsEnterText_StillCancelText()
        {
            MainViewModel model = Opened();
            StartTextWaiting(model);
            int before = model.History.Count;

            model.StartCommandCommand.Execute("BASE");

            Assert.Contains(model.History.Skip(before), l => l.Contains("*Cancel*"));
            Assert.Contains("Enter base point", model.Prompt);
        }

        [Fact]
        public void TextAndDimLinear_RenameCurrentStyleTransparentlyViaButton_WriteRenamedExistingStyle()
        {
            MainViewModel model = Opened();
            Assert.True(CadTextStyleEditor.Add(model.Document, "NOTES", "Standard").Succeeded);
            Assert.True(CadTextStyleEditor.SetCurrent(model.Document, "NOTES").Succeeded);
            Assert.True(CadDimStyleEditor.Add(model.Document, "ARCH", "Standard", null).Succeeded);
            Assert.True(CadDimStyleEditor.SetCurrent(model.Document, "ARCH").Succeeded);

            model.StyleDialogRequested += (s, name) =>
            {
                if (name == "STYLE")
                {
                    Assert.True(CadTextStyleEditor.Rename(model.Document, "NOTES", "LABELS").Succeeded);
                }
                else if (name == "DIMSTYLE")
                {
                    Assert.True(CadDimStyleEditor.Rename(model.Document, "ARCH", "METRIC").Succeeded);
                }
            };

            // 1. TEXT: at Specify start point of text, press Text Style button and rename NOTES -> LABELS.
            model.Execute("TEXT");
            Assert.StartsWith("Specify start point of text", model.Prompt);
            model.StartCommandCommand.Execute("STYLE");
            Assert.True(model.IsCommandRunning);
            Assert.StartsWith("Specify start point of text", model.Prompt);

            model.Execute("0,0");
            model.Execute("5");
            model.Execute("0");
            model.Execute("Hello");
            model.Execute(string.Empty);
            Assert.False(model.IsCommandRunning);

            DxfDBText madeText = model.Document.ModelSpace.Block.OfType<DxfDBText>().Last();
            Assert.Equal("LABELS", madeText.TextStyleName);
            Assert.True(model.Document.Database.TextStyleTable.Has(madeText.TextStyleName));

            // 2. DIMLINEAR: while waiting for second extension line, press Dimension Style and rename ARCH -> METRIC.
            model.Execute("DIMLINEAR");
            model.Execute("0,0");
            model.StartCommandCommand.Execute("DIMSTYLE");
            Assert.True(model.IsCommandRunning);
            model.Execute("100,0");
            model.Execute("50,30");
            Assert.False(model.IsCommandRunning);

            DxfDimension madeDim = model.Document.ModelSpace.Block.OfType<DxfDimension>().Last();
            Assert.Equal("METRIC", madeDim.DimensionStyleName);
            Assert.True(model.Document.Database.DimStyleTable.Has(madeDim.DimensionStyleName));
        }
    }
}
