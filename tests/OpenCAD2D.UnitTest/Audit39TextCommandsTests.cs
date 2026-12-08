using System;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Regression tests for audit39 findings in TEXT Align/Fit, Justify, LISP textbox, -STYLE, SCALETEXT, TEXTEDIT, Style ?, and TXT2MTXT.</summary>
    public sealed class Audit39TextCommandsTests
    {
        private static CadDocument BuiltInFontDocument()
        {
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            CadDocument doc = CadDocument.From(db, "text39.dxf");
            doc.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            return doc;
        }

        [Fact]
        public void Row01_AlignAndFitTextDrawFromFirstPointAndComputeHeightOrWidthFactor()
        {
            CadDocument doc = BuiltInFontDocument();
            CadCommandSession session = Session(doc);

            // Align from (10,20) to (50,20): span = 40.0 in opencad2d.shx (unit width 2.5 -> exact Height = 16.0).
            Run(session, "-TEXT", "J", "A", P(10, 20), P(50, 20), "Align");
            DxfDBText aligned = doc.Database.ModelSpace.OfType<DxfDBText>().Single();
            Assert.Equal(DxfTextHorizontalMode.TextAlign, aligned.HorizontalMode);
            Assert.Equal(10.0, aligned.Position.X, 4);
            Assert.Equal(20.0, aligned.Position.Y, 4);
            Assert.Equal(50.0, aligned.AlignmentPoint.X, 4);
            Assert.Equal(20.0, aligned.AlignmentPoint.Y, 4);
            Assert.Equal(16.0, aligned.Height, 3);

            DisplayText2 alignedDisp = doc.GetDisplay(doc.ModelSpace)
                .Items.OfType<DisplayText2>()
                .Single(t => t.Handle == aligned.Handle);
            double alignedInkMaxX = alignedDisp
                .Strokes.SelectMany(s => Enumerable.Range(0, s.Length / 2).Select(i => s[i * 2]))
                .Max();
            Assert.Equal(10.0, alignedDisp.X, 3);
            Assert.Equal(50.0, alignedInkMaxX, 2);

            // Fit from (10,50) to (50,50) with H=10: Height=10, exact WidthFactor = 40 / 13.0 in opencad2d.shx.
            Run(session, "-TEXT", "J", "F", P(10, 50), P(50, 50), "10", "Fit");
            DxfDBText fitted = doc.Database.ModelSpace.OfType<DxfDBText>().Single(t => t.Handle != aligned.Handle);
            Assert.Equal(DxfTextHorizontalMode.TextFit, fitted.HorizontalMode);
            Assert.Equal(10.0, fitted.Height, 4);
            Assert.Equal(40.0 / 13.0, fitted.WidthFactor, 3);

            DisplayText2 fitDisp = doc.GetDisplay(doc.ModelSpace)
                .Items.OfType<DisplayText2>()
                .Single(t => t.Handle == fitted.Handle);
            double fitInkMaxX = fitDisp
                .Strokes.SelectMany(s => Enumerable.Range(0, s.Length / 2).Select(i => s[i * 2]))
                .Max();
            Assert.Equal(10.0, fitDisp.X, 3);
            Assert.Equal(50.0, fitInkMaxX, 2);
        }

        [Fact]
        public void Row02_NonLeftTextStoresBaselinePositionAndJustifyTextToLeftResetsAlignmentPoint()
        {
            CadDocument doc = BuiltInFontDocument();
            CadCommandSession session = Session(doc);

            Run(session, "-TEXT", "J", "C", P(10, 20), "10", "0", "Center");
            DxfDBText text = doc.Database.ModelSpace.OfType<DxfDBText>().Single();

            // Group 11 is (10,20,0), while group 10 (baseline start) matches exact opencad2d.shx Realign origin (-8.9783, 20).
            Assert.Equal(10.0, text.AlignmentPoint.X, 4);
            Assert.Equal(20.0, text.AlignmentPoint.Y, 4);
            Assert.Equal(-8.9783, text.Position.X, 3);
            Assert.Equal(20.0, text.Position.Y, 3);

            // JUSTIFYTEXT back to Left must reset AlignmentPoint (11) to (0,0,0).
            Run(session, "JUSTIFYTEXT", new[] { text.Handle }, Enter, "Left");
            DxfDBText after = Entity<DxfDBText>(doc, text.Handle);
            Assert.True(after.IsDefaultAlignment);
            Assert.Equal(0.0, after.AlignmentPoint.X, 6);
            Assert.Equal(0.0, after.AlignmentPoint.Y, 6);
            Assert.Equal(0.0, after.AlignmentPoint.Z, 6);
        }

        [Fact]
        public void Row07_LispTextBoxRejectsMTextAppliesGroup71AndReturnsBaselineLocalBox()
        {
            CadDocument doc = BuiltInFontDocument();
            CadCommandSession session = Session(doc);
            var mt = new DxfMText
            {
                Contents = "Hello",
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 10.0,
            };
            doc.Database.ModelSpace.AppendEntity(mt);

            // (a) MTEXT returns nil for both entity and synthetic alist.
            Assert.Equal("nil", EvalLisp(session, "(textbox (entget (entlast)))"));
            Assert.Equal("nil", EvalLisp(session, "(textbox '((0 . \"MTEXT\") (1 . \"Hello\") (40 . 10.0)))"));

            // (b) Group 71 flags: pin exact box reflection against baseline box (AutoCAD 05a-textbox-mtext-edges.txt:50-82).
            EvalLisp(session, "(setq tb0 (textbox '((1 . \"Hello\") (40 . 10.0))))");
            EvalLisp(session, "(setq tb2 (textbox '((1 . \"Hello\") (40 . 10.0) (71 . 2))))");
            EvalLisp(session, "(setq tb4 (textbox '((1 . \"Hello\") (40 . 10.0) (71 . 4))))");
            EvalLisp(session, "(setq tb6 (textbox '((1 . \"Hello\") (40 . 10.0) (71 . 6))))");
            // 71=2 negates X: minX = -tb0.maxX, maxX = -tb0.minX, Y unchanged.
            Assert.Equal(
                "T",
                EvalLisp(
                    session,
                    "(and (equal (car (car tb2)) (- (car (cadr tb0))) 0.001) (equal (car (cadr tb2)) (- (car (car tb0))) 0.001) (equal (cadr (car tb2)) (cadr (car tb0)) 0.001) (equal (cadr (cadr tb2)) (cadr (cadr tb0)) 0.001))"
                )
            );
            // 71=4 negates Y: minY = -tb0.maxY, maxY = -tb0.minY, X unchanged.
            Assert.Equal(
                "T",
                EvalLisp(
                    session,
                    "(and (equal (car (car tb4)) (car (car tb0)) 0.001) (equal (car (cadr tb4)) (car (cadr tb0)) 0.001) (equal (cadr (car tb4)) (- (cadr (cadr tb0))) 0.001) (equal (cadr (cadr tb4)) (- (cadr (car tb0))) 0.001))"
                )
            );
            // 71=6 negates both X and Y.
            Assert.Equal(
                "T",
                EvalLisp(
                    session,
                    "(and (equal (car (car tb6)) (- (car (cadr tb0))) 0.001) (equal (car (cadr tb6)) (- (car (car tb0))) 0.001) (equal (cadr (car tb6)) (- (cadr (cadr tb0))) 0.001) (equal (cadr (cadr tb6)) (- (cadr (car tb0))) 0.001))"
                )
            );

            // (c) Aligned TEXT with mismatched Position/AlignmentPoint returns exact local baseline box equal to tb0.
            EvalLisp(
                session,
                "(setq tb (textbox '((0 . \"TEXT\") (1 . \"Hello\") (40 . 10.0) (72 . 1) (10 50.0 50.0 0.0) (11 50.0 50.0 0.0))))"
            );
            Assert.Equal("T", EvalLisp(session, "(equal tb tb0 0.001)"));
        }

        [Fact]
        public void Row10_DashStyleValidatesAndLoopsHeightWidthObliquingAndYesNo()
        {
            CadDocument doc = BuiltInFontDocument();
            CadCommandSession session = Session(doc);

            Run(session, "-STYLE", "S_TEST", "txt.shx", "-1");
            Assert.Contains(session.History, line => line.Contains("Value must be positive."));
            Assert.Contains("Specify height of text", session.PromptText);

            Run(session, "0", "0");
            Assert.Contains(session.History, line => line.Contains("Value must be positive and nonzero."));
            Assert.Contains("Specify width factor", session.PromptText);

            Run(session, "1", "86");
            Assert.Contains(session.History, line => line.Contains("Obliquing angle too large."));
            Assert.Contains("Specify obliquing angle", session.PromptText);

            Run(session, "-86");
            Assert.Contains("Specify obliquing angle", session.PromptText);

            Run(session, "15", "abc");
            Assert.Contains(session.History, line => line.Contains("Yes or No, please."));
            Assert.Contains("Display text backwards?", session.PromptText);

            Run(session, "N", "N", "N");
            Assert.False(session.IsRunning);
            Assert.True(doc.Database.TextStyleTable.Has("S_TEST"));
        }

        [Fact]
        public void Row11_DashTextAlignAndFitZeroDistanceLoopsWithError()
        {
            CadDocument doc = BuiltInFontDocument();
            CadCommandSession session = Session(doc);

            Run(session, "-TEXT", "J", "A", P(10, 10), P(10, 10));
            Assert.Contains(session.History, line =>
                line.Contains("The distance between the two points must be nonzero.")
            );
            Assert.Contains("Specify second endpoint of text baseline", session.PromptText);

            Run(session, P(50, 10), "OK");
            Assert.False(session.IsRunning);
            Assert.Single(doc.Database.ModelSpace.OfType<DxfDBText>());
        }

        [Fact]
        public void Row12_ScaleTextValidatesPositiveAndLoopsSubPrompts()
        {
            CadDocument doc = BuiltInFontDocument();
            CadCommandSession session = Session(doc);
            Run(session, "-TEXT", P(0, 0), "10", "0", "ScaleMe");
            string handle = doc.Database.ModelSpace.OfType<DxfDBText>().Single().Handle;

            // Model height <= 0 reports "Value must be positive and nonzero."
            Run(session, "SCALETEXT", new[] { handle }, Enter, "Existing", "0");
            Assert.Contains(session.History, line => line.Contains("Value must be positive and nonzero."));
            Assert.Contains("Specify new model height", session.PromptText);

            // Scale factor <= 0 loops inside "Specify scale factor" instead of kicking back to model height.
            Run(session, "S", "0");
            Assert.Contains("Specify scale factor", session.PromptText);
            Run(session, "2");
            Assert.False(session.IsRunning);
            Assert.Equal(20.0, Entity<DxfDBText>(doc, handle).Height, 4);
        }

        [Fact]
        public void Row13_TextEditUndoMessageModeEchoSinglePromptAndSilentNonAnnotationRetry()
        {
            CadDocument doc = BuiltInFontDocument();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0));
            doc.Database.ModelSpace.AppendEntity(line);
            CadCommandSession session = Session(doc);

            Run(session, "TEXTEDIT", "U");
            Assert.Contains(session.History, l => l.Contains("Command has been completely undone."));

            Run(session, "M", "S");
            Assert.Contains(session.History, l => l.Contains("Current settings: Edit mode = Single"));
            Assert.Equal("Select an annotation object or [Mode]:", session.PromptText);

            int beforeCount = session.History.Count;
            Run(session, new[] { line.Handle });
            Assert.True(session.IsRunning);
            Assert.Equal("Select an annotation object or [Mode]:", session.PromptText);
            Assert.DoesNotContain(session.History.Skip(beforeCount), l => l.Contains("not a text"));

            Run(session, Enter);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void Row19_DashTextStyleQuestionListsGenerationLine()
        {
            CadDocument doc = BuiltInFontDocument();
            CadCommandSession session = Session(doc);

            Run(session, "-TEXT", "S", "?", "*");
            Assert.Contains(session.History, l => l.Contains("Generation: Normal"));
        }

        [Fact]
        public void Row21_Txt2MtxtPreservesFieldsAndValidatesNegativeWidthInSettings()
        {
            CadDocument doc = BuiltInFontDocument();
            doc.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "L_NEXT" });
            CadCommandSession session = Session(doc);

            var t1 = new DxfDBText
            {
                Position = new GeoPoint3(0, 20, 0),
                Height = 5.0,
                TextString = "0",
            };
            var t2 = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                Height = 5.0,
                TextString = "Plain",
            };
            doc.Database.ModelSpace.AppendEntity(t1);
            doc.Database.ModelSpace.AppendEntity(t2);
            CadFields.Set(t1, "%<\\AcVar CLAYER>%", CadCommands.FieldContext(session, CadFieldContexts.Demand));

            // Negative width in Settings must complain and loop.
            Run(session, "TXT2MTXT", "SE", "-5");
            Assert.Contains(session.History, l => l.Contains("Value must be positive."));
            Assert.Contains("Specify the width", session.PromptText);
            Run(session, "0", "Y", "Y", "Position");

            // Select the field TEXT + plain TEXT: resulting MTEXT keeps live ACAD_FIELD.
            Run(session, new[] { t1.Handle, t2.Handle }, Enter);
            DxfMText merged = doc.Database.ModelSpace.OfType<DxfMText>().Single();
            Assert.True(CadFields.Has(merged));
            Assert.Contains("0", merged.Contents);
            Assert.Contains("Plain", merged.Contents);

            doc.Database.Clayer = "L_NEXT";
            Run(session, "UPDATEFIELD", new[] { merged.Handle }, Enter);
            Assert.Contains("L_NEXT", Entity<DxfMText>(doc, merged.Handle).Contents);
        }

        private static string EvalLisp(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            Run(session, form);
            return session.History.Skip(before).LastOrDefault() ?? string.Empty;
        }
    }
}
