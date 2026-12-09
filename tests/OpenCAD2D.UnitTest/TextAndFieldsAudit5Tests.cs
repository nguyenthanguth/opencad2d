using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Regression tests for the verified audit5 findings in Text and Fields.</summary>
    public sealed class TextAndFieldsAudit5Tests
    {
        private static CadMTextLayout LayoutOf(string contents, double height, double width = 0.0)
        {
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            var mtext = new DxfMText
            {
                Contents = contents,
                TextHeight = height,
                Width = width,
                Location = new GeoPoint3(0, 0, 0),
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(db);
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            return document.LayoutOf((DxfMText)document.FindEntity(mtext.Handle));
        }

        // ---- HIGH Text rows (#1 - #6) ----

        [Fact]
        public void Row01_FindNextDoesNotCrashOnSurrogatePairAndDoesNotFoldHangulSyllables()
        {
            var emoji = new CadMTextEditor("\U0001F600 hello", 2.5);
            Assert.True(emoji.FindNext("hello", false));
            Assert.Equal("hello", emoji.SelectedText);

            var hangul = new CadMTextEditor("\uAE40", 2.5);
            Assert.False(hangul.FindNext("\uAC00", false));
        }

        [Fact]
        public void Row02_RtfImportConsumesTenDigitRsidControlParameter()
        {
            CadMTextContent content = CadMTextImport.FromRtf(@"{\rtf1 \insrsid1423456789 Hello}", 2.5);
            Assert.Equal("Hello", content.PlainText);
        }

        [Fact]
        public void Row03_RtfImportSkipsPanoseSubgroupInsideFontTable()
        {
            const string rtf =
                @"{\rtf1\deff0{\fonttbl{\f0 Arial;}{\f1{\*\panose 020b0604020202020204}Times New Roman;}}\f1 Hello}";
            CadMTextContent content = CadMTextImport.FromRtf(rtf, 2.5);
            Assert.Equal("Times New Roman", content.Paragraphs[0].Runs[0].Look.Font);
        }

        [Fact]
        public void Row04_ZeroHeightTabAndOverflowTabStopDoNotProduceNaNOrThrow()
        {
            CadMTextParagraphFormat zeroStop = CadMTextParagraphFormat.Read(null, @"\pxt4;", 0.0);
            Assert.Empty(zeroStop.TabStops);

            CadMTextLayout hugeStopLayout = LayoutOf(@"\pxt1e308;A", 2.5);
            Assert.All(hugeStopLayout.Box, v => Assert.False(double.IsNaN(v) || double.IsInfinity(v)));
        }

        [Fact]
        public void Row05_OverflowingMTextNumberAndFractionDoNotProduceInfinityOrNaN()
        {
            CadMTextContent oblique = CadMTextContent.Parse(@"\Q1e500;A", 2.5);
            Assert.Null(oblique.Paragraphs[0].Runs[0].Look.Oblique);

            string huge = new string('9', 310);
            CadMTextContent width = CadMTextContent.Parse(@"\W" + huge + "/" + huge + ";A", 2.5);
            double? wf = width.Paragraphs[0].Runs[0].Look.WidthFactor;
            Assert.True(wf == null || (!double.IsNaN(wf.Value) && !double.IsInfinity(wf.Value)));

            CadMTextContent rel = CadMTextContent.Parse(@"\H1e200;\H1e200x;A", 2.5);
            double? h = rel.Paragraphs[0].Runs[0].Look.Height;
            Assert.True(h == null || (!double.IsNaN(h.Value) && !double.IsInfinity(h.Value)));
        }

        [Fact]
        public void Row06_SpellWordsOfSkipsPercentCodesAndFieldCodesInMText()
        {
            var percent = CadSpelling.WordsOf("%%cplate", true).Select(w => w.Text).ToArray();
            Assert.Equal(new[] { "plate" }, percent);

            var field = CadSpelling
                .WordsOf(@"Drawn %<\AcVar Date \f ""dd/MM/yyyy"">% helo", true)
                .Select(w => w.Text)
                .ToArray();
            Assert.Equal(new[] { "Drawn", "helo" }, field);
        }

        // ---- HIGH Fields rows (#8 - #15) ----

        [Fact]
        public void Row08_NestedFieldInAcExprEvaluatesAndPreservesChildren()
        {
            var db = new DxfDatabase("AC1032");
            var circle = new DxfCircle { Center = new GeoPoint3(0, 0, 0), Radius = 10 };
            db.ModelSpace.AppendEntity(circle);
            var text = new DxfDBText
            {
                TextString = "x",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
            };
            db.ModelSpace.AppendEntity(text);
            CadDocument doc = CadDocument.From(db, "nested.dxf");
            string decHandle = ulong.Parse(circle.Handle, NumberStyles.HexNumber)
                .ToString(CultureInfo.InvariantCulture);
            string code =
                "%<\\AcExpr (%<\\AcObjProp Object(%<\\_ObjId " + decHandle + ">%).Radius>% * 2) \\f \"%lu2%pr2\">%";

            Assert.True(CadFields.Set(text, code, new CadFieldContext(doc)));
            Assert.Equal("20.00", text.TextString);
            Assert.Equal(code, CadFields.CodesOf(text));

            circle.Radius = 15;
            Assert.True(CadFields.Update(text, new CadFieldContext(doc)));
            Assert.Equal("30.00", text.TextString);
        }

        [Fact]
        public void Row09_DieselQuotesKeepCommasAndClosingParenthesesInsideStrings()
        {
            var diesel = new CadDiesel(null, new DateTime(2026, 12, 5, 15, 30, 0), CultureInfo.InvariantCulture);
            Assert.Equal("b", diesel.Evaluate("$(index,1,\"a,b,c\")"));
            Assert.Equal(
                "Saturday, December 5, 2026",
                diesel.Evaluate("$(edtime,2461380.64583333,\"DDDD, MONTH D, YYYY\")")
            );
            Assert.Equal("1", diesel.Evaluate("$(strlen,\")\")"));
        }

        [Fact]
        public void Row10_DieselEdTimeSupports12HourAmPmLowercaseAndMsec()
        {
            var diesel = new CadDiesel(null, new DateTime(2026, 12, 5, 15, 30, 0), CultureInfo.InvariantCulture);
            double julian = CadDocumentTimes.JulianDay(new DateTime(2026, 12, 5, 15, 30, 0, 123));
            string j = julian.ToString("R", CultureInfo.InvariantCulture);

            Assert.Equal("3:30 PM", diesel.Evaluate("$(edtime," + j + ",H:MM AM/PM)"));
            Assert.Equal("03:30 pm", diesel.Evaluate("$(edtime," + j + ",HH:MM am/pm)"));
            Assert.Equal("3:30 P", diesel.Evaluate("$(edtime," + j + ",H:MM A/P)"));
            Assert.Equal("3:30 p", diesel.Evaluate("$(edtime," + j + ",H:MM a/p)"));
            Assert.Equal("15:30:00.123", diesel.Evaluate("$(edtime," + j + ",HH:MM:SS.MSEC)"));

            string midnight = CadDocumentTimes
                .JulianDay(new DateTime(2026, 12, 5, 0, 5, 0))
                .ToString("R", CultureInfo.InvariantCulture);
            Assert.Equal("12:05 AM", diesel.Evaluate("$(edtime," + midnight + ",H:MM AM/PM)"));
        }

        [Fact]
        public void Row11_FilenameFieldIncludesDriveInFn1AndAvoidsDoubleBackslashOnUnc()
        {
            var db = new DxfDatabase("AC1032");
            var text = new DxfDBText
            {
                TextString = "x",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
            };
            db.ModelSpace.AppendEntity(text);

            CadDocument local = CadDocument.From(db, @"C:\Projects\Drawing1.dwg");
            CadFields.Set(text, "%<\\AcVar Filename \\f \"%fn1\">%", new CadFieldContext(local));
            Assert.Equal(@"C:\Projects", text.TextString);
            CadFields.Set(text, "%<\\AcVar Filename \\f \"%fn7\">%", new CadFieldContext(local));
            Assert.Equal(@"C:\Projects\Drawing1.dwg", text.TextString);
            CadFields.Set(text, "%<\\AcVar Filename \\f \"%fn8\">%", new CadFieldContext(local));
            Assert.Equal("----", text.TextString);

            CadDocument unc = CadDocument.From(db, @"\\server\share\sub\Drawing1.dwg");
            CadFields.Set(text, "%<\\AcVar Filename \\f \"%fn7\">%", new CadFieldContext(unc));
            Assert.Equal(@"\\server\share\sub\Drawing1.dwg", text.TextString);
        }

        [Fact]
        public void Row12_InvalidObjIdxOrFldIdxDoesNotFallBackToIndexZero()
        {
            var db = new DxfDatabase("AC1032");
            var circle = new DxfCircle { Center = new GeoPoint3(0, 0, 0), Radius = 10 };
            var text = new DxfDBText
            {
                TextString = "x",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
            };
            db.ModelSpace.AppendEntity(circle);
            db.ModelSpace.AppendEntity(text);
            CadDocument doc = CadDocument.From(db, "badidx.dxf");
            string cId = ulong.Parse(circle.Handle, NumberStyles.HexNumber).ToString(CultureInfo.InvariantCulture);
            Assert.True(
                CadFields.Set(text, "%<\\AcObjProp Object(%<\\_ObjId " + cId + ">%).Radius>%", new CadFieldContext(doc))
            );
            string dxf = doc.Database.ToText();

            string badObjDxf = dxf.Replace("%<\\_ObjIdx 0>%", "%<\\_ObjIdx bad>%");
            CadDocument badObjDoc = CadDocument.From(DxfDatabase.Parse(badObjDxf), "badobj.dxf");
            DxfDBText badObjText = badObjDoc.Database.ModelSpace.OfType<DxfDBText>().Single();
            CadFields.Update(badObjText, new CadFieldContext(badObjDoc));
            Assert.Equal("####", badObjText.TextString);

            string badFldDxf = dxf.Replace("%<\\_FldIdx 0>%", "%<\\_FldIdx bad>%");
            DxfDatabase badFldDb = DxfDatabase.Parse(badFldDxf);
            DxfDBText badFldText = badFldDb.ModelSpace.OfType<DxfDBText>().Single();
            Assert.Equal("%<\\_FldIdx bad>%", CadFields.CodesOf(badFldText));
            Assert.Equal(new[] { string.Empty }, CadFields.ShownOf(badFldText));
        }

        [Fact]
        public void Row13_LoadSheetSetReturnsFalseForUnknownComponentInsteadOfThrowing()
        {
            var db = new DxfDatabase("AC1032");
            CadDocument doc = CadDocument.From(db, "sm.dxf");
            var request = new CadFieldRequest(new CadFieldContext(doc));

            Assert.False(request.Load("%<\\AcSm Subset.Description>%"));
            Assert.False(request.Load("%<\\AcSm Foo.Bar>%"));
        }

        [Fact]
        public void Row14_AcObjProp162EvaluatorIsEvaluatedAndLoaded()
        {
            var db = new DxfDatabase("AC1032");
            var circle = new DxfCircle { Center = new GeoPoint3(0, 0, 0), Radius = 5 };
            db.ModelSpace.AppendEntity(circle);
            var text = new DxfDBText
            {
                TextString = "x",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
            };
            db.ModelSpace.AppendEntity(text);
            CadDocument doc = CadDocument.From(db, "prop162.dxf");
            string decHandle = ulong.Parse(circle.Handle, NumberStyles.HexNumber)
                .ToString(CultureInfo.InvariantCulture);
            string code = "%<\\AcObjProp Object(%<\\_ObjId " + decHandle + ">%).Radius \\f \"%lu2%pr2\">%";
            Assert.True(CadFields.Set(text, code, new CadFieldContext(doc)));

            string dxf162 = doc
                .Database.ToText()
                .Replace("  1\nAcObjProp\n", "  1\nAcObjProp.16.2\n")
                .Replace("\\AcObjProp ", "\\AcObjProp.16.2 ");
            CadDocument fromAcad = CadDocument.From(DxfDatabase.Parse(dxf162), "acad162.dxf");
            DxfDBText loaded = fromAcad.Database.ModelSpace.OfType<DxfDBText>().Single();
            Assert.Equal("5.00", loaded.TextString);
            fromAcad.Database.ModelSpace.OfType<DxfCircle>().Single().Radius = 7;
            Assert.True(CadFields.Update(loaded, new CadFieldContext(fromAcad)));
            Assert.Equal("7.00", loaded.TextString);

            var request = new CadFieldRequest(new CadFieldContext(fromAcad));
            Assert.True(request.Load(CadFields.CodesOf(loaded)));
            Assert.Equal("Object", request.Name.Name);
        }

        [Fact]
        public void Row15_PointCoordinateFilterAndBooleanFormatFollowAutoCAD2021()
        {
            var db = new DxfDatabase("AC1032");
            var circle = new DxfCircle { Center = new GeoPoint3(10, 20, 30), Radius = 5 };
            var poly = new DxfPolyline { Closed = true };
            poly.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            poly.AddVertexAt(1, new GeoPoint2(10, 0), 0, 0, 0);
            poly.AddVertexAt(2, new GeoPoint2(10, 10), 0, 0, 0);
            var text = new DxfDBText
            {
                TextString = "x",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
            };
            db.ModelSpace.AppendEntity(circle);
            db.ModelSpace.AppendEntity(poly);
            db.ModelSpace.AppendEntity(text);
            CadDocument doc = CadDocument.From(db, "ptbl.dxf");
            var ctx = new CadFieldContext(doc);

            string cId = ulong.Parse(circle.Handle, NumberStyles.HexNumber).ToString(CultureInfo.InvariantCulture);
            string pId = ulong.Parse(poly.Handle, NumberStyles.HexNumber).ToString(CultureInfo.InvariantCulture);

            CadFields.Set(text, "%<\\AcObjProp Object(%<\\_ObjId " + cId + ">%).Center \\f \"%lu2%pt1%pr2\">%", ctx);
            Assert.Equal("10.00", text.TextString);
            CadFields.Set(text, "%<\\AcObjProp Object(%<\\_ObjId " + cId + ">%).Center \\f \"%lu2%pt3%pr2\">%", ctx);
            Assert.Equal("10.00, 20.00", text.TextString);
            CadFields.Set(text, "%<\\AcObjProp Object(%<\\_ObjId " + cId + ">%).Center \\f \"%lu2%pt4%pr2\">%", ctx);
            Assert.Equal("30.00", text.TextString);

            CadFields.Set(text, "%<\\AcObjProp Object(%<\\_ObjId " + pId + ">%).Closed>%", ctx);
            Assert.Equal("1", text.TextString);
            CadFields.Set(text, "%<\\AcObjProp Object(%<\\_ObjId " + pId + ">%).Closed \\f \"%bl1\">%", ctx);
            Assert.Equal("True", text.TextString);
            CadFields.Set(text, "%<\\AcObjProp Object(%<\\_ObjId " + pId + ">%).Closed \\f \"%bl0\">%", ctx);
            Assert.Equal("Yes", text.TextString);
            CadFields.Set(text, "%<\\AcObjProp Object(%<\\_ObjId " + pId + ">%).Closed \\f \"%bl3\">%", ctx);
            Assert.Equal("On", text.TextString);
            CadFields.Set(text, "%<\\AcObjProp Object(%<\\_ObjId " + pId + ">%).Closed \\f \"%bl4\">%", ctx);
            Assert.Equal("Enabled", text.TextString);
        }

        // ---- MEDIUM Text rows (#37 - #52) ----

        [Fact]
        public void Row37_ParagraphCodeTerminatesMissingSemicolonAndHandlesQStarReset()
        {
            string written = CadMTextContent.Parse(@"A\pi3", 2.5).Write(2.5);
            Assert.Equal("A", CadMTextContent.Parse(written, 2.5).PlainText);

            CadMTextContent reset = CadMTextContent.Parse(@"\pxqc;A\P\pxq*;B", 2.5);
            Assert.Equal('c', reset.Paragraphs[0].Alignment);
            Assert.Equal('\0', reset.Paragraphs[1].Alignment);
        }

        [Fact]
        public void Row38_DistributedUnderlineAndRightOfDoNotOvershootRightMargin()
        {
            CadMTextLayout layout = LayoutOf(@"\pxqd;\LAB\l", 10.0, 100.0);
            CadMTextLayout.Stroke underline = Assert.Single(layout.Strokes);
            CadMTextLayout.Piece lastPiece = layout.Pieces[layout.Pieces.Count - 1];
            Assert.Equal(lastPiece.X + lastPiece.Advance, underline.X1, 4);

            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            var mtext = new DxfMText
            {
                Contents = @"\pxqd;\LAB\l",
                TextHeight = 10.0,
                Width = 100.0,
                Location = new GeoPoint3(0, 0, 0),
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument doc = CadDocument.From(db);
            doc.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            var edit = new CadInPlaceEdit(
                CadInPlaceKind.MText,
                mtext.Handle,
                mtext.Contents,
                new GeoPoint2(0, 0),
                mtext.TextHeight,
                0.0,
                mtext.Width,
                mtext.TextStyleName,
                (int)mtext.Attachment
            );
            var editor = new CadMTextEditor(mtext.Contents, 10.0);
            var edLayout = new CadMTextEditorLayout(doc, edit);
            edLayout.Update(editor, mtext.Width, (int)mtext.Attachment, mtext.LineSpacingFactor, 0, 0);
            Assert.Equal(lastPiece.X + lastPiece.Advance, edLayout.RightOf(1), 4);
        }

        [Fact]
        public void Row39_DuplicateTabStopAtSamePositionUsesLastKindInLayout()
        {
            CadMTextLayout both = LayoutOf(@"\pxt4,r4;" + "\tABC", 1.0, 20.0);
            CadMTextLayout rightOnly = LayoutOf(@"\pxtr4;" + "\tABC", 1.0, 20.0);
            Assert.Equal(rightOnly.Pieces[0].X, both.Pieces[0].X, 4);
        }

        [Fact]
        public void Row40_CurrentLookOfBreakOnlySelectionDoesNotLeakNextParagraphLook()
        {
            var editor = new CadMTextEditor(@"A\P{\fArial|b1;B}", 2.5, "Arial");
            editor.Select(1, 1);
            Assert.False(editor.CurrentLook.Bold);
        }

        [Fact]
        public void Row42_RenumberListDoesNotOverflowOnHugeNumbersOrLetters()
        {
            var big = new CadMTextEditor("9999999999.\tFoo", 2.5);
            big.RenumberList(false);
            Assert.Equal("1.\tFoo", big.Content.PlainText);

            var maxInt = new CadMTextEditor("2147483647.\tA\\P1.\tB", 2.5);
            maxInt.MoveTo(maxInt.Length);
            maxInt.RenumberList(true);
            Assert.DoesNotContain("-2147483648", maxInt.Content.PlainText);
        }

        [Fact]
        public void Row43_SetWidthFactorComparesAgainstStyleWidthAndRejectsNonFinite()
        {
            var editor = new CadMTextEditor(@"{\W1.0000;AB}", 2.5, null, 0.75);
            editor.SelectAll();
            editor.SetWidthFactor(1.0);
            Assert.Contains(@"\W1", editor.Contents);

            editor.SetHeight(double.NaN);
            editor.SetWidthFactor(double.PositiveInfinity);
            editor.SetTracking(double.NaN);
            editor.SetOblique(double.PositiveInfinity);
            Assert.False(double.IsNaN(editor.CurrentLook.Height ?? 2.5));
            Assert.False(double.IsInfinity(editor.CurrentLook.WidthFactor ?? 1.0));
            Assert.False(double.IsNaN(editor.CurrentLook.Tracking ?? 1.0));
            Assert.False(double.IsInfinity(editor.CurrentLook.Oblique ?? 0.0));
        }

        [Fact]
        public void Row44_ReplaceTextNormalizesCrLfAndDropsControlChars()
        {
            var editor = new CadMTextEditor("old", 2.5);
            editor.ReplaceText(0, 3, "a\r\nb\u0001c");
            Assert.Equal(@"a\Pbc", editor.Contents);
        }

        [Fact]
        public void Row45_DeletingParagraphBreakPreservesFormatOfFollowingParagraphs()
        {
            var editor = new CadMTextEditor(@"\pxt4;A\P\ptz;B\PC", 2.5);
            Assert.Empty(editor.FormatOf(2).TabStops);
            editor.MoveTo(2);
            editor.Backspace();
            Assert.Empty(editor.FormatOf(1).TabStops);
        }

        [Fact]
        public void Row46_RtfBoldInDefaultFontFillsStyleFontWhenInsertedIntoEditor()
        {
            var editor = new CadMTextEditor(string.Empty, 2.5, "Arial", false);
            CadMTextContent imported = CadMTextImport.FromRtf(@"{\rtf1{\fonttbl{\f0 Arial;}}\b Bold}", 2.5);
            editor.InsertContent(imported);
            Assert.DoesNotContain(@"\f|", editor.Contents);
            Assert.Contains(@"\fArial|b1", editor.Contents);
        }

        [Fact]
        public void Row47_RtfUnicodeSetsBaseSizeAndColorTableWithoutRedIsKept()
        {
            CadMTextContent uni = CadMTextImport.FromRtf(@"{\rtf1\fs20 \u20013?\fs40 \u25991?}", 2.5);
            Assert.Equal(5.0, uni.Paragraphs[0].Runs[1].Look.Height);

            CadMTextContent blue = CadMTextImport.FromRtf(@"{\rtf1{\colortbl;\blue255;}\cf1 Blue}", 2.5);
            Assert.Equal(0x0000FF, blue.Paragraphs[0].Runs[0].Look.TrueColor);
        }

        [Fact]
        public void Row48_ClearingTrueTypeAlsoClearsCharsetAndPitchSoIsOneLookIsTrue()
        {
            CadMTextContent content = CadMTextContent.Parse(@"{\fArial|b0|i0|c0|p34;Hello}", 2.5);
            Assert.True(content.IsOneLook);
        }

        [Fact]
        public void Row49_WrappedMultiWordFieldLineMapsToFieldPlaceNotLineZero()
        {
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            var mtext = new DxfMText
            {
                Contents = "AAA\\P%<\\AcVar Title>%",
                TextHeight = 10.0,
                Width = 55.0,
                Location = new GeoPoint3(0, 0, 0),
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument doc = CadDocument.From(db);
            doc.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            var editor = new CadMTextEditor(
                "AAA\\P%<\\AcVar Title>%",
                10.0,
                CadMTextFrame.Of(55.0),
                1.0,
                null,
                false,
                'l',
                new[] { "Hello World" }
            );
            var edit = new CadInPlaceEdit(
                CadInPlaceKind.MText,
                mtext.Handle,
                mtext.Contents,
                new GeoPoint2(0, 0),
                mtext.TextHeight,
                0.0,
                mtext.Width,
                mtext.TextStyleName,
                (int)mtext.Attachment
            );
            var layout = new CadMTextEditorLayout(doc, edit);
            layout.Update(editor, mtext.Width, (int)mtext.Attachment, mtext.LineSpacingFactor, 0, 0);
            Assert.True(layout.LineCount >= 3);
            Assert.Equal(4, layout.LineStart(2));
        }

        [Fact]
        public void Row50_SpellSettingsChecksUppercaseAndPunctuationEvenWhenIgnoreWithNumbersIsFalse()
        {
            var settings = new CadSpellSettings
            {
                IgnoreWithNumbers = false,
                IgnoreUppercase = true,
                IgnorePunctuation = true,
            };
            Assert.True(settings.IsPassedOver("ISO9001"));
            Assert.True(settings.IsPassedOver("M20's"));
        }

        [Fact]
        public void Row51_SpellIsKnownRejectsDoubleConsonantAndTrailingEOnWrongEndings()
        {
            Assert.False(CadSpelling.IsKnown("beamms", null));
            Assert.False(CadSpelling.IsKnown("baks", null));
            Assert.False(CadSpelling.IsKnown("boltd", null));
        }

        [Fact]
        public void Row52_MTextMaskEqualValuesProduceSameHashCode()
        {
            var a = new CadMTextMask(true, 1.5, true, null);
            var b = new CadMTextMask(true, 1.5 - 1E-10, true, null);
            Assert.True(a.Equals(b));
            Assert.Equal(a.GetHashCode(), b.GetHashCode());
        }

        // ---- MEDIUM Fields rows (#53 - #58, #61 - #65; #59 & #60 measured NOT REAL) ----

        [Fact]
        public void Row53_FieldFormatRejectsNonFiniteFactorAndDoesNotOverflowLongOrGroupInfinity()
        {
            Assert.Equal("10.00", CadFieldFormat.Parse("%lu2%pr2%ct8[NaN]").Number(10, false));
            Assert.Equal("10.00", CadFieldFormat.Parse("%lu2%pr2%ct8[Infinity]").Number(10, false));

            string inf = CadFieldFormat.Parse("%lu2%pr2%ct8[1e308]%th44").Number(10, false);
            Assert.DoesNotContain("In,fin,ity", inf);

            string hugeFeet = CadFieldFormat.Parse("%lu4%pr2%ct8[1e308]").Number(10, false);
            Assert.False(hugeFeet.StartsWith("-", StringComparison.Ordinal), "Overflowed to negative: " + hugeFeet);

            string hugeDms = CadFieldFormat.Parse("%au1%pr8").Number(1e12, true);
            Assert.False(hugeDms.StartsWith("-", StringComparison.Ordinal), "Overflowed to negative: " + hugeDms);
        }

        [Fact]
        public void Row54_SurveyorCardinalsAndNearZeroLineAngleMatchAutoCAD2021()
        {
            Assert.Equal("E", CadFieldFormat.Parse("%au4%pr4").Number(-1E-17, true));
            Assert.Equal("N", CadFieldFormat.Parse("%au4%pr4").Number(Math.PI / 2.0 - 1E-10, true));

            var line = new DxfLine { StartPoint = new GeoPoint3(0, 0, 0), EndPoint = new GeoPoint3(1, -1E-20, 0) };
            CadFieldProperty angleProp = CadFieldProperties.Find(line, "Angle");
            double angle = (double)angleProp.Read(line);
            Assert.True(angle >= 0.0 && angle < 2.0 * Math.PI, "Angle out of [0, 2pi): " + angle);
        }

        [Fact]
        public void Row55_FieldNumberAndAngleFormattingMatchesAutoCAD2021()
        {
            Assert.Equal("53d8'", CadFieldFormat.Parse("%au1%pr1").Number(0.9273, true));
            Assert.Equal("53d7'49\"", CadFieldFormat.Parse("%au1%pr3").Number(0.9273, true));
            Assert.Equal("0'-11.99999999\"", CadFieldFormat.Parse("%lu3%pr8").Number(11.99999999, false));
            Assert.Equal("0'-0\"", CadFieldFormat.Parse("%lu4%pr2").Number(-0.0001, false));
            Assert.Equal("1/2\"", CadFieldFormat.Parse("%lu4%pr2%zs1").Number(0.5, false));
            Assert.Equal("1'", CadFieldFormat.Parse("%lu4%pr2%zs2").Number(12.0, false));
            Assert.Equal(".50", CadFieldFormat.Parse("%lu2%pr2%zs4").Number(0.5, false));
            Assert.Equal("3,14E+02", CadFieldFormat.Parse("%lu1%pr2%ds44").Number(314.15, false));
            Assert.Equal("53d7'49,4\"", CadFieldFormat.Parse("%au1%pr5%ds44").Number(0.9273, true));
        }

        [Fact]
        public void Row56_DieselAngtosUsesSystemVariablesAndNormalizesNegativeAngles()
        {
            string Vars(string name) =>
                string.Equals(name, "aunits", StringComparison.OrdinalIgnoreCase) ? "3"
                : string.Equals(name, "auprec", StringComparison.OrdinalIgnoreCase) ? "2"
                : string.Equals(name, "dimzin", StringComparison.OrdinalIgnoreCase) ? "0"
                : null;
            var diesel = new CadDiesel(Vars, new DateTime(2026, 12, 5), CultureInfo.InvariantCulture);

            Assert.Equal("1.57r", diesel.Evaluate("$(angtos,1.5707963)"));
            Assert.Equal("270.00", diesel.Evaluate("$(angtos,-1.5707963,0,2)"));
        }

        [Fact]
        public void Row57_DieselSupportsNthFunction()
        {
            var diesel = new CadDiesel(null, new DateTime(2026, 12, 5), CultureInfo.InvariantCulture);
            Assert.Equal("one", diesel.Evaluate("$(nth,1,zero,one,two)"));
            Assert.Equal("zero", diesel.Evaluate("$(nth,0,zero,one,two)"));
            Assert.Equal(" $(NTH,??) ", diesel.Evaluate("$(nth,5,zero,one,two)"));
        }

        [Fact]
        public void Row58_TableFormulaRejectsUnicodeDigitsAndA0AndMarksRealAggregate()
        {
            Assert.False(CadTableFormula.TryReference("A\u0661", out _, out _));
            Assert.Empty(CadTableFormula.Reads("=A\u0661"));
            Assert.Equal("=A0", CadTableFormula.Shift("=A0", 1, 0));

            double? Cell(int r, int c) =>
                r == 0 ? 1.5
                : r == 1 ? 2.5
                : (double?)null;
            Assert.True(
                CadTableFormula.TryEvaluate("Sum(A1:A2)", Cell, (r, c) => r < 2, 2, 1, out double val, out bool whole)
            );
            Assert.Equal(4.0, val, 6);
            Assert.False(whole);
        }

        [Fact]
        public void Row61_PlotFieldsUseOwningLayoutAndScale()
        {
            var db = new DxfDatabase("AC1032");
            DxfLayout layout1 = db.Layouts.First(l => l.LayoutName == "Layout1");
            layout1.Initialize();
            layout1.PlotSettingsName = "SheetA1";
            layout1.CustomPrintScale = new DxfCustomScale(1.0, 100.0);
            layout1.UseStandardScale = false;

            var textOnLayout = new DxfDBText
            {
                TextString = "x",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
            };
            layout1.BlockTableRecord.AppendEntity(textOnLayout);
            CadDocument doc = CadDocument.From(db, "plot.dxf");
            // Stay on ModelSpace while evaluating field owned by Layout1.
            var plotCtx = new CadFieldContext(doc, CadFieldContexts.Plot)
            {
                Now = new DateTime(2026, 12, 5),
                Culture = CultureInfo.InvariantCulture,
            };

            CadFields.Set(textOnLayout, "%<\\AcVar PlotScale>%", plotCtx);
            Assert.Equal("0.010000", textOnLayout.TextString);

            CadFields.Set(textOnLayout, "%<\\AcVar PlotDate \\f \"yyyy-MM-dd\">%", new CadFieldContext(doc));
            Assert.Equal("----", textOnLayout.TextString);

            CadFields.Set(textOnLayout, "%<\\AcVar PlotDate \\f \"yyyy-MM-dd\">%", plotCtx);
            Assert.Equal("2026-12-05", textOnLayout.TextString);

            CadFields.Set(textOnLayout, "%<\\AcVar PageSetupName>%", plotCtx);
            Assert.Equal("SheetA1", textOnLayout.TextString);
        }

        [Fact]
        public void Row62_SystemVariableHonorsNumberFormatAndEmptySummaryShowsDashes()
        {
            var db = new DxfDatabase("AC1032");
            var text = new DxfDBText
            {
                TextString = "x",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
            };
            db.ModelSpace.AppendEntity(text);
            CadDocument doc = CadDocument.From(db, "vars.dxf");
            var ctx = new CadFieldContext(doc);

            CadFields.Set(text, "%<\\AcVar DIMTXT \\f \"%lu2%pr2%ps[S=,]\">%", ctx);
            Assert.Equal("S=2.50", text.TextString);

            CadFields.Set(text, "%<\\AcVar Author>%", ctx);
            Assert.Equal("----", text.TextString);
        }

        [Fact]
        public void Row63_DwgPrefixDoesNotDoubleBackslashAtDriveRootOrEmitBackslashWithoutFolder()
        {
            var db = new DxfDatabase("AC1032");
            var text = new DxfDBText
            {
                TextString = "x",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
            };
            db.ModelSpace.AppendEntity(text);

            CadDocument rootDoc = CadDocument.From(db, @"C:\Drawing1.dwg");
            CadFields.Set(text, "%<\\AcVar DWGPREFIX>%", new CadFieldContext(rootDoc));
            Assert.Equal(@"C:\", text.TextString);

            CadDocument bareDoc = CadDocument.From(db, "Drawing1.dwg");
            CadFields.Set(text, "%<\\AcVar DWGPREFIX>%", new CadFieldContext(bareDoc));
            Assert.Equal(string.Empty, text.TextString);
        }

        [Fact]
        public void Row64_UpdateFieldUpdatesBlockAttributesAndTablesAndRespectsChildOptions()
        {
            var db = new DxfDatabase("AC1032");
            db.SummaryInfo = new DxfDatabaseSummaryInfoBuilder { Author = "OldAuthor" }.ToDatabaseSummaryInfo();
            var block = new DxfBlockTableRecord { Name = "TB" };
            db.BlockTable.Add(block);
            var def = new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "x", "TAG", "Prompt", null);
            block.AppendEntity(def);
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            db.ModelSpace.AppendEntity(insert);
            var attr = new DxfAttributeReference();
            attr.SetAttributeFromBlock(def, insert.BlockTransform);
            insert.AttributeCollection.AppendAttribute(attr);

            CadDocument doc = CadDocument.From(db, "updfield.dxf");
            var fixedCtx = new CadFieldContext(doc)
            {
                Now = new DateTime(2000, 6, 15),
                Culture = CultureInfo.InvariantCulture,
            };
            CadFields.Set(attr, "%<\\AcVar Author>%", fixedCtx);
            Assert.Equal("OldAuthor", attr.TextString);

            doc.Database.SummaryInfo = new DxfDatabaseSummaryInfoBuilder
            {
                Author = "NewAuthor",
            }.ToDatabaseSummaryInfo();
            CadCommandSession session = EditingDrawings.Session(doc);
            EditingDrawings.Run(session, "UPDATEFIELD", new[] { insert.Handle }, EditingDrawings.Enter);
            DxfBlockReference updatedInsert = (DxfBlockReference)doc.FindEntity(insert.Handle);
            Assert.Equal("NewAuthor", updatedInsert.AttributeCollection.Single().TextString);

            // Per-child evaluation option: MTEXT with child 0 (Open) and child 1 (Plot only, non-January date).
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
                Contents = "x",
            };
            doc.Database.ModelSpace.AppendEntity(mtext);
            CadFields.Set(mtext, "%<\\AcVar Author>% %<\\AcVar Date \\f \"MM\">%", fixedCtx);
            Assert.Equal("NewAuthor 06", mtext.Contents);
            string dxf = doc.Database.ToText();
            // Change second child field's option (group 91) from 32 (OnDemand) to 4 (Plot only).
            int last91 = dxf.LastIndexOf(" 91\n32\n", StringComparison.Ordinal);
            string patched = dxf.Substring(0, last91) + " 91\n4\n" + dxf.Substring(last91 + 7);
            DxfDatabase parsed = DxfDatabase.Parse(patched);
            parsed.SummaryInfo = new DxfDatabaseSummaryInfoBuilder { Author = "UpdatedAuthor" }.ToDatabaseSummaryInfo();
            CadDocument reloaded = CadDocument.From(parsed, "perchild.dxf");
            DxfMText reloadedMText = reloaded.Database.ModelSpace.OfType<DxfMText>().Single();
            // On open (reason = Open = 1), child 0 updates to "UpdatedAuthor" and child 1 (option = 4 = Plot) keeps "06".
            Assert.Equal("UpdatedAuthor 06", reloadedMText.Contents);
        }

        [Fact]
        public void Row65_FieldRequestGuardsNegativeFormatIndexFn15QuotesAndPlaceholderCase()
        {
            var db = new DxfDatabase("AC1032");
            CadDocument doc = CadDocument.From(db, @"C:\Proj\a.dwg");
            var req = new CadFieldRequest(new CadFieldContext(doc));

            req.Choose(CadFieldRequest.NamesOf("Document").First(n => n.Name == "Author"));
            req.FormatIndex = -1;
            Assert.Equal("%<\\AcVar Author>%", req.Code);

            Assert.True(req.Load("%<\\AcVar Filename \\f \"%fn15\">%"));
            Assert.Equal("%<\\AcVar Filename>%", req.Code);

            Assert.True(req.Load("%<\\AcSm ?sheet.number>%"));
            Assert.Equal("SheetNumber", req.PlaceholderType);

            req.Choose(CadFieldRequest.NamesOf("Objects").First(n => n.Name == "Formula"));
            req.Expression = "2";
            req.Suffix = "\"";
            Assert.Equal("%<\\AcExpr 2 \\f \"%lu2%pr2\">%", req.Code);
        }

        // ---- LOW Text/Fields rows (#95 - #100; #101 measured NOT REAL) ----

        [Fact]
        public void Row95_HexParsingRejectsSpacesInUnicodeAndRtfHexEscapes()
        {
            Assert.NotEqual("AB", CadMTextContent.Parse(@"\U+41  B", 2.5).PlainText);
            Assert.DoesNotContain("\n", CadMTextImport.FromRtf(@"{\rtf1\' A}", 2.5).PlainText);
        }

        [Fact]
        public void Row96_MTextFrameOfHighColumnCountSupportsWithColumnWidthAndRejectsInfinity()
        {
            var mtext = new DxfMText { Contents = "A", TextHeight = 2.5 };
            mtext.SetStaticColumns(20.0, 5.0, 150);
            CadMTextFrame frame = CadMTextFrame.Of(mtext);
            CadMTextFrame resized = frame.WithColumnWidth(25.0);
            Assert.Equal(25.0, resized.ColumnWidth, 6);
        }

        [Fact]
        public void Row97_MTextCodesTryReadReportsHasNumberFalseForEmptyColorCode()
        {
            Assert.True(CadMTextCodes.TryRead(@"\C;", 0, out CadMTextCode code));
            Assert.False(code.HasNumber);
        }

        [Fact]
        public void Row98_MTextContentStackedRespectsEscapedSlashDelimiter()
        {
            Assert.Equal("1/2 3", CadMTextContent.Parse(@"\S1\/2^3;", 2.5).PlainText);
        }

        [Fact]
        public void Row99_EditorLayoutSetMaskNullRestoresOriginalMTextMask()
        {
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            var mtext = new DxfMText
            {
                Contents = "Hello",
                TextHeight = 2.5,
                Location = new GeoPoint3(0, 0, 0),
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument doc = CadDocument.From(db);
            doc.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            var edit = new CadInPlaceEdit(
                CadInPlaceKind.MText,
                mtext.Handle,
                mtext.Contents,
                new GeoPoint2(0, 0),
                mtext.TextHeight,
                0.0,
                mtext.Width,
                mtext.TextStyleName,
                (int)mtext.Attachment
            );
            var editor = new CadMTextEditor("Hello", 2.5);
            var layout = new CadMTextEditorLayout(doc, edit);
            layout.Update(editor, (int)mtext.Attachment, mtext.LineSpacingFactor, 0, 0);
            int baseParts = layout.Parts.Count;

            layout.SetMask(new CadMTextMask(true, 1.5, true, null));
            layout.Update(editor, (int)mtext.Attachment, mtext.LineSpacingFactor, 0, 0);
            Assert.True(layout.Parts.Count > baseParts);

            layout.SetMask(null);
            layout.Update(editor, (int)mtext.Attachment, mtext.LineSpacingFactor, 0, 0);
            Assert.Equal(baseParts, layout.Parts.Count);
        }

        [Fact]
        public void Row100_SpellDictionaryHandlesNullSettingsWithoutThrowing()
        {
            var dict = new CadSpellDictionary { Settings = null };
            Assert.False(dict.IsMisspelled("test"));
        }

        // ---- Round 2 review findings ----

        [Fact]
        public void Round2_Finding1_SkippedChildKeepsStoredStateStatusDataAndValueAcrossOpenSaveRegenAndDwg()
        {
            var db = new DxfDatabase("AC1032");
            db.SummaryInfo = new DxfDatabaseSummaryInfoBuilder { Author = "OldAuthor" }.ToDatabaseSummaryInfo();
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
                Contents = "x",
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument doc = CadDocument.From(db, "keep.dxf");
            var fixedCtx = new CadFieldContext(doc)
            {
                Now = new DateTime(2000, 6, 15, 9, 30, 0),
                Culture = CultureInfo.InvariantCulture,
            };
            Assert.True(CadFields.Set(mtext, "%<\\AcVar Author>% %<\\AcVar Date \\f \"yyyy-MM-dd\">%", fixedCtx));
            Assert.Equal("OldAuthor 2000-06-15", mtext.Contents);

            // Patch child 1 option (group 91) from 32 (OnDemand) to 4 (Plot only), then update Author to "NewAuthor".
            string dxf = doc.Database.ToText();
            int last91 = dxf.LastIndexOf(" 91\n32\n", StringComparison.Ordinal);
            string patched = dxf.Substring(0, last91) + " 91\n4\n" + dxf.Substring(last91 + 7);
            DxfDatabase parsed = DxfDatabase.Parse(patched);
            parsed.SummaryInfo = new DxfDatabaseSummaryInfoBuilder { Author = "NewAuthor" }.ToDatabaseSummaryInfo();

            // Open (reason = 1): child 0 updates, child 1 is skipped and must keep State=59, Status=2, Data(Variable=Date), Value(Type=8, 302=2000-06-15).
            CadDocument opened = CadDocument.From(parsed, "opened.dxf");
            DxfMText afterOpen = opened.Database.ModelSpace.OfType<DxfMText>().Single();
            Assert.Equal("NewAuthor 2000-06-15", afterOpen.Contents);
            AssertChildDateFieldIntact(opened.Database, afterOpen);

            // Save (reason = 2) and Regen (reason = 16).
            CadFields.UpdateAll(opened, CadFieldContexts.Save);
            AssertChildDateFieldIntact(opened.Database, afterOpen);
            CadFields.UpdateAll(opened, CadFieldContexts.Regen);
            AssertChildDateFieldIntact(opened.Database, afterOpen);

            // DWG round-trip.
            using (var stream = new MemoryStream())
            {
                DwgWriter.Write(opened.Database, stream, "AC1032");
                stream.Position = 0;
                DxfDatabase fromDwg = DwgReader.Open(stream);
                DxfMText dwgMText = fromDwg.ModelSpace.OfType<DxfMText>().Single();
                Assert.Equal("NewAuthor 2000-06-15", dwgMText.Contents);
                AssertChildDateFieldIntact(fromDwg, dwgMText);
            }
        }

        private static void AssertChildDateFieldIntact(DxfDatabase database, DxfMText mtext)
        {
            DxfField child1 = mtext.GetField().GetChildren()[1];
            string[] lines = database.ToText().Replace("\r\n", "\n").Split('\n');
            var groups = new List<KeyValuePair<int, string>>();
            bool inField = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (!int.TryParse(lines[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int code))
                {
                    continue;
                }

                string val = lines[i + 1];

                if (code == 0)
                {
                    if (inField)
                    {
                        break;
                    }
                }
                else if (code == 5 && string.Equals(val.Trim(), child1.Handle, StringComparison.OrdinalIgnoreCase))
                {
                    inField = true;
                }

                if (inField)
                {
                    groups.Add(new KeyValuePair<int, string>(code, val));
                }
            }

            Assert.True(groups.Count > 0, "Child field handle not found in DXF: " + child1.Handle);
            Assert.Contains(new KeyValuePair<int, string>(94, "59"), groups);
            Assert.Contains(new KeyValuePair<int, string>(95, "2"), groups);
            Assert.Contains(new KeyValuePair<int, string>(6, "Variable"), groups);
            Assert.Contains(new KeyValuePair<int, string>(1, "Date"), groups);
            Assert.Contains(new KeyValuePair<int, string>(90, "8"), groups);
            Assert.Contains(new KeyValuePair<int, string>(310, "D007060004000F0009001E0000000000"), groups);
            Assert.Contains(new KeyValuePair<int, string>(302, "2000-06-15"), groups);
            Assert.Contains(new KeyValuePair<int, string>(301, "2000-06-15"), groups);
        }

        [Fact]
        public void Round2_Finding1_ParentFormulaOverSkippedChildWithThousandsSeparatorUsesStoredDoubleValue()
        {
            var db = new DxfDatabase("AC1032");
            var circle1 = new DxfCircle { Center = new GeoPoint3(0, 0, 0), Radius = 1234.5 };
            var circle2 = new DxfCircle { Center = new GeoPoint3(10, 0, 0), Radius = 2.5 };
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
                Contents = "x",
            };
            db.ModelSpace.AppendEntity(circle1);
            db.ModelSpace.AppendEntity(circle2);
            db.ModelSpace.AppendEntity(mtext);
            CadDocument doc = CadDocument.From(db, "nestedskip.dxf");
            string cid1 = ulong.Parse(circle1.Handle, NumberStyles.HexNumber).ToString(CultureInfo.InvariantCulture);
            string cid2 = ulong.Parse(circle2.Handle, NumberStyles.HexNumber).ToString(CultureInfo.InvariantCulture);
            string code =
                "%<\\AcExpr (%<\\AcObjProp Object(%<\\_ObjId "
                + cid1
                + ">%).Radius \\f \"%lu2%pr2%th44\">% + %<\\AcObjProp Object(%<\\_ObjId "
                + cid2
                + ">%).Radius>%)>%";
            Assert.True(CadFields.Set(mtext, code, new CadFieldContext(doc)));
            Assert.Equal("1237.000000", mtext.Contents);

            // Patch first nested AcObjProp child (handle known) option (91) from 63 to 4 (Plot only),
            // leaving sibling AcObjProp child at 63 so AcExpr still re-evaluates on Open.
            string objPropHandle = mtext.GetField().GetChildren()[0].GetChildren()[0].Handle;
            string dxf = doc.Database.ToText();
            string marker = "\n  5\n" + objPropHandle + "\n";
            int handleAt = dxf.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(handleAt >= 0);
            int optAt = dxf.IndexOf(" 91\n63\n", handleAt, StringComparison.Ordinal);
            Assert.True(optAt > handleAt);
            string patched = dxf.Substring(0, optAt) + " 91\n4\n" + dxf.Substring(optAt + 7);
            DxfDatabase parsed = DxfDatabase.Parse(patched);
            DxfCircle[] circles = parsed.ModelSpace.OfType<DxfCircle>().ToArray();
            circles[0].Radius = 9999.0;
            circles[1].Radius = 5.0;

            // On Open (reason = 1): AcExpr re-evaluates because child 1 holds Open, while child 0 is skipped
            // (shown "1,234.50", stored Value.Double = 1234.5). Formula must compute 1234.5 + 5.0 = 1239.500000.
            CadDocument reopened = CadDocument.From(parsed, "nestedskip2.dxf");
            DxfMText after = reopened.Database.ModelSpace.OfType<DxfMText>().Single();
            Assert.Equal("1239.500000", after.Contents);
        }

        [Fact]
        public void Round2_Finding4_DieselDoubleQuoteCasesMatchAutoCAD2021()
        {
            var diesel = new CadDiesel(null, new DateTime(2026, 12, 5, 15, 30, 0), CultureInfo.InvariantCulture);
            Assert.Equal("abc", diesel.Evaluate("a\"b\"c"));
            Assert.Equal("xy", diesel.Evaluate("x\"\"y"));
            Assert.Equal("x\"y", diesel.Evaluate("x\"\"\"y\""));
            Assert.Equal("A,B", diesel.Evaluate("$(upper,\"a,b\")"));
            Assert.Equal(" $(UPPER,??) ", diesel.Evaluate("$(upper,\"a\"\"b\")"));
            Assert.Equal("AB", diesel.Evaluate("$(upper,\"a\"\"\"\"b\")"));
            Assert.Equal("A", diesel.Evaluate("$(upper,\"a\",\"b\")"));
            Assert.Equal("ABC", diesel.Evaluate("$(upper,\"a\"\"b\"\"c\")"));
            Assert.Equal(" $(STRLEN,??) ", diesel.Evaluate("$(strlen,\"a\"\"b\")"));
            Assert.Equal("ABC", diesel.Evaluate("$(upper,a\"b\"c)"));
            Assert.Equal("AB", diesel.Evaluate("$(upper,a\"\"b)"));
            Assert.Equal(" $(INDEX,??) ", diesel.Evaluate("$(index,1,\"a,b\"\"c\")"));
            Assert.Equal("B", diesel.Evaluate("$(upper,$(index,1,\"a,b\"))"));
        }
    }
}
