using System;
using System.Text.RegularExpressions;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The print names of the ActiveX functions and of their old names, and which of them are one function, against AutoCAD
    /// 2021's accoreconsole (probe s1 of the SUBR print names: <c>(vl-prin1-to-string name)</c> of every function this library
    /// has after <c>(vl-load-com)</c>, and <c>eq</c> of every pair of an old name and its <c>vlax-</c> one). The address a SUBR
    /// prints is made up, so each row has it taken out.
    /// </summary>
    [Collection("LispSerial")]
    public sealed class LispSubrNamesTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        // A session on a blank drawing, where the functions of the drawing exist too, with the library loaded.
        private static CadCommandSession Loaded()
        {
            CadCommandSession session = Session(Blank());
            session.Lisp.Run("(vl-load-com)");
            return session;
        }

        private static string Run(CadCommandSession session, string expression) => session.Lisp.Run(expression).Output;

        private static string Printed(CadCommandSession session, string expression) =>
            Regex.Replace(Run(session, "(vl-prin1-to-string " + expression + ")"), "@[0-9a-f]+", "@0");

        [Theory]
        [InlineData("vlax-get-acad-object", "\"#<SUBR @0 vlax-get-acad-object>\"")]
        [InlineData("vlax-ename->vla-object", "\"#<SUBR @0 vlax-ename->vla-object>\"")]
        [InlineData("vlax-vla-object->ename", "\"#<SUBR @0 vlax-vla-object->ename>\"")]
        [InlineData("vlax-make-variant", "\"#<SUBR @0 vlax-make-variant>\"")]
        [InlineData("vlax-variant-type", "\"#<SUBR @0 vlax-variant-type>\"")]
        [InlineData("vlax-variant-value", "\"#<SUBR @0 vlax-variant-value>\"")]
        [InlineData("vlax-safearray->list", "\"#<SUBR @0 vlax-safearray->list>\"")]
        [InlineData("vlax-safearray-get-dim", "\"#<SUBR @0 vlax-safearray-get-dim>\"")]
        [InlineData("vlax-3d-point", "\"#<SUBR @0 vlax-3d-point>\"")]
        [InlineData("vlax-ldata-put", "\"#<SUBR @0 vlax-ldata-put>\"")]
        [InlineData("vlax-ldata-get", "\"#<SUBR @0 vlax-ldata-get>\"")]
        [InlineData("vlax-ldata-delete", "\"#<SUBR @0 vlax-ldata-delete>\"")]
        [InlineData("vlax-ldata-list", "\"#<SUBR @0 vlax-ldata-list>\"")]
        [InlineData("vlax-ldata-test", "\"#<SUBR @0 vlax-ldata-test>\"")]
        [InlineData("vlax-queueexpr", "\"#<SUBR @0 vlax-queueexpr>\"")]
        [InlineData("vlax-reg-app", "\"#<SUBR @0 vlax-reg-app>\"")]
        [InlineData("vlax-product-key", "\"#<SUBR @0 vlax-product-key>\"")]
        [InlineData("vlax-get", "\"#<SUBR @0 vlax-get>\"")]
        [InlineData("vlax-get-property", "\"#<SUBR @0 vlax-get-property>\"")]
        [InlineData("vlax-invoke", "\"#<SUBR @0 vlax-invoke>\"")]
        [InlineData("vlax-invoke-method", "\"#<SUBR @0 vlax-invoke-method>\"")]
        [InlineData("vlax-curve-getArea", "\"#<SUBR @0 vlax-curve-getArea>\"")]
        [InlineData("vlax-curve-isClosed", "\"#<SUBR @0 vlax-curve-isClosed>\"")]
        [InlineData("vlax-map-collection", "\"#<SUBR @0 vlax-map-Collection>\"")]
        [InlineData("vlax-dump-object", "\"#<SUBR @0 vlax-dump-Object>\"")]
        [InlineData("vla-get-name", "\"#<SUBR @0 vla-get-Name>\"")]
        // Not renamed: vlax-for and the two commands exist before the load, in upper case, and stay so.
        [InlineData("vlax-for", "\"#<SUBR @0 VLAX-FOR>\"")]
        [InlineData("vlax-add-cmd", "\"#<SUBR @0 VLAX-ADD-CMD>\"")]
        [InlineData("vlax-remove-cmd", "\"#<SUBR @0 VLAX-REMOVE-CMD>\"")]
        public void AVlaxFunctionPrintsInTheCaseItIsRegisteredIn(string name, string expected)
        {
            Assert.Equal(expected, Printed(Loaded(), name));
        }

        [Fact]
        public void TheSymbolsOfTheVlaxFunctionsPrintInLowerCaseOnceTheLibraryIsLoaded()
        {
            // AutoCAD 2021, probe s3: the six that ours has before the load print lower case after it, as the others do; the three
            // that AutoCAD has before the load stay upper case.
            CadCommandSession session = Loaded();

            Assert.Equal(
                "\"(vlax-ldata-put vlax-ldata-get vlax-ldata-delete vlax-ldata-list vlax-ldata-test vlax-queueexpr VLAX-FOR VLAX-ADD-CMD VLAX-REMOVE-CMD)\"",
                Run(
                    session,
                    "(vl-prin1-to-string '(vlax-ldata-put vlax-ldata-get vlax-ldata-delete vlax-ldata-list vlax-ldata-test vlax-queueexpr vlax-for vlax-add-cmd vlax-remove-cmd))"
                )
            );
        }

        [Fact]
        public void TheSymbolsOfTheLdataFunctionsPrintInUpperCaseBeforeTheLibraryIsLoaded()
        {
            // AutoCAD 2021, probe s3, before (vl-load-com): a plain symbol prints in upper case.
            CadCommandSession session = Session(Blank());

            Assert.Equal(
                "\"(VLAX-LDATA-GET VLAX-QUEUEEXPR VLAX-FOR)\"",
                Run(session, "(vl-prin1-to-string '(vlax-ldata-get vlax-queueexpr vlax-for))")
            );
        }

        [Theory]
        [InlineData("variant", "\"#<SUBR @0 variant>\"")]
        [InlineData("variant-value", "\"#<SUBR @0 variant-value>\"")]
        [InlineData("variant-type", "\"#<SUBR @0 variant-type>\"")]
        [InlineData("safearray", "\"#<SUBR @0 safearray>\"")]
        [InlineData("safearray-value", "\"#<SUBR @0 safearray-value>\"")]
        [InlineData("safearray-get-dim", "\"#<SUBR @0 safearray-get-dim>\"")]
        [InlineData("safearray-get-l-bound", "\"#<SUBR @0 safearray-get-l-bound>\"")]
        [InlineData("safearray-get-u-bound", "\"#<SUBR @0 safearray-get-u-bound>\"")]
        [InlineData("safearray-get-element", "\"#<SUBR @0 safearray-get-element>\"")]
        [InlineData("safearray-put-element", "\"#<SUBR @0 safearray-put-element>\"")]
        [InlineData("safearray-type", "\"#<SUBR @0 safearray-type>\"")]
        public void AnOldNamePrintsAsItselfNotAsTheVlaxFunction(string name, string expected)
        {
            Assert.Equal(expected, Printed(Loaded(), name));
        }

        [Theory]
        [InlineData("variant-value", "vlax-variant-value")]
        [InlineData("safearray-value", "vlax-safearray->list")]
        [InlineData("variant", "vlax-make-variant")]
        [InlineData("variant-type", "vlax-variant-type")]
        [InlineData("safearray", "vlax-make-safearray")]
        [InlineData("safearray-get-dim", "vlax-safearray-get-dim")]
        [InlineData("safearray-get-l-bound", "vlax-safearray-get-l-bound")]
        [InlineData("safearray-get-u-bound", "vlax-safearray-get-u-bound")]
        [InlineData("safearray-get-element", "vlax-safearray-get-element")]
        [InlineData("safearray-put-element", "vlax-safearray-put-element")]
        [InlineData("safearray-type", "vlax-safearray-type")]
        [InlineData("vlax-get", "vlax-get-property")]
        [InlineData("vlax-put", "vlax-put-property")]
        [InlineData("vlax-invoke", "vlax-invoke-method")]
        [InlineData("variant-value", "safearray-value")]
        [InlineData("variant-type", "safearray-type")]
        public void AnOldNameIsNotTheSameFunctionAsTheVlaxOne(string first, string second)
        {
            // AutoCAD 2021, probe s1: every pair gives nil.
            Assert.Equal("nil", Run(Loaded(), "(eq " + first + " " + second + ")"));
        }

        [Fact]
        public void AFunctionIsTheSameAsItself()
        {
            CadCommandSession session = Loaded();

            Assert.Equal("T", Run(session, "(eq variant-type variant-type)"));
            Assert.Equal("T", Run(session, "(eq vlax-variant-type vlax-variant-type)"));
            Assert.Equal("T", Run(session, "(eq vlax-variant-type (car (list vlax-variant-type)))"));
        }

        [Fact]
        public void AnOldNameDoesWhatTheVlaxFunctionDoes()
        {
            CadCommandSession session = Loaded();

            Assert.Equal("#<variant 5 5>", Run(session, "(setq v (variant 5 vlax-vbDouble))"));
            Assert.Equal("5.0", Run(session, "(variant-value v)"));
            Assert.Equal("5", Run(session, "(variant-type v)"));
            Assert.Equal("5.0", Run(session, "(vlax-variant-value v)"));

            Run(session, "(setq a (safearray vlax-vbInteger '(0 . 2)))");
            Assert.Equal("(0 0 0)", Run(session, "(safearray-value a)"));
            Assert.Equal("1", Run(session, "(safearray-get-dim a)"));
            Assert.Equal("0", Run(session, "(safearray-get-l-bound a 1)"));
            Assert.Equal("2", Run(session, "(safearray-get-u-bound a 1)"));
            Assert.Equal("2", Run(session, "(safearray-type a)"));
            Run(session, "(safearray-put-element a 1 7)");
            Assert.Equal("7", Run(session, "(safearray-get-element a 1)"));
            Assert.Equal("(0 7 0)", Run(session, "(vlax-safearray->list a)"));
        }

        [Fact]
        public void AnOldNameCalledWithTheWrongArgumentsGivesTheSameErrorAsTheVlaxFunction()
        {
            CadCommandSession session = Loaded();

            Assert.Equal(Run(session, "(vlax-variant-type 5)"), Run(session, "(variant-type 5)"));
            Assert.Equal(Run(session, "(vlax-safearray-type 5)"), Run(session, "(safearray-type 5)"));
        }

        [Fact]
        public void AFunctionARoutineBoundToAnLdataNameBeforeTheLoad_KeepsItsOwnPrintName()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "(setq vlax-ldata-get car)");
            Run(session, "(setq vlax-queueexpr vlax-for)");
            Run(session, "(vl-load-com)");

            Assert.Equal("\"#<SUBR @0 CAR>\"", Printed(session, "car"));
            Assert.Equal("\"#<SUBR @0 VLAX-FOR>\"", Printed(session, "vlax-for"));
        }
    }
}
