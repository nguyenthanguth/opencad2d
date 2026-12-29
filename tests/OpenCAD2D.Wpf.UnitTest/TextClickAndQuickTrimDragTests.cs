using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Two ways of working on the canvas that AutoCAD 2021 has and the canvas lacked: a click on the drawing while TEXT waits
    /// for a line starts the next line there, and a press and drag on nothing at the prompt of TRIM in Quick mode draws a
    /// freehand path that trims every object it crosses. The canvas is driven by mouse events raised on it offscreen.
    /// </summary>
    public class TextClickAndQuickTrimDragTests
    {
        private const int Width = 800;
        private const int Height = 600;

        private static DxfLine Line(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        /// <summary>A pair of walls 10 apart (y = 0 and y = 10) crossed by two lines 40 apart (x = 20 and x = 60).</summary>
        private static DxfDatabase WallPair()
        {
            var database = new DxfDatabase("AC1027");

            foreach (
                DxfLine line in new[]
                {
                    Line(-50, 0, 100, 0),
                    Line(-50, 10, 100, 10),
                    Line(20, -20, 20, 30),
                    Line(60, -20, 60, 30),
                }
            )
            {
                database.ModelSpace.AppendEntity(line);
            }

            return database;
        }

        private static void OnCanvas(DxfDatabase database, Action<MainViewModel, CadCanvas> test) =>
            PythonWindowKit.OnWindowThread(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.Open(folder.Write("walls.dxf", database));
                    var canvas = new CadCanvas
                    {
                        Document = model.Document,
                        Space = model.Space,
                        View = model.View,
                        Session = model.Session,
                        Snap = model.Snap,
                        KeysHeld = () => ModifierKeys.None,
                    };

                    try
                    {
                        canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
                        canvas.Measure(new Size(Width, Height));
                        canvas.Arrange(new Rect(0, 0, Width, Height));
                        canvas.RenderNow();
                        test(model, canvas);
                    }
                    finally
                    {
                        canvas.Dispose();
                    }
                }
            });

        private static Point At(CadCanvas canvas, double x, double y) => CanvasMouseTests.At(canvas, x, y);

        private static int PiecesAt(CadDocument document, double x) =>
            document
                .ModelSpace.Block.OfType<DxfLine>()
                .Count(l => Math.Abs(l.StartPoint.X - x) < 1E-6 && Math.Abs(l.EndPoint.X - x) < 1E-6);

        // PICKDRAG 2's wait for the button to be held is not the freehand path's: it is drawn at once.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void APressAndDragOnNothingAtTrimInQuickMode_TrimsEveryObjectThePathCrosses(bool pickDragTwo)
        {
            OnCanvas(WallPair(), (model, canvas) =>
            {
                canvas.DragEndsBox = pickDragTwo;
                CadCommandSession session = model.Session;
                session.Feed("TRIM");
                Assert.Equal(1, PiecesAt(model.Document, 20));

                // From the left of the first line to the right of the second, between the walls, bending on the way.
                Point from = At(canvas, 5, 5);
                Point bend = At(canvas, 40, 3);
                Point to = At(canvas, 80, 5);
                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, from);
                CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, from);
                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, At(canvas, 20, 6));
                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, bend);
                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, At(canvas, 60, 6));
                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, to);
                CanvasMouseTests.Mouse(canvas, UIElement.MouseUpEvent, to);

                Assert.True(session.IsRunning);
                Assert.StartsWith("Select object to trim or shift-select to extend", session.PromptText);
                Assert.Equal(2, PiecesAt(model.Document, 20));
                Assert.Equal(2, PiecesAt(model.Document, 60));
                session.Enter();
                Assert.Equal("TRIM", model.Document.NextUndo.Name);
            });
        }

        [Fact]
        public void ACleanClickOnNothingAtTrimInQuickMode_StartsAFenceAndTheNextClickAddsAPoint()
        {
            OnCanvas(WallPair(), (model, canvas) =>
            {
                CadCommandSession session = model.Session;
                session.Feed("TRIM");

                CanvasMouseTests.Click(canvas, At(canvas, 5, 5));
                Assert.Equal("Specify next fence point or [Undo]:", session.PromptText);
                CanvasMouseTests.Click(canvas, At(canvas, 80, 5));
                Assert.Equal("Specify next fence point or [Undo]:", session.PromptText);
                session.Enter();

                Assert.Equal(2, PiecesAt(model.Document, 20));
                Assert.Equal(2, PiecesAt(model.Document, 60));
            });
        }

        [Fact]
        public void APressAndDragOnAnObjectAtTrimInQuickMode_IsStillAPickOfThatObject()
        {
            OnCanvas(WallPair(), (model, canvas) =>
            {
                CadCommandSession session = model.Session;
                session.Feed("TRIM");

                // Pressed on the line at x = 20, between the walls, let go on nothing: the object pressed is the one picked.
                CanvasMouseTests.Drag(canvas, At(canvas, 20, 5), At(canvas, 40, 5));

                Assert.Equal(2, PiecesAt(model.Document, 20));
                Assert.Equal(1, PiecesAt(model.Document, 60));
            });
        }

        [Fact]
        public void ADragOnNothingAtTrimInStandardMode_TrimsNothing()
        {
            OnCanvas(WallPair(), (model, canvas) =>
            {
                CadCommandSession session = model.Session;
                session.Feed("TRIMEXTENDMODE");
                session.Feed("0");
                session.Feed("TRIM");
                session.Enter();

                CanvasMouseTests.Drag(canvas, At(canvas, 5, 5), At(canvas, 80, 5));

                Assert.Equal(1, PiecesAt(model.Document, 20));
                Assert.Equal(1, PiecesAt(model.Document, 60));
            });
        }

        [Fact]
        public void AClickWhileTextWaitsForALine_EndsTheTypedLineAndStartsTheNextOneAtTheClick()
        {
            OnCanvas(WallPair(), (model, canvas) =>
            {
                CadCommandSession session = model.Session;
                session.Feed("TEXT");
                session.Feed(new GeoPoint2(0, 40));
                session.Feed("2.5");
                session.Feed("0");
                Assert.Equal("Enter text:", session.PromptText);

                // The words typed so far are in the command line when the click comes.
                canvas.Typed = "First";
                CanvasMouseTests.Click(canvas, At(canvas, 50, 40));

                Assert.True(session.IsRunning);
                Assert.Equal("Enter text:", session.PromptText);
                session.Feed("Second");
                session.Enter();

                DxfDBText[] texts = model.Document.ModelSpace.Block.OfType<DxfDBText>().ToArray();
                Assert.Equal(2, texts.Length);
                Assert.Equal("First", texts[0].TextString);
                Assert.Equal(0.0, texts[0].Position.X, 6);
                Assert.Equal("Second", texts[1].TextString);
                Assert.Equal(50.0, texts[1].Position.X, 1);
                Assert.Equal(40.0, texts[1].Position.Y, 1);
                Assert.Equal(2.5, texts[1].Height, 9);
            });
        }

        [Fact]
        public void AClickWhileTextWaitsAndNothingIsTyped_DropsNoLineAndMovesTheNext()
        {
            OnCanvas(WallPair(), (model, canvas) =>
            {
                CadCommandSession session = model.Session;
                session.Feed("TEXT");
                session.Feed(new GeoPoint2(0, 40));
                session.Feed("2.5");
                session.Feed("0");

                CanvasMouseTests.Click(canvas, At(canvas, 50, 40));
                session.Feed("Only");
                session.Enter();

                DxfDBText text = Assert.Single(model.Document.ModelSpace.Block.OfType<DxfDBText>());
                Assert.Equal("Only", text.TextString);
                Assert.Equal(50.0, text.Position.X, 1);
            });
        }

        [Fact]
        public void PickingClickAtTheTextPrompt_FeedsThePoint()
        {
            var database = new DxfDatabase("AC1027");
            CadDocument document = CadDocument.From(database, "text.dxf");
            var session = new CadCommandSession(document) { Tolerance = Tolerance.Default };
            session.Feed("TEXT");
            session.Feed(new GeoPoint2(0, 0));
            session.Feed("2.5");
            session.Feed("0");

            Assert.True(
                CadPicking.Click(document, document.ModelSpace, session, null, new GeoPoint2(30, 20), 1.0, false)
            );
            session.Feed("Moved");
            session.Enter();

            DxfDBText text = Assert.Single(document.ModelSpace.Block.OfType<DxfDBText>());
            Assert.Equal(30.0, text.Position.X, 9);
            Assert.Equal(20.0, text.Position.Y, 9);
        }

        [Fact]
        public void AClickWhileTextWaitsOnAnEndpoint_StartsTheNextLineAtTheEndpointWithItsHeight()
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(30, 20, 5), new GeoPoint3(60, 20, 5)));
            CadDocument document = CadDocument.From(database, "snap.dxf");
            var session = new CadCommandSession(document) { Tolerance = Tolerance.Default };
            var snap = new ObjectSnap(Tolerance.Default) { Modes = CadSnapModes.Endpoint };
            session.Feed("TEXT");
            session.Feed(new GeoPoint2(0, 0));
            session.Feed("2.5");
            session.Feed("0");

            // The click is a little off the endpoint: the snap takes it there, at the height of the line's end.
            Assert.True(
                CadPicking.Click(document, document.ModelSpace, session, snap, new GeoPoint2(30.2, 20.1), 1.0, false)
            );
            session.Feed("Snapped");
            session.Enter();

            DxfDBText text = Assert.Single(document.ModelSpace.Block.OfType<DxfDBText>());
            Assert.Equal(30.0, text.Position.X, 9);
            Assert.Equal(20.0, text.Position.Y, 9);
            Assert.Equal(5.0, text.Position.Z, 9);
        }
    }
}
