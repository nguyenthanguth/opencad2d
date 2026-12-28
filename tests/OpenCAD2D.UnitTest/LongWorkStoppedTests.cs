using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A long work stopped at any of its moments leaves the drawing, its undo and redo lists, the selection and the display as
    /// before it, and the next command works.
    /// </summary>
    public class LongWorkStoppedTests
    {
        private const int Moments = 100;

        private static DxfPolyline Square(double x, double y, double side)
        {
            var square = new DxfPolyline { Closed = true };
            square.AddVertexAt(0, new GeoPoint2(x, y), 0, 0, 0);
            square.AddVertexAt(1, new GeoPoint2(x + side, y), 0, 0, 0);
            square.AddVertexAt(2, new GeoPoint2(x + side, y + side), 0, 0, 0);
            square.AddVertexAt(3, new GeoPoint2(x, y + side), 0, 0, 0);
            return square;
        }

        private static DxfLine Line(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        /// <summary>Duplicates and overlaps, islands to hatch, unused names of several kinds, one nested in another.</summary>
        private static DxfDatabase Room()
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < 60; i++)
            {
                database.ModelSpace.AppendEntity(Line(0, i % 12, 10, i % 12));
                database.ModelSpace.AppendEntity(Line(20 + i % 7, 40, 40 + i % 7, 40));
                database.ModelSpace.AppendEntity(
                    new DxfCircle(new GeoPoint3(60 + i % 5, 60, 0), new GeoVector3(0, 0, 1), 2)
                );
            }

            database.ModelSpace.AppendEntity(Square(100, 0, 100));

            for (int i = 0; i < 6; i++)
            {
                database.ModelSpace.AppendEntity(Square(110 + i * 12, 40, 8));
            }

            for (int i = 0; i < 8; i++)
            {
                database.LayerTable.Add(new DxfLayerTableRecord { Name = "UNUSED" + i });
            }

            var inner = new DxfBlockTableRecord { Name = "INNER" };
            database.BlockTable.Add(inner);
            inner.AppendEntity(Line(0, 0, 1, 1));
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            database.BlockTable.Add(outer);
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), inner));
            return database;
        }

        /// <summary>A drawing AUDIT has to fix: a number that is not one and a block that inserts itself.</summary>
        private static DxfDatabase Damaged()
        {
            DxfDatabase database = TestDrawings.Drawing(
                null,
                TestDrawings.Block("SELF", TestDrawings.Line(0, 0, 123.456, 3), TestDrawings.Insert("SELF", 20, 0)),
                TestDrawings.Insert("SELF", 0, 200)
            );

            for (int i = 0; i < 30; i++)
            {
                database.ModelSpace.AppendEntity(Line(0, i, 10, i));
            }

            return DxfDatabase.Parse(database.ToText().Replace("123.456", "NaN"));
        }

        private static DxfDatabase Big()
        {
            DxfDatabase database = Room();

            for (int i = 0; i < 20000; i++)
            {
                database.ModelSpace.AppendEntity(Line(0, 300 + i, 10, 300 + i));
            }

            return database;
        }

        // The inputs one at a time, none more once the work was stopped: an Enter left over would repeat a command.
        private static bool Feed(CadCommandSession session, Case work, Func<bool> stopped)
        {
            foreach (object input in work.Inputs(session.Document))
            {
                Run(session, input);

                if (stopped())
                {
                    return true;
                }
            }

            return false;
        }

        private sealed class Case
        {
            internal Func<DxfDatabase> Make;
            internal Func<CadDocument, object[]> Inputs;
        }

        private static Case Of(string name)
        {
            switch (name)
            {
                case "OVERKILL":
                    return new Case
                    {
                        Make = Room,
                        Inputs = d =>
                            new object[]
                            {
                                "-OVERKILL",
                                d.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray(),
                                Enter,
                                "D",
                            },
                    };
                case "PURGE":
                    return new Case { Make = Room, Inputs = d => new object[] { "-PURGE", "A", "*", "N" } };
                case "AUDIT":
                    return new Case { Make = Damaged, Inputs = d => new object[] { "AUDIT", "Y" } };
                case "HATCH":
                    return new Case { Make = Room, Inputs = d => new object[] { "HATCH", P(105, 20), Enter } };
                case "-HATCH":
                    return new Case { Make = Room, Inputs = d => new object[] { "-HATCH", P(105, 20), Enter } };
                case "-BOUNDARY":
                    return new Case { Make = Room, Inputs = d => new object[] { "-BOUNDARY", P(105, 20), Enter } };
                case "REGEN":
                    return new Case { Make = Big, Inputs = d => new object[] { "REGEN" } };
                default:
                    throw new ArgumentException(name);
            }
        }

        private static CadCommandSession Heard(CadDocument doc, Func<int, bool> escape)
        {
            CadCommandSession session = Session(doc);
            int now = 0;
            int asked = 0;
            session.Progress.Clock = () => now += 100;
            session.Progress.CancelPoll = () => escape(++asked);
            return session;
        }

        // The drawing as it is written to a file: ToText gives the same text twice running.
        private static string Text(CadDocument doc) => doc.Database.ToText();

        private static string[] Shapes(CadDocument doc) =>
            doc.GetDisplay(doc.ModelSpace).Items.Select(i => i.GetType().Name).ToArray();

        [Theory]
        [InlineData("OVERKILL")]
        [InlineData("PURGE")]
        [InlineData("AUDIT")]
        [InlineData("HATCH")]
        [InlineData("-HATCH")]
        [InlineData("-BOUNDARY")]
        [InlineData("REGEN")]
        public void StoppedAtAnyMoment_TheDrawingIsAsBefore(string name)
        {
            Case work = Of(name);

            // How many times the whole work asks whether Esc went down.
            int all = 0;
            var counted = CadDocument.From(work.Make(), "stop.dxf");
            CadCommandSession whole = Heard(counted, n =>
            {
                all = n;
                return false;
            });
            Feed(whole, work, () => false);
            Assert.True(all > 0, name + " never asked.");

            var random = new Random(7);
            var moments = new SortedSet<int> { 1, all };

            while (moments.Count < Math.Min(Moments, all))
            {
                moments.Add(random.Next(1, all + 1));
            }

            var faults = new List<string>();
            int stopped = 0;

            foreach (int moment in moments)
            {
                var doc = CadDocument.From(work.Make(), "stop.dxf");
                CadProgressMeter heard = null;
                CadCommandSession session = null;
                session = Heard(doc, n =>
                {
                    if (n != moment)
                    {
                        return false;
                    }

                    heard = session.Progress.Shown;
                    return true;
                });

                // A step to undo, one undone to redo, and a selection.
                Run(session, "LINE", P(-50, -50), P(-40, -50), Enter);
                Run(session, "LINE", P(-50, -60), P(-40, -60), Enter);
                Assert.True(doc.Undo());
                string picked = doc.ModelSpace.Block.First(e => !e.IsErased).Handle;
                doc.Selection.Add(new[] { picked });

                string before = Text(doc);
                string[] shapes = Shapes(doc);
                string undo = doc.NextUndo?.Name;
                string redo = doc.NextRedo?.Name;
                int lines = session.History.Count;

                if (!Feed(session, work, () => heard != null && heard.IsCancelRequested))
                {
                    continue;
                }

                stopped++;
                var wrong = new List<string>();

                if (!session.History.Skip(lines).Contains("*Cancel*"))
                {
                    wrong.Add("no *Cancel*: " + string.Join("|", session.History.Skip(lines)));
                }

                if (session.IsRunning)
                {
                    wrong.Add("running");
                }

                if (session.Progress.IsBusy || CadProgressMeter.Current != null)
                {
                    wrong.Add("meter left");
                }

                if (Text(doc) != before)
                {
                    wrong.Add("text");
                }

                if (!Shapes(doc).SequenceEqual(shapes))
                {
                    wrong.Add("display");
                }

                // A stopped work is no step, and what U took back is still there to redo.
                if (doc.NextUndo?.Name != undo)
                {
                    wrong.Add("undo " + undo + " -> " + doc.NextUndo?.Name);
                }

                if (doc.NextRedo?.Name != redo)
                {
                    wrong.Add("redo " + redo + " -> " + doc.NextRedo?.Name);
                }

                if (!doc.Selection.Contains(picked))
                {
                    wrong.Add("selection");
                }

                if (doc.IsInGroup)
                {
                    wrong.Add("group open");
                }

                Run(session, "LINE", P(-50, -70), P(-40, -70), Enter);

                if (session.IsRunning || !doc.Undo() || Text(doc) == null)
                {
                    wrong.Add("next command");
                }

                if (wrong.Count > 0)
                {
                    faults.Add(moment + "/" + all + ": " + string.Join(", ", wrong));
                }
            }

            Assert.True(stopped > 0, name + " was never stopped.");
            Assert.True(
                faults.Count == 0,
                name + ": " + faults.Count + " of " + stopped + " stops: " + string.Join("; ", faults.Take(12))
            );
        }

        [Theory]
        [InlineData("(progn (command \"-PURGE\" \"A\" \"*\" \"N\") (command \"LINE\" '(0 0) '(1 1) \"\"))")]
        [InlineData("(progn (command \"-OVERKILL\" (ssget \"X\") \"\" \"D\") (command \"LINE\" '(0 0) '(1 1) \"\"))")]
        public void ARoutineWhoseWorkIsStopped_EndsThere_AsEscEndsARoutine(string routine)
        {
            var doc = CadDocument.From(Room(), "stop.dxf");
            CadProgressMeter heard = null;
            CadCommandSession session = null;
            int asked = 0;
            session = Heard(doc, n =>
            {
                CadProgressMeter shown = session.Progress.Shown;

                // Late in the work: a pass of PURGE already made, or OVERKILL's edit under way.
                if (heard != null || shown == null || ++asked < 20)
                {
                    return false;
                }

                heard = shown;
                return true;
            });
            string before = Text(doc);

            Run(session, routine);

            Assert.NotNull(heard);
            Assert.False(session.IsRunning);
            Assert.False(session.IsLispWaiting);
            Assert.True(before == Text(doc), string.Join(" | ", session.History));
        }

        // Esc goes down once the work has a step of its own to take back: PURGE after its first pass, OVERKILL while it erases.
        private static CadCommandSession StoppedLate(CadDocument doc, Func<bool> late)
        {
            CadCommandSession session = null;
            bool done = false;
            session = Heard(doc, n =>
            {
                if (done || session.Progress.Shown == null || !late())
                {
                    return false;
                }

                done = true;
                return true;
            });
            return session;
        }

        [Theory]
        [InlineData("-PURGE")]
        [InlineData("-OVERKILL")]
        [InlineData("AUDIT")]
        public void StoppedPartWay_SaysCancelOnce_KeepsWhatOopsBringsBack_AndRepeatsNothing(string command)
        {
            var doc = CadDocument.From(command == "AUDIT" ? Damaged() : Room(), "stop.dxf");
            int objects = 0;
            int layers = doc.Database.LayerTable.Count();
            bool armed = false;
            CadCommandSession session = StoppedLate(doc, () => armed
                && (
                    command == "-PURGE" ? doc.Database.LayerTable.Count() < layers
                    : command == "-OVERKILL" ? doc.ModelSpace.Block.Count(e => !e.IsErased) < objects
                    : true
                ));
            string first = doc.ModelSpace.Block.First(e => !e.IsErased).Handle;
            Run(session, "ERASE", new[] { first }, Enter);
            objects = doc.ModelSpace.Block.Count(e => !e.IsErased);
            armed = true;
            int lines = session.History.Count;

            if (command == "-PURGE")
            {
                Run(session, "-PURGE", "A", "*", "N");
            }
            else if (command == "-OVERKILL")
            {
                Run(
                    session,
                    "-OVERKILL",
                    doc.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray(),
                    Enter,
                    "D"
                );
            }
            else
            {
                // At the first moment after the read: the fix.
                int asked = 0;
                session.Progress.CancelPoll = () => ++asked == 2;
                Run(session, "AUDIT", "Y");
            }

            Assert.Equal(1, session.History.Skip(lines).Count(l => l.EndsWith("*Cancel*", StringComparison.Ordinal)));
            Assert.Equal(CadCommandOutcome.Cancelled, session.LastOutcome);
            Run(session, "OOPS");
            Assert.Equal(objects + 1, doc.ModelSpace.Block.Count(e => !e.IsErased));
        }

        [Fact]
        public void AScriptWhoseWorkIsStopped_EndsThere_AsEscEndsAScript()
        {
            var doc = CadDocument.From(Room(), "stop.dxf");
            CadCommandSession session = Heard(doc, n => n == 1);
            int before = doc.ModelSpace.Block.Count(e => !e.IsErased);
            string script = Path.Combine(Path.GetTempPath(), "uid-" + Guid.NewGuid().ToString("N") + ".scr");
            File.WriteAllText(script, "-PURGE A * N\nLINE 0,0 1,1 \n");

            try
            {
                Run(session, "SCRIPT", script);
            }
            finally
            {
                File.Delete(script);
            }

            Assert.Contains("*Cancel*", session.History);
            Assert.Equal(before, doc.ModelSpace.Block.Count(e => !e.IsErased));
        }

        // Each work run by a routine and by a script, and stopped by the panel's button as by Esc: no step, the redo there,
        // the reactors told of a command cancelled; then U, REDO and the command again.
        [Theory]
        [InlineData("-PURGE \"A\" \"*\" \"N\"", "lisp")]
        [InlineData("-PURGE \"A\" \"*\" \"N\"", "script")]
        [InlineData("-PURGE \"A\" \"*\" \"N\"", "button")]
        [InlineData("AUDIT \"Y\"", "lisp")]
        [InlineData("AUDIT \"Y\"", "script")]
        [InlineData("AUDIT \"Y\"", "button")]
        [InlineData("-OVERKILL \"ALL\" \"\" \"D\"", "lisp")]
        [InlineData("-OVERKILL \"ALL\" \"\" \"D\"", "script")]
        [InlineData("-OVERKILL \"ALL\" \"\" \"D\"", "button")]
        [InlineData("-HATCH \"105,20\" \"\"", "lisp")]
        [InlineData("-HATCH \"105,20\" \"\"", "script")]
        [InlineData("-HATCH \"105,20\" \"\"", "button")]
        [InlineData("-BOUNDARY \"105,20\" \"\"", "lisp")]
        [InlineData("-BOUNDARY \"105,20\" \"\"", "script")]
        [InlineData("-BOUNDARY \"105,20\" \"\"", "button")]
        [InlineData("REGEN", "lisp")]
        [InlineData("REGEN", "script")]
        [InlineData("REGEN", "button")]
        public void StoppedHoweverItWasRun_TheUndoAndTheRedoAreAsBefore(string command, string how)
        {
            string name = command.Split(' ')[0];
            var doc = CadDocument.From(
                name == "AUDIT" ? Damaged()
                    : name == "REGEN" ? Big()
                    : Room(),
                "stop.dxf"
            );
            CadCommandSession session = Session(doc);
            string told = "(= (car a) \"" + name + "\")";
            session.Feed(
                "(progn (vl-load-com) (setq ended 0 cancelled 0) (defun e (r a) (if "
                    + told
                    + " (setq ended (1+ ended)))) (defun c (r a) (if "
                    + told
                    + " (setq cancelled (1+ cancelled)))) (vlr-command-reactor nil '((:vlr-commandEnded . e) (:vlr-commandCancelled . c))) (princ))"
            );
            Run(session, "LINE", P(-50, -50), P(-40, -50), Enter);
            Run(session, "LINE", P(-50, -60), P(-40, -60), Enter);
            Assert.True(doc.Undo());
            string before = Text(doc);
            CadUndoStep undo = doc.NextUndo;
            string redo = doc.NextRedo.Name;
            int now = 0;
            bool stop = true;
            session.Progress.Clock = () => now += 100;
            session.Progress.CancelPoll = () =>
            {
                CadProgressMeter shown = session.Progress.Shown;

                if (!stop || shown == null)
                {
                    return false;
                }

                if (how == "button")
                {
                    shown.Cancel();
                    return false;
                }

                return true;
            };
            string[] parts = command.Split(' ').Select(p => p.Trim('"')).ToArray();

            if (how == "lisp")
            {
                session.Feed("(command \"" + parts[0] + "\" " + string.Join(" ", command.Split(' ').Skip(1)) + ")");
            }
            else if (how == "script")
            {
                string script = Path.Combine(Path.GetTempPath(), "uid-" + Guid.NewGuid().ToString("N") + ".scr");
                File.WriteAllText(script, string.Join("\n", parts) + "\n");

                try
                {
                    Run(session, "SCRIPT", script);
                }
                finally
                {
                    File.Delete(script);
                }
            }
            else
            {
                Run(session, parts[0]);

                foreach (string part in parts.Skip(1))
                {
                    session.Feed(part);

                    if (session.History.Contains("*Cancel*"))
                    {
                        break;
                    }
                }
            }

            stop = false;
            string said = string.Join(" | ", session.History);
            Assert.True(session.History.Any(l => l.EndsWith("*Cancel*", StringComparison.Ordinal)), said);
            Assert.False(session.IsRunning);
            Assert.True(before == Text(doc), said);
            if (how == "script")
            {
                // SCRIPT is a command of its own, with its empty step; the work stopped in it is none.
                Assert.Equal("SCRIPT", doc.NextUndo.Name);
                Assert.Empty(doc.NextUndo.Records);
                Assert.True(doc.Undo());
                Assert.True(ReferenceEquals(undo, doc.NextUndo), "undo " + doc.NextUndo?.Name + ": " + said);
            }
            else
            {
                Assert.True(ReferenceEquals(undo, doc.NextUndo), "undo " + doc.NextUndo?.Name + ": " + said);
                Assert.Equal(redo, doc.NextRedo?.Name);
                Assert.True(doc.Redo());
                Assert.True(doc.Undo());
            }
            Assert.Equal("(1 0)", Printed(session, "(list cancelled ended)"));

            // The command again, whole, and it can be taken back and put again.
            string start = Text(doc);
            session.Feed(
                command == "REGEN"
                    ? "REGEN"
                    : "(command \"" + parts[0] + "\" " + string.Join(" ", command.Split(' ').Skip(1)) + ")"
            );
            Assert.False(session.IsRunning);
            Assert.Equal("(1 1)", Printed(session, "(list cancelled ended)"));
            Run(session, "U");
            Run(session, "REDO");
            Assert.False(session.IsRunning);
            Assert.True(start.Length > 0);
        }

        private static string Printed(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed("(progn (princ \"\\n#V \") (prin1 " + form + ") (princ))");
            return session.History.Skip(before).Last(l => l.StartsWith("#V ", StringComparison.Ordinal)).Substring(3);
        }

        [Fact]
        public void ARegenerationThatIsNotRegen_IsNotStopped()
        {
            var doc = CadDocument.From(Big(), "stop.dxf");
            CadCommandSession session = Heard(doc, n => true);

            // VIEWRES regenerates, and so do Options and a plugin's Editor.Regen, which have no command to cancel.
            Run(session, "VIEWRES", "Y", "200");

            Assert.DoesNotContain("*Cancel*", session.History);
            Assert.False(session.IsRunning);
        }
    }
}
