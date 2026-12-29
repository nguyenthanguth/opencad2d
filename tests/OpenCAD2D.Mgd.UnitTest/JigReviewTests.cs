using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Colors;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.GraphicsInterface;
using Xunit;
using Line = OpenCAD2D.DatabaseServices.Line;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// A jig of a tool that goes wrong, what a jig puts on an entity to show it, and what is left after many jigs.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class JigReviewTests : Drawings
    {
        // A line from the origin whose end follows the cursor, with what the test wants done at each call.
        private sealed class Follow : EntityJig
        {
            private Point3d _end = new Point3d(1, 1, 0);

            public Follow(Entity entity)
                : base(entity) { }

            public int Samples { get; private set; }

            public int Updates { get; private set; }

            public Action<int> Sampling { get; set; }

            public Action<int> Updating { get; set; }

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                PromptPointResult point = prompts.AcquirePoint("\nPoint: ");
                Sampling?.Invoke(++Samples);
                _end = point.Value;
                return SamplerStatus.OK;
            }

            protected override bool Update()
            {
                Updating?.Invoke(++Updates);

                if (Entity is Line line)
                {
                    line.EndPoint = _end;
                }

                return true;
            }
        }

        private PromptResult _result;

        private Editor Editor() => new ApplicationServices.Document(Session).Editor;

        private void Start(Action<Editor> code)
        {
            Session.Registry.Add(new CadCommand("Q", c => CadCodeRun.Body(c, () => code(Editor()))));
            Session.Feed("Q");
        }

        private IReadOnlyList<DisplayItem2> Under(double x, double y) =>
            Session.Prompt.Preview.Items(new GeoPoint2(x, y));

        private static Line NewLine() => new Line(default, new Point3d(1, 1, 0));

        private bool Said(string words) => Session.History.Any(l => l.Contains(words, StringComparison.Ordinal));

        private void Ended()
        {
            Assert.False(Session.IsRunning, string.Join(" | ", Session.History));
            Assert.Null(Session.Prompt?.Preview);
            Assert.Equal(0, CadCodeRun.Threads);
        }

        [Theory]
        [InlineData(1, true)]
        [InlineData(100, true)]
        [InlineData(1, false)]
        [InlineData(100, false)]
        public void ASamplerOrAnUpdateThatThrows_AtAMove_ShowsNothingThen_AndTheAnswerEndsWithItsMessage(
            int at,
            bool sampler
        )
        {
            byte[] before = State();
            Start(ed =>
            {
                var jig = new Follow(NewLine());
                Action<int> fails = n =>
                {
                    if (n >= at)
                    {
                        throw new InvalidOperationException("boom " + n);
                    }
                };

                if (sampler)
                {
                    jig.Sampling = fails;
                }
                else
                {
                    jig.Updating = fails;
                }

                _result = ed.Drag(jig);
            });

            for (int i = 1; i < at; i++)
            {
                Assert.Single(Under(i, 2));
            }

            Assert.Empty(Under(at, 2));
            Assert.Empty(Under(at + 1, 2));
            Assert.True(Session.IsRunning);
            Session.Feed("5,5");

            Ended();
            Assert.True(Said("boom"), string.Join(" | ", Session.History));
            Assert.Equal(before, State());
        }

        [Fact]
        public void AQuestionAskedAtAMove_IsRefused_AndTheJigsOwnQuestionWaitsOn()
        {
            var refused = new List<string>();
            Line line = null;
            Start(ed =>
            {
                line = NewLine();
                var jig = new Follow(line);
                jig.Sampling = n =>
                {
                    if (n <= 2)
                    {
                        try
                        {
                            ed.GetPoint("\nAnother: ");
                        }
                        catch (InvalidOperationException e)
                        {
                            refused.Add(e.Message);
                        }

                        try
                        {
                            ed.Drag(new Follow(NewLine()));
                        }
                        catch (InvalidOperationException e)
                        {
                            refused.Add(e.Message);
                        }
                    }
                };
                _result = ed.Drag(jig);
            });

            CadPrompt asked = Session.Prompt;
            Under(3, 4);
            Under(5, 6);

            Assert.Equal(4, refused.Count);
            Assert.Same(asked, Session.Prompt);
            Session.Feed("5,5");
            Ended();
            Assert.Equal(PromptStatus.OK, _result.Status);
            Assert.Equal(new Point3d(5, 5, 0), line.EndPoint);
        }

        [Fact]
        public void AnEntityDisposedInUpdate_ShowsNothing_AndTheCommandEnds()
        {
            Start(ed =>
            {
                Line line = NewLine();
                var jig = new Follow(line);
                jig.Updating = n => line.Dispose();
                _result = ed.Drag(jig);
            });

            Under(3, 4);
            Under(5, 6);
            Session.Feed("5,5");
            Ended();
        }

        [Fact]
        public void ADrawingChangedByTheSamplerAtAMove_IsSampledOnceAPlace()
        {
            int samples = 0;
            Start(ed =>
            {
                var jig = new Follow(NewLine());
                jig.Sampling = n =>
                {
                    samples = n;

                    using Transaction tr = Db.TransactionManager.StartTransaction();
                    Drawings.Append(Db, new Line(new Point3d(0, n, 0), new Point3d(1, n, 0)));
                    tr.Commit();
                };
                _result = ed.Drag(jig);
            });

            Under(3, 4);
            Under(3, 4);
            Under(3, 4);

            Assert.Equal(1, samples);
            Session.Escape();
            Ended();
        }

        // A circle of the radius asked first, at the point asked next.
        private sealed class Two : EntityJig
        {
            private Point3d _at;
            private double _radius = 1.0;

            public Two(Circle circle)
                : base(circle) { }

            public bool Stop { get; set; }

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                PromptDoubleResult far = prompts.AcquireDistance("\nRadius: ");
                PromptPointResult point = prompts.AcquirePoint("\nCentre: ");
                _radius = far.Value;
                _at = point.Value;
                return Stop ? SamplerStatus.Cancel : SamplerStatus.OK;
            }

            protected override bool Update()
            {
                ((Circle)Entity).Radius = _radius;
                ((Circle)Entity).Center = _at;
                return true;
            }
        }

        [Fact]
        public void TheSecondQuestionsPreview_KeepsTheFirstAnswer_AndACancelAtAMoveLeavesWhatWasShown()
        {
            Two jig = null;
            Start(ed =>
            {
                jig = new Two(new Circle(default, Vector3d.ZAxis, 1.0));
                _result = ed.Drag(jig);
            });
            Session.Feed("5");

            DisplayBox box = Assert.Single(Under(20, 30)).Bounds;
            Assert.Equal(15.0, box.MinX, 1);
            Assert.Equal(35.0, box.MaxY, 1);
            jig.Stop = true;
            Assert.Equal(box, Assert.Single(Under(70, 80)).Bounds);
            Session.Escape();
            Ended();
        }

        private sealed class Draws : DrawJig
        {
            private readonly Action<WorldDraw> _draw;

            public Draws(Action<WorldDraw> draw) => _draw = draw;

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                prompts.AcquirePoint("\nPoint: ");
                return SamplerStatus.OK;
            }

            protected override bool WorldDraw(WorldDraw draw)
            {
                _draw(draw);
                return true;
            }
        }

        private void CurrentLayer(string name, Action<LayerTableRecord> set)
        {
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var layers = (LayerTable)tr.GetObject(Db.LayerTableId, OpenMode.ForWrite);
                var layer = new LayerTableRecord { Name = name };
                set(layer);
                layers.Add(layer);
                tr.AddNewlyCreatedDBObject(layer, true);
                tr.Commit();
            }

            Document.Database.Clayer = name;
        }

        // A circle at the cursor, which the sampler cancels past x = 50.
        private sealed class Stops : DrawJig
        {
            private Point3d _at;

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                _at = prompts.AcquirePoint("\nPoint: ").Value;
                return _at.X > 50 ? SamplerStatus.Cancel : SamplerStatus.OK;
            }

            protected override bool WorldDraw(WorldDraw draw)
            {
                draw.Geometry.Circle(_at, 5.0, Vector3d.ZAxis);
                return true;
            }
        }

        [Fact]
        public void ACancelAtAMove_LeavesWhatADrawJigShowed()
        {
            Start(ed => _result = ed.Drag(new Stops()));

            DisplayBox box = Assert.Single(Under(20, 30)).Bounds;
            Assert.Equal(box, Assert.Single(Under(70, 80)).Bounds);
            Session.Escape();
            Ended();
        }

        [Fact]
        public void TheLookAnUpdateGives_IsShown_AndTheEntityKeepsNoOtherAfterTheMove()
        {
            CurrentLayer("Green", layer => layer.Color = Color.FromColorIndex(ColorMethod.ByAci, 3));
            Line line = null;
            Start(ed =>
            {
                line = NewLine();
                var jig = new Follow(line);
                jig.Updating = n =>
                    line.Color = n == 1 ? Color.FromRgb(10, 20, 30) : Color.FromColorIndex(ColorMethod.ByAci, 1);
                _result = ed.Drag(jig);
            });

            Assert.Equal(0x0A141E, Assert.Single(Under(3, 4)).Style.Rgb);
            Assert.Equal(0xFF0000, Assert.Single(Under(5, 6)).Style.Rgb);
            Session.Feed("5,5");
            Ended();

            using Transaction tr = Db.TransactionManager.StartTransaction();
            Drawings.Append(Db, line);
            tr.Commit();
            Assert.Equal("Green", line.Layer);
            Assert.Equal(1, line.ColorIndex);
        }

        [Fact]
        public void TrueColourAndAScaledLinetype_AreShownAsTheyAreDrawnOnceAppended()
        {
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var types = (LinetypeTable)tr.GetObject(Db.LinetypeTableId, OpenMode.ForWrite);
                var dashed = new LinetypeTableRecord
                {
                    Name = "DASHES",
                    PatternLength = 3.0,
                    NumDashes = 2,
                };
                dashed.SetDashLengthAt(0, 2.0);
                dashed.SetDashLengthAt(1, -1.0);
                types.Add(dashed);
                tr.AddNewlyCreatedDBObject(dashed, true);
                tr.Commit();
            }

            Line line = null;
            Start(ed =>
            {
                line = NewLine();
                var jig = new Follow(line);
                jig.Updating = n =>
                {
                    line.Color = Color.FromRgb(10, 20, 30);
                    line.Linetype = "DASHES";
                    line.LinetypeScale = 2.0;
                };
                _result = ed.Drag(jig);
            });

            DisplayStyle shown = Assert.Single(Under(60, 0)).Style;
            Session.Feed("60,0");
            Ended();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Drawings.Append(Db, line);
                tr.Commit();
            }

            DisplayStyle drawn = Assert.Single(Document.GetDisplay(Document.ModelSpace).Items).Style;
            Assert.NotNull(drawn.Dashes);
            Assert.Equal(drawn.Dashes, shown.Dashes);
            Assert.Equal(0x0A141E, shown.Rgb);
            Assert.Equal(drawn.Rgb, shown.Rgb);
        }

        [Fact]
        public void TheCurrentTransparency_IsShownAndTakenOffAgain()
        {
            Db.Cetransparency = new Transparency((byte)128);
            Line line = null;
            Start(ed =>
            {
                line = NewLine();
                _result = ed.Drag(new Follow(line));
            });

            Assert.Single(Under(3, 4));
            Session.Escape();
            Ended();
            Assert.True(line.Transparency.IsByLayer, line.Transparency.ToString());
        }

        // In a drawing of named plot styles a new entity is shown in the current one (CPLOTSTYLE) and keeps none of it.
        [Theory]
        [InlineData("Normal")]
        [InlineData("ByBlock")]
        public void TheCurrentPlotStyle_IsShownAndTakenOffAgain(string current)
        {
            Document.Database.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            CadCurrentPlotStyle.Write(Document.Database, current);
            Line line = null;
            Start(ed =>
            {
                line = NewLine();
                _result = ed.Drag(new Follow(line));
            });

            Assert.Single(Under(3, 4));
            Session.Escape();
            Ended();

            // Appended when the current plot style is ByLayer, which gives nothing.
            CadCurrentPlotStyle.Write(Document.Database, "ByLayer");

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Drawings.Append(Db, line);
                tr.Commit();
            }

            string[] saved = System.Text.Encoding.Latin1.GetString(State()).Split('\n');
            int at = Array.FindIndex(saved, l => l.Trim() == "AcDbLine");
            Assert.True(at > 0);
            string[] codes = saved
                .Take(at)
                .Reverse()
                .TakeWhile(l => l.Trim() != "LINE")
                .Select(l => l.Trim())
                .ToArray();
            Assert.DoesNotContain("380", codes);
            Assert.DoesNotContain("390", codes);
        }

        // A preview gives a new entity the drawing's current values and takes them all off again: every property reads as
        // before, and appended with the current values back at their own it is saved as one never shown.
        [Theory]
        [InlineData("nothing")]
        [InlineData("layer")]
        [InlineData("color")]
        [InlineData("rgb")]
        [InlineData("linetype")]
        [InlineData("weight")]
        [InlineData("transparency")]
        [InlineData("scale")]
        public void APreview_LeavesEveryPropertyOfANewEntity(string given)
        {
            DxfDatabase drawing = Document.Database;
            drawing.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            drawing.LayerTable.Add(new DxfLayerTableRecord { Name = "OWN" });
            drawing.LayerTable.Add(new DxfLayerTableRecord { Name = "CURRENT" });
            Line never = null;
            Line shown = null;

            Line Made()
            {
                Line line = NewLine();

                switch (given)
                {
                    case "layer":
                        line.Layer = "OWN";
                        break;
                    case "color":
                        line.ColorIndex = 3;
                        break;
                    case "rgb":
                        line.Color = Color.FromRgb(1, 2, 3);
                        break;
                    case "linetype":
                        line.Linetype = "ByBlock";
                        break;
                    case "weight":
                        line.LineWeight = LineWeight.LineWeight050;
                        break;
                    case "transparency":
                        line.Transparency = new Transparency((byte)100);
                        break;
                    case "scale":
                        line.LinetypeScale = 3.0;
                        break;
                }

                return line;
            }

            string Values(Line line) =>
                string.Join(
                    "; ",
                    new object[]
                    {
                        line.Layer,
                        line.Color,
                        line.ColorIndex,
                        line.Linetype,
                        line.LineWeight,
                        line.Transparency,
                        line.LinetypeScale,
                        line.Thickness,
                        line.Visible,
                        line.PlotStyleName,
                        line.Material,
                    }
                );

            drawing.Clayer = "CURRENT";
            drawing.CurrentColor = DxfColor.FromRgb(9, 8, 7);
            drawing.Celtype = "Continuous";
            drawing.Celweight = DxfLineWeight.LineWeight100;
            drawing.SetHeader("$CELTSCALE", new DxfTypedValue(40, "7"));
            drawing.Cetransparency = new DxfTransparency((byte)50);
            drawing.Thickness = 4.0;
            CadCurrentPlotStyle.Write(drawing, "Normal");

            string before = null;
            string after = null;
            Start(ed =>
            {
                never = Made();
                shown = Made();
                before = Values(shown);
                _result = ed.Drag(new Follow(shown));
            });
            Assert.Single(Under(3, 4));
            Session.Escape();
            Ended();
            after = Values(shown);
            Assert.Equal(before, after);

            drawing.Clayer = "0";
            drawing.CurrentColor = DxfColor.ByLayer;
            drawing.Celtype = "ByLayer";
            drawing.Celweight = DxfLineWeight.ByLayer;
            drawing.SetHeader("$CELTSCALE", new DxfTypedValue(40, "1"));
            drawing.Cetransparency = DxfTransparency.ByLayer;
            drawing.Thickness = 0.0;
            CadCurrentPlotStyle.Write(drawing, "ByLayer");

            // The end the drag moved is put back; the two are then one but for their handles.
            shown.EndPoint = never.EndPoint;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Drawings.Append(Db, never);
                Drawings.Append(Db, shown);
                tr.Commit();
            }

            string[] saved = System.Text.Encoding.Latin1.GetString(State()).Split('\n');
            var records = new List<string>();

            for (int i = 0; i < saved.Length; i++)
            {
                if (saved[i].Trim() != "LINE")
                {
                    continue;
                }

                var record = new List<string>();

                for (int j = i + 1; j + 1 < saved.Length && saved[j].Trim() != "0"; j += 2)
                {
                    if (saved[j].Trim() != "5")
                    {
                        record.Add(saved[j].Trim() + "=" + saved[j + 1].Trim());
                    }
                }

                records.Add(string.Join(" ", record));
            }

            Assert.Equal(2, records.Count);
            Assert.True(records[0] == records[1], records[0] + " | " + records[1]);
        }

        [Fact]
        public void ANewEntityOnALayerThatIsOff_IsNotShown()
        {
            CurrentLayer("Hidden", layer => layer.IsOff = true);
            Start(ed => _result = ed.Drag(new Follow(NewLine())));

            Assert.Empty(Under(3, 4));
            Session.Escape();
            Ended();
        }

        private static Entity RandomEntity(Random random)
        {
            Point3d P() => new Point3d(random.Next(-500, 500) / 7.0, random.Next(-500, 500) / 7.0, 0);
            double R() => 1 + random.Next(1, 90) / 3.0;

            switch (random.Next(5))
            {
                case 0:
                    return new Line(P(), P());
                case 1:
                    return new Circle(P(), Vector3d.ZAxis, R());
                case 2:
                    return new Arc(P(), R(), 0.3, 2.1);
                case 3:
                    var text = new DBText
                    {
                        Position = P(),
                        Height = R(),
                        TextString = "t" + random.Next(100),
                    };
                    return text;
                default:
                    var polyline = new DatabaseServices.Polyline();
                    polyline.AddVertexAt(0, new Point2d(random.Next(50), 0), 0.4, 0, 0);
                    polyline.AddVertexAt(1, new Point2d(random.Next(50), 30), 0, 0, 0);
                    polyline.AddVertexAt(2, new Point2d(70, random.Next(50)), 0, 0, 0);
                    return polyline;
            }
        }

        private sealed class Push : EntityJig
        {
            private Point3d _at;
            private Point3d _from;

            public Push(Entity entity)
                : base(entity) { }

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                _at = prompts.AcquirePoint("\nPoint: ").Value;
                return SamplerStatus.OK;
            }

            protected override bool Update()
            {
                Entity.TransformBy(Matrix3d.Displacement(_at - _from));
                _from = _at;
                return true;
            }
        }

        [Fact]
        public void AHundredEntitiesOfTheDrawingDraggedAndEscaped_KeepTheirBytes()
        {
            var random = new Random(22);
            var ids = new List<ObjectId>();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                for (int i = 0; i < 100; i++)
                {
                    ids.Add(Drawings.Append(Db, RandomEntity(random)));
                }

                tr.Commit();
            }

            byte[] before = State();
            int at = 0;
            Session.Registry.Add(new CadCommand("Q", c => CadCodeRun.Body(c, () =>
                    {
                        using Transaction tr = Db.TransactionManager.StartTransaction();
                        var entity = (Entity)tr.GetObject(ids[at], OpenMode.ForWrite);

                        if (Editor().Drag(new Push(entity)).Status == PromptStatus.OK)
                        {
                            tr.Commit();
                        }
                    })));

            for (at = 0; at < ids.Count; at++)
            {
                Session.Feed("Q");
                Assert.NotEmpty(Under(3, 4));
                Assert.NotEmpty(Under(-30, 60));
                Session.Escape();
                Assert.False(Session.IsRunning);
            }

            Assert.Equal(before, State());
        }

        // The steps U would take back now, counted without taking any back.
        private int Undone() =>
            (
                (System.Collections.ICollection)
                    typeof(CadDocument)
                        .GetField(
                            "_steps",
                            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance
                        )
                        .GetValue(Document)
            ).Count;

        private sealed class Kept
        {
            public readonly List<WeakReference> All = new List<WeakReference>();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void Jigs(Kept kept, int count)
        {
            Session.Registry.Add(new CadCommand("Q", c => CadCodeRun.Body(c, () =>
                    {
                        Line line = NewLine();
                        var jig = new Follow(line);
                        kept.All.Add(new WeakReference(line));
                        kept.All.Add(new WeakReference(jig));
                        Editor().Drag(jig);
                    })));

            for (int i = 0; i < count; i++)
            {
                Session.Feed("Q");
                IReadOnlyList<DisplayItem2> items = Under(i, 2);
                kept.All.Add(new WeakReference(items[0]));
                kept.All.Add(new WeakReference(Session.Prompt.Preview));

                if (i % 2 == 0)
                {
                    Session.Feed("5,5");
                }
                else
                {
                    Session.Escape();
                }
            }
        }

        [Fact]
        public void TwoHundredJigs_LeaveNothing_NoUndoStepAndNoHandle()
        {
            byte[] before = State();
            var kept = new Kept();
            Jigs(kept, 200);

            for (int i = 0; i < 5; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            Assert.Equal(800, kept.All.Count);
            Assert.Equal(0, kept.All.Count(w => w.IsAlive));
            Assert.Equal(before, State());
            // What any command that asks a point leaves, and no more.
            int steps = Undone();
            Session.Registry.Add(new CadCommand("P", c => CadCodeRun.Body(c, () => Editor().GetPoint("\nPoint: "))));
            Session.Feed("P");
            Session.Escape();
            Assert.Equal(steps + 1, Undone());
            Ended();
        }
    }
}
