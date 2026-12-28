using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit3 Lisp interpreter, reader, file, and units fixes (fix3/misc68), verified against
    /// AutoCAD 2021 headless <c>accoreconsole</c>.
    /// </summary>
    [Collection("LispSerial")]
    public sealed class LispMisc68Tests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gh-lisp-misc68-" + Guid.NewGuid().ToString("N")
        );

        public LispMisc68Tests()
        {
            LispApplication.Reset();
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            LispApplication.Reset();
            WaitingRoutines.EndAll();

            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        private static string Out(LispInterpreter lisp, string expression) => lisp.Run(expression).Output;

        private static string Out(string expression) => new LispInterpreter().Run(expression).Output;

        private static string Q(string text) => "\"" + text.Replace("\\", "\\\\") + "\"";

        #region Row 2: rtos/angtos huge precision

        [Theory]
        // AutoCAD 2021 (probe-high2.txt, probe-row2.txt): signed 16-bit precision clamp & 24-char scientific switch.
        [InlineData(10.0, 2, 2147483647, "10")]
        [InlineData(0.0001, 2, 2147483647, "0")]
        [InlineData(1E-20, 2, 2147483647, "0")]
        [InlineData(10.0, 2, 32767, "10.00000000000000")]
        [InlineData(10.0, 2, 32768, "10")]
        [InlineData(10.0, 2, 1000000, "10.00000000000000")]
        [InlineData(1E-20, 2, 22, "0.0000000000000000000100")]
        [InlineData(1E-20, 2, 23, "9.999999999999998E-21")]
        [InlineData(1E-200, 2, 22, "0.0000000000000000000000")]
        [InlineData(1E-200, 2, 23, "1.000000000000000E-99")]
        public void Row02_Rtos_HugePrecisionAndTinyValues_MatchAutoCad2021(
            double value,
            int mode,
            int precision,
            string expected
        )
        {
            Assert.Equal(expected, LispUnits.Rtos(value, mode, precision, 0));
        }

        [Fact]
        public void Row02_Angtos_HugePrecision_MatchesAutoCad2021()
        {
            // AutoCAD 2021 (probe-high2.txt): (angtos 1.0 0 2147483647) => "57", (angtos 0.0001 0 2147483647) => "0"
            Assert.Equal("\"57\"", Out("(angtos 1.0 0 2147483647)"));
            Assert.Equal("\"0\"", Out("(angtos 0.0001 0 2147483647)"));
        }

        #endregion

        #region Row 8: Blackboard and propagation isolation / GC leak

        [Fact]
        public void Row08_PropagatedFunction_DoesNotPinSourceInterpreter()
        {
            WeakReference sourceRef = PropagateFromTemporaryInterpreter();

            for (int i = 0; i < 5 && sourceRef.IsAlive; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }

            Assert.False(sourceRef.IsAlive);

            var target = new LispInterpreter();
            Assert.Equal("11", Out(target, "(row08fn 10)"));
            Assert.Equal("EVAL", Out(target, "(vl-bb-ref 'row08bb)"));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference PropagateFromTemporaryInterpreter()
        {
            var source = new LispInterpreter();
            source.Run("(defun row08fn (x) (+ x 1))");
            source.Run("(vl-propagate 'row08fn)");
            source.Run("(vl-bb-set 'row08bb 'eval)");
            return new WeakReference(source);
        }

        [Fact]
        public void Row08_PropagatedSymbol_DoesNotPinSourceInterpreter()
        {
            WeakReference sourceRef = PropagateSymbolFromTemporaryInterpreter();

            for (int i = 0; i < 5 && sourceRef.IsAlive; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }

            Assert.False(sourceRef.IsAlive);

            var target = new LispInterpreter();
            Assert.Equal("EVAL", Out(target, "row08p"));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference PropagateSymbolFromTemporaryInterpreter()
        {
            var source = new LispInterpreter();
            source.Run("(setq row08p 'eval)");
            source.Run("(vl-propagate 'row08p)");
            return new WeakReference(source);
        }

        [Fact]
        public void Row08_BlackboardAndPropagate_RefuseIllegalInterDocObjects_MatchAutoCad2021()
        {
            // AutoCAD 2021 (probe-extra2.txt, probe-round2.txt): vl-bb-set and vl-propagate refuse safearrays,
            // variants, selection sets, files (open or closed), and reactors (direct or in a list), leaving the
            // blackboard entry nil or unchanged.
            CadCommandSession session = Session(Blank());
            LispInterpreter lisp = session.Lisp;
            lisp.Run("(vl-load-com)");
            lisp.Run("(setq sa8 (vlax-make-safearray vlax-vbDouble '(0 . 1)))");
            lisp.Run("(setq var8 (vlax-make-variant 5))");
            lisp.Run("(setq ss8 (ssadd))");
            string filePath = Path.Combine(_folder, "row08.txt");
            File.WriteAllText(filePath, "hello");
            lisp.Run("(setq f8 (open " + Q(filePath) + " \"r\"))");
            lisp.Run("(defun row08cb (r a) nil)");
            lisp.Run("(setq rct8 (vlr-command-reactor nil '((:vlr-commandWillStart . row08cb))))");

            try
            {
                Assert.Equal(
                    "; error: Visual LISP: Illegal inter-doc import/export object #<safearray...>",
                    Out(lisp, "(vl-bb-set 'row08sa sa8)")
                );
                Assert.Equal("nil", Out(lisp, "(vl-bb-ref 'row08sa)"));
                Assert.Equal(
                    "; error: Visual LISP: Illegal inter-doc import/export object #<safearray...>",
                    Out(lisp, "(vl-bb-set 'row08sal (list sa8))")
                );
                Assert.Equal("nil", Out(lisp, "(vl-bb-ref 'row08sal)"));

                Assert.Equal(
                    "; error: Visual LISP: Illegal inter-doc import/export object #<variant 3 5>",
                    Out(lisp, "(vl-bb-set 'row08var var8)")
                );
                Assert.Equal("nil", Out(lisp, "(vl-bb-ref 'row08var)"));
                Assert.Equal(
                    "; error: Visual LISP: Illegal inter-doc import/export object #<variant 3 5>",
                    Out(lisp, "(vl-bb-set 'row08varl (list var8))")
                );
                Assert.Equal("nil", Out(lisp, "(vl-bb-ref 'row08varl)"));

                Assert.StartsWith(
                    "; error: Visual LISP: Illegal inter-doc import/export object <Selection set: ",
                    Out(lisp, "(vl-bb-set 'row08ss ss8)")
                );
                Assert.Equal("nil", Out(lisp, "(vl-bb-ref 'row08ss)"));
                Assert.StartsWith(
                    "; error: Visual LISP: Illegal inter-doc import/export object <Selection set: ",
                    Out(lisp, "(vl-bb-set 'row08ssl (list ss8))")
                );
                Assert.Equal("nil", Out(lisp, "(vl-bb-ref 'row08ssl)"));

                Assert.StartsWith(
                    "; error: Visual LISP: Illegal inter-doc import/export object #<file ",
                    Out(lisp, "(vl-bb-set 'row08f f8)")
                );
                Assert.Equal("nil", Out(lisp, "(vl-bb-ref 'row08f)"));

                Assert.Equal(
                    "; error: Visual LISP: Illegal inter-doc import/export object #<VLR-Command-Reactor>",
                    Out(lisp, "(vl-bb-set 'row08rct rct8)")
                );
                Assert.Equal("nil", Out(lisp, "(vl-bb-ref 'row08rct)"));

                // Refused vl-bb-set leaves an existing value untouched (probe-round2.txt).
                Assert.Equal("123", Out(lisp, "(vl-bb-set 'row08keep 123)"));
                Assert.StartsWith(
                    "; error: Visual LISP: Illegal inter-doc import/export object <Selection set: ",
                    Out(lisp, "(vl-bb-set 'row08keep ss8)")
                );
                Assert.Equal("123", Out(lisp, "(vl-bb-ref 'row08keep)"));

                // vl-propagate refuses the same measured objects (probe-round2.txt).
                Assert.Equal(
                    "; error: Visual LISP: Illegal inter-doc import/export object #<safearray...>",
                    Out(lisp, "(vl-propagate 'sa8)")
                );
                Assert.Equal(
                    "; error: Visual LISP: Illegal inter-doc import/export object #<variant 3 5>",
                    Out(lisp, "(vl-propagate 'var8)")
                );
                Assert.StartsWith(
                    "; error: Visual LISP: Illegal inter-doc import/export object <Selection set: ",
                    Out(lisp, "(vl-propagate 'ss8)")
                );
                Assert.StartsWith(
                    "; error: Visual LISP: Illegal inter-doc import/export object #<file ",
                    Out(lisp, "(vl-propagate 'f8)")
                );
                Assert.Equal(
                    "; error: Visual LISP: Illegal inter-doc import/export object #<VLR-Command-Reactor>",
                    Out(lisp, "(vl-propagate 'rct8)")
                );

                // Closed file is also refused (probe-round2.txt).
                lisp.Run("(close f8)");
                Assert.Equal(
                    "; error: Visual LISP: Illegal inter-doc import/export object #<FILE internal>",
                    Out(lisp, "(vl-bb-set 'row08cf f8)")
                );
                Assert.Equal("nil", Out(lisp, "(vl-bb-ref 'row08cf)"));
            }
            finally
            {
                lisp.Run("(if f8 (close f8))");
                lisp.Run("(if rct8 (vlr-remove rct8))");
            }
        }

        #endregion

        #region Row 9: Mixed-case ActiveX symbols in propagation

        [Fact]
        public void Row09_MixedCaseActiveXSymbols_PropagateCorrectly()
        {
            var one = new LispInterpreter();
            var two = new LispInterpreter();
            one.Run("(vl-load-com)");
            two.Run("(vl-load-com)");

            // Function with parameter named 'variant' (mixed/lower print name)
            one.Run("(defun row09id (variant) variant)");
            one.Run("(vl-propagate 'row09id)");
            Assert.Equal("42", Out(two, "(row09id 42)"));

            // Mixed-case ActiveX constant symbol propagated
            one.Run("(setq acRed 77)");
            one.Run("(vl-propagate 'acRed)");
            Assert.Equal("77", Out(two, "acRed"));
        }

        #endregion

        #region Row 13: angtos and angtof respect ANGBASE and ANGDIR

        [Fact]
        public void Row13_AngtosAndAngtof_RespectAngbaseAndAngdir()
        {
            // AutoCAD 2021 (probe-high.txt): ANGBASE = pi/2, ANGDIR = 0
            object Base90Ccw(string name) =>
                name == "ANGBASE" ? Math.PI / 2.0
                : name == "ANGDIR" ? 0
                : (object)null;

            var ccw = new LispInterpreter { Variable = Base90Ccw };
            Assert.Equal("\"0\"", Out(ccw, "(angtos (/ pi 2) 0 0)"));
            Assert.Equal("\"270\"", Out(ccw, "(angtos 0.0 0 0)"));
            Assert.Equal("\"0d\"", Out(ccw, "(angtos (/ pi 2) 1 0)"));
            Assert.Equal("\"0g\"", Out(ccw, "(angtos (/ pi 2) 2 0)"));
            Assert.Equal("\"0.0000r\"", Out(ccw, "(angtos (/ pi 2) 3 4)"));
            Assert.Equal("\"E\"", Out(ccw, "(angtos (/ pi 2) 4 4)"));
            Assert.Equal("\"S\"", Out(ccw, "(angtos 0.0 4 4)"));
            Assert.Equal(Math.PI / 2.0, (double)ccw.Run("(angtof \"0\" 0)").Value, 6);
            Assert.Equal(Math.PI, (double)ccw.Run("(angtof \"90\" 0)").Value, 6);
            Assert.Equal(Math.PI, (double)ccw.Run("(angtof \"N\" 4)").Value, 6);
            Assert.Equal(3.0 * Math.PI / 4.0, (double)ccw.Run("(angtof \"N 45d E\" 4)").Value, 6);

            // AutoCAD 2021 (probe-high.txt): ANGBASE = 0, ANGDIR = 1 (clockwise)
            object Base0Cw(string name) =>
                name == "ANGBASE" ? 0.0
                : name == "ANGDIR" ? 1
                : (object)null;

            var cw = new LispInterpreter { Variable = Base0Cw };
            Assert.Equal("\"270\"", Out(cw, "(angtos (/ pi 2) 0 0)"));
            Assert.Equal("\"S\"", Out(cw, "(angtos (/ pi 2) 4 4)"));
            Assert.Equal(3.0 * Math.PI / 2.0, (double)cw.Run("(angtof \"90\" 0)").Value, 6);
            Assert.Equal(7.0 * Math.PI / 4.0, (double)cw.Run("(angtof \"N 45d E\" 4)").Value, 6);

            // AutoCAD 2021 (probe-high.txt): ANGBASE = pi/2, ANGDIR = 1
            object Base90Cw(string name) =>
                name == "ANGBASE" ? Math.PI / 2.0
                : name == "ANGDIR" ? 1
                : (object)null;

            var both = new LispInterpreter { Variable = Base90Cw };
            Assert.Equal("\"90\"", Out(both, "(angtos 0.0 0 0)"));
            Assert.Equal("\"0\"", Out(both, "(angtos (/ pi 2) 0 0)"));
            Assert.Equal(0.0, (double)both.Run("(angtof \"90\" 0)").Value, 6);
            Assert.Equal(Math.PI / 2.0, (double)both.Run("(angtof \"0\" 0)").Value, 6);
        }

        #endregion

        #region Row 14: vl-registry-write 1-arg, 2-arg, and nil value

        [Fact]
        public void Row14_VlRegistryWrite_OneTwoAndNilValueForms_MatchAutoCad2021()
        {
            // AutoCAD 2021 (probe-high2.txt, probe-extra.txt, probe-extra2.txt):
            // 1-arg and 2-arg (and 3-arg with nil) create the key, do not write/overwrite values, and return T.
            var lisp = new LispInterpreter();
            const string key = @"""HKEY_CURRENT_USER\\Software\\Misc68RegTest""";

            Assert.Equal("T", Out(lisp, "(vl-registry-write " + key + ")"));
            Assert.Equal(
                "(\"Misc68RegTest\")",
                Out(lisp, @"(vl-registry-descendents ""HKEY_CURRENT_USER\\Software"")")
            );
            Assert.Equal("nil", Out(lisp, "(vl-registry-read " + key + ")"));

            Assert.Equal("T", Out(lisp, "(vl-registry-write " + key + " \"LastUser\")"));
            Assert.Equal("nil", Out(lisp, "(vl-registry-read " + key + " \"LastUser\")"));
            Assert.Equal("nil", Out(lisp, "(vl-registry-read " + key + ")"));
            Assert.Equal("nil", Out(lisp, "(vl-registry-descendents " + key + " T)"));

            Assert.Equal("\"Alice\"", Out(lisp, "(vl-registry-write " + key + " \"LastUser\" \"Alice\")"));
            Assert.Equal("T", Out(lisp, "(vl-registry-write " + key + " \"LastUser\")"));
            Assert.Equal("\"Alice\"", Out(lisp, "(vl-registry-read " + key + " \"LastUser\")"));

            Assert.Equal("T", Out(lisp, "(vl-registry-write " + key + " \"LastUser\" nil)"));
            Assert.Equal("\"Alice\"", Out(lisp, "(vl-registry-read " + key + " \"LastUser\")"));
        }

        #endregion

        #region Row 39: Dotted tails in forms, special forms, and assoc

        [Theory]
        // AutoCAD 2021 (probe-med.txt): dotted tails throw bad argument type: consp <tail>, assoc throws bad association list.
        [InlineData("(+ 1 . 2)", "; error: bad argument type: consp 2")]
        [InlineData("(list 1 2 . 3)", "; error: bad argument type: consp 3")]
        [InlineData("(if T 1 . 2)", "; error: bad argument type: consp 2")]
        [InlineData("(progn 1 . 2)", "; error: bad argument type: consp 2")]
        [InlineData("(and T . 1)", "; error: bad argument type: consp 1")]
        [InlineData("(or nil . 1)", "; error: bad argument type: consp 1")]
        [InlineData("(defun f39 () 1 . 2)", "; error: bad argument type: consp 2")]
        [InlineData("(lambda () 1 . 2)", "; error: bad argument type: consp 2")]
        [InlineData("(cond (T 1 . 2))", "; error: bad argument type: consp 2")]
        [InlineData("(while nil . 1)", "; error: bad argument type: consp 1")]
        [InlineData("(repeat 1 1 . 2)", "; error: bad argument type: consp 2")]
        [InlineData("(assoc 'b '((a . 1) . 2))", "; error: bad association list: 2")]
        [InlineData("(assoc 'a '((a . 1) . 2))", "(A . 1)")]
        public void Row39_DottedTails_GiveAutoCadsErrors(string expression, string expected)
        {
            Assert.Equal(expected, Out(expression));
        }

        #endregion

        #region Row 40: NaN comparisons

        [Fact]
        public void Row40_NumericComparisonsWithNaN_MatchAutoCad2021()
        {
            // AutoCAD 2021 (probe-extra.txt): < and > are nil for NaN; <= and >= are T for NaN.
            var lisp = new LispInterpreter();
            lisp.Run("(setq nan (- (exp 1000) (exp 1000)))");

            Assert.Equal(
                "(nil nil nil nil nil nil T T T T T T)",
                Out(
                    lisp,
                    "(list (< nan 0) (< 0 nan) (< nan nan) (> nan 0) (> 0 nan) (> nan nan) (<= nan 0) (<= 0 nan) (<= nan nan) (>= nan 0) (>= 0 nan) (>= nan nan))"
                )
            );
        }

        #endregion

        #region Row 41: atof nan/inf/infinity

        [Fact]
        public void Row41_Atof_ParsesNanAndInfinity()
        {
            // AutoCAD 2021 (probe-med.txt): atof parses nan (positive qNaN), -nan (negative qNaN), inf, -inf,
            // infinity, +inf, prefix infx. Printing sign-specific nan.0/-nan.0 lives in LispPrinter.cs (out of scope).
            var lisp = new LispInterpreter();

            double posNan = (double)lisp.Run("(atof \"nan\")").Value;
            double negNan = (double)lisp.Run("(atof \"-nan\")").Value;
            double mixedNan = (double)lisp.Run("(atof \"  NaN\")").Value;
            double plusNan = (double)lisp.Run("(atof \"+nan\")").Value;

            Assert.True(double.IsNaN(posNan));
            Assert.False(BitConverter.DoubleToInt64Bits(posNan) < 0);
            Assert.True(double.IsNaN(negNan));
            Assert.True(BitConverter.DoubleToInt64Bits(negNan) < 0);
            Assert.True(double.IsNaN(mixedNan));
            Assert.False(BitConverter.DoubleToInt64Bits(mixedNan) < 0);
            Assert.True(double.IsNaN(plusNan));
            Assert.False(BitConverter.DoubleToInt64Bits(plusNan) < 0);
            Assert.Equal(double.PositiveInfinity, (double)lisp.Run("(atof \"inf\")").Value);
            Assert.Equal(double.NegativeInfinity, (double)lisp.Run("(atof \"-inf\")").Value);
            Assert.Equal(double.PositiveInfinity, (double)lisp.Run("(atof \"infinity\")").Value);
            Assert.Equal(double.PositiveInfinity, (double)lisp.Run("(atof \"+inf\")").Value);
            Assert.Equal(double.NegativeInfinity, (double)lisp.Run("(atof \"  -INFINITY\")").Value);
            Assert.Equal(double.PositiveInfinity, (double)lisp.Run("(atof \"infx\")").Value);
            Assert.Equal("T", Out(lisp, "(vl-infp (atof \"inf\"))"));
            Assert.Equal("nil", Out(lisp, "(= (atof \"nan\") (atof \"nan\"))"));
        }

        #endregion

        #region Row 42: wcmatch leading ] in [...] and [~...]

        [Theory]
        // AutoCAD 2021 (probe-med.txt, probe-extra.txt): leading ] in [...] or [~...] is a literal member.
        [InlineData("]", "[]a]", "T")]
        [InlineData("a", "[]a]", "T")]
        [InlineData("x", "[~]a]", "T")]
        [InlineData("]", "[~]a]", "nil")]
        [InlineData("a", "[~]a]", "nil")]
        [InlineData("^", "[]-a]", "T")]
        [InlineData("]", "[]", "nil")]
        public void Row42_Wcmatch_LeadingClosingBracketInSet_MatchesAutoCad2021(
            string text,
            string pattern,
            string expected
        )
        {
            Assert.Equal(expected, Out("(wcmatch " + Q(text) + " " + Q(pattern) + ")"));
        }

        #endregion

        #region Row 44: While/Repeat check _aborting and empty repeat exits early

        [Fact]
        public async Task Row44_EmptyRepeatExitsImmediately_AndWhileStopsWhenAborted()
        {
            var lisp = new LispInterpreter();

            // Empty repeat with huge count must exit immediately without looping 2 billion times.
            Assert.Equal("nil", Out(lisp, "(repeat 2147483647)"));

            // Infinite while loop stops cleanly when Abort() is called.
            using (var entered = new ManualResetEventSlim(false))
            {
                lisp.Define("SIGNAL-START", 0, 0, _ =>
                {
                    entered.Set();
                    return null;
                });
                Task<LispResult> running = OwnThread.Run(() => lisp.Run("(progn (signal-start) (while T))"));

                try
                {
                    Assert.True(entered.Wait(TimeSpan.FromSeconds(30)));
                }
                finally
                {
                    lisp.Abort();
                }

                Task completed = await Task.WhenAny(running, Task.Delay(TimeSpan.FromSeconds(30)));
                Assert.Same(running, completed);
            }
        }

        #endregion

        #region Row 45: FindFile empty name and long path

        [Fact]
        public void Row45_Load_EmptyNameDoesNotLoadDotLsp_AndOverlongPathUsesFallback()
        {
            // AutoCAD 2021 (probe-med.txt): (load "") => ; error: LOAD failed: "", (load "" "fallback") => "fallback"
            File.WriteAllText(Path.Combine(_folder, ".lsp"), "(setq loaded_dot_lsp 1)");
            var lisp = new LispInterpreter { SupportFolders = new[] { _folder } };

            Assert.Equal("; error: LOAD failed: \"\"", Out(lisp, "(load \"\")"));
            Assert.Equal("nil", Out(lisp, "(boundp 'loaded_dot_lsp)"));
            Assert.Equal("\"fallback\"", Out(lisp, "(load \"\" \"fallback\")"));

            string longPath = "C:\\" + new string('a', 300);
            Assert.Equal("\"fallback\"", Out(lisp, "(load " + Q(longPath) + " \"fallback\")"));
        }

        #endregion

        #region Row 46: UTF-8 BOM with invalid byte

        [Fact]
        public void Row46_OpenRead_Utf8BomWithInvalidByte_OpensAndReplacesWithUfffd()
        {
            // AutoCAD 2021 (probe-extra.txt): EF BB BF 63 61 66 E9 opens and reads "caf\uFFFD" (length 4, char 4 = 65533).
            string path = Path.Combine(_folder, "badutf8.txt");
            File.WriteAllBytes(path, new byte[] { 0xEF, 0xBB, 0xBF, 0x63, 0x61, 0x66, 0xE9 });
            var lisp = new LispInterpreter();

            Assert.Equal(
                "4",
                Out(lisp, "(progn (setq f (open " + Q(path) + " \"r\") s (read-line f)) (close f) (strlen s))")
            );
            Assert.Equal("65533", Out(lisp, "(ascii (substr s 4 1))"));
        }

        #endregion

        #region Row 48: vl-directory-files flags >0/<0 and drive root

        [Fact]
        public void Row48_VlDirectoryFiles_AnyPositiveOrNegativeFlag_AndDriveRootOmitsDots()
        {
            // AutoCAD 2021 (probe-med.txt): flag 2 => files only; flag -2 => dirs only; drive root has no "." or "..".
            Directory.CreateDirectory(Path.Combine(_folder, "sub1"));
            File.WriteAllText(Path.Combine(_folder, "f1.txt"), "x");
            var lisp = new LispInterpreter();

            Assert.Equal("(\"f1.txt\")", Out(lisp, "(vl-directory-files " + Q(_folder) + " nil 2)"));
            Assert.Equal("(\".\" \"..\" \"sub1\")", Out(lisp, "(vl-directory-files " + Q(_folder) + " nil -2)"));

            string root = Path.GetPathRoot(_folder);
            Assert.Equal("nil", Out(lisp, "(member \".\" (vl-directory-files " + Q(root) + " nil -1))"));
            Assert.Equal("nil", Out(lisp, "(member \"..\" (vl-directory-files " + Q(root) + " nil 0))"));
        }

        #endregion

        #region Row 49: vl-filename-mktemp edge cases

        [Fact]
        public void Row49_VlFilenameMktemp_EdgeCases_MatchAutoCad2021()
        {
            // AutoCAD 2021 (probe-med.txt, probe-extra.txt)
            var lisp = new LispInterpreter();
            string temp = Path.GetTempPath().TrimEnd('\\', '/');

            Assert.Equal("\"c:\\\\foo001.tmp\"", Out(lisp, "(vl-filename-mktemp \"c:foo.tmp\")"));
            Assert.Equal("\"\\\\foo002.tmp\"", Out(lisp, "(vl-filename-mktemp \"/foo.tmp\")"));
            Assert.Equal(Q(temp + "\\a003"), Out(lisp, "(vl-filename-mktemp \"a\" \"\")"));
            Assert.Equal(Q(_folder + "\\a004"), Out(lisp, "(vl-filename-mktemp \"a\" " + Q(_folder + "\\\\") + ")"));
            Assert.Equal("\"C:\\\\a005\"", Out(lisp, "(vl-filename-mktemp \"a\" \"C:\\\\\")"));
        }

        #endregion

        #region Row 50: vl-file-rename when .~ren already exists

        [Fact]
        public void Row50_VlFileRename_SucceedsEvenWhenDotTildeRenExists()
        {
            string src = Path.Combine(_folder, "a.txt");
            string dst = Path.Combine(_folder, "b.txt");
            string clash = dst + ".~ren";
            File.WriteAllText(src, "new");
            File.WriteAllText(dst, "old");
            File.WriteAllText(clash, "keep");

            var lisp = new LispInterpreter();
            Assert.Equal("T", Out(lisp, "(vl-file-rename " + Q(src) + " " + Q(dst) + ")"));
            Assert.Equal("new", File.ReadAllText(dst));
            Assert.Equal("keep", File.ReadAllText(clash));
            Assert.False(File.Exists(src));
        }

        #endregion

        #region Row 51: distof malformed inputs and leading plus

        [Theory]
        // AutoCAD 2021 (probe-med.txt)
        [InlineData("--5", 2, null)]
        [InlineData("1-", 2, null)]
        [InlineData("1.5 1/2", 2, null)]
        [InlineData("1.5-1/2", 2, null)]
        [InlineData("- \"", 4, null)]
        [InlineData("1' -6\"", 4, null)]
        [InlineData("1'-", 4, null)]
        [InlineData("+1/2", 2, 0.5)]
        [InlineData("+1 1/2", 2, 1.5)]
        [InlineData("+1'6\"", 4, 18.0)]
        [InlineData("+1'-6\"", 4, 18.0)]
        public void Row51_Distof_RejectsMalformedAndAcceptsLeadingPlus(string text, int mode, double? expected)
        {
            double? actual = LispUnits.Distof(text, mode);

            if (expected == null)
            {
                Assert.Null(actual);
            }
            else
            {
                Assert.NotNull(actual);
                Assert.Equal(expected.Value, actual.Value, 9);
            }
        }

        #endregion

        #region Row 52: vl-list-exported-functions nil

        [Fact]
        public void Row52_VlListExportedFunctions_WithNil_ReturnsExportedFunctions()
        {
            // AutoCAD 2021 (probe-med.txt): (vl-list-exported-functions nil) => ("MYFN52")
            var lisp = new LispInterpreter();
            lisp.Run("(vl-doc-export 'myfn52)");

            Assert.Equal("(\"MYFN52\")", Out(lisp, "(vl-list-exported-functions nil)"));
        }

        #endregion

        #region Row 53: help invalid path chars, SupportFolders, and owner thread

        [Fact]
        public void Row53_Help_InvalidPathCharsSupportFolderAndOwnerThread()
        {
            // AutoCAD 2021 (probe-extra.txt): (help "bad|name.chm") => "bad|name.chm"
            string helpFile = Path.Combine(_folder, "guide.pdf");
            File.WriteAllText(helpFile, "%PDF-1.4");
            int ownerThread = Thread.CurrentThread.ManagedThreadId;
            int? openerThread = null;
            string openedPath = null;

            var lisp = new LispInterpreter
            {
                SupportFolders = new[] { _folder },
                HelpOpener = p =>
                {
                    openerThread = Thread.CurrentThread.ManagedThreadId;
                    openedPath = p;
                },
            };

            Assert.Equal("\"bad|name.chm\"", Out(lisp, "(help \"bad|name.chm\")"));
            Assert.Null(openedPath);

            Assert.Equal("\"guide.pdf\"", Out(lisp, "(help \"guide.pdf\")"));
            Assert.Equal(Path.GetFullPath(helpFile), openedPath);
            Assert.Equal(ownerThread, openerThread);
        }

        #endregion

        #region Row 57: variant conversions in LispInterpreter.Variants.cs

        [Fact]
        public void Row57_VariantConversions_EmptyNullAndWrappedObject_MatchAutoCad2021()
        {
            // AutoCAD 2021 (probe-med.txt, probe-extra2.txt)
            CadCommandSession session = Session(Blank());
            LispInterpreter lisp = session.Lisp;
            lisp.Run("(vl-load-com)");

            Assert.Equal("#<variant 0 >", Out(lisp, "(vlax-variant-change-type (vlax-make-variant 5) vlax-vbEmpty)"));
            Assert.Equal(
                "1",
                Out(lisp, "(vlax-variant-type (vlax-variant-change-type (vlax-make-variant 5) vlax-vbNull))")
            );
            Assert.Equal(
                "nil",
                Out(lisp, "(vlax-variant-value (vlax-variant-change-type (vlax-make-variant 5) vlax-vbNull))")
            );
            Assert.Equal("nil", Out(lisp, "(vlax-variant-change-type (vlax-make-variant 0 1) vlax-vbDouble)"));
            Assert.Equal("nil", Out(lisp, "(vlax-variant-change-type (vlax-make-variant 0 1) vlax-vbString)"));
            Assert.Equal(
                "#<variant 5 0>",
                Out(lisp, "(vlax-variant-change-type (vlax-make-variant nil 0) vlax-vbDouble)")
            );
            Assert.Equal(
                "9",
                Out(
                    lisp,
                    "(vlax-variant-type (vlax-make-variant (vlax-make-variant (vlax-get-acad-object)) vlax-vbObject))"
                )
            );
        }

        #endregion

        #region Row 114: append improper last list

        [Theory]
        // AutoCAD 2021 (probe-med.txt)
        [InlineData("(append '(1 . 2))", "; error: bad list: 2")]
        [InlineData("(append '(1 2) '(3 . 4))", "; error: bad list: 4")]
        public void Row114_Append_ImproperLastList_ThrowsBadList(string expression, string expected)
        {
            Assert.Equal(expected, Out(expression));
        }

        #endregion

        #region Row 115: bare CR line comment

        [Fact]
        public void Row115_LineComment_EndsAtBareCarriageReturn()
        {
            // AutoCAD 2021 (probe-med.txt): (read "; comment\r42") => 42
            Assert.Equal("42", Out("(read \"; comment\\r42\")"));
            Assert.Equal(1, LispInterpreter.OpenParens("; comment\r(1", out _));
        }

        #endregion

        #region Row 116: Eq/Equal entity name case-insensitive handle

        [Fact]
        public void Row116_EntityNameEquality_IgnoresHandleCase()
        {
            var lower = new LispEntityName("1a");
            var upper = new LispEntityName("1A");

            Assert.True(LispInterpreter.Eq(lower, upper));
            Assert.True(LispInterpreter.Equal(lower, upper, 0.0));
        }

        #endregion

        #region Row 118: vl-sort consecutive nils

        [Fact]
        public void Row118_VlSort_ConsecutiveNils_Deduplicates()
        {
            // AutoCAD 2021 (probe-med.txt): (vl-sort '(nil nil) '(lambda (a b) nil)) => (nil)
            Assert.Equal("(nil)", Out("(vl-sort '(nil nil) '(lambda (a b) nil))"));
            Assert.Equal("(nil 1 nil)", Out("(vl-sort '(nil 1 nil) '(lambda (a b) nil))"));
        }

        #endregion

        #region Row 119: raw NUL in string truncates

        [Fact]
        public void Row119_Reader_RawNulByteInString_TruncatesString()
        {
            // AutoCAD 2021 (probe-med.txt): raw NUL inside string truncates like \0
            var lisp = new LispInterpreter();
            Assert.Equal("\"ab\"", Out(lisp, "\"ab\0cd\""));
        }

        #endregion

        #region Row 120: vl-file-copy append streams and handles self-append

        [Fact]
        public void Row120_VlFileCopy_AppendToSelf_CopiesOnceWithoutInfiniteLoop()
        {
            string file = Path.Combine(_folder, "self.txt");
            File.WriteAllText(file, "abc");
            var lisp = new LispInterpreter();

            Assert.Equal("3", Out(lisp, "(vl-file-copy " + Q(file) + " " + Q(file) + " T)"));
            Assert.Equal("abcabc", File.ReadAllText(file));
        }

        #endregion

        #region Row 121: Resolve drive-relative paths

        [Fact]
        public void Row121_Resolve_DriveRelativePaths_UseCurrentFolder()
        {
            var lisp = new LispInterpreter { CurrentFolder = () => @"Z:\work\dir" };

            Assert.Equal(@"Z:\foo.txt", lisp.Resolve(@"\foo.txt"));
            Assert.Equal(@"Z:\foo.txt", lisp.Resolve("/foo.txt"));
            Assert.Equal(@"Z:\work\dir\foo.txt", lisp.Resolve("Z:foo.txt"));
            Assert.Equal(@"Z:\work\dir\foo.txt", lisp.Resolve("z:foo.txt"));
        }

        #endregion

        #region Row 123: nested error inside *error* preserves _handlingError

        [Fact]
        public void Row123_NestedErrorInReactionInsideErrorHandler_PreservesOuterCommandRestriction()
        {
            CadCommandSession session = Session(Blank());
            LispInterpreter lisp = session.Lisp;
            lisp.Run("(vl-load-com)");
            lisp.Run("(defun bad-cb (r a) (/ 1 0))");
            lisp.Run("(vlr-command-reactor nil '((:vlr-commandWillStart . bad-cb)))");
            lisp.Run(
                "(defun *error* (msg) (if (not in-err) (progn (setq in-err T) (command-s \"_.LINE\" '(0 0) '(1 0) \"\") (setq after-cmd (vl-catch-all-apply '(lambda () (command \"_.LINE\" '(0 0) '(1 0) \"\")) nil)))))"
            );

            lisp.Run("(/ 1 0)");

            Assert.Equal("T", Out(lisp, "(vl-catch-all-error-p after-cmd)"));
            Assert.Contains(
                "Cannot invoke (command) from *error*",
                (string)lisp.Run("(vl-catch-all-error-message after-cmd)").Value
            );
        }

        #endregion
    }
}
