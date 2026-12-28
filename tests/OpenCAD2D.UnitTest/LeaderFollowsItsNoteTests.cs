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
    /// A LEADER follows its note as AutoCAD 2021's does (its console, c41): the end and the hook line are made again from the
    /// MTEXT, the TOLERANCE or the block wherever the note is changed, the arrow and the vertices between staying. The leader
    /// here has an arrow of 2.5 and a gap of 0.625, from (0, 0) to words at (20.625, 20).
    /// </summary>
    public sealed class LeaderFollowsItsNoteTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Start()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.Dimasz = 2.5;
            database.Dimtxt = 2.5;
            database.Dimgap = 0.625;
            database.Dimtad = 0;
            database.Dimscale = 1.0;
            DxfDimStyleTableRecord style = database.DimStyleTable[database.Dimstyle];
            style.Dimasz = 2.5;
            style.Dimtxt = 2.5;
            style.Dimgap = 0.625;
            style.Dimtad = 0;
            style.Dimscale = 1.0;
            CadCommandSession session = Session(CadDocument.From(database, "leader.dxf"));
            Run(session, "(vl-load-com)");
            return session;
        }

        private static CadCommandSession Words(double x = 20.0, double y = 20.0)
        {
            CadCommandSession session = Start();
            Run(session, "LEADER", P(0, 0), P(x, y), Enter, "ABC", Enter);
            return session;
        }

        private static DxfLeader Leader(CadCommandSession session) =>
            session.Document.ModelSpace.Block.OfType<DxfLeader>().First();

        private static T Note<T>(CadCommandSession session)
            where T : DxfEntity => session.Document.ModelSpace.Block.OfType<T>().First();

        private static void AssertVertices(DxfLeader leader, params double[] xy)
        {
            string shown = string.Join(
                " ",
                Enumerable
                    .Range(0, leader.NumVertices)
                    .Select(leader.VertexAt)
                    .Select(p => $"({p.X:0.####}, {p.Y:0.####})")
            );
            Assert.True(leader.NumVertices == xy.Length / 2, "Vertices: " + shown);

            for (int i = 0; i < leader.NumVertices; i++)
            {
                GeoPoint3 p = leader.VertexAt(i);
                Assert.True(
                    Math.Abs(p.X - xy[2 * i]) < 1e-3 && Math.Abs(p.Y - xy[2 * i + 1]) < 1e-3,
                    "Vertices: " + shown
                );
            }
        }

        private static int Flag74(CadCommandSession session, DxfLeader leader)
        {
            int before = session.History.Count;
            session.Feed("(cdr (assoc 74 (entget " + Handle(leader) + ")))");
            return int.Parse(session.History.Skip(before).Last().Trim());
        }

        private static string Handle(DxfEntity e) => "(handent \"" + e.Handle + "\")";

        private static void OnNote<T>(CadCommandSession session, string command, params object[] rest)
            where T : DxfEntity
        {
            var parts = new List<object> { command, Handle(Note<T>(session)), Enter };
            parts.AddRange(rest);
            Run(session, parts.ToArray());
        }

        [Fact]
        public void TheLeaderAsMadeStandsAsAutoCadsAndAColourLeavesIt()
        {
            CadCommandSession session = Words();
            AssertVertices(Leader(session), 0, 0, 17.5, 20, 20, 20);
            session.Feed("(progn (command \"_.CHPROP\" (entlast) \"\" \"_C\" 1 \"\") (princ))");
            AssertVertices(Leader(session), 0, 0, 17.5, 20, 20, 20);
        }

        // AutoCAD 2021: the note moved by (7, 3) takes the end and the hook; (-60, 0) puts the words left of the arrow, held by
        // their right edge at the same point, the hook turned about.
        [Theory]
        [InlineData(7, 3, new double[] { 0, 0, 24.5, 23, 27, 23 }, 0, DxfAttachmentPoint.MiddleLeft)]
        [InlineData(3, -30, new double[] { 0, 0, 20.5, -10, 23, -10 }, 0, DxfAttachmentPoint.MiddleLeft)]
        [InlineData(-23, 0, new double[] { 0, 0, -5.5, 20, -3, 20 }, 0, DxfAttachmentPoint.MiddleLeft)]
        [InlineData(-25, 0, new double[] { 0, 0, -1.25, 20, -3.75, 20 }, 1, DxfAttachmentPoint.MiddleRight)]
        [InlineData(-60, 0, new double[] { 0, 0, -36.25, 20, -38.75, 20 }, 1, DxfAttachmentPoint.MiddleRight)]
        [InlineData(0, -19, new double[] { 0, 0, 20, 1 }, 0, DxfAttachmentPoint.MiddleLeft)]
        public void TheNoteMovedTakesTheEndAndTheHook(
            double dx,
            double dy,
            double[] vertices,
            int flag,
            DxfAttachmentPoint attachment
        )
        {
            CadCommandSession session = Words();
            GeoPoint3 at = Note<DxfMText>(session).Location;
            Assert.Equal(20.625, at.X, 6);

            OnNote<DxfMText>(session, "MOVE", "0,0", $"{dx},{dy}");

            AssertVertices(Leader(session), vertices);
            Assert.Equal(flag, Flag74(session, Leader(session)));
            Assert.Equal(attachment, Note<DxfMText>(session).Attachment);

            Run(session, "U");
            AssertVertices(Leader(session), 0, 0, 17.5, 20, 20, 20);
            Run(session, "REDO");
            AssertVertices(Leader(session), vertices);
        }

        [Fact]
        public void TheVerticesBetweenStayAndTheLeaderMovedAloneStays()
        {
            CadCommandSession session = Start();
            Run(session, "LEADER", P(0, 0), P(10, 20), P(20, 24), Enter, "ABC", Enter);
            OnNote<DxfMText>(session, "MOVE", "0,0", "7,3");
            AssertVertices(Leader(session), 0, 0, 10, 20, 24.5, 27, 27, 27);

            // The leader alone: it stays where it is put until its note is touched.
            OnNote<DxfLeader>(session, "MOVE", "0,0", "7,3");
            AssertVertices(Leader(session), 7, 3, 17, 23, 31.5, 30, 34, 30);
            OnNote<DxfMText>(session, "MOVE", "0,0", "1,1");
            AssertVertices(Leader(session), 7, 3, 17, 23, 25.5, 28, 28, 28);
        }

        [Fact]
        public void BothMovedTogetherStayTogether()
        {
            CadCommandSession session = Words();
            Run(session, "MOVE", Handle(Leader(session)), Handle(Note<DxfMText>(session)), Enter, "0,0", "7,3");
            AssertVertices(Leader(session), 7, 3, 24.5, 23, 27, 23);
        }

        // AutoCAD 2021: ROTATE of the note alone about (0, 0) by 30 degrees, and about its own point by 90.
        [Fact]
        public void TheNoteTurnedTurnsTheHook()
        {
            CadCommandSession session = Words();
            OnNote<DxfMText>(session, "ROTATE", "0,0", "30");
            AssertVertices(Leader(session), 0, 0, 5.1554, 26.0705, 7.3205, 27.3205);
            Run(session, "U");

            OnNote<DxfMText>(session, "ROTATE", "20.625,20", "90");
            AssertVertices(Leader(session), 0, 0, 20.625, 16.875, 20.625, 19.375);
        }

        // AutoCAD 2021: SCALE of the note about (0, 0) by 2; the gap and the arrow are the style's, not scaled.
        [Fact]
        public void TheNoteScaledTakesTheEnd()
        {
            CadCommandSession session = Words();
            double height = Leader(session).AnnoHeight;
            OnNote<DxfMText>(session, "SCALE", "0,0", "2");
            AssertVertices(Leader(session), 0, 0, 38.125, 40, 40.625, 40);
            Assert.True(height > 1.0);
            Assert.Equal(2.0 * height, Leader(session).AnnoHeight, 3);
        }

        [Fact]
        public void TheNoteMirroredFlipsTheLeader()
        {
            CadCommandSession session = Words();
            OnNote<DxfMText>(session, "MIRROR", "0,0", "0,10", "Y");
            AssertVertices(Leader(session), 0, 0, -17.5, 20, -20, 20);
            Assert.Equal(1, Flag74(session, Leader(session)));
            Assert.Equal(DxfAttachmentPoint.MiddleRight, Note<DxfMText>(session).Attachment);
        }

        [Fact]
        public void ThePairMirroredWithTheSourceKeptFlipsTheCopy()
        {
            CadCommandSession session = Words();
            Run(session, "MIRROR", Handle(Leader(session)), Handle(Note<DxfMText>(session)), Enter, "0,0", "0,10", "N");
            DxfLeader copy = session.Document.ModelSpace.Block.OfType<DxfLeader>().Last();
            AssertVertices(copy, 0, 0, -17.5, 20, -20, 20);
            Assert.Equal(1, Flag74(session, copy));
            AssertVertices(Leader(session), 0, 0, 17.5, 20, 20, 20);
        }

        [Fact]
        public void EntmodOfTheNoteMovesTheLeader()
        {
            CadCommandSession session = Words();
            string note = Handle(Note<DxfMText>(session));
            session.Feed(
                $"(progn (setq g (entget {note})) (entmod (subst (list 10 30.0 30.0 0.0) (assoc 10 g) g)) (princ))"
            );
            AssertVertices(Leader(session), 0, 0, 26.875, 30, 29.375, 30);
        }

        [Fact]
        public void AGripOfTheNoteAndThePropertiesMoveTheLeader()
        {
            CadCommandSession session = Words();
            DxfMText note = Note<DxfMText>(session);
            Assert.True(
                CadPropertyEditor.Set(session.Document, new[] { note.Handle }, "Position X", "27.625").Succeeded
            );
            AssertVertices(Leader(session), 0, 0, 24.5, 20, 27, 20);
        }

        [Theory]
        [InlineData("ERASE")]
        [InlineData("EXPLODE")]
        public void TheNoteErasedTakesTheHookWithIt(string command)
        {
            CadCommandSession session = Words();
            Run(session, command, Handle(Note<DxfMText>(session)), Enter);
            DxfLeader leader = Leader(session);
            AssertVertices(leader, 0, 0, 20, 20);
            Assert.False(leader.HasHookLine);
            Assert.Equal(DxfAnnotationType.NoAnnotation, leader.AnnoType);
            Assert.Equal(0.0, leader.AnnoHeight);
            Run(session, "U");
            AssertVertices(Leader(session), 0, 0, 17.5, 20, 20, 20);
        }

        [Fact]
        public void ALeaderCopiedAloneHasNoHook()
        {
            CadCommandSession session = Words();
            Run(session, "COPY", Handle(Leader(session)), Enter, "0,0", "50,7", Enter);
            DxfLeader copy = session.Document.ModelSpace.Block.OfType<DxfLeader>().Last();
            AssertVertices(copy, 50, 7, 70, 27);
            Assert.False(copy.HasHookLine);
        }

        [Fact]
        public void ALeaderMirroredAloneIsAsAutoCadsAndKeepsItsNumbers()
        {
            CadCommandSession session = Words();
            OnNote<DxfLeader>(session, "MIRROR", "0,0", "0,10", "Y");
            AssertVertices(Leader(session), 0, 0, -17.5, 20, -20, 20);
            Assert.Equal(0, Flag74(session, Leader(session)));
        }

        // AutoCAD 2021: a frame 0.923 wide at DIMTXT 0.18 is held by its left edge; here the end is that point, or the frame's
        // right edge where the frame stands left of the arrow.
        [Fact]
        public void AFrameMovedTakesTheEnd()
        {
            CadCommandSession session = Start();
            session.Feed(
                "(entmake (list (cons 0 \"TOLERANCE\") (cons 100 \"AcDbEntity\") (cons 100 \"AcDbFcf\") (cons 3 \"Standard\")"
                    + " (list 10 20.0 20.0 0.0) (cons 1 \"{\\\\Fgdt;j}%%v0.1\") (list 210 0.0 0.0 1.0) (list 11 1.0 0.0 0.0)))"
            );
            DxfTolerance frame = Note<DxfTolerance>(session);
            var made = new DxfLeader();
            session.Document.ApplyEdit("TEST", Array.Empty<CadEditRecord>(), s =>
            {
                made.AppendVertex(new GeoPoint3(0, 0, 0));
                made.AppendVertex(new GeoPoint3(20, 20, 0));
                s.Append(session.Document.ModelSpace, made);
                made.DimensionStyleName = session.Document.Database.Dimstyle;
                made.Annotation = frame;
            });
            OnNote<DxfTolerance>(session, "MOVE", "0,0", "7,3");
            AssertVertices(Leader(session), 0, 0, 24.5, 23, 27, 23);
            double width = Leader(session).AnnoHeight;
            Assert.True(width > 0.5, "Width " + width);

            OnNote<DxfTolerance>(session, "MOVE", "0,0", "-60,0");
            double end = -33.0 + width;
            AssertVertices(Leader(session), 0, 0, end + 2.5, 23, end, 23);
            Assert.Equal(1, Flag74(session, Leader(session)));
        }

        // AutoCAD 2021: a block note keeps the offset of the end from its insertion (212, here (-5, 0)); no hook.
        [Fact]
        public void ABlockMovedScaledOrTurnedKeepsItsOffset()
        {
            CadCommandSession session = Start();
            session.Feed("(entmake (list (cons 0 \"BLOCK\") (cons 2 \"BLK\") (cons 70 0) (list 10 0.0 0.0 0.0)))");
            session.Feed("(entmake (list (cons 0 \"CIRCLE\") (list 10 0.0 0.0 0.0) (cons 40 2.0)))");
            session.Feed("(entmake (list (cons 0 \"ENDBLK\")))");
            Run(session, "LEADER", P(0, 0), P(20, 20), Enter, Enter, "B", "BLK", "25,20", "1", "1", "0");
            AssertVertices(Leader(session), 0, 0, 20, 20);

            OnNote<DxfBlockReference>(session, "MOVE", "0,0", "7,3");
            AssertVertices(Leader(session), 0, 0, 27, 23);
            OnNote<DxfBlockReference>(session, "SCALE", "0,0", "2");
            AssertVertices(Leader(session), 0, 0, 59, 46);
            OnNote<DxfBlockReference>(session, "ROTATE", "64,46", "90");
            AssertVertices(Leader(session), 0, 0, 59, 46);
        }

        // A DWG of AutoCAD's lists no end of the hook line, only that there is one (75 of 1): it stays so, which the DWG
        // writer keeps; the note erased, the flag goes.
        [Fact]
        public void ALeaderThatImpliesItsHookKeepsItSo()
        {
            CadCommandSession session = Words();
            Run(session, "(setpropertyvalue (entlast) \"LayerId\" (tblobjname \"LAYER\" \"0\"))");
            string note = Handle(Note<DxfMText>(session));
            string leader = Handle(Leader(session));
            session.Feed(
                "(progn (setq g (entget "
                    + leader
                    + ") n 0) (entmod (vl-remove-if (function (lambda (x) (and (= (car x) 10) (= (setq n (1+ n)) 2)))) g))"
                    + " (princ))"
            );
            AssertVertices(Leader(session), 0, 0, 20, 20);
            Assert.True(Leader(session).HasHookLine);

            Run(session, "MOVE", "(handent \"" + Note<DxfMText>(session).Handle + "\")", Enter, "0,0", "7,3");
            AssertVertices(Leader(session), 0, 0, 27, 23);
            Assert.True(Leader(session).HasHookLine);

            Run(session, "ERASE", note, Enter);
            AssertVertices(Leader(session), 0, 0, 27, 23);
            Assert.False(Leader(session).HasHookLine);
        }

        [Theory]
        [InlineData("dxf", "AC1024")]
        [InlineData("dxf", "AC1032")]
        [InlineData("dwg", "AC1024")]
        [InlineData("dwg", "AC1032")]
        public void SavedAndOpenedTheLeaderStillFollows(string kind, string version)
        {
            CadCommandSession session = Words();
            OnNote<DxfMText>(session, "MOVE", "0,0", "-60,0");
            string file = Path.Combine(Path.GetTempPath(), "c41-leader-" + Guid.NewGuid().ToString("N") + "." + kind);

            try
            {
                session.Document.SaveAs(file, version, null);
                CadCommandSession opened = Session(CadDocument.Open(file));

                // A DWG lists no start of the hook line, as AutoCAD 2021 writes it: its flag says that there is one.
                if (kind == "dwg")
                {
                    Assert.True(Leader(opened).HasHookLine);
                    AssertVertices(Leader(opened), 0, 0, -38.75, 20);
                    OnNote<DxfMText>(opened, "MOVE", "0,0", "60,0");
                    Assert.True(Leader(opened).HasHookLine);
                    AssertVertices(Leader(opened), 0, 0, 20, 20);
                    return;
                }

                AssertVertices(Leader(opened), 0, 0, -36.25, 20, -38.75, 20);
                OnNote<DxfMText>(opened, "MOVE", "0,0", "60,0");
                AssertVertices(Leader(opened), 0, 0, 17.5, 20, 20, 20);
            }
            finally
            {
                File.Delete(file);
            }
        }
    }
}
