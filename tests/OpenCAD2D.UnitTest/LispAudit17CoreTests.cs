using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for the verified AutoLISP core, units and ActiveX findings from audit17 (package a17core).
    /// AutoLISP behaviours were measured in AutoCAD 2021 headless <c>accoreconsole.exe</c> before changing code.
    /// </summary>
    [Collection("LispSerial")]
    public sealed class LispAudit17CoreTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gh-a17core-" + Guid.NewGuid().ToString("N")
        );

        public LispAudit17CoreTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            LispApplication.Reset();
            try
            {
                if (Directory.Exists(_folder))
                {
                    Directory.Delete(_folder, true);
                }
            }
            catch (IOException)
            {
                // A scanner of the system can hold a file just written for a moment; the folder is in the temp folder.
            }
            catch (UnauthorizedAccessException) { }
        }

        private static string Out(string expression) => new LispInterpreter().Run(expression).Output;

        private static string Out(LispInterpreter lisp, string expression) => lisp.Run(expression).Output;

        private static string Value(CadCommandSession session, string expression) =>
            session.Lisp.Run(expression).Output;

        private static string Error(CadCommandSession session, string expression) =>
            Value(
                session,
                "(vl-catch-all-error-message (vl-catch-all-apply (function (lambda () " + expression + ")) nil))"
            );

        private static string Q(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        private static CadCommandSession LoadedSession()
        {
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1027"), null));
            session.Lisp.Run("(vl-load-com)");
            session.Lisp.Run("(setq doc (vla-get-ActiveDocument (vlax-get-acad-object)))");
            return session;
        }

        #region Row 2: IAcadDocument.Path on unsaved drawing

        [Fact]
        public void Row02_DocumentPathAndDumpObject_OnUnsavedDrawing_DoNotThrow()
        {
            CadCommandSession session = LoadedSession();
            Assert.True(string.IsNullOrEmpty(session.Document.FileName));

            Assert.Equal("\"\"", Value(session, "(vla-get-Path doc)"));

            LispResult dump = session.Lisp.Run("(vlax-dump-object doc)");
            Assert.False(dump.Failed, dump.Error);
            Assert.Contains("Path (RO) = \"\"", dump.Output);
        }

        #endregion

        #region Row 3: Cyclic safearray in ActiveX ToLisp / OptionalArrayFrom does not stack overflow

        [Fact]
        public void Row03_CyclicSafeArrayInActiveXFilter_DoesNotStackOverflow()
        {
            CadCommandSession session = LoadedSession();
            Value(session, "(setq ss (vla-Add (vla-get-SelectionSets doc) \"S3\"))");
            Value(session, "(setq sa (vlax-make-safearray vlax-vbVariant '(0 . 0)))");
            Value(session, "(vlax-safearray-put-element sa 0 sa)");

            string message = Error(session, "(vla-Select ss acSelectionSetAll nil nil sa sa)");
            Assert.Contains("Type mismatch", message);
        }

        #endregion

        #region Row 5: inters tolerances, near-parallel accuracy, and exact crossings

        [Theory]
        // AutoCAD 2021 (accoreconsole probes — endpoint, skew, parallel, near-parallel Q1-Q7, exact X1-X3):
        [InlineData("(inters '(0 0) '(1 0) '(1.0005 -1) '(1.0005 1))", "nil")]
        [InlineData("(inters '(0 0) '(1 0) '(1.000001 -1) '(1.000001 1))", "nil")]
        [InlineData("(inters '(0 0) '(1 0) '(1.000000000002 -1) '(1.000000000002 1))", "nil")]
        [InlineData("(inters '(0 0) '(1 0) '(1.0000000000007 -1) '(1.0000000000007 1))", "(1.0 0.0)")]
        [InlineData("(inters '(0 0) '(1 0) '(1.0000000000005 -1) '(1.0000000000005 1))", "(1.0 0.0)")]
        [InlineData("(inters '(0 0) '(1000 0) '(1000.0000001 -1) '(1000.0000001 1))", "nil")]
        [InlineData("(inters '(0 0) '(1000 0) '(1000.000000002 -1) '(1000.000000002 1))", "nil")]
        [InlineData("(inters '(0 0) '(1000 0) '(1000.0000000007 -1) '(1000.0000000007 1))", "(1000.0 0.0)")]
        [InlineData("(inters '(0 0) '(1e6 0) '(1000000.000002 -1) '(1000000.000002 1))", "nil")]
        [InlineData("(inters '(0 0) '(1e6 0) '(1000000.0000007 -1) '(1000000.0000007 1))", "(1.0e+06 0.0)")]
        [InlineData("(inters '(0 0) '(0.001 0) '(0.00100000000001 -1) '(0.00100000000001 1))", "nil")]
        [InlineData("(inters '(0 0) '(0.001 0) '(0.0010000000000001 -1) '(0.0010000000000001 1))", "(0.001 0.0)")]
        [InlineData("(inters '(-0.000000000002 -1) '(-0.000000000002 1) '(0 0) '(1 0))", "nil")]
        [InlineData("(inters '(-0.0000000000007 -1) '(-0.0000000000007 1) '(0 0) '(1 0))", "(-7.0e-13 0.0)")]
        [InlineData("(inters '(0 0 0) '(10 0 0) '(5 -5 0.0005) '(5 5 0.0005))", "nil")]
        [InlineData("(inters '(0 0 0) '(10 0 0) '(5 -5 1e-6) '(5 5 1e-6))", "nil")]
        [InlineData("(inters '(0 0 0) '(10 0 0) '(5 -5 9e-7) '(5 5 9e-7))", "(5.0 0.0 0.0)")]
        [InlineData("(inters '(0 0 0) '(10 0 0) '(5 -5 2e-7) '(5 5 2e-7))", "(5.0 0.0 0.0)")]
        [InlineData("(inters '(0 0 0) '(10 0 0) '(5 -5 5e-7) '(5 5 5e-7))", "(5.0 0.0 0.0)")]
        [InlineData("(inters '(0 0 0) '(10000 0 0) '(5000 -5000 5e-7) '(5000 5000 5e-7))", "(5000.0 0.0 0.0)")]
        [InlineData("(inters '(0 0 0) '(1e5 0 0) '(5e4 -5e4 9e-7) '(5e4 5e4 9e-7))", "(50000.0 0.0 0.0)")]
        [InlineData("(inters '(0 0 0) '(10000 0 0) '(5000 -5000 2e-6) '(5000 5000 2e-6))", "nil")]
        [InlineData("(inters '(0 0 0) '(10 0 0) '(5 -5 1e-9) '(5 5 1e-9))", "(5.0 0.0 0.0)")]
        [InlineData("(inters '(0 0) '(100000 0) '(0 1) '(100000 0.5) nil)", "(200000.0 0.0)")]
        [InlineData("(inters '(0 0) '(1 0) '(0 1) '(1 1.000000001) nil)", "nil")]
        [InlineData("(inters '(0 0) '(1 0) '(0 1) '(1 1.0000000001) nil)", "nil")]
        [InlineData("(inters '(0 0) '(1000 0) '(0 1) '(1000 1.000001) nil)", "nil")]
        [InlineData("(inters '(0 0) '(0.001 0) '(0 1) '(0.001 1.000000000001) nil)", "nil")]
        [InlineData("(inters '(0 0) '(1 0) '(0 1) '(1 1.00000001) nil)", "nil")]
        [InlineData("(inters '(0 0) '(1 0) '(0 1) '(1 1.00000002) nil)", "(-5.0e+07 0.0)")]
        [InlineData("(inters '(0 0) '(1000 0) '(0 1) '(1000 1.00002) nil)", "(-5.0e+07 0.0)")]
        [InlineData("(inters '(0 0) '(1000 0) '(0 1) '(1000 1.00001) nil)", "(-1.0e+08 0.0)")]
        [InlineData("(inters '(0 0) '(0.001 0) '(0 1) '(0.001 1.00000000002) nil)", "(-5.0e+07 0.0)")]
        [InlineData("(inters '(0 0) '(0.001 0) '(0 1) '(0.001 1.00000000001) nil)", "(-1.0e+08 0.0)")]
        [InlineData("(inters '(0 0) '(1 0) '(0 1) '(1 1.000000005) nil)", "nil")]
        [InlineData("(inters '(0 0) '(1e-12 0) '(0.5e-12 -1) '(0.5e-12 1))", "(5.0e-13 0.0)")]
        [InlineData("(equal (inters '(0 0) '(10 10) '(0 10) '(10 0)) '(5.0 5.0) 0.0)", "T")]
        [InlineData("(equal (inters '(0 0) '(9 3) '(6 0) '(6 10)) '(6.0 2.0) 0.0)", "T")]
        [InlineData("(equal (inters '(0 0 0) '(10 10 10) '(0 10 0) '(10 0 10)) '(5.0 5.0 5.0) 0.0)", "T")]
        public void Row05_Inters_MatchesAutoCadTolerancesAndExactCrossings(string expression, string expected)
        {
            Assert.Equal(expected, Out(expression));
        }

        [Theory]
        // AutoCAD 2021 (accoreconsole I1-I12): 12 random 2D intersections matching AutoCAD's 16 printed digits
        [InlineData(
            "(inters (list -2 -1) (list -3 -234.412) (list -286.653 5.3) (list 6.4 -216.542))",
            -2.893300018897215,
            -209.5069440108370
        )]
        [InlineData(
            "(inters (list -10.0 4.7) (list 0 1) (list 6 -182.825) (list 10 -7.0) nil)",
            10.09700798059840,
            -2.735892952821409
        )]
        [InlineData(
            "(inters (list 5 10) (list -10 -0.1) (list 6.5 5) (list -461.901 -527.368) nil)",
            19.47408076622455,
            19.74588104925786
        )]
        [InlineData(
            "(inters (list -1.5 0) (list 360.411 -1.6) (list -1.5 8) (list 9.7 10) nil)",
            -45.21766139708955,
            0.1932747505197225
        )]
        [InlineData(
            "(inters (list 10 -8) (list -2.3 819.504) (list 5 -7) (list 8.6 -3) nil)",
            9.904141529741092,
            -1.550953855843229
        )]
        [InlineData(
            "(inters (list 564.022 777.404) (list 0 10) (list 7.5 41.654) (list 2.5 7.5) nil)",
            3.578840354085456,
            14.86934269068693
        )]
        [InlineData(
            "(inters (list 2.0 5) (list -10 -7) (list -5 -9) (list 5 7.3) nil)",
            6.111111111111108,
            9.111111111111108
        )]
        [InlineData(
            "(inters (list 469.296 5) (list -4 0.9) (list 7 4.3) (list 509.362 5))",
            461.6158733405963,
            4.933469711758488
        )]
        [InlineData(
            "(inters (list 2.5 -358.326) (list -5.8 -522.216) (list 5 497.725) (list -7.5 5) nil)",
            -36.00638721112399,
            -1118.664771088085
        )]
        [InlineData(
            "(inters (list 5 0.5) (list 8.3 922.692) (list 4 3) (list 2 -9) nil)",
            5.031084052163582,
            9.186504312981499
        )]
        [InlineData(
            "(inters (list 332.872 6) (list 7.5 -56.217) (list 2.5 -6.8) (list 7.9 0.9) nil)",
            -38.29757756599705,
            -64.97432356632912
        )]
        [InlineData(
            "(inters (list 7.5 265.153) (list -377.116 -542.468) (list 5 694.131) (list 2 5))",
            3.092234383069192,
            255.8975242129520
        )]
        public void Row05_Inters_Random2DCases_MatchAutoCadDigits(string expression, double expectedX, double expectedY)
        {
            var lisp = new LispInterpreter();
            LispResult result = lisp.Run(expression);
            Assert.False(result.Failed, result.Error);
            var list = Assert.IsType<LispCons>(result.Value);
            double actualX = Assert.IsType<double>(list.Car);
            var tail = Assert.IsType<LispCons>(list.Cdr);
            double actualY = Assert.IsType<double>(tail.Car);

            Assert.True(
                Math.Abs(actualX - expectedX) <= 5e-15 * Math.Abs(expectedX),
                $"X mismatch: actual={actualX:G17}, expected={expectedX:G17}"
            );
            Assert.True(
                Math.Abs(actualY - expectedY) <= 5e-15 * Math.Abs(expectedY),
                $"Y mismatch: actual={actualY:G17}, expected={expectedY:G17}"
            );
        }

        #endregion

        #region Row 10: vla-StartUndoMark / vla-EndUndoMark close open Lisp step

        [Fact]
        public void Row10_UndoMarks_GroupCommandAndActiveXEditsTogetherInOneUndo()
        {
            var database = new DxfDatabase("AC1027");
            DxfLine existing = new DxfLine { StartPoint = new GeoPoint3(0, 0, 0), EndPoint = new GeoPoint3(5, 0, 0) };
            database.ModelSpace.AppendEntity(existing);
            CadDocument document = CadDocument.From(database, "undo10.dxf");
            CadCommandSession session = Session(document);
            session.Lisp.Run("(vl-load-com)");
            session.Lisp.Run("(setq doc (vla-get-ActiveDocument (vlax-get-acad-object)))");
            session.Lisp.Run("(setq l1 (vlax-ename->vla-object (handent " + Q(existing.Handle) + ")))");

            session.Feed(
                "(progn (vla-StartUndoMark doc) (command \"_.LINE\" '(0 0) '(10 0) \"\") (vla-put-Color l1 1) (vla-EndUndoMark doc))"
            );

            Assert.Equal(2, document.Database.ModelSpace.Count());
            Assert.Equal(1, document.FindEntity(existing.Handle).ColorIndex);

            session.Feed("U");

            Assert.Single(document.Database.ModelSpace);
            Assert.Equal(256, document.FindEntity(existing.Handle).ColorIndex);
        }

        #endregion

        #region Row 16: ActiveX setters validate before dirtying document or firing reactors

        [Fact]
        public void Row16_InvalidActiveXSetters_DoNotDirtyDocumentRecordUndoOrFireReactors()
        {
            var database = new DxfDatabase("AC1027");
            DxfLine line = new DxfLine { StartPoint = new GeoPoint3(0, 0, 0), EndPoint = new GeoPoint3(10, 0, 0) };
            DxfCircle circle = new DxfCircle { Center = new GeoPoint3(0, 0, 0), Radius = 5.0 };
            DxfDBText text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
                TextString = "Hello",
            };
            DxfMText mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
                Contents = "World",
            };
            database.ModelSpace.AppendEntity(line);
            database.ModelSpace.AppendEntity(circle);
            database.ModelSpace.AppendEntity(text);
            database.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(database, "row16.dxf");

            CadCommandSession session = Session(document);
            session.Lisp.Run("(vl-load-com)");
            session.Lisp.Run("(setq vline (vlax-ename->vla-object (handent " + Q(line.Handle) + ")))");
            session.Lisp.Run("(setq vcirc (vlax-ename->vla-object (handent " + Q(circle.Handle) + ")))");
            session.Lisp.Run("(setq vtext (vlax-ename->vla-object (handent " + Q(text.Handle) + ")))");
            session.Lisp.Run("(setq vmt (vlax-ename->vla-object (handent " + Q(mtext.Handle) + ")))");
            session.Lisp.Run("(setq fired 0)");
            session.Lisp.Run("(defun on-mod (o r p) (setq fired (1+ fired)))");
            session.Lisp.Run("(vlr-object-reactor (list vline vcirc vtext vmt) nil '((:vlr-modified . on-mod)))");
            session.Lisp.Run("(setq nan (- (exp 1000) (exp 1000)))");

            string dbmodBefore = Value(session, "(getvar \"DBMOD\")");
            bool canUndoBefore = document.CanUndo;

            string[] badCalls =
            {
                "(vla-put-Height vtext -1.0)",
                "(vla-put-ScaleFactor vtext 0.0)",
                "(vla-put-ObliqueAngle vtext nan)",
                "(vla-put-Rotation vtext nan)",
                "(vla-put-Width vmt -1.0)",
                "(vla-put-Height vmt 0.0)",
                "(vla-put-StartPoint vline (vlax-3d-point nan 0 0))",
                "(vla-put-Area vcirc 0.0)",
            };

            foreach (string call in badCalls)
            {
                string message = Error(session, call);
                Assert.Contains("Automation Error.", message);
            }

            Assert.Equal("0", Value(session, "fired"));
            Assert.Equal(dbmodBefore, Value(session, "(getvar \"DBMOD\")"));
            Assert.Equal(canUndoBefore, document.CanUndo);
        }

        #endregion

        #region Row 17: DIMZIN bit 8 must not truncate scientific exponents

        [Theory]
        // AutoCAD 2021 (accoreconsole, DIMZIN = 8):
        [InlineData("(angtos 1e-10 3 23)", "\"0.0000000001r\"")]
        [InlineData("(angtos 1e-20 3 23)", "\"0.00000000000000000001r\"")]
        [InlineData("(angtos (* 1e-10 (/ pi 180)) 0 23)", "\"0.0000000001\"")]
        [InlineData("(rtos 1e-10 3 23)", "\"1.000000000000000E-10\"")]
        [InlineData("(rtos 1e-20 3 23)", "\"9.999999999999998E-21\"")]
        public void Row17_HighPrecisionSmallValuesWithDimzin8_DoNotTruncateExponent(string expression, string expected)
        {
            var lisp = new LispInterpreter { Variable = name => name == "DIMZIN" ? (object)8 : null };
            Assert.Equal(expected, Out(lisp, expression));
        }

        #endregion

        #region Row 18: rtos and angtos respect UNITMODE

        [Theory]
        // AutoCAD 2021 (accoreconsole, UNITMODE = 1, DIMZIN = 0):
        [InlineData("(rtos 15.5 3 2)", 0, "\"1'3.50\\\"\"")]
        [InlineData("(rtos 15.5 4 2)", 0, "\"1'3-1/2\\\"\"")]
        [InlineData("(rtos 15.5 5 2)", 0, "\"15-1/2\"")]
        [InlineData("(rtos 12.0 3 2)", 0, "\"1'\"")]
        [InlineData("(rtos 12.0 3 2)", 1, "\"1'0.00\\\"\"")]
        [InlineData("(rtos 12.0 4 2)", 1, "\"1'0\\\"\"")]
        [InlineData("(rtos 0.5 4 2)", 1, "\"0'0-1/2\\\"\"")]
        [InlineData("(rtos -15.5 4 2)", 0, "\"-1'3-1/2\\\"\"")]
        [InlineData("(rtos -15.5 5 2)", 0, "\"-15-1/2\"")]
        [InlineData("(angtos (/ pi 4) 4 2)", 0, "\"N45d0'E\"")]
        [InlineData("(angtos (/ pi 4) 4 0)", 0, "\"N45dE\"")]
        [InlineData("(angtos 0.0 4 2)", 0, "\"E\"")]
        [InlineData("(angtos (* 3 (/ pi 4)) 4 4)", 0, "\"N45d0'0\\\"W\"")]
        public void Row18_RtosAndAngtos_RespectUnitmode(string expression, int dimzin, string expected)
        {
            var lisp = new LispInterpreter
            {
                Variable = name =>
                    name == "UNITMODE" ? (object)1
                    : name == "DIMZIN" ? dimzin
                    : null,
            };
            Assert.Equal(expected, Out(lisp, expression));
        }

        [Fact]
        public void Row18_RtosAndAngtos_RespectUnitmodeThroughRealSession()
        {
            CadCommandSession session = Session(Blank());

            Assert.Equal("0", Value(session, "(setvar \"DIMZIN\" 0)"));
            Assert.Equal("1", Value(session, "(setvar \"UNITMODE\" 1)"));
            Assert.Equal("\"1'3.50\\\"\"", Value(session, "(rtos 15.5 3 2)"));
            Assert.Equal("\"1'3-1/2\\\"\"", Value(session, "(rtos 15.5 4 2)"));
            Assert.Equal("\"15-1/2\"", Value(session, "(rtos 15.5 5 2)"));
            Assert.Equal("\"N45d0'E\"", Value(session, "(angtos (/ pi 4) 4 2)"));

            Assert.Equal("0", Value(session, "(setvar \"UNITMODE\" 0)"));
            Assert.Equal("\"1'-3 1/2\\\"\"", Value(session, "(rtos 15.5 4 2)"));
            Assert.Equal("\"N 45d0' E\"", Value(session, "(angtos (/ pi 4) 4 2)"));
        }

        #endregion

        #region Row 40: (read) with no arguments returns nil

        [Fact]
        public void Row40_ReadWithNoArguments_ReturnsNil()
        {
            // AutoCAD 2021 (accoreconsole): (read) => nil
            Assert.Equal("nil", Out("(read)"));
        }

        #endregion

        #region Row 41: load decodes UTF-16 BOM and models AutoCAD 2021 bad UTF-8 BOM bytes

        [Fact]
        public void Row41_Load_DecodesUtf16BomAndMatchesAutoCadOnInvalidUtf8BomByte()
        {
            // AutoCAD 2021 (accoreconsole): UTF-16 LE/BE BOM decode cleanly; in a UTF-8 BOM file, an invalid
            // byte inside a string becomes U+FFFD and reading continues (f1), while an invalid lead byte at the
            // end of a ';' comment consumes its UTF-8 sequence stride across the line break so the next line joins
            // the comment (f2, f3, u8bad, u8mid).
            string u16le = Path.Combine(_folder, "u16le.lsp");
            var leBytes = new List<byte> { 0xFF, 0xFE };
            leBytes.AddRange(Encoding.Unicode.GetBytes("(list \"hi\" (+ 1 2))"));
            File.WriteAllBytes(u16le, leBytes.ToArray());

            string u16be = Path.Combine(_folder, "u16be.lsp");
            var beBytes = new List<byte> { 0xFE, 0xFF };
            beBytes.AddRange(Encoding.BigEndianUnicode.GetBytes("(list \"ok\" (+ 3 4))"));
            File.WriteAllBytes(u16be, beBytes.ToArray());

            string u8bad = Path.Combine(_folder, "u8bad.lsp");
            var badBytes = new List<byte> { 0xEF, 0xBB, 0xBF };
            badBytes.AddRange(Encoding.ASCII.GetBytes("; caf"));
            badBytes.Add(0xE9);
            badBytes.Add((byte)'\n');
            badBytes.AddRange(Encoding.UTF8.GetBytes("\"\u0111\""));
            File.WriteAllBytes(u8bad, badBytes.ToArray());

            string u8mid = Path.Combine(_folder, "u8mid.lsp");
            var midBytes = new List<byte> { 0xEF, 0xBB, 0xBF };
            midBytes.AddRange(Encoding.ASCII.GetBytes("(setq before_bad 11)\n; caf"));
            midBytes.Add(0xE9);
            midBytes.Add((byte)'\n');
            midBytes.AddRange(Encoding.ASCII.GetBytes("(setq after_bad 22) 99\n"));
            File.WriteAllBytes(u8mid, midBytes.ToArray());

            string f1 = Path.Combine(_folder, "f1.lsp");
            var f1Bytes = new List<byte> { 0xEF, 0xBB, 0xBF };
            f1Bytes.AddRange(Encoding.ASCII.GetBytes("(setq a1 1) (setq s \"caf"));
            f1Bytes.Add(0xE9);
            f1Bytes.AddRange(Encoding.ASCII.GetBytes("xyz\") (setq a2 2)\r\n(setq a3 3)\r\n"));
            File.WriteAllBytes(f1, f1Bytes.ToArray());

            string f2 = Path.Combine(_folder, "f2.lsp");
            var f2Bytes = new List<byte> { 0xEF, 0xBB, 0xBF };
            f2Bytes.AddRange(Encoding.ASCII.GetBytes("(setq b1 1)\r\n;"));
            f2Bytes.Add(0xE9);
            f2Bytes.AddRange(Encoding.ASCII.GetBytes("\r\n\r\n(setq b2 2)\r\n"));
            File.WriteAllBytes(f2, f2Bytes.ToArray());

            string f3 = Path.Combine(_folder, "f3.lsp");
            var f3Bytes = new List<byte> { 0xEF, 0xBB, 0xBF };
            f3Bytes.AddRange(Encoding.ASCII.GetBytes("(setq c1 1)\r\n;"));
            f3Bytes.Add(0xE9);
            f3Bytes.AddRange(Encoding.ASCII.GetBytes("\r\n(setq c2 2)\r\n(setq c3 3)\r\n"));
            File.WriteAllBytes(f3, f3Bytes.ToArray());

            var lisp = new LispInterpreter();
            Assert.Equal("(\"hi\" 3)", Out(lisp, "(load " + Q(u16le) + ")"));
            Assert.Equal("(\"ok\" 7)", Out(lisp, "(load " + Q(u16be) + ")"));
            Assert.Equal("nil", Out(lisp, "(load " + Q(u8bad) + ")"));
            Assert.Equal("nil", Out(lisp, "(load " + Q(u8bad) + " \"fb\")"));
            Assert.Equal("11", Out(lisp, "(load " + Q(u8mid) + ")"));
            Assert.Equal("(11 nil)", Out(lisp, "(list before_bad after_bad)"));
            Assert.Equal("(3 1 \"caf\uFFFDxyz\" 2 3)", Out(lisp, "(list (load " + Q(f1) + ") a1 s a2 a3)"));
            Assert.Equal("(2 1 2)", Out(lisp, "(list (load " + Q(f2) + ") b1 b2)"));
            Assert.Equal("(3 1 nil 3)", Out(lisp, "(list (load " + Q(f3) + ") c1 c2 c3)"));
        }

        #endregion

        #region Row 42: load resolves drive-relative and root-relative paths via CurrentFolder

        [Fact]
        public void Row42_Load_DriveRelativePath_ResolvesAgainstCurrentFolder()
        {
            string file = Path.Combine(_folder, "rel42.lsp");
            File.WriteAllText(file, "(+ 40 2)");
            string root = Path.GetPathRoot(_folder);
            Assert.True(root.Length >= 2 && root[1] == ':');
            string driveRelative = root.Substring(0, 2) + "rel42.lsp";

            var lisp = new LispInterpreter { CurrentFolder = () => _folder };
            Assert.Equal("42", Out(lisp, "(load " + Q(driveRelative) + ")"));
        }

        #endregion

        #region Row 45: textbox on synthetic alist without (-1 . ename)

        [Fact]
        public void Row45_TextBox_SyntheticAlistWithoutEntityName_MeasuresText()
        {
            CadCommandSession session = LoadedSession();
            session.Document.Database.TextStyleTable["Standard"].FileName = "opencad2d.shx";

            // AutoCAD 2021 (accoreconsole): synthetic text alists without (-1 . ename) return ((min) (max)).
            string box1 = Value(session, "(setq b1 (textbox '((1 . \"Hello\") (40 . 2.5))))");
            Assert.NotEqual("nil", box1);
            Assert.Equal("2", Value(session, "(length b1)"));
            Assert.Equal("T", Value(session, "(> (car (cadr b1)) 0.0)"));
            Assert.Equal("T", Value(session, "(> (cadr (cadr b1)) 0.0)"));

            string box2 = Value(session, "(setq b2 (textbox '((0 . \"TEXT\") (1 . \"Hello\") (40 . 2.5))))");
            Assert.Equal("T", Value(session, "(equal b1 b2 1e-6)"));

            // Double width factor doubles width; empty string or unknown style returns nil.
            Value(session, "(setq b3 (textbox '((1 . \"Hello\") (40 . 2.5) (41 . 2.0))))");
            Assert.Equal("T", Value(session, "(> (car (cadr b3)) (* 1.5 (car (cadr b1))))"));
            Assert.Equal("nil", Value(session, "(textbox '((1 . \"\")))"));
            Assert.Equal("nil", Value(session, "(textbox '((1 . \"Hello\") (7 . \"NOSUCH\")))"));
        }

        #endregion

        #region Row 49: NaN sign/payload printing

        [Fact]
        public void Row49_PrintReal_DistinguishesNanNegNanAndIndefiniteNan()
        {
            // AutoCAD 2021 (accoreconsole): (atof "nan") => nan.0, (atof "-nan") => -nan.0, (- inf inf) => -nan(ind).0
            Assert.Equal("nan.0", Out("(atof \"nan\")"));
            Assert.Equal("-nan.0", Out("(atof \"-nan\")"));
            Assert.Equal("-nan(ind).0", Out("(- (exp 1000) (exp 1000))"));
        }

        #endregion

        #region Row 50: atoms-family 1 consistency with AutoCAD 2021

        [Fact]
        public void Row50_AtomsFamily1_TwoArgFormReturnsUppercaseMatchingAutoCad2021()
        {
            // AutoCAD 2021 (accoreconsole): (atoms-family 1 '("acRed")) => ("ACRED"),
            // (member "ACRED" (atoms-family 1)) => T, (atoms-family 0 '("acRed")) => (acRed)
            var lisp = new LispInterpreter();
            lisp.Run("(vl-load-com)");

            Assert.Equal("(\"ACRED\")", Out(lisp, "(atoms-family 1 '(\"acRed\"))"));
            Assert.Equal("T", Out(lisp, "(if (member \"ACRED\" (atoms-family 1)) T nil)"));
            Assert.Equal("(acRed)", Out(lisp, "(atoms-family 0 '(\"acRed\"))"));
        }

        #endregion

        #region Row 51: foreach validates proper body list and checks abort

        [Fact]
        public void Row51_Foreach_RejectsDottedBodyAndStopsOnAbort()
        {
            // AutoCAD 2021 (accoreconsole): both give ; error: bad argument type: consp 2
            Assert.Equal("; error: bad argument type: consp 2", Out("(foreach x nil 1 . 2)"));
            Assert.Equal("; error: bad argument type: consp 2", Out("(foreach x nil . 2)"));

            var lisp = new LispInterpreter();
            lisp.Run("(setq x 99 big '(1 2 3 4 5))");

            int seen = 0;
            bool abortedSignalled = false;
            bool abortRequested = false;

            using (var entered = new ManualResetEventSlim(false))
            using (var aborted = new ManualResetEventSlim(false))
            {
                var aborter = new Thread(() =>
                {
                    entered.Wait();

                    if (abortRequested)
                    {
                        lisp.Abort();
                    }

                    aborted.Set();
                })
                {
                    IsBackground = true,
                };
                aborter.Start();

                try
                {
                    lisp.Define("ON-STEP", 0, 0, _ =>
                    {
                        if (++seen == 1)
                        {
                            abortRequested = true;
                            entered.Set();
                            abortedSignalled = aborted.Wait(TimeSpan.FromSeconds(60));
                        }

                        return null;
                    });

                    LispResult result = lisp.Run("(foreach x big (on-step) (+ x 1))");

                    Assert.True(aborter.Join(TimeSpan.FromSeconds(60)));
                    Assert.True(abortedSignalled);
                    Assert.True(result.Failed);
                    Assert.Equal("evaluation aborted", result.Error);
                    Assert.Equal(1, seen);
                    Assert.Equal("99", Out(lisp, "x"));
                }
                finally
                {
                    entered.Set();
                    aborter.Join(TimeSpan.FromSeconds(60));
                }
            }
        }

        #endregion

        #region Row 52: LispEnvironment round-trip with cfg: prefix in environment key

        [Fact]
        public void Row52_LispEnvironment_RoundTripsEnvironmentKeysStartingWithCfgPrefix()
        {
            var source = new LispEnvironment();
            source.SetEnvironment("cfg:AppData/X/Y", "env-val");
            source.SetEnvironment("env:nested", "env-val2");
            source.SetConfig("AppData/X/Y", "cfg-val");

            var restored = new LispEnvironment();
            restored.Load(source.Entries);

            Assert.Equal("env-val", restored.GetEnvironment("cfg:AppData/X/Y"));
            Assert.Equal("env-val2", restored.GetEnvironment("env:nested"));
            Assert.Equal("cfg-val", restored.GetConfig("AppData/X/Y"));
        }

        #endregion

        #region Row 55: distof rejects empty inches before inch mark

        [Theory]
        // AutoCAD 2021 (accoreconsole):
        [InlineData("1'-\"", 4)]
        [InlineData("1'- \"", 4)]
        [InlineData("1'\"", 4)]
        [InlineData("1'-\"", 3)]
        [InlineData("1'\"", 3)]
        public void Row55_Distof_RejectsMissingInchesBeforeQuote(string text, int mode)
        {
            Assert.Null(LispUnits.Distof(text, mode));
        }

        #endregion

        #region Row 56: angtof accepts leading plus on DMS angles

        [Fact]
        public void Row56_Angtof_AcceptsLeadingPlusInDmsModeAndRejectsMalformedSigns()
        {
            // AutoCAD 2021 (accoreconsole): (angtof "+45d" 1) => 0.785398, (angtof "+45d30'" 1) => 0.794125
            double? a1 = LispUnits.Angtof("+45d", 1);
            double? a2 = LispUnits.Angtof("+45d30'", 1);
            double? a3 = LispUnits.Angtof("+45d30'15\"", 1);

            Assert.NotNull(a1);
            Assert.Equal(Math.PI / 4.0, a1.Value, 6);
            Assert.NotNull(a2);
            Assert.Equal(45.5 * Math.PI / 180.0, a2.Value, 6);
            Assert.NotNull(a3);
            Assert.Equal((45.0 + 30.0 / 60.0 + 15.0 / 3600.0) * Math.PI / 180.0, a3.Value, 6);

            Assert.Null(LispUnits.Angtof("+-45d", 1));
            Assert.Null(LispUnits.Angtof("++45d", 1));
            Assert.Null(LispUnits.Angtof("+N45dE", 4));
        }

        #endregion

        #region Row 57: ApplyLoaded resets depth and Complete clears output before ApplyPending

        [Fact]
        public void Row57_VlLoadAll_SecondFileStillRunsAfterFirstHitsStackLimit()
        {
            string bad = Path.Combine(_folder, "stack57.lsp");
            string good = Path.Combine(_folder, "ok57.lsp");
            File.WriteAllText(bad, "(defun boom (n) (boom (1+ n))) (boom 0)");
            File.WriteAllText(good, "(defun ok57 () 42) (setq res57 (ok57))");

            var one = new LispInterpreter();
            var two = new LispInterpreter();

            // Propagate the failing file first, then the valid file.
            one.Run("(load " + Q(bad) + ")");
            LispApplication.PropagateLoad(one, Path.GetFullPath(bad));
            LispApplication.PropagateLoad(one, Path.GetFullPath(good));

            Assert.Equal("42", Out(two, "res57"));
        }

        #endregion

        #region Row 69: ActiveX PointFrom and CoordinatesOf throw Type mismatch on dotted lists

        [Fact]
        public void Row69_ActiveXPointAndCoordinates_DottedListThrowsTypeMismatch()
        {
            var database = new DxfDatabase("AC1027");
            DxfPolyline poly = new DxfPolyline();
            poly.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            poly.AddVertexAt(1, new GeoPoint2(10, 0), 0, 0, 0);
            database.ModelSpace.AppendEntity(poly);
            CadCommandSession session = Session(CadDocument.From(database, "row69.dxf"));
            session.Lisp.Run("(vl-load-com)");
            session.Lisp.Run("(setq doc (vla-get-ActiveDocument (vlax-get-acad-object)))");
            session.Lisp.Run("(setq pl (vlax-ename->vla-object (handent " + Q(poly.Handle) + ")))");
            session.Lisp.Run("(setq ss (vla-Add (vla-get-SelectionSets doc) \"S69\"))");

            Assert.Equal(
                "\"ActiveX Server returned an error: Type mismatch\"",
                Error(session, "(vlax-put pl 'Coordinates '(0 0 10 . 0))")
            );
            Assert.Equal(
                "\"ActiveX Server returned an error: Type mismatch\"",
                Error(session, "(vlax-invoke ss 'SelectAtPoint '(1 2 . 3))")
            );
        }

        #endregion
    }
}
