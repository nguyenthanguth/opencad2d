using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>entmake</c> and <c>entmakex</c> of a SCALE, a DICTIONARYVAR, a MLINESTYLE, a GROUP and a MATERIAL, with the defaults
    /// and refusals AutoCAD 2021's console gave (2026-12-22), and the same objects nil where AutoCAD or the files cannot hold
    /// them.
    /// </summary>
    public sealed class Me2EntmakeObjectTests : IDisposable
    {
        // Ends the routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Metric()
        {
            CadCommandSession session = Session(CadDocument.From(CadTemplate.CreateMetric(), "me2.dxf"));
            Value(session, "(setq a (entmakex '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0))))");
            Value(session, "(setq b (entmakex '((0 . \"LINE\") (10 0.0 1.0 0.0) (11 10.0 1.0 0.0))))");
            Value(session, "(defun dict (n) (cdr (assoc -1 (dictsearch (namedobjdict) n))))");
            Value(session, "(defun rest (l) (while (/= (car (car l)) 100) (setq l (cdr l))) l)");
            Value(
                session,
                "(defun mk (type marker body) (entmakex (append (list (cons 0 type) (cons 100 marker)) body)))"
            );

            // A new drawing of ours has no dictionary for multiline styles or materials, as AutoCAD's template has.
            foreach (string name in new[] { "ACAD_MLINESTYLE", "ACAD_MATERIAL" })
            {
                Value(
                    session,
                    $"(if (not (dict \"{name}\")) (dictadd (namedobjdict) \"{name}\" (mk \"DICTIONARY\" \"AcDbDictionary\" nil)))"
                );
            }

            return session;
        }

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        // The scripts make each object, add it to its dictionary and read it back.
        private static void MakeAll(CadCommandSession session)
        {
            Value(
                session,
                "(setq sc (mk \"SCALE\" \"AcDbScale\" '((70 . 0) (300 . \"1:7\") (140 . 1.0) (141 . 7.0) (290 . 0))))"
            );
            Value(session, "(dictadd (dict \"ACAD_SCALELIST\") \"X1\" sc)");
            Value(session, "(setq dv (mk \"DICTIONARYVAR\" \"DictionaryVariables\" '((1 . \"abc\"))))");
            Value(session, "(dictadd (dict \"AcDbVariableDictionary\") \"MYVAR\" dv)");
            Value(
                session,
                "(setq ml (mk \"MLINESTYLE\" \"AcDbMlineStyle\" '((2 . \"TWO\") (71 . 2) (49 . 1.0) (62 . 1) (6 . \"Continuous\") (49 . -1.0))))"
            );
            Value(session, "(dictadd (dict \"ACAD_MLINESTYLE\") \"TWO\" ml)");
            Value(session, "(setq gr (mk \"GROUP\" \"AcDbGroup\" (list '(300 . \"d\") (cons 340 a) (cons 340 b))))");
            Value(session, "(dictadd (dict \"ACAD_GROUP\") \"G1\" gr)");
            Value(
                session,
                "(setq mt (mk \"MATERIAL\" \"AcDbMaterial\" '((1 . \"STEEL\") (2 . \"grey\") (40 . 0.5) (90 . 5))))"
            );
            Value(session, "(dictadd (dict \"ACAD_MATERIAL\") \"STEEL\" mt)");
        }

        private static readonly string[] Lists =
        {
            "(rest (entget (cdr (assoc -1 (dictsearch (dict \"ACAD_SCALELIST\") \"X1\")))))",
            "(rest (entget (cdr (assoc -1 (dictsearch (dict \"AcDbVariableDictionary\") \"MYVAR\")))))",
            "(rest (entget (cdr (assoc -1 (dictsearch (dict \"ACAD_MLINESTYLE\") \"TWO\")))))",
            "(rest (entget (cdr (assoc -1 (dictsearch (dict \"ACAD_GROUP\") \"G1\")))))",
            "(mapcar '(lambda (c) (assoc c (entget (cdr (assoc -1 (dictsearch (dict \"ACAD_MATERIAL\") \"STEEL\")))))) '(1 2 40))",
        };

        [Fact]
        public void EachObjectIsListedAsAutoCadGivesIt()
        {
            CadCommandSession session = Metric();
            MakeAll(session);

            Assert.Equal(
                "((100 . \"AcDbScale\") (70 . 0) (300 . \"1:7\") (140 . 1.0) (141 . 7.0) (290 . 0))",
                Value(session, Lists[0])
            );
            Assert.Equal("((100 . \"DictionaryVariables\") (280 . 0) (1 . \"abc\"))", Value(session, Lists[1]));
            Assert.Equal(
                "((100 . \"AcDbMlineStyle\") (2 . \"TWO\") (70 . 0) (3 . \"\") (62 . 256) (51 . 1.5708) (52 . 1.5708) (71 . 2) "
                    + "(49 . 1.0) (62 . 1) (6 . \"Continuous\") (49 . -1.0) (62 . 0) (6 . \"Continuous\"))",
                Value(session, Lists[2])
            );
            Assert.StartsWith(
                "((100 . \"AcDbGroup\") (300 . \"d\") (70 . 0) (71 . 1) (340 . <Entity name:",
                Value(session, Lists[3])
            );
            Assert.Equal(
                "(\"grey\" 0.5 -1040187392 127)",
                Value(session, "(mapcar '(lambda (c) (cdr (assoc c (entget mt)))) '(2 40 90 94))")
            );
        }

        [Fact]
        public void AGroupMadeIsAGroupOfTheDrawingAndItsMembersSayIt()
        {
            CadCommandSession session = Metric();
            MakeAll(session);

            DxfGroup group = session.Document.Database.GroupDictionary.Select(e => e.Value).OfType<DxfGroup>().Single();
            Assert.Equal(2, group.NumEntities);
            Assert.Equal("T", Value(session, "(if (member (cons 330 gr) (entget a)) T)"));
        }

        [Fact]
        public void AMultilineStylesAnglesAreRadiansInTheListAndDegreesInTheFile()
        {
            string path = Path.Combine(Path.GetTempPath(), "me2-" + Guid.NewGuid().ToString("N") + ".dxf");
            CadCommandSession session = Metric();
            MakeAll(session);

            try
            {
                session.Document.SaveAs(path);
                Assert.Contains(
                    "\nAcDbMlineStyle\n  2\nTWO\n 70\n0\n  3\n\n 62\n256\n 51\n90\n 52\n90\n",
                    File.ReadAllText(path).Replace("\r", string.Empty)
                );
            }
            finally
            {
                File.Delete(path);
            }
        }

        // AutoCAD 2021 lists the elements from the highest offset down, a later one first among equals, and takes the angles
        // from 10 to 170 degrees in entmake and in entmod.
        [Fact]
        public void AMultilineStylesElementsAreSortedAndItsAnglesLimited()
        {
            CadCommandSession session = Metric();
            Value(
                session,
                "(setq ml (mk \"MLINESTYLE\" \"AcDbMlineStyle\" '((2 . \"S\") (71 . 3) (49 . -1.0) (62 . 1) (49 . 1.0) (62 . 2) (49 . 1.0) (62 . 3))))"
            );

            Assert.Equal(
                "((1.0 . 3) (1.0 . 2) (-1.0 . 1))",
                Value(
                    session,
                    "(progn (setq r nil e (entget ml)) (while e (if (= (car (car e)) 49) (setq r (cons (cons (cdr (car e)) (cdr (cadr e))) r))) (setq e (cdr e))) (reverse r))"
                )
            );

            // A colour past 257 is the default, as AutoCAD lists it.
            Value(
                session,
                "(setq cl (mk \"MLINESTYLE\" \"AcDbMlineStyle\" '((62 . 300) (71 . 1) (49 . 0.0) (62 . 300))))"
            );
            Assert.Equal(
                "((62 . 256) (62 . 0))",
                Value(session, "(vl-remove-if-not '(lambda (g) (= (car g) 62)) (entget cl))")
            );

            foreach (string angle in new[] { "0.17", "2.97", "-1.0" })
            {
                Assert.Equal("nil", Value(session, $"(mk \"MLINESTYLE\" \"AcDbMlineStyle\" '((51 . {angle})))"));
                Assert.Equal(
                    "nil",
                    Value(session, $"(entmod (subst '(52 . {angle}) (assoc 52 (entget ml)) (entget ml)))")
                );
            }

            Assert.Equal("T", Value(session, "(if (entmod (subst '(52 . 2.0) (assoc 52 (entget ml)) (entget ml))) T)"));
            Assert.Equal("(52 . 2.0)", Value(session, "(assoc 52 (entget ml))"));
        }

        // AutoCAD 2021 keeps of a flag what it has bits for: a scale's 290 and a group's 71 are 0 or 1, a group's 70 its first
        // two bits. A DXF file with a scale's 290 of 5 is one AutoCAD does not open.
        [Theory]
        [InlineData("5", "1")]
        [InlineData("-1", "1")]
        [InlineData("0", "0")]
        public void AScalesPaperUnitsFlagIsZeroOrOneInEntmakeAndEntmod(string given, string kept)
        {
            CadCommandSession session = Metric();
            MakeAll(session);
            Value(
                session,
                $"(setq made (mk \"SCALE\" \"AcDbScale\" '((70 . 0) (300 . \"f\") (140 . 1.0) (141 . 2.0) (290 . {given}))))"
            );
            Assert.Equal(kept, Value(session, "(cdr (assoc 290 (entget made)))"));

            Value(session, $"(entmod (subst '(290 . {given}) (assoc 290 (entget sc)) (entget sc)))");
            Assert.Equal(kept, Value(session, "(cdr (assoc 290 (entget sc)))"));
        }

        [Theory]
        [InlineData(-1, "(3 1)")]
        [InlineData(2, "(2 1)")]
        [InlineData(4, "(0 1)")]
        [InlineData(5, "(1 1)")]
        [InlineData(7, "(3 1)")]
        public void AGroupsFlagsAreKeptToTheirBitsInEntmakeAndEntmod(int given, string kept)
        {
            CadCommandSession session = Metric();
            MakeAll(session);
            Value(session, "(defun flags (e) (list (cdr (assoc 70 (entget e))) (cdr (assoc 71 (entget e)))))");
            Value(session, $"(setq made (mk \"GROUP\" \"AcDbGroup\" '((70 . {given}) (71 . {given}))))");
            Assert.Equal(kept, Value(session, "(flags made)"));

            Value(session, $"(setq l (entget gr) l (subst '(70 . {given}) (assoc 70 l) l))");
            Value(session, $"(entmod (subst '(71 . {given}) (assoc 71 l) l))");
            Assert.Equal(kept, Value(session, "(flags gr)"));
        }

        // A group no dictionary holds yet is changed as AutoCAD 2021 changes it: its members, and their reactors with them,
        // without taking back what the routine drew.
        [Fact]
        public void EntmodChangesTheMembersOfAGroupNoDictionaryHoldsYet()
        {
            CadCommandSession session = Metric();
            Value(session, "(setq c (entmakex '((0 . \"LINE\") (10 0.0 2.0 0.0) (11 10.0 2.0 0.0))))");
            Value(session, "(defun in (e g) (if (member (cons 330 g) (entget e)) T))");
            Value(
                session,
                "(defun members (g) (mapcar 'cdr (vl-remove-if-not '(lambda (p) (= (car p) 340)) (entget g))))"
            );
            Value(session, "(setq g (mk \"GROUP\" \"AcDbGroup\" (list (cons 340 a) (cons 340 b))))");
            Value(
                session,
                "(defun work (/ l) (entmake '((0 . \"CIRCLE\") (10 5.0 5.0 0.0) (40 . 1.0))) (setq l (entget g)) (entmod (subst (cons 340 c) (assoc 340 l) l)))"
            );

            Assert.NotEqual("nil", Value(session, "(if (work) T)"));

            Assert.Equal("T", Value(session, "(equal (members g) (list c b))"));
            Assert.Equal("(nil T T)", Value(session, "(list (in a g) (in b g) (in c g))"));
            Assert.Equal("\"CIRCLE\"", Value(session, "(cdr (assoc 0 (entget (entlast))))"));

            Value(session, "(entmod (vl-remove-if '(lambda (p) (= (car p) 340)) (entget g)))");
            Assert.Equal("(nil nil nil nil)", Value(session, "(list (members g) (in a g) (in b g) (in c g))"));
        }

        [Theory]
        [InlineData("SCALE", "AcDbScale", "'((70 . 0) (300 . \"u\") (140 . 1.0) (141 . 2.0) (290 . 0))", 140)]
        [InlineData("DICTIONARYVAR", "DictionaryVariables", "'((1 . \"u\"))", 280)]
        [InlineData("MLINESTYLE", "AcDbMlineStyle", "'((2 . \"u\") (71 . 1) (49 . 1.0))", 62)]
        [InlineData("GROUP", "AcDbGroup", "(list (cons 340 a))", 71)]
        [InlineData("MATERIAL", "AcDbMaterial", "'((1 . \"u\"))", 40)]
        public void AnObjectNoDictionaryHoldsYetIsChangedKeptAndUndone(
            string type,
            string marker,
            string body,
            int code
        )
        {
            CadCommandSession session = Metric();
            Value(session, $"(setq o (mk \"{type}\" \"{marker}\" {body}))");
            string was = Value(session, $"(cdr (assoc {code} (entget o)))");
            // The forms after a command are a step of their own, so U takes the change back and keeps the object.
            Value(session, "(command \"_.REGEN\")");
            string now = code == 140 || code == 40 ? "3.0" : "0";
            now = was == now ? "1" : now;

            Value(session, $"(entmod (subst (cons {code} {now}) (assoc {code} (entget o)) (entget o)))");
            Assert.Equal(now, Value(session, $"(cdr (assoc {code} (entget o)))"));
            Assert.NotEqual("nil", Value(session, "(if (entdel o) T)"));
            Assert.Equal($"\"{type}\"", Value(session, "(cdr (assoc 0 (entget o)))"));

            Assert.True(session.Document.Undo());
            Assert.Equal(was, Value(session, $"(cdr (assoc {code} (entget o)))"));
            Assert.True(session.Document.Redo());
            Assert.Equal(now, Value(session, $"(cdr (assoc {code} (entget o)))"));
        }

        // AutoCAD 2021 gives the object the name of the key it is added or renamed by: a material by the key as it is typed, a
        // multiline style in ACAD_MLINESTYLE by the key in capitals; MLINE then knows the style by that name.
        [Fact]
        public void TheKeyOfAMultilineStyleOrAMaterialBecomesItsName()
        {
            CadCommandSession session = Metric();
            Value(
                session,
                "(setq ml (mk \"MLINESTYLE\" \"AcDbMlineStyle\" '((2 . \"E6\") (71 . 2) (49 . 1.0) (49 . -1.0))))"
            );
            Value(session, "(setq mt (mk \"MATERIAL\" \"AcDbMaterial\" '((1 . \"MM\"))))");
            Value(session, "(dictadd (dict \"ACAD_MLINESTYLE\") \"key1\" ml)");
            Value(session, "(dictadd (dict \"ACAD_MATERIAL\") \"keyM\" mt)");

            Assert.Equal(
                "(\"KEY1\" \"keyM\")",
                Value(session, "(list (cdr (assoc 2 (entget ml))) (cdr (assoc 1 (entget mt))))")
            );
            Run(session, "MLINE", "ST", "KEY1", P(0, 0), P(10, 0), Enter);
            Assert.Equal("\"KEY1\"", Value(session, "(cdr (assoc 2 (entget (entlast))))"));

            Value(session, "(dictrename (dict \"ACAD_MLINESTYLE\") \"key1\" \"r3\")");
            Value(session, "(dictrename (dict \"ACAD_MATERIAL\") \"keyM\" \"r4\")");
            Assert.Equal(
                "(\"R3\" \"r4\")",
                Value(session, "(list (cdr (assoc 2 (entget ml))) (cdr (assoc 1 (entget mt))))")
            );
            Assert.True(session.Document.Undo());
            Assert.Equal("\"keyM\"", Value(session, "(cdr (assoc 1 (entget mt)))"));

            // Outside ACAD_MLINESTYLE a multiline style keeps its name.
            Value(
                session,
                "(dictadd (namedobjdict) \"OWN\" (setq o (mk \"MLINESTYLE\" \"AcDbMlineStyle\" '((2 . \"N1\")))))"
            );
            Assert.Equal("\"N1\"", Value(session, "(cdr (assoc 2 (entget o)))"));
        }

        // A member that entdel has erased and restored, or entmod has moved to paper space, goes by the name it had.
        [Theory]
        [InlineData("(progn (entdel a) (entdel a))")]
        [InlineData("(entmod (append (entget a) '((67 . 1))))")]
        public void AGroupTakesAMemberByTheNameItHadBeforeItWasRestoredOrMoved(string form)
        {
            CadCommandSession session = Metric();
            Value(session, form);
            Value(session, "(setq g (mk \"GROUP\" \"AcDbGroup\" (list (cons 340 a))))");

            Assert.Equal("T", Value(session, "(if (member (cons 330 g) (entget a)) T)"));
            Assert.Equal(
                "T",
                Value(session, "(= (cdr (assoc 5 (entget a))) (cdr (assoc 5 (entget (cdr (assoc 340 (entget g)))))))")
            );
        }

        [Theory]
        [InlineData("SCALE", "AcDbScale", "'((70 . 0) (300 . \"x\") (140 . 1.0) (141 . 2.0))")]
        [InlineData("GROUP", "AcDbGroup", "(list (cons 340 (tblobjname \"LAYER\" \"0\")))")]
        [InlineData("MATERIAL", "AcDbMaterial", "'((2 . \"no name\"))")]
        [InlineData("MATERIAL", "AcDbMaterial", "'((1 . \"m\") (300 . \"x\"))")]
        [InlineData("MATERIAL", "AcDbMaterial", "'((1 . \"m\") (72 . 7))")]
        [InlineData("MATERIAL", "AcDbMaterial", "'((1 . \"m\") (175 . 2))")]
        [InlineData("ACDBPLACEHOLDER", "AcDbPlaceHolder", "nil")]
        [InlineData("LAYOUT", "AcDbPlotSettings", "'((100 . \"AcDbLayout\") (1 . \"L\"))")]
        [InlineData("SORTENTSTABLE", "AcDbSortentsTable", "nil")]
        [InlineData("VISUALSTYLE", "AcDbVisualStyle", "'((2 . \"v\"))")]
        public void AListThatMakesNothingIsNil(string type, string marker, string body)
        {
            CadCommandSession session = Metric();

            Assert.Equal("nil", Value(session, $"(mk \"{type}\" \"{marker}\" {body})"));
            Assert.Equal("nil", Value(session, $"(entmakex '((0 . \"{type}\") (1 . \"no marker\")))"));
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void TheObjectsAreKeptInTheFile(string kind)
        {
            string path = Path.Combine(Path.GetTempPath(), "me2-" + Guid.NewGuid().ToString("N") + kind);
            CadCommandSession session = Metric();
            MakeAll(session);
            string[] before = Lists.Select(l => Value(session, l)).ToArray();

            try
            {
                session.Document.SaveAs(path);
                CadCommandSession again = Session(CadDocument.Open(path));
                Value(again, "(defun dict (n) (cdr (assoc -1 (dictsearch (namedobjdict) n))))");
                Value(again, "(defun rest (l) (while (/= (car (car l)) 100) (setq l (cdr l))) l)");

                // The entity names of the group's members are those of the new reading, numbered as before.
                for (int i = 0; i < Lists.Length; i++)
                {
                    Assert.DoesNotContain("error", before[i]);
                    Assert.Equal(before[i], Value(again, Lists[i]));
                }
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
