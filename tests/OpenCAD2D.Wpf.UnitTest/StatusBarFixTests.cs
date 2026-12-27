using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonTabHarness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The status bar and the command line against AutoCAD 2021 (review U7): the annotation scale list a new drawing and a DXF
    /// read have, ORTHO and POLAR turned on one against the other by the buttons and keys but not by typed variables, the
    /// line "&lt;Grid on&gt;" the toggles write, the refusal of a scale not in the list, and the tooltips of the toggles; no
    /// window shown.
    /// </summary>
    public sealed class StatusBarFixTests
    {
        private static void OnModel(Action<MainViewModel, string> test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    using (var folder = new TestFolder())
                    {
                        var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                        model.SetCanvasSize(1000, 600);
                        LetGoOfTheWindow(model);
                        test(model, folder.FullPath);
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

        private static string Value(MainViewModel model, string name) =>
            model.Session.Registry.FindVariable(name).GetValue(model.Session);

        private static StatusToggleViewModel Toggle(MainViewModel model, string name) =>
            model.Toggles.First(t => t.Name == name);

        private static void Type(MainViewModel model, string variable, string value)
        {
            model.Execute(variable);
            model.Execute(value);
        }

        private static readonly string[] Metric =
        {
            "1:1",
            "1:2",
            "1:4",
            "1:5",
            "1:8",
            "1:10",
            "1:16",
            "1:20",
            "1:30",
            "1:40",
            "1:50",
            "1:100",
            "2:1",
            "4:1",
            "8:1",
            "10:1",
            "100:1",
        };

        private static readonly string[] MetricMenu = Metric.Concat(new[] { string.Empty, "Custom..." }).ToArray();

        [Fact]
        public void ANewDrawing_ListsAutoCadsScales_AndTakesOneFromTheMenuAndOneTyped()
        {
            OnModel(
                (model, folder) =>
                {
                    model.NewDrawing();

                    Assert.Equal(MetricMenu, model.ScaleMenu().Select(i => i.Header));
                    Assert.Equal("1:1", model.StatusScale);

                    model.ScaleMenu().First(i => i.Header == "1:50").Command.Execute(null);
                    Assert.Equal("1:50", model.Document.Database.Cannoscale);
                    Assert.Equal("1:50", model.StatusScale);
                    Assert.True(model.Undo());
                    Assert.Equal("1:1", model.Document.Database.Cannoscale);

                    Type(model, "CANNOSCALE", "1:100");
                    Assert.Equal("1:100", model.Document.Database.Cannoscale);
                }
            );
        }

        [Fact]
        public void AMetricDxfWithNoScaleList_ListsTheMetricScales_AndTakesCannoscale150()
        {
            OnModel(
                (model, folder) =>
                {
                    string path = Path.Combine(folder, "room.dxf");
                    DxfDatabase room = TestFiles.Room(out _, out _);
                    room.SetHeader("$MEASUREMENT", new DxfTypedValue(70, "1"));
                    room.Save(path);
                    Assert.True(model.Open(path));

                    Assert.Equal(MetricMenu, model.ScaleMenu().Select(i => i.Header));
                    Type(model, "CANNOSCALE", "1:50");
                    Assert.Equal("1:50", model.Document.Database.Cannoscale);
                }
            );
        }

        [Fact]
        public void ADxfInMillimetresWithNoMeasurement_ListsTheMetricScales_AndTakesCannoscale150()
        {
            OnModel(
                (model, folder) =>
                {
                    string path = Path.Combine(folder, "room.dxf");
                    DxfDatabase room = TestFiles.Room(out _, out _);
                    room.Insunits = DxfUnits.Millimeters;
                    room.Save(path);
                    Assert.True(model.Open(path));

                    Assert.Equal(MetricMenu, model.ScaleMenu().Select(i => i.Header));
                    Type(model, "CANNOSCALE", "1:50");
                    Assert.Equal("1:50", model.Document.Database.Cannoscale);
                }
            );
        }

        [Fact]
        public void ADxfWithNoScaleListAndNoMeasurement_ListsTheImperialScales_AsAutoCadReadsIt()
        {
            OnModel(
                (model, folder) =>
                {
                    string path = Path.Combine(folder, "room.dxf");
                    DxfDatabase room = TestFiles.Room(out _, out _);
                    room.Insunits = DxfUnits.Undefined;
                    room.Save(path);
                    // A drawing made in code says it is metric: the file is left without that variable.
                    string text = File.ReadAllText(path);
                    string bare = Regex.Replace(text, "  9\r?\n\\$MEASUREMENT\r?\n *70\r?\n *1\r?\n", string.Empty);
                    Assert.NotEqual(text.Length, bare.Length);
                    File.WriteAllText(path, bare);
                    Assert.True(model.Open(path));

                    string[] names = model.ScaleMenu().Select(i => i.Header).ToArray();
                    Assert.Equal(19, names.Length);
                    Assert.Equal("1:1", names[0]);
                    Assert.Equal("1/4\" = 1'-0\"", names[8]);
                    Assert.Equal(string.Empty, names[17]);
                    Assert.Equal("Custom...", names[18]);

                    model.ScaleMenu().First(i => i.Header == "1/4\" = 1'-0\"").Command.Execute(null);
                    Assert.Equal("1/4\" = 1'-0\"", model.Document.Database.Cannoscale);
                }
            );
        }

        [Fact]
        public void AMetricDwgWithNoScaleList_IsGivenTheMetricScalesAsItIsShown()
        {
            OnModel(
                (model, folder) =>
                {
                    var database = new DxfDatabase("AC1027");
                    database.SetHeader("$MEASUREMENT", new DxfTypedValue(70, "1"));
                    string path = Path.Combine(folder, "plain.dwg");
                    CadDocument.From(database, "plain.dwg").SaveAs(path);
                    Assert.True(CadDrawingFile.IsDwg(path));
                    Assert.True(model.Open(path));

                    Assert.Equal(MetricMenu, model.ScaleMenu().Select(i => i.Header));
                    Type(model, "CANNOSCALE", "1:50");
                    Assert.Equal("1:50", model.Document.Database.Cannoscale);
                }
            );
        }

        [Fact]
        public void TheSampleTemplate_StartsADrawingWithTheScaleList()
        {
            OnModel(
                (model, folder) =>
                {
                    string template = Path.Combine(
                        AppDomain.CurrentDomain.BaseDirectory,
                        "DrawingTemplates",
                        "OpenCAD2D-mm.dwt"
                    );
                    Assert.NotNull(model.NewDrawingFrom(template));

                    Assert.Equal(MetricMenu, model.ScaleMenu().Select(i => i.Header));
                    Type(model, "CANNOSCALE", "1:50");
                    Assert.Equal("1:50", model.Document.Database.Cannoscale);
                }
            );
        }

        [Fact]
        public void AScaleNotInTheList_IsRefusedAsAutoCadRefusesIt_WithNoExceptionText()
        {
            OnModel(
                (model, folder) =>
                {
                    model.NewDrawing();
                    int from = model.History.Count;

                    Type(model, "CANNOSCALE", "1:7");

                    string[] lines = model.History.Skip(from).ToArray();
                    Assert.Contains("Cannot set CANNOSCALE to that value.", lines);
                    Assert.Contains("*Invalid*", lines);
                    Assert.DoesNotContain(lines, l => l.Contains("Parameter"));
                    Assert.Equal("1:1", model.Document.Database.Cannoscale);
                }
            );
        }

        [Fact]
        public void OrthoOnTurnsPolarOff_AndPolarOnTurnsOrthoOff_ByTheButtonsAndTheKeys()
        {
            OnModel(
                (model, folder) =>
                {
                    model.NewDrawing();
                    Assert.True(Toggle(model, "POLAR").IsOn);
                    Assert.False(Toggle(model, "ORTHO").IsOn);
                    Assert.Equal("63", Value(model, "AUTOSNAP"));

                    Toggle(model, "ORTHO").IsOn = true;
                    Assert.False(Toggle(model, "POLAR").IsOn);
                    Assert.Equal("1", Value(model, "ORTHOMODE"));
                    Assert.Equal("55", Value(model, "AUTOSNAP"));

                    Toggle(model, "POLAR").IsOn = true;
                    Assert.False(Toggle(model, "ORTHO").IsOn);
                    Assert.Equal("0", Value(model, "ORTHOMODE"));
                    Assert.Equal("63", Value(model, "AUTOSNAP"));

                    Assert.True(model.RunKey("F8"));
                    Assert.True(Toggle(model, "ORTHO").IsOn);
                    Assert.False(Toggle(model, "POLAR").IsOn);

                    Assert.True(model.RunKey("F10"));
                    Assert.True(Toggle(model, "POLAR").IsOn);
                    Assert.False(Toggle(model, "ORTHO").IsOn);

                    // Turning one off leaves the other as it is.
                    Assert.True(model.RunKey("F10"));
                    Assert.False(Toggle(model, "POLAR").IsOn);
                    Assert.False(Toggle(model, "ORTHO").IsOn);
                }
            );
        }

        [Fact]
        public void TheOrthoCommand_TurnsPolarOff_AsTheKeyDoes()
        {
            OnModel(
                (model, folder) =>
                {
                    model.NewDrawing();
                    Assert.True(Toggle(model, "POLAR").IsOn);

                    model.Execute("ORTHO");
                    model.Execute("ON");

                    Assert.True(Toggle(model, "ORTHO").IsOn);
                    Assert.False(Toggle(model, "POLAR").IsOn);
                    Assert.Equal("55", Value(model, "AUTOSNAP"));
                }
            );
        }

        [Fact]
        public void TypedOrthomodeTurnsPolarOff_AndTypedAutosnapLeavesOrthoOn_AsAutoCadDoes()
        {
            OnModel(
                (model, folder) =>
                {
                    model.NewDrawing();
                    Assert.True(Toggle(model, "POLAR").IsOn);

                    Type(model, "ORTHOMODE", "1");
                    Assert.True(Toggle(model, "ORTHO").IsOn);
                    Assert.False(Toggle(model, "POLAR").IsOn);
                    Assert.Equal("55", Value(model, "AUTOSNAP"));

                    Type(model, "AUTOSNAP", "63");
                    Assert.True(Toggle(model, "ORTHO").IsOn);
                    Assert.True(Toggle(model, "POLAR").IsOn);
                }
            );
        }

        [Fact]
        public void TheKeysAndButtons_WriteWhatAutoCadWrites_AndTypedVariablesWriteNothing()
        {
            OnModel(
                (model, folder) =>
                {
                    model.NewDrawing();
                    model.Execute("LINE");
                    model.Execute("0,0");
                    string prompt = model.Prompt;

                    string[,] keys =
                    {
                        { "F7", "<Grid on>" },
                        { "F7", "<Grid off>" },
                        { "F9", "<Snap on>" },
                        { "F9", "<Snap off>" },
                        { "F10", "<Polar off>" },
                        { "F10", "<Polar on>" },
                        { "F8", "<Ortho on>" },
                        { "F8", "<Ortho off>" },
                        { "F11", "<Object Snap Tracking off>" },
                        { "F11", "<Object Snap Tracking on>" },
                        { "F3", "<Osnap off>" },
                        { "F3", "<Osnap on>" },
                        { "F12", "<Dynamic Input off>" },
                        { "F12", "<Dynamic Input on>" },
                    };

                    for (int i = 0; i < keys.GetLength(0); i++)
                    {
                        Assert.True(model.RunKey(keys[i, 0]), keys[i, 0]);
                        Assert.Equal(keys[i, 1], model.History.Last());
                        Assert.True(model.IsCommandRunning);
                        Assert.Equal(prompt, model.Prompt);
                    }

                    // The button is the property the key sets, and writes the line too.
                    Toggle(model, "GRID").IsOn = true;
                    Assert.Equal("<Grid on>", model.History.Last());

                    // ORTHO turned on takes POLAR off and says only "<Ortho on>".
                    int from = model.History.Count;
                    Toggle(model, "ORTHO").IsOn = true;
                    Assert.Equal(new[] { "<Ortho on>" }, model.History.Skip(from));
                }
            );
        }

        [Fact]
        public void TypedVariablesCommandsAndTheDraftingSettings_WriteNoToggleLine()
        {
            OnModel(
                (model, folder) =>
                {
                    model.NewDrawing();
                    int from = model.History.Count;

                    Type(model, "GRIDMODE", "1");
                    Type(model, "AUTOSNAP", "55");
                    Type(model, "OSMODE", "16391");
                    Type(model, "DYNMODE", "0");
                    model.Execute("ORTHO");
                    model.Execute("ON");

                    Assert.DoesNotContain(model.History.Skip(from), l => l.StartsWith("<", StringComparison.Ordinal));
                }
            );
        }

        [Fact]
        public void ATypedSnapmode_WritesNoSnapLine_ButTheKeyDoes()
        {
            OnModel(
                (model, folder) =>
                {
                    model.NewDrawing();
                    int from = model.History.Count;

                    Type(model, "SNAPMODE", "1");
                    Assert.True(Toggle(model, "SNAP").IsOn);
                    Assert.DoesNotContain(model.History.Skip(from), l => l.StartsWith("<", StringComparison.Ordinal));

                    Assert.True(model.RunKey("F9"));
                    Assert.Equal("<Snap off>", model.History.Last());
                }
            );
        }

        // The switch of Quick Properties is kept at once, as POLAR's: no command need end after it for it to hold at the next start.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void QuickPropertiesSwitched_IsKeptAtOnce(bool byTheKey)
        {
            OnModel(
                (model, folder) =>
                {
                    model.NewDrawing();

                    if (byTheKey)
                    {
                        Assert.True(model.RunKey("Ctrl+Shift+P"));
                    }
                    else
                    {
                        Toggle(model, "QP").IsOn = true;
                    }

                    Assert.Equal(1, model.QuickPropertiesMode);
                    Assert.Equal(
                        "1",
                        GlobalSettings.Load(Path.Combine(folder, "settings.json")).SavedVariables["QPMODE"]
                    );
                }
            );
        }

        [Fact]
        public void TheSixDraftingToggles_HaveATooltipNamingTheSettingAndItsKey()
        {
            OnModel(
                (model, folder) =>
                {
                    model.NewDrawing();

                    Assert.Equal("Display grid (GRIDMODE, F7)", Toggle(model, "GRID").ToolTip);
                    Assert.Equal("Snap mode (SNAPMODE, F9)", Toggle(model, "SNAP").ToolTip);
                    Assert.Equal("Ortho mode (ORTHOMODE, F8)", Toggle(model, "ORTHO").ToolTip);
                    Assert.Equal("Polar tracking (AUTOSNAP, F10)", Toggle(model, "POLAR").ToolTip);
                    Assert.Equal("Object snap tracking (AUTOSNAP, F11)", Toggle(model, "OTRACK").ToolTip);
                    Assert.Equal("Object snap (OSMODE, F3)", Toggle(model, "OSNAP").ToolTip);
                }
            );
        }
    }
}
