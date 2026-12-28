using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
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

        // Review of W1: what is typed after a refused Enter takes its place once, and nothing typed after it is lost.
        [Theory]
        [InlineData("canvas")]
        [InlineData("history")]
        [InlineData("paste")]
        public void AfterARefusedEntry_TheSameCharacterTypedAgain_AndTheNextOne_BothStay(string where)
        {
            OnStretch(model =>
            {
                var workspace = new CadWorkspace { DataContext = model };

                using (HwndSource source = Host(workspace))
                {
                    Refuse(model, "a");

                    foreach (string character in new[] { "a", "b" })
                    {
                        if (where == "paste")
                        {
                            model.ReadClipboardText = () => character;
                            model.CommandLineMenu().Single(i => i.Header == "Paste").Command.Execute(null);
                            continue;
                        }

                        UIElement target =
                            where == "canvas" ? (UIElement)workspace.DrawingCanvas : workspace.HistoryText;
                        Keyboard.Focus(target);
                        Assert.Same(target, Keyboard.FocusedElement);
                        Type(target, character);
                    }

                    Assert.Equal("ab", model.CommandText);
                    workspace.DrawingCanvas.Dispose();
                }
            });
        }

        // The command box puts the character in place of the selection itself: the same one typed again, or the caret moved,
        // leaves the text as it was, and the cursor moving must not take it.
        [Theory]
        [InlineData("typed")]
        [InlineData("arrow")]
        public void ARefusedTextTheCommandBoxHasTakenUp_IsNotTakenAwayByTheCursorMoving(string how)
        {
            OnStretch(model =>
            {
                var workspace = new CadWorkspace { DataContext = model };

                using (HwndSource source = Host(workspace))
                {
                    Keyboard.Focus(workspace.CommandBox);
                    Refuse(model, "a");

                    if (how == "typed")
                    {
                        Type(workspace.CommandBox, "a");
                    }
                    else
                    {
                        workspace.CommandBox.RaiseEvent(
                            new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Right)
                            {
                                RoutedEvent = Keyboard.PreviewKeyDownEvent,
                            }
                        );
                    }

                    Cursor(model, 170, 10);

                    Assert.Equal("a", model.CommandText);
                    workspace.DrawingCanvas.Dispose();
                }
            });
        }

        // Left in the command line, the "a" would be run as ARC by the next Space.
        [Fact]
        public void AClickThatTakesThePoint_TakesTheRefusedTextAway()
        {
            OnStretch(model =>
            {
                var workspace = new CadWorkspace { DataContext = model };

                using (HwndSource source = Host(workspace))
                {
                    Refuse(model, "a");

                    workspace.DrawingCanvas.HeldAt(new GeoPoint2(160, 0), true);

                    Assert.Equal(string.Empty, model.CommandText);
                    workspace.DrawingCanvas.Dispose();
                }
            });
        }

        [Fact]
        public void AfterARefusedEntry_BackspaceEmptiesTheField_AndEscEndsTheStretch()
        {
            OnStretch(model =>
            {
                var workspace = new CadWorkspace { DataContext = model };

                using (HwndSource source = Host(workspace))
                {
                    model.IsCommandLineShown = false;
                    Keyboard.Focus(workspace.DrawingCanvas);
                    Refuse(model, "ab");

                    workspace.DrawingCanvas.RaiseEvent(
                        new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Back)
                        {
                            RoutedEvent = Keyboard.KeyDownEvent,
                        }
                    );
                    Assert.Equal(string.Empty, model.CommandText);
                    Assert.True(model.IsCommandRunning);

                    Refuse(model, "a");
                    model.Escape();
                    Assert.Equal(string.Empty, model.CommandText);
                    Assert.False(model.IsCommandRunning);
                    workspace.DrawingCanvas.Dispose();
                }
            });
        }

        // Every DYNDIVIS with every DYNDIGRIP on each kind that has fields: no field twice, the one a number goes to shown
        // first, and Tab round them all.
        [Fact]
        public void EveryDyndivisAndDyndigrip_ShowTheirFields_AndTabGoesRoundThem()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out string line, out string open, out string circle);

                foreach (
                    var grip in new[]
                    {
                        new KeyValuePair<string, int>(line, 1),
                        new KeyValuePair<string, int>(open, 0),
                        new KeyValuePair<string, int>(open, 1),
                        new KeyValuePair<string, int>(circle, 1),
                    }
                )
                {
                    for (int bits = 0; bits <= 31; bits++)
                    {
                        model.Session.Remembered["dyndigrip"] = bits;
                        Stretch(model, grip.Key, grip.Value, 2, 130, 70);

                        if (model.IsGripDimensionInput)
                        {
                            string[] all = Names(model);
                            Assert.Equal(all.Length, all.Distinct().Count());

                            for (int divis = 0; divis <= 1; divis++)
                            {
                                model.Session.Remembered["dyndivis"] = divis;

                                for (int i = 0; i <= all.Length; i++)
                                {
                                    Assert.Equal(Math.Min(divis + 1, all.Length), Names(model).Length);

                                    if (divis == 0 || all.Length > 2)
                                    {
                                        Assert.Equal(Names(model)[0], Active(model));
                                    }

                                    Tab(model);
                                }
                            }
                        }

                        model.Escape();
                    }
                }
            }
        }

        // Feet, inches and fractions: a change typed over a locked one is added whatever the units read.
        [Theory]
        [InlineData(3, "1'", "2\"", 114.0)]
        [InlineData(4, "1'", "2-1/2\"", 114.5)]
        [InlineData(5, "1/2", "1/4", 100.75)]
        public void InFeetAndInchesAndFractions_AChangeTypedAgainIsAdded(
            int units,
            string first,
            string second,
            double length
        )
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Drawing(folder, out string line, out _, out _);
                model.Document.Database.Lunits = units;
                Stretch(model, line, 1, 2, 150, 0);

                model.CommandText = first;
                Tab(model, 4);
                Assert.Equal("Length change", Active(model));
                model.CommandText = second;
                model.SubmitCommand();

                Assert.Equal(length, LengthOf(model, line), 9);
            }
        }

        private static void Refuse(MainViewModel model, string text)
        {
            Assert.True(model.IsCommandRunning);
            model.CommandText = text;
            model.SubmitCommand();
            Assert.True(model.IsTypedRefused);
        }

        private static void Type(UIElement target, string text) =>
            target.RaiseEvent(
                new TextCompositionEventArgs(
                    Keyboard.PrimaryDevice,
                    new TextComposition(InputManager.Current, target, text)
                )
                {
                    RoutedEvent = UIElement.PreviewTextInputEvent,
                }
            );

        /// <summary>A line stretched at its end, the cursor at (160, 0), on a thread of its own.</summary>
        private static void OnStretch(Action<MainViewModel> test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    _ = PackUriHelper.UriSchemePack;

                    using (var folder = new TestFolder())
                    {
                        MainViewModel model = Drawing(folder, out string line, out _, out _);
                        Stretch(model, line, 1, 2, 160, 0);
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
                new HwndSourceParameters("W1 review")
                {
                    Width = 1200,
                    Height = 800,
                    WindowStyle = 0,
                    ParentWindow = new IntPtr(-3),
                }
            );
            source.RootVisual = workspace;
            workspace.Measure(new Size(1200, 800));
            workspace.Arrange(new Rect(0, 0, 1200, 800));
            workspace.UpdateLayout();
            return source;
        }
    }
}
