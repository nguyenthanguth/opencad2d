using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.GraphicsInterface;
using Xunit;
using Line = OpenCAD2D.DatabaseServices.Line;
using Polyline = OpenCAD2D.DatabaseServices.Polyline;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// <c>Editor.Drag</c> with a jig: what the sampler is told, the refusals and statuses as AutoCAD 2021 writes them (measured
    /// in accoreconsole), and what the preview under the cursor shows.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class JigTests : Drawings
    {
        private readonly List<string> _log = new();

        // A line from the origin whose end follows what is sampled by the question given.
        private sealed class EndJig : EntityJig
        {
            private readonly Func<JigPrompts, PromptResult> _ask;
            private readonly List<string> _log;
            private Point3d _end = new Point3d(1, 1, 0);

            public EndJig(Line line, List<string> log, Func<JigPrompts, PromptResult> ask)
                : base(line)
            {
                _log = log;
                _ask = ask;
            }

            public SamplerStatus? Then { get; set; }

            public PromptResult Asked { get; private set; }

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                Asked = _ask(prompts);
                _log.Add("S " + Said(Asked));
                SamplerStatus status = SamplerStatus.OK;

                if (Asked is PromptPointResult point && point.Status == PromptStatus.OK)
                {
                    status = _end == point.Value ? SamplerStatus.NoChange : SamplerStatus.OK;
                    _end = point.Value;
                }

                return Then ?? status;
            }

            protected override bool Update()
            {
                ((Line)Entity).EndPoint = _end;
                _log.Add("U " + _end);
                return true;
            }
        }

        private static string Said(PromptResult r) =>
            r.GetType().Name
            + " "
            + r.Status
            + " '"
            + r.StringResult
            + "'"
            + (r is PromptPointResult p ? " " + p.Value : string.Empty)
            + (r is PromptDoubleResult d ? " " + Math.Round(d.Value, 5) : string.Empty);

        private PromptResult _result;

        private string Drag(Func<JigPrompts, PromptResult> ask, params string[] lines) => DragWith(null, ask, lines);

        private string DragWith(Action<EndJig> set, Func<JigPrompts, PromptResult> ask, params string[] lines)
        {
            _log.Clear();
            return Run(
                ed =>
                {
                    var jig = new EndJig(new Line(default, new Point3d(1, 1, 0)), _log, ask);
                    set?.Invoke(jig);
                    _result = ed.Drag(jig);
                },
                lines
            );
        }

        private string Run(Action<Editor> code, params string[] lines)
        {
            Session.Registry.Add(new CadCommand("Q", c => CadCodeRun.Body(c, () => code(Editor()))));
            int from = Session.History.Count;
            Session.Feed("Q");
            Tool.Type(Session, lines);
            Tool.AssertEnded(Session);
            return string.Join("\n", Session.History.Skip(from).Skip(1));
        }

        private Editor Editor() => new ApplicationServices.Document(Session).Editor;

        private static Func<JigPrompts, PromptResult> Point(Action<JigPromptPointOptions> set = null) =>
            p =>
            {
                var options = new JigPromptPointOptions("\nPoint: ");
                set?.Invoke(options);
                return p.AcquirePoint(options);
            };

        private static Func<JigPrompts, PromptResult> Distance(Action<JigPromptDistanceOptions> set = null) =>
            p =>
            {
                var options = new JigPromptDistanceOptions("\nDist: ");
                set?.Invoke(options);
                return p.AcquireDistance(options);
            };

        private static Func<JigPrompts, PromptResult> Angle(Action<JigPromptAngleOptions> set = null) =>
            p =>
            {
                var options = new JigPromptAngleOptions("\nAng: ");
                set?.Invoke(options);
                return p.AcquireAngle(options);
            };

        [Fact]
        public void Options_DefaultsAsAutoCad()
        {
            var options = new JigPromptPointOptions("\nP: ");

            Assert.Equal((UserInputControls)0, options.UserInputControls);
            Assert.Equal(CursorType.Crosshair, options.Cursor);
            Assert.False(options.UseBasePoint);
            options.BasePoint = new Point3d(1, 2, 3);
            Assert.False(options.UseBasePoint);
            Exception unset = Assert.Throws<NullReferenceException>(() => options.DefaultValue);
            Assert.Equal("DefaultValue is not set.", unset.Message);
            Assert.Equal(string.Empty, new JigPromptPointOptions().Message);
        }

        [Fact]
        public void Point_TheSamplerOnceAndThenTheUpdate()
        {
            Drag(Point(), "3,4");

            Assert.Equal(new[] { "S PromptPointResult OK '' (3,4,0)", "U (3,4,0)" }, _log);
            Assert.Equal("S PromptPointResult OK '' (3,4,0)", "S " + Said(_result));
        }

        [Fact]
        public void Point_NoChangeStillUpdates_CancelDoesNot()
        {
            DragWith(j => j.Then = SamplerStatus.NoChange, Point(), "1,1");
            Assert.Equal(2, _log.Count);

            DragWith(j => j.Then = SamplerStatus.Cancel, Point(), "2,2");
            Assert.Single(_log);
            Assert.Equal(PromptStatus.OK, _result.Status);
        }

        [Fact]
        public void Point_RelativeToTheBasePoint_AndTheLastPoint()
        {
            Drag(
                Point(o =>
                {
                    o.UseBasePoint = true;
                    o.BasePoint = new Point3d(10, 10, 0);
                }),
                "@5,0"
            );

            Assert.Equal("U (15,10,0)", _log[1]);
            Assert.Equal(new GeoPoint2(15, 10), Session.LastPoint);

            Drag(Point(o => o.UserInputControls = UserInputControls.DoNotUpdateLastPoint), "6,8");
            Assert.Equal(new GeoPoint2(15, 10), Session.LastPoint);
        }

        [Fact]
        public void Enter_IsRefusedUnlessAllowed()
        {
            string said = Drag(Point(o => o.DefaultValue = new Point3d(3, 4, 0)), "", "1,2,3", Tool.Esc);

            Assert.Equal(
                "Point <(3,4,0)>:\nInvalid 2D point.\nPoint <(3,4,0)>: 1,2,3\nInvalid 2D point.\nPoint <(3,4,0)>: *Cancel*",
                said
            );
            Assert.Equal(PromptStatus.Cancel, _result.Status);
            Assert.Single(_log);
        }

        [Fact]
        public void Enter_ADefaultKeywordIsRefusedToo()
        {
            string said = Drag(
                Point(o =>
                {
                    o.Keywords.Add("Arc");
                    o.Keywords.Add("Undo");
                    o.Keywords.Default = "Arc";
                }),
                "",
                Tool.Esc
            );

            Assert.Equal(
                "Point [Arc/Undo] <Arc>:\n2D point or option keyword required.\nPoint [Arc/Undo] <Arc>: *Cancel*",
                said
            );
        }

        [Fact]
        public void Enter_Allowed_NoneTheDefaultOrTheKeyword_AndNoUpdate()
        {
            Drag(Point(o => o.UserInputControls = UserInputControls.NullResponseAccepted), "");
            Assert.Equal(new[] { "S PromptPointResult None '' (0,0,0)" }, _log);

            Drag(
                Point(o =>
                {
                    o.DefaultValue = new Point3d(3, 4, 0);
                    o.UserInputControls = UserInputControls.NullResponseAccepted;
                }),
                ""
            );
            Assert.Equal(new[] { "S PromptPointResult OK '' (3,4,0)" }, _log);

            Drag(
                Point(o =>
                {
                    o.Keywords.Add("Arc");
                    o.Keywords.Default = "Arc";
                    o.UserInputControls = UserInputControls.NullResponseAccepted;
                }),
                ""
            );
            Assert.Equal(new[] { "S PromptPointResult Keyword 'Arc' (0,0,0)" }, _log);
        }

        [Fact]
        public void Keywords_AreTheGlobalNames_AndNothingIsUpdated()
        {
            string said = Drag(
                p => p.AcquirePoint(new JigPromptPointOptions("\nPoint or [aLpha/Beta]: ", "One Two")),
                "l"
            );

            Assert.Equal("Point or [aLpha/Beta]: l", said);
            Assert.Equal(new[] { "S PromptPointResult Keyword 'One' (0,0,0)" }, _log);
        }

        [Fact]
        public void OtherInput_HasNoWord_And3dCoordinatesOnlyWhereAccepted()
        {
            Drag(Point(o => o.UserInputControls = UserInputControls.AcceptOtherInputString), "hello");
            Assert.Equal(new[] { "S PromptPointResult Other '' (0,0,0)" }, _log);

            Drag(Point(o => o.UserInputControls = UserInputControls.Accept3dCoordinates), "1,2,3");
            Assert.Equal("S PromptPointResult OK '' (1,2,3)", _log[0]);
        }

        [Theory]
        [InlineData(UserInputControls.NoNegativeResponseAccepted, "-5", "Value must be positive.")]
        [InlineData(UserInputControls.NoZeroResponseAccepted, "0", "Value must be nonzero.")]
        [InlineData(
            UserInputControls.NoZeroResponseAccepted | UserInputControls.NoNegativeResponseAccepted,
            "-5",
            "Value must be positive and nonzero."
        )]
        public void Distance_RefusedNumbers(UserInputControls controls, string typed, string refusal)
        {
            string said = Drag(Distance(o => o.UserInputControls = controls), typed, "7");

            Assert.Equal("Dist: " + typed + "\n" + refusal + "\nDist: 7", said);
            Assert.Equal("S PromptDoubleResult OK '' 7", _log[0]);
        }

        [Fact]
        public void Distance_APointIsMeasuredFromTheBaseOrTheLastPointAtOnce()
        {
            Drag(Point(), "3,4");
            Drag(Distance(), "0,0");
            Assert.Equal("S PromptDoubleResult OK '' 5", _log[0]);
            Assert.Equal(new GeoPoint2(3, 4), Session.LastPoint);

            Drag(
                Distance(o =>
                {
                    o.UseBasePoint = true;
                    o.BasePoint = new Point3d(1, 1, 0);
                }),
                "4,5"
            );
            Assert.Equal("S PromptDoubleResult OK '' 5", _log[0]);
        }

        [Fact]
        public void Distance_EnterAndTheDefault()
        {
            string said = Drag(Distance(o => o.DefaultValue = 12.5), "", "3");
            Assert.Equal("Dist <12.5>:\nRequires numeric distance or second point.\nDist <12.5>: 3", said);

            Drag(
                Distance(o =>
                {
                    o.DefaultValue = 12.5;
                    o.UserInputControls = UserInputControls.NullResponseAccepted;
                }),
                ""
            );
            Assert.Equal(new[] { "S PromptDoubleResult OK '' 12.5" }, _log);
        }

        [Fact]
        public void Angle_InRadians_APointWithNoBaseAsksASecond()
        {
            Drag(Angle(), "45");
            Assert.Equal("S PromptDoubleResult OK '' 0.7854", _log[0]);

            string said = Drag(Angle(), "13,24", "16,24");
            Assert.Equal("Ang: 13,24\n Specify second point: 16,24", said);
            Assert.Equal("S PromptDoubleResult OK '' 0", _log[0]);

            Drag(Angle(o => o.UseBasePoint = true), "0,5");
            Assert.Equal("S PromptDoubleResult OK '' 1.5708", _log[0]);
        }

        [Fact]
        public void Text_EnterGivesAnEmptyOne_AKeywordTypedIsTheText()
        {
            Drag(
                p =>
                {
                    var options = new JigPromptStringOptions("\nText: ") { DefaultValue = "dflt" };
                    return p.AcquireString(options);
                },
                ""
            );
            Assert.Equal("S PromptResult OK ''", _log[0]);
            Assert.Equal(2, _log.Count);

            Drag(
                p =>
                {
                    var options = new JigPromptStringOptions("\nText: ");
                    options.Keywords.Add("Big");
                    return p.AcquireString(options);
                },
                "Big"
            );
            Assert.Equal("S PromptResult OK 'Big'", _log[0]);
        }

        [Fact]
        public void Points_AreTheWorlds_UnderATurnedUcs()
        {
            Session.Feed("UCS");
            Tool.Type(Session, "100,50", "100,60", "90,50");

            Drag(Point(), "10,0");

            Assert.Equal("S PromptPointResult OK '' (100,60,0)", _log[0]);
        }

        [Fact]
        public void TwoQuestionsInOneSample_AreTwoPrompts()
        {
            string said = Drag(
                p =>
                {
                    PromptPointResult first = p.AcquirePoint("\nFirst: ");
                    _log.Add("first " + first.Value);
                    return p.AcquirePoint("\nSecond: ");
                },
                "1,1",
                "2,2"
            );

            Assert.Equal("First: 1,1\nSecond: 2,2", said);
            Assert.Equal(new[] { "first (1,1,0)", "S PromptPointResult OK '' (2,2,0)", "U (2,2,0)" }, _log);
        }

        [Fact]
        public void ASamplerThatAsksNothing_EndsWithError()
        {
            PromptResult result = null;

            Run(ed => result = ed.Drag(new Silent()));

            Assert.Equal(PromptStatus.Error, result.Status);
        }

        private sealed class Silent : DrawJig
        {
            protected override SamplerStatus Sampler(JigPrompts prompts) => SamplerStatus.OK;

            protected override bool WorldDraw(WorldDraw draw) => true;
        }

        [Fact]
        public void AQuestionInsideTheSample_IsAsked_AsAutoCadDoes()
        {
            var inner = new List<string>();
            bool first = true;

            string said = Run(
                ed =>
                {
                    var jig = new EndJig(new Line(default, new Point3d(1, 1, 0)), _log, p =>
                    {
                        PromptPointResult at = p.AcquirePoint("\nPoint: ");

                        if (first)
                        {
                            first = false;
                            var nested = new EndJig(new Line(default, new Point3d(1, 1, 0)), inner, q =>
                                q.AcquirePoint("\nInner: ")
                            );
                            ed.Drag(nested);
                        }

                        return at;
                    });
                    ed.Drag(jig);
                },
                "1,1",
                "2,2"
            );

            Assert.Equal("Point: 1,1\nInner: 2,2", said);
            Assert.Equal("U (2,2,0)", inner[1]);
            Assert.Equal("U (1,1,0)", _log[1]);
        }

        [Fact]
        public void TheEvents_DraggingAroundTheSample_EndedBeforeTheUpdate()
        {
            Run(
                ed =>
                {
                    ed.Dragging += (s, e) => _log.Add("Dragging " + ed.IsDragging);
                    ed.DraggingEnded += (s, e) => _log.Add("Ended " + e.Status + " " + e.PickPoint + " " + e.Offset);
                    ed.Drag(new EndJig(new Line(default, new Point3d(1, 1, 0)), _log, Point()));
                    _log.Add("after " + ed.IsDragging);
                },
                "8,8"
            );

            Assert.Equal(
                new[]
                {
                    "Dragging True",
                    "S PromptPointResult OK '' (8,8,0)",
                    "Ended OK (8,8,0) (8,8,0)",
                    "U (8,8,0)",
                    "after False",
                },
                _log
            );
        }

        [Fact]
        public void ASamplerThatThrows_EndsTheCommandWithItsMessage()
        {
            Session.Registry.Add(new CadCommand("T", c => CadCodeRun.Body(c, () => Editor()
                            .Drag(new EndJig(new Line(default, new Point3d(1, 1, 0)), _log, p =>
                                {
                                    p.AcquirePoint("\nP: ");
                                    throw new InvalidOperationException("boom");
                                })))));
            Session.Feed("T");
            Tool.Type(Session, "1,1");

            Tool.AssertEnded(Session);
            Assert.Contains(Session.History, line => line.Contains("boom", StringComparison.Ordinal));
        }

        // The preview, as the canvas asks it while the question waits.
        private IReadOnlyList<DisplayItem2> Under(double x, double y) =>
            Session.Prompt.Preview.Items(new GeoPoint2(x, y));

        private static string Lines(IReadOnlyList<DisplayItem2> items) =>
            string.Join(
                ";",
                items.Select(item =>
                {
                    DisplayBox box = item.Bounds;
                    return $"{Math.Round(box.MinX, 3) + 0.0},{Math.Round(box.MinY, 3) + 0.0},{Math.Round(box.MaxX, 3) + 0.0},{Math.Round(box.MaxY, 3) + 0.0}";
                })
            );

        private void Start(Action<Editor> code)
        {
            Session.Registry.Add(new CadCommand("Q", c => CadCodeRun.Body(c, () => code(Editor()))));
            Session.Feed("Q");
        }

        [Fact]
        public void Preview_SamplesEachPlace_AndPutsNothingIntoTheDrawing()
        {
            byte[] before = State();
            Line line = null;
            Start(ed =>
            {
                line = new Line(default, new Point3d(1, 1, 0));
                _result = ed.Drag(new EndJig(line, _log, Point()));
            });

            Assert.Equal("0,0,10,20", Lines(Under(10, 20)));
            Assert.Equal("0,0,30,5", Lines(Under(30, 5)));
            // The same place again samples nothing.
            int sampled = _log.Count;
            Under(30, 5);
            Assert.Equal(sampled, _log.Count);
            Assert.Equal(new Point3d(30, 5, 0), line.EndPoint);
            Assert.DoesNotContain(Session.History, l => l.Contains("30,5", StringComparison.Ordinal));

            Tool.Type(Session, Tool.Esc);
            Tool.AssertEnded(Session);
            Assert.Equal(PromptStatus.Cancel, _result.Status);
            Assert.Equal(before, State());
        }

        [Fact]
        public void Preview_AnEntityOfTheDrawingOpenForWrite_SamplesOnceAPlace_AndAbortedLeavesTheBytes()
        {
            ObjectId id;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                id = Append(Db, new Line(default, new Point3d(1, 1, 0)));
                tr.Commit();
            }

            byte[] before = State();
            Start(ed =>
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                var line = (Line)tr.GetObject(id, OpenMode.ForWrite);

                if (ed.Drag(new EndJig(line, _log, Point())).Status == PromptStatus.OK)
                {
                    tr.Commit();
                }
            });

            Assert.Equal("0,0,10,20", Lines(Under(10, 20)));
            // Writing the entity is no change the preview is to sample again for.
            Under(10, 20);
            Under(10, 20);
            Assert.Equal(2, _log.Count);
            Tool.Type(Session, Tool.Esc);
            Tool.AssertEnded(Session);
            Assert.Equal(before, State());
        }

        [Fact]
        public void Preview_ThenTheAnswer_UpdatesWithIt_ThoughTheCursorStoodThere()
        {
            Line line = null;
            Start(ed =>
            {
                line = new Line(default, new Point3d(1, 1, 0));
                _result = ed.Drag(new EndJig(line, _log, Point()));
            });
            Under(7, 7);
            _log.Clear();
            Tool.Type(Session, "7,7");

            Assert.Equal(new[] { "S PromptPointResult OK '' (7,7,0)", "U (7,7,0)" }, _log);
        }

        [Fact]
        public void Preview_DistanceAndAngle_FollowTheCursor()
        {
            Start(ed =>
                ed.Drag(
                    new EndJig(
                        new Line(default, new Point3d(1, 1, 0)),
                        _log,
                        Distance(o =>
                        {
                            o.UseBasePoint = true;
                            o.BasePoint = new Point3d(1, 1, 0);
                        })
                    )
                )
            );
            Under(4, 5);
            Assert.Equal("S PromptDoubleResult OK '' 5", _log[0]);
            Assert.True(Session.Prompt.Preview.ShowsBand);
            Tool.Type(Session, Tool.Esc);
        }

        [Fact]
        public void Preview_AFailingSampleShowsNothing_AndTheQuestionWaits()
        {
            Start(ed => ed.Drag(new EndJig(new Line(default, new Point3d(1, 1, 0)), _log, p =>
                    {
                        PromptPointResult at = p.AcquirePoint("\nP: ");

                        if (at.Value.X < 0)
                        {
                            throw new InvalidOperationException("boom");
                        }

                        return at;
                    })));

            Assert.Empty(Under(-1, 0));
            Assert.Equal("0,0,2,3", Lines(Under(2, 3)));
            Tool.Type(Session, "4,4");
            Tool.AssertEnded(Session);
        }

        // The rectangle from a first corner to the cursor, drawn by a DrawJig.
        private sealed class Box : DrawJig
        {
            private Point3d _corner;

            public Point3d Corner => _corner;

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                PromptPointResult r = prompts.AcquirePoint("\nOther corner: ");

                if (r.Status != PromptStatus.OK)
                {
                    return SamplerStatus.Cancel;
                }

                _corner = r.Value;
                return SamplerStatus.OK;
            }

            protected override bool WorldDraw(WorldDraw draw)
            {
                draw.SubEntityTraits.Color = 1;
                draw.Geometry.Polygon(
                    new Point3dCollection(
                        new[] { default, new Point3d(_corner.X, 0, 0), _corner, new Point3d(0, _corner.Y, 0) }
                    )
                );
                return true;
            }
        }

        [Fact]
        public void DrawJig_DrawsItsShapes_InTheirColour()
        {
            var jig = new Box();
            Start(ed => _result = ed.Drag(jig));

            IReadOnlyList<DisplayItem2> items = Under(30, 20);

            Assert.Equal("0,0,30,0;30,0,30,20;0,20,30,20;0,0,0,20", Lines(items));
            Assert.All(items, item => Assert.Equal(0xFF0000, item.Style.Rgb & 0xFFFFFF));
            Tool.Type(Session, "40,50");
            Tool.AssertEnded(Session);
            Assert.Equal(new Point3d(40, 50, 0), jig.Corner);
        }

        // One shape of the drawing classes, drawn at every place of the cursor.
        private sealed class Draws : DrawJig
        {
            private readonly Action<WorldGeometry> _draw;

            public Draws(Action<WorldGeometry> draw) => _draw = draw;

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                prompts.AcquirePoint("\nP: ");
                return SamplerStatus.OK;
            }

            protected override bool WorldDraw(WorldDraw draw)
            {
                _draw(draw.Geometry);
                return true;
            }
        }

        private string Drawn(Action<WorldGeometry> draw)
        {
            Start(ed => ed.Drag(new Draws(draw)));
            string lines = Lines(Under(1, 1));
            Tool.Type(Session, Tool.Esc);
            return lines;
        }

        [Fact]
        public void DrawJig_CirclesArcsPolylinesAndText_AreWhereTheyAreSaidToBe()
        {
            Assert.Equal("5,5,15,15", Drawn(g => g.Circle(new Point3d(10, 10, 0), 5, Vector3d.ZAxis)));
            Assert.Equal(
                "-5,-5,5,5",
                Drawn(g => g.Circle(new Point3d(5, 0, 0), new Point3d(0, 5, 0), new Point3d(-5, 0, 0)))
            );
            Assert.Equal(
                "-10,0,10,10",
                Drawn(g => g.CircularArc(default, 10, Vector3d.ZAxis, Vector3d.XAxis, Math.PI, ArcType.ArcSimple))
            );
            // Seen from below the arc turns the other way.
            Assert.Equal(
                "-10,-10,10,0",
                Drawn(g => g.CircularArc(default, 10, -Vector3d.ZAxis, Vector3d.XAxis, Math.PI, ArcType.ArcSimple))
            );
            Assert.Equal(
                "-10,0,10,10",
                Drawn(g =>
                    g.CircularArc(
                        new Point3d(-10, 0, 0),
                        new Point3d(0, 10, 0),
                        new Point3d(10, 0, 0),
                        ArcType.ArcSimple
                    )
                )
            );
            Assert.Equal(
                "0,0,10,0;10,0,10,10",
                Drawn(g =>
                {
                    var polyline = new Polyline();
                    polyline.AddVertexAt(0, new Point2d(0, 0), 0, 0, 0);
                    polyline.AddVertexAt(1, new Point2d(10, 0), 0, 0, 0);
                    polyline.AddVertexAt(2, new Point2d(10, 10), 0, 0, 0);
                    g.Polyline(polyline, 0, 1);
                    g.Polyline(polyline, 1, 1);
                })
            );
        }

        [Fact]
        public void DrawJig_TextAndAPushedTransformation()
        {
            Start(ed =>
                ed.Drag(
                    new Draws(g =>
                    {
                        g.PushModelTransform(Matrix3d.Displacement(new Vector3d(100, 0, 0)));
                        g.PushModelTransform(Matrix3d.Scaling(2, default));
                        g.Text(default, Vector3d.ZAxis, Vector3d.XAxis, 5, 1, 0, "Ab");
                        g.PopModelTransform();
                        g.WorldLine(default, new Point3d(1, 0, 0));
                        g.PopModelTransform();
                        Assert.False(g.PopModelTransform());
                        g.WorldLine(default, new Point3d(1, 0, 0));
                    })
                )
            );
            IReadOnlyList<DisplayItem2> items = Under(1, 1);
            DisplayBox words = items[0].Bounds;

            Assert.InRange(words.MinX, 99.0, 102.0);
            Assert.InRange(words.MaxY, 9.0, 11.0);
            Assert.Equal("100,0,101,0;0,0,1,0", Lines(items.Skip(items.Count - 2).ToList()));
            Tool.Type(Session, Tool.Esc);
        }

        // Entities of the drawing shown under a transformation, as a move of several is.
        private sealed class MoveAll : DrawJig
        {
            private readonly Entity[] _moved;
            private Point3d _to;

            public MoveAll(params Entity[] moved) => _moved = moved;

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                _to = prompts.AcquirePoint("\nTo: ").Value;
                return SamplerStatus.OK;
            }

            protected override bool WorldDraw(WorldDraw draw)
            {
                draw.Geometry.PushModelTransform(Matrix3d.Displacement(_to - default(Point3d)));

                foreach (Entity entity in _moved)
                {
                    draw.Geometry.Draw(entity);
                }

                draw.Geometry.PopModelTransform();
                return true;
            }
        }

        [Fact]
        public void DrawJig_MovesEntitiesOfTheDrawing_WithoutChangingThem()
        {
            ObjectId a;
            ObjectId b;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                a = Append(Db, new Line(default, new Point3d(10, 0, 0)));
                b = Append(Db, new Circle(new Point3d(0, 5, 0), Vector3d.ZAxis, 1));
                tr.Commit();
            }

            byte[] before = State();
            Start(ed =>
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                ed.Drag(
                    new MoveAll((Entity)tr.GetObject(a, OpenMode.ForRead), (Entity)tr.GetObject(b, OpenMode.ForRead))
                );
                tr.Commit();
            });

            Assert.Equal("100,200,110,200;99,204,101,206", Lines(Under(100, 200)));
            Tool.Type(Session, Tool.Esc);
            Assert.Equal(before, State());
        }

        [Fact]
        public void Preview_ADimensionOfNoDrawing_ShowsItsPicture()
        {
            byte[] before = State();
            Start(ed =>
            {
                var dimension = new AlignedDimension(
                    default,
                    new Point3d(100, 0, 0),
                    new Point3d(0, 1, 0),
                    string.Empty,
                    ObjectId.Null
                );
                ed.Drag(new Place(dimension));
            });

            IReadOnlyList<DisplayItem2> items = Under(50, 20);

            DisplayBox all = DisplayBox.Empty;

            foreach (DisplayItem2 item in items)
            {
                all = all.Union(item.Bounds);
            }

            Assert.True(items.Count > 4, Lines(items));
            Assert.InRange(all.MaxY, 20.0, 30.0);
            Assert.InRange(all.MaxX, 99.0, 102.0);
            Tool.Type(Session, Tool.Esc);
            Assert.Equal(before, State());
        }

        private sealed class Place : EntityJig
        {
            private Point3d _line = new Point3d(0, 1, 0);

            public Place(AlignedDimension dimension)
                : base(dimension) { }

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                _line = prompts.AcquirePoint("\nDimension line: ").Value;
                return SamplerStatus.OK;
            }

            protected override bool Update()
            {
                ((AlignedDimension)Entity).DimLinePoint = _line;
                return true;
            }
        }

        private sealed class Slide : EntityJig
        {
            private Point3d _at;

            public Slide(BlockReference block)
                : base(block) { }

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                _at = prompts.AcquirePoint("\nInsertion point: ").Value;
                return SamplerStatus.OK;
            }

            protected override bool Update()
            {
                ((BlockReference)Entity).Position = _at;
                return true;
            }
        }

        [Fact]
        public void Preview_ABlockReferenceOfNoDrawing_IsDrawnWhereTheCursorIs()
        {
            ObjectId definition;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var table = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForWrite);
                var block = new BlockTableRecord { Name = "One" };
                definition = table.Add(block);
                tr.AddNewlyCreatedDBObject(block, true);
                var line = new Line(default, new Point3d(10, 0, 0));
                block.AppendEntity(line);
                tr.AddNewlyCreatedDBObject(line, true);
                tr.Commit();
            }

            byte[] before = State();
            Start(ed => ed.Drag(new Slide(new BlockReference(default, definition))));

            Assert.Equal("10,20,20,20", Lines(Under(10, 20)));
            Assert.Equal("30,5,40,5", Lines(Under(30, 5)));
            Tool.Type(Session, Tool.Esc);
            Assert.Equal(before, State());
        }

        [Fact]
        public void SetDrag_TheCallbackMovesThePreview_TheAnswerCallsIt_NothingIsMoved()
        {
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Append(Db, new Line(default, new Point3d(10, 0, 0)));
                tr.Commit();
            }

            byte[] before = State();
            var calls = new List<string>();
            PromptPointResult result = null;
            Start(ed => result = ed.Drag(ed.SelectAll().Value, "\nTo: ", (Point3d current, ref Matrix3d xform) =>
                {
                    calls.Add(current.ToString());
                    xform = Matrix3d.Displacement(current - default(Point3d));
                    return SamplerStatus.OK;
                }));

            IReadOnlyList<Affine2> moves = Session.Prompt.Preview.Moves(new GeoPoint2(3, 4));
            Assert.Equal(new GeoPoint2(3, 4), new GeoPoint2(moves.Single().X(0, 0), moves.Single().Y(0, 0)));
            Assert.Single(Session.Prompt.Preview.Handles);
            Tool.Type(Session, "5,5");

            Assert.Equal(PromptStatus.OK, result.Status);
            Assert.Equal(new Point3d(5, 5, 0), result.Value);
            Assert.Equal(new[] { "(3,4,0)", "(5,5,0)" }, calls);
            Assert.Equal(before, State());
        }

        [Fact]
        public void Window_TheSamplerFollowsTheCursorOnTheWindowsThread_AndTheAnswerEndsIt()
        {
            var threads = new List<int>();
            Line line = null;
            int window = 0;

            WindowTests.InWindow(
                () =>
                {
                    window = Environment.CurrentManagedThreadId;
                    Session.Registry.Add(new CadCommand("Q", c => CadCodeRun.Body(c, () =>
                            {
                                line = new Line(default, new Point3d(1, 1, 0));
                                _result = Editor()
                                    .Drag(new EndJig(line, _log, p =>
                                        {
                                            threads.Add(Environment.CurrentManagedThreadId);
                                            return p.AcquirePoint("\nPoint: ");
                                        }));
                            })));
                    Session.Feed("Q");
                },
                () =>
                {
                    Assert.Equal(1, CadCodeRun.Waits);
                    Assert.Single(threads);
                    Assert.Equal("0,0,10,20", Lines(Under(10, 20)));
                    Session.Feed("5,5");
                },
                () =>
                {
                    Assert.False(Session.IsRunning);
                    Assert.Equal(0, CadCodeRun.Waits);
                }
            );

            Assert.All(threads, thread => Assert.Equal(window, thread));
            Assert.Equal(new Point3d(5, 5, 0), line.EndPoint);
            Assert.Equal(PromptStatus.OK, _result.Status);
        }

        [Fact]
        public void Lisp_TheAnswersGivenAheadGoThroughTheSamplerOnceEach()
        {
            _log.Clear();
            Session.Registry.Add(
                new CadCommand("QJ", c =>
                    CadCodeRun.Body(c, () =>
                        Editor().Drag(new EndJig(new Line(default, new Point3d(1, 1, 0)), _log, Point()))
                    )
                )
            );

            Tool.Type(Session, "(command \"QJ\" \"3,4\")");

            Assert.Equal(new[] { "S PromptPointResult OK '' (3,4,0)", "U (3,4,0)" }, _log);
            Tool.AssertEnded(Session);
        }

        [Theory]
        [InlineData("", false, "None")]
        [InlineData("abc", true, "Error")]
        [InlineData("f", false, "Keyword")]
        public void SetDrag_OtherAnswers(string typed, bool arbitrary, string status)
        {
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Append(Db, new Line(default, new Point3d(10, 0, 0)));
                tr.Commit();
            }

            PromptPointResult result = null;
            int calls = 0;
            string said = Run(
                ed =>
                {
                    var options = new PromptDragOptions(
                        ed.SelectAll().Value,
                        "\nTo [Flip]: ",
                        "Flip",
                        (Point3d current, ref Matrix3d xform) =>
                        {
                            calls++;
                            return SamplerStatus.OK;
                        }
                    )
                    {
                        AllowNone = typed.Length == 0,
                        AllowArbitraryInput = arbitrary,
                    };
                    result = ed.Drag(options);
                },
                typed
            );

            Assert.Equal(status, result.Status.ToString());
            Assert.Equal(0, calls);
            Assert.StartsWith("To [Flip]:", said, StringComparison.Ordinal);
        }
    }
}
