using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the review of the R6 fixes found missing: the control characters and non-finite reals of an XRECORD and of extended
    /// data, the keyword abbreviations of a selection, a read-only target of <c>vl-file-rename</c>, the groups 1 and 3 that hold
    /// names and paths and not words, and <c>Item</c> of a selection set.
    /// </summary>
    public sealed class LispReviewR6cTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gh-lisp-r6c-" + Guid.NewGuid().ToString("N")
        );

        public LispReviewR6cTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            WaitingRoutines.EndAll();

            try
            {
                foreach (string file in Directory.GetFiles(_folder))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }

                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        private static CadCommandSession Start() => Session(Blank());

        // What a form gives and writes, as the lines after its echo.
        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            string text = string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
            return Regex.Replace(text, @"<Entity name: [0-9A-Fa-f]+>", "<Entity name: *>");
        }

        private static string Saved(CadCommandSession session) => session.Document.Database.ToText();

        private static DxfDatabase Reopened(CadCommandSession session) => DxfDatabase.Parse(Saved(session));

        private static string Eval(CadCommandSession session, string form)
        {
            LispResult result = session.Lisp.Run(form);
            Assert.False(result.Failed, result.Output);
            return LispInterpreter.Print(result.Value, true);
        }

        private string Slashed(string name) => Path.Combine(_folder, name).Replace('\\', '/');

        #region XRECORD

        [Theory]
        [InlineData(2)]
        [InlineData(4)]
        [InlineData(7)]
        [InlineData(102)]
        [InlineData(410)]
        [InlineData(430)]
        [InlineData(470)]
        public void EntmakexOfAnXrecordWithAControlCharacterInANameGroup_GivesNilAndNoRecord(int code)
        {
            CadCommandSession session = Start();

            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (" + code + " . \"a\\nb\") (40 . 1.0)))"
                )
            );

            Assert.NotNull(Reopened(session));
        }

        [Fact]
        public void EntmakexOfAnXrecordWithLineBreaksInItsTextGroups_IsAValidRecordThatSavesAndParses()
        {
            CadCommandSession session = Start();
            Value(
                session,
                "(setq x (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"a\\nb\") (300 . \"c\\td\") (2 . \"plain\"))))"
            );
            Value(session, "(dictadd (namedobjdict) \"PROBE\" x)");

            Assert.Contains("a^Jb", Saved(session));
            Assert.Contains("c^Id", Saved(session));
            Assert.NotNull(Reopened(session));
        }

        [Theory]
        [InlineData("(cons 40 (exp 1000))")]
        [InlineData("(cons 41 (- (exp 1000) (exp 1000)))")]
        [InlineData("(list 10 (exp 1000) 0.0 0.0)")]
        public void EntmakexOfAnXrecordWithARealThatIsNoNumber_GivesNil(string group)
        {
            CadCommandSession session = Start();

            Assert.Equal(
                "nil",
                Value(session, "(entmakex (list '(0 . \"XRECORD\") '(100 . \"AcDbXrecord\") " + group + "))")
            );
            Assert.DoesNotContain("Infinity", Saved(session));
            Assert.DoesNotContain("NaN", Saved(session));
        }

        #endregion

        #region Extended data

        private static CadCommandSession WithApplication()
        {
            CadCommandSession session = Start();
            Value(session, "(regapp \"GHX\")");
            return session;
        }

        [Theory]
        [InlineData("(cons 1040 (exp 1000))")]
        [InlineData("(cons 1041 (- (exp 1000) (exp 1000)))")]
        [InlineData("(list 1010 (exp 1000) 0.0 0.0)")]
        public void EntmakeWithExtendedDataOfARealThatIsNoNumber_GivesNil(string group)
        {
            CadCommandSession session = WithApplication();
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake (list '(0 . \"LINE\") '(10 0 0 0) '(11 5 0 0) (list -3 (list \"GHX\" " + group + "))))"
                )
            );
            Assert.DoesNotContain("Infinity", Saved(session));
            Assert.DoesNotContain("NaN", Saved(session));
        }

        [Fact]
        public void ExtendedDataString1000WithALineBreakAndACaret_IsWrittenInCaretFormAndGivenBack()
        {
            // AutoCAD 2021 (console): entget gives "a\nb^c" and SAVEAS DXF writes a^Jb^ c.
            CadCommandSession session = WithApplication();

            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmake (list '(0 . \"LINE\") '(10 0 0 0) '(11 5 0 0) (list -3 (list \"GHX\" (cons 1000 (strcat \"a\" (chr 10) \"b^c\"))))))"
                )
            );

            Assert.Equal(
                "\"same\"",
                Value(
                    session,
                    "(if (= (cdr (assoc 1000 (cdr (car (cdr (assoc -3 (entget (entlast) '(\"GHX\")))))))) (strcat \"a\" (chr 10) \"b^c\")) \"same\" \"other\")"
                )
            );
            Assert.Contains("a^Jb^ c", Saved(session));
            Assert.NotNull(Reopened(session));
        }

        [Fact]
        public void ExtendedDataApplicationNameWithALineBreak_GivesNil()
        {
            CadCommandSession session = WithApplication();

            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake (list '(0 . \"LINE\") '(10 0 0 0) '(11 5 0 0) (list -3 (list \"GHX\" (cons 1002 (strcat \"{\" (chr 10)))))))"
                )
            );
            Assert.NotNull(Reopened(session));
        }

        #endregion

        #region Groups 1 and 3 that are no words

        [Fact]
        public void EntmodOfADimensionsTextWithACaret_KeepsTheCaretAsItIs()
        {
            // The text of a DIMENSION is read by the core as it is written: no caret form (a path or a style name in group 1 or 3 of
            // another record is kept the same way).
            CadCommandSession session = LispEntityTests.Q5();
            Value(session, "(setq d (entlast))");
            Value(session, "(setq e (entget d))");

            Value(session, "(entmod (subst (cons 1 \"a^b\") (assoc 1 e) e))");

            Assert.Equal("\"a^b\"", Value(session, "(cdr (assoc 1 (entget d)))"));
            Assert.Contains("\n  1\na^b\n", Saved(session));
        }

        [Fact]
        public void EntmodOfADimensionsTextWithALineBreak_GivesNil()
        {
            CadCommandSession session = LispEntityTests.Q5();
            Value(session, "(setq d (entlast))");
            Value(session, "(setq e (entget d))");

            Assert.Equal("nil", Value(session, "(entmod (subst (cons 1 \"a\\nb\") (assoc 1 e) e))"));
            Assert.NotNull(Reopened(session));
        }

        [Fact]
        public void AttdefAttribGroups2And3AndMultiLeader304WithCarets_DecodeInEntgetAndEncodeInEntmod()
        {
            // AutoCAD 2021 (console): ATTDEF groups 1/2/3, ATTRIB groups 1/2 and MULTILEADER group 304
            // write caret form in DXF (BTAG^ 2, P^ 3^Iq, M^ 2^I^  x) and come back decoded in entget.
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "B_CARET" };
            db.BlockTable.Add(block);
            block.AppendEntity(
                new DxfAttributeDefinition(
                    new GeoPoint3(0, 0, 0),
                    "DEF^5",
                    "BTAG^2",
                    "BP^6\tr",
                    db.TextStyleTable["Standard"]
                )
            );
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            db.ModelSpace.AppendEntity(insert);
            insert.AttributeCollection.AppendAttribute(
                new DxfAttributeReference(new GeoPoint3(0, 0, 0), "ATTR^7 v", "BTAG^2", db.TextStyleTable["Standard"])
            );
            db.ModelSpace.AppendEntity(
                new DxfAttributeDefinition(
                    new GeoPoint3(0, 10, 0),
                    "V^4\tw",
                    "BTAG^2",
                    "P^3\tq",
                    db.TextStyleTable["Standard"]
                )
            );
            db.NamedObjectsDictionary.SetAt("ACAD_MLEADERSTYLE", new DxfDBDictionary());
            db.MLeaderStyleDictionary.SetAt("Standard", new DxfMLeaderStyle());
            var mleader = new DxfMLeader { Scale = 1.0 };
            mleader.MText = new DxfMText
            {
                Contents = "M^2\t^ x",
                Location = new GeoPoint3(20, 20, 0),
                TextHeight = 2.5,
            };
            mleader.AddLeaderLine(new GeoPoint3(0, 20, 0));
            db.ModelSpace.AppendEntity(mleader);

            CadCommandSession session = Session(CadDocument.From(db, "caret.dxf"));
            DxfAttributeDefinition attdef = Assert.Single(db.ModelSpace.OfType<DxfAttributeDefinition>());
            DxfAttributeReference attrib = Assert.Single(
                Assert.Single(db.ModelSpace.OfType<DxfBlockReference>()).AttributeCollection
            );

            Assert.Equal("\"V^4\\tw\"", Value(session, "(cdr (assoc 1 (entget (handent \"" + attdef.Handle + "\"))))"));
            Assert.Equal("\"BTAG^2\"", Value(session, "(cdr (assoc 2 (entget (handent \"" + attdef.Handle + "\"))))"));
            Assert.Equal("\"P^3\\tq\"", Value(session, "(cdr (assoc 3 (entget (handent \"" + attdef.Handle + "\"))))"));
            Assert.Equal(
                "\"ATTR^7 v\"",
                Value(session, "(cdr (assoc 1 (entget (handent \"" + attrib.Handle + "\"))))")
            );
            Assert.Equal("\"BTAG^2\"", Value(session, "(cdr (assoc 2 (entget (handent \"" + attrib.Handle + "\"))))"));
            Assert.Equal(
                "\"M^2\\t^ x\"",
                Value(session, "(cdr (assoc 304 (entget (handent \"" + mleader.Handle + "\"))))")
            );

            // entmod on MULTILEADER 304 writes caret form in DXF and decodes back in entget, keeping LEADER_LINE{.
            Value(session, "(setq ml (entget (handent \"" + mleader.Handle + "\")))");
            Assert.NotEqual("nil", Value(session, "(entmod (subst (cons 304 \"A^2\\tb\") (assoc 304 ml) ml))"));
            Assert.Equal(
                "\"A^2\\tb\"",
                Value(session, "(cdr (assoc 304 (entget (handent \"" + mleader.Handle + "\"))))")
            );
            Assert.Contains("\n304\nA^ 2^Ib\n", Saved(session));
            Assert.Contains("\n304\nLEADER_LINE{\n", Saved(session));

            // entmake ATTDEF with caret and tab in tag/prompt writes caret form in DXF and decodes in entget.
            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"ATTDEF\") (10 0 30 0) (40 . 2.5) (1 . \"D^1\\tval\") (2 . \"T^9\") (3 . \"Q^8\\tr\") (70 . 0)))"
                )
            );
            Assert.Equal("\"T^9\"", Value(session, "(cdr (assoc 2 (entget (entlast))))"));
            Assert.Equal("\"Q^8\\tr\"", Value(session, "(cdr (assoc 3 (entget (entlast))))"));
            Assert.Contains("\n  2\nT^ 9\n", Saved(session));
            Assert.Contains("\n  3\nQ^ 8^Ir\n", Saved(session));
        }

        #endregion

        #region initget abbreviations at a selection

        [Fact]
        public void SsgetWithAKeywordThatHasAnAbbreviation_TakesTheAbbreviation()
        {
            // AutoCAD 2021 (console): (initget "LTYPE,LT Other") (ssget) and LT gives "LTYPE".
            CadCommandSession session = Run(Start(), "(progn (initget \"LTYPE,LT Other\") (ssget))", "LT");

            Assert.Equal("\"LTYPE\"", session.History.Last().TrimEnd());
        }

        #endregion

        #region vl-file-rename onto a read-only file

        [Fact]
        public void VlFileRename_OntoAReadOnlyFile_GivesNilAndLeavesBothFiles()
        {
            File.WriteAllText(Path.Combine(_folder, "src.txt"), "source");
            string target = Path.Combine(_folder, "dst.txt");
            File.WriteAllText(target, "IMPORTANT");
            File.SetAttributes(target, FileAttributes.ReadOnly);
            CadCommandSession session = Start();

            Assert.Equal(
                "nil",
                Eval(session, "(vl-file-rename \"" + Slashed("src.txt") + "\" \"" + Slashed("dst.txt") + "\")")
            );

            Assert.Equal("IMPORTANT", File.ReadAllText(target));
            Assert.Equal("source", File.ReadAllText(Path.Combine(_folder, "src.txt")));
            Assert.Equal(2, Directory.GetFiles(_folder).Length);
        }

        #endregion

        #region Item of a selection set

        [Fact]
        public void VlaItemOfASelectionSet_GivesTheMemberAtThatPlace()
        {
            CadCommandSession session = Start();
            Value(session, "(vl-load-com)");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 5 0 0)))");
            Value(session, "(entmake '((0 . \"CIRCLE\") (10 20 0 0) (40 . 2.0)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 9 0) (11 5 9 0)))");
            Value(
                session,
                "(setq doc (vla-get-activedocument (vlax-get-acad-object)) ss (vla-add (vla-get-selectionsets doc) \"R6C\"))"
            );
            Value(session, "(vla-select ss 5)");

            Assert.Equal("3", Value(session, "(vla-get-count ss)"));
            Assert.Equal(
                "\"AcDbCircle\"",
                Value(
                    session,
                    "(progn (setq n nil) (setq i 0) (repeat 3 (if (= (vla-get-objectname (vla-item ss i)) \"AcDbCircle\") (setq n \"AcDbCircle\")) (setq i (1+ i))) n)"
                )
            );
            Assert.Equal("\"AcDbLine\"", Value(session, "(vla-get-objectname (vla-item ss 0))"));
        }

        #endregion
    }
}
