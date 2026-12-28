using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The review of c41. A vertex before the end of a LEADER is that of a hook line only where the record says it has one
    /// (75 of 1): a DWG read gives no 75 where there is none, and a level last segment the user drew is kept, as AutoCAD 2021
    /// keeps the 410 leaders of its sample drawings. A note taken to another space lets its leader go (AutoCAD 2021's console).
    /// </summary>
    public sealed class LeaderFollowsItsNoteReviewTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c41r-" + Guid.NewGuid().ToString("N"));

        public LeaderFollowsItsNoteReviewTests() => Directory.CreateDirectory(_folder);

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

        private static DxfLeader Leader(CadDocument document) => document.ModelSpace.Block.OfType<DxfLeader>().Single();

        private static string Shown(DxfLeader leader) =>
            string.Join(
                " ",
                Enumerable
                    .Range(0, leader.NumVertices)
                    .Select(leader.VertexAt)
                    .Select(p => FormattableString.Invariant($"({p.X:0.####}, {p.Y:0.####})"))
            );

        // A leader through an elbow level with its end, saved as DWG and read again.
        private CadCommandSession Elbow()
        {
            CadCommandSession session = Start();
            Run(session, "LEADER", P(0, 0), P(8, 20), P(20, 20), Enter, "ABC", Enter);
            Assert.Equal("(0, 0) (8, 20) (20, 20)", Shown(Leader(session.Document)));
            string path = Path.Combine(_folder, "elbow.dwg");
            session.Document.SaveAs(path);
            return Start(CadDocument.Open(path));
        }

        private static string Handle(DxfEntity e) => "(handent \"" + e.Handle + "\")";

        private static DxfMText Note(CadDocument document) => document.ModelSpace.Block.OfType<DxfMText>().Single();

        [Fact]
        public void TheElbowOfADwgLeaderStaysWhereTheNoteChangesItsColour()
        {
            CadCommandSession session = Elbow();
            Run(session, "CHPROP", Handle(Note(session.Document)), Enter, "_C", "1", Enter);
            Assert.Equal("(0, 0) (8, 20) (20, 20)", Shown(Leader(session.Document)));
        }

        // AutoCAD 2021: the end goes with the note, the elbow stays and a hook is made for the segment now slanted.
        [Fact]
        public void TheElbowOfADwgLeaderStaysWhereTheNoteMoves()
        {
            CadCommandSession session = Elbow();
            Run(session, "MOVE", Handle(Note(session.Document)), Enter, P(0, 0), P(0, 5));
            Assert.Equal("(0, 0) (8, 20) (17.5, 25) (20, 25)", Shown(Leader(session.Document)));
        }

        [Fact]
        public void TheElbowOfADwgLeaderStaysWhereTheNoteIsErased()
        {
            CadCommandSession session = Elbow();
            Run(session, "ERASE", Handle(Note(session.Document)), Enter);
            Assert.Equal("(0, 0) (8, 20) (20, 20)", Shown(Leader(session.Document)));
        }

        // AutoCAD 2021: CHSPACE of the note, with its leader or without, leaves the leader with no annotation (73 = 3).
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ChangeSpaceOfTheNoteLetsItsLeaderGo(bool both)
        {
            CadCommandSession session = Start(Blank());
            CadDocument document = session.Document;
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            string viewport = All<DxfViewport>(document.CurrentSpace).Last().Handle;
            Assert.True(document.SetViewportView(viewport, P(100, 50), 200.0, "ZOOM").Succeeded);
            Assert.True(document.EnterViewport(viewport));
            Run(session, "LEADER", P(0, 0), P(20, 20), Enter, "ABC", Enter);
            DxfLeader leader = Leader(document);
            DxfMText note = Note(document);
            Assert.Equal(3, leader.NumVertices);

            string[] chosen = both ? new[] { leader.Handle, note.Handle } : new[] { note.Handle };
            Run(session, "CHSPACE", chosen, Enter);

            leader = (DxfLeader)document.FindEntity(leader.Handle);
            Assert.Null(leader.Annotation);
            Assert.Equal(2, leader.NumVertices);
            Assert.False(leader.HasHookLine);

            Run(session, "U");
            leader = (DxfLeader)document.FindEntity(leader.Handle);
            Assert.Equal(note.Handle, leader.Annotation?.Handle);
            Assert.Equal(3, leader.NumVertices);

            Run(session, "REDO");
            leader = (DxfLeader)document.FindEntity(leader.Handle);
            Assert.Null(leader.Annotation);
            Assert.Equal(2, leader.NumVertices);
        }

        // Words above the line (DIMTAD 1), made at (20.625, 20.625) by their bottom left: the leader ends a gap under the
        // bottom of the edge next to it, however they are attached (AutoCAD 2021, c41 review).
        [Theory]
        [InlineData(1, 20.0, 17.5)]
        [InlineData(4, 20.0, 18.75)]
        [InlineData(7, 20.0, 20.0)]
        [InlineData(3, 13.3333, 17.5)]
        [InlineData(9, 13.3333, 20.0)]
        [InlineData(2, 16.6667, 17.5)]
        public void WordsAboveTheLineMeetItUnderTheirBottom(int attachment, double x, double y)
        {
            (CadCommandSession session, double width) = Above();
            Run(session, "(setq g (entget " + Handle(Note(session.Document)) + "))");
            Run(session, "(progn (entmod (subst (cons 71 " + attachment + ") (assoc 71 g) g)) (princ))");

            // The points measured are those of AutoCAD's font, words 6.6667 wide and 2.5 high; ours stand in by their own.
            double expected =
                x == 20.0 ? 20.0
                : x > 15.0 ? 20.0 - (width / 2.0)
                : 20.0 - width;
            double height = CadMTextEdit.LayoutOf(Note(session.Document)).ActualHeight;
            double rows =
                y == 20.0 ? 0.0
                : y == 18.75 ? 0.5
                : 1.0;
            AssertEnd(Leader(session.Document), expected, 20.0 - rows * height);
        }

        // AutoCAD 2021: taken left of the arrow, words above the line are held by their bottom right and do not move.
        [Fact]
        public void WordsAboveTheLineTakenLeftKeepTheirPlace()
        {
            (CadCommandSession session, double width) = Above();
            Run(session, "MOVE", Handle(Note(session.Document)), Enter, P(0, 0), P(-60.625, -0.625));
            DxfMText note = Note(session.Document);
            Assert.Equal(DxfAttachmentPoint.BottomRight, note.Attachment);
            Assert.Equal(-40.0 + width, note.Location.X, 3);
            Assert.Equal(20.0, note.Location.Y, 3);
            AssertEnd(Leader(session.Document), -40.0 + width + 0.625, 19.375);
            Run(session, "U");
            Assert.Equal(DxfAttachmentPoint.BottomLeft, Note(session.Document).Attachment);
            Assert.Equal(20.625, Note(session.Document).Location.X, 3);
            AssertEnd(Leader(session.Document), 20.0, 20.0);
            Run(session, "REDO");
            Assert.Equal(DxfAttachmentPoint.BottomRight, Note(session.Document).Attachment);
            AssertEnd(Leader(session.Document), -40.0 + width + 0.625, 19.375);
        }

        // AutoCAD 2021: words on the line, attached about their middle, are held by the column next to the leader once they
        // change sides.
        [Fact]
        public void CentredWordsTakenLeftAreHeldByTheirRight()
        {
            CadCommandSession session = Start();
            Run(session, "LEADER", P(0, 0), P(20, 20), Enter, "ABC", Enter);
            Run(session, "(setq g (entget " + Handle(Note(session.Document)) + "))");
            Run(session, "(progn (entmod (subst (cons 71 5) (assoc 71 g) g)) (princ))");
            Run(session, "MOVE", Handle(Note(session.Document)), Enter, P(0, 0), P(-60, 0));
            Assert.Equal(DxfAttachmentPoint.MiddleRight, Note(session.Document).Attachment);
        }

        private static void AssertEnd(DxfLeader leader, double x, double y)
        {
            GeoPoint3 end = leader.VertexAt(leader.NumVertices - 1);
            Assert.True(Math.Abs(end.X - x) < 1e-3 && Math.Abs(end.Y - y) < 1e-3, "Vertices: " + Shown(leader));
        }

        private static (CadCommandSession, double) Above()
        {
            CadCommandSession session = Start();
            session.Document.Database.Dimtad = 1;
            session.Document.Database.DimStyleTable[session.Document.Database.Dimstyle].Dimtad = 1;
            Run(session, "LEADER", P(0, 0), P(20, 20), Enter, "ABC", Enter);
            DxfMText note = Note(session.Document);
            Assert.Equal(DxfAttachmentPoint.BottomLeft, note.Attachment);
            AssertEnd(Leader(session.Document), 20.0, 20.0);
            return (session, CadMTextEdit.LayoutOf(note).ActualWidth);
        }
    }
}
