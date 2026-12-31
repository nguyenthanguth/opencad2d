using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// U and REDO of steps that changed layers alone write the layers' records back into the open drawing. The drawing saves
    /// to the bytes of the step, and everything is told as it is where the drawing is read from those bytes.
    /// </summary>
    public sealed class UndoLayersPutBackTests
    {
        private const int Layers = 6;

        private static string Name(int layer) => "L" + layer.ToString(CultureInfo.InvariantCulture);

        private static CadDocument Make(int seed)
        {
            var random = new Random(seed);
            var database = new DxfDatabase("AC1032");

            for (int i = 1; i <= Layers; i++)
            {
                database.LayerTable.Add(
                    new DxfLayerTableRecord
                    {
                        Name = Name(i),
                        Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)i),
                    }
                );
            }

            var block = new DxfBlockTableRecord { Name = "PART" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = Name(1) });
            block.AppendEntity(new DxfCircle(new GeoPoint3(5, 5, 0), new GeoVector3(0, 0, 1), 3) { Layer = "0" });

            for (int i = 0; i < 24; i++)
            {
                double x = 20 * (i % 6);
                double y = 20 * (i / 6);
                string layer = Name(1 + random.Next(Layers));

                if (i % 4 == 0)
                {
                    database.ModelSpace.AppendEntity(
                        new DxfBlockReference(new GeoPoint3(x, y, 0), block) { Layer = layer }
                    );
                }
                else
                {
                    database.ModelSpace.AppendEntity(
                        new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 7, y + 5, 0)) { Layer = layer }
                    );
                }
            }

            var stream = new MemoryStream();
            database.Save(stream);
            stream.Position = 0;
            return CadDocument.From(DxfDatabase.Open(stream), "layers.dxf");
        }

        private static byte[] State(CadDocument document)
        {
            var stream = new MemoryStream();
            BigDrawing.SaveState(document.Database, stream);
            return stream.ToArray();
        }

        private static byte[] Saved(CadDocument document)
        {
            var stream = new MemoryStream();
            document.Database.Save(stream);
            return stream.ToArray();
        }

        // A drawing read ahead is taken as it is; let go of, the undo has the open drawing and the state's bytes.
        private static void LetReadingsGo(CadDocument document) =>
            typeof(CadDocument)
                .GetMethod("DropReads", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(document, null);

        public static IEnumerable<object[]> LayerSteps() =>
            new[]
            {
                "colour",
                "true colour",
                "off",
                "lock",
                "freeze",
                "linetype",
                "lineweight",
                "LAYOFF",
                "LAYFRZ",
                "LAYON",
                "LAYERP",
            }.Select(n => new object[] { n });

        private static void Take(CadDocument document, CadCommandSession session, string step)
        {
            string line = document.ModelSpace.Block.OfType<DxfLine>().First().Handle;

            switch (step)
            {
                case "colour":
                    Assert.True(CadLayerEditor.SetColor(document, "L2", 5).Succeeded);
                    break;
                case "true colour":
                    Assert.True(CadLayerEditor.SetColor(document, "L2", DxfColor.FromRgb(10, 20, 30)).Succeeded);
                    break;
                case "off":
                    Assert.True(CadLayerEditor.SetOn(document, "L2", false).Succeeded);
                    break;
                case "lock":
                    Assert.True(CadLayerEditor.SetLocked(document, "L2", true).Succeeded);
                    break;
                case "freeze":
                    Assert.True(CadLayerEditor.SetFrozen(document, "L2", true).Succeeded);
                    break;
                case "linetype":
                    Assert.True(CadLayerEditor.SetLinetype(document, "L2", "Continuous").Succeeded);
                    Assert.True(CadLayerEditor.SetPlottable(document, "L2", false).Succeeded);
                    break;
                case "lineweight":
                    Assert.True(CadLayerEditor.SetLineWeight(document, "L2", DxfLineWeight.LineWeight050).Succeeded);
                    break;
                case "LAYOFF":
                    Run(session, "LAYOFF", new[] { line }, Enter);
                    break;
                case "LAYFRZ":
                    Run(session, "LAYFRZ", new[] { line }, Enter);
                    break;
                case "LAYON":
                    Run(session, "LAYON");
                    break;
                default:
                    Run(session, "LAYERP");
                    break;
            }

            session.Escape();
        }

        // What LAYON and LAYERP need to have something to take back, made before the step the test takes.
        private static void Prepare(CadDocument document, string step)
        {
            if (step == "LAYON")
            {
                Assert.True(CadLayerEditor.SetOn(document, "L2", false).Succeeded);
                Assert.True(CadLayerEditor.SetOn(document, "L3", false).Succeeded);
            }
            else if (step == "LAYERP")
            {
                Assert.True(CadLayerEditor.SetColor(document, "L2", 5).Succeeded);
            }
        }

        [Theory]
        [MemberData(nameof(LayerSteps))]
        public void UAndRedoOfALayerStep_WriteTheLayersBack_ToTheByte(string step)
        {
            CadDocument document = Make(1);
            CadCommandSession session = Session(document);
            Prepare(document, step);
            document.GetDisplay(document.ModelSpace);
            byte[] before = State(document);
            byte[] beforeSaved = Saved(document);
            Take(document, session, step);
            byte[] after = State(document);
            byte[] afterSaved = Saved(document);
            Assert.False(before.SequenceEqual(after), "the step changed nothing");
            DxfDatabase drawing = document.Database;
            int stepsBefore = document.LayersPutBack;

            LetReadingsGo(document);
            Assert.True(document.Undo());

            Assert.Same(drawing, document.Database);
            Assert.Equal(stepsBefore + 1, document.LayersPutBack);
            Assert.True(before.SequenceEqual(State(document)), "the state after U");
            Assert.True(beforeSaved.SequenceEqual(Saved(document)), "the DXF after U");

            LetReadingsGo(document);
            Assert.True(document.Redo());

            Assert.Same(drawing, document.Database);
            Assert.True(after.SequenceEqual(State(document)), "the state after REDO");
            Assert.True(afterSaved.SequenceEqual(Saved(document)), "the DXF after REDO");
        }

        [Theory]
        [InlineData("LAYISO")]
        [InlineData("rename")]
        [InlineData("new layer")]
        [InlineData("MOVE")]
        public void UOfAStepWithMoreThanLayerValues_ReadsTheDrawing(string step)
        {
            CadDocument document = Make(2);
            CadCommandSession session = Session(document);
            string line = document.ModelSpace.Block.OfType<DxfLine>().First().Handle;
            byte[] before = State(document);

            switch (step)
            {
                case "LAYISO":
                    Run(session, "LAYISO", new[] { line }, Enter);
                    break;
                case "rename":
                    Assert.True(CadLayerEditor.Rename(document, "L2", "Other").Succeeded);
                    break;
                case "new layer":
                    Assert.True(CadLayerEditor.Add(document, "Fresh").Succeeded);
                    break;
                default:
                    Run(session, "MOVE", new[] { line }, Enter, "0,0", "5,5");
                    break;
            }

            DxfDatabase drawing = document.Database;
            LetReadingsGo(document);
            Assert.True(document.Undo());

            Assert.NotSame(drawing, document.Database);
            Assert.Equal(0, document.LayersPutBack);
            Assert.True(before.SequenceEqual(State(document)));
        }

        // A handle given and undone is not given again: the first edit after raises $HANDSEED, which the step before it has
        // not, and which the library cannot lower in an open drawing. Its U reads the drawing, to the byte.
        [Fact]
        public void TheFirstLayerStepAfterAnUndoneCreation_IsReadBack_AndTheNextWrittenBack()
        {
            CadDocument document = Make(4);
            Run(Session(document), "LINE", "0,0", "5,7", Enter);
            Assert.True(document.Undo());
            byte[] first = State(document);
            Assert.True(CadLayerEditor.SetColor(document, "L1", 5).Succeeded);
            byte[] second = State(document);
            Assert.True(CadLayerEditor.SetColor(document, "L2", 5).Succeeded);

            LetReadingsGo(document);
            Assert.True(document.Undo());
            Assert.Equal(1, document.LayersPutBack);
            Assert.True(second.SequenceEqual(State(document)));

            // The step before was kept with the lower $HANDSEED: it is no step to write back, and is read ahead as any other.
            Assert.NotNull(Reading(document, "_readUndo"));
            int compared = document.LayersCompared;

            LetReadingsGo(document);
            Assert.True(document.Undo());
            Assert.Equal(1, document.LayersPutBack);
            Assert.True(first.SequenceEqual(State(document)));

            // Nor is the drawing saved and set against it first, which cost more than reading it.
            Assert.Equal(compared, document.LayersCompared);
        }

        // AutoCAD 2021 keeps what was erased through a U of a layer change: OOPS brings the line back with its handle
        // (measured in accoreconsole). The drawing read back holds no erased object and OOPS appends a copy of it.
        [Fact]
        public void OopsAfterAWrittenBackU_BringsBackTheErasedObjectItself()
        {
            CadDocument document = Make(6);
            CadCommandSession session = Session(document);
            string line = document.ModelSpace.Block.OfType<DxfLine>().First().Handle;
            Run(session, "ERASE", new[] { line }, Enter);
            Assert.True(CadLayerEditor.SetColor(document, "L2", 5).Succeeded);
            LetReadingsGo(document);
            Assert.True(document.Undo());
            Assert.Equal(1, document.LayersPutBack);

            Run(session, "OOPS");

            Assert.NotNull(document.FindEntity(line));
        }

        // The drawing written back is the one of its step, so that the drawing left by the next U is taken again by REDO.
        [Fact]
        public void TheDrawingWrittenBack_IsTakenAgainAfterTheNextUndoAndRedo()
        {
            CadDocument document = Make(5);
            Run(Session(document), "LINE", "0,0", "5,7", Enter);
            Assert.True(CadLayerEditor.SetColor(document, "L2", 5).Succeeded);
            LetReadingsGo(document);
            Assert.True(document.Undo());
            Assert.Equal(1, document.LayersPutBack);
            DxfDatabase written = document.Database;

            LetReadingsGo(document);
            Assert.True(document.Undo());
            object redo = Reading(document, "_readRedo");
            redo.GetType().GetMethod("Wait").Invoke(redo, null);
            Assert.True(document.Redo());

            Assert.Same(written, document.Database);
        }

        // A neighbour that will be written back is not read ahead: it would be a whole drawing read for nothing.
        [Fact]
        public void AfterLayersAreWrittenBack_NoDrawingIsReadForALayerStepBeside()
        {
            CadDocument document = Make(3);
            Assert.True(CadLayerEditor.SetColor(document, "L1", 5).Succeeded);
            Assert.True(CadLayerEditor.SetColor(document, "L2", 5).Succeeded);
            Assert.True(CadLayerEditor.SetColor(document, "L3", 5).Succeeded);
            LetReadingsGo(document);
            Assert.True(document.Undo());

            Assert.Equal(1, document.LayersPutBack);
            Assert.Null(Reading(document, "_readUndo"));
            Assert.Null(Reading(document, "_readRedo"));
        }

        [Fact]
        public void AfterLayersAreWrittenBack_TheDrawingOfAnotherStepBesideIsReadAhead()
        {
            CadDocument document = Make(3);
            Run(Session(document), "LINE", "0,0", "5,7", Enter);
            Assert.True(CadLayerEditor.SetColor(document, "L2", 5).Succeeded);
            LetReadingsGo(document);
            Assert.True(document.Undo());

            Assert.Equal(1, document.LayersPutBack);
            Assert.NotNull(Reading(document, "_readUndo"));
            Assert.Null(Reading(document, "_readRedo"));
        }

        private static object Reading(CadDocument document, string name) =>
            typeof(CadDocument).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(document);

        // ----- random lives: the drawing written back beside the drawing read -----

        private sealed class Life
        {
            public Life(int seed, bool putsBack)
            {
                Document = Make(seed);
                Document.PutsLayersBack = putsBack;

                if (seed % 3 == 0)
                {
                    Document.LargeDrawingLimit = 1;
                }

                Session = EditingDrawings.Session(Document);
                Run(Session, "TILEMODE", "0");
                Run(Session, "MVIEW", P(0, 0), P(200, 200));
                Run(Session, "TILEMODE", "1");
                Document.GetDisplay(Document.ModelSpace);
                Document.Changed += (sender, e) =>
                    Told.Add(
                        e.Kind
                            + " "
                            + e.StepName
                            + " "
                            + e.TablesChanged
                            + " "
                            + e.Spaces.Count
                            + " "
                            + string.Join(",", e.Handles)
                            + " "
                            + e.Records.Count
                    );
            }

            public CadDocument Document { get; }

            public CadCommandSession Session { get; }

            public List<string> Told { get; } = new List<string>();
        }

        private static string Step(Life life, Random random)
        {
            CadDocument document = life.Document;
            CadCommandSession session = life.Session;
            string layer = Name(1 + random.Next(Layers));
            string[] handles = document.ModelSpace.Block.Select(e => e.Handle).ToArray();
            string handle = handles.Length == 0 ? null : handles[random.Next(handles.Length)];
            int what = random.Next(31);
            string name;

            switch (what)
            {
                case 0:
                case 1:
                case 2:
                case 3:
                case 4:
                    LetReadingsGo(document);
                    Run(session, "U");
                    name = "U";
                    break;
                case 5:
                case 6:
                    LetReadingsGo(document);
                    Run(session, "U");
                    LetReadingsGo(document);
                    Run(session, "REDO");
                    name = "U REDO";
                    break;
                case 7:
                    LetReadingsGo(document);
                    Run(session, "UNDO", (2 + random.Next(3)).ToString(CultureInfo.InvariantCulture));
                    name = "UNDO n";
                    break;
                case 8:
                    CadLayerEditor.SetColor(document, layer, 1 + random.Next(6));
                    name = "colour " + layer;
                    break;
                case 9:
                    CadLayerEditor.SetOn(document, layer, random.Next(2) == 0);
                    name = "on/off " + layer;
                    break;
                case 10:
                    CadLayerEditor.SetFrozen(document, layer, random.Next(2) == 0);
                    name = "freeze " + layer;
                    break;
                case 11:
                    CadLayerEditor.SetLocked(document, layer, random.Next(2) == 0);
                    name = "lock " + layer;
                    break;
                case 12:
                    CadLayerEditor.SetColor(
                        document,
                        layer,
                        DxfColor.FromRgb((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256))
                    );
                    name = "true colour " + layer;
                    break;
                case 13:
                    CadLayerEditor.SetTransparency(document, layer, random.Next(2) * 50);
                    name = "transparency " + layer;
                    break;
                case 14:
                    Run(session, "LAYOFF", new[] { handle }, Enter);
                    name = "LAYOFF";
                    break;
                case 15:
                    Run(session, "LAYFRZ", new[] { handle }, Enter);
                    name = "LAYFRZ";
                    break;
                case 16:
                    Run(session, random.Next(2) == 0 ? "LAYON" : "LAYTHW");
                    name = "LAYON";
                    break;
                case 17:
                    Run(session, "LAYERP");
                    name = "LAYERP";
                    break;
                case 18:
                    Run(session, "LAYISO", new[] { handle }, Enter);
                    name = "LAYISO";
                    break;
                case 19:
                    Run(session, "LAYUNISO");
                    name = "LAYUNISO";
                    break;
                case 20:
                    Run(session, "ERASE", new[] { handle }, Enter);
                    name = "ERASE";
                    break;
                case 21:
                    Run(session, "LINE", "0,0", random.Next(1, 90) + ",7", Enter);
                    name = "LINE";
                    break;
                case 22:
                    Run(session, "UNDO", random.Next(2) == 0 ? "M" : "B");
                    name = "mark/back";
                    break;
                case 23:
                    // Into the Block Editor or out of it: the layer steps taken back there are written back too.
                    if (document.BlockEditor == null)
                    {
                        Run(session, "-BEDIT", "PART");
                    }
                    else
                    {
                        Run(session, "BCLOSE", random.Next(2) == 0 ? "S" : "D");
                    }

                    name = "BEDIT";
                    break;
                case 24:
                    if (document.BlockEditor == null)
                    {
                        Run(session, "CTAB", document.CurrentSpace.IsModel ? "Layout1" : "Model");
                    }

                    name = "CTAB";
                    break;
                case 25:
                    // A reference edit held open over the steps that follow, or closed.
                    if (document.RefEdit != null)
                    {
                        Run(session, "REFCLOSE", random.Next(2) == 0 ? "S" : "D");
                    }
                    else if (document.BlockEditor == null && document.CurrentSpace.IsModel)
                    {
                        var reference = document.ModelSpace.Block.OfType<DxfBlockReference>().FirstOrDefault();

                        if (reference != null)
                        {
                            Run(session, "-REFEDIT", P(reference.Position.X + 2, reference.Position.Y), "O", "A");
                        }
                    }

                    name = "REFEDIT";
                    break;
                case 26:
                    Run(session, "UNDO", random.Next(2) == 0 ? "BE" : "E");
                    name = "begin/end";
                    break;
                case 27:
                    if (random.Next(4) == 0)
                    {
                        Run(session, "UNDO", "C", "O");
                    }
                    else
                    {
                        Run(session, "UNDO", "C", "A");
                    }

                    name = "control";
                    break;
                case 28:
                    Run(session, "(command \"_.line\" \"0,0\" \"" + random.Next(1, 90) + ",3\" \"\")");
                    name = "LISP";
                    break;
                case 29:
                    Run(
                        session,
                        "(progn (command \"_.undo\" \"_be\") (command \"_.layer\" \"_color\" \""
                            + random.Next(1, 7)
                            + "\" \""
                            + layer
                            + "\" \"\") (command \"_.undo\" \"_e\"))"
                    );
                    name = "LISP layer";
                    break;
                default:
                    document.BeginUndoGroup();
                    CadLayerEditor.SetColor(document, layer, 1 + random.Next(6));
                    CadLayerEditor.SetOn(document, Name(1 + random.Next(Layers)), random.Next(2) == 0);
                    document.EndUndoGroup();
                    name = "group";
                    break;
            }

            session.Escape();
            return name;
        }

        private static void AssertAlike(Life back, Life read, string done)
        {
            Assert.True(State(back.Document).SequenceEqual(State(read.Document)), "state: " + done);
            Assert.True(back.Told.SequenceEqual(read.Told), "told: " + done);
            Assert.True(back.Session.History.SequenceEqual(read.Session.History), "history: " + done);
            Assert.Equal(read.Document.CanUndo, back.Document.CanUndo);
            Assert.Equal(read.Document.CanRedo, back.Document.CanRedo);
            Assert.Equal(read.Document.IsModified, back.Document.IsModified);
            Assert.Equal(read.Document.Dbmod, back.Document.Dbmod);
            Assert.Equal(read.Document.TableNamesVersion, back.Document.TableNamesVersion);
            Assert.True(
                DisplayPatchTests
                    .Describe(back.Document.GetDisplay(back.Document.ModelSpace))
                    .SequenceEqual(DisplayPatchTests.Describe(read.Document.GetDisplay(read.Document.ModelSpace))),
                "display: " + done
            );
        }

        [Fact]
        public void RandomLives_WrittenBack_AreTheLivesWithTheDrawingRead()
        {
            int put = 0;

            for (int seed = 1; seed <= 250; seed++)
            {
                var back = new Life(seed, true);
                var read = new Life(seed, false);
                var one = new Random(seed);
                var other = new Random(seed);
                var done = new StringBuilder("life " + seed + ":");

                for (int step = 0; step < 24; step++)
                {
                    done.Append(' ').Append(Step(back, one)).Append(';');
                    Step(read, other);
                    AssertAlike(back, read, done.ToString());
                }

                // Every step back and every step again, and the two files.
                for (int i = 0; i < 30 && back.Document.CanUndo; i++)
                {
                    LetReadingsGo(back.Document);
                    LetReadingsGo(read.Document);
                    Assert.True(back.Document.Undo());
                    Assert.True(read.Document.Undo());
                    AssertAlike(back, read, done + " back " + i);
                }

                for (int i = 0; i < 30 && back.Document.CanRedo; i++)
                {
                    LetReadingsGo(back.Document);
                    LetReadingsGo(read.Document);
                    Assert.True(back.Document.Redo());
                    Assert.True(read.Document.Redo());
                    AssertAlike(back, read, done + " forth " + i);
                }

                Assert.True(Saved(back.Document).SequenceEqual(Saved(read.Document)), "DXF: " + done);

                if (seed % 10 == 0)
                {
                    Assert.True(Dwg(back.Document).SequenceEqual(Dwg(read.Document)), "DWG: " + done);
                }

                put += back.Document.LayersPutBack;
                Assert.Equal(0, read.Document.LayersPutBack);
            }

            // Most of the lives take layer steps back: were none written back, the two lives would be alike for nothing.
            Assert.True(put > 1000, "written back " + put + " times");
        }

        private static byte[] Dwg(CadDocument document)
        {
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".dwg");

            try
            {
                document.Database.Save(path);
                return File.ReadAllBytes(path);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
