using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A constraint solve of many constraints is a long work: the panel shows it and Esc stops it, the drawing, its undo and
    /// its redo left as they were.
    /// </summary>
    public sealed class ConstraintSolveStopTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        // Lines level and upright in turns, joined end to start, the first one fixed, and a length asked of the third.
        private static (CadDocument, CadCommandSession, List<DxfLine>) Chain(int count)
        {
            CadDocument document = Blank();
            DxfDatabase database = document.Database;
            var lines = new List<DxfLine>();
            var set = new CadConstraintSet();
            var shapes = new Dictionary<string, CadShape>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < count; i++)
            {
                double x = 10.0 * ((i + 1) / 2);
                double y = 10.0 * (i / 2);
                var line =
                    i % 2 == 0
                        ? new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 10, y, 0))
                        : new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x, y + 10, 0));
                database.ModelSpace.AppendEntity(line);
                lines.Add(line);
                shapes[line.Handle] = CadConstraintShapes.Of(line);
                set.Geometric.Add(
                    new CadGeoConstraint(
                        i % 2 == 0 ? CadGeoKind.Horizontal : CadGeoKind.Vertical,
                        new[] { new CadRef(line.Handle, -1, CadPart.Whole) }
                    )
                );

                if (i > 0)
                {
                    set.Geometric.Add(
                        new CadGeoConstraint(
                            CadGeoKind.Coincident,
                            new[]
                            {
                                new CadRef(lines[i - 1].Handle, -1, CadPart.End),
                                new CadRef(line.Handle, -1, CadPart.Start),
                            }
                        )
                    );
                }
            }

            var byHandle = lines.ToDictionary(l => l.Handle, l => (DxfEntity)l, StringComparer.OrdinalIgnoreCase);
            CadConstraintStore.Write(database, database.ModelSpace, set, shapes, h =>
                byHandle.TryGetValue(h, out DxfEntity e) ? e : null
            );
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.PickAperture = 1.0;
            Run(session, "GCFIX", "Object", new[] { lines[0].Handle });
            Run(session, "DCALIGNED", "Object", P(15, 10), P(15, 14), Enter);
            return (document, session, lines);
        }

        private static void Do(string work, CadDocument document, CadCommandSession session, List<DxfLine> lines)
        {
            switch (work)
            {
                case "MOVE":
                    Run(session, "MOVE", new[] { lines[20].Handle }, Enter, P(0, 0), P(3, 4));
                    break;
                case "STRETCH":
                    Run(session, "STRETCH", P(115, 125), P(95, 95), Enter, P(0, 0), P(3, 4));
                    break;
                case "GRIP":
                    CadGrips.Drag(document, lines[21].Handle, 1, P(117, 108));
                    break;
                case "-PARAMETERS":
                    Run(session, "-PARAMETERS", "Edit", "d1", "25");
                    break;
                case "ENTMOD":
                    session.Feed(
                        "(progn (setq d (entget (handent \""
                            + lines[21].Handle
                            + "\"))) (entmod (subst (list 11 117.0 108.0 0.0) (assoc 11 d) d))"
                            + " (command \"_.LINE\" \"0,-90\" \"1,-90\" \"\") (princ))"
                    );
                    break;
                case "VALUE":
                    CadParameters.Edit(document, "d1", "25");
                    break;
                case "GRIPEDIT":
                    session.StartGripEdit(new[] { new KeyValuePair<string, int>(lines[21].Handle, 1) });
                    Run(session, P(117, 108));
                    break;
                case "MIRROR":
                    Run(session, "MIRROR", new[] { lines[20].Handle }, Enter, P(200, 0), P(200, 10), "Y");
                    break;
                case "ROTATE":
                    Run(session, "ROTATE", new[] { lines[20].Handle }, Enter, P(100, 100), "30");
                    break;
                case "GCEQUAL":
                    Run(session, "GCEQUAL", P(5, 0), P(35, 30));
                    break;
                case "DCALIGNED":
                    Run(session, "DCALIGNED", "Object", P(35, 30), P(35, 34), "18");
                    break;
            }
        }

        [Theory]
        [InlineData("MOVE")]
        [InlineData("STRETCH")]
        [InlineData("GRIP")]
        [InlineData("-PARAMETERS")]
        [InlineData("VALUE")]
        [InlineData("GRIPEDIT")]
        [InlineData("ENTMOD")]
        [InlineData("MIRROR")]
        [InlineData("ROTATE")]
        [InlineData("GCEQUAL")]
        [InlineData("DCALIGNED")]
        public void EscStopsTheSolve_AndTheDrawingIsAsBefore(string work)
        {
            // How many times the work asks whether Esc went down, and what it does when let alone.
            (CadDocument document, CadCommandSession session, List<DxfLine> lines) = Chain(60);
            int now = 0;
            int all = 0;
            session.Progress.Clock = () => now += 100;
            session.Progress.CancelPoll = () =>
            {
                all++;
                return false;
            };
            string untouched = document.Database.ToText();
            Do(work, document, session, lines);
            Assert.NotEqual(untouched, document.Database.ToText());
            Assert.True(all > 2, work + " asked " + all + " times.");

            // The first and the last question, and every tenth between them.
            foreach (
                int moment in Enumerable
                    .Range(0, 11)
                    .Select(tenth => Math.Max(1, Math.Min(all - 1, all * tenth / 10)))
                    .Distinct()
            )
            {
                (document, session, lines) = Chain(60);
                // A step to undo and one undone to redo.
                Run(session, "LINE", P(-50, -50), P(-40, -50), Enter);
                Run(session, "LINE", P(-50, -60), P(-40, -60), Enter);
                Assert.True(document.Undo());

                CadProgressMeter heard = null;
                int asked = 0;
                now = 0;
                session.Progress.Clock = () => now += 100;
                session.Progress.CancelPoll = () =>
                {
                    if (++asked != moment)
                    {
                        return false;
                    }

                    heard = session.Progress.Shown;
                    return true;
                };
                string before = document.Database.ToText();
                string undo = document.NextUndo?.Name;
                string redo = document.NextRedo?.Name;
                int said = session.History.Count;

                Do(work, document, session, lines);

                Assert.NotNull(heard);
                Assert.Equal("Solving constraints", heard.Label);
                Assert.True(heard.CanCancel);
                Assert.False(session.Progress.IsBusy);
                Assert.Equal(before, document.Database.ToText());
                Assert.Equal(undo, document.NextUndo?.Name);
                Assert.Equal(redo, document.NextRedo?.Name);

                if (work != "GRIP" && work != "VALUE")
                {
                    string cancel = work == "ENTMOD" ? "; error: Function cancelled" : "*Cancel*";
                    Assert.Single(session.History.Skip(said), line => line == cancel);
                    // Esc ends the command, as AutoCAD's does.
                    Assert.False(session.IsRunning);
                }

                Assert.True(document.Redo());
                Assert.True(document.Undo());
                Assert.Equal(before, document.Database.ToText());

                // The next command works.
                session.Progress.CancelPoll = null;
                Do(work, document, session, lines);
                Assert.NotEqual(before, document.Database.ToText());

                // A routine makes a step of its entmod and one of its command.
                do
                {
                    Assert.True(document.Undo());
                } while (document.NextUndo?.Name != undo);

                Assert.Equal(before, document.Database.ToText());
            }
        }

        [Fact]
        public void ASmallSolve_StartsNoMeter()
        {
            (CadDocument document, CadCommandSession session, List<DxfLine> lines) = Chain(12);
            var shown = new List<string>();
            session.Progress.Changed += (s, e) => shown.Add(session.Progress.Shown?.Label);

            Run(session, "MOVE", new[] { lines[5].Handle }, Enter, P(0, 0), P(3, 4));

            Assert.Empty(shown);
        }
    }
}
