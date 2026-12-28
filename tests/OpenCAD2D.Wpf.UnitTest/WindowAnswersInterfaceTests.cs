using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What only AutoCAD 2021's window could tell (W1, 2026-12-29), measured in an acad.exe of our own: the fields of a grip
    /// stretched and their locks, a click after an object snap override, a click at "ALL or AUto?" and the Viewports dialog.
    /// </summary>
    public class WindowAnswersInterfaceTests
    {
        // A line (0, 0)-(100, 0), an open polyline (0, 100)-(100, 100)-(100, 150) and a circle about (300, 0) of radius 20.
        private static MainViewModel Drawing(TestFolder folder, out string line, out string open, out string circle)
        {
            var db = new DxfDatabase("AC1027");
            var first = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var vertices = new DxfPolyline();
            vertices.AddVertexAt(0, new GeoPoint2(0, 100), 0.0, 0.0, 0.0);
            vertices.AddVertexAt(1, new GeoPoint2(100, 100), 0.0, 0.0, 0.0);
            vertices.AddVertexAt(2, new GeoPoint2(100, 150), 0.0, 0.0, 0.0);
            var round = new DxfCircle(new GeoPoint3(300, 0, 0), new GeoVector3(0, 0, 1), 20);
            db.ModelSpace.AppendEntity(first);
            db.ModelSpace.AppendEntity(vertices);
            db.ModelSpace.AppendEntity(round);
            line = first.Handle;
            open = vertices.Handle;
            circle = round.Handle;
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("window.dxf", db)));
            return model;
        }

        private static void Stretch(MainViewModel model, string handle, int grip, int divis, double x, double y)
        {
            model.Session.Remembered["dyndivis"] = divis;
            Assert.True(model.Session.StartGripEdit(new[] { new KeyValuePair<string, int>(handle, grip) }));
            Cursor(model, x, y);
        }

        private static void Cursor(MainViewModel model, double x, double y)
        {
            model.Session.Cursor = new GeoPoint2(x, y);
            model.SetCursor(x, y);
        }

        private static string[] Names(MainViewModel model) => model.GripDimensionFields.Select(f => f.Name).ToArray();

        private static string Active(MainViewModel model) => model.GripDimensionFields.Single(f => f.IsActive).Name;

        private static DynamicInputDimensionViewModel Field(MainViewModel model, string name) =>
            model.GripDimensionFields.Single(f => f.Name == name);

        private static void Tab(MainViewModel model, int times = 1)
        {
            for (int i = 0; i < times; i++)
            {
                Assert.True(model.TabDynamicInput());
            }
        }

        private static double LengthOf(MainViewModel model, string line)
        {
            var found = (DxfLine)model.Document.FindEntity(line);
            return found.StartPoint.DistanceTo(found.EndPoint);
        }

        [Fact]
        public void ALinesFields_StartAtTheChangeInLength_AndTabGoesLengthAngleAngleChange()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out string line, out _, out _);
                Stretch(model, line, 1, 2, 100, 100);
                var seen = new List<string>();

                for (int i = 0; i < 5; i++)
                {
                    seen.Add(Active(model));
                    Tab(model);
                }

                Assert.Equal(new[] { "Length change", "Length", "Angle", "Angle change", "Length change" }, seen);
                Assert.Equal(new[] { "Length", "Angle", "Angle change", "Length change" }, Names(model));
            }
        }

        [Fact]
        public void AVertexHasNoAngleField_AndGivesEachSegmentsThreeInTurn_FromTheLengthBefore()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out _, out string open, out _);
                Stretch(model, open, 1, 2, 110, 95);

                Assert.Equal(
                    new[]
                    {
                        "Length (before)",
                        "Angle change (before)",
                        "Length change (before)",
                        "Length (after)",
                        "Angle change (after)",
                        "Length change (after)",
                    },
                    Names(model)
                );
                Assert.Equal("Length (before)", Active(model));
            }
        }

        [Fact]
        public void ACircleHasTheRadiusAndItsChange()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out _, out _, out string circle);
                Stretch(model, circle, 1, 2, 330, 0);

                Assert.Equal(new[] { "Radius", "Radius change" }, Names(model));
                Assert.Equal("Radius", Active(model));
                Assert.Equal("10.00", Field(model, "Radius change").Text);

                Tab(model);
                model.CommandText = "5";
                model.SubmitCommand();

                Assert.Equal(25.0, ((DxfCircle)model.Document.FindEntity(circle)).Radius, 9);
            }
        }

        [Fact]
        public void DyndivisOne_ShowsTheFieldTabHasReachedAndTheNextOne()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out string line, out _, out _);
                Stretch(model, line, 1, 1, 100, 100);

                foreach (
                    string[] pair in new[]
                    {
                        new[] { "Length change", "Length" },
                        new[] { "Length", "Angle" },
                        new[] { "Angle", "Angle change" },
                        new[] { "Angle change", "Length change" },
                    }
                )
                {
                    Assert.Equal(pair, Names(model));
                    Assert.Equal(pair[0], Active(model));
                    Tab(model);
                }
            }
        }

        [Fact]
        public void ALockShowsOnBothFieldsOfItsDimension()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out string line, out _, out _);
                Stretch(model, line, 1, 2, 100, 100);

                model.CommandText = "5";
                Tab(model);

                Assert.True(Field(model, "Length change").IsLocked);
                Assert.True(Field(model, "Length").IsLocked);
                Assert.Equal("105.00", Field(model, "Length").Text);
                Assert.False(Field(model, "Angle").IsLocked);
                Assert.False(Field(model, "Angle change").IsLocked);
            }
        }

        // AutoCAD 2021, a line of 100: the change 5 locked and 7 typed there again gives 112, the field showing 12.
        [Fact]
        public void AChangeInLengthTypedWhileALengthIsLocked_IsAddedToTheLockedLength()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out string line, out _, out _);
                Stretch(model, line, 1, 2, 150, 0);

                model.CommandText = "5";
                Tab(model, 1);
                Tab(model, 3);
                Assert.Equal("Length change", Active(model));
                model.CommandText = "7";
                Tab(model);

                Assert.Equal("12", Field(model, "Length change").Text);
                Assert.Equal("112.00", Field(model, "Length").Text);
                model.Enter();

                Assert.Equal(112.0, LengthOf(model, line), 9);
            }

            // The length 8 locked, then the change 5: 13.
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out string line, out _, out _);
                Stretch(model, line, 1, 2, 150, 0);

                Tab(model);
                model.CommandText = "8";
                Tab(model, 1);
                Tab(model, 2);
                model.CommandText = "5";
                model.SubmitCommand();

                Assert.Equal(13.0, LengthOf(model, line), 9);
            }
        }

        [Fact]
        public void ARefusedEntry_StaysSelectedInItsField_AndTheCursorMovingPutsTheValueBack()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out string line, out _, out _);
                Stretch(model, line, 1, 2, 160, 0);

                model.CommandText = "-150";
                model.SubmitCommand();

                Assert.Equal("-150", model.CommandText);
                Assert.True(model.IsTypedRefused);

                // The same place again is no move.
                Cursor(model, 160, 0);
                Assert.Equal("-150", model.CommandText);

                Cursor(model, 161, 0);
                Assert.Equal(string.Empty, model.CommandText);
                Assert.False(model.IsTypedRefused);
                Assert.Equal("61.00", Field(model, "Length change").Text);
            }
        }

        [Fact]
        public void TextThatIsNoNumberAndNoOption_StaysInItsFieldToo()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out string line, out _, out _);
                Stretch(model, line, 1, 2, 160, 0);

                model.CommandText = "a";
                model.SubmitCommand();

                Assert.True(model.IsCommandRunning);
                Assert.Equal("a", model.CommandText);
                Assert.True(model.IsTypedRefused);
                Assert.Equal("a", Field(model, "Length change").Text);

                // Changed, it is no longer the text refused.
                model.CommandText = "2";
                Assert.False(model.IsTypedRefused);
                model.SubmitCommand();

                Assert.Equal(102.0, LengthOf(model, line), 9);
            }
        }

        // AutoCAD 2021: END, then a click on nothing: "No Endpoint found for specified point.", "Point or option keyword
        // required.", and the prompt asks again.
        [Fact]
        public void AClickOnNothingAfterAnObjectSnapOverride_IsRefused()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(db, "line.dxf"));
            model.StartCommand("LINE");
            model.Execute("0,50");
            model.Execute("END");

            CadPicking.Click(
                model.Document,
                model.Document.ModelSpace,
                model.Session,
                model.Snap,
                new GeoPoint2(60, 30),
                1.3,
                false
            );
            model.RefreshHistory();

            Assert.Equal(
                new[] { "No Endpoint found for specified point.", "Point or option keyword required." },
                model.History.Skip(model.History.Count - 2)
            );
            Assert.Equal("Specify next point or [Undo]:", model.Prompt);
            Assert.Null(model.Session.SnapOverride);
            Assert.Null(model.Snap.Override);
            Assert.Equal(50.0, model.Session.LastPoint.Y, 9);

            // On the line it is taken as ever.
            model.Execute("END");
            CadPicking.Click(
                model.Document,
                model.Document.ModelSpace,
                model.Session,
                model.Snap,
                new GeoPoint2(99, 0.5),
                1.3,
                false
            );

            Assert.Equal(100.0, model.Session.LastPoint.X, 9);
            Assert.Equal(0.0, model.Session.LastPoint.Y, 9);
        }

        [Fact]
        public void AClickAtAllOrAuto_IsIgnored()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(db, "line.dxf"));
            model.Execute("(ssget \":S\")");
            model.Execute("A");
            Assert.Equal("ALL or AUto?", model.Prompt.Trim());
            int lines = model.History.Count;

            bool taken = CadPicking.Click(
                model.Document,
                model.Document.ModelSpace,
                model.Session,
                model.Snap,
                new GeoPoint2(50, 0),
                1.0,
                false
            );
            model.RefreshHistory();

            Assert.False(taken);
            Assert.Equal("ALL or AUto?", model.Prompt.Trim());
            Assert.Equal(lines, model.History.Count);
            Assert.Equal(0, model.Document.Selection.Count);
        }

        [Theory]
        [InlineData("Two: Vertical")]
        [InlineData("Two: Horizontal")]
        [InlineData("Three: Right")]
        [InlineData("Three: Left")]
        [InlineData("Three: Above")]
        [InlineData("Three: Below")]
        [InlineData("Three: Vertical")]
        [InlineData("Three: Horizontal")]
        [InlineData("Four: Equal")]
        [InlineData("Four: Right")]
        [InlineData("Four: Left")]
        public void TheViewportsDialog_PicksTheTopLeftTileOfAConfiguration(string name)
        {
            var model = new ViewportsViewModel(CadDocument.From(new DxfDatabase("AC1027"), "tiles.dxf"));

            model.Configuration = name;

            var picked = model.Preview[model.PickedTile];
            Assert.Equal(model.Preview.Max(t => t.MaxY), picked.MaxY);
            Assert.Equal(model.Preview.Min(t => t.MinX), picked.MinX);
        }
    }
}
