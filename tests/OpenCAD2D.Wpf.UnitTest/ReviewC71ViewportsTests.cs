using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The review of C71: VPORTS in a layout run for a program asks its prompts and shows no dialog, a view picked for a tile
    /// keeps its target and twist as AutoCAD 2021 keeps them in a viewport, and a spacing that leaves no room makes nothing.
    /// </summary>
    public sealed class ReviewC71ViewportsTests
    {
        private static MainViewModel Layout(TestFolder folder, out List<ViewportsViewModel> shown)
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(300, 200, 0)));
            db.ViewTable.Add(
                new DxfViewTableRecord
                {
                    Name = "V3",
                    CenterPoint = new GeoPoint2(16, 44),
                    Height = 50,
                    Width = 88,
                    Target = new GeoPoint3(4, 0, 0),
                    ViewTwist = Math.PI / 6.0,
                }
            );
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("vports.dxf", db)));
            model.SelectSpace(model.Document.Spaces.First(s => s.Name == "Layout1"));
            var asked = new List<ViewportsViewModel>();
            model.ShowViewports = dialog =>
            {
                asked.Add(dialog);
                return false;
            };
            shown = asked;
            return model;
        }

        private static List<DxfViewport> Made(MainViewModel model) =>
            model
                .Document.CurrentSpace.Layout.GetViewports()
                .Where(v => v.Number != 1)
                .OrderBy(v => v.CenterPoint.X)
                .ThenBy(v => v.CenterPoint.Y)
                .ToList();

        private static void Type(MainViewModel model, string line)
        {
            model.CommandText = line;
            model.SubmitCommand();
        }

        [Fact]
        public void RunByAScript_ItAsksThePromptsAndShowsNoDialog()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Layout(folder, out List<ViewportsViewModel> shown);
                string script = Path.Combine(folder.FullPath, "v.scr");
                File.WriteAllText(script, "VPORTS\nFit\n");
                Type(model, "FILEDIA");
                Type(model, "0");
                Type(model, "SCRIPT");
                Type(model, script);

                Assert.Empty(shown);
                Assert.Single(Made(model));
            }
        }

        [Fact]
        public void FedByAProgram_ItAsksThePromptsAndShowsNoDialog()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Layout(folder, out List<ViewportsViewModel> shown);

                model.Session.FeedForProgram(() =>
                {
                    Type(model, "VPORTS");
                    Type(model, "Fit");
                    return true;
                });

                Assert.Empty(shown);
                Assert.Single(Made(model));
            }
        }

        [Fact]
        public void FromAutoLisp_ItAsksThePrompts_AndAfterInitdiaItShowsTheDialog()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Layout(folder, out List<ViewportsViewModel> shown);

                Type(model, "(command \"_.VPORTS\" \"_Fit\")");
                Assert.Empty(shown);
                Assert.Single(Made(model));

                Type(model, "(progn (initdia) (command \"_.VPORTS\"))");
                Assert.Single(shown);
            }
        }

        [Fact]
        public void ANamedViewPickedKeepsItsTargetAndItsTwist()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Layout(folder, out _);
                model.ShowViewports = dialog =>
                {
                    dialog.Configuration = "Single";
                    dialog.ChangeViewTo = "V3";
                    return true;
                };

                Type(model, "VPORTS");
                Type(model, string.Empty);

                DxfViewport made = Assert.Single(Made(model));
                Assert.Equal(16.0, made.ViewCenter.X, 9);
                Assert.Equal(44.0, made.ViewCenter.Y, 9);
                Assert.Equal(4.0, made.ViewTarget.X, 9);
                Assert.Equal(Math.PI / 6.0, made.TwistAngle, 9);

                Assert.True(model.Document.Undo());
                Assert.Empty(Made(model));
                Assert.True(model.Document.Redo());
                Assert.Equal(Math.PI / 6.0, Assert.Single(Made(model)).TwistAngle, 9);
            }
        }

        [Theory]
        [InlineData(1.0)]
        [InlineData(3.0)]
        public void ASpacingThatLeavesNoRoomMakesNothing(double times)
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Layout(folder, out _);
                model.ShowViewports = dialog =>
                {
                    dialog.Configuration = "Two: Vertical";
                    dialog.Spacing = (100.0 * times).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    return true;
                };

                // An area 100 wide from x = 10.1, where a spacing of 100 left a viewport some 1E-15 wide.
                Type(model, "VPORTS");
                Type(model, "10.1,10.1");
                Type(model, "#110.1,110.1");

                Assert.False(model.IsCommandRunning);
                Assert.Empty(Made(model));
                Assert.Contains(model.Session.History, line => line.Contains("*Invalid*"));
            }
        }

        [Fact]
        public void ThroughAViewportTheyAreMadeOnThePaper_WhicheverWayTheCornersAreGiven_AndEscMakesNothing()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Layout(folder, out _);
                Type(model, "MVIEW");
                Type(model, "200,200");
                Type(model, "#250,250");
                DxfViewport first = Assert.Single(Made(model));
                Type(model, "MSPACE");
                Assert.Equal(first.Handle, model.Document.ActiveViewport?.Handle);
                model.ShowViewports = dialog =>
                {
                    dialog.Configuration = "Two: Horizontal";
                    return true;
                };

                Type(model, "VPORTS");
                Assert.Null(model.Document.ActiveViewport);
                model.Session.Escape();
                Assert.Equal(first.Handle, model.Document.ActiveViewport?.Handle);
                Assert.Single(Made(model));

                Type(model, "VPORTS");
                Type(model, "20,20");
                model.Session.Escape();
                Assert.Single(Made(model));

                Type(model, "VPORTS");
                Type(model, "120,120");
                Type(model, "#20,20");
                Assert.Equal(first.Handle, model.Document.ActiveViewport?.Handle);
                List<DxfViewport> made = Made(model).Where(v => v.Handle != first.Handle).ToList();
                Assert.Equal(2, made.Count);
                Assert.All(made, v => Assert.Equal(70.0, v.CenterPoint.X, 9));
                Assert.All(made, v => Assert.Equal(50.0, v.Height, 9));
            }
        }
    }
}
