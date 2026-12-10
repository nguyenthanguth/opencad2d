using System;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Audit69 rows 5, 10, 11 and 14 to 20: vlax variants, safearrays, <c>equal</c> on VLA-OBJECTs and variants,
    /// <c>vlax-make-variant</c>/<c>vlax-variant-change-type</c>, OLE number/Boolean parsing and variant printing,
    /// error messages of safearray/<c>vlax-3d-point</c>/<c>vlax-tmatrix</c>, and symbol casing after <c>(vl-load-com)</c>.
    /// Measured against AutoCAD 2021's accoreconsole (<c>probe-vx69c</c>, <c>probe-vx69c-2</c>).
    /// </summary>
    [Collection("LispSerial")]
    public sealed class LispAudit69Vx69cTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static LispInterpreter Loaded()
        {
            var lisp = new LispInterpreter();
            lisp.Run("(vl-load-com)");
            return lisp;
        }

        private static string Out(string expression) => Loaded().Run(expression).Output;

        private static CadCommandSession DrawnSession()
        {
            CadCommandSession session = Session(Blank());
            session.Feed("(setvar \"CMDECHO\" 0)");
            session.Feed("(vl-load-com)");
            return session;
        }

        #region Row 5: nil in vlax-safearray-fill and vlax-safearray-put-element

        [Theory]
        [InlineData(
            "(vlax-safearray->list (vlax-safearray-fill (vlax-make-safearray vlax-vbInteger '(0 . 1)) '(nil nil)))",
            "(0 0)"
        )]
        [InlineData(
            "(vlax-safearray->list (vlax-safearray-fill (vlax-make-safearray vlax-vbLong '(0 . 1)) '(nil nil)))",
            "(0 0)"
        )]
        [InlineData(
            "(vlax-safearray->list (vlax-safearray-fill (vlax-make-safearray vlax-vbSingle '(0 . 1)) '(nil nil)))",
            "(0.0 0.0)"
        )]
        [InlineData(
            "(vlax-safearray->list (vlax-safearray-fill (vlax-make-safearray vlax-vbDouble '(0 . 1)) '(nil nil)))",
            "(0.0 0.0)"
        )]
        [InlineData(
            "(vlax-safearray->list (vlax-safearray-fill (vlax-make-safearray vlax-vbString '(0 . 1)) '(nil nil)))",
            "(\"\" \"\")"
        )]
        [InlineData(
            "(vlax-safearray->list (vlax-safearray-fill (vlax-make-safearray vlax-vbBoolean '(0 . 1)) '(nil nil)))",
            "(:vlax-false :vlax-false)"
        )]
        [InlineData(
            "(vlax-safearray->list (vlax-safearray-fill (vlax-make-safearray vlax-vbVariant '(0 . 1)) '(nil nil)))",
            "(#<variant 0 > #<variant 0 >)"
        )]
        [InlineData(
            "(vlax-safearray-fill (vlax-make-safearray vlax-vbObject '(0 . 1)) '(nil nil))",
            "; error: lisp value has no coercion to VARIANT with this type:  nil"
        )]
        [InlineData(
            "(progn (setq a (vlax-safearray-fill (vlax-make-safearray vlax-vbInteger '(0 . 1)) '(7 8))) (list (vlax-safearray-put-element a 0 nil) (vlax-safearray->list a)))",
            "(nil (0 8))"
        )]
        [InlineData(
            "(progn (setq a (vlax-safearray-fill (vlax-make-safearray vlax-vbDouble '(0 . 1)) '(7.5 8.5))) (list (vlax-safearray-put-element a 0 nil) (vlax-safearray->list a)))",
            "(nil (0.0 8.5))"
        )]
        [InlineData(
            "(progn (setq a (vlax-safearray-fill (vlax-make-safearray vlax-vbString '(0 . 1)) '(\"a\" \"b\"))) (list (vlax-safearray-put-element a 0 nil) (vlax-safearray->list a)))",
            "(nil (\"\" \"b\"))"
        )]
        [InlineData(
            "(vlax-safearray-put-element (vlax-make-safearray vlax-vbObject '(0 . 1)) 0 nil)",
            "; error: lisp value has no coercion to VARIANT with this type:  nil"
        )]
        public void Row05_SafearrayFillAndPutElement_CoerceNilAsAutoCad2021(string expression, string expected)
        {
            Assert.Equal(expected, Out(expression));
        }

        #endregion

        #region Row 10: equal on LispVlaObject (TrueColor and released objects)

        [Fact]
        public void Row10_EqualOnVlaObjects_DistinguishesTrueColorCopiesAndReleasedObjects()
        {
            // Follows COM pointer identity (unmeasured in AutoCAD GUI; accoreconsole has no VLA-OBJECTs).
            CadCommandSession session = DrawnSession();
            session.Feed("(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0) (62 . 1)))");
            session.Feed("(setq eRed (entlast) redObj (vlax-ename->vla-object eRed))");
            session.Feed("(entmake '((0 . \"LINE\") (10 0.0 5.0 0.0) (11 10.0 5.0 0.0) (62 . 5)))");
            session.Feed("(setq eBlue (entlast) blueObj (vlax-ename->vla-object eBlue))");
            session.Feed("(setq c1 (vla-get-TrueColor redObj) c2 (vla-get-TrueColor blueObj))");

            Assert.Equal("nil", session.Lisp.Run("(equal c1 c2)").Output);
            Assert.Equal("T", session.Lisp.Run("(equal c1 c1)").Output);

            session.Feed("(setq a (vlax-ename->vla-object eRed) b (vlax-ename->vla-object eRed))");
            Assert.Equal("T", session.Lisp.Run("(equal a b)").Output);
            session.Feed("(vlax-release-object a)");
            Assert.Equal("nil", session.Lisp.Run("(equal a b)").Output);
            Assert.Equal("T", session.Lisp.Run("(equal a a)").Output);

            session.Feed("(vlax-release-object b)");
            Assert.Equal("T", session.Lisp.Run("(equal a b)").Output);
        }

        #endregion

        #region Row 11: equal with fuzz on variants and safearrays

        [Theory]
        [InlineData("(equal (vlax-make-variant 1.0) (vlax-make-variant 1.001) 0.01)", "nil")]
        [InlineData("(equal (vlax-make-variant 1.0) (vlax-make-variant 1.0) 0.01)", "T")]
        [InlineData("(equal (vlax-make-variant 1) (vlax-make-variant 2) 5)", "nil")]
        [InlineData(
            "(equal (vlax-make-variant 1.0 vlax-vbSingle) (vlax-make-variant 1.001 vlax-vbSingle) 0.01)",
            "nil"
        )]
        [InlineData(
            "(equal (vlax-safearray-fill (vlax-make-safearray vlax-vbDouble '(0 . 0)) '(1.0)) (vlax-safearray-fill (vlax-make-safearray vlax-vbDouble '(0 . 0)) '(1.001)) 0.01)",
            "nil"
        )]
        [InlineData(
            "(equal (vlax-safearray-fill (vlax-make-safearray vlax-vbDouble '(0 . 0)) '(1.0)) (vlax-safearray-fill (vlax-make-safearray vlax-vbDouble '(0 . 0)) '(1.0)) 0.01)",
            "T"
        )]
        [InlineData("(equal (list (vlax-make-variant 1.0)) (list (vlax-make-variant 1.001)) 0.01)", "nil")]
        [InlineData("(equal (list 1.0 (vlax-make-variant 1.0)) (list 1.001 (vlax-make-variant 1.0)) 0.01)", "T")]
        public void Row11_EqualWithFuzz_IgnoresFuzzInsideVariantsAndSafearrays(string expression, string expected)
        {
            Assert.Equal(expected, Out(expression));
        }

        #endregion

        #region Row 14: vlax-make-variant with types 0 and 1 validates source value

        [Theory]
        [InlineData(
            "(vlax-make-variant 'foo vlax-vbEmpty)",
            "; error: lisp value has no coercion to VARIANT with this type:  FOO"
        )]
        [InlineData(
            "(vlax-make-variant 'foo vlax-vbNull)",
            "; error: lisp value has no coercion to VARIANT with this type:  FOO"
        )]
        [InlineData(
            "(vlax-make-variant '(1 2) vlax-vbEmpty)",
            "; error: lisp value has no coercion to VARIANT with this type:  (1 2)"
        )]
        [InlineData(
            "(vlax-make-variant '(1 2) vlax-vbNull)",
            "; error: lisp value has no coercion to VARIANT with this type:  (1 2)"
        )]
        [InlineData(
            "(vlax-make-variant (vlax-3d-point 1 2 3) vlax-vbEmpty)",
            "; error: lisp value has no coercion to VARIANT with this type:  #<variant 8197 ...>"
        )]
        [InlineData(
            "(vlax-make-variant (vlax-3d-point 1 2 3) vlax-vbNull)",
            "; error: lisp value has no coercion to VARIANT with this type:  #<variant 8197 ...>"
        )]
        [InlineData(
            "(vlax-make-variant (vlax-make-variant nil vlax-vbNull) vlax-vbEmpty)",
            "; error: lisp value has no coercion to VARIANT with this type:  #<variant 1 ...>"
        )]
        [InlineData("(vlax-variant-change-type (vlax-make-variant nil vlax-vbNull) vlax-vbEmpty)", "nil")]
        [InlineData("(vlax-make-variant 5 vlax-vbEmpty)", "#<variant 0 >")]
        [InlineData("(vlax-make-variant 5 vlax-vbNull)", "#<variant 1 ...>")]
        public void Row14_MakeVariantEmptyOrNull_ValidatesSourceValue(string expression, string expected)
        {
            Assert.Equal(expected, Out(expression));
        }

        [Fact]
        public void Row14_MakeVariantAndChangeType_VlaObjectToEmptyOrNull_FollowsOleVariantChangeType()
        {
            // Follows OLE VariantChangeType (accoreconsole has no VLA-OBJECTs, so not measured in AutoCAD).
            LispInterpreter lisp = Loaded();
            lisp.SetValue("o", new LispVlaObject(LispVlaKind.Entity, "IAcadLine", "2A"));

            Assert.Equal("#<variant 0 >", lisp.Run("(vlax-make-variant o vlax-vbEmpty)").Output);
            Assert.Equal("#<variant 1 ...>", lisp.Run("(vlax-make-variant o vlax-vbNull)").Output);
            Assert.Equal(
                "#<variant 0 >",
                lisp.Run("(vlax-variant-change-type (vlax-make-variant o) vlax-vbEmpty)").Output
            );
            Assert.Equal(
                "#<variant 1 ...>",
                lisp.Run("(vlax-variant-change-type (vlax-make-variant o) vlax-vbNull)").Output
            );
            Assert.Equal("nil", lisp.Run("(vlax-variant-change-type (vlax-make-variant o) vlax-vbString)").Output);
        }

        #endregion

        #region Row 15: TryBoolean rejects whitespace around True/False

        [Theory]
        [InlineData(
            "(vlax-make-variant \" true \" vlax-vbBoolean)",
            "; error: lisp value has no coercion to VARIANT with this type:  \" true \""
        )]
        [InlineData(
            "(vlax-make-variant \" true\" vlax-vbBoolean)",
            "; error: lisp value has no coercion to VARIANT with this type:  \" true\""
        )]
        [InlineData(
            "(vlax-make-variant \"true \" vlax-vbBoolean)",
            "; error: lisp value has no coercion to VARIANT with this type:  \"true \""
        )]
        [InlineData(
            "(vlax-make-variant \" false \" vlax-vbBoolean)",
            "; error: lisp value has no coercion to VARIANT with this type:  \" false \""
        )]
        [InlineData("(vlax-variant-change-type (vlax-make-variant \" true \") vlax-vbBoolean)", "nil")]
        [InlineData("(vlax-make-variant \"true\" vlax-vbBoolean)", "#<variant 11 -1>")]
        [InlineData("(vlax-make-variant \"False\" vlax-vbBoolean)", "#<variant 11 0>")]
        [InlineData("(vlax-make-variant \"#TRUE#\" vlax-vbBoolean)", "#<variant 11 -1>")]
        [InlineData("(vlax-make-variant \"#FALSE#\" vlax-vbBoolean)", "#<variant 11 0>")]
        [InlineData("(vlax-make-variant \" 1 \" vlax-vbBoolean)", "#<variant 11 -1>")]
        [InlineData("(vlax-make-variant \" 0 \" vlax-vbBoolean)", "#<variant 11 0>")]
        public void Row15_BooleanFromString_DoesNotTrimTrueOrFalse(string expression, string expected)
        {
            Assert.Equal(expected, Out(expression));
        }

        #endregion

        #region Row 16: Variant printing for vlax-vbNull, Double and Single

        [Theory]
        [InlineData("(vlax-make-variant nil vlax-vbNull)", "#<variant 1 ...>")]
        [InlineData("(vlax-variant-change-type (vlax-make-variant 5) vlax-vbNull)", "#<variant 1 ...>")]
        [InlineData("(vlax-make-variant 0.00001)", "#<variant 5 0.00001>")]
        [InlineData("(vlax-make-variant 1e-14)", "#<variant 5 0.00000000000001>")]
        [InlineData("(vlax-make-variant 1e-15)", "#<variant 5 0.000000000000001>")]
        [InlineData("(vlax-make-variant -1e-15)", "#<variant 5 -0.000000000000001>")]
        [InlineData("(vlax-make-variant 1.5e-14)", "#<variant 5 0.000000000000015>")]
        [InlineData("(vlax-make-variant 1.25e-14)", "#<variant 5 1.25E-14>")]
        [InlineData("(vlax-make-variant 1.5e-15)", "#<variant 5 1.5E-15>")]
        [InlineData("(vlax-make-variant 1e-16)", "#<variant 5 1E-16>")]
        [InlineData("(vlax-make-variant -1e-16)", "#<variant 5 -1E-16>")]
        [InlineData("(vlax-make-variant 1.2345678901e-5)", "#<variant 5 0.000012345678901>")]
        [InlineData("(vlax-make-variant 1.23456789012e-5)", "#<variant 5 1.23456789012E-05>")]
        [InlineData("(vlax-make-variant 1e14)", "#<variant 5 100000000000000>")]
        [InlineData("(vlax-make-variant 1e15)", "#<variant 5 1E+15>")]
        [InlineData(
            "(vlax-variant-value (vlax-variant-change-type (vlax-make-variant 1e-15) vlax-vbString))",
            "\"0.000000000000001\""
        )]
        [InlineData("(vlax-make-variant 1e-5 vlax-vbSingle)", "#<variant 4 0.00001>")]
        [InlineData("(vlax-make-variant 1e-7 vlax-vbSingle)", "#<variant 4 0.0000001>")]
        [InlineData("(vlax-make-variant 1.5e-6 vlax-vbSingle)", "#<variant 4 0.0000015>")]
        [InlineData("(vlax-make-variant 1.25e-6 vlax-vbSingle)", "#<variant 4 1.25E-06>")]
        [InlineData("(vlax-make-variant 1.5e-7 vlax-vbSingle)", "#<variant 4 1.5E-07>")]
        [InlineData("(vlax-make-variant 1e-8 vlax-vbSingle)", "#<variant 4 1E-08>")]
        [InlineData("(vlax-make-variant 1e6 vlax-vbSingle)", "#<variant 4 1000000>")]
        [InlineData("(vlax-make-variant 1e7 vlax-vbSingle)", "#<variant 4 1E+07>")]
        [InlineData(
            "(vlax-variant-value (vlax-variant-change-type (vlax-make-variant 1e-7 vlax-vbSingle) vlax-vbString))",
            "\"0.0000001\""
        )]
        [InlineData(
            "(vlax-safearray->list (vlax-safearray-fill (vlax-make-safearray vlax-vbString '(0 . 0)) (list (vlax-make-variant 0.1 vlax-vbSingle))))",
            "(\"0.1\")"
        )]
        [InlineData(
            "(vlax-safearray->list (progn (setq a (vlax-make-safearray vlax-vbString '(0 . 0))) (vlax-safearray-put-element a 0 (vlax-make-variant 0.1 vlax-vbSingle)) a))",
            "(\"0.1\")"
        )]
        public void Row16_VariantPrinting_MatchesAutoCad2021NullAndDecimalThresholds(string expression, string expected)
        {
            Assert.Equal(expected, Out(expression));
        }

        #endregion

        #region Row 17: Error messages of safearray, vlax-3d-point, vlax-tmatrix

        [Theory]
        [InlineData("(vlax-make-safearray vlax-vbDouble '(0 1))", "; error: bad argument type: fixnump: (1)")]
        [InlineData("(vlax-make-safearray vlax-vbDouble '(0))", "; error: bad argument type: fixnump: nil")]
        [InlineData(
            "(vlax-safearray-fill (vlax-make-safearray vlax-vbDouble '(0 . 1)) 1)",
            "; error: vlax-safearray-fill failed.  Invalid initialization list. #<safearray...> 1"
        )]
        [InlineData(
            "(vlax-safearray-fill (vlax-make-safearray vlax-vbDouble '(0 . 1)) '(1 . 2))",
            "; error: bad list: 2"
        )]
        [InlineData(
            "(vlax-safearray-fill (vlax-make-safearray vlax-vbDouble '(0 . 1) '(0 . 1)) '((1 2) . 3))",
            "; error: bad list: 3"
        )]
        [InlineData(
            "(vlax-safearray-fill (vlax-make-safearray vlax-vbDouble '(0 . 1) '(0 . 1)) '((1 . 2) (3 4)))",
            "; error: bad list: 2"
        )]
        [InlineData(
            "(vlax-safearray-put-element (vlax-make-safearray vlax-vbDouble '(0 . 1) '(0 . 1)) 1 99)",
            "; error: Illegal count of array indices. "
        )]
        [InlineData(
            "(vlax-safearray-put-element (vlax-make-safearray vlax-vbDouble '(0 . 1) '(0 . 1)) 0 1 2 99)",
            "; error: Illegal count of array indices. "
        )]
        [InlineData("(vlax-3d-point nil)", "; error: bad 3D point: nil")]
        [InlineData("(vlax-3d-point '(1 . 2))", "; error: bad list: 2")]
        [InlineData("(vlax-3d-point '(1 2 . 3))", "; error: bad list: 3")]
        [InlineData("(vlax-tmatrix 1)", "; error: bad argument type: listp 1")]
        [InlineData("(vlax-tmatrix '((1 0 0 0) (0 1 0 0) (0 0 1 0) (0 0 0 . 1)))", "; error: bad list: 1")]
        [InlineData("(vlax-tmatrix '((1 0 0 0) (0 1 0 0) (0 0 1 0) . 5))", "; error: bad list: 5")]
        [InlineData("(vlax-tmatrix '((1 0 0 0) (0 1 0 0) (0 0 1 0) 5))", "; error: bad argument type: listp 5")]
        [InlineData(
            "(vlax-tmatrix '((1 0 0 0) (0 1 0 0) (0 0 1 0) (0 0 0 \"a\")))",
            "; error: bad argument type: numberp: \"a\""
        )]
        public void Row17_ErrorMessages_MatchAutoCad2021(string expression, string expected)
        {
            Assert.Equal(expected, Out(expression));
        }

        #endregion

        #region Row 18: vlax-variant-change-type returns a new copy on same type

        [Theory]
        [InlineData(
            "(progn (setq v1 (vlax-make-variant 5)) (list (eq v1 (vlax-variant-change-type v1 vlax-vbLong)) (equal v1 (vlax-variant-change-type v1 vlax-vbLong))))",
            "(nil T)"
        )]
        [InlineData(
            "(progn (setq v1 (vlax-make-variant \"a\")) (list (eq v1 (vlax-variant-change-type v1 vlax-vbString)) (equal v1 (vlax-variant-change-type v1 vlax-vbString))))",
            "(nil T)"
        )]
        [InlineData(
            "(progn (setq v1 (vlax-make-variant)) (list (eq v1 (vlax-variant-change-type v1 vlax-vbEmpty)) (equal v1 (vlax-variant-change-type v1 vlax-vbEmpty))))",
            "(nil T)"
        )]
        [InlineData(
            "(progn (setq v1 (vlax-make-variant nil vlax-vbNull)) (list (eq v1 (vlax-variant-change-type v1 vlax-vbNull)) (equal v1 (vlax-variant-change-type v1 vlax-vbNull))))",
            "(nil T)"
        )]
        [InlineData(
            "(progn (setq v1 (vlax-make-variant 5)) (list (eq v1 (vlax-make-variant v1)) (eq v1 (vlax-make-variant v1 vlax-vbLong))))",
            "(nil nil)"
        )]
        public void Row18_ChangeTypeSameType_ReturnsDistinctCopy(string expression, string expected)
        {
            Assert.Equal(expected, Out(expression));
        }

        #endregion

        #region Row 19: Registered symbol casing after (vl-load-com)

        [Fact]
        public void Row19_RegisteredSymbolCasing_MatchesAutoCad2021()
        {
            CadCommandSession session = DrawnSession();

            Assert.Equal(
                "\"(vla-get-LineWeight vla-put-LineWeight vla-get-angle vlax-dump-Object variant variant-value variant-type safearray safearray-value safearray-get-dim safearray-get-l-bound safearray-get-u-bound safearray-get-element safearray-put-element safearray-type)\"",
                session
                    .Lisp.Run(
                        "(vl-prin1-to-string '(vla-get-Lineweight vla-put-Lineweight vla-get-Angle vlax-dump-object variant variant-value variant-type safearray safearray-value safearray-get-dim safearray-get-l-bound safearray-get-u-bound safearray-get-element safearray-put-element safearray-type))"
                    )
                    .Output
            );

            Assert.Matches(@"^#<SUBR @[0-9a-f]+ vla-get-LineWeight>$", session.Lisp.Run("vla-get-Lineweight").Output);
            Assert.Matches(@"^#<SUBR @[0-9a-f]+ vla-put-LineWeight>$", session.Lisp.Run("vla-put-Lineweight").Output);
            Assert.Matches(@"^#<SUBR @[0-9a-f]+ vla-get-angle>$", session.Lisp.Run("vla-get-Angle").Output);
            Assert.Matches(@"^#<SUBR @[0-9a-f]+ vlax-dump-Object>$", session.Lisp.Run("vlax-dump-object").Output);
        }

        #endregion

        #region Row 20: TryNumber accepts thousands commas, VB &H hex, &O octal and D exponent

        [Theory]
        [InlineData("(vlax-make-variant \"1,000\" vlax-vbDouble)", "#<variant 5 1000>")]
        [InlineData("(vlax-make-variant \"1,000\" vlax-vbLong)", "#<variant 3 1000>")]
        [InlineData("(vlax-make-variant \"1,000\" vlax-vbInteger)", "#<variant 2 1000>")]
        [InlineData("(vlax-make-variant \"1,000.5\" vlax-vbDouble)", "#<variant 5 1000.5>")]
        [InlineData("(vlax-make-variant \"1.2,3\" vlax-vbDouble)", "#<variant 5 1.23>")]
        [InlineData("(vlax-make-variant \"1,,0\" vlax-vbDouble)", "#<variant 5 10>")]
        [InlineData("(vlax-make-variant \"1,\" vlax-vbDouble)", "#<variant 5 1>")]
        [InlineData("(vlax-make-variant \"1,234,567\" vlax-vbLong)", "#<variant 3 1234567>")]
        // Review round 2 (.claude/tmp/ht70-review-acad/r2.utf8.txt): a comma after the exponent letter is refused, a comma
        // right after a decimal point that follows a digit is dropped.
        [InlineData("(vlax-make-variant \"1.,5\" vlax-vbDouble)", "#<variant 5 1.5>")]
        [InlineData("(vlax-make-variant \"1,.5\" vlax-vbDouble)", "#<variant 5 1.5>")]
        [InlineData("(vlax-make-variant \"1.5,\" vlax-vbDouble)", "#<variant 5 1.5>")]
        [InlineData("(vlax-make-variant \"1,e2\" vlax-vbDouble)", "#<variant 5 100>")]
        [InlineData("(vlax-make-variant \"1.2,3,4\" vlax-vbDouble)", "#<variant 5 1.234>")]
        [InlineData("(vlax-make-variant \"-1,0\" vlax-vbDouble)", "#<variant 5 -10>")]
        [InlineData(
            "(vlax-make-variant \"1e1,0\" vlax-vbDouble)",
            "; error: lisp value has no coercion to VARIANT with this type:  \"1e1,0\""
        )]
        [InlineData(
            "(vlax-make-variant \"1d1,0\" vlax-vbDouble)",
            "; error: lisp value has no coercion to VARIANT with this type:  \"1d1,0\""
        )]
        [InlineData("(vlax-make-variant \"1,000\" vlax-vbBoolean)", "#<variant 11 -1>")]
        [InlineData(
            "(vlax-make-variant \",5\" vlax-vbDouble)",
            "; error: lisp value has no coercion to VARIANT with this type:  \",5\""
        )]
        [InlineData("(vlax-make-variant \"&H10\" vlax-vbLong)", "#<variant 3 16>")]
        [InlineData("(vlax-make-variant \"&H10\" vlax-vbInteger)", "#<variant 2 16>")]
        [InlineData("(vlax-make-variant \"&H10\" vlax-vbDouble)", "#<variant 5 16>")]
        [InlineData("(vlax-make-variant \"&H10\" vlax-vbSingle)", "#<variant 4 16>")]
        [InlineData("(vlax-make-variant \"&H10\" vlax-vbBoolean)", "#<variant 11 -1>")]
        [InlineData("(vlax-make-variant \"&hff\" vlax-vbLong)", "#<variant 3 255>")]
        [InlineData("(vlax-make-variant \" &H10 \" vlax-vbLong)", "#<variant 3 16>")]
        [InlineData("(vlax-make-variant \"&H8000\" vlax-vbInteger)", "#<variant 2 -32768>")]
        [InlineData("(vlax-make-variant \"&H8000\" vlax-vbLong)", "#<variant 3 32768>")]
        [InlineData("(vlax-make-variant \"&HFFFF\" vlax-vbInteger)", "#<variant 2 -1>")]
        [InlineData("(vlax-make-variant \"&HFFFF\" vlax-vbLong)", "#<variant 3 65535>")]
        [InlineData("(vlax-make-variant \"&HFFFFFFFF\" vlax-vbLong)", "#<variant 3 -1>")]
        [InlineData(
            "(vlax-make-variant \"&H10000\" vlax-vbInteger)",
            "; error: lisp value has no coercion to VARIANT with this type:  \"&H10000\""
        )]
        [InlineData(
            "(vlax-make-variant \"&H100000000\" vlax-vbLong)",
            "; error: lisp value has no coercion to VARIANT with this type:  \"&H100000000\""
        )]
        [InlineData(
            "(vlax-make-variant \"-&H10\" vlax-vbLong)",
            "; error: lisp value has no coercion to VARIANT with this type:  \"-&H10\""
        )]
        [InlineData(
            "(vlax-make-variant \"&H\" vlax-vbLong)",
            "; error: lisp value has no coercion to VARIANT with this type:  \"&H\""
        )]
        [InlineData("(vlax-make-variant \"&O10\" vlax-vbLong)", "#<variant 3 8>")]
        [InlineData("(vlax-make-variant \"&o77\" vlax-vbInteger)", "#<variant 2 63>")]
        [InlineData("(vlax-make-variant \"&O177777\" vlax-vbInteger)", "#<variant 2 -1>")]
        [InlineData("(vlax-make-variant \"&O10\" vlax-vbDouble)", "#<variant 5 8>")]
        [InlineData(
            "(vlax-make-variant \"&O8\" vlax-vbLong)",
            "; error: lisp value has no coercion to VARIANT with this type:  \"&O8\""
        )]
        [InlineData("(vlax-make-variant \"1d3\" vlax-vbDouble)", "#<variant 5 1000>")]
        [InlineData("(vlax-make-variant \"1.5D-2\" vlax-vbDouble)", "#<variant 5 0.015>")]
        public void Row20_NumberFromString_SupportsCommasHexOctalAndDExponent(string expression, string expected)
        {
            Assert.Equal(expected, Out(expression));
        }

        #endregion
    }
}
