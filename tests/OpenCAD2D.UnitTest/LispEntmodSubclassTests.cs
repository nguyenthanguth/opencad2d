using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What <c>entmod</c> writes is a DXF AutoCAD 2021 opens: a group <c>entget</c> filled in by default is not written when the
    /// list gives it back, and a new group goes into its subclass. A group of <c>AcDbText</c> written after
    /// <c>AcDbAttributeDefinition</c> made AutoCAD discard the whole drawing ("Unexpected DXF group code: 50").
    /// </summary>
    public sealed class LispEntmodSubclassTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static readonly string[] Makers =
        {
            "(entmake '((0 . \"BLOCK\") (2 . \"DOOR\") (70 . 2) (10 0.0 0.0 0.0)))",
            "(entmake '((0 . \"ATTDEF\") (10 10.0 10.0 0.0) (40 . 5.0) (1 . \"def\") (3 . \"Prompt?\") (2 . \"TAGA\") (70 . 0)))",
            "(entmake '((0 . \"ENDBLK\")))",
            "(entmake '((0 . \"INSERT\") (66 . 1) (2 . \"DOOR\") (10 100.0 100.0 0.0)))",
            "(entmake '((0 . \"ATTRIB\") (10 110.0 110.0 0.0) (40 . 5.0) (1 . \"va\") (2 . \"TAGA\") (70 . 0)))",
            "(entmake '((0 . \"SEQEND\")))",
            "(setq att (entnext (entlast)) def (entnext (tblobjname \"BLOCK\" \"DOOR\")))",
            "(setq def (tblobjname \"BLOCK\" \"DOOR\"))",
            "(entmake '((0 . \"TEXT\") (10 0.0 200.0 0.0) (40 . 5.0) (1 . \"text\")))",
            "(setq txt (entlast))",
            "(entmake '((0 . \"MTEXT\") (100 . \"AcDbEntity\") (100 . \"AcDbMText\") (10 0.0 230.0 0.0) (40 . 5.0) (41 . 100.0) (1 . \"mtext\")))",
            "(setq mtx (entlast))",
            "(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 900.0 0.0 0.0)))",
            "(setq lin (entlast))",
            "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 3) (70 . 0) (10 0.0 250.0) (10 10.0 260.0) (42 . 0.5) (10 20.0 250.0)))",
            "(setq pl (entlast))",
            "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (70 . 8) (71 . 3) (72 . 8) (73 . 4) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (10 0.0 390.0 0.0) (10 5.0 400.0 0.0) (10 15.0 380.0 0.0) (10 20.0 390.0 0.0)))",
            "(setq spl (entlast))",
        };

        private static CadCommandSession Made()
        {
            var session = new CadCommandSession(CadDocument.From(new DxfDatabase("AC1032"), "em1.dxf"));

            foreach (string form in Makers)
            {
                session.Feed(form);
            }

            // The attribute definition is the first entity of its block.
            session.Feed("(setq def (cdr (assoc -2 (entget (tblobjname \"BLOCK\" \"DOOR\")))))");
            return session;
        }

        /// <summary>The groups of the record of a handle in the drawing as it would be saved, numbers read as numbers.</summary>
        private static List<string> Record(CadCommandSession session, string name)
        {
            string handle = Ask(session, "(cdr (assoc 5 (entget " + name + ")))").Trim('"');

            using (var stream = new MemoryStream())
            {
                session.Document.Database.Save(stream);
                string[] lines = Encoding.UTF8.GetString(stream.ToArray()).Replace("\r", string.Empty).Split('\n');
                var record = new List<string>();
                var found = new List<string>();

                for (int i = 0; i + 1 < lines.Length; i += 2)
                {
                    if (lines[i].Trim() == "0")
                    {
                        if (found.Count == 0 && record.Contains("5=" + handle))
                        {
                            found = record;
                        }

                        record = new List<string>();
                    }

                    record.Add(lines[i].Trim() + "=" + lines[i + 1].Trim());
                }

                Assert.NotEmpty(found);
                return found;
            }
        }

        private static string Ask(CadCommandSession session, string form)
        {
            session.Feed(form);
            return session.History[session.History.Count - 1];
        }

        private static void Modify(CadCommandSession session, string form)
        {
            session.Feed("(if " + form + " \"yes\" \"no\")");
            Assert.Equal("\"yes\"", session.History[session.History.Count - 1]);
        }

        [Theory]
        [InlineData("def")]
        [InlineData("att")]
        [InlineData("txt")]
        [InlineData("mtx")]
        [InlineData("lin")]
        [InlineData("pl")]
        [InlineData("spl")]
        public void EntmodOfTheListAsItIs_InAnyOrder_LeavesTheRecordAsItWas(string name)
        {
            foreach (
                string list in new[]
                {
                    "(entget N)",
                    "(reverse (entget N))",
                    "(vl-sort (entget N) '(lambda (a b) (< (car a) (car b))))",
                    "(vl-remove-if '(lambda (p) (= (car p) 100)) (entget N))",
                }
            )
            {
                CadCommandSession session = Made();
                List<string> before = Record(session, name);
                session.Feed("(entmod " + list.Replace("N", name) + ")");
                Assert.Equal(before, Record(session, name));
            }
        }

        [Theory]
        [InlineData("def", "AcDbAttributeDefinition")]
        [InlineData("att", "AcDbAttribute")]
        public void EntmodThatAddsExtendedData_KeepsTheTextGroupsInAcDbText(string name, string tail)
        {
            CadCommandSession session = Made();
            session.Feed("(regapp \"MYAPP\")");
            List<string> before = Record(session, name);
            Modify(session, "(entmod (append (entget " + name + ") '((-3 (\"MYAPP\" (1000 . \"keep\"))))))");
            List<string> after = Record(session, name);
            Assert.Contains(after, g => g == "100=" + tail);
            Assert.Equal(before.Concat(new[] { "1001=MYAPP", "1000=keep" }), after);
        }

        [Theory]
        [InlineData("def", "(50 . 0.25)", "50=", "AcDbText", "AcDbAttributeDefinition")]
        [InlineData("def", "(7 . \"Standard\")", null, null, null)]
        [InlineData("def", "(41 . 0.75)", "41=0.75", "AcDbText", "AcDbAttributeDefinition")]
        [InlineData("def", "(210 0.0 0.0 -1.0)", "230=-1", "AcDbText", "AcDbAttributeDefinition")]
        [InlineData("att", "(51 . 0.125)", "51=", "AcDbText", "AcDbAttribute")]
        [InlineData("txt", "(50 . 0.25)", "50=", "AcDbText", null)]
        public void EntmodOfAGroupTheRecordLacks_PutsItInItsSubclass(
            string name,
            string change,
            string written,
            string from,
            string to
        )
        {
            CadCommandSession session = Made();
            List<string> before = Record(session, name);
            string code = change.Substring(1, change.IndexOf(' ') - 1);
            Modify(
                session,
                "(entmod (subst '" + change + " (assoc " + code + " (entget " + name + ")) (entget " + name + ")))"
            );
            List<string> after = Record(session, name);

            if (written == null)
            {
                Assert.Equal(before, after);
                return;
            }

            int at = after.FindIndex(g => g.StartsWith(written, StringComparison.Ordinal));
            Assert.True(at > after.IndexOf("100=" + from), string.Join(" ", after));

            if (to != null)
            {
                Assert.True(at < after.IndexOf("100=" + to), string.Join(" ", after));
            }
        }

        [Fact]
        public void EntmodOfAListTurnedEndForEnd_WritesNothingOfItsReactors()
        {
            CadCommandSession session = Made();
            session.Feed("(vlax-ldata-put lin \"KEPT\" 1)");
            List<string> before = Record(session, "lin");
            Assert.Contains(before, g => g.StartsWith("360=", StringComparison.Ordinal));
            session.Feed("(entmod (reverse (entget lin)))");
            Assert.Equal(before, Record(session, "lin"));
        }

        [Fact]
        public void EntmodOfAWipeoutAsItIs_KeepsItsPointsOfTwoCoordinates()
        {
            CadCommandSession session = Made();

            foreach (string line in new[] { "_.WIPEOUT", "0,500", "20,500", "20,520", "" })
            {
                session.Feed(line);
            }

            session.Feed("(setq wip (entlast))");
            List<string> before = Record(session, "wip");
            Modify(session, "(entmod (entget wip))");
            Assert.Equal(before, Record(session, "wip"));
        }

        [Fact]
        public void EntmodOfTheVerticalJustificationOfAText_BringsTheSecondMarker()
        {
            CadCommandSession session = Made();
            Modify(session, "(entmod (subst '(73 . 2) (assoc 73 (entget txt)) (entget txt)))");
            List<string> after = Record(session, "txt");
            Assert.Equal(2, after.Count(g => g == "100=AcDbText"));
            Assert.True(
                after.LastIndexOf("100=AcDbText") < after.FindIndex(g => g.StartsWith("73=", StringComparison.Ordinal))
            );
        }

        [Fact]
        public void EntmodOfAnLwpolylinesVerticesInAnotherOrder_StillChangesThem()
        {
            CadCommandSession session = Made();

            // The vertices turned end for end, each with its own groups: the list is in entget's order, the values are not.
            session.Feed("(defun vert (e) (vl-remove-if-not '(lambda (p) (member (car p) '(10 40 41 42 91))) e))");
            session.Feed("(defun part (l i n) (if (> n 0) (cons (nth i l) (part l (1+ i) (1- n)))))");
            session.Feed(
                "(setq e (entget pl) v (vert e) rest (vl-remove-if '(lambda (p) (member (car p) '(10 40 41 42 91))) e))"
            );
            Modify(session, "(entmod (append rest (part v 10 5) (part v 5 5) (part v 0 5)))");
            Assert.Equal("20.0", Ask(session, "(car (cdr (assoc 10 (entget pl))))"));
        }

        [Fact]
        public void EntmodThatWouldMakeTheKnotsOfASplineFall_IsNil()
        {
            CadCommandSession session = Made();
            List<string> before = Record(session, "spl");
            session.Feed("(setq e (entget spl) n -1)");
            session.Feed("(setq e (mapcar '(lambda (p) (if (= (car p) 40) (cons 40 (- 8.0 (setq n (1+ n)))) p)) e))");
            Assert.Equal("nil", Ask(session, "(entmod e)"));
            Assert.Equal(before, Record(session, "spl"));
        }

        [Fact]
        public void EntmodThatGivesAMinsertANewNormal_AddsNoMarkerOfAClassItLacks()
        {
            CadCommandSession session = Made();
            session.Feed("(entmake '((0 . \"BLOCK\") (2 . \"PLAIN\") (70 . 0) (10 0.0 0.0 0.0)))");
            session.Feed("(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 1.0 1.0 0.0)))");
            session.Feed("(entmake '((0 . \"ENDBLK\")))");

            foreach (string line in new[] { "_.MINSERT", "PLAIN", "300,300", "1", "1", "0", "2", "3", "20", "30" })
            {
                session.Feed(line);
            }

            session.Feed("(setq min (entlast))");
            Assert.Contains(Record(session, "min"), g => g == "100=AcDbMInsertBlock");
            Modify(session, "(entmod (subst '(210 0.0 0.0 -1.0) (assoc 210 (entget min)) (entget min)))");
            List<string> after = Record(session, "min");
            Assert.Contains(after, g => g.StartsWith("230=-1", StringComparison.Ordinal));
            Assert.DoesNotContain(after, g => g == "100=AcDbBlockReference");
        }

        [Theory]
        [InlineData("(vl-remove-if '(lambda (p) (= (car p) 42)) e)", "42=")]
        [InlineData(
            "(append (vl-remove-if '(lambda (p) (member (car p) '(10 40 41 42 91))) e) (vl-remove-if-not '(lambda (p) (= (car p) 10)) e))",
            "42="
        )]
        public void EntmodOfALwpolylineWithItsBulgesRemoved_TakesThemOut(string list, string gone)
        {
            CadCommandSession session = Made();
            session.Feed("(setq e (entget pl))");
            Assert.Contains(Record(session, "pl"), g => g.StartsWith(gone, StringComparison.Ordinal));
            Modify(session, "(entmod " + list + ")");
            Assert.DoesNotContain(Record(session, "pl"), g =>
                g.StartsWith(gone, StringComparison.Ordinal) && g != gone + "0.0"
            );
        }

        [Fact]
        public void EntmodOfAnMTextWithItsChunksRemoved_ShortensItsWords()
        {
            CadCommandSession session = Made();
            session.Feed("(setq long \"\") (repeat 25 (setq long (strcat long \"abcdefghij\")))");
            session.Feed(
                "(entmake (list '(0 . \"MTEXT\") '(100 . \"AcDbEntity\") '(100 . \"AcDbMText\") '(10 0.0 700.0 0.0) '(40 . 5.0) (cons 3 long) '(1 . \"tail\")))"
            );
            session.Feed("(setq mtx (entlast))");
            Assert.Contains(Record(session, "mtx"), g => g.StartsWith("3=", StringComparison.Ordinal));
            Modify(session, "(entmod (vl-remove-if '(lambda (p) (= (car p) 3)) (entget mtx)))");
            Assert.DoesNotContain(Record(session, "mtx"), g => g.StartsWith("3=", StringComparison.Ordinal));
        }

        [Fact]
        public void EntmodOfOnlyTheNormalOfAnMText_TurnsItsDirectionWithIt()
        {
            CadCommandSession session = Made();
            Modify(session, "(entmod (subst '(210 0.0 0.0 -1.0) (assoc 210 (entget mtx)) (entget mtx)))");
            Assert.Equal("(-1.0 0.0 0.0)", Ask(session, "(cdr (assoc 11 (entget mtx)))"));
            Assert.Equal("0.0", Ask(session, "(cdr (assoc 50 (entget mtx)))"));
        }

        /// <summary>An MTEXT of R2018 in columns holds them, and a copy of its placing, in an embedded object (101).</summary>
        private static CadCommandSession InColumns()
        {
            CadCommandSession session = Made();
            session.Feed("(setq col (entlast))");
            string handle = Ask(session, "(cdr (assoc 5 (entget mtx)))").Trim('"');
            ((DxfMText)session.Document.FindEntity(handle)).SetDynamicColumns(40.0, 5.0, true);
            return session;
        }

        private static List<string> Embedded(List<string> record) =>
            record.SkipWhile(g => g != "101=Embedded Object").ToList();

        [Fact]
        public void EntgetOfAnMTextInColumns_ListsNothingOfItsEmbeddedObject()
        {
            CadCommandSession session = InColumns();
            Assert.NotEmpty(Embedded(Record(session, "mtx")));
            Assert.Equal("nil", Ask(session, "(assoc 101 (entget mtx))"));
            Assert.Equal("nil", Ask(session, "(assoc 44 (cdr (member (assoc 44 (entget mtx)) (entget mtx))))"));
        }

        [Fact]
        public void EntmodThatMovesAnMTextInColumns_KeepsItsEmbeddedObjectAsMoveDoes()
        {
            CadCommandSession session = InColumns();
            CadCommandSession moved = InColumns();
            string handle = Ask(moved, "(cdr (assoc 5 (entget mtx)))").Trim('"');
            ((DxfMText)moved.Document.FindEntity(handle)).TransformBy(
                GeometryHelper.Geometry.GeoTransform3.Translation(new GeometryHelper.Geometry.GeoVector3(7.0, 9.0, 0.0))
            );
            Modify(session, "(entmod (subst '(10 7.0 239.0 0.0) (assoc 10 (entget mtx)) (entget mtx)))");
            Assert.Equal(Embedded(Record(moved, "mtx")), Embedded(Record(session, "mtx")));
        }

        [Fact]
        public void EntmodOfAnMTextInColumnsAsItIs_LeavesItAsItWas()
        {
            CadCommandSession session = InColumns();
            List<string> before = Record(session, "mtx");
            Modify(session, "(entmod (entget mtx))");
            Assert.Equal(before, Record(session, "mtx"));
        }

        [Fact]
        public void EntmakeOfTheListOfAnMTextInColumns_MakesOneWithNoEmbeddedObject()
        {
            CadCommandSession session = InColumns();
            Assert.Equal("nil", Ask(session, "(assoc 101 (entget (progn (entmake (entget mtx)) (entlast))))"));
            session.Feed("(setq copy (entlast))");
            Assert.Empty(Embedded(Record(session, "copy")));
        }

        [Fact]
        public void EntmodOfASplineOfFitPointsWithFallingKnots_RefitsIt()
        {
            CadCommandSession session = Made();
            session.Feed(
                "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (71 . 3) (74 . 3) (11 0.0 0.0 0.0) (11 10.0 5.0 0.0) (11 20.0 0.0 0.0)))"
            );
            session.Feed("(setq fit (entlast))");
            string before = Ask(session, "(cdr (member (assoc 100 (entget fit)) (entget fit)))");
            session.Feed("(setq e (entget fit) n -1)");
            session.Feed("(setq e (mapcar '(lambda (p) (if (= (car p) 40) (cons 40 (- 100.0 (setq n (1+ n)))) p)) e))");
            Assert.NotEqual("nil", Ask(session, "(entmod e)"));
            Assert.Equal(before, Ask(session, "(cdr (member (assoc 100 (entget fit)) (entget fit)))"));
        }

        [Fact]
        public void EntmodOfAListTurnedEndForEndWithAVertexChanged_WritesTheVerticesForwards()
        {
            CadCommandSession session = Made();
            Modify(session, "(entmod (reverse (subst '(10 1.0 251.0) (assoc 10 (entget pl)) (entget pl))))");
            Assert.Equal("(1.0 251.0)", Ask(session, "(cdr (assoc 10 (entget pl)))"));
        }

        [Fact]
        public void EntmodOfAListWithItsNamePutLast_LeavesTheVerticesInTheirOrder()
        {
            CadCommandSession session = Made();
            List<string> before = Record(session, "pl");
            Modify(session, "(entmod (append (cdr (entget pl)) (list (assoc -1 (entget pl)))))");
            Assert.Equal(before, Record(session, "pl"));
        }

        [Fact]
        public void EntmodOfAShortListOfTheVerticesInAnotherOrder_WritesThemInThatOrder()
        {
            CadCommandSession session = Made();
            Modify(
                session,
                "(entmod (append (list (assoc -1 (entget pl))) (reverse (vl-remove-if-not '(lambda (p) (= (car p) 10)) (entget pl))) '((70 . 0))))"
            );
            Assert.Equal("(20.0 250.0)", Ask(session, "(cdr (assoc 10 (entget pl)))"));
        }

        [Theory]
        [InlineData("(entget fit)")]
        [InlineData("(append (entget fit) '((62 . 1)))")]
        public void EntmodThatChangesNothingThatPlacesAFitText_DoesNotLayItOutAgain(string list)
        {
            CadCommandSession session = Made();
            session.Feed(
                "(entmake '((0 . \"TEXT\") (10 0.0 600.0 0.0) (40 . 5.0) (1 . \"fit\") (72 . 5) (11 100.0 600.0 0.0)))"
            );
            session.Feed("(setq fit (entlast))");
            string handle = Ask(session, "(cdr (assoc 5 (entget fit)))").Trim('"');
            ((DxfDBText)session.Document.FindEntity(handle)).WidthFactor = 2.0;
            Modify(session, "(entmod " + list + ")");
            Assert.Equal("2.0", Ask(session, "(cdr (assoc 41 (entget fit)))"));
        }

        [Fact]
        public void EntmakeOfAHatchListSortedByCode_IsNil()
        {
            CadCommandSession session = Made();
            string head = "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") ";
            string elevation = "(10 0.0 0.0 0.0) (210 0.0 0.0 1.0) ";
            string loop = "(92 . 2) (72 . 0) (73 . 1) (93 . 3) (10 0.0 0.0) (10 10.0 0.0) (10 10.0 10.0) (97 . 0) ";
            string proper =
                head
                + elevation
                + "(2 . \"SOLID\") (70 . 1) (71 . 0) (91 . 1) "
                + loop
                + "(75 . 0) (76 . 1) (98 . 0)))";
            string sorted =
                head
                + "(2 . \"SOLID\") "
                + elevation
                + "(10 0.0 0.0) (10 10.0 0.0) (10 10.0 10.0) (70 . 1) (71 . 0) (72 . 0) (73 . 1) (75 . 0) (76 . 1) (91 . 1) (92 . 2) (93 . 3) (97 . 0) (98 . 0)))";
            Assert.NotEqual("nil", Ask(session, proper));
            Assert.Equal("nil", Ask(session, sorted));
        }
    }
}
