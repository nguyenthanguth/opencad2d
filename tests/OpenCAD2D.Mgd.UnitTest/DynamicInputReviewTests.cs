using System;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Plugins;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// Dynamic input goes by the kind of a tool's question, not by its words, and a command a tool runs with PAUSE shows the
    /// fields it shows when typed.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class DynamicInputReviewTests
    {
        private static void Cursor(MainViewModel model, double x, double y)
        {
            model.Session.Cursor = new GeoPoint2(x, y);
            model.SetCursor(x, y);
        }

        private static void Fields(MainViewModel model, bool polar, string first, string second)
        {
            Assert.True(model.IsDynamicInputFields, model.Session.Prompt.Message);
            Assert.Equal(
                (model.Session.Prompt.Message, polar, first, second),
                (
                    model.Session.Prompt.Message,
                    model.IsDynamicInputPolar,
                    model.DynamicInputFirst,
                    model.DynamicInputSecond
                )
            );
        }

        [Fact]
        public void TheKindOfAQuestion_NotItsWords_AndACommandRunWithPause_AsWhenTyped()
        {
            string folder = Path.Combine(Path.GetTempPath(), "c72r-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            MainViewModel model = null;

            // A step that fails ends the tool's questions, so that the window's thread ends and the failure is said.
            Action Step(Action step) =>
                () =>
                {
                    try
                    {
                        step();
                    }
                    catch
                    {
                        for (int i = 0; i < 12 && model.Session.IsRunning; i++)
                        {
                            model.Session.Escape();
                        }

                        throw;
                    }
                };

            try
            {
                WindowTests.InWindow(
                    () =>
                    {
                        Hosting.MgdHost.Register();
                        model = new MainViewModel { SettingsPath = Path.Combine(folder, "settings.json") };
                        CadCodeHost.ActiveSession = () => model.Session;
                        string file = Path.Combine(folder, "empty.dxf");
                        new DxfDatabase("AC1032").Save(file);
                        Assert.True(model.Open(file));
                        CadPlugin
                            .FromAssemblies("Sample", new[] { typeof(SampleTool.Commands).Assembly })
                            .AddTo(model.Session.Registry);
                        model.Snap.IsOn = false;
                        model.Snap.Ortho = false;
                        model.Snap.Polar = false;
                        model.DynamicInput.IsOn = true;
                        model.Execute("BASEDMORE");
                    },
                    Step(() =>
                    {
                        // GetPoint asks a point, whatever its words say: a band to the cursor, no rectangle.
                        Assert.Equal("Corner of the wall", model.Session.Prompt.Message);
                        Assert.False(model.Session.Prompt.AsksCorner);
                        Cursor(model, 30, 40);
                        Fields(model, true, "50.00", "53.1");
                        model.Execute("1,1");
                    }),
                    Step(() =>
                    {
                        Assert.True(model.Session.Prompt.AsksCorner);
                        Cursor(model, 30, 40);
                        Fields(model, false, "30.00", "40.00");
                        model.Execute("2,2");
                    }),
                    Step(() =>
                    {
                        Assert.Equal("How far", model.Session.Prompt.Message);
                        Cursor(model, 30, 40);
                        Assert.False(model.IsDynamicInputFields);
                        Assert.True(model.IsDynamicInputLength);
                        Assert.Equal("50.00", model.DynamicInputFirst);
                        model.Execute("7");
                    }),
                    Step(() =>
                    {
                        // RECTANG's other corner, by a tool: X and Y from the first corner.
                        Cursor(model, 1030, 1040);
                        Fields(model, false, "30.00", "40.00");
                        model.Execute("1100,1100");
                    }),
                    Step(() =>
                    {
                        // LINE's next point, by a tool: the length and the angle.
                        Cursor(model, 30, 40);
                        Fields(model, true, "50.00", "53.1");
                        model.Execute("5,5");
                    }),
                    Step(() =>
                    {
                        // DIMLINEAR's location, by a tool: no length and angle, as typed.
                        Assert.Contains("location", model.Session.Prompt.Message);
                        Cursor(model, 130, 40);
                        Assert.False(model.IsDynamicInputPolar);
                        model.Execute("50,50");
                    }),
                    Step(() =>
                    {
                        // CIRCLE's radius, which takes text too: its field as when typed.
                        Assert.Contains("radius", model.Session.Prompt.Message);
                        Cursor(model, 30, 40);
                        Assert.True(model.IsDynamicInputFields || model.IsDynamicInputLength);
                        model.Execute("10");
                    })
                );
                Assert.False(model.Session.IsRunning);
            }
            finally
            {
                CadCodeHost.ActiveSession = null;
                Directory.Delete(folder, true);
            }
        }

        // A window of a tool asks with no command running: the question is code's all the same.
        [Fact]
        public void APointAskedByAToolsWindow_FromABasePoint_ShowsTheLengthAndTheAngle()
        {
            using var drawing = new Typed();
            drawing.Outside();
        }

        // What is typed into the fields at a tool's point from (100, 100), the last point elsewhere, the cursor to its right.
        [Theory]
        [InlineData("50", 150, 100)]
        [InlineData("10,20", 110, 120)]
        [InlineData("@10<90", 100, 110)]
        [InlineData("10<90", 100, 110)]
        [InlineData("#10,20", 10, 20)]
        public void TypedAtAToolsPoint_FromItsBasePoint(string typed, double x, double y)
        {
            using var drawing = new Typed();
            drawing.Check(typed, new GeoPoint2(x, y));
        }

        private sealed class Typed : Drawings
        {
            internal void Outside()
            {
                string folder = Path.Combine(Path.GetTempPath(), "c72o-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                MainViewModel model = null;
                bool? polar = null;

                try
                {
                    WindowTests.InWindow(
                        () =>
                        {
                            Hosting.MgdHost.Register();
                            model = new MainViewModel { SettingsPath = Path.Combine(folder, "settings.json") };
                            CadCodeHost.ActiveSession = () => model.Session;
                            string file = Path.Combine(folder, "empty.dxf");
                            new DxfDatabase("AC1032").Save(file);
                            Assert.True(model.Open(file));
                            model.DynamicInput.IsOn = true;
                        },
                        () =>
                        {
                            var ed = new ApplicationServices.Document(model.Session).Editor;
                            var asked = new EditorInput.PromptPointOptions("\nNext: ")
                            {
                                UseBasePoint = true,
                                BasePoint = new OpenCAD2D.Geometry.Point3d(0, 0, 0),
                            };
                            ed.GetPoint(asked);
                        },
                        () =>
                        {
                            Cursor(model, 30, 40);
                            polar = model.IsDynamicInputPolar;
                            model.Session.Escape();
                        }
                    );
                    Assert.True(polar);
                }
                finally
                {
                    CadCodeHost.ActiveSession = null;
                    Directory.Delete(folder, true);
                }
            }

            internal void Check(string typed, GeoPoint2 expected)
            {
                string folder = Path.Combine(Path.GetTempPath(), "c72t-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                MainViewModel model = null;
                EditorInput.PromptPointResult got = null;

                try
                {
                    WindowTests.InWindow(
                        () =>
                        {
                            Hosting.MgdHost.Register();
                            model = new MainViewModel { SettingsPath = Path.Combine(folder, "settings.json") };
                            CadCodeHost.ActiveSession = () => model.Session;
                            string file = Path.Combine(folder, "empty.dxf");
                            new DxfDatabase("AC1032").Save(file);
                            Assert.True(model.Open(file));
                            model.Snap.IsOn = false;
                            model.Snap.Ortho = false;
                            model.Snap.Polar = false;
                            model.DynamicInput.IsOn = true;
                            model.Session.Registry.Add(new CadCommand("Q", c => CadCodeRun.Body(c, () =>
                                    {
                                        var ed = new ApplicationServices.Document(model.Session).Editor;
                                        var asked = new EditorInput.PromptPointOptions("\nNext: ")
                                        {
                                            UseBasePoint = true,
                                            BasePoint = new OpenCAD2D.Geometry.Point3d(100, 100, 0),
                                        };
                                        got = ed.GetPoint(asked);
                                    })) { AsksForCode = true });
                            model.Execute("Q");
                        },
                        () =>
                        {
                            Cursor(model, 500, 100);
                            Assert.True(model.IsDynamicInputPolar);
                            model.CommandText = typed;
                            model.SubmitCommand();
                        }
                    );
                    Assert.NotNull(got);
                    Assert.Equal(expected.X, got.Value.X, 9);
                    Assert.Equal(expected.Y, got.Value.Y, 9);
                }
                finally
                {
                    CadCodeHost.ActiveSession = null;
                    Directory.Delete(folder, true);
                }
            }
        }
    }
}
