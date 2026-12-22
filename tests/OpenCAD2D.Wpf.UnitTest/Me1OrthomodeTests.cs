using System;
using System.IO;
using System.Linq;
using System.Threading;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonTabHarness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// ORTHOMODE against the polar bit of AUTOSNAP as AutoCAD 2021's console set them (2026-12-22): ORTHOMODE 1 turns POLAR
    /// off, when ORTHOMODE is 1 already too; ORTHOMODE 0 leaves it; the polar bit set leaves ORTHO on. No window shown.
    /// </summary>
    public sealed class Me1OrthomodeTests
    {
        private static void OnModel(Action<MainViewModel> test)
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
                        model.NewDrawing();
                        test(model);
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            Assert.True(failure == null, failure?.ToString());
        }

        private static string Autosnap(MainViewModel model) =>
            model.Session.Registry.FindVariable("AUTOSNAP").GetValue(model.Session);

        private static bool On(MainViewModel model, string toggle) => model.Toggles.First(t => t.Name == toggle).IsOn;

        private static void Type(MainViewModel model, string variable, string value)
        {
            model.Execute(variable);
            model.Execute(value);
        }

        [Fact]
        public void Orthomode1TurnsPolarOffWhetherOrNotOrthoWasOnAlready()
        {
            OnModel(model =>
            {
                Assert.Equal("63", Autosnap(model));

                Type(model, "ORTHOMODE", "1");
                Assert.True(On(model, "ORTHO"));
                Assert.False(On(model, "POLAR"));
                Assert.Equal("55", Autosnap(model));

                Type(model, "AUTOSNAP", "63");
                Assert.True(On(model, "ORTHO"));
                Assert.True(On(model, "POLAR"));

                Type(model, "ORTHOMODE", "1");
                Assert.True(On(model, "ORTHO"));
                Assert.Equal("55", Autosnap(model));
            });
        }

        [Fact]
        public void Orthomode0LeavesPolarAsItIs_AndTheKeysAgreeAfterwards()
        {
            OnModel(model =>
            {
                Type(model, "ORTHOMODE", "1");
                Type(model, "AUTOSNAP", "63");

                Type(model, "ORTHOMODE", "0");
                Assert.False(On(model, "ORTHO"));
                Assert.Equal("63", Autosnap(model));

                model.Execute("(setvar \"ORTHOMODE\" 1)");
                Assert.Equal("55", Autosnap(model));

                Assert.True(model.RunKey("F10"));
                Assert.True(On(model, "POLAR"));
                Assert.False(On(model, "ORTHO"));
                Assert.True(model.RunKey("F8"));
                Assert.True(On(model, "ORTHO"));
                Assert.False(On(model, "POLAR"));
            });
        }
    }
}
