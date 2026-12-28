using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A LEADER and its note taken out of a block or written to a file, each as AutoCAD 2021 did it in its console: EXPLODE,
    /// INSERT * and -WBLOCK keep the leader tied to the note that came out with it and make its end again from that note,
    /// under any scale the same along both axes, mirrored, turned or nested; NCOPY and a leader that comes out without its
    /// note are let go, with no hook line.
    /// </summary>
    public sealed class LeaderTiesInBlocksTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c50-" + Guid.NewGuid().ToString("N"));

        public LeaderTiesInBlocksTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            Directory.Delete(_folder, true);
        }

        private static CadCommandSession Start(CadDocument document = null)
        {
            if (document == null)
            {
                DxfDatabase database = CadTemplate.CreateMetric();
                DxfDimStyleTableRecord style = database.DimStyleTable[database.Dimstyle];
                style.Dimasz = database.Dimasz = 2.5;
                style.Dimtxt = database.Dimtxt = 2.5;
                style.Dimgap = database.Dimgap = 0.625;
                style.Dimtad = database.Dimtad = 0;
                style.Dimscale = database.Dimscale = 1.0;
                document = CadDocument.From(database, "leader.dxf");
            }

            CadCommandSession session = Session(document);
            Run(session, "(vl-load-com)");
            return session;
        }

        private static DxfLeader[] Leaders(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfLeader>().Where(l => !l.IsErased).ToArray();

        private static T Only<T>(CadDocument document)
            where T : DxfEntity => document.ModelSpace.Block.OfType<T>().Single(e => !e.IsErased);

        private static string Handle(DxfEntity e) => "(handent \"" + e.Handle + "\")";

        private static string Shown(DxfLeader leader) =>
            string.Join(
                " ",
                Enumerable
                    .Range(0, leader.NumVertices)
                    .Select(leader.VertexAt)
                    .Select(p => FormattableString.Invariant($"({p.X:0.###}, {p.Y:0.###})"))
            );

        // A block of a leader to (20, 20) with its note; "B" with the end and hook moved up 5, off the note.
        private static CadCommandSession Block(string name, CadCommandSession session = null)
        {
            session = session ?? Start();
            Run(session, "LEADER", P(0, 0), P(20, 20), Enter, "ABC", Enter);
            DxfLeader leader = Leaders(session.Document).Single();

            if (name == "B")
            {
                session.Feed(
                    "(progn (setq g (entget "
                        + Handle(leader)
                        + ")) (setq g (subst (list 10 17.5 25.0 0.0) (list 10 17.5 20.0 0.0) g))"
                        + " (entmod (subst (list 10 20.0 25.0 0.0) (list 10 20.0 20.0 0.0) g)) (princ))"
                );
                Assert.Equal("(0, 0) (17.5, 25) (20, 25)", Shown(leader));
            }

            Run(session, "-BLOCK", name, "0,0", "ALL", Enter);
            return session;
        }

        // A block of a leader to a block note, its MARK placed at (25, 20).
        private static CadCommandSession Marked()
        {
            CadCommandSession session = Start();
            Run(session, "CIRCLE", P(0, 0), "2");
            Run(session, "-BLOCK", "MARK", "0,0", "ALL", Enter);
            Run(session, "LEADER", P(0, 0), P(20, 20), Enter, Enter, "Block", "MARK", "25,20", "1", "1", "0");
            Assert.Equal("(0, 0) (20, 20)", Shown(Leaders(session.Document).Single()));
            Run(session, "-BLOCK", "M", "0,0", "ALL", Enter);
            return session;
        }

        private static CadCommandSession Exploded(CadCommandSession session, string name, params string[] placing)
        {
            Run(session, "-INSERT", name, "100,100", placing[0], placing[1], placing[2]);
            Run(session, "EXPLODE", new[] { Only<DxfBlockReference>(session.Document).Handle }, Enter);
            return session;
        }

        private static void AssertTied(CadDocument document, string vertices, double x, double y)
        {
            DxfLeader leader = Leaders(document).Single();
            DxfMText note = Only<DxfMText>(document);
            Assert.Equal(vertices, Shown(leader));
            Assert.Equal(note.Handle, leader.Annotation?.Handle);
            Assert.Contains(leader.Handle, note.GetPersistentReactorIds());
            Assert.Equal(x, note.Location.X, 3);
            Assert.Equal(y, note.Location.Y, 3);
        }

        private static void AssertLetGo(DxfLeader leader, string vertices)
        {
            Assert.Equal(vertices, Shown(leader));
            Assert.Null(leader.Annotation);
            Assert.Equal(DxfAnnotationType.NoAnnotation, leader.AnnoType);
            Assert.False(leader.HasHookLine);
        }

        [Theory]
        [InlineData("A", "1", "1", "0", "(100, 100) (117.5, 120) (120, 120)", 120.625, 120)]
        [InlineData("B", "1", "1", "0", "(100, 100) (117.5, 120) (120, 120)", 120.625, 120)]
        [InlineData("A", "-1", "1", "0", "(100, 100) (82.5, 120) (80, 120)", 79.375, 120)]
        [InlineData("B", "-1", "1", "0", "(100, 100) (82.5, 120) (80, 120)", 79.375, 120)]
        [InlineData("A", "-1", "-1", "0", "(100, 100) (82.5, 80) (80, 80)", 79.375, 80)]
        [InlineData("A", "2", "2", "0", "(100, 100) (138.125, 140) (140.625, 140)", 141.25, 140)]
        [InlineData("B", "2", "2", "0", "(100, 100) (138.125, 140) (140.625, 140)", 141.25, 140)]
        [InlineData("A", "1", "1", "30", "(100, 100) (105.155, 126.071) (107.321, 127.321)", 107.862, 127.633)]
        public void Explode_KeepsTheLeaderOnTheNoteThatCameOut(
            string name,
            string sx,
            string sy,
            string turn,
            string vertices,
            double x,
            double y
        )
        {
            CadCommandSession session = Exploded(Block(name), name, sx, sy, turn);
            AssertTied(session.Document, vertices, x, y);
        }

        [Theory]
        [InlineData("A", "1", "0", "(100, 100) (117.5, 120) (120, 120)", 120.625, 120)]
        [InlineData("B", "1", "0", "(100, 100) (117.5, 120) (120, 120)", 120.625, 120)]
        [InlineData("A", "2", "90", "(100, 100) (60, 138.125) (60, 140.625)", 60, 141.25)]
        public void InsertExploded_KeepsTheLeaderOnItsNote(
            string name,
            string scale,
            string turn,
            string vertices,
            double x,
            double y
        )
        {
            CadCommandSession session = Block(name);
            Run(session, "-INSERT", "*" + name, "100,100", scale, turn);
            AssertTied(session.Document, vertices, x, y);
        }

        [Theory]
        [InlineData("1", "1", "(100, 100) (120, 120)", 125, -5)]
        [InlineData("-1", "1", "(100, 100) (80, 120)", 75, 5)]
        public void Explode_KeepsTheLeaderOnABlockNote(string sx, string sy, string vertices, double at, double offset)
        {
            CadCommandSession session = Exploded(Marked(), "M", sx, sy, "0");
            DxfLeader leader = Leaders(session.Document).Single();
            DxfBlockReference mark = Only<DxfBlockReference>(session.Document);
            Assert.Equal(mark.Handle, leader.Annotation?.Handle);
            Assert.Equal(vertices, Shown(leader));
            Assert.Equal(at, mark.Position.X, 3);
            Assert.Equal(offset, leader.VertexAt(1).X - mark.Position.X, 3);

            // The record gives that offset too: the note moved takes the end with it, as far off.
            Run(session, "MOVE", new[] { mark.Handle }, Enter, P(0, 0), P(0, 10));
            DxfLeader moved = Leaders(session.Document).Single();
            Assert.Equal(offset, moved.VertexAt(1).X - mark.Position.X, 3);
            Assert.Equal(mark.Position.Y, moved.VertexAt(1).Y, 3);
        }

        [Fact]
        public void ExplodingTwiceThroughABlockInABlock_KeepsTheTie()
        {
            CadCommandSession session = Block("A");
            Run(session, "-INSERT", "A", "10,10", "1", "1", "0");
            Run(session, "-BLOCK", "OUT", "0,0", "ALL", Enter);
            Run(session, "-INSERT", "OUT", "0,0", "1", "1", "0");
            Run(session, "EXPLODE", new[] { Only<DxfBlockReference>(session.Document).Handle }, Enter);
            Run(session, "EXPLODE", new[] { Only<DxfBlockReference>(session.Document).Handle }, Enter);
            AssertTied(session.Document, "(10, 10) (27.5, 30) (30, 30)", 30.625, 30);
        }

        [Fact]
        public void Explode_IsUndoneAndRedoneWithTheTie()
        {
            CadCommandSession session = Exploded(Block("B"), "B", "1", "1", "0");
            Run(session, "U");
            Assert.Empty(Leaders(session.Document));
            Run(session, "REDO");
            AssertTied(session.Document, "(100, 100) (117.5, 120) (120, 120)", 120.625, 120);
        }

        [Theory]
        [InlineData("EXPLODE")]
        [InlineData("INSERT *")]
        public void ALeaderWhoseNoteStaysOutOfTheBlock_IsLetGo(string command)
        {
            CadCommandSession session = Start();
            Run(session, "LEADER", P(0, 0), P(20, 20), Enter, "ABC", Enter);
            Run(session, "-BLOCK", "ONLY", "0,0", new[] { Leaders(session.Document).Single().Handle }, Enter);
            Run(session, "ERASE", "ALL", Enter);

            if (command == "EXPLODE")
            {
                Exploded(session, "ONLY", "1", "1", "0");
            }
            else
            {
                Run(session, "-INSERT", "*ONLY", "100,100", "1", "0");
            }

            AssertLetGo(Leaders(session.Document).Single(), "(100, 100) (120, 120)");
        }

        // AutoCAD 2021: BLOCK of a leader alone lets it go in the definition; -WBLOCK of one alone brings its note.
        [Fact]
        public void ALeaderMadeIntoABlockWithoutItsNote_IsLetGoInTheDefinition()
        {
            CadCommandSession session = Start();
            Run(session, "LEADER", P(0, 0), P(20, 20), Enter, "ABC", Enter);
            Run(session, "-BLOCK", "ONLY", "0,0", new[] { Leaders(session.Document).Single().Handle }, Enter);
            AssertLetGo(session.Document.Database.BlockTable["ONLY"].OfType<DxfLeader>().Single(), "(0, 0) (20, 20)");
        }

        [Fact]
        public void Wblock_OfALeaderAlone_BringsItsNote()
        {
            string path = Path.Combine(_folder, "alone.dxf");
            CadCommandSession session = Start();
            Run(session, "LEADER", P(0, 0), P(20, 20), Enter, "ABC", Enter);
            Run(session, "-WBLOCK", path, Enter, "0,0", new[] { Leaders(session.Document).Single().Handle }, Enter);
            AssertTied(CadDocument.Open(path), "(0, 0) (17.5, 20) (20, 20)", 20.625, 20);
        }

        [Fact]
        public void NCopy_LetsTheCopiedLeaderGo()
        {
            CadCommandSession session = Block("A");
            Run(session, "-INSERT", "A", "0,0", "1", "1", "0");
            Run(session, "NCOPY", P(8.75, 10), P(21, 20), Enter, "0,0", "100,0");
            DxfLeader copy = Leaders(session.Document).Single();
            AssertLetGo(copy, "(100, 0) (120, 20)");
        }

        [Theory]
        [InlineData("block", ".dwg")]
        [InlineData("objects", ".dwg")]
        [InlineData("objects", ".dxf")]
        public void Wblock_WritesTheLeaderTiedToItsNote(string what, string kind)
        {
            string path = Path.Combine(_folder, "written" + kind);
            CadCommandSession session;

            if (what == "block")
            {
                session = Block("A");
                Run(session, "-WBLOCK", path, "A");
            }
            else
            {
                session = Start();
                Run(session, "LEADER", P(0, 0), P(20, 20), Enter, "ABC", Enter);
                Run(session, "-WBLOCK", path, Enter, "0,0", "ALL", Enter);
            }

            // A DWG lists no start of the hook line, as AutoCAD 2021 keeps one.
            CadDocument written = CadDocument.Open(path);
            AssertTied(written, kind == ".dwg" ? "(0, 0) (20, 20)" : "(0, 0) (17.5, 20) (20, 20)", 20.625, 20);
            Assert.True(Leaders(written).Single().HasHookLine);

            CadCommandSession other = Start();
            Run(other, "-INSERT", "*" + path, "100,100", "1", "0");
            AssertTied(
                other.Document,
                kind == ".dwg" ? "(100, 100) (120, 120)" : "(100, 100) (117.5, 120) (120, 120)",
                120.625,
                120
            );
            Assert.True(Leaders(other.Document).Single().HasHookLine);
        }

        [Fact]
        public void PasteBlock_ExplodesWithTheTie()
        {
            CadCommandSession session = Start();
            session.Clipboard = new CadMemoryClipboard();
            Run(session, "LEADER", P(0, 0), P(20, 20), Enter, "ABC", Enter);
            Run(
                session,
                "COPYBASE",
                P(0, 0),
                new[] { Leaders(session.Document).Single().Handle, Only<DxfMText>(session.Document).Handle },
                Enter
            );
            Run(session, "ERASE", "ALL", Enter);
            Run(session, "PASTEBLOCK", P(100, 100));
            Run(session, "EXPLODE", new[] { Only<DxfBlockReference>(session.Document).Handle }, Enter);
            AssertTied(session.Document, "(100, 100) (117.5, 120) (120, 120)", 120.625, 120);
        }
    }
}
