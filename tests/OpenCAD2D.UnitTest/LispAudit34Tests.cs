using System;
using GeometryHelper.Dxf;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for the 33 AutoLISP parity findings from audit34 (package a34lisp),
    /// verified against AutoCAD 2021 headless <c>accoreconsole.exe</c>.
    /// </summary>
    [Collection("LispSerial")]
    public sealed class LispAudit34Tests : IDisposable
    {
        public void Dispose()
        {
            WaitingRoutines.EndAll();
            LispApplication.Reset();
        }

        private static string Out(string expression) => new LispInterpreter().Run(expression).Output;

        private static string Err(string expression)
        {
            LispResult result = new LispInterpreter().Run(expression);
            Assert.True(result.Failed, "Expected error for: " + expression + ", got: " + result.Output);
            return result.Error;
        }

        private static CadCommandSession NewSession() => Session(CadDocument.From(new DxfDatabase("AC1027"), null));

        private static string Value(CadCommandSession session, string expression) =>
            session.Lisp.Run(expression).Output;

        private static string SessionErr(CadCommandSession session, string expression)
        {
            LispResult result = session.Lisp.Run(expression);
            Assert.True(result.Failed, "Expected error for: " + expression + ", got: " + result.Output);
            return result.Error;
        }

        #region HIGH (Rows 1-3)

        [Fact]
        public void Row01_Eq_MatchesEqualIntAndReal_WhileVlRemoveAndVlPositionKeepKindDistinct()
        {
            // AutoCAD 2021 (02-numbers-units.txt [b1-eq-1-1.0], 01-edge-probes.out):
            Assert.Equal("(T T T nil)", Out("(list (eq 1 1.0) (eq 1.0 1) (eq 0 0.0) (eq 1 1.5))"));
            Assert.Equal("nil", Out("(eq (atof \"nan\") (atof \"nan\"))"));
            Assert.Equal("T", Out("(eq -0.0 0)"));
            Assert.Equal("T", Out("(eq 2147483647 2147483647.0)"));

            // AutoCAD 2021 (03-lists.txt [vrem-ir], [vpos-ir]): vl-remove and vl-position do NOT equate int and real.
            Assert.Equal("(1.0 2)", Out("(vl-remove 1 '(1 1.0 2))"));
            Assert.Equal("nil", Out("(vl-position 1 '(1.0 2))"));
        }

        [Fact]
        public void Row02_Ssget_InvalidModesMissingOrBadPointsAndExtraArgs_RaiseAutoCadErrors()
        {
            CadCommandSession session = NewSession();
            Value(session, "(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0)))");

            // AutoCAD 2021 (04-geom-ent-ss.txt, 01-edge-probes.out, 02-edge-probes.txt, 03-edge-probes.txt):
            Assert.Equal("too few arguments", SessionErr(session, "(ssget \"\")"));
            Assert.Equal("too few arguments", SessionErr(session, "(ssget \"_\")"));
            Assert.Equal("too few arguments", SessionErr(session, "(ssget \" \")"));
            Assert.Equal("too few arguments", SessionErr(session, "(ssget \"Y\")"));
            Assert.Equal("too few arguments", SessionErr(session, "(ssget \"K\")"));
            Assert.Equal("too few arguments", SessionErr(session, "(ssget \"_Y\")"));
            Assert.Equal("too few arguments", SessionErr(session, "(ssget \"Y\" '((0 . \"LINE\")))"));

            Assert.Equal("bad ssget mode string", SessionErr(session, "(ssget \":X\")"));
            Assert.Equal("bad ssget mode string", SessionErr(session, "(ssget \"_:X\")"));

            Assert.Equal("bad point argument", SessionErr(session, "(ssget \"W\")"));
            Assert.Equal("bad point argument", SessionErr(session, "(ssget \"W\" '(0 0))"));
            Assert.Equal("bad point argument", SessionErr(session, "(ssget \"W\" '(0 0) 1)"));
            Assert.Equal("bad point argument", SessionErr(session, "(ssget \"W\" 1 '(0 0))"));
            Assert.Equal("bad argument type", SessionErr(session, "(ssget \"W\" '(0 0) '(10 10) 1)"));
            Assert.Equal("too many arguments", SessionErr(session, "(ssget \"W\" '(0 0) '(10 10) nil 1)"));
            Assert.Equal("bad point argument", SessionErr(session, "(ssget \"C\")"));
            Assert.Equal("bad point argument", SessionErr(session, "(ssget \"C\" '(0 0))"));
            Assert.Equal("bad point argument", SessionErr(session, "(ssget \"C\" '(0 0) 1)"));

            Assert.Equal("bad list of points", SessionErr(session, "(ssget \"WP\")"));
            Assert.Equal("bad list of points", SessionErr(session, "(ssget \"WP\" nil)"));
            Assert.Equal("bad point argument", SessionErr(session, "(ssget \"WP\" 1)"));
            Assert.Equal("bad argument type: consp 5", SessionErr(session, "(ssget \"WP\" '((0 0) (1 0) (1 1) . 5))"));
            Assert.Equal(
                "too many arguments",
                SessionErr(session, "(ssget \"WP\" '((0 0) (10 0) (10 10)) '((0 . \"LINE\")) 1)")
            );
            Assert.Equal("bad list of points", SessionErr(session, "(ssget \"CP\")"));
            Assert.Equal("bad list of points", SessionErr(session, "(ssget \"F\")"));
            Assert.Equal("bad list of points", SessionErr(session, "(ssget \"F\" nil)"));
            Assert.Equal("bad point argument", SessionErr(session, "(ssget \"F\" '((0 0) 1))"));
            Assert.Equal("bad argument type: consp 5", SessionErr(session, "(ssget \"F\" '((0 0) . 5))"));
            Assert.Equal("nil", Value(session, "(ssget \"WP\" '((0 0)))"));
            Assert.Equal("nil", Value(session, "(ssget \"F\" '((0 0)))"));

            Assert.Equal("too many arguments", SessionErr(session, "(ssget \"L\" '((0 . \"LINE\")) 1)"));
            Assert.Equal("too many arguments", SessionErr(session, "(ssget \"X\" '((0 . \"LINE\")) 1)"));
            Assert.Equal("too many arguments", SessionErr(session, "(ssget \"A\" '((0 . \"LINE\")) 1)"));
            Assert.Equal("too many arguments", SessionErr(session, "(ssget \"P\" '((0 . \"LINE\")) 1)"));
            Assert.Equal("too many arguments", SessionErr(session, "(ssget \"I\" '((0 . \"LINE\")) 1)"));
            Assert.Equal("too many arguments", SessionErr(session, "(ssget \"X\" nil 1)"));
            Assert.Equal("too many arguments", SessionErr(session, "(ssget '(0 0) '((0 . \"LINE\")) 1)"));
        }

        [Theory]
        // AutoCAD 2021 (rva34lisp-acad/p3.txt): colon modes that prompt Select objects: and return nil on Enter.
        [InlineData(":A")]
        [InlineData(":D")]
        [InlineData(":E")]
        [InlineData(":L")]
        [InlineData(":N")]
        [InlineData(":P")]
        [InlineData(":S")]
        public void Row02_SsgetColonModes_PromptingLetters_AskSelectObjectsAndReturnNilOnEnter(string mode)
        {
            CadCommandSession session = NewSession();
            int before = session.History.Count;
            session.Feed("(ssget \"" + mode + "\")");
            Run(session, Enter);

            Assert.Contains(session.History, line => line.StartsWith("Select objects:", StringComparison.Ordinal));
            Assert.Equal("nil", session.History[session.History.Count - 1].Trim());
            Assert.True(session.History.Count > before + 1);
        }

        [Theory]
        // AutoCAD 2021 (rva34lisp-acad/p3.txt): colon modes :B..:Z error messages (:K left as base; AutoCAD crashes).
        [InlineData(":B", "bad ssget mode string")]
        [InlineData(":C", "bad point argument")]
        [InlineData(":F", "bad list of points")]
        [InlineData(":G", "bad ssget mode string")]
        [InlineData(":H", "too few arguments")]
        [InlineData(":I", "bad ssget mode string")]
        [InlineData(":J", "too few arguments")]
        [InlineData(":M", "bad ssget mode string")]
        [InlineData(":O", "too few arguments")]
        [InlineData(":Q", "too few arguments")]
        [InlineData(":R", "bad ssget mode string")]
        [InlineData(":T", "too few arguments")]
        [InlineData(":U", "bad ssget mode string")]
        [InlineData(":V", "bad ssget mode string")]
        [InlineData(":W", "bad point argument")]
        [InlineData(":X", "bad ssget mode string")]
        [InlineData(":Y", "too few arguments")]
        [InlineData(":Z", "too few arguments")]
        public void Row02_SsgetColonModes_ErrorLetters_MatchAutoCadSweep(string mode, string expectedError)
        {
            CadCommandSession session = NewSession();
            Assert.Equal(expectedError, SessionErr(session, "(ssget \"" + mode + "\")"));
        }

        [Theory]
        // AutoCAD 2021 (rva34lispr2-acad/p4.in, p5.in): colon modes with C/W/F across lengths and arguments
        // (:C with two points as a real crossing selection is left unimplemented).
        [InlineData("(ssget \":W\" '(0 0) '(1 1))", "bad ssget mode string")]
        [InlineData("(ssget \":W:S\" '(0 0) '(1 1))", "bad ssget mode string")]
        [InlineData("(ssget \":W\" '(0 0))", "bad point argument")]
        [InlineData("(ssget \":S:W\")", "bad point argument")]
        [InlineData("(ssget \":F\" '((0 0) (1 1)))", "bad ssget mode string")]
        [InlineData("(ssget \":F\" '((0 0) (1 1)) '((0 . \"LINE\")))", "bad ssget mode string")]
        [InlineData("(ssget \":S:F\" '((0 0) (1 1)))", "bad ssget mode string")]
        [InlineData("(ssget \":F\" nil)", "bad list of points")]
        [InlineData("(ssget \":S:F\")", "bad list of points")]
        [InlineData("(ssget \":F:S\")", "bad list of points")]
        [InlineData("(ssget \":S:C\")", "bad point argument")]
        [InlineData("(ssget \":C:S\")", "bad point argument")]
        [InlineData("(ssget \":A:C\")", "bad point argument")]
        [InlineData("(ssget \":CC\")", "bad point argument")]
        [InlineData("(ssget \":C\" '(0 0))", "bad point argument")]
        [InlineData("(ssget \":S:U\")", "bad ssget mode string")]
        [InlineData("(ssget \":U:S\")", "bad ssget mode string")]
        [InlineData("(ssget \":E:U\")", "bad ssget mode string")]
        [InlineData("(ssget \":S:V\")", "bad ssget mode string")]
        [InlineData("(ssget \":S:R\")", "bad ssget mode string")]
        [InlineData("(ssget \":R:S\")", "bad ssget mode string")]
        [InlineData("(ssget \":S:B\")", "bad ssget mode string")]
        [InlineData("(ssget \":S:H\")", "bad ssget mode string")]
        [InlineData("(ssget \":H:S\")", "bad ssget mode string")]
        [InlineData("(ssget \"+.:U\")", "bad ssget mode string")]
        [InlineData("(ssget \":H\" '((0 . \"LINE\")))", "too few arguments")]
        [InlineData("(ssget \":Q\" '((0 . \"LINE\")))", "too few arguments")]
        public void Row02_SsgetColonModes_MultiPairAndArgumentForms_MatchAutoCadP4P5(
            string expression,
            string expectedError
        )
        {
            CadCommandSession session = NewSession();
            Assert.Equal(expectedError, SessionErr(session, expression));
        }

        [Fact]
        public void Row03_Tblobjname_UnknownTable_ReturnsNil_AfterTypeCheckingBothArguments()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (05-tbl-sys-vla.txt [tblo-badtbl], 02-edge-probes.txt [tblo-bad1/bad2]):
            Assert.Equal("nil", Value(session, "(tblobjname \"BOGUS\" \"0\")"));
            Assert.Equal("bad argument type: stringp 1", SessionErr(session, "(tblobjname \"BOGUS\" 1)"));
            Assert.Equal("bad argument type: stringp 1", SessionErr(session, "(tblobjname 1 \"0\")"));
        }

        #endregion

        #region MEDIUM (Rows 4-21)

        [Fact]
        public void Row04_Substr_NilLength_ReturnsToEndOfString()
        {
            // AutoCAD 2021 (01-strings-conv.txt [substr-badlen], 02-numbers-units.txt [b1-substr-2nil]):
            Assert.Equal("\"abc\"", Out("(substr \"abc\" 1 nil)"));
            Assert.Equal("\"bc\"", Out("(substr \"abc\" 2 nil)"));
            Assert.Equal("\"\"", Out("(substr \"abc\" 5 nil)"));
            Assert.Equal("bad argument type: fixnump: 2.0", Err("(substr \"abc\" 1 2.0)"));
        }

        [Fact]
        public void Row05_VlSymbolName_Nil_RaisesSymbolpError()
        {
            // AutoCAD 2021 (01-strings-conv.txt [symname-nil]):
            Assert.Equal("bad argument type: symbolp nil", Err("(vl-symbol-name nil)"));
            Assert.Equal("\"ABC\"", Out("(vl-symbol-name 'abc)"));
        }

        [Fact]
        public void Row06_GetvarAndSetvar_NilName_RaiseStringOrSymbolError()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (05-tbl-sys-vla.txt [getvar-nil], [setvar-nil]):
            Assert.Equal("bad argument type: (or stringp symbolp): nil", SessionErr(session, "(getvar nil)"));
            Assert.Equal("bad argument type: (or stringp symbolp): nil", SessionErr(session, "(setvar nil 1)"));
        }

        [Fact]
        public void Row07_VlFilenameDirectory_PreservesRootSeparatorWhenFileFollows()
        {
            // AutoCAD 2021 (05-tbl-sys-vla.txt [vfd-root], [vfd-slashroot], 02-edge-probes.txt, 03-edge-probes.txt):
            Assert.Equal("\"c:\\\\\"", Out("(vl-filename-directory \"c:\\\\file.dwg\")"));
            Assert.Equal("\"c:/\"", Out("(vl-filename-directory \"c:/file.dwg\")"));
            Assert.Equal("\"c:\\\\\"", Out("(vl-filename-directory \"c:\\\\\\\\file.dwg\")"));
            Assert.Equal("\"\\\\\"", Out("(vl-filename-directory \"\\\\file.dwg\")"));
            Assert.Equal("\"/\"", Out("(vl-filename-directory \"/file.dwg\")"));
            Assert.Equal("\"c:\"", Out("(vl-filename-directory \"c:\\\\\")"));
            Assert.Equal("\"c:\"", Out("(vl-filename-directory \"c:/\")"));
            Assert.Equal("\"\"", Out("(vl-filename-directory \"\\\\\")"));
            Assert.Equal("\"\"", Out("(vl-filename-directory \"/\")"));
            Assert.Equal("\"\"", Out("(vl-filename-directory \"\\\\\\\\\")"));
            Assert.Equal("\"\\\\\\\\server\\\\\"", Out("(vl-filename-directory \"\\\\\\\\server\\\\file.dwg\")"));
            Assert.Equal("\"//server/\"", Out("(vl-filename-directory \"//server/file.dwg\")"));
            Assert.Equal("\"\\\\\\\\server\"", Out("(vl-filename-directory \"\\\\\\\\server\\\\\")"));
            Assert.Equal(
                "\"\\\\\\\\server\\\\share\"",
                Out("(vl-filename-directory \"\\\\\\\\server\\\\share\\\\file.dwg\")")
            );
            Assert.Equal("\"c:\"", Out("(vl-filename-directory \"c:file.dwg\")"));
            Assert.Equal("\"\"", Out("(vl-filename-directory \"c:\")"));
            // AutoCAD 2021 (rva34lisp-acad/p1.txt [vfd-dbl-root], [vfd-3slash]):
            Assert.Equal("\"\"", Out("(vl-filename-directory \"\\\\\\\\file.dwg\")"));
            Assert.Equal("\"/\"", Out("(vl-filename-directory \"///x\")"));
        }

        [Fact]
        public void Row08_Assoc_NilEntry_RaisesBadAssociationList()
        {
            // AutoCAD 2021 (03-lists.txt [assoc-nilent], 02-edge-probes.txt, 03-edge-probes.txt):
            Assert.Equal("bad association list: (nil (A . 2))", Err("(assoc 'a '(() (a . 2)))"));
            Assert.Equal("(A . 2)", Out("(assoc 'a '((a . 2) ()))"));
            Assert.Equal("bad association list: (nil)", Err("(assoc 'b '((a . 2) ()))"));
            Assert.Equal("bad association list: (5)", Err("(assoc 'b '((a . 2) 5))"));
        }

        [Fact]
        public void Row09_Mapcar_NilList_ReturnsNilWithoutResolvingSymbolFunction()
        {
            // AutoCAD 2021 (03-lists.txt [mapcar-nil-badfn], 02-edge-probes.txt, 03-edge-probes.txt, rva34lisp-acad/p1.txt [mapcar-num-nil]):
            Assert.Equal("nil", Out("(mapcar 'no_such_fn_xyz nil)"));
            Assert.Equal("nil", Out("(mapcar 'no_such_fn_xyz '(1 2) nil)"));
            Assert.Equal("nil", Out("(mapcar 'no_such_fn_xyz nil 123)"));
            Assert.Equal("nil", Out("(mapcar 'car nil 123)"));
            Assert.Equal("nil", Out("(mapcar '+ 123 nil)"));
            Assert.Equal("nil", Out("(mapcar 'no_such_fn_xyz 123 nil)"));
            Assert.Equal("bad function: 123", Err("(mapcar 123 nil)"));
            Assert.Equal("bad function: nil", Err("(mapcar nil nil)"));
            Assert.Equal("bad argument type: listp 123", Err("(mapcar 'no_such_fn_xyz '(1) 123)"));
        }

        [Fact]
        public void Row10_VlStringSearchAndSubst_EmptyPatternAtEnd_FindsEndIndex()
        {
            // AutoCAD 2021 (01-strings-conv.txt [vss-empty-both], [vss-empty-pat3], [vssub-empty-both], [vssub-empty-old3]):
            Assert.Equal("0", Out("(vl-string-search \"\" \"\")"));
            Assert.Equal("3", Out("(vl-string-search \"\" \"abc\" 3)"));
            Assert.Equal("\"X\"", Out("(vl-string-subst \"X\" \"\" \"\")"));
            Assert.Equal("\"abcX\"", Out("(vl-string-subst \"X\" \"\" \"abc\" 3)"));
            Assert.Equal("nil", Out("(vl-string-search \"a\" \"abc\" 3)"));
        }

        [Fact]
        public void Row11_VlStringElt_RejectsSymbolAndNonStringWithStringp()
        {
            // AutoCAD 2021 (01-strings-conv.txt [vse-sym], [vse-badstr]):
            Assert.Equal("bad argument type: stringp ABC", Err("(vl-string-elt 'abc 1)"));
            Assert.Equal("bad argument type: stringp 123", Err("(vl-string-elt 123 0)"));
            Assert.Equal("98", Out("(vl-string-elt \"abc\" 1)"));
        }

        [Fact]
        public void Row12_VlStringTranslate_LastMappedDuplicateWins()
        {
            // AutoCAD 2021 (01-strings-conv.txt [vstr-dup-src], 02-numbers-units.txt [b1-vstr-dup-short], 02-edge-probes.txt):
            Assert.Equal("\"2\"", Out("(vl-string-translate \"aa\" \"12\" \"a\")"));
            Assert.Equal("\"1\"", Out("(vl-string-translate \"aa\" \"1\" \"a\")"));
            Assert.Equal("\"2\"", Out("(vl-string-translate \"aaa\" \"12\" \"a\")"));
            Assert.Equal("\"1b\"", Out("(vl-string-translate \"ab\" \"1\" \"ab\")"));
        }

        [Fact]
        public void Row13_Wcmatch_UnclosedBracket_NeverMatches()
        {
            // AutoCAD 2021 (01-strings-conv.txt [wcm-unclosed], [wcm-unclosed2], 02-edge-probes.txt):
            Assert.Equal("nil", Out("(wcmatch \"[\" \"[\")"));
            Assert.Equal("nil", Out("(wcmatch \"[a\" \"[a\")"));
            Assert.Equal("nil", Out("(wcmatch \"a[\" \"a[\")"));
            Assert.Equal("T", Out("(wcmatch \"[\" \"`[\")"));
            Assert.Equal("T", Out("(wcmatch \"x\" \"~[\")"));
            Assert.Equal("T", Out("(wcmatch \"a\" \"[,a\")"));
        }

        [Fact]
        public void Row14_Atof_ParsesC99HexFloatingPointStrings()
        {
            // AutoCAD 2021 (02-numbers-units.txt [atof-hex], 02-edge-probes.txt [atof-*]):
            Assert.Equal("16.0", Out("(atof \"0x10\")"));
            Assert.Equal("-16.0", Out("(atof \"-0x10\")"));
            Assert.Equal("31.0", Out("(atof \"+0X1f\")"));
            Assert.Equal("3.0", Out("(atof \"0x1.8p1\")"));
            Assert.Equal("6.0", Out("(atof \"0x1.8p+2\")"));
            Assert.Equal("0.5", Out("(atof \"0x1p-1\")"));
            Assert.Equal("0.0", Out("(atof \"0x\")"));
            Assert.Equal("0.5", Out("(atof \"0x.8p0\")"));
            Assert.Equal("1.0", Out("(atof \"0x1g\")"));
            Assert.Equal("-21.0", Out("(atof \"  -0xA.8p+1xyz\")"));
            Assert.Equal("0.0", Out("(atof \"0x1p9999\")"));
            Assert.Equal("0.0", Out("(atof \"0x1p-9999\")"));
            Assert.Equal("1.5", Out("(atof \"0x1.8\")"));
        }

        [Fact]
        public void Row15_AcadStrlsort_DottedList_ReturnsNil()
        {
            // AutoCAD 2021 (06-more-edge.txt [strlsort-dot], 02-edge-probes.txt):
            Assert.Equal("nil", Out("(acad_strlsort '(\"a\" . \"b\"))"));
            Assert.Equal("nil", Out("(acad_strlsort '(\"a\" 1 . \"b\"))"));
            Assert.Equal("nil", Out("(acad_strlsort nil)"));
            Assert.Equal("bad argument type: listp 1", Err("(acad_strlsort 1)"));
        }

        [Fact]
        public void Row16_MinAndMax_WithNaN_OnlyUpdateOnStrictComparison()
        {
            // AutoCAD 2021 (02-numbers-units.txt [min-nan], [max-nan], [min-nan2], 02-edge-probes.txt):
            Assert.Equal("nan.0", Out("(min (atof \"nan\") 1)"));
            Assert.Equal("nan.0", Out("(max (atof \"nan\") 1)"));
            Assert.Equal("1.0", Out("(min 1 (atof \"nan\"))"));
            Assert.Equal("1.0", Out("(max 1 (atof \"nan\"))"));
            Assert.Equal("0.0", Out("(min 1 (atof \"nan\") 0)"));
            Assert.Equal("2.0", Out("(max 1 (atof \"nan\") 2)"));
        }

        [Fact]
        public void Row17_EntmakeEntmakexEntmod_NonListOrDottedTail_RaisesBadListInEntityTail()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (04-geom-ent-ss.txt [entmake-bad], [entmakex-bad], [entmod-bad], 02-edge-probes.txt):
            Assert.Equal("bad list in entity tail: 1", SessionErr(session, "(entmake 1)"));
            Assert.Equal("bad list in entity tail: 1", SessionErr(session, "(entmakex 1)"));
            Assert.Equal("bad list in entity tail: 1", SessionErr(session, "(entmod 1)"));
            Assert.Equal("bad list in entity tail: 1", SessionErr(session, "(entmake '((0 . \"LINE\") . 1))"));
            Assert.Equal("bad list in entity tail: 1", SessionErr(session, "(entmakex '((0 . \"LINE\") . 1))"));
            Assert.Equal("bad list in entity tail: 1", SessionErr(session, "(entmod '((0 . \"LINE\") . 1))"));
            Assert.Equal("nil", Value(session, "(entmake nil)"));
            Assert.Equal("nil", Value(session, "(entmakex nil)"));
            Assert.Equal("nil", Value(session, "(entmod nil)"));
        }

        [Fact]
        public void Row18_Trans_CoordinateSystemSpec2DAndZeroExtrusionAndTargetCodes_MatchAutoCad()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (04-geom-ent-ss.txt [trans-*], 02-edge-probes.txt):
            Assert.Equal(
                "bad argument type: coordinate system specification: \"a\"",
                SessionErr(session, "(trans '(1 2 3) \"a\" 0)")
            );
            Assert.Equal(
                "bad argument type: coordinate system specification: nil",
                SessionErr(session, "(trans '(1 2 3) nil 0)")
            );
            Assert.Equal(
                "bad argument type: coordinate system specification: (1)",
                SessionErr(session, "(trans '(1 2 3) '(1) 0)")
            );
            Assert.Equal(
                "bad argument type: coordinate system specification: (1 2 3 4)",
                SessionErr(session, "(trans '(1 2 3) '(1 2 3 4) 0)")
            );
            Assert.Equal(
                "bad argument type: coordinate system specification: (1 . 2)",
                SessionErr(session, "(trans '(1 2 3) '(1 . 2) 0)")
            );
            Assert.Equal(
                "bad argument type: coordinate system specification: 1.0",
                SessionErr(session, "(trans '(1 2 3) 1.0 0)")
            );
            Assert.Equal("(0.0 0.0 0.0)", Value(session, "(trans '(1 2 3) '(0 0) 0)"));
            Assert.Equal("(0.0 0.0 0.0)", Value(session, "(trans '(1 2 3) '(0 0 0) 0)"));
            Assert.Equal("(0.0 0.0 0.0)", Value(session, "(trans '(1 2 3) 0 '(0 0 0))"));
            Assert.Equal("(0.0 0.0 0.0)", Value(session, "(trans '(1 2 3) '(1e200 0 0) 0)"));
            // AutoCAD 2021 (rva34lisp-acad/p1.txt [trans-ext-tiny], [trans-ext-tiny2]): tiny vectors stay unnormalised.
            Assert.Equal("(3.0e-13 2.0e-26 -1.0e-13)", Value(session, "(trans '(1 2 3) '(1e-13 0 0) 0)"));
            Assert.Equal("(3.0e-200 0.0 -1.0e-200)", Value(session, "(trans '(1 2 3) '(1e-200 0 0) 0)"));
            Assert.Equal("(3.0 1.0 2.0)", Value(session, "(trans '(1 2 3) '(1 0) 0)"));
            Assert.Equal("(1.0 2.0 3.0)", Value(session, "(trans '(1 2 3) 0 99)"));
            Assert.Equal("nil", Value(session, "(trans '(1 2 3) -1 0)"));
            Assert.Equal("nil", Value(session, "(trans '(1 2 3) 99 0)"));
            Assert.Equal("invalid point: (1.0e+200 0)", SessionErr(session, "(trans '(1e200 0) 0 1)"));
        }

        [Theory]
        // AutoCAD 2021 (rva34lispr2-acad/p4.in, p5.in): +Z of any length is WCS; other normals <= 1e-10 stay unnormalised.
        [InlineData("(trans '(1 2 3) 0 '(0 0 1e-13))", "(1.0 2.0 3.0)")]
        [InlineData("(trans '(1 2 3) 0 '(0 0 1e-300))", "(1.0 2.0 3.0)")]
        [InlineData("(trans '(1 2 3) 0 '(0 0 1e-11))", "(1.0 2.0 3.0)")]
        [InlineData("(trans '(1 2 3) 0 '(0 0 -1e-13))", "(-1.0e-13 2.0e-26 -3.0e-13)")]
        [InlineData("(trans '(1 2 3) 0 '(1e-13 0 1e-13))", "(-2.0e-13 4.0e-26 4.0e-13)")]
        [InlineData("(trans '(1 2 3) 0 '(0 1e-13 0))", "(0.0 0.0 2.0e-13)")]
        [InlineData("(trans '(1 2 3) 0 '(1e-12 0 0))", "(-3.0e-12 2.0e-24 1.0e-12)")]
        [InlineData("(trans '(1 2 3) 0 '(3e-12 0 0))", "(-9.0e-12 1.8e-23 3.0e-12)")]
        [InlineData("(trans '(1 2 3) 0 '(1e-11 0 0))", "(-3.0e-11 2.0e-22 1.0e-11)")]
        [InlineData("(trans '(1 2 3) 0 '(1e-11 1e-11 1e-11))", "(-2.0e-11 0.0 6.0e-11)")]
        [InlineData("(trans '(1 2 3) 0 '(1e-10 0 0))", "(-3.0e-10 2.0e-20 1.0e-10)")]
        [InlineData("(trans '(1 2 3) 0 '(1e-9 0 0))", "(2.0 3.0 1.0)")]
        [InlineData("(trans '(1 2 3) 0 '(1e-11 0 1))", "(1.0 2.0 3.0)")]
        [InlineData("(trans '(1 2 3) 0 '(1e160 0 0))", "(0.0 0.0 0.0)")]
        [InlineData("(trans '(1 2 3) 0 '(1e154 1e154 0))", "(0.0 0.0 0.0)")]
        [InlineData("(trans '(1 2 3) 0 '(1e-163 0 0))", "(-3.0e-163 0.0 1.0e-163)")]
        public void Row18_Trans_TinyAndPositiveZExtrusionVectors_MatchAutoCadP4P5(string expression, string expected)
        {
            CadCommandSession session = NewSession();
            Assert.Equal(expected, Value(session, expression));
        }

        [Theory]
        // AutoCAD 2021 (rvlisp3-acad p6/p7, t-same and t-tt; p6 b-z2x): two extrusion vectors within 1e-10 of each
        // other give the point back unchanged, however tiny they are.
        [InlineData("(trans '(1 2 3) '(1e-11 0 0) '(1e-11 0 0))")]
        [InlineData("(trans '(1 2 3) '(1e-13 0 0) '(0 1e-13 0))")]
        [InlineData("(trans '(1 2 3) '(0 0 1e-13) '(1e-11 0 0))")]
        public void Row18_Trans_BetweenTwoNearlyEqualExtrusionVectors_GivesThePointBack(string expression)
        {
            CadCommandSession session = NewSession();
            Assert.Equal("(1.0 2.0 3.0)", Value(session, expression));
        }

        [Fact]
        public void Row19_Cvunit_RequiresNumberOr2D3DPoint()
        {
            // AutoCAD 2021 (04-geom-ent-ss.txt [cvunit-*], 02-edge-probes.txt):
            Assert.Equal("bad argument type: 2D/3D point: (1)", Err("(cvunit '(1) \"inch\" \"cm\")"));
            Assert.Equal("bad argument type: 2D/3D point: (1 2 3 4)", Err("(cvunit '(1 2 3 4) \"inch\" \"cm\")"));
            Assert.Equal("bad argument type: 2D/3D point: (1 . 2)", Err("(cvunit '(1 . 2) \"inch\" \"cm\")"));
            Assert.Equal("bad argument type: 2D/3D point: (1 \"a\")", Err("(cvunit '(1 \"a\") \"inch\" \"cm\")"));
            Assert.Equal("bad argument type: numberp: nil", Err("(cvunit nil \"inch\" \"cm\")"));
            Assert.Equal("bad argument type: numberp: \"1\"", Err("(cvunit \"1\" \"inch\" \"cm\")"));
            Assert.Equal("invalid point: (1.0e+200 0)", Err("(cvunit '(1e200 0) \"inch\" \"cm\")"));
            Assert.Equal("(2.54 5.08)", Out("(cvunit '(1 2) \"inch\" \"cm\")"));
            Assert.Equal("(2.54 5.08 7.62)", Out("(cvunit '(1 2 3) \"inch\" \"cm\")"));
        }

        [Fact]
        public void Row20_VlCatchAllApply_DottedArgumentList_CatchesLambdaTailMessage()
        {
            // AutoCAD 2021 (rva34lisp-acad/p2.txt): dotted argument list is caught as #<%catch-all-apply-error%>.
            var lisp = new LispInterpreter();

            LispResult r1 = lisp.Run("(setq r1 (vl-catch-all-apply '+ '(1 . 2)))");
            Assert.False(r1.Failed, r1.Error);
            Assert.Equal("#<%catch-all-apply-error%>", r1.Output);
            Assert.Equal("T", lisp.Run("(vl-catch-all-error-p r1)").Output);
            Assert.Equal(
                "\"bad tail of lambda formal arguments list: 2\"",
                lisp.Run("(vl-catch-all-error-message r1)").Output
            );

            LispResult r2 = lisp.Run("(setq r2 (vl-catch-all-apply 'list '(1 2 . 3)))");
            Assert.False(r2.Failed, r2.Error);
            Assert.Equal(
                "\"bad tail of lambda formal arguments list: 3\"",
                lisp.Run("(vl-catch-all-error-message r2)").Output
            );

            LispResult r3 = lisp.Run("(setq r3 (vl-catch-all-apply '(lambda (a b) a) '(1 . 2)))");
            Assert.False(r3.Failed, r3.Error);
            Assert.Equal(
                "\"bad tail of lambda formal arguments list: 2\"",
                lisp.Run("(vl-catch-all-error-message r3)").Output
            );

            // Undefined symbol function still escapes uncaught (02-edge-probes.txt [vca-badfn-dot]).
            Assert.Equal("bad function: NO_SUCH_FN_XYZ", Err("(vl-catch-all-apply 'no_such_fn_xyz '(1 . 2))"));
        }

        [Fact]
        public void Row21_VlaxGetAndPutProperty_CheckVlaObjectBeforeExtraOrMissingArgs()
        {
            CadCommandSession session = NewSession();
            Value(session, "(vl-load-com)");

            // AutoCAD 2021 (05-tbl-sys-vla.txt [vla-getp-*], [vla-putp-*], 02-edge-probes.txt):
            Assert.Equal("bad argument type: VLA-OBJECT nil", SessionErr(session, "(vlax-get-property nil 'Layer 1)"));
            Assert.Equal("too few arguments", SessionErr(session, "(vlax-get-property nil)"));
            Assert.Equal("bad argument type: VLA-OBJECT nil", SessionErr(session, "(vlax-put-property nil 'Layer)"));
            Assert.Equal(
                "bad argument type: VLA-OBJECT nil",
                SessionErr(session, "(vlax-put-property nil 'Layer 1 2)")
            );
            Assert.Equal("too few arguments", SessionErr(session, "(vlax-put-property nil)"));
            Assert.Equal("too many arguments", SessionErr(session, "(vlax-get nil 'Layer 1)"));
            Assert.Equal("too few arguments", SessionErr(session, "(vlax-put nil 'Layer)"));
        }

        #endregion

        #region LOW (Rows 22-33)

        [Fact]
        public void Row22_IntMinValue_UnaryMinusAbsAndDivideByMinusOne_WrapAsInt()
        {
            // AutoCAD 2021 (02-numbers-units.txt [neg-min], [abs-min], [div-min]):
            var lisp = new LispInterpreter();
            lisp.Run("(setq m (- -2147483647 1))");

            Assert.Equal("(-2147483648 INT)", lisp.Run("(list (- m) (type (- m)))").Output);
            Assert.Equal("(-2147483648 INT)", lisp.Run("(list (abs m) (type (abs m)))").Output);
            Assert.Equal("(-2147483648 INT)", lisp.Run("(list (/ m -1) (type (/ m -1)))").Output);
        }

        [Fact]
        public void Row23_Expt_ZeroRealWithNonPositivePower_WritesZeroWithoutDecimal()
        {
            // AutoCAD 2021 (02-numbers-units.txt [expt-00r], [expt-0rneg], 03-edge-probes.txt):
            Assert.Equal("function undefined for 0 in negative power", Err("(expt 0.0 0.0)"));
            Assert.Equal("function undefined for 0 in negative power", Err("(expt 0.0 -1)"));
            Assert.Equal("function undefined for 0 in negative power", Err("(expt -0.0 -1)"));
            Assert.Equal("function undefined for 0 in negative power", Err("(expt 0 0)"));
        }

        [Fact]
        public void Row24_VlPrincToString_NormalizesLoneLfToCrLfWithoutDoublingCrLf()
        {
            // AutoCAD 2021 (02-numbers-units.txt [b1-princ-nl-codes], 05-tbl-sys-vla.txt [ext-princ-crlf], 02-edge-probes.txt):
            Assert.Equal("(97 13 10 98)", Out("(vl-string->list (vl-princ-to-string \"a\\nb\"))"));
            Assert.Equal("(97 13 10 98)", Out("(vl-string->list (vl-princ-to-string \"a\\r\\nb\"))"));
            Assert.Equal("(13 10)", Out("(vl-string->list (vl-princ-to-string \"\\n\"))"));
            Assert.Equal("(13 10 13 10)", Out("(vl-string->list (vl-princ-to-string \"\\r\\n\\n\"))"));
            Assert.Equal("(97 13 98)", Out("(vl-string->list (vl-princ-to-string \"a\\rb\"))"));
            Assert.Equal("(40 97 13 10 98 41)", Out("(vl-string->list (vl-princ-to-string '(\"a\\nb\")))"));
            Assert.Equal("(34 97 92 110 98 34)", Out("(vl-string->list (vl-prin1-to-string \"a\\nb\"))"));
        }

        [Fact]
        public void Row25_GeometryPoints_Exceeding1e99_RaiseInvalidPoint()
        {
            // AutoCAD 2021 (04-geom-ent-ss.txt [dist-huge], 05-tbl-sys-vla.txt, 06-more-edge.txt, 04-point-threshold.txt):
            Assert.Equal("invalid point: (1.0e+200 0)", Err("(distance '(0 0) '(1e200 0))"));
            Assert.Equal("invalid point: (1.0001e+99 0)", Err("(distance '(0 0) '(1.0001e99 0))"));
            Assert.Equal("invalid point: (-1.0001e+99 0)", Err("(distance '(0 0) '(-1.0001e99 0))"));
            Assert.Equal("invalid point: (0 0 1.0001e+99)", Err("(distance '(0 0 0) '(0 0 1.0001e99))"));
            Assert.Equal("invalid point: (inf.0 0)", Err("(distance '(0 0) (list (atof \"inf\") 0))"));
            Assert.Equal("invalid point: (1.0e+200 0)", Err("(angle '(0 0) '(1e200 0))"));
            Assert.Equal("invalid point: (1.0e+200 0)", Err("(polar '(1e200 0) 0 1)"));
            Assert.Equal("invalid point: (1.0e+200 0)", Err("(inters '(0 0) '(1e200 0) '(0 0) '(0 1e200))"));

            // Coordinates up to 1e99 and NaN remain valid; polar result is not capped.
            Assert.Equal("1.0e+99", Out("(distance '(0 0) '(1e99 0))"));
            Assert.Equal("1.41421e+99", Out("(distance '(0 0) '(1e99 1e99))"));
            Assert.Equal("nan.0", Out("(distance '(0 0) (list (atof \"nan\") 0))"));
            Assert.Equal("(1.0e+200 0.0)", Out("(polar '(0 0) 0 1e200)"));
        }

        [Fact]
        public void Row26_TblsearchAndTblnext_ValidateSecondArgTypeAndIncludeDefaultNilInError()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (05-tbl-sys-vla.txt [tbls-badtbl2], [tbln-badtbl], 02-edge-probes.txt):
            Assert.Equal("bad argument type: stringp 1", SessionErr(session, "(tblsearch \"BOGUS\" 1)"));
            Assert.Equal(
                "AutoCAD rejected function: invalid table function argument(s): \"BOGUS\" \"0\" T",
                SessionErr(session, "(tblsearch \"BOGUS\" \"0\" T)")
            );
            Assert.Equal(
                "AutoCAD rejected function: invalid table function argument(s): \"BOGUS\" nil",
                SessionErr(session, "(tblnext \"BOGUS\")")
            );
            Assert.Equal(
                "AutoCAD rejected function: invalid table function argument(s): \"BOGUS\" T",
                SessionErr(session, "(tblnext \"BOGUS\" 1)")
            );
        }

        [Fact]
        public void Row27_Setvar_RejectedSymbolName_PrintsWithoutQuotes()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (06-more-edge.txt [setvar-sym-oor], 02-edge-probes.txt [setvar-sym-bogus]):
            Assert.Equal("AutoCAD variable setting rejected: LUNITS 99", SessionErr(session, "(setvar 'LUNITS 99)"));
            Assert.Equal(
                "AutoCAD variable setting rejected: NO_SUCH_VAR_XYZ 1",
                SessionErr(session, "(setvar 'NO_SUCH_VAR_XYZ 1)")
            );
            Assert.Equal(
                "AutoCAD variable setting rejected: \"LUNITS\" 99",
                SessionErr(session, "(setvar \"LUNITS\" 99)")
            );
        }

        [Fact]
        public void Row28_Apply_NonListOrDottedArgList_RaisesBadArgumentListTail()
        {
            // AutoCAD 2021 (03-lists.txt [apply-badlist], [apply-dot]):
            Assert.Equal("bad argument list tail: 1", Err("(apply '+ 1)"));
            Assert.Equal("bad argument list tail: 2", Err("(apply '+ '(1 . 2))"));
        }

        [Fact]
        public void Row29_ApplyAndMapcar_NilFunction_RaiseBadFunctionNil()
        {
            // AutoCAD 2021 (03-lists.txt [apply-nilfn], 02-edge-probes.txt [mapcar-nil-list], [apply-nil-badlist]):
            Assert.Equal("bad function: nil", Err("(apply nil '(1))"));
            Assert.Equal("bad function: nil", Err("(apply nil 1)"));
            Assert.Equal("bad function: nil", Err("(mapcar nil '(1))"));
            Assert.Equal("no function definition: nil", Err("(apply 'no_such_fn_xyz '(1))"));
            Assert.Equal("no function definition: nil", Err("(mapcar 'no_such_fn_xyz '(1))"));
        }

        [Fact]
        public void Row30_MemberAndSubst_NonListAtom_RaiseConspError()
        {
            // AutoCAD 2021 (03-lists.txt [member-badlist], [subst-badlist]):
            Assert.Equal("bad argument type: consp 1", Err("(member 'a 1)"));
            Assert.Equal("bad argument type: consp 1", Err("(subst 'x 'a 1)"));
        }

        [Fact]
        public void Row31_Nth_ChecksConspBeforeIndex()
        {
            // AutoCAD 2021 (03-lists.txt [nth-neg-nil], 02-edge-probes.txt [nth-neg-atom], [nth-str-nil]):
            Assert.Equal("bad argument type: consp nil", Err("(nth -1 nil)"));
            Assert.Equal("bad argument type: consp 1", Err("(nth -1 1)"));
            Assert.Equal("bad argument type: consp nil", Err("(nth \"a\" nil)"));
            Assert.Equal("bad argument value: non-negative: -1", Err("(nth -1 '(1 2))"));
        }

        [Fact]
        public void Row32_Ssname_NonNumberIndex_RaisesNumberpError()
        {
            CadCommandSession session = NewSession();
            Value(session, "(setq ss (ssadd))");

            // AutoCAD 2021 (04-geom-ent-ss.txt [ssname-badidx]):
            Assert.Equal("bad argument type: numberp: \"0\"", SessionErr(session, "(ssname ss \"0\")"));
        }

        [Fact]
        public void Row33_Entget_DottedAppList_RaisesBadListOrTail()
        {
            CadCommandSession session = NewSession();
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))");

            // AutoCAD 2021 (04-geom-ent-ss.txt [entget-apps-dot]):
            Assert.Equal("bad list (or tail): 1", SessionErr(session, "(entget (entlast) '(\"*\" . 1))"));
        }

        #endregion
    }
}
