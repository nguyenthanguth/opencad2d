using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Objects copied in AutoCAD (COPYCLIP, COPYBASE) pasted here: the record AutoCAD puts under <c>AutoCAD.rNN</c> is read, and
    /// PASTECLIP, PASTEBLOCK and PASTEORIG paste the temporary drawing it names. The record is built as ObjectARX's
    /// <c>ClipboardInfo</c> lays it out, for a 64-bit and a 32-bit AutoCAD.
    /// </summary>
    public class AutoCadClipboardTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "opencad2d-clip1-" + Guid.NewGuid().ToString("N").Substring(0, 8)
        );

        public AutoCadClipboardTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>
        /// The record: the temporary file at byte 0, the drawing copied from at 520, the signature R15 at 1040, the flags at
        /// 1048, the insertion point at 1056, a rectangle at 1080, then a view pointer, a thread number, a length and a type
        /// that are 8 bytes of pointer wide for a 64-bit AutoCAD and 4 for a 32-bit one.
        /// </summary>
        private static byte[] Record(
            string tempFile,
            string source,
            double x,
            double y,
            bool is64 = true,
            string signature = "R15"
        )
        {
            byte[] bytes = new byte[is64 ? 1120 : 1114];
            Text(bytes, 0, tempFile);
            Text(bytes, 520, source);
            Text(bytes, 1040, signature);
            BitConverter.GetBytes(1).CopyTo(bytes, 1048);
            BitConverter.GetBytes(x).CopyTo(bytes, 1056);
            BitConverter.GetBytes(y).CopyTo(bytes, 1064);
            BitConverter.GetBytes(0.0).CopyTo(bytes, 1072);
            int pointer = is64 ? 8 : 4;
            int tail = 1096 + pointer;
            BitConverter.GetBytes(0x1234).CopyTo(bytes, tail);
            BitConverter.GetBytes(0).CopyTo(bytes, tail + 4);
            BitConverter.GetBytes(0).CopyTo(bytes, tail + 8);
            return bytes;
        }

        private static void Text(byte[] bytes, int offset, string text) =>
            Encoding.Unicode.GetBytes(text).CopyTo(bytes, offset);

        /// <summary>
        /// A temporary drawing as WBLOCK of a selection leaves it: a line on layer Steel (colour 1) from (100, 200) to (300, 200)
        /// and a circle of radius 20 about (150, 250), the lower left corner of their extents (100, 200).
        /// </summary>
        private string TempDrawing(string name = "A$C1B2C3D4E.DWG", DxfUnits units = DxfUnits.Millimeters)
        {
            DxfDatabase database = TestDrawings.Drawing(
                TestDrawings.Layer("Steel", 1),
                string.Empty,
                TestDrawings.Line(100, 200, 300, 200, "Steel", handle: "B1"),
                TestDrawings.Circle(150, 250, 20, handle: "B2")
            );
            database.Insunits = units;
            string path = Path.Combine(_folder, name);
            DwgWriter.Write(database, path);
            return path;
        }

        private static CadClipboardData AutoCad(byte[] record) => new CadClipboardData(null, null, autoCad: record);

        private static CadCommandSession Session(CadDocument document, CadClipboardData data)
        {
            CadCommandSession session = EditingDrawings.Session(document);
            var clipboard = new CadMemoryClipboard();
            clipboard.SetData(data);
            session.Clipboard = clipboard;
            return session;
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TheRecordOfA64BitAndA32BitAutoCad_ReadsTheFileTheSourceTheSignatureAndTheInsertionPoint(bool is64)
        {
            byte[] bytes = Record(
                @"C:\Users\ann\AppData\Local\Temp\A$C1B2C3D4E.DWG",
                @"D:\jobs\plan.dwg",
                12.5,
                -40.25,
                is64
            );

            CadAutoCadClipboard clip = CadAutoCadClipboard.TryParse(bytes);

            Assert.NotNull(clip);
            Assert.Equal(@"C:\Users\ann\AppData\Local\Temp\A$C1B2C3D4E.DWG", clip.TempFile);
            Assert.Equal(@"D:\jobs\plan.dwg", clip.SourceFile);
            Assert.Equal("R15", clip.Signature);
            Near(new GeoPoint3(12.5, -40.25, 0.0), clip.Insert);
        }

        [Fact]
        public void ANameWithVietnameseAndOtherUnicodeCharacters_IsReadWhole()
        {
            string temp = @"C:\Users\Nguyễn Thăng\AppData\Local\Temp\Bản vẽ ✓\A$C0000001F.DWG";
            string source = @"D:\Dự án\Mặt bằng tầng 2.dwg";

            CadAutoCadClipboard clip = CadAutoCadClipboard.TryParse(Record(temp, source, 0, 0));

            Assert.Equal(temp, clip.TempFile);
            Assert.Equal(source, clip.SourceFile);
        }

        [Fact]
        public void ADrawingNeverSaved_HasNoSourceName_AndStillReads()
        {
            CadAutoCadClipboard clip = CadAutoCadClipboard.TryParse(Record(@"C:\Temp\A$C1.DWG", string.Empty, 1, 2));

            Assert.Equal(string.Empty, clip.SourceFile);
        }

        [Fact]
        public void GarbageAndShortData_ReadAsNothing()
        {
            Assert.Null(CadAutoCadClipboard.TryParse(null));
            Assert.Null(CadAutoCadClipboard.TryParse(new byte[0]));
            Assert.Null(CadAutoCadClipboard.TryParse(Encoding.Unicode.GetBytes(@"C:\Temp\A$C1.DWG")));
            Assert.Null(CadAutoCadClipboard.TryParse(new byte[1120]));

            byte[] shortRecord = Record(@"C:\Temp\A$C1.DWG", "", 0, 0);
            Assert.Null(CadAutoCadClipboard.TryParse(shortRecord.Take(1079).ToArray()));
            Assert.NotNull(CadAutoCadClipboard.TryParse(shortRecord.Take(1080).ToArray()));

            var random = new Random(42);

            for (int i = 0; i < 50; i++)
            {
                byte[] noise = new byte[1120];
                random.NextBytes(noise);
                Assert.Null(CadAutoCadClipboard.TryParse(noise));
            }
        }

        [Fact]
        public void ARecordWhoseNameHasNoEndOrIsNotAFullLocalPath_ReadsAsNothing()
        {
            byte[] unended = Record(@"C:\Temp\A$C1.DWG", "", 0, 0);
            Text(unended, 0, new string('x', 260));
            Assert.Null(CadAutoCadClipboard.TryParse(unended));

            Assert.Null(CadAutoCadClipboard.TryParse(Record(@"A$C1.DWG", "", 0, 0)));
            Assert.Null(CadAutoCadClipboard.TryParse(Record(@"\\server\share\A$C1.DWG", "", 0, 0)));

            // Every other spelling of a network name, and the device path of a drive, are refused; a drive letter, either separator, is read.
            Assert.Null(CadAutoCadClipboard.TryParse(Record("//srv/share/a.dwg", "", 0, 0)));
            Assert.Null(CadAutoCadClipboard.TryParse(Record(@"/\srv\share\a.dwg", "", 0, 0)));
            Assert.Null(CadAutoCadClipboard.TryParse(Record(@"\??\UNC\srv\share\a.dwg", "", 0, 0)));
            Assert.Null(CadAutoCadClipboard.TryParse(Record(@"\\?\C:\x.dwg", "", 0, 0)));
            Assert.Null(CadAutoCadClipboard.TryParse(Record(@"\\?\UNC\srv\share\a.dwg", "", 0, 0)));
            Assert.Null(CadAutoCadClipboard.TryParse(Record(@"C:a.dwg", "", 0, 0)));
            Assert.Null(CadAutoCadClipboard.TryParse(Record(@"1:\a.dwg", "", 0, 0)));
            Assert.NotNull(CadAutoCadClipboard.TryParse(Record(@"C:/Temp/a.dwg", "", 0, 0)));
            Assert.NotNull(CadAutoCadClipboard.TryParse(Record(@"Z:\a.dwg", "", 0, 0)));
            Assert.Null(CadAutoCadClipboard.TryParse(Record("C:\\Temp\\A\tB.DWG", "", 0, 0)));
            Assert.Null(CadAutoCadClipboard.TryParse(Record(@"C:\Temp\A$C1.DWG", "", double.NaN, 0)));
            Assert.Null(CadAutoCadClipboard.TryParse(Record(@"C:\Temp\A$C1.DWG", "", 0, double.PositiveInfinity)));
        }

        [Fact]
        public void TheFormatsOfAutoCad_AreTheNamesAutoCadRNumber_NewestReleaseFirst()
        {
            Assert.Equal(22, CadAutoCadClipboard.FormatNumber("AutoCAD.r22"));
            Assert.Equal(9, CadAutoCadClipboard.FormatNumber("autocad.R9"));
            Assert.Equal(-1, CadAutoCadClipboard.FormatNumber("AutoCAD.r"));
            Assert.Equal(-1, CadAutoCadClipboard.FormatNumber("AutoCAD.r22.Embed"));
            Assert.Equal(-1, CadAutoCadClipboard.FormatNumber("AutoCAD.rx"));
            Assert.Equal(-1, CadAutoCadClipboard.FormatNumber("OpenCAD2D.Entities"));
            Assert.Equal(-1, CadAutoCadClipboard.FormatNumber(null));
            Assert.Equal(-1, CadAutoCadClipboard.FormatNumber("AutoCAD.r99999999999"));

            IReadOnlyList<string> formats = CadAutoCadClipboard.FormatsNewestFirst(
                new[]
                {
                    "Embed Source",
                    "AutoCAD.r9",
                    "AutoCAD.r24.Embed",
                    "AutoCAD.r22",
                    "AutoCAD.r24",
                    "AutoCAD.r22",
                    "AutoCAD.R24",
                    "Object Descriptor",
                }
            );

            Assert.Equal(new[] { "AutoCAD.R24", "AutoCAD.r24", "AutoCAD.r22", "AutoCAD.r9" }, formats);
            Assert.Empty(CadAutoCadClipboard.FormatsNewestFirst(null));
        }

        [Fact]
        public void PasteClip_PutsTheObjectsAtThePointPicked_ByTheirOffsetFromTheInsertionPoint_WithTheirLayer()
        {
            string temp = TempDrawing();
            CadDocument document = Blank();
            CadCommandSession session = Session(document, AutoCad(Record(temp, @"D:\jobs\plan.dwg", 100, 200)));

            Run(session, "PASTECLIP", P(1000, 500));

            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Near(new GeoPoint3(1000, 500, 0), line.StartPoint);
            Near(new GeoPoint3(1200, 500, 0), line.EndPoint);
            Assert.Equal("Steel", line.Layer);
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Near(new GeoPoint3(1050, 550, 0), circle.Center);
            Assert.Equal(1, document.Database.LayerTable["Steel"].Color.ColorIndex);
            Assert.Equal("PASTECLIP", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Empty(All<DxfLine>(document.ModelSpace));
            AssertReopens(document);
        }

        [Fact]
        public void PasteClip_ByAnInsertionPointOtherThanTheCorner_KeepsEachObjectsOffsetFromIt()
        {
            // COPYBASE at (300, 200): the line's end point is where the base was picked.
            CadDocument document = Blank();
            CadCommandSession session = Session(document, AutoCad(Record(TempDrawing(), "", 300, 200)));

            Run(session, "PASTECLIP", P(0, 0));

            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Near(new GeoPoint3(-200, 0, 0), line.StartPoint);
            Near(new GeoPoint3(0, 0, 0), line.EndPoint);
        }

        [Fact]
        public void PasteClip_TakesTheTargetsOwnLayerOfTheSameName()
        {
            CadDocument document = Blank();
            Assert.True(CadLayerEditor.Add(document, "Steel").Succeeded);
            Assert.True(CadLayerEditor.SetColor(document, "Steel", 5).Succeeded);
            CadCommandSession session = Session(document, AutoCad(Record(TempDrawing(), "", 100, 200)));

            Run(session, "PASTECLIP", P(0, 0));

            Assert.Equal(5, document.Database.LayerTable["Steel"].Color.ColorIndex);
            Assert.Equal("Steel", Assert.Single(All<DxfLine>(document.ModelSpace)).Layer);
        }

        [Fact]
        public void PasteClip_ScalesByTheUnitsOfTheTemporaryDrawing_AsPasteClipDoesForItsOwnObjects()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(
                document,
                AutoCad(Record(TempDrawing(units: DxfUnits.Inches), "", 100, 200))
            );

            Run(session, "PASTECLIP", P(0, 0));

            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Near(new GeoPoint3(0, 0, 0), line.StartPoint, 1E-6);
            Near(new GeoPoint3(200 * 25.4, 0, 0), line.EndPoint, 1E-6);
        }

        [Fact]
        public void PasteOrig_PutsTheObjectsWhereTheyWere()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document, AutoCad(Record(TempDrawing(), "", 100, 200)));

            Run(session, "PASTEORIG");

            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Near(new GeoPoint3(100, 200, 0), line.StartPoint);
            Near(new GeoPoint3(300, 200, 0), line.EndPoint);
            Near(new GeoPoint3(150, 250, 0), Assert.Single(All<DxfCircle>(document.ModelSpace)).Center);
            Assert.DoesNotContain(session.History, l =>
                l.StartsWith("PASTEORIG pastes objects copied from another", StringComparison.Ordinal)
            );
        }

        [Fact]
        public void PasteBlock_MakesOneBlockNamedLikeAutoCads_InsertedAtThePointPicked()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document, AutoCad(Record(TempDrawing(), "", 100, 200)));

            Run(session, "PASTEBLOCK", P(1000, 500));

            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Matches(new Regex(@"^A\$C[0-9A-F]{8}$"), insert.BlockTableRecord.Name);
            Near(new GeoPoint3(1000, 500, 0), insert.Position);
            Assert.Empty(All<DxfLine>(document.ModelSpace));
            DxfBlockTableRecord block = document.Database.BlockTable[insert.BlockTableRecord.Name];
            Assert.Equal(2, block.Count());
            Assert.Equal("PASTEBLOCK", document.NextUndo.Name);
        }

        [Theory]
        [InlineData("PASTECLIP")]
        [InlineData("PASTEBLOCK")]
        [InlineData("PASTEORIG")]
        public void AMissingTemporaryDrawing_IsToldAtTheCommandLine_AndNothingIsPasted(string command)
        {
            string gone = Path.Combine(_folder, "A$CGONE.DWG");
            CadDocument document = Blank();
            CadCommandSession session = Session(document, AutoCad(Record(gone, "", 0, 0)));

            Run(session, command);

            Assert.Contains(session.History, l => l.Contains("is gone: copy the objects in AutoCAD again."));
            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
        }

        /// <summary>A PNG of 40 by 30 pixels, which a frame sizes at 96 dots an inch.</summary>
        private static byte[] Png()
        {
            using (var bitmap = new SKBitmap(new SKImageInfo(40, 30, SKColorType.Rgba8888, SKAlphaType.Unpremul)))
            {
                bitmap.Erase(SKColors.Red);

                using (SKData data = bitmap.Encode(SKEncodedImageFormat.Png, 100))
                {
                    return data.ToArray();
                }
            }
        }

        private string UnreadableDrawing()
        {
            string path = Path.Combine(_folder, "A$CBAD2.DWG");
            File.WriteAllBytes(path, new byte[] { 0x41, 0x43, 0x31, 0x30, 0x33, 0x32, 1, 2, 3 });
            return path;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PasteClip_WithTheDrawingGone_SaysSoAndPastesTheWordsBesideItAsAnMText(bool unreadable)
        {
            string temp = unreadable ? UnreadableDrawing() : Path.Combine(_folder, "A$CGONE.DWG");
            CadDocument document = Blank();
            CadCommandSession session = Session(
                document,
                new CadClipboardData(null, "NOTE", picture: Png(), autoCad: Record(temp, "", 0, 0))
            );

            Run(session, "PASTECLIP", P(10, 20));

            Assert.Contains(session.History, l =>
                l.StartsWith("The drawing AutoCAD copied the objects to", StringComparison.Ordinal)
            );
            DxfMText mtext = Assert.Single(All<DxfMText>(document.ModelSpace));
            Assert.Contains("NOTE", mtext.Contents);
            Assert.Empty(All<DxfOle2Frame>(document.ModelSpace));
            Assert.Empty(All<DxfLine>(document.ModelSpace));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PasteClip_WithTheDrawingGoneAndNoWords_SaysSoAndPastesThePictureAsAnOleObject(bool unreadable)
        {
            string temp = unreadable ? UnreadableDrawing() : Path.Combine(_folder, "A$CGONE.DWG");
            CadDocument document = Blank();
            CadCommandSession session = Session(
                document,
                new CadClipboardData(null, null, picture: Png(), autoCad: Record(temp, "", 0, 0))
            );

            Run(session, "PASTECLIP");

            Assert.Contains(session.History, l =>
                l.StartsWith("The drawing AutoCAD copied the objects to", StringComparison.Ordinal)
            );
            Assert.Single(All<DxfOle2Frame>(document.ModelSpace));
            Assert.Empty(All<DxfMText>(document.ModelSpace));
        }

        [Theory]
        [InlineData("PASTEBLOCK")]
        [InlineData("PASTEORIG")]
        public void PasteBlockAndPasteOrig_WithTheDrawingGone_OnlySayIt_EvenWithWordsAndAPictureBesideIt(string command)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(
                document,
                new CadClipboardData(
                    null,
                    "NOTE",
                    picture: Png(),
                    autoCad: Record(Path.Combine(_folder, "A$CGONE.DWG"), "", 0, 0)
                )
            );

            Run(session, command, P(1, 1));

            Assert.Contains(session.History, l => l.Contains("is gone: copy the objects in AutoCAD again."));
            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfMText>(document.ModelSpace));
            Assert.Empty(All<DxfOle2Frame>(document.ModelSpace));
            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
        }

        [Fact]
        public void PasteClip_WithTheDrawingThere_PastesItsObjects_NotTheWordsOrPictureBesideThem()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(
                document,
                new CadClipboardData(null, "NOTE", picture: Png(), autoCad: Record(TempDrawing(), "", 100, 200))
            );

            Run(session, "PASTECLIP", P(0, 0));

            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Empty(All<DxfMText>(document.ModelSpace));
            Assert.Empty(All<DxfOle2Frame>(document.ModelSpace));
        }

        [Fact]
        public void AnUnreadableTemporaryDrawing_IsToldAtTheCommandLine_AndNothingIsPasted()
        {
            string path = Path.Combine(_folder, "A$CBAD.DWG");
            File.WriteAllBytes(path, new byte[] { 0x41, 0x43, 0x31, 0x30, 0x33, 0x32, 1, 2, 3 });
            CadDocument document = Blank();
            CadCommandSession session = Session(document, AutoCad(Record(path, "", 0, 0)));

            Run(session, "PASTECLIP");

            Assert.Contains(session.History, l =>
                l.StartsWith("The drawing AutoCAD copied the objects to could not be read", StringComparison.Ordinal)
            );
            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfLine>(document.ModelSpace));
        }

        [Fact]
        public void ARecordThatIsNotAutoCads_IsToldAtTheCommandLine()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document, AutoCad(new byte[] { 1, 2, 3 }));

            Run(session, "PASTECLIP");

            Assert.Contains(session.History, l =>
                l.StartsWith("The objects AutoCAD put on the Clipboard could not be read", StringComparison.Ordinal)
            );
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void AutoCadObjects_AreNeverTakenAsCopiedFromThisDrawing_SoPasteOrigIsNotGreyed()
        {
            CadDocument document = Blank();
            var clipboard = new CadMemoryClipboard();
            clipboard.SetData(AutoCad(Record(TempDrawing(), "", 100, 200)));

            Assert.False(CadCommands.CameFrom(clipboard, document));
        }

        [Fact]
        public void TheObjectsAppOwnFormatWins_WhenItIsOnTheClipboardToo()
        {
            // The clipboard data the Windows adapter reads holds the app's objects: AutoCad is only filled when it holds none.
            var clipboard = new CadMemoryClipboard();
            CadClipboardData own = CopyOf(Plan());
            CadDocument target = Blank();
            CadCommandSession session = EditingDrawings.Session(target);
            clipboard.SetData(
                new CadClipboardData(
                    own.Drawing,
                    null,
                    own.Source,
                    own.SourceName,
                    own.SpaceName,
                    own.Count,
                    autoCad: Record(TempDrawing(), "", 100, 200)
                )
            );
            session.Clipboard = clipboard;

            Run(session, "PASTECLIP", P(0, 0));

            Assert.Single(All<DxfLine>(target.ModelSpace));
            Assert.DoesNotContain(All<DxfCircle>(target.ModelSpace), c => Math.Abs(c.Radius - 20) < 1E-9);
        }

        /// <summary>
        /// AutoCAD's temporary drawing holds its objects to the UCS they were copied in, as WBLOCK writes them (its header's UCS
        /// the world's), and its INSERT of one turns with the current UCS.
        /// </summary>
        [Theory]
        [InlineData("PASTECLIP")]
        [InlineData("PASTEBLOCK")]
        public void WhatAutoCadCopied_TurnsWithTheUcsItIsPastedIn(string command)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document, AutoCad(Record(TempDrawing(), "", 100, 200)));
            Run(session, "UCS", "Z", "90");

            Run(session, command, "0,0");

            if (command == "PASTEBLOCK")
            {
                Assert.Equal(Math.PI / 2.0, All<DxfBlockReference>(document.ModelSpace).Single().Rotation, 9);
                return;
            }

            DxfLine line = All<DxfLine>(document.ModelSpace).Single();
            Near(new GeoPoint3(0, 0, 0), line.StartPoint);
            Near(new GeoPoint3(0, 200, 0), line.EndPoint);
        }

        private static CadClipboardData CopyOf(CadDocument document) =>
            CadCommands.CopyToClipboard(document, new[] { "A1" }, null);

        private static void Near(GeoPoint3 expected, GeoPoint3 actual, double tolerance = 1E-9) =>
            EditingDrawings.Near(expected, actual, tolerance);
    }
}
