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
    /// What c41 left of leaders, each as AutoCAD 2021 did it in its console (C47): a leader of a block definition follows an
    /// entmod of its note; COPY, ARRAY and GROUP make a leader that does not fit its note again; a leader of no hook line has
    /// none after a DWG; and an annotative TOLERANCE or block note takes the leader of each scale where it stands there.
    /// </summary>
    public sealed class LeaderFollowsItsNoteC47Tests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c47-" + Guid.NewGuid().ToString("N"));

        public LeaderFollowsItsNoteC47Tests() => Directory.CreateDirectory(_folder);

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

        private static CadCommandSession Words(double x = 20.0, double y = 20.0)
        {
            CadCommandSession session = Start();
            Run(session, "LEADER", P(0, 0), P(x, y), Enter, "ABC", Enter);
            return session;
        }

        private static DxfLeader[] Leaders(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfLeader>().Where(l => !l.IsErased).ToArray();

        private static DxfMText Note(CadDocument document) => document.ModelSpace.Block.OfType<DxfMText>().First();

        private static string Handle(DxfEntity e) => "(handent \"" + e.Handle + "\")";

        private static string Shown(DxfLeader leader) =>
            string.Join(
                " ",
                Enumerable
                    .Range(0, leader.NumVertices)
                    .Select(leader.VertexAt)
                    .Select(p => FormattableString.Invariant($"({p.X:0.####}, {p.Y:0.####})"))
            );

        private CadCommandSession ThroughDwg(CadCommandSession session)
        {
            string path = Path.Combine(_folder, "through.dwg");
            session.Document.SaveAs(path);
            return Start(CadDocument.Open(path));
        }

        // A leader whose end and hook were moved by hand: it does not fit its note.
        private static CadCommandSession Unfit()
        {
            CadCommandSession session = Words();
            DxfLeader leader = Leaders(session.Document).Single();
            session.Feed(
                "(progn (setq g (entget "
                    + Handle(leader)
                    + ")) (setq g (subst (list 10 15.5 25.0 0.0) (list 10 17.5 20.0 0.0) g))"
                    + " (entmod (subst (list 10 18.0 25.0 0.0) (list 10 20.0 20.0 0.0) g)) (princ))"
            );
            Assert.Equal("(0, 0) (15.5, 25) (18, 25)", Shown(leader));
            return session;
        }

        [Fact]
        public void ADwgLeaderWithoutAHook_ListsNoHook_AndStretchMovesItsEndAlone()
        {
            CadCommandSession session = ThroughDwg(Words(8, 0));
            DxfLeader leader = Leaders(session.Document).Single();
            session.Document.ApplyEdit(
                "TEST",
                new[] { new CadEditRecord(CadEditRecordKind.Reshaped, leader.Handle) },
                s => leader.AppendVertex(new GeoPoint3(20, 0, 0))
            );
            Assert.False(leader.HasHookLine);
            int before = session.History.Count;

            Run(session, "LIST", new[] { leader.Handle }, Enter);
            Run(session, "STRETCH", "C", P(20.3, -1), P(19, 1), Enter, P(0, 0), P(0, 5));

            Assert.Contains(session.History.Skip(before), line => line.Contains("Hook Line: Off"));
            Assert.Equal("(0, 0) (8, 0) (20, 5)", Shown(Leaders(session.Document).Single()));
        }

        // The elbow as long as the arrow, which a DWG read gives no 75 for, is a vertex of the user's own.
        [Fact]
        public void AnElbowAsLongAsTheArrow_StaysWhereTheNoteMoves()
        {
            CadCommandSession session = Start();
            Run(session, "LEADER", P(0, 0), P(17.5, 20), P(20, 20), Enter, "ABC", Enter);
            session = ThroughDwg(session);
            Assert.Equal("(0, 0) (17.5, 20) (20, 20)", Shown(Leaders(session.Document).Single()));

            Run(session, "MOVE", new[] { Note(session.Document).Handle }, Enter, P(0, 0), P(0, 10));

            Assert.Equal("(0, 0) (17.5, 20) (17.5, 30) (20, 30)", Shown(Leaders(session.Document).Single()));
        }

        [Fact]
        public void EntmodOfANoteInABlockDefinition_MovesItsLeaderThere()
        {
            CadCommandSession session = Words();
            session.Feed("(command \"_.-BLOCK\" \"K\" \"0,0\" \"_ALL\" \"\")");
            DxfLeader Inside() => session.Document.Database.BlockTable["K"].OfType<DxfLeader>().Single();
            Assert.Equal("(0, 0) (17.5, 20) (20, 20)", Shown(Inside()));

            Run(session, "UNDO", "M");
            session.Feed(
                "(progn (setq e (cdr (assoc -2 (tblsearch \"BLOCK\" \"K\")))) (while (/= (cdr (assoc 0 (entget e))) \"MTEXT\")"
                    + " (setq e (entnext e))) (setq g (entget e)) (entmod (subst (list 10 40.0 30.0 0.0) (assoc 10 g) g)) (princ))"
            );

            Assert.Equal("(0, 0) (36.875, 30) (39.375, 30)", Shown(Inside()));
            Run(session, "UNDO", "B");
            Assert.Equal("(0, 0) (17.5, 20) (20, 20)", Shown(Inside()));
        }

        [Theory]
        [InlineData("COPY")]
        [InlineData("-ARRAY")]
        public void ACopyOfAnUnfitPair_IsMadeToFit_AndTheSourceStays(string command)
        {
            CadCommandSession session = Unfit();
            string[] both = { Note(session.Document).Handle, Leaders(session.Document).Single().Handle };

            if (command == "COPY")
            {
                Run(session, "COPY", both, Enter, P(0, 0), P(50, 0), Enter);
            }
            else
            {
                Run(session, "-ARRAY", both, Enter, "R", "1", "2", "50");
            }

            Assert.Equal(
                new[] { "(0, 0) (15.5, 25) (18, 25)", "(50, 0) (67.5, 20) (70, 20)" },
                Leaders(session.Document).Select(Shown).ToArray()
            );
            Run(session, "U");
            Assert.Equal("(0, 0) (15.5, 25) (18, 25)", Shown(Leaders(session.Document).Single()));
        }

        // Words standing left of the end by their left edge: their width says where the end is. A leader made with another
        // font's width is copied as it is, as AutoCAD 2021 moved none of its samples' 406 leaders by copying them.
        [Fact]
        public void ACopyKeepsTheWidthTheLeaderWasMadeWith()
        {
            CadCommandSession session = Start();
            Run(session, "(setvar \"DIMTAD\" 1)");
            Run(session, "LEADER", P(0, 0), P(20, 20), Enter, "ABC", Enter);
            DxfMText note = Note(session.Document);
            Run(session, "MOVE", new[] { note.Handle }, Enter, P(0, 0), P(-60, 0));
            Run(
                session,
                "(progn (setq g (entget " + Handle(note) + ")) (entmod (subst (cons 71 4) (assoc 71 g) g)) (princ))"
            );
            DxfLeader leader = Leaders(session.Document).Single();
            session.Feed(
                "(progn (setq g (entget "
                    + Handle(leader)
                    + ") h nil) (foreach x g (if (and (= (car x) 10) (/= (cadr x) 0.0)) (setq x (list 10 (+ (cadr x) 5) (caddr x) 0.0)))"
                    + " (if (= (car x) 41) (setq x (cons 41 (+ (cdr x) 5)))) (setq h (cons x h))) (entmod (reverse h)) (princ))"
            );
            var made = Enumerable.Range(0, leader.NumVertices).Select(leader.VertexAt).ToArray();

            Run(session, "COPY", new[] { note.Handle, leader.Handle }, Enter, P(0, 0), P(0, 100), Enter);

            DxfLeader copy = Leaders(session.Document).Last();
            Assert.Equal(made.Length, copy.NumVertices);

            for (int i = 0; i < made.Length; i++)
            {
                Assert.True(
                    copy.VertexAt(i).DistanceTo(made[i] + new GeoVector3(0, 100, 0)) < 1e-3,
                    Shown(copy) + " of " + Shown(leader)
                );
            }
        }

        // AutoCAD 2021 on a DXF whose note another program moved by (7, 3), the leader and its width left as they were:
        // every copy of the pair ended at (27, 23) with its hook from (24.5, 23), and so did a leader put in a group that is
        // there (C47 review).
        [Theory]
        [InlineData("ARRAYPATH")]
        [InlineData("COPYTOLAYER")]
        [InlineData("GROUPADD")]
        public void APairWhoseNoteAnotherProgramMoved_IsMadeToFitByWhatElseCopiesOrGroupsIt(string how)
        {
            CadCommandSession session = Words();
            DxfMText note = Note(session.Document);
            DxfLeader leader = Leaders(session.Document).Single();
            note.Location += new GeoVector3(7, 3, 0);
            string[] both = { note.Handle, leader.Handle };

            switch (how)
            {
                case "ARRAYPATH":
                    Run(session, "LINE", P(0, -600), P(0, -100), Enter);
                    string path = session.Document.ModelSpace.Block.OfType<DxfLine>().Single().Handle;
                    Run(session, "ARRAYASSOCIATIVITY", "0");
                    Run(session, "ARRAYPATH", both, Enter, P(0, -550), Enter);
                    break;
                case "COPYTOLAYER":
                    Run(session, "-LAYER", "N", "L2", Enter);
                    Run(session, "COPYTOLAYER", both, Enter, "L2", Enter);
                    break;
                default:
                    Run(session, "LINE", P(0, -500), P(10, -500), Enter);
                    string line = session.Document.ModelSpace.Block.OfType<DxfLine>().Single().Handle;
                    Run(session, "-GROUP", "C", "G2", "", new[] { line }, Enter);
                    Run(session, "-GROUP", "A", "G2", both, Enter);
                    break;
            }

            DxfLeader made = Leaders(session.Document).Last();
            GeoPoint3 first = made.VertexAt(0);
            Assert.Equal(
                "(24.5, 23) (27, 23)",
                string.Join(
                    " ",
                    Enumerable
                        .Range(1, made.NumVertices - 1)
                        .Select(made.VertexAt)
                        .Select(v => FormattableString.Invariant($"({v.X - first.X:0.###}, {v.Y - first.Y:0.###})"))
                )
            );
        }

        [Theory]
        [InlineData("GROUP")]
        [InlineData("XDATA")]
        public void GroupingOrExtendedDataOnTheNote_MakesAnUnfitLeaderAgain(string how)
        {
            CadCommandSession session = Unfit();
            DxfMText note = Note(session.Document);
            Run(session, "UNDO", "M");

            if (how == "GROUP")
            {
                Run(session, "-GROUP", "C", "G1", "", new[] { note.Handle }, Enter);
            }
            else
            {
                session.Feed(
                    "(progn (regapp \"C47\") (entmod (append (entget "
                        + Handle(note)
                        + ") (list (list -3 (list \"C47\" (cons 1000 \"a\")))))) (princ))"
                );
            }

            Assert.Equal("(0, 0) (17.5, 20) (20, 20)", Shown(Leaders(session.Document).Single()));
            Run(session, "UNDO", "B");
            Assert.Equal("(0, 0) (15.5, 25) (18, 25)", Shown(Leaders(session.Document).Single()));
        }

        // AutoCAD 2021: the context of 1:2 of a tolerance stood at (-40, 30), and the leader of that scale ended at its right
        // edge there, the frame twice as wide; a block's at (35, 225) took the end to (30, 225) by its offset of (-5, 0).
        // The library makes no TOLERANCE annotative, so its drawing is made from the block's: the same contexts, a frame's groups.
        [Theory]
        [InlineData("INSERT", 3000)]
        [InlineData("TOLERANCE", 3000)]
        [InlineData("TOLERANCE", -3000)]
        public void AnAnnotativeNote_TakesTheLeaderOfEachScaleFromItsPlaceThere(string kind, double x)
        {
            CadDocument document = AnnotativeDimensionTests.Scaled(true);
            CadCommandSession session = Start(document);
            DxfEntity note = null;
            var leader = new DxfLeader();
            CadEditResult made = document.ApplyEdit("TEST", Array.Empty<CadEditRecord>(), s =>
            {
                var block = new DxfBlockTableRecord { Name = "AB" };
                s.Database.BlockTable.Add(block);
                block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 2));
                block.Annotative = DxfAnnotativeStates.True;
                var insert = new DxfBlockReference(new GeoPoint3(2000, 1000, 0), block);
                note = insert;
                s.Append(document.ModelSpace, note);
                note.Annotative = DxfAnnotativeStates.True;
                leader.AppendVertex(new GeoPoint3(0, 0, 0));
                leader.AppendVertex(new GeoPoint3(1000, 1000, 0));
                s.Append(document.ModelSpace, leader);
                leader.DimensionStyleName = "Annotative";
                leader.Annotation = note;
                CadLeaderNotes.KeepBlockOffset(leader, insert);
                leader.Annotative = DxfAnnotativeStates.True;
            });
            Assert.True(made.Succeeded, made.Message);
            // A reference of an annotative block is given its context of the current scale first.
            Run(session, "-OBJECTSCALE", new[] { note.Handle }, Enter, "Add", "1:50", Enter);
            Run(session, "-OBJECTSCALE", new[] { leader.Handle, note.Handle }, Enter, "Add", "1:100", Enter);
            string path = Path.Combine(_folder, "scales.dxf");
            session.Document.SaveAs(path);

            if (kind == "TOLERANCE")
            {
                MakeFrame(path, note.Handle);
            }

            // The note of 1:100 is stood elsewhere in the DXF, as c47 moved AutoCAD's before it read it.
            string type =
                kind == "TOLERANCE" ? "ACDB_FCFOBJECTCONTEXTDATA_CLASS" : "ACDB_BLKREFOBJECTCONTEXTDATA_CLASS";
            MoveContext(path, type, "1:100", x.ToString(), "2000");
            session = Start(CadDocument.Open(path));
            document = session.Document;
            leader = Leaders(document).Single();
            note = leader.Annotation;
            Assert.Equal(
                kind == "TOLERANCE" ? "TOLERANCE" : "INSERT",
                note.GetType() == typeof(DxfTolerance) ? "TOLERANCE" : "INSERT"
            );

            Run(session, "CHPROP", new[] { note.Handle }, Enter, "_C", "1", Enter);

            GeoPoint3 End(bool isDefault)
            {
                List<GeoPoint3> points = CadAnnotativeLeaders
                    .Scales(leader)
                    .Single(p => p.IsDefault == isDefault)
                    .Points;
                return points[points.Count - 1];
            }

            if (kind == "INSERT")
            {
                Assert.True(End(false).DistanceTo(new GeoPoint3(2000, 2000, 0)) < 1e-3, End(false).ToString());
                Assert.True(End(true).DistanceTo(new GeoPoint3(1000, 1000, 0)) < 1e-3, End(true).ToString());
                return;
            }

            // Right of the arrow the frame is met at its point; left of it at its other edge, its width at that scale.
            double width = x > 0 ? 0.0 : 2.0 * leader.AnnoHeight;
            Assert.True(x > 0 || width > 0.1, "Width " + width);
            Assert.True(End(false).DistanceTo(new GeoPoint3(x + width, 2000, 0)) < 1e-3, End(false) + " " + width);
            Assert.True(End(true).DistanceTo(new GeoPoint3(2000, 1000, 0)) < 1e-3, End(true).ToString());
        }

        // The INSERT of a handle in a DXF made a TOLERANCE, its contexts those of a frame: the point and the direction.
        private static void MakeFrame(string path, string handle)
        {
            string[] lines = File.ReadAllText(path).Replace("\r", string.Empty).Split('\n');
            var pairs = new List<(string Code, string Value)>();

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                pairs.Add((lines[i].Trim(), lines[i + 1]));
            }

            var made = new List<(string Code, string Value)>();

            for (int i = 0; i < pairs.Count; )
            {
                int end = i + 1;

                while (end < pairs.Count && pairs[end].Code != "0")
                {
                    end++;
                }

                List<(string Code, string Value)> record = pairs.GetRange(i, end - i);
                string type = record[0].Value.Trim();
                i = end;

                if (type == "INSERT" && record.Any(p => p.Code == "5" && p.Value.Trim() == handle))
                {
                    int at = record.FindIndex(p => p.Code == "100" && p.Value.Trim() == "AcDbBlockReference");
                    int data = record.FindIndex(p => p.Code == "1001");
                    record[0] = ("0", "TOLERANCE");
                    List<(string Code, string Value)> data1 =
                        data < 0 ? new List<(string, string)>() : record.GetRange(data, record.Count - data);
                    record.RemoveRange(at, record.Count - at);
                    record.AddRange(
                        new[]
                        {
                            ("100", "AcDbFcf"),
                            ("3", "Annotative"),
                            ("10", "2000.0"),
                            ("20", "1000.0"),
                            ("30", "0.0"),
                            ("1", "{\\Fgdt;j}%%v0.1"),
                            ("210", "0.0"),
                            ("220", "0.0"),
                            ("230", "1.0"),
                            ("11", "1.0"),
                            ("21", "0.0"),
                            ("31", "0.0"),
                        }
                    );
                    record.AddRange(data1);

                    if (!data1.Any(p => p.Value.Trim() == "AcadAnnotative"))
                    {
                        record.AddRange(
                            new[]
                            {
                                ("1001", "AcadAnnotative"),
                                ("1000", "AnnotativeData"),
                                ("1002", "{"),
                                ("1070", "1"),
                                ("1070", "1"),
                                ("1002", "}"),
                            }
                        );
                    }
                }
                else if (type == "ACDB_BLKREFOBJECTCONTEXTDATA_CLASS")
                {
                    record[0] = ("0", "ACDB_FCFOBJECTCONTEXTDATA_CLASS");
                    record.RemoveAll(p => p.Code == "50" || p.Code == "41" || p.Code == "42" || p.Code == "43");
                    record.AddRange(new[] { ("11", "1.0"), ("21", "0.0"), ("31", "0.0") });
                }

                made.AddRange(record);
            }

            File.WriteAllText(path, string.Join("\n", made.Select(p => p.Code + "\n" + p.Value)) + "\n");
        }

        // Sets 10 and 20 of the context of one type and scale in a DXF.
        private static void MoveContext(string path, string type, string scale, string x, string y)
        {
            string[] lines = File.ReadAllText(path).Replace("\r", string.Empty).Split('\n');
            // The handle of the SCALE of that name, its 5 before its 300.
            string record = null;
            string handle = null;

            for (int i = 0; i + 1 < lines.Length && handle == null; i += 2)
            {
                if (lines[i].Trim() == "5")
                {
                    record = lines[i + 1].Trim();
                }
                else if (lines[i].Trim() == "300" && lines[i + 1].Trim() == scale)
                {
                    handle = record;
                }
            }

            bool inside = false;
            bool mine = false;
            int moved = 0;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();

                if (code == "0")
                {
                    inside = lines[i + 1].Trim() == type;
                    mine = false;
                }
                else if (inside && code == "340" && lines[i + 1].Trim() == handle)
                {
                    mine = true;
                }
                else if (mine && (code == "10" || code == "20"))
                {
                    lines[i + 1] = code == "10" ? x : y;
                    moved++;
                }
            }

            Assert.Equal(2, moved);
            File.WriteAllText(path, string.Join("\n", lines));
        }
    }
}
