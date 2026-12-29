using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Input;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.Hosting;
using OpenCAD2D.Wpf;
using Xunit;
using Exception = System.Exception;
using Line = OpenCAD2D.DatabaseServices.Line;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// A jig in the app's window: a workspace laid out offscreen, mouse events raised on its canvas, the tool waiting in a
    /// real dispatcher. Nothing is shown.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class JigWindowTests : IDisposable
    {
        // A line from a base point to where the cursor is.
        private sealed class Band : EntityJig
        {
            private Point3d _end = new Point3d(1, 1, 0);

            public Band(Line line)
                : base(line) { }

            public JigPromptPointOptions Options { get; set; } = new JigPromptPointOptions("\nPoint: ");

            public List<Point3d> Seen { get; } = new List<Point3d>();

            public List<int> Threads { get; } = new List<int>();

            public Action Sampling { get; set; }

            public PromptPointResult Last { get; private set; }

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                Last = prompts.AcquirePoint(Options);
                Threads.Add(Environment.CurrentManagedThreadId);
                Sampling?.Invoke();

                if (Last.Status != PromptStatus.OK)
                {
                    return SamplerStatus.Cancel;
                }

                _end = Last.Value;
                Seen.Add(_end);
                return SamplerStatus.OK;
            }

            protected override bool Update()
            {
                ((Line)Entity).EndPoint = _end;
                return true;
            }
        }

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "m22-" + Guid.NewGuid().ToString("N"));
        private MainViewModel _model;
        private CadWorkspace _workspace;
        private Band _jig;
        private Line _line;
        private PromptResult _result;
        private Point3d _got;

        public JigWindowTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            HostApplicationServices.ActiveDocument = null;
            HostApplicationServices.SessionOf = null;
            HostApplicationServices.WorkingDatabase = null;
            Directory.Delete(_folder, true);
        }

        private CadCanvas Canvas => _workspace.DrawingCanvas;

        private Point3d Seen => _jig.Seen[_jig.Seen.Count - 1];

        // Opens the window with a line from (100, 100) to (200, 100) and the command Q, a jig with the options given.
        private void InWindow(Action<Band> set, params Action[] steps)
        {
            var all = new List<Action>
            {
                () =>
                {
                    _ = PackUriHelper.UriSchemePack;
                    MgdHost.Register();
                    _model = new MainViewModel { SettingsPath = Path.Combine(_folder, "settings.json") };
                    var drawing = new DxfDatabase("AC1032");
                    drawing.ModelSpace.AppendEntity(
                        new DxfLine(new GeoPoint3(100, 100, 0), new GeoPoint3(200, 100, 0))
                    );
                    string path = Path.Combine(_folder, "a.dxf");
                    drawing.Save(path);
                    Assert.True(_model.Open(path));
                    HostApplicationServices.ActiveDocument = () => _model.Document;
                    HostApplicationServices.SessionOf = d => d == _model.Document ? _model.Session : null;
                    _workspace = new CadWorkspace { DataContext = _model };
                    WindowHooks.Silence(_model);
                    _model.Snap.IsOn = false;
                    _model.Snap.Ortho = false;
                    _model.Snap.Polar = false;
                    _model.DynamicInput.IsOn = false;
                    Lay();
                    Canvas.KeysHeld = () => ModifierKeys.None;
                    Register(_model.Session, set);
                    _model.Execute("Q");
                },
            };
            // A step that fails ends the wait, so that the window's thread ends and the failure is said.
            ExceptionDispatchInfo failed = null;
            all.AddRange(
                steps.Select<Action, Action>(step =>
                    () =>
                    {
                        if (failed != null)
                        {
                            return;
                        }

                        try
                        {
                            step();
                        }
                        catch (Exception e)
                        {
                            failed = ExceptionDispatchInfo.Capture(e);
                            _model.Session.Escape();
                        }
                    }
                )
            );
            all.Add(() => Canvas.Dispose());
            WindowTests.InWindow(all.ToArray());
            failed?.Throw();
        }

        private void Register(CadCommandSession session, Action<Band> set) =>
            session.Registry.Add(new CadCommand("Q", c => CadCodeRun.Body(c, () =>
                    {
                        _line = new Line(default, new Point3d(1, 1, 0));
                        _jig = new Band(_line);
                        set?.Invoke(_jig);
                        _result = new ApplicationServices.Document(session).Editor.Drag(_jig);
                    })));

        private void Lay()
        {
            for (int pass = 0; pass < 2; pass++)
            {
                _workspace.Measure(new Size(1600, 960));
                _workspace.Arrange(new Rect(0, 0, 1600, 960));
                _workspace.UpdateLayout();
                Canvas.RenderNow();
            }
        }

        private Point At(double x, double y)
        {
            double scale = Canvas.PixelWidth / Canvas.ActualWidth;
            Canvas.View.DrawingToPixel(x, y, out double px, out double py);
            return new Point(px / scale, py / scale);
        }

        private void Raise(RoutedEvent routed, Point at, MouseButton button = MouseButton.Left, int delta = 0)
        {
            Canvas.Pointer = _ => at;
            MouseEventArgs args =
                routed == UIElement.MouseWheelEvent ? new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta)
                : routed == UIElement.MouseDownEvent || routed == UIElement.MouseUpEvent
                    ? new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, button)
                : new MouseEventArgs(Mouse.PrimaryDevice, 0);
            args.RoutedEvent = routed;
            Canvas.RaiseEvent(args);
        }

        private void Move(double x, double y)
        {
            Raise(UIElement.MouseMoveEvent, At(x, y));
            Lay();
        }

        private void Click(double x, double y)
        {
            Move(x, y);
            Raise(UIElement.MouseDownEvent, At(x, y));
            Raise(UIElement.MouseUpEvent, At(x, y));
        }

        private static void Near(double x, double y, Point3d at, double within = 0.5)
        {
            Assert.True(Math.Abs(at.X - x) <= within && Math.Abs(at.Y - y) <= within, $"({x}, {y}) expected, {at}");
        }

        private void EndedAt(double x, double y, double within = 0.5)
        {
            Assert.False(_model.Session.IsRunning, string.Join(" | ", _model.Session.History));
            Assert.Equal(PromptStatus.OK, _result.Status);
            Near(x, y, _line.EndPoint, within);
            Assert.Equal(0, CadCodeRun.Waits);
            Assert.Single(_model.Document.Database.ModelSpace.Cast<DxfEntity>());
        }

        private static void Based(Band jig)
        {
            jig.Options.UseBasePoint = true;
            jig.Options.BasePoint = new Point3d(0, 0, 0);
        }

        [Fact]
        public void TheSamplerFollowsTheMouse_AndAClickAnswers() =>
            InWindow(
                null,
                () =>
                {
                    Move(40, 30);
                    Near(40, 30, Seen);
                    Move(60, 70);
                    Near(60, 70, Seen);
                    Near(60, 70, _line.EndPoint);
                    int samples = _jig.Seen.Count;
                    Lay();
                    Lay();
                    Assert.Equal(samples, _jig.Seen.Count);
                    Click(80, 20);
                },
                () => EndedAt(80, 20)
            );

        [Fact]
        public void Ortho_HoldsTheSampleAndTheClick() =>
            InWindow(
                Based,
                () =>
                {
                    _model.Snap.Ortho = true;
                    Move(100, 30);
                    Near(100, 0, Seen, 1e-6);
                    Click(100, 30);
                },
                () => EndedAt(100, 0, 1e-6)
            );

        [Fact]
        public void AnObjectSnap_GivesTheSamplerTheEndItself() =>
            InWindow(
                null,
                () =>
                {
                    _model.Snap.IsOn = true;
                    _model.Snap.Modes = CadSnapModes.Endpoint;
                    double unit = 4.0 / Canvas.View.PixelsPerUnit;
                    Move(100 + unit, 100 + unit);
                    Near(100, 100, Seen, 1e-6);
                    Click(200 + unit, 100 - unit);
                },
                () => EndedAt(200, 100, 1e-6)
            );

        // The same hand movements at LINE's "Specify next point" from (0, 0) and at a jig's prompt with that base point give
        // the same point: whatever the app's prompts do with the cursor, the jig's does.
        private GeoPoint2 Answered(bool jig, Action hand, bool tool)
        {
            GeoPoint2 answered = default;
            InWindow(
                Based,
                () =>
                {
                    if (!jig)
                    {
                        _model.Escape();
                    }
                },
                () =>
                {
                    if (!jig && tool)
                    {
                        _model.Session.Registry.Add(new CadCommand("G", c => CadCodeRun.Body(c, () =>
                                {
                                    var options = new PromptPointOptions("\nPoint: ")
                                    {
                                        UseBasePoint = true,
                                        BasePoint = new Point3d(0, 0, 0),
                                    };
                                    PromptPointResult got = new ApplicationServices.Document(
                                        _model.Session
                                    ).Editor.GetPoint(options);
                                    _got = got.Value;
                                })));
                        _model.Execute("G");
                    }
                    else if (!jig)
                    {
                        _model.Execute("LINE");
                        _model.Execute("0,0");
                    }
                },
                () =>
                {
                    Lay();
                    hand();
                },
                () =>
                {
                    if (jig)
                    {
                        Assert.False(_model.Session.IsRunning);
                        answered = new GeoPoint2(_line.EndPoint.X, _line.EndPoint.Y);
                        Near(answered.X, answered.Y, Seen, 1e-6);
                    }
                    else if (tool)
                    {
                        Assert.False(_model.Session.IsRunning);
                        answered = new GeoPoint2(_got.X, _got.Y);
                    }
                    else
                    {
                        _model.Escape();
                        DxfLine made = _model.Document.Database.ModelSpace.Cast<DxfEntity>().OfType<DxfLine>().Last();
                        answered = new GeoPoint2(made.EndPoint.X, made.EndPoint.Y);
                    }
                }
            );
            return answered;
        }

        private void SameAsLine(Action hand, double x, double y, bool tool = false)
        {
            GeoPoint2 line = Answered(false, hand, tool);
            GeoPoint2 jig = Answered(true, hand, tool);
            Assert.True(
                Math.Abs(line.X - jig.X) <= 1e-3 && Math.Abs(line.Y - jig.Y) <= 1e-3,
                $"LINE ({line.X}, {line.Y}), jig ({jig.X}, {jig.Y})"
            );
            Assert.True(
                Math.Abs(x - jig.X) <= 0.01 && (double.IsNaN(y) || Math.Abs(y - jig.Y) <= 0.5),
                $"jig ({jig.X}, {jig.Y})"
            );
        }

        [Fact]
        public void Polar_AsAtLine() =>
            SameAsLine(
                () =>
                {
                    _model.Snap.Polar = true;
                    _model.Snap.PolarAngle = Math.PI / 4.0;
                    Click(100, 100.6);
                },
                100.3,
                100.3
            );

        [Fact]
        public void ATrackedPointFromARestOnAnEnd_AsAtLine() =>
            SameAsLine(
                () =>
                {
                    _model.ZoomExtents();
                    Lay();
                    _model.Snap.Modes = CadSnapModes.Endpoint;
                    _model.Snap.IsOn = true;
                    _model.Toggles.Single(t => t.Name == "OTRACK").IsOn = true;
                    double unit = 3.0 / Canvas.View.PixelsPerUnit;
                    Move(200 + unit, 100 - unit);
                    Assert.True(
                        Canvas.AcquireAtRest(),
                        $"nothing acquired: {Canvas.CurrentSnap?.Kind} {Canvas.CurrentSnap?.Point} snap {_model.Snap.IsOn} {_model.Snap.Modes} {_model.Session.Prompt?.Message}"
                    );
                    Click(200 + (unit / 3.0), 100 - (10 * unit));
                },
                200,
                double.NaN
            );

        [Fact]
        public void ATypedValueInDynamicInput_AsAtAToolsGetPoint() =>
            SameAsLine(
                () =>
                {
                    _model.DynamicInput.IsOn = true;
                    Move(30, 40);
                    _model.CommandText = "200";
                    Assert.True(_model.TabDynamicInput());
                    Move(60, 80);

                    if (_jig != null && _model.Session.Current?.Name == "Q")
                    {
                        // The preview's sample is held too: X 200, the cursor's Y.
                        Near(200, 80, Seen, 1e-6);
                    }

                    _model.SubmitCommand();
                },
                200,
                80,
                tool: true
            );

        [Fact]
        public void AKeywordOfTheRightClickMenu_ReachesTheJig() =>
            InWindow(
                jig => jig.Options = new JigPromptPointOptions("\nPoint or [Arc]: ", "Arc"),
                () =>
                {
                    Move(30, 40);
                    CadMenuItemViewModel arc = _model.CanvasMenu().Single(i => i.Header.Replace("_", "") == "Arc");
                    arc.Command.Execute(null);
                },
                () =>
                {
                    Assert.False(_model.Session.IsRunning);
                    Assert.Equal(PromptStatus.Keyword, _result.Status);
                    Assert.Equal("Arc", _result.StringResult);
                }
            );

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void EnterAndEsc_EndTheWait_AndNoPreviewStays(bool escape) =>
            InWindow(
                jig => jig.Options.UserInputControls = UserInputControls.NullResponseAccepted,
                () =>
                {
                    Move(30, 40);

                    if (escape)
                    {
                        _model.Escape();
                    }
                    else
                    {
                        _model.Enter();
                    }
                },
                () =>
                {
                    Assert.False(_model.Session.IsRunning);
                    Assert.Equal(escape ? PromptStatus.Cancel : PromptStatus.None, _result.Status);
                    Assert.Null(_model.Session.Prompt?.Preview);
                    int samples = _jig.Seen.Count;
                    Move(50, 60);
                    Assert.Equal(samples, _jig.Seen.Count);
                }
            );

        [Fact]
        public void PanAndZoomInTheMiddle_TheSampleIsStillUnderTheCursor() =>
            InWindow(
                null,
                () =>
                {
                    Move(30, 40);
                    Raise(UIElement.MouseWheelEvent, At(30, 40), delta: 240);
                    Lay();
                    Move(90, 10);
                    Near(90, 10, Seen);
                    Point from = At(90, 10);
                    var to = new Point(from.X + 80, from.Y + 40);
                    Raise(UIElement.MouseDownEvent, from, MouseButton.Middle);
                    Raise(UIElement.MouseMoveEvent, to);
                    Raise(UIElement.MouseUpEvent, to, MouseButton.Middle);
                    Lay();
                    Assert.True(_model.Session.IsRunning);
                    Move(20, 25);
                    Near(20, 25, Seen);
                    Click(20, 25);
                },
                () => EndedAt(20, 25)
            );

        [Fact]
        public void InALayoutsViewport_TheSampleIsInModelSpace()
        {
            InWindow(
                null,
                () => _model.Escape(),
                () =>
                {
                    _model.Execute("TILEMODE");
                    _model.Execute("0");
                },
                () =>
                {
                    Lay();
                    _model.Execute("MVIEW");
                    _model.Execute("0,0");
                    _model.Execute("200,150");
                },
                () =>
                {
                    _model.Execute("MSPACE");
                    _model.Execute("ZOOM");
                    _model.Execute("E");
                    Lay();
                    Assert.NotNull(_model.Document.ActiveViewport);
                    _model.Execute("Q");
                },
                () =>
                {
                    // The model's line as the viewport shows it: its end on the sheet.
                    _model.Snap.IsOn = true;
                    _model.Snap.Modes = CadSnapModes.Endpoint;
                    DxfViewport viewport = _model.Document.ActiveViewport;
                    GeoPoint2 end = CadViewports.ToPaper(viewport, new GeoPoint2(100, 100));
                    Move(end.X, end.Y);
                    Near(100, 100, Seen, 1e-3);
                    Click(end.X, end.Y);
                },
                () =>
                {
                    Assert.False(_model.Session.IsRunning);
                    Near(100, 100, _line.EndPoint, 1e-3);
                }
            );
        }

        [Fact]
        public void ASamplerThatAddsToTheDrawing_SettlesOnceTheCursorStands()
        {
            int samples = 0;
            InWindow(
                jig =>
                    jig.Sampling = () =>
                    {
                        samples++;
                        Database db = Database.Of(_model.Document);

                        using Transaction tr = db.TransactionManager.StartTransaction();
                        var table = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                        var space = (BlockTableRecord)
                            tr.GetObject(table[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                        var line = new Line(new Point3d(0, samples, 0), new Point3d(1, samples, 0));
                        space.AppendEntity(line);
                        tr.AddNewlyCreatedDBObject(line, true);
                        tr.Commit();
                    },
                () => Move(30, 40),
                () => Lay(),
                () =>
                {
                    Lay();
                    Assert.Equal(1, samples);
                    _model.Escape();
                },
                () => Assert.False(_model.Session.IsRunning)
            );
        }

        [Fact]
        public void AQuestionAskedAtAMove_IsRefused_AndDoesNotEndTheJig()
        {
            int refused = 0;
            int calls = 0;
            InWindow(
                jig =>
                    jig.Sampling = () =>
                    {
                        if (calls++ == 0)
                        {
                            try
                            {
                                new ApplicationServices.Document(_model.Session).Editor.GetPoint("\nAnother: ");
                            }
                            catch (InvalidOperationException)
                            {
                                refused++;
                            }
                        }
                    },
                () =>
                {
                    Move(30, 40);
                    Assert.Equal(1, refused);
                    Assert.Equal("Point", _model.Session.Prompt.Message);
                    Click(50, 60);
                },
                () => EndedAt(50, 60)
            );
        }

        [Fact]
        public void TheWindowLosingTheFocusAndTheMouse_LeavesTheJigWaiting() =>
            InWindow(
                null,
                () =>
                {
                    Move(30, 40);
                    Raise(UIElement.MouseLeaveEvent, At(30, 40));
                    Canvas.RaiseEvent(
                        new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, Canvas, null)
                        {
                            RoutedEvent = Keyboard.LostKeyboardFocusEvent,
                        }
                    );
                    Raise(UIElement.LostMouseCaptureEvent, At(30, 40));
                    Lay();
                    Assert.True(_model.Session.IsRunning);
                    Move(50, 60);
                    Near(50, 60, Seen);
                    Click(50, 60);
                },
                () => EndedAt(50, 60)
            );

        [Fact]
        public void AnotherDrawingShownMeanwhile_SamplesNothingThere_AndTheFirstStillWaits()
        {
            CadCommandSession first = null;
            CadDocument one = null;
            InWindow(
                null,
                () =>
                {
                    Move(30, 40);
                    first = _model.Session;
                    one = _model.Document;
                    _model.NewDrawing();
                },
                () =>
                {
                    Lay();
                    int samples = _jig.Seen.Count;
                    Move(50, 60);
                    Assert.NotSame(first, _model.Session);
                    Assert.Equal(samples, _jig.Seen.Count);
                    Band was = _jig;

                    // A jig of the second drawing beside that of the first.
                    Register(_model.Session, null);
                    _model.Execute("Q");
                    Assert.NotSame(was, _jig);
                },
                () =>
                {
                    Move(70, 20);
                    Near(70, 20, Seen);
                    Click(70, 20);
                },
                () =>
                {
                    Assert.False(_model.Session.IsRunning);
                    Assert.True(first.IsRunning);
                    first.Feed("5,5");
                },
                () =>
                {
                    Assert.False(first.IsRunning);
                    Assert.Equal(0, CadCodeRun.Waits);
                    Assert.Single(one.Database.ModelSpace.Cast<DxfEntity>());
                }
            );
        }

        [Fact]
        public void TheDrawingClosedWhileItWaits_EndsTheJigWithCancel()
        {
            CadDocument first = null;
            InWindow(
                null,
                () =>
                {
                    Move(30, 40);
                    first = _model.Document;
                    _model.NewDrawing();
                },
                () =>
                {
                    Assert.True(_model.CloseDocument(first));
                },
                () =>
                {
                    Assert.Equal(PromptStatus.Cancel, _result.Status);
                    Assert.Equal(0, CadCodeRun.Waits);
                }
            );
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void StartedByAScriptOrAProgram_TheCursorSamplesOnTheWindowsThread(bool script)
        {
            int window = 0;
            InWindow(
                null,
                () =>
                {
                    window = Environment.CurrentManagedThreadId;
                    _model.Escape();
                },
                () =>
                {
                    if (script)
                    {
                        // A script with its answer: the sampler is told it on the tool's thread.
                        string path = Path.Combine(_folder, "q.scr");
                        File.WriteAllText(path, "Q\n50,60\n");
                        _model.Execute("FILEDIA");
                        _model.Execute("0");
                        _model.Execute("SCRIPT");
                        _model.Execute(path);
                    }
                    else
                    {
                        // As Remote and the MCP server feed: more may come.
                        using (_model.Session.FeedingMore())
                        {
                            _model.Session.Feed("Q");
                        }
                    }
                },
                () =>
                {
                    if (script)
                    {
                        return;
                    }

                    Assert.True(_model.Session.IsRunning);
                    Assert.Equal(0, CadCodeRun.Waits);
                    Move(30, 40);
                    Near(30, 40, Seen);
                    Assert.Equal(window, _jig.Threads[_jig.Threads.Count - 1]);
                    Click(50, 60);
                },
                () =>
                {
                    EndedAt(50, 60);
                    // A script's tool waits in the window's loop as a typed one does; a program's has a thread of its own.
                    Assert.Equal(script, window == _jig.Threads[_jig.Threads.Count - 1]);
                }
            );
        }
    }
}
