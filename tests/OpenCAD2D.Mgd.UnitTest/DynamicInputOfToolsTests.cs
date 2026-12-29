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
    /// Dynamic input at the points a tool asks from a base point: the length and the angle, as AutoCAD 2021's pointer input
    /// shows a second point, where the other corner of a box keeps X and Y. The tool is typed into the view model; nothing is
    /// shown.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class DynamicInputOfToolsTests
    {
        private static void Cursor(MainViewModel model, double x, double y)
        {
            model.Session.Cursor = new GeoPoint2(x, y);
            model.SetCursor(x, y);
        }

        private static void Fields(MainViewModel model, bool polar, string first, string second)
        {
            Assert.Equal(polar, model.IsDynamicInputPolar);
            Assert.True(model.IsDynamicInputFields);
            Assert.Equal(first, model.DynamicInputFirst);
            Assert.Equal(second, model.DynamicInputSecond);
        }

        [Fact]
        public void AToolsPointFromABasePoint_AndAJigsPoint_ShowTheLengthAndTheAngle_ItsCornerXAndY()
        {
            string folder = Path.Combine(Path.GetTempPath(), "c72-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            MainViewModel model = null;

            // A step that fails ends the tool's question, so that the window's thread ends and the failure is said.
            Action Step(Action step) =>
                () =>
                {
                    try
                    {
                        step();
                    }
                    catch
                    {
                        // The tool goes on to its next question when told Cancel.
                        for (int i = 0; i < 5 && model.Session.IsRunning; i++)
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
                        model.Execute("BASED");
                    },
                    Step(() =>
                    {
                        Assert.Equal("Next", model.Session.Prompt.Message);
                        Cursor(model, 30, 40);
                        Fields(model, true, "50.00", "53.1");
                        Assert.True(model.IsDynamicInputLength);
                        Assert.True(model.IsDynamicInputAngle);
                        model.Execute("1,1");
                    }),
                    Step(() =>
                    {
                        Assert.Equal("Other", model.Session.Prompt.Message);
                        Cursor(model, 30, 40);
                        Fields(model, false, "30.00", "40.00");
                        model.Execute("2,2");
                    }),
                    Step(() =>
                    {
                        Assert.Equal("End", model.Session.Prompt.Message);
                        Cursor(model, 0, 25);
                        Fields(model, true, "25.00", "90.0");
                        model.Session.Escape();
                    })
                );
            }
            finally
            {
                CadCodeHost.ActiveSession = null;
                Directory.Delete(folder, true);
            }
        }
    }
}
