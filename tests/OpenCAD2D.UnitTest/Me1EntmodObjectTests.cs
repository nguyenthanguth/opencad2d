using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>entmod</c> of the objects that are no entities (a layout, a group, the styles and other objects of the dictionaries, a
    /// BLOCK_RECORD) as AutoCAD 2021's console took them (2026-12-22): the list as <c>entget</c> gives it is taken, and each
    /// group goes in the place of the object's own group of its code after the same subclass marker.
    /// </summary>
    public sealed class Me1EntmodObjectTests : IDisposable
    {
        // Ends the routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Metric()
        {
            CadCommandSession session = Session(CadDocument.From(CadTemplate.CreateMetric(), "me1.dxf"));
            Value(session, "(setq a (entmakex '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0))))");
            Value(session, "(setq b (entmakex '((0 . \"LINE\") (10 0.0 1.0 0.0) (11 10.0 1.0 0.0))))");
            Value(
                session,
                "(defun obj (d n) (cdr (assoc -1 (dictsearch (cdr (assoc -1 (dictsearch (namedobjdict) d))) n))))"
            );
            Value(session, "(defun ch (e old new) (if (entmod (subst new old (entget e))) \"taken\" \"nil\"))");
            Value(session, "(setq lay (obj \"ACAD_LAYOUT\" \"Layout1\"))");

            // A dictionary of the drawing's own that the template has none of.
            Value(
                session,
                "(defun own (n) (dictadd (namedobjdict) n (entmakex '((0 . \"DICTIONARY\") (100 . \"AcDbDictionary\")))))"
            );
            return session;
        }

        // What a form gives, as the lines after it.
        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        private static DxfLayout Layout(CadCommandSession session) =>
            session.Document.Database.Layouts.Single(l => l.LayoutName == "Layout1");

        private static DxfGroup Group(CadCommandSession session) =>
            session.Document.Database.GroupDictionary.Select(e => e.Value).OfType<DxfGroup>().Single();

        [Fact]
        public void EntmodOfALayoutAsEntgetGivesItAnswersTheListAndChangesNothing()
        {
            CadCommandSession session = Metric();
            string before = Value(session, "(entget lay)");

            Assert.Equal("\"taken\"", Value(session, "(if (entmod (entget lay)) \"taken\" \"nil\")"));
            Assert.Equal(before, Value(session, "(entget lay)"));
        }

        [Fact]
        public void EntmodOfALayoutSetsItsPlotStyleTableInOneUndoStepThatIsTold()
        {
            CadCommandSession session = Metric();
            int told = 0;
            session.Document.Changed += (sender, e) => told++;

            Assert.Equal("\"taken\"", Value(session, "(ch lay (assoc 7 (entget lay)) '(7 . \"monochrome.ctb\"))"));
            Assert.Equal("monochrome.ctb", Layout(session).CurrentStyleSheet);
            Assert.True(told > 0);

            session.Document.Undo();
            Assert.Equal(string.Empty, Layout(session).CurrentStyleSheet);
        }

        [Fact]
        public void EntmodOfALayoutTakesEachGroupAfterItsOwnSubclassMarker()
        {
            CadCommandSession session = Metric();

            // 70 is in both parts of the list: the plot flags in the first, the flags of the layout in the second.
            Value(session, "(setq l (entget lay))");
            Value(session, "(setq tail (member '(100 . \"AcDbLayout\") l))");
            Value(
                session,
                "(entmod (append (vl-remove-if '(lambda (p) (member p tail)) l) (subst '(146 . 5.0) (assoc 146 tail) tail)))"
            );

            Assert.Equal("(146 . 5.0)", Value(session, "(assoc 146 (entget lay))"));
            Assert.Equal("(70 . 688)", Value(session, "(assoc 70 (entget lay))"));

            // A group left out keeps its value.
            Value(session, "(entmod (vl-remove (assoc 146 (entget lay)) (entget lay)))");
            Assert.Equal("(146 . 5.0)", Value(session, "(assoc 146 (entget lay))"));
        }

        [Fact]
        public void EntmodRenamesALayoutByTheGroup1AfterItsMarkerAndRefusesATakenNameAndModel()
        {
            CadCommandSession session = Metric();
            Value(
                session,
                "(defun nm (e n / l) (setq l (member '(100 . \"AcDbLayout\") (entget e))) (ch e (assoc 1 l) (cons 1 n)))"
            );

            Assert.Equal("\"nil\"", Value(session, "(nm lay \"Model\")"));
            Assert.Equal("\"nil\"", Value(session, "(nm lay \"a<b\")"));
            Assert.Equal("\"nil\"", Value(session, "(nm (obj \"ACAD_LAYOUT\" \"Model\") \"Foo\")"));
            Assert.Equal("\"taken\"", Value(session, "(nm lay \"Sheet A\")"));

            Assert.Contains(session.Document.Spaces, s => s.Name == "Sheet A");
            Assert.DoesNotContain(session.Document.Spaces, s => s.Name == "Layout1");

            session.Document.Undo();
            Assert.Contains(session.Document.Spaces, s => s.Name == "Layout1");
        }

        [Theory]
        [InlineData("(obj \"ACAD_MLEADERSTYLE\" \"Standard\")")]
        [InlineData("(obj \"ACAD_TABLESTYLE\" \"Standard\")")]
        [InlineData(
            "(obj \"ACAD_SCALELIST\" (cdr (assoc 3 (entget (cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_SCALELIST\")))))))"
        )]
        [InlineData("(cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_PLOTSTYLENAME\")))")]
        [InlineData("(obj \"ACAD_PLOTSTYLENAME\" \"Normal\")")]
        [InlineData("lay")]
        [InlineData("(progn (command \"_.-GROUP\" \"_Create\" \"G1\" \"desc\" a \"\") (obj \"ACAD_GROUP\" \"G1\"))")]
        [InlineData(
            "(progn (command \"_.-BLOCK\" \"B1\" \"0,0\" a \"\") (cdr (assoc 330 (entget (tblobjname \"BLOCK\" \"B1\")))))"
        )]
        public void EntmodOfAnObjectThatIsNoEntityWithItsOwnDataAnswersTheListAndLeavesItAsItWas(string pick)
        {
            CadCommandSession session = Metric();
            Value(session, "(setq e " + pick + ")");
            string before = Value(session, "(entget e)");

            Assert.Equal("\"taken\"", Value(session, "(if (entmod (entget e)) \"taken\" \"nil\")"));

            // It is read again as the object it is: nothing took it for an entity.
            Assert.Equal(before, Value(session, "(entget e)"));
            Assert.Equal("\"taken\"", Value(session, "(if (entmod (entget e)) \"taken\" \"nil\")"));
        }

        [Fact]
        public void EntmodOfAStyleChangesItAndTheStyleIsStillItsOwnKind()
        {
            CadCommandSession session = Metric();
            Value(session, "(setq e (obj \"ACAD_TABLESTYLE\" \"Standard\"))");

            Assert.Equal("\"taken\"", Value(session, "(ch e (assoc 3 (entget e)) '(3 . \"tall rows\"))"));
            Assert.Equal(
                "tall rows",
                session
                    .Document.Database.TableStyleDictionary.Select(e => e.Value)
                    .OfType<DxfTableStyle>()
                    .Single()
                    .Description
            );
        }

        [Fact]
        public void EntmodOfAGroupSetsItsDescriptionAndTheMembersTheListGives()
        {
            CadCommandSession session = Metric();
            Value(session, "(command \"_.-GROUP\" \"_Create\" \"G1\" \"desc\" a b \"\")");
            Value(session, "(setq e (obj \"ACAD_GROUP\" \"G1\"))");

            // The forms typed after a command are one step with it (AutoCAD 2021): U leaves the group made before the REGEN.
            session.Feed("REGEN");

            Assert.Equal("\"taken\"", Value(session, "(ch e '(300 . \"desc\") '(300 . \"two lines\"))"));
            Value(session, "(entmod (vl-remove (assoc 340 (entget e)) (entget e)))");

            DxfGroup group = Group(session);
            Assert.Equal("two lines", group.Description);
            Assert.Equal(1, group.NumEntities);

            session.Document.Undo();
            Assert.Equal(2, Group(session).NumEntities);
        }

        [Fact]
        public void EntmodOfABlockRecordRenamesTheBlockAndSetsItsUnitsAndRefusesATakenName()
        {
            CadCommandSession session = Metric();
            Value(session, "(command \"_.-BLOCK\" \"B1\" \"0,0\" a \"\")");
            Value(session, "(command \"_.-BLOCK\" \"B2\" \"0,0\" b \"\")");
            Value(session, "(setq e (cdr (assoc 330 (entget (tblobjname \"BLOCK\" \"B1\")))))");

            Assert.Equal("\"nil\"", Value(session, "(ch e '(2 . \"B1\") '(2 . \"B2\"))"));
            Assert.Equal("\"nil\"", Value(session, "(ch e '(2 . \"B1\") '(2 . \"a<b\"))"));
            Assert.Equal("\"taken\"", Value(session, "(ch e '(2 . \"B1\") '(2 . \"B3\"))"));
            Assert.Equal("\"taken\"", Value(session, "(ch e (assoc 70 (entget e)) '(70 . 1))"));

            DxfDatabase db = session.Document.Database;
            Assert.True(db.BlockTable.Has("B3"));
            Assert.False(db.BlockTable.Has("B1"));
            Assert.Equal("(70 . 1)", Value(session, "(assoc 70 (entget e))"));
        }

        [Fact]
        public void EntmodRefusesANewNameOfAMultilineStyle()
        {
            CadCommandSession session = Metric();
            Run(session, "MLSTYLE", "N", "WALL", Enter, Enter);
            Value(session, "(setq e (obj \"ACAD_MLINESTYLE\" \"WALL\"))");
            string name = Value(session, "(assoc 2 (entget e))");

            Assert.Equal("\"nil\"", Value(session, "(ch e (assoc 2 (entget e)) '(2 . \"Other\"))"));
            Assert.Equal(name, Value(session, "(assoc 2 (entget e))"));

            // The same name in other letters is taken, and the style keeps its spelling.
            Assert.Equal("\"taken\"", Value(session, "(ch e (assoc 2 (entget e)) '(2 . \"wall\"))"));
            Assert.Equal(name, Value(session, "(assoc 2 (entget e))"));
        }

        [Fact]
        public void EntmodOfADrawOrderTableAsEntgetGivesItAnswersTheList()
        {
            CadCommandSession session = Metric();
            Run(session, "DRAWORDER", "!b", Enter, "Back");
            // Model space's extension dictionary, which entget of the BLOCK_RECORD here does not list.
            string dictionary = session.Document.Database.BlockTable["*Model_Space"].ExtensionDictionary.Handle;
            Value(session, "(setq e (cdr (assoc -1 (dictsearch (handent \"" + dictionary + "\") \"ACAD_SORTENTS\"))))");
            string before = Value(session, "(entget e)");
            Assert.Contains("SORTENTSTABLE", before);

            Assert.Equal("\"taken\"", Value(session, "(if (entmod (entget e)) \"taken\" \"nil\")"));
            Assert.Equal(before, Value(session, "(entget e)"));
        }

        [Fact]
        public void EntmodOfAGroupWithAMemberTwiceOrErasedAnswersTheListAndKeepsTheMembers()
        {
            CadCommandSession session = Metric();
            Value(session, "(setq c (entmakex '((0 . \"LINE\") (10 0.0 2.0 0.0) (11 10.0 2.0 0.0))))");
            Value(session, "(command \"_.-GROUP\" \"_Create\" \"G1\" \"desc\" a b \"\")");
            Value(session, "(setq e (obj \"ACAD_GROUP\" \"G1\"))");

            Assert.Equal(
                "\"taken\"",
                Value(session, "(if (entmod (append (entget e) (list (cons 340 a)))) \"taken\" \"nil\")")
            );
            Assert.Equal(2, Group(session).NumEntities);

            Value(session, "(entdel c)");
            Assert.Equal(
                "\"taken\"",
                Value(session, "(if (entmod (append (entget e) (list (cons 340 c)))) \"taken\" \"nil\")")
            );
            Assert.Equal(2, Group(session).NumEntities);

            // An object that is there and is no entity: nil.
            Assert.Equal(
                "\"nil\"",
                Value(session, "(if (entmod (append (entget e) (list (cons 340 lay)))) \"taken\" \"nil\")")
            );
            Assert.Equal(2, Group(session).NumEntities);
        }

        [Theory]
        [InlineData(" x")]
        [InlineData("x ")]
        public void EntmodRefusesALayoutNameWithASpaceAtAnEndAndWritesNothing(string name)
        {
            CadCommandSession session = Metric();
            Value(session, "(setq l (member '(100 . \"AcDbLayout\") (entget lay)))");

            Assert.Equal("\"nil\"", Value(session, "(ch lay (assoc 1 l) '(1 . \"" + name + "\"))"));
            Assert.Contains(session.Document.Spaces, s => s.Name == "Layout1");
        }

        [Theory]
        [InlineData("lay")]
        [InlineData("(obj \"ACAD_LAYOUT\" \"Model\")")]
        [InlineData("(obj \"ACAD_PLOTSTYLENAME\" \"Normal\")")]
        [InlineData("(cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_GROUP\")))")]
        [InlineData("(cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_LAYOUT\")))")]
        [InlineData("(cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_MATERIAL\")))")]
        [InlineData("(cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_MLINESTYLE\")))")]
        [InlineData("(cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_PLOTSTYLENAME\")))")]
        [InlineData("(cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_SCALELIST\")))")]
        [InlineData("(tblobjname \"LAYER\" \"0\")")]
        [InlineData("(cdr (assoc 330 (entget (tblobjname \"BLOCK\" \"*Model_Space\"))))")]
        public void EntdelOfWhatAutoCadDoesNotEraseIsNilAndItStays(string pick)
        {
            CadCommandSession session = Metric();
            Value(session, "(setq e " + pick + ")");
            string before = Value(session, "(entget e)");
            Assert.NotEqual("nil", before);

            Assert.Equal("nil", Value(session, "(entdel e)"));
            Assert.Equal(before, Value(session, "(entget e)"));
        }

        [Fact]
        public void EntdelKeepsTheThreeMaterialsOfEveryDrawingAndErasesTheUsersOwn()
        {
            CadCommandSession session = Metric();
            Assert.NotNull(CadLayerEditor.EnsureMaterialDictionary(session.Document.Database));

            foreach (string name in new[] { "ByBlock", "ByLayer", "Global" })
            {
                Value(session, "(setq e (obj \"ACAD_MATERIAL\" \"" + name + "\"))");
                Assert.Equal("nil", Value(session, "(entdel e)"));
                Assert.Contains("(1 . \"" + name + "\")", Value(session, "(entget e)"));
            }

            // Under another name in the dictionary it is a material of the user's own.
            Value(
                session,
                "(dictrename (cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_MATERIAL\"))) \"Global\" \"MineM\")"
            );
            Value(session, "(setq e (obj \"ACAD_MATERIAL\" \"MineM\"))");
            Assert.StartsWith("<Entity name: ", Value(session, "(entdel e)"));
            Assert.Equal("nil", Value(session, "(entget e)"));
            Assert.Equal("nil", Value(session, "(obj \"ACAD_MATERIAL\" \"MineM\")"));
        }

        [Fact]
        public void EntdelStillErasesAGroup()
        {
            CadCommandSession session = Metric();
            Value(session, "(command \"_.-GROUP\" \"_Create\" \"G1\" \"desc\" a b \"\")");
            Value(session, "(entdel (obj \"ACAD_GROUP\" \"G1\"))");

            Assert.Empty(session.Document.Database.GroupDictionary);
        }

        [Fact]
        public void EntmodOfAnObjectWithoutItsSubclassMarkerIsNil()
        {
            CadCommandSession session = Metric();

            Assert.Equal("nil", Value(session, "(entmod (vl-remove (assoc 100 (entget lay)) (entget lay)))"));
            Assert.Equal(
                "nil",
                Value(session, "(ch lay '(100 . \"AcDbPlotSettings\") '(100 . \"Nonsense\"))").Trim('"')
            );
        }
    }
}
