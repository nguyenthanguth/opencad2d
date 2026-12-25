using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A LEADER tied to an object (its DIMASSOC, as AutoCAD 2021's QLEADER ties one) pasted, edited and copied with and
    /// without that object: AutoCAD 2021's answers, each read from its DIMASSOC in its console, of a line from (0, 0) to
    /// (100, 0) and a leader from its start to (20, 20) with a note.
    /// </summary>
    public class LeaderTiesTests
    {
        // A line 100 long from (0, 0) and a LEADER from its start, tied there.
        [Fact]
        public void ALeaderPastedWithItsLine_IsTiedToThePastedLineWhereItNowStands()
        {
            var db = new DxfDatabase("AC1032");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            db.ModelSpace.AppendEntity(line);
            var leader = new DxfLeader();
            leader.AppendVertex(line.StartPoint);
            leader.AppendVertex(new GeoPoint3(30, 40, 0));
            db.ModelSpace.AppendEntity(leader);
            // The library ties a leader only for its own readers.
            typeof(DxfDimension)
                .GetMethod("Tie", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(
                    null,
                    new object[]
                    {
                        leader,
                        new List<DxfOsnapPointRef>
                        {
                            new DxfOsnapPointRef(
                                0,
                                DxfOsnapType.StartPoint,
                                line.Handle,
                                0,
                                0.0,
                                line.StartPoint,
                                null
                            ),
                        },
                    }
                );
            CadDocument document = CadDocument.From(db, "led.dxf");
            CadCommandSession session = Session(document);
            session.Clipboard = new CadMemoryClipboard();

            Run(session, "COPYCLIP", new[] { line.Handle, leader.Handle }, Enter);
            Run(session, "PASTECLIP", P(0, 500));

            DxfLine pasted = Assert.Single(db.ModelSpace.OfType<DxfLine>(), l => l.Handle != line.Handle);
            DxfLeader led = Assert.Single(db.ModelSpace.OfType<DxfLeader>(), l => l.Handle != leader.Handle);
            var assoc = (DxfDimAssoc)
                typeof(DxfDimension)
                    .GetMethod("AssocOf", BindingFlags.NonPublic | BindingFlags.Static)
                    .Invoke(null, new object[] { led });
            DxfOsnapPointRef reference = Assert.Single(assoc.PointReferences);
            Assert.Equal(pasted.Handle, reference.ObjectHandle);
            Assert.Equal(led.VertexAt(0).Y, reference.Point.Y, 6);
            Assert.Equal(pasted.StartPoint.Y, reference.Point.Y, 6);
        }

        private static List<KeyValuePair<DxfLeader, DxfDimAssoc>> Leaders(DxfDatabase db) =>
            db
                .ModelSpace.OfType<DxfLeader>()
                .OrderBy(l => Convert.ToInt64(l.Handle, 16))
                .Select(l => new KeyValuePair<DxfLeader, DxfDimAssoc>(
                    l,
                    (DxfDimAssoc)
                        typeof(DxfDimension)
                            .GetMethod("AssocOf", BindingFlags.NonPublic | BindingFlags.Static)
                            .Invoke(null, new object[] { l })
                ))
                .ToList();

        private static CadDocument Tied(out DxfDatabase db, out string line, out string leader, out string note)
        {
            db = new DxfDatabase("AC1032");
            var drawn = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            db.ModelSpace.AppendEntity(drawn);
            var words = new DxfMText
            {
                Location = new GeoPoint3(20.7, 20, 0),
                TextHeight = 2.5,
                Contents = "A",
            };
            db.ModelSpace.AppendEntity(words);
            var led = new DxfLeader();
            led.AppendVertex(drawn.StartPoint);
            led.AppendVertex(new GeoPoint3(20, 20, 0));
            db.ModelSpace.AppendEntity(led);
            led.Annotation = words;
            typeof(DxfDimension)
                .GetMethod("Tie", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(
                    null,
                    new object[]
                    {
                        led,
                        new List<DxfOsnapPointRef>
                        {
                            new DxfOsnapPointRef(
                                0,
                                DxfOsnapType.StartPoint,
                                drawn.Handle,
                                0,
                                0.0,
                                drawn.StartPoint,
                                null
                            ),
                        },
                    }
                );
            line = drawn.Handle;
            leader = led.Handle;
            note = words.Handle;
            return CadDocument.From(db, "led.dxf");
        }

        /// <summary>Each leader of the drawing: its arrow, and the start of the line it is tied to ("untied").</summary>
        private static string State(DxfDatabase db) =>
            string.Join(
                "; ",
                Leaders(db)
                    .Select(pair =>
                    {
                        string At(GeoPoint3 p) =>
                            string.Format(CultureInfo.InvariantCulture, "({0:0.##}, {1:0.##})", p.X, p.Y);
                        string text = At(pair.Key.FirstVertex);

                        if (pair.Value == null)
                        {
                            return text + " untied";
                        }

                        DxfOsnapPointRef reference = pair.Value.PointReferences[0];
                        DxfLine on = db.ModelSpace.OfType<DxfLine>().Single(l => l.Handle == reference.ObjectHandle);
                        return text + " on " + At(on.StartPoint);
                    })
            );

        // The point the DIMASSOC keeps is left where it was by AutoCAD itself, so the object it names is what is read.
        [Theory]
        [InlineData("MOVE line", "(0, -10) on (0, -10)")]
        [InlineData("MOVE both", "(0, -10) on (0, -10)")]
        [InlineData("MOVE leader", "(0, -10) untied")]
        [InlineData("STRETCH start", "(0, 30) on (0, 30)")]
        [InlineData("SCALE line", "(-50, 0) on (-50, 0)")]
        [InlineData("ERASE line", "(0, 0) untied")]
        [InlineData("COPY both", "(0, 0) on (0, 0); (0, -50) on (0, -50)")]
        [InlineData("COPY leader", "(0, 0) on (0, 0); (0, -50) untied")]
        [InlineData("MIRROR both", "(0, 0) on (0, 0); (0, -100) on (0, -100)")]
        [InlineData("MIRROR leader", "(0, 0) on (0, 0); (0, -100) untied")]
        [InlineData("MIRROR erasing", "(0, -100) on (0, -100)")]
        [InlineData("ROTATE Copy both", "(0, 0) on (0, 0); (-50, -50) on (-50, -50)")]
        [InlineData("ROTATE Copy leader", "(0, 0) on (0, 0); (-50, -50) untied")]
        [InlineData("ARRAY both", "(0, 0) on (0, 0); (0, 50) on (0, 50)")]
        [InlineData("INSERT *", "(0, -50) on (0, -50)")]
        [InlineData("EXPLODE", "(0, -50) on (0, -50)")]
        public void ALeaderEditedOrCopiedIsTiedAsAutoCadTiesIt(string command, string expected)
        {
            CadDocument document = Tied(out DxfDatabase db, out string line, out string leader, out string note);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            string[] all = { line, leader, note };
            string[] alone = { leader, note };

            switch (command)
            {
                case "MOVE line":
                    Run(session, "MOVE", new[] { line }, Enter, P(0, 0), P(0, -10));
                    break;
                case "MOVE both":
                    Run(session, "MOVE", all, Enter, P(0, 0), P(0, -10));
                    break;
                case "MOVE leader":
                    Run(session, "MOVE", alone, Enter, P(0, 0), P(0, -10));
                    break;
                case "STRETCH start":
                    Run(session, "STRETCH", "C", P(-5, -5), P(5, 5), Enter, P(0, 0), P(0, 30));
                    break;
                case "SCALE line":
                    Run(session, "SCALE", new[] { line }, Enter, P(50, 0), "2");
                    break;
                case "ERASE line":
                    Run(session, "ERASE", new[] { line }, Enter);
                    break;
                case "COPY both":
                    Run(session, "COPY", all, Enter, P(0, 0), P(0, -50), Enter);
                    break;
                case "COPY leader":
                    Run(session, "COPY", alone, Enter, P(0, 0), P(0, -50), Enter);
                    break;
                case "MIRROR both":
                    Run(session, "MIRROR", all, Enter, P(0, -50), P(100, -50), "No");
                    break;
                case "MIRROR leader":
                    Run(session, "MIRROR", alone, Enter, P(0, -50), P(100, -50), "No");
                    break;
                case "MIRROR erasing":
                    Run(session, "MIRROR", all, Enter, P(0, -50), P(100, -50), "Yes");
                    break;
                case "ROTATE Copy both":
                    Run(session, "ROTATE", all, Enter, P(0, -50), "C", "90");
                    break;
                case "ROTATE Copy leader":
                    Run(session, "ROTATE", alone, Enter, P(0, -50), "C", "90");
                    break;
                case "ARRAY both":
                    Run(session, "-ARRAY", all, Enter, "R", "2", "1", "50");
                    break;
                default:
                    Run(session, "-BLOCK", "B", P(0, 0), all, Enter);

                    if (command == "INSERT *")
                    {
                        Run(session, "-INSERT", "*B", P(0, -50), "1", "0");
                        break;
                    }

                    Run(session, "-INSERT", "B", P(0, -50), "1", "1", "0");
                    string insert = db.ModelSpace.OfType<DxfBlockReference>().Single().Handle;
                    Run(session, "EXPLODE", new[] { insert }, Enter);
                    break;
            }

            Assert.False(session.IsRunning, string.Join("\n", session.History));
            Assert.Equal(expected, State(document.Database));
            Run(session, "UNDO", "1");

            if (command != "INSERT *" && command != "EXPLODE")
            {
                Assert.True(
                    State(document.Database) == "(0, 0) on (0, 0)",
                    State(document.Database) + "\n" + string.Join("\n", session.History)
                );
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ALeaderOfAReferenceEditedInPlaceStaysTied(bool moveLine)
        {
            CadDocument document = Tied(out DxfDatabase db, out string line, out string leader, out string note);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-BLOCK", "B", P(0, 0), new[] { line, leader, note }, Enter);
            Run(session, "-INSERT", "B", P(0, -50), "1", "1", "0");
            Run(session, "-REFEDIT", P(50, -50), "O", "A");
            Assert.NotNull(document.RefEdit);
            Assert.Equal("(0, -50) on (0, -50)", State(document.Database));

            if (moveLine)
            {
                string working = document.ModelSpace.Block.OfType<DxfLine>().Single(l => !l.IsErased).Handle;
                Run(session, "MOVE", new[] { working }, Enter, P(0, 0), P(0, -10));
                Assert.Equal("(0, -60) on (0, -60)", State(document.Database));
            }

            Run(session, "REFCLOSE", "S");
            Run(
                session,
                "EXPLODE",
                new[] { document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle },
                Enter
            );

            Assert.False(session.IsRunning, string.Join("\n", session.History));
            string expected = moveLine ? "(0, -60) on (0, -60)" : "(0, -50) on (0, -50)";
            Assert.Equal(expected, State(document.Database));
        }

        private static void TieTo(DxfLeader leader, DxfEntity entity, DxfOsnapType snap, double near, GeoPoint3 at) =>
            typeof(DxfDimension)
                .GetMethod("Tie", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(
                    null,
                    new object[]
                    {
                        leader,
                        new List<DxfOsnapPointRef> { new DxfOsnapPointRef(0, snap, entity.Handle, 0, near, at, null) },
                    }
                );

        // AutoCAD 2021 writes "Dimension disassociated." once for each leader the erased object unties.
        [Fact]
        public void AnErasedObjectSaysSoOnceForEachLeaderItUnties()
        {
            CadDocument document = Tied(out DxfDatabase db, out string line, out _, out _);
            var second = new DxfLeader();
            second.AppendVertex(new GeoPoint3(100, 0, 0));
            second.AppendVertex(new GeoPoint3(120, 20, 0));
            db.ModelSpace.AppendEntity(second);
            var drawn = (DxfLine)document.FindEntity(line);
            TieTo(second, drawn, DxfOsnapType.Endpoint, 1.0, drawn.EndPoint);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "ERASE", new[] { line }, Enter);

            Assert.All(Leaders(db), pair => Assert.Null(pair.Value));
            Assert.Equal(2, session.History.Count(said => said == "Dimension disassociated."));
        }

        // STRETCH takes the arrow, tied to the middle of the line, and only the start of the line: AutoCAD 2021 puts the
        // arrow back on the middle, (50, -5), and keeps the tie.
        [Fact]
        public void AnArrowStretchedOffItsObjectWithTheObjectGoesBackToIt()
        {
            var db = new DxfDatabase("AC1032");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            db.ModelSpace.AppendEntity(line);
            var leader = new DxfLeader();
            leader.AppendVertex(new GeoPoint3(50, 0, 0));
            leader.AppendVertex(new GeoPoint3(20, 20, 0));
            db.ModelSpace.AppendEntity(leader);
            TieTo(leader, line, DxfOsnapType.Midpoint, 0.5, new GeoPoint3(50, 0, 0));
            CadDocument document = CadDocument.From(db, "led.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "STRETCH", "C", P(-10, -10), P(60, 10), Enter, P(0, 0), P(0, -10));

            Assert.Equal(50, leader.FirstVertex.X, 6);
            Assert.Equal(-5, leader.FirstVertex.Y, 6);
            Assert.NotNull(Assert.Single(Leaders(db)).Value);
        }

        // A circle of radius 50 and a leader tied to its quadrant at (50, 0), both edited together: AutoCAD 2021 puts the
        // arrow back on the quadrant to the right of the centre.
        [Theory]
        [InlineData("ROTATE", 50, 0)]
        [InlineData("SCALE", 90, 0)]
        [InlineData("MIRROR", 60, 0)]
        public void AnArrowOnAQuadrantStaysOnThatQuadrantWhenBothAreTurned(string command, double x, double y)
        {
            var db = new DxfDatabase("AC1032");
            var circle = new DxfCircle { Center = new GeoPoint3(0, 0, 0), Radius = 50 };
            db.ModelSpace.AppendEntity(circle);
            var leader = new DxfLeader();
            leader.AppendVertex(new GeoPoint3(50, 0, 0));
            leader.AppendVertex(new GeoPoint3(80, 20, 0));
            db.ModelSpace.AppendEntity(leader);
            TieTo(leader, circle, DxfOsnapType.Quadrant, 0.0, new GeoPoint3(50, 0, 0));
            CadDocument document = CadDocument.From(db, "led.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            string[] both = { circle.Handle, leader.Handle };

            switch (command)
            {
                case "ROTATE":
                    Run(session, command, both, Enter, P(0, 0), "45");
                    break;
                case "SCALE":
                    Run(session, command, both, Enter, P(10, 0), "2");
                    break;
                default:
                    Run(session, command, both, Enter, P(5, 0), P(5, 10), "Yes");
                    break;
            }

            Assert.False(session.IsRunning, string.Join("\n", session.History));
            Assert.Equal(x, leader.FirstVertex.X, 6);
            Assert.Equal(y, leader.FirstVertex.Y, 6);
            Assert.NotNull(Assert.Single(Leaders(db)).Value);
        }

        [Fact]
        public void ADimensionExplodedWithItsLineIsTiedToTheExplodedLine()
        {
            CadDocument document = EditingDrawings.TiedDimension(out string[] handles);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-BLOCK", "B", P(0, 0), handles, Enter);
            Run(session, "-INSERT", "*B", P(0, -50), "1", "0");

            DxfLine drawn = Assert.Single(document.ModelSpace.Block.OfType<DxfLine>(), l => !l.IsErased);
            DxfDimension dimension = Assert.Single(document.ModelSpace.Block.OfType<DxfDimension>(), d => !d.IsErased);
            Assert.NotNull(dimension.DimAssoc);
            Assert.All(dimension.DimAssoc.PointReferences, r => Assert.Equal(drawn.Handle, r.ObjectHandle));
            Assert.Equal(2, dimension.DimAssoc.PointReferences.Count);
        }
    }
}
