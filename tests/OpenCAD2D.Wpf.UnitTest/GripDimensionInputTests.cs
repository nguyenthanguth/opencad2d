using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The dimensional input while a grip is stretched, as AutoCAD 2021's DYNDIGRIP and DYNDIVIS give it: the fields show the
    /// object's own length, change in length, angle, change in angle or radius, Tab goes from field to field, and a number typed
    /// into one holds the grip.
    /// </summary>
    public class GripDimensionInputTests
    {
        private sealed class Handles
        {
            public string Line;
            public string Open;
            public string Arc;
            public string Circle;
        }

        // A line (0, 0)-(100, 0), an open polyline (0, 0)-(100, 0)-(100, 50), an arc about (0, 300) of radius 50 from 0 to 90
        // degrees and a circle about (300, 0) of radius 20.
        private static MainViewModel Drawing(TestFolder folder, out Handles handles)
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var open = new DxfPolyline();
            open.AddVertexAt(0, new GeoPoint2(0, 100), 0.0, 0.0, 0.0);
            open.AddVertexAt(1, new GeoPoint2(100, 100), 0.0, 0.0, 0.0);
            open.AddVertexAt(2, new GeoPoint2(100, 150), 0.0, 0.0, 0.0);
            var arc = new DxfArc(new GeoPoint3(0, 300, 0), new GeoVector3(0, 0, 1), 50, 0, Math.PI / 2.0);
            var circle = new DxfCircle(new GeoPoint3(300, 0, 0), new GeoVector3(0, 0, 1), 20);
            db.ModelSpace.AppendEntity(line);
            db.ModelSpace.AppendEntity(open);
            db.ModelSpace.AppendEntity(arc);
            db.ModelSpace.AppendEntity(circle);
            handles = new Handles
            {
                Line = line.Handle,
                Open = open.Handle,
                Arc = arc.Handle,
                Circle = circle.Handle,
            };
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("grips.dxf", db)));
            return model;
        }

        private static void Stretch(MainViewModel model, string handle, int grip)
        {
            Assert.True(model.Session.StartGripEdit(new[] { new KeyValuePair<string, int>(handle, grip) }));
            Assert.True(model.Session.IsGripEditing);
        }

        private static void Cursor(MainViewModel model, double x, double y)
        {
            model.Session.Cursor = new GeoPoint2(x, y);
            model.SetCursor(x, y);
        }

        private static string[] Shown(MainViewModel model) =>
            model.GripDimensionFields.Select(f => f.Name + " " + f.Text + f.Unit).ToArray();

        private static DxfLine LineOf(MainViewModel model, string handle) => (DxfLine)model.Document.FindEntity(handle);

        [Fact]
        public void ALinesEndStretched_ShowsTheResultingLength_NotTheDistanceFromTheGrip()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                Stretch(model, h.Line, 1);

                // The end (100, 0) taken to (150, 0): the line is 150 long, 50 longer.
                Cursor(model, 150, 0);

                Assert.True(model.IsGripDimensionInput);
                Assert.True(model.IsDynamicInputDimensional);
                Assert.False(model.IsDynamicInputPolar);
                Assert.False(model.IsDynamicInputFields);
                Assert.False(model.IsDynamicInputLength);
                Assert.False(model.IsDynamicInputAngle);
                Assert.Equal(new[] { "Length change 50.00", "Length 150.00" }, Shown(model));

                // To (100, 100): 141.42 long, which is 41.42 longer.
                Cursor(model, 100, 100);

                Assert.Equal(new[] { "Length change 41.42", "Length 141.42" }, Shown(model));
            }
        }

        [Fact]
        public void DyndivisIsHowManyFieldsShow_OneTwoOrAllThatDyndigripNames()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                Stretch(model, h.Line, 1);
                Cursor(model, 100, 100);

                // 1, the start: the change in length, where a number goes first, and the length (W1).
                Assert.Equal(2, model.GripDimensionFields.Count);

                model.Session.Remembered["dyndivis"] = 0;
                Assert.Equal(new[] { "Length change 41.42" }, Shown(model));

                model.Session.Remembered["dyndivis"] = 2;
                Assert.Equal(
                    new[] { "Length 141.42", "Angle 45.0°", "Angle change 45.0°", "Length change 41.42" },
                    Shown(model)
                );
            }
        }

        [Fact]
        public void DyndigripNamesTheFields_ByItsBits_AndNoneNamedLeavesTheLengthAndAngleFromTheGrip()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                Stretch(model, h.Line, 1);
                Cursor(model, 100, 100);
                model.Session.Remembered["dyndivis"] = 2;

                model.Session.Remembered["dyndigrip"] = 4;
                Assert.Equal(new[] { "Angle 45.0°" }, Shown(model));

                model.Session.Remembered["dyndigrip"] = 8 + 2;
                Assert.Equal(new[] { "Angle change 45.0°", "Length change 41.42" }, Shown(model));

                // 0 names none, and 16 (an arc's radius) none a line has: the length and the angle from the grip, as before.
                foreach (int bits in new[] { 0, 16 })
                {
                    model.Session.Remembered["dyndigrip"] = bits;

                    Assert.False(model.IsGripDimensionInput);
                    Assert.Empty(model.GripDimensionFields);
                    Assert.True(model.IsDynamicInputPolar);
                    Assert.Equal("100.00", model.DynamicInputFirst);
                    Assert.Equal("90.0", model.DynamicInputSecond);
                }
            }
        }

        [Fact]
        public void TheVariablesTheFieldsRead_AreThoseSetVarAndTheCommandsSet()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                model.Execute("DYNDIGRIP");
                model.Execute("6");
                model.Execute("DYNDIVIS");
                model.Execute("2");
                Stretch(model, h.Line, 1);
                Cursor(model, 100, 100);

                Assert.Equal(new[] { "Angle 45.0°", "Length change 41.42" }, Shown(model));
            }
        }

        [Fact]
        public void Tab_GoesFromFieldToField_AndRoundAgain()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                Stretch(model, h.Line, 1);
                Cursor(model, 150, 0);
                // AutoCAD 2021 (W1): with two shown they are the field Tab has reached and the next one.
                Assert.Equal(new[] { "Length change 50.00", "Length 150.00" }, Shown(model));
                Assert.Equal(new[] { true, false }, model.GripDimensionFields.Select(f => f.IsActive).ToArray());

                Assert.True(model.TabDynamicInput());
                Assert.Equal(new[] { "Length 150.00", "Angle 0.0°" }, Shown(model));
                Assert.Equal(new[] { true, false }, model.GripDimensionFields.Select(f => f.IsActive).ToArray());

                Assert.True(model.TabDynamicInput());
                Assert.Equal(new[] { "Angle 0.0°", "Angle change 0.0°" }, Shown(model));

                // All four fields: Tab runs through them and back to the first.
                model.Session.Remembered["dyndivis"] = 2;
                var seen = new List<string>();

                for (int i = 0; i < 5; i++)
                {
                    seen.Add(model.GripDimensionFields.Single(f => f.IsActive).Name);
                    Assert.True(model.TabDynamicInput());
                }

                Assert.Equal(new[] { "Angle", "Angle change", "Length change", "Length", "Angle" }, seen);
            }
        }

        [Fact]
        public void WithOneFieldShown_TabGoesOnThroughAllThatDyndigripNames()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                model.Session.Remembered["dyndivis"] = 0;
                Stretch(model, h.Line, 1);
                Cursor(model, 100, 100);
                var seen = new List<string>();

                for (int i = 0; i < 5; i++)
                {
                    Assert.Single(model.GripDimensionFields);
                    seen.Add(Shown(model).Single());
                    Assert.True(model.TabDynamicInput());
                }

                Assert.Equal(
                    new[]
                    {
                        "Length change 41.42",
                        "Length 141.42",
                        "Angle 45.0°",
                        "Angle change 45.0°",
                        "Length change 41.42",
                    },
                    seen
                );
            }
        }

        [Fact]
        public void ALengthTyped_ShowsLocked_HoldsTheGripAtThatLength_AndEnterTakesIt()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                Stretch(model, h.Line, 1);
                Cursor(model, 50, 50);
                model.Session.Remembered["dyndivis"] = 2;

                // Tab from the change in length, where a number goes first, to the length.
                Assert.True(model.TabDynamicInput());
                model.CommandText = "200";

                DynamicInputDimensionViewModel length = model.GripDimensionFields[0];
                Assert.Equal("200", length.Text);
                Assert.True(length.IsLocked);
                Assert.Equal("Length change 100.00", Shown(model)[3]);

                GeoPoint2 held = model.HoldDynamicInput(new GeoPoint2(50, 50)).Value;
                Assert.Equal(200.0 / Math.Sqrt(2.0), held.X, 6);
                Assert.Equal(200.0 / Math.Sqrt(2.0), held.Y, 6);

                model.SubmitCommand();

                Assert.False(model.IsCommandRunning);
                DxfLine line = LineOf(model, h.Line);
                Assert.Equal(0.0, line.StartPoint.X, 6);
                Assert.Equal(200.0, (line.EndPoint - line.StartPoint).Length, 6);
                Assert.Equal(200.0 / Math.Sqrt(2.0), line.EndPoint.Y, 6);
            }
        }

        [Fact]
        public void TabLocksALength_AndAnAngleTypedAfterIt_ThenEnterTakesTheLineThatLongAtThatAngle()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                model.Session.Remembered["dyndivis"] = 2;
                Stretch(model, h.Line, 1);
                Cursor(model, 400, -300);

                // Tab to the length, 150 locked there, 90 typed as the angle, which Tab reaches next.
                Assert.True(model.TabDynamicInput());
                model.CommandText = "150";
                Assert.True(model.TabDynamicInput());
                Assert.True(model.GripDimensionFields[0].IsLocked);
                Assert.Equal("150", model.GripDimensionFields[0].Text);
                model.CommandText = "90";
                Assert.Equal("Angle 90°", Shown(model)[1]);

                model.SubmitCommand();

                Assert.False(model.IsCommandRunning);
                DxfLine line = LineOf(model, h.Line);
                Assert.Equal(0.0, line.EndPoint.X, 6);
                Assert.Equal(150.0, line.EndPoint.Y, 6);
            }
        }

        [Fact]
        public void AChangeInLengthTyped_IsAddedToTheLengthTheLineHas()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                Stretch(model, h.Line, 1);
                Cursor(model, 160, 0);
                model.CommandText = "-30";
                model.SubmitCommand();

                Assert.Equal(70.0, LineOf(model, h.Line).EndPoint.X, 6);
            }
        }

        [Fact]
        public void AnAngleChangeTyped_TurnsTheLineByThatMuchFromTheAngleItHas()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                model.Session.Remembered["dyndivis"] = 2;
                model.Session.Remembered["dyndigrip"] = 8;
                Stretch(model, h.Line, 1);
                Cursor(model, 60, 0);
                model.CommandText = "30";
                model.SubmitCommand();

                // The cursor 60 from the start kept: the end turned 30 degrees about it.
                DxfLine line = LineOf(model, h.Line);
                Assert.Equal(60.0 * Math.Cos(Math.PI / 6.0), line.EndPoint.X, 6);
                Assert.Equal(60.0 * Math.Sin(Math.PI / 6.0), line.EndPoint.Y, 6);
            }
        }

        [Fact]
        public void AKeywordTyped_IsLeftForTheCommandLine_AndEnterWithNothingTypedGoesOnToMove()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                Stretch(model, h.Line, 1);
                Cursor(model, 150, 0);

                model.CommandText = "c";
                Assert.True(model.TabDynamicInput());
                Assert.Equal("c", model.CommandText);
                model.CommandText = string.Empty;

                model.Enter();

                Assert.StartsWith("Specify move point", model.Session.Prompt.Message);
                Assert.False(model.IsGripDimensionInput);
                Assert.True(model.IsDynamicInputPolar);
            }
        }

        [Fact]
        public void AVertexOfAPolyline_ShowsTheSegmentBeforeItAndTheOneAfterIt()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                model.Session.Remembered["dyndivis"] = 2;
                Stretch(model, h.Open, 1);

                // The vertex (100, 100) taken to (120, 100): 120 from (0, 100), and 53.85 from (100, 150).
                Cursor(model, 120, 100);

                // AutoCAD 2021 (W1): each segment's length, change in angle and change in length; no angle of its own.
                Assert.Equal(
                    new[]
                    {
                        "Length (before) 120.00",
                        "Angle change (before) 0.0°",
                        "Length change (before) 20.00",
                        "Length (after) 53.85",
                        "Angle change (after) 21.8°",
                        "Length change (after) 3.85",
                    },
                    Shown(model)
                );

                // The first vertex (0, 100) taken to (0, 130): one segment, from (100, 100), 104.40 long.
                model.Escape();
                Stretch(model, h.Open, 0);
                Cursor(model, 0, 130);

                Assert.Equal(new[] { "Length 104.40", "Angle change -16.7°", "Length change 4.40" }, Shown(model));

                // A number typed for the segment of an end holds that end the length from the vertex next to it.
                model.CommandText = "50";
                model.SubmitCommand();

                var polyline = (DxfPolyline)model.Document.FindEntity(h.Open);
                GeoPoint2 start = polyline.GetPoint2dAt(0);
                Assert.Equal(50.0, (start - new GeoPoint2(100, 100)).Length, 6);
            }
        }

        [Fact]
        public void TwoLengthsTypedForAVertex_HoldItWhereTheTwoSegmentsMeet()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                Stretch(model, h.Open, 1);
                Cursor(model, 110, 95);

                // 100 for the segment from (0, 100) and 50 for the one to (100, 150): (100, 100) and (60, 180) are both.
                model.CommandText = "100";
                Assert.True(model.TabDynamicInput());
                Assert.True(model.TabDynamicInput());
                Assert.True(model.TabDynamicInput());
                model.CommandText = "50";
                model.SubmitCommand();

                var polyline = (DxfPolyline)model.Document.FindEntity(h.Open);
                GeoPoint2 vertex = polyline.GetPoint2dAt(1);
                Assert.Equal(100.0, vertex.X, 6);
                Assert.Equal(100.0, vertex.Y, 6);
            }
        }

        [Fact]
        public void AnArcsEndStretched_ShowsTheChangeInLengthAndTheRadius()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                Stretch(model, h.Arc, 1);

                // The end (0, 350) taken to (-50, 300): the half circle about (0, 300), 25 pi longer.
                Cursor(model, -50, 300);

                Assert.Equal(new[] { "Length change 78.54", "Radius 50.00" }, Shown(model));

                // A radius of 50 typed holds the end on that circle through the start and the middle, towards the cursor.
                Cursor(model, -60, 310);
                Assert.True(model.TabDynamicInput());
                model.CommandText = "50";
                model.SubmitCommand();

                var arc = (DxfArc)model.Document.FindEntity(h.Arc);
                Assert.Equal(50.0, arc.Radius, 6);
            }
        }

        [Fact]
        public void ACirclesQuadrantStretched_ShowsTheRadius_AndARadiusTypedSetsIt()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                Stretch(model, h.Circle, 1);
                Cursor(model, 330, 0);

                Assert.Equal(new[] { "Radius 30.00", "Radius change 10.00" }, Shown(model));

                model.CommandText = "45";
                model.SubmitCommand();

                Assert.Equal(45.0, ((DxfCircle)model.Document.FindEntity(h.Circle)).Radius, 6);
            }
        }

        [Fact]
        public void AGripThatIsStretchedAsAWhole_OrWithTheBasePointMoved_KeepsTheLengthAndAngleFromTheGrip()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);

                // The middle of a line moves it whole.
                Stretch(model, h.Line, 2);
                Cursor(model, 80, 30);
                Assert.False(model.IsGripDimensionInput);
                Assert.True(model.IsDynamicInputPolar);
                model.Escape();

                // The centre of a circle moves it.
                Stretch(model, h.Circle, 0);
                Cursor(model, 380, 30);
                Assert.False(model.IsGripDimensionInput);
                model.Escape();

                // The base point given anew: the distance from that point, as the prompt says.
                Stretch(model, h.Line, 1);
                model.Execute("B");
                model.Execute("10,10");
                Cursor(model, 80, 30);
                Assert.False(model.IsGripDimensionInput);
                Assert.True(model.IsDynamicInputPolar);
            }
        }

        [Fact]
        public void TwoHotGrips_AreStretchedTogether_AndKeepTheLengthAndAngleFromTheBase()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                Assert.True(
                    model.Session.StartGripEdit(
                        new[] { new KeyValuePair<string, int>(h.Line, 0), new KeyValuePair<string, int>(h.Line, 1) }
                    )
                );
                Cursor(model, 80, 30);

                Assert.False(model.IsGripDimensionInput);
                Assert.True(model.IsDynamicInputPolar);
            }
        }

        [Fact]
        public void WithDimensionInputOff_ThePointerInputIsAsItWas()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                model.SetDynamicMode(1);
                Stretch(model, h.Line, 1);
                Cursor(model, 150, 0);

                Assert.False(model.IsGripDimensionInput);
                Assert.Empty(model.GripDimensionFields);
                Assert.False(model.TabDynamicInput() && model.IsGripDimensionInput);
            }
        }

        [Fact]
        public void ARadiusOfNought_Enter_IsRefusedInAutoCADsWords_TheCircleKeptAndThePromptWaiting()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                Stretch(model, h.Circle, 1);
                Cursor(model, 330, 0);

                model.CommandText = "0";

                // Typed but not held: no lock, and the grip stays with the cursor.
                Assert.False(model.GripDimensionFields[0].IsLocked);
                Assert.False(model.HoldDynamicInput(new GeoPoint2(330, 0)).HasValue);

                model.SubmitCommand();

                Assert.True(model.IsCommandRunning);
                Assert.True(model.Session.IsGripEditing);
                Assert.StartsWith("Specify stretch point", model.Session.Prompt.Message);
                Assert.Equal(20.0, ((DxfCircle)model.Document.FindEntity(h.Circle)).Radius, 9);
                Assert.Equal("Value must be positive and nonzero.", model.Session.History.Last());

                // The prompt still takes a good number.
                model.CommandText = "25";
                model.SubmitCommand();

                Assert.False(model.IsCommandRunning);
                Assert.Equal(25.0, ((DxfCircle)model.Document.FindEntity(h.Circle)).Radius, 9);
            }
        }

        [Fact]
        public void ALengthChangeThatLeavesTheLineNoLength_IsRefused_AndTabDoesNotLockIt()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                Stretch(model, h.Line, 1);
                Cursor(model, 160, 0);

                // The line is 100 long: -150 would make it -50.
                model.CommandText = "-150";
                Assert.False(model.GripDimensionFields[0].IsLocked);
                Assert.True(model.TabDynamicInput());

                Assert.Equal("-150", model.CommandText);
                Assert.Equal("Value must be positive and nonzero.", model.Session.History.Last());
                Assert.True(model.GripDimensionFields[0].IsActive);
                Assert.False(model.GripDimensionFields[0].IsLocked);
                Assert.False(model.HoldDynamicInput(new GeoPoint2(160, 0)).HasValue);

                model.SubmitCommand();

                Assert.True(model.IsCommandRunning);
                Assert.Equal(100.0, LineOf(model, h.Line).EndPoint.X, 9);
                Assert.Equal("Value must be positive and nonzero.", model.Session.History.Last());
            }
        }

        [Fact]
        public void ARefusedEnter_KeepsTheTypedText_AndTheFieldActive_ToBeCorrected()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                Stretch(model, h.Line, 1);
                Cursor(model, 160, 0);

                // The line is 100 long: -150 would make it -50. Enter says so and leaves the text in the field.
                model.CommandText = "-150";
                model.SubmitCommand();

                Assert.True(model.IsCommandRunning);
                Assert.Equal("Value must be positive and nonzero.", model.Session.History.Last());
                Assert.Equal("-150", model.CommandText);
                Assert.True(model.GripDimensionFields[0].IsActive);
                Assert.Equal("-150", model.GripDimensionFields[0].Text);

                // Corrected, it is taken: 100 and 20 more is 120.
                model.CommandText = "20";
                model.SubmitCommand();

                Assert.False(model.IsCommandRunning);
                Assert.Equal(120.0, LineOf(model, h.Line).EndPoint.X, 6);
            }

            using (var folder = new TestFolder())
            {
                // Two lengths of 10 for the two segments of a vertex 111.8 apart meet nowhere: *Invalid*, the 10 kept in its field.
                MainViewModel model = Drawing(folder, out Handles h);
                Stretch(model, h.Open, 1);
                Cursor(model, 110, 95);
                model.Session.Remembered["dyndivis"] = 2;
                model.CommandText = "10";
                Assert.True(model.TabDynamicInput());
                Assert.True(model.TabDynamicInput());
                Assert.True(model.TabDynamicInput());
                model.CommandText = "10";
                model.SubmitCommand();

                Assert.True(model.IsCommandRunning);
                Assert.Equal("*Invalid*", model.Session.History.Last());
                Assert.Equal("10", model.CommandText);
                Assert.True(model.GripDimensionFields[0].IsLocked);
                Assert.True(model.GripDimensionFields[3].IsActive);
                Assert.Equal("10", model.GripDimensionFields[3].Text);
            }
        }

        [Fact]
        public void LockingAThirdField_UnlocksTheOldestLock_AsOnlyTwoValuesAreHeldAtOnce()
        {
            using (var folder = new TestFolder())
            {
                // A vertex of (0, 100)-(100, 100)-(100, 150): the lengths and the changes in angle of the two segments, four fields.
                MainViewModel model = Drawing(folder, out Handles h);
                model.Session.Remembered["dyndivis"] = 2;
                model.Session.Remembered["dyndigrip"] = 9;
                Stretch(model, h.Open, 1);
                Cursor(model, 110, 95);

                // The fields go: length and change in angle before the vertex, then after it.
                model.CommandText = "100";
                Assert.True(model.TabDynamicInput());
                Assert.True(model.TabDynamicInput());
                model.CommandText = "60";
                Assert.True(model.TabDynamicInput());
                Assert.True(model.TabDynamicInput());
                Assert.True(model.TabDynamicInput());
                Assert.True(model.GripDimensionFields[0].IsLocked);
                Assert.True(model.GripDimensionFields[2].IsLocked);

                // 0 typed for the change in angle of the segment before: it holds, so the oldest lock, the length 100, lets go.
                model.CommandText = "0";
                Assert.False(model.GripDimensionFields[0].IsLocked);
                Assert.True(model.GripDimensionFields[2].IsLocked);
                Assert.True(model.GripDimensionFields[1].IsLocked);
                Assert.True(model.TabDynamicInput());

                Assert.False(model.GripDimensionFields[0].IsLocked);
                Assert.True(model.GripDimensionFields[2].IsLocked);
                Assert.True(model.GripDimensionFields[1].IsLocked);
                double along = 100.0 + Math.Sqrt(1100.0);
                Assert.Equal(along.ToString("0.00"), model.GripDimensionFields[0].Text);
                GeoPoint2 held = model.HoldDynamicInput(new GeoPoint2(110, 95)).Value;
                Assert.Equal(along, held.X, 6);
                Assert.Equal(100.0, held.Y, 6);

                model.Enter();

                Assert.False(model.IsCommandRunning);
                GeoPoint2 vertex = ((DxfPolyline)model.Document.FindEntity(h.Open)).GetPoint2dAt(1);
                Assert.Equal(along, vertex.X, 6);
                Assert.Equal(100.0, vertex.Y, 6);
            }
        }

        [Fact]
        public void ATypedValueThatNamesNoPoint_LeavesTheLocksShownThatStillHoldTheGrip()
        {
            using (var folder = new TestFolder())
            {
                // The vertex (100, 100) with the lengths 100 and 60 locked, as above; 90 typed as the angle of the segment
                // before it is a ray up from (0, 100), which the circle of 60 about (100, 150) never meets: the text holds
                // nothing, so the two lengths hold the grip and both stay shown locked, the angle not.
                MainViewModel model = Drawing(folder, out Handles h);
                model.Session.Remembered["dyndivis"] = 2;
                model.Session.Remembered["dyndigrip"] = 9;
                Stretch(model, h.Open, 1);
                Cursor(model, 110, 95);
                model.CommandText = "100";
                Assert.True(model.TabDynamicInput());
                Assert.True(model.TabDynamicInput());
                model.CommandText = "60";
                Assert.True(model.TabDynamicInput());
                Assert.True(model.TabDynamicInput());
                Assert.True(model.TabDynamicInput());

                model.CommandText = "90";

                Assert.True(model.GripDimensionFields[0].IsLocked);
                Assert.True(model.GripDimensionFields[2].IsLocked);
                Assert.False(model.GripDimensionFields[1].IsLocked);
                Assert.Equal("100", model.GripDimensionFields[0].Text);
                GeoPoint2 held = model.HoldDynamicInput(new GeoPoint2(110, 95)).Value;
                Assert.Equal(100.0, (held - new GeoPoint2(0, 100)).Length, 6);
                Assert.Equal(60.0, (held - new GeoPoint2(100, 150)).Length, 6);
            }
        }

        [Fact]
        public void AnEnterRefusedInTheCommandBox_LeavesTheTextKeptSelected()
        {
            OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    MainViewModel model = Drawing(folder, out Handles h);
                    var workspace = new CadWorkspace { DataContext = model };
                    using (HwndSource source = Host(workspace))
                    {
                        Stretch(model, h.Line, 1);
                        Cursor(model, 160, 0);
                        TextBox box = workspace.CommandBox;
                        Keyboard.Focus(box);

                        // -150 would leave the line 100 long no length: refused, the text kept and selected, as AutoCAD 2021 leaves it (W1).
                        model.CommandText = "-150";
                        box.CaretIndex = box.Text.Length;
                        box.RaiseEvent(
                            new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Enter)
                            {
                                RoutedEvent = Keyboard.PreviewKeyDownEvent,
                            }
                        );

                        Assert.True(model.IsCommandRunning);
                        Assert.Equal("-150", model.CommandText);
                        Assert.Equal("-150", box.Text);
                        Assert.Equal("-150", box.SelectedText);
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void ALengthChangeLockedAfterTheLength_TakesItsPlace_AsTheTwoAreOneDimension()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                Stretch(model, h.Line, 1);
                Cursor(model, 160, 0);

                // AutoCAD 2021 (W1): a change typed while the length is locked is added to it, 150 and 60 more, and both
                // fields of the length show the lock.
                model.Session.Remembered["dyndivis"] = 2;
                Assert.True(model.TabDynamicInput());
                model.CommandText = "150";
                Assert.True(model.TabDynamicInput());
                Assert.True(model.TabDynamicInput());
                Assert.True(model.TabDynamicInput());
                model.CommandText = "60";
                Assert.True(model.TabDynamicInput());

                Assert.True(model.GripDimensionFields[0].IsLocked);
                Assert.True(model.GripDimensionFields[3].IsLocked);
                Assert.Equal("110", model.GripDimensionFields[3].Text);

                model.Enter();

                Assert.False(model.IsCommandRunning);
                Assert.Equal(210.0, LineOf(model, h.Line).EndPoint.X, 6);
            }
        }

        [Fact]
        public void AValueThatNamesNoPointBesideAGoodOne_LeavesTheGoodOneHoldingTheGrip()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                Stretch(model, h.Open, 1);
                Cursor(model, 110, 95);

                // 100 locked for the segment before the vertex; then 0 typed for the one after it, which holds nothing.
                model.Session.Remembered["dyndivis"] = 2;
                model.CommandText = "100";
                Assert.True(model.TabDynamicInput());
                Assert.True(model.TabDynamicInput());
                Assert.True(model.TabDynamicInput());
                model.CommandText = "0";

                Assert.True(model.GripDimensionFields[0].IsLocked);
                Assert.False(model.GripDimensionFields[3].IsLocked);
                GeoPoint2 held = model.HoldDynamicInput(new GeoPoint2(110, 95)).Value;
                Assert.Equal(100.0, (held - new GeoPoint2(0, 100)).Length, 6);
            }
        }

        [Fact]
        public void TwoLengthsThatMeetNowhere_AreRefusedOnEnter_AsInvalid()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                Stretch(model, h.Open, 1);
                Cursor(model, 110, 95);
                model.CommandText = "10";
                Assert.True(model.TabDynamicInput());
                Assert.True(model.TabDynamicInput());
                Assert.True(model.TabDynamicInput());
                model.CommandText = "10";
                model.SubmitCommand();

                Assert.True(model.IsCommandRunning);
                Assert.Equal("*Invalid*", model.Session.History.Last());
                Assert.Equal(100.0, ((DxfPolyline)model.Document.FindEntity(h.Open)).GetPoint2dAt(1).X, 9);
            }
        }

        [Fact]
        public void TheAngleFields_CountFromTheUcsAndAngbase_AndTypedValuesAreRead_AsTheDrawingCountsAngles()
        {
            using (var folder = new TestFolder())
            {
                // A UCS turned 30 degrees: the line's 45 degrees in the world is 15 in it; typed 90 is 120 in the world.
                MainViewModel model = Drawing(folder, out Handles h);
                model.Execute("UCS");
                model.Execute("Z");
                model.Execute("30");
                model.Session.Remembered["dyndivis"] = 2;
                model.Session.Remembered["dyndigrip"] = 12;
                Stretch(model, h.Line, 1);
                Cursor(model, 100, 100);

                Assert.Equal(new[] { "Angle 15.0°", "Angle change 45.0°" }, Shown(model));

                model.CommandText = "90";
                Assert.Equal("Angle 90°", Shown(model)[0]);
                model.SubmitCommand();

                DxfLine line = LineOf(model, h.Line);
                Assert.Equal(Math.Sqrt(20000.0) * Math.Cos(120.0 * Math.PI / 180.0), line.EndPoint.X, 6);
                Assert.Equal(Math.Sqrt(20000.0) * Math.Sin(120.0 * Math.PI / 180.0), line.EndPoint.Y, 6);
            }

            using (var folder = new TestFolder())
            {
                // ANGBASE 90: east is 270 counted, so 315 typed is 45 degrees in the world.
                MainViewModel model = Drawing(folder, out Handles h);
                model.Document.Database.Angbase = Math.PI / 2.0;
                model.Session.Remembered["dyndigrip"] = 4;
                Stretch(model, h.Line, 1);
                Cursor(model, 100, 100);

                Assert.Equal(new[] { "Angle 315.0°" }, Shown(model));

                Cursor(model, 100, 0);
                model.CommandText = "315";
                model.SubmitCommand();

                DxfLine line = LineOf(model, h.Line);
                Assert.Equal(100.0 * Math.Cos(Math.PI / 4.0), line.EndPoint.X, 6);
                Assert.Equal(100.0 * Math.Sin(Math.PI / 4.0), line.EndPoint.Y, 6);
            }

            using (var folder = new TestFolder())
            {
                // ANGDIR 1 counts clockwise: 45 degrees counter-clockwise is 315, and a change of 45 that way reads -45;
                // typed -30 for the change turns the line 30 degrees counter-clockwise.
                MainViewModel model = Drawing(folder, out Handles h);
                model.Document.Database.Angdir = true;
                model.Session.Remembered["dyndigrip"] = 12;
                Stretch(model, h.Line, 1);
                Cursor(model, 100, 100);

                Assert.Equal(new[] { "Angle 315.0°", "Angle change -45.0°" }, Shown(model));

                Cursor(model, 60, 0);
                Assert.True(model.TabDynamicInput());
                model.CommandText = "-30";
                model.SubmitCommand();

                DxfLine line = LineOf(model, h.Line);
                Assert.Equal(60.0 * Math.Cos(Math.PI / 6.0), line.EndPoint.X, 6);
                Assert.Equal(60.0 * Math.Sin(Math.PI / 6.0), line.EndPoint.Y, 6);
            }
        }

        [Fact]
        public void TheRowsAreTheSameObjectsWhileTheSameFieldsShow_AndChangeInPlaceAsTheCursorMoves()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out Handles h);
                Stretch(model, h.Line, 1);
                Cursor(model, 150, 0);
                IReadOnlyList<DynamicInputDimensionViewModel> rows = model.GripDimensionFields;
                DynamicInputDimensionViewModel length = rows[0];
                var changed = new List<string>();
                length.PropertyChanged += (s, e) => changed.Add(e.PropertyName);

                Cursor(model, 100, 100);

                Assert.Same(rows, model.GripDimensionFields);
                Assert.Same(length, model.GripDimensionFields[0]);
                Assert.Equal("41.42", length.Text);
                Assert.Equal(new[] { "Text" }, changed.ToArray());

                // A different set of fields is a new list.
                model.Session.Remembered["dyndivis"] = 2;
                Assert.NotSame(rows, model.GripDimensionFields);
                Assert.Equal(4, model.GripDimensionFields.Count);
            }
        }

        [Fact]
        public void TheCanvasShowsTheListOfFieldsBesideTheBand_NotTheLengthAndAngleFields_AndTheBoxKeepsClearOfIt()
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    using (var folder = new TestFolder())
                    {
                        _ = PackUriHelper.UriSchemePack;
                        MainViewModel model = Drawing(folder, out Handles h);
                        var workspace = new CadWorkspace { DataContext = model };
                        Lay(workspace);
                        Stretch(model, h.Line, 1);
                        CadCanvas canvas = workspace.DrawingCanvas;
                        Lay(workspace);
                        Move(workspace, 150, 60);

                        Assert.True(model.IsGripDimensionInput);
                        Assert.Equal(Visibility.Visible, workspace.DimensionalInput.Visibility);
                        Assert.Equal(Visibility.Visible, workspace.GripDimensionList.Visibility);
                        Assert.NotEqual(Visibility.Visible, workspace.LengthField.Visibility);
                        Assert.NotEqual(Visibility.Visible, workspace.AngleField.Visibility);
                        Assert.Equal(2, workspace.GripDimensionList.Items.Count);

                        // Beside the middle of the band from the grip (100, 0) to the cursor (150, 60), clear of the box of the prompt.
                        Rect list = new Rect(
                            workspace.GripDimensionList.TranslatePoint(new Point(0, 0), canvas),
                            new Size(workspace.GripDimensionList.ActualWidth, workspace.GripDimensionList.ActualHeight)
                        );
                        Rect box = new Rect(
                            workspace.DynamicInputBox.TranslatePoint(new Point(0, 0), canvas),
                            new Size(workspace.DynamicInputBox.ActualWidth, workspace.DynamicInputBox.ActualHeight)
                        );
                        Assert.True(list.Width > 0.0 && list.Height > 0.0, list.ToString());
                        Assert.False(box.IntersectsWith(list), box + " " + list);
                        Assert.Equal(1, FindText(workspace.GripDimensionList, "Length change"));
                        workspace.DrawingCanvas.Dispose();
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

            if (failure != null)
            {
                throw new InvalidOperationException("The STA thread failed.", failure);
            }
        }

        private static void Lay(CadWorkspace workspace)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                workspace.Measure(new Size(1600, 960));
                workspace.Arrange(new Rect(0, 0, 1600, 960));
                workspace.UpdateLayout();
                workspace.DrawingCanvas.RenderNow();
            }
        }

        private static void Move(CadWorkspace workspace, double x, double y)
        {
            Lay(workspace);
            workspace.DrawingCanvas.MoveCursorTo(x, y);
            Lay(workspace);
        }

        /// <summary>How many text blocks under an element read a text.</summary>
        private static int FindText(DependencyObject root, string text)
        {
            int count = 0;

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                count += child is TextBlock block && block.Text == text ? 1 : 0;
                count += FindText(child, text);
            }

            return count;
        }

        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    _ = PackUriHelper.UriSchemePack;
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                throw new InvalidOperationException("The STA thread failed.", failure);
            }
        }

        /// <summary>The workspace in a window of messages, never shown, which gives it a keyboard to hold focus.</summary>
        private static HwndSource Host(CadWorkspace workspace)
        {
            var source = new HwndSource(
                new HwndSourceParameters("GripDimensionInputTests")
                {
                    ParentWindow = new IntPtr(-3),
                    WindowStyle = 0,
                    Width = 1600,
                    Height = 960,
                }
            )
            {
                RootVisual = workspace,
            };
            Lay(workspace);
            return source;
        }
    }
}
