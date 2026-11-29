using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Dcl;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The parked AutoLISP items of batch P3: <c>cvunit</c> of temperatures, <c>angtos</c> mode 4 at whole degrees,
    /// <c>done_dialog</c> from an action that made another dialog, <c>write-char</c> of the two halves of a character beyond
    /// plane 0, and <c>Item</c> of a selection set called in a loop. Each AutoCAD value is what AutoCAD 2021's accoreconsole
    /// gave for the same line.
    /// </summary>
    [Collection("LispSerial")]
    public sealed class ParkedP3LispTests : LispFolderTests
    {
        private static double Number(LispInterpreter lisp, string form)
        {
            LispResult result = lisp.Run(form);
            Assert.False(result.Failed, result.Output);
            return Assert.IsType<double>(result.Value);
        }

        // 5: cvunit of temperatures. AutoCAD 2021 (console) converts by the factors and offsets of acad.unt, so its answers carry
        // the noise of those constants (1 celsius is 33.7999999937492 fahrenheit, to 15 digits 33.79999999374920).

        [Theory]
        [InlineData("(cvunit 1 \"celsius\" \"fahrenheit\")", 33.7999999937492)]
        [InlineData("(cvunit 0 \"celsius\" \"kelvin\")", 273.1499999977643)]
        [InlineData("(cvunit 100 \"celsius\" \"fahrenheit\")", 211.9999999920584)]
        [InlineData("(cvunit 1 \"kelvin\" \"celsius\")", -272.1499999977643)]
        [InlineData("(cvunit 0 \"kelvin\" \"fahrenheit\")", -459.6699999975444)]
        [InlineData("(cvunit 1 \"rankine\" \"kelvin\")", 0.555555555560827)]
        [InlineData("(cvunit 98.6 \"fahrenheit\" \"celsius\")", 37.00000000381424)]
        [InlineData("(cvunit -40 \"celsius\" \"fahrenheit\")", -40.00000000555057)]
        [InlineData("(cvunit 300 \"kelvin\" \"rankine\")", 539.9999999948764)]
        [InlineData("(cvunit 1 \"fahrenheit\" \"rankine\")", 460.6699999975444)]
        [InlineData("(cvunit 1 \"c\" \"k\")", 274.1499999977643)]
        [InlineData("(cvunit 1 \"centigrade\" \"K\")", 274.1499999977643)]
        [InlineData("(cvunit 1 \"Celsius\" \"FAHRENHEIT\")", 33.7999999937492)]
        [InlineData("(cvunit 1 \"kelvin\" \"kelvin\")", 1.0)]
        public void ATemperature_IsConvertedWithItsOffset_AsAutoCADsAcadUntDoes(string form, double expected)
        {
            double actual = Number(NewLisp(), form);

            Assert.True(
                Math.Abs(actual - expected) <= 1E-9 * Math.Max(1.0, Math.Abs(expected)),
                form + " gave " + actual.ToString("R", CultureInfo.InvariantCulture)
            );
        }

        [Fact]
        public void ATemperatureNearItsOwnZero_IsNearZeroAsAutoCADsIs()
        {
            LispInterpreter lisp = NewLisp();

            // AutoCAD 2021: 3.46e-9 and 4.83e-9, the noise of the constants, not nought exactly.
            Assert.True(Math.Abs(Number(lisp, "(cvunit 32 \"fahrenheit\" \"celsius\")")) < 1E-7);
            Assert.True(Math.Abs(Number(lisp, "(cvunit 491.67 \"rankine\" \"celsius\")")) < 1E-7);
        }

        [Fact]
        public void AListOfTemperatures_IsConvertedOneByOne()
        {
            LispInterpreter lisp = NewLisp();
            LispResult result = lisp.Run("(cvunit '(0 100) \"celsius\" \"fahrenheit\")");

            Assert.False(result.Failed, result.Output);
            var items = LispInterpreter.ItemsOf(result.Value);
            Assert.Equal(32.0, (double)items[0], 6);
            Assert.Equal(212.0, (double)items[1], 6);
        }

        [Theory]
        [InlineData("(cvunit 1 \"c\" \"f\")")]
        [InlineData("(cvunit 1 \"celsius\" \"meter\")")]
        [InlineData("(cvunit 1 \"meter\" \"celsius\")")]
        [InlineData("(cvunit 1 \"rankin\" \"k\")")]
        [InlineData("(cvunit 1 \"kelvins\" \"k\")")]
        [InlineData("(cvunit 1 \"degC\" \"degF\")")]
        public void ATemperatureAndAnythingElse_GiveNil_AsInAutoCAD(string form) =>
            Assert.Equal("nil", NewLisp().Run(form).Output);

        [Fact]
        public void TheUnitsWithNoOffset_AreConvertedAsTheyAlwaysWere()
        {
            LispInterpreter lisp = NewLisp();

            Assert.Equal(25.4, Number(lisp, "(cvunit 1 \"inch\" \"mm\")"), 12);
            Assert.Equal(144.0, Number(lisp, "(cvunit 1 \"square foot\" \"square inch\")"), 9);
            Assert.Equal(90.0, Number(lisp, "(cvunit 1.5707963267948966 \"radian\" \"degree\")"), 9);
        }

        // 9: angtos mode 4 at whole degrees. AutoCAD 2021 (console, a scan of 0 to 360 degrees at precision 0, and the lines below).

        [Theory]
        [InlineData("0.0", "N 90d E")]
        [InlineData("pi", "S 90d W")]
        [InlineData("(/ pi 2)", "N 0d W")]
        [InlineData("(* 1.5 pi)", "S 0d E")]
        [InlineData("(* 2 pi)", "N 90d E")]
        [InlineData("0.0087", "E")]
        [InlineData("0.0086", "E")]
        [InlineData("0.00855", "E")]
        [InlineData("0.0085", "E")]
        [InlineData("-0.0087", "E")]
        [InlineData("(- (* 2 pi) 0.0087)", "E")]
        [InlineData("(+ pi 0.0087)", "W")]
        [InlineData("(- pi 0.0087)", "W")]
        [InlineData("0.0088", "N 89d E")]
        [InlineData("(- (* 2 pi) 0.0088)", "S 89d E")]
        [InlineData("(+ (/ pi 2) 0.0087)", "N 0d W")]
        [InlineData("(- (/ pi 2) 0.0087)", "N 0d E")]
        [InlineData("(+ (* 1.5 pi) 0.0087)", "S 0d E")]
        [InlineData("(- (* 1.5 pi) 0.0087)", "S 0d W")]
        [InlineData("(* 0.45 (/ pi 180))", "N 90d E")]
        [InlineData("(* 0.48 (/ pi 180))", "N 90d E")]
        [InlineData("(* 0.485 (/ pi 180))", "E")]
        [InlineData("(* 0.5 (/ pi 180))", "E")]
        [InlineData("(* 0.505 (/ pi 180))", "N 89d E")]
        [InlineData("(* 179.51 (/ pi 180))", "W")]
        [InlineData("(* 179.9 (/ pi 180))", "N 90d W")]
        [InlineData("(* 180.4 (/ pi 180))", "S 90d W")]
        [InlineData("(* 180.485 (/ pi 180))", "W")]
        [InlineData("(* 359.505 (/ pi 180))", "E")]
        [InlineData("(* 359.6 (/ pi 180))", "S 90d E")]
        [InlineData("(* 91 (/ pi 180))", "N 1d W")]
        [InlineData("1e-7", "N 90d E")]
        [InlineData("0.0001", "N 90d E")]
        [InlineData("3.14159265358979", "N 90d W")]
        [InlineData("3.141592653589793", "S 90d W")]
        [InlineData("6.28318530717958", "S 90d E")]
        [InlineData("1.5707963267949", "N 0d W")]
        [InlineData("4.71238898038469", "S 0d E")]
        [InlineData("(- (* 2 pi) 1e-12)", "S 90d E")]
        [InlineData("(- pi 1e-13)", "N 90d W")]
        [InlineData("(+ pi 1e-13)", "S 90d W")]
        public void AngtosOfMode4AtWholeDegrees_WritesALetterOnlyWhereAutoCADDoes(string angle, string expected)
        {
            LispInterpreter lisp = NewLisp();
            Assert.Equal(
                "\"" + expected + "\"",
                LispInterpreter.Print(lisp.Run("(angtos " + angle + " 4 0)").Value, true)
            );
        }

        [Theory]
        [InlineData("0.0", 1, "E")]
        [InlineData("pi", 1, "W")]
        [InlineData("(/ pi 2)", 1, "N")]
        [InlineData("(* 1.5 pi)", 1, "S")]
        [InlineData("0.0087", 1, "N 89d30' E")]
        [InlineData("0.0085", 1, "N 89d31' E")]
        [InlineData("0.0087", 2, "N 89d30' E")]
        public void AngtosOfMode4AtOtherPrecisions_IsUnchanged(string angle, int precision, string expected)
        {
            LispInterpreter lisp = NewLisp();
            Assert.Equal(
                "\"" + expected + "\"",
                LispInterpreter.Print(lisp.Run("(angtos " + angle + " 4 " + precision + ")").Value, true)
            );
        }

        // 7: write-char of the halves of a surrogate pair

        [Fact]
        public void TheTwoHalvesOfACharacterBeyondPlaneZero_GivenToWriteChar_AreWrittenAsOneCharacterInUtf8()
        {
            LispInterpreter lisp = NewLisp();
            lisp.Run("(setq f (open (strcat D \"w-halves8.txt\") \"w\" \"utf8\"))");
            lisp.Run("(write-char 55357 f)");
            lisp.Run("(write-char 56832 f)");
            lisp.Run("(write-char 65 f)");
            lisp.Run("(close f)");

            // U+1F600 is f0 9f 98 80, as write-line of the character writes it.
            Assert.Equal("f0 9f 98 80 41", Bytes("w-halves8.txt"));
        }

        [Fact]
        public void TheTwoHalvesOfACharacterBeyondPlaneZero_GivenToWriteChar_AreWrittenAsTheEscapesOfWriteLineInAnsi()
        {
            LispInterpreter lisp = NewLisp();
            lisp.Run("(setq f (open (strcat D \"w-halves.txt\") \"w\"))");
            lisp.Run("(write-char 55357 f)");
            lisp.Run("(write-char 56832 f)");
            lisp.Run("(close f)");

            Assert.Equal("5c 55 2b 44 38 33 44 5c 55 2b 44 45 30 30", Bytes("w-halves.txt"));
        }

        [Fact]
        public void AFirstHalfWriteLineFinishes_IsJoinedWithTheSecondHalfAtTheStartOfTheNextText()
        {
            LispInterpreter lisp = NewLisp();
            lisp.Run("(setq f (open (strcat D \"w-join.txt\") \"w\" \"utf8\"))");
            lisp.Run("(write-char 55357 f)");
            lisp.Run("(write-line \"\ude00x\" f)");
            lisp.Run("(close f)");

            Assert.Equal("f0 9f 98 80 78 0d 0a", Bytes("w-join.txt"));
        }

        [Fact]
        public void AFirstHalfNothingFinishes_IsWrittenAsTheLoneHalfWhenTheFileIsClosed()
        {
            LispInterpreter lisp = NewLisp();
            lisp.Run("(setq f (open (strcat D \"w-lone.txt\") \"w\" \"utf8\"))");
            lisp.Run("(write-char 65 f)");
            lisp.Run("(write-char 55357 f)");
            lisp.Run("(write-char 66 f)");
            lisp.Run("(write-char 55357 f)");
            lisp.Run("(close f)");

            // The lone half is U+FFFD in UTF-8, as it was when each call was written at once.
            Assert.Equal("41 ef bf bd 42 ef bf bd", Bytes("w-lone.txt"));
        }

        // 6: done_dialog of the dialog whose action called it

        private const string Kit =
            "ghbtn : dialog { label = \"Buttons\"; : button { key = \"b1\"; label = \"One\"; } ok_cancel; }\n"
            + "ghoc : dialog { label = \"OC\"; ok_cancel; }\n";

        private CadCommandSession DialogSession(out DclScriptHost host, params string[] steps)
        {
            File.WriteAllText(Path.Combine(Folder, "p3.dcl"), Kit, new UTF8Encoding(false));
            CadCommandSession session = Session(Blank());
            host = new DclScriptHost(steps);
            session.DclHost = host;
            return session;
        }

        private string Dialogs(CadCommandSession session, string code)
        {
            LispResult result = session.Lisp.Run(
                "(setq id (load_dialog \"" + D + "p3.dcl\")) (new_dialog \"ghbtn\" id) " + code
            );
            return result.Failed ? "error: " + result.Error : LispInterpreter.Print(result.Value, true);
        }

        [Fact]
        public void DoneDialog_InAnActionThatMadeAnotherDialog_EndsTheDialogOfTheAction()
        {
            CadCommandSession session = DialogSession(out _, "click b1");

            // The action makes a second dialog (new_dialog, never started) and then ends its own with 5.
            string value = Dialogs(
                session,
                "(action_tile \"b1\" \"(new_dialog \\\"ghoc\\\" id) (setq P (done_dialog 5))\") (list (start_dialog) P)"
            );

            Assert.Equal("(5 (0 0))", value);
        }

        [Fact]
        public void DoneDialog_OfADialogStartedInsideAnAction_EndsThatOneAndThenTheOneThatStartedIt()
        {
            CadCommandSession session = DialogSession(out _, "click b1", "click b1");

            string value = Dialogs(
                session,
                "(action_tile \"b1\" \"(new_dialog \\\"ghbtn\\\" id) (action_tile \\\"b1\\\" \\\"(done_dialog 7)\\\") (setq inner (start_dialog)) (done_dialog 3)\") (list (start_dialog) inner)"
            );

            Assert.Equal("(3 7)", value);
        }

        // 8: Item of a selection set

        private static CadCommandSession Lines(int count, out string setUp)
        {
            CadDocument document = Blank();

            for (int i = 0; i < count; i++)
            {
                document.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 10, 0)));
            }

            CadCommandSession session = Session(document);
            setUp =
                "(vl-load-com) (setq doc (vla-get-activedocument (vlax-get-acad-object))) "
                + "(setq ss (vla-add (vla-get-selectionsets doc) \"P3\")) (vla-select ss 5)";
            return session;
        }

        private static string Run(CadCommandSession session, string form)
        {
            LispResult result = session.Lisp.Run(form);
            Assert.False(result.Failed, result.Output);
            return LispInterpreter.Print(result.Value, true);
        }

        [Fact]
        public void ItemOfASelectionSet_FollowsTheErasesTheRoutineMakes_AndTheChangesOfTheSet()
        {
            CadCommandSession session = Lines(6, out string setUp);
            Run(session, setUp);
            Assert.Equal("6", Run(session, "(vla-get-count ss)"));

            // Erasing the first member again and again leaves the next one first.
            Assert.Equal(
                "(0.0 1.0 2.0)",
                Run(
                    session,
                    "(progn (setq xs nil) (repeat 3 (setq xs (cons (car (vlax-safearray->list (vlax-variant-value (vla-get-startpoint (vla-item ss 0))))) xs)) (vla-delete (vla-item ss 0))) (reverse xs))"
                )
            );
            Assert.Equal("3", Run(session, "(vla-get-count ss)"));
            Assert.Equal(
                "3.0",
                Run(session, "(car (vlax-safearray->list (vlax-variant-value (vla-get-startpoint (vla-item ss 0)))))")
            );

            // Clear and Select change the set under the same name.
            Run(session, "(vla-clear ss)");
            Assert.Equal("0", Run(session, "(vla-get-count ss)"));
            Run(session, "(vla-select ss 5)");
            Assert.Equal("3", Run(session, "(vla-get-count ss)"));
            Assert.Equal(
                "(3.0 4.0 5.0)",
                Run(
                    session,
                    "(mapcar '(lambda (i) (car (vlax-safearray->list (vlax-variant-value (vla-get-startpoint (vla-item ss i)))))) '(0 1 2))"
                )
            );
        }

        [Fact]
        public void ItemOfASelectionSet_AfterAnUndoAndANewEdit_IsNotTakenFromTheListOfBefore()
        {
            CadCommandSession session = Lines(2, out string setUp);
            Run(session, setUp);

            // Typed, so that each erase and each U is a step of its own, as at AutoCAD's command line.
            session.Feed("!(setq a (entnext) b (entnext a))");
            string handleB = Run(session, "(cdr (assoc 5 (entget b)))");
            string handleA = Run(session, "(cdr (assoc 5 (entget a)))");

            // Erase A, undo, erase A again (the set lists [B] and keeps it), undo, erase B: the drawing then holds one line, as it
            // did when the list was made, in the database the undo loaded, at the version its space had then.
            session.Feed("!(entdel a)");
            Assert.Equal("1", Run(session, "(vla-get-count ss)"));
            session.Feed("U");
            session.Feed("!(entdel a)");
            Assert.Equal("1", Run(session, "(vla-get-count ss)"));
            Assert.Equal("\"" + handleB.Trim('"') + "\"", Run(session, "(vla-get-handle (vla-item ss 0))"));
            session.Feed("U");
            session.Feed("!(entdel b)");

            Assert.Equal("1", Run(session, "(vla-get-count ss)"));
            Assert.Equal("\"" + handleA.Trim('"') + "\"", Run(session, "(vla-get-handle (vla-item ss 0))"));
        }

        [Fact]
        public void CloseOfAFileWhoseLoneHalfCannotBeWritten_StillReleasesTheFile()
        {
            string path = Path.Combine(Path.GetTempPath(), "p3-close-" + Guid.NewGuid().ToString("N") + ".txt");

            try
            {
                LispFile file = LispFile.Open("x", path, 'w', "utf8");
                file.Write("\ud83d");
                typeof(LispFile)
                    .GetField(
                        "_encoding",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
                    )
                    .SetValue(file, new RefusingEncoding());

                Assert.Throws<InvalidOperationException>(() => file.Close());

                Assert.True(file.IsClosed);
                using (new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None)) { }
            }
            finally
            {
                File.Delete(path);
            }
        }

        private sealed class RefusingEncoding : Encoding
        {
            public override int GetByteCount(char[] chars, int index, int count) =>
                throw new InvalidOperationException();

            public override int GetBytes(char[] chars, int charIndex, int charCount, byte[] bytes, int byteIndex) =>
                throw new InvalidOperationException();

            public override int GetCharCount(byte[] bytes, int index, int count) => count;

            public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex) =>
                byteCount;

            public override int GetMaxByteCount(int charCount) => charCount * 4;

            public override int GetMaxCharCount(int byteCount) => byteCount;
        }
    }

    /// <summary>The <c>Item</c> of a selection set, called in a loop: it reads the member it is asked for, not every member of the set.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class ParkedP3SpeedTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Fact]
        [Trait("Category", "Timing")]
        public void VlaItemOfASelectionSetOf20000Lines_AThousandCallsTakeUnderASecond()
        {
            CadDocument document = Blank();

            for (int i = 0; i < 20000; i++)
            {
                document.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 10, 0)));
            }

            CadCommandSession session = Session(document);
            session.Lisp.Run("(vl-load-com)");
            session.Lisp.Run("(setq doc (vla-get-activedocument (vlax-get-acad-object)))");
            session.Lisp.Run("(setq ss (vla-add (vla-get-selectionsets doc) \"P3\"))");
            session.Lisp.Run("(vla-select ss 5)");
            var watch = Stopwatch.StartNew();

            LispResult result = session.Lisp.Run("(progn (setq i 0) (repeat 1000 (vla-item ss i) (setq i (1+ i))) i)");

            watch.Stop();
            Assert.False(result.Failed, result.Output);
            Assert.Equal("1000", LispInterpreter.Print(result.Value, true));
            Assert.True(
                watch.ElapsedMilliseconds < 1000,
                "1000 calls of vla-item of a selection set took " + watch.ElapsedMilliseconds + " ms"
            );
        }
    }
}
