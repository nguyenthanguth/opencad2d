using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The note of a LEADER erased: the leader points to none (73 = 3, no 340), as AutoCAD 2021 leaves it, in the same
    /// undo step. A leader that keeps the handle of the erased note is two errors of AutoCAD's AUDIT. A copy of a leader
    /// points at the copy of its note where the note was copied with it, and at none otherwise, as AutoCAD's copies do.
    /// </summary>
    public sealed class Wx1LeaderNoteTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Leader()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "leader.dxf");
            CadCommandSession session = Run(Session(document), "LEADER", "0,0", "5,5", Enter, "Note", Enter);
            Assert.IsType<DxfMText>(Leaders(session).Single().Annotation);
            return session;
        }

        private static DxfLeader[] Leaders(CadCommandSession session) =>
            session.Document.Database.ModelSpace.OfType<DxfLeader>().Where(l => !l.IsErased).ToArray();

        private static DxfMText[] Notes(CadCommandSession session) =>
            session.Document.Database.ModelSpace.OfType<DxfMText>().Where(t => !t.IsErased).ToArray();

        /// <summary>The first object of a type, as a selection a command takes.</summary>
        private static string Pick<T>(CadCommandSession session)
            where T : DxfEntity =>
            "(handent \"" + session.Document.Database.ModelSpace.OfType<T>().First(e => !e.IsErased).Handle + "\")";

        /// <summary>Every leader points at a note of its own, one that stands, or at none.</summary>
        private static void AssertOwnNotes(IReadOnlyCollection<DxfLeader> leaders, int pointing)
        {
            DxfEntity[] notes = leaders.Select(l => l.Annotation).Where(a => a != null).ToArray();
            Assert.Equal(pointing, notes.Length);
            Assert.Equal(pointing, notes.Select(n => n.Handle).Distinct().Count());
            Assert.All(leaders.Where(l => l.Annotation == null), l =>
                Assert.Equal(DxfAnnotationType.NoAnnotation, l.AnnoType)
            );
        }

        [Fact]
        public void EraseOfTheNote_LeavesTheLeaderPointingToNone_AndUndoBringsBothBack()
        {
            CadCommandSession session = Leader();

            Run(session, "ERASE", Pick<DxfMText>(session), Enter);

            Assert.Equal(DxfAnnotationType.NoAnnotation, Leaders(session).Single().AnnoType);
            Run(session, "U");
            Assert.Equal(DxfAnnotationType.MText, Leaders(session).Single().AnnoType);
            Assert.Equal(Notes(session).Single().Handle, Leaders(session).Single().Annotation.Handle);
        }

        [Fact]
        public void EraseOfTheLeaderWithItsNote_LeavesItAlone()
        {
            CadCommandSession session = Leader();
            DxfLeader leader = Leaders(session).Single();

            Run(session, "ERASE", "ALL", Enter);

            Assert.True(leader.IsErased);
            Assert.Equal(DxfAnnotationType.MText, leader.AnnoType);
        }

        // An edit that records what it erased as it goes, with no plan of it beforehand.
        [Fact]
        public void ANoteAnEditRecordsAsErased_IsLetGoOfToo()
        {
            CadCommandSession session = Leader();
            string note = Notes(session).Single().Handle;

            session.Apply("ERASE", Array.Empty<CadEditRecord>(), s =>
            {
                s.Document.FindEntity(note).Erase();
                s.Record(new CadEditRecord(CadEditRecordKind.Erased, note));
            });

            Assert.Equal(DxfAnnotationType.NoAnnotation, Leaders(session).Single().AnnoType);
        }

        [Theory]
        [InlineData("COPY")]
        [InlineData("MIRROR")]
        [InlineData("ARRAY")]
        public void ALeaderCopiedAlone_PointsToNone(string command)
        {
            CadCommandSession session = Leader();
            DxfLeader original = Leaders(session).Single();

            Copy(session, command, Pick<DxfLeader>(session));

            DxfLeader[] copies = Leaders(session).Where(l => l != original).ToArray();
            Assert.NotEmpty(copies);
            AssertOwnNotes(copies, 0);
            Assert.Equal(Notes(session).Single().Handle, original.Annotation.Handle);
        }

        [Theory]
        [InlineData("COPY", false)]
        [InlineData("COPY", true)]
        [InlineData("MIRROR", false)]
        [InlineData("MIRROR", true)]
        [InlineData("ROTATE", false)]
        [InlineData("SCALE", false)]
        [InlineData("ARRAY", false)]
        [InlineData("ARRAY", true)]
        public void ALeaderCopiedWithItsNote_PointsAtTheCopiedNote(string command, bool noteFirst)
        {
            CadCommandSession session = Leader();
            string leader = Pick<DxfLeader>(session);
            string note = Pick<DxfMText>(session);

            Copy(session, command, noteFirst ? new[] { note, leader } : new[] { leader, note });

            DxfLeader[] leaders = Leaders(session);
            Assert.True(leaders.Length > 1, string.Join(Environment.NewLine, session.History));
            AssertOwnNotes(leaders, leaders.Length);

            // The copied note lists its leader: erasing the notes lets go of every one.
            Run(session, "ERASE", Notes(session).Select(n => n.Handle).ToArray(), Enter);
            AssertOwnNotes(Leaders(session), 0);
        }

        private static void Copy(CadCommandSession session, string command, params string[] picked)
        {
            var inputs = new List<object> { command };
            inputs.AddRange(picked);
            inputs.Add(Enter);

            switch (command)
            {
                case "COPY":
                    inputs.AddRange(new object[] { "0,0", "0,100", Enter });
                    break;
                case "MIRROR":
                    inputs.AddRange(new object[] { "0,50", "10,50", "N" });
                    break;
                case "ROTATE":
                    inputs.AddRange(new object[] { "0,-50", "C", "90" });
                    break;
                case "SCALE":
                    inputs.AddRange(new object[] { "0,-50", "C", "2" });
                    break;
                default:
                    inputs[0] = "-ARRAY";
                    inputs.AddRange(new object[] { "R", "2", "3", "100", "100" });
                    break;
            }

            Run(session, inputs.ToArray());
        }

        [Fact]
        public void AnAssociativeArray_KeepsItsLeaderWithItsNoteInTheBlock()
        {
            CadCommandSession session = Leader();
            string handles = Leaders(session).Single().Handle + " " + Notes(session).Single().Handle;

            Run(session, "ARRAYRECT", handles.Split(' '), Enter, Enter);

            DxfBlockTableRecord source = session.Document.Database.BlockTable.Single(b =>
                b.OfType<DxfLeader>().Any(l => !l.IsErased) && !b.IsLayout
            );
            DxfLeader held = source.OfType<DxfLeader>().Single();
            Assert.Equal(source.OfType<DxfMText>().Single().Handle, held.Annotation?.Handle);
        }

        // Only a file can name a TEXT, a LINE or the leader itself as the annotation: LEADER takes none of them.
        [Theory]
        [InlineData("COPY")]
        [InlineData("MIRROR")]
        [InlineData("ARRAY")]
        public void ALeaderThatNamesSomethingElseThanANote_IsCopied(string command)
        {
            CadCommandSession made = Leader();
            Run(made, "TEXT", "20,20", "2.5", "0", "word", Enter);
            string note = Notes(made).Single().Handle;
            string text = made.Document.Database.ModelSpace.OfType<DxfDBText>().Single().Handle;
            string dxf = made.Document.Database.ToText().Replace("\n340\n" + note + "\n", "\n340\n" + text + "\n");
            Assert.Contains("\n340\n" + text + "\n", dxf);
            CadCommandSession session = Session(CadDocument.From(DxfDatabase.Parse(dxf), "leader.dxf"));

            Copy(session, command, Pick<DxfLeader>(session), Pick<DxfDBText>(session));

            Assert.True(Leaders(session).Length > 1, string.Join(Environment.NewLine, session.History));
        }

        [Fact]
        public void ArrayAlongAPath_TiesEachCopyToItsOwnNote()
        {
            CadCommandSession session = Leader();
            string[] handles = { Leaders(session).Single().Handle, Notes(session).Single().Handle };
            Run(session, "LINE", "0,-20", "300,-20", Enter);
            var path = new GeoPoint2(150, -20);

            Run(session, "ARRAYPATH", handles, Enter, path, "AS", "N", "I", "50", "3", Enter);

            DxfLeader[] leaders = Leaders(session);
            Assert.True(leaders.Length > 1, string.Join(Environment.NewLine, session.History));
            AssertOwnNotes(leaders, leaders.Length);
        }

        [Fact]
        public void PasteOfALeader_PointsAtTheNotePastedWithIt()
        {
            CadCommandSession session = Leader();
            string leader = Leaders(session).Single().Handle;
            string note = Notes(session).Single().Handle;

            Run(session, "COPYCLIP", new[] { leader }, Enter);
            Run(session, "PASTECLIP", "0,100");
            Run(session, "COPYCLIP", new[] { leader, note }, Enter);
            Run(session, "PASTECLIP", "0,200");

            // A leader copied to the Clipboard alone brings its note, as AutoCAD's wblock does.
            AssertOwnNotes(Leaders(session), 3);
            Assert.Equal(3, Notes(session).Length);
        }

        /// <summary>A block of a leader and its note, inserted at (0, 100).</summary>
        private static CadCommandSession Block()
        {
            CadCommandSession session = Leader();
            string handles = Leaders(session).Single().Handle + " " + Notes(session).Single().Handle;
            Run(session, "-BLOCK", "NOTED", "0,0", handles.Split(' '), Enter);
            Run(session, "-INSERT", "NOTED", "0,100", "1", "1", "0");
            return session;
        }

        // AutoCAD 2021's EXPLODE and INSERT * keep the leader on the note that came out with it, never on the block's own.
        [Theory]
        [InlineData("EXPLODE")]
        [InlineData("BURST")]
        public void APieceOfABlock_PointsAtTheNoteThatCameOutWithIt(string command)
        {
            CadCommandSession session = Block();

            Run(session, command, Pick<DxfBlockReference>(session), Enter);

            AssertOwnNotes(Leaders(session), 1);
            Assert.Equal(Notes(session).Single().Handle, Leaders(session).Single().Annotation.Handle);
        }

        [Fact]
        public void ABlockInsertedExploded_PointsAtTheNoteItBrought()
        {
            CadCommandSession session = Block();

            Run(session, "-INSERT", "*NOTED", "0,200", "1", "0");

            Assert.Equal(Notes(session).Single().Handle, Leaders(session).Single().Annotation.Handle);
        }

        [Fact]
        public void ALeaderCopiedOutOfABlockByNCopy_PointsIntoTheBlockNoMore()
        {
            CadCommandSession session = Block();

            Run(session, "NCOPY", new GeoPoint2(0, 100), Enter, "0,0", "0,100");

            Assert.Equal(DxfAnnotationType.NoAnnotation, Leaders(session).Single().AnnoType);
        }

        [Fact]
        public void RefEdit_TiesTheWorkingSetAndTheBlockItSaves()
        {
            CadCommandSession session = Block();

            Run(session, "-REFEDIT", new GeoPoint2(0, 100), "O", "A", "N");

            DxfLeader leader = Leaders(session).Single();
            Assert.Equal(Notes(session).Single().Handle, leader.Annotation?.Handle);
            Run(session, "REFCLOSE", "S");
            DxfBlockTableRecord block = session.Document.Database.BlockTable["NOTED"];
            DxfLeader saved = block.OfType<DxfLeader>().Single(l => !l.IsErased);
            Assert.Equal(block.OfType<DxfMText>().Single(t => !t.IsErased).Handle, saved.Annotation?.Handle);
        }
    }
}
