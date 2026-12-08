using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Regression tests for audit39 findings in MTEXT formatting, -MTEXT validation, and dynamic columns.</summary>
    public sealed class Audit39MTextTests
    {
        private static CadMTextLayout LayoutOf(string contents, double height = 10.0)
        {
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            var mtext = new DxfMText
            {
                Contents = contents,
                TextHeight = height,
                Width = 0.0,
                Location = new GeoPoint3(0, 0, 0),
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument doc = CadDocument.From(db);
            doc.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            return doc.LayoutOf((DxfMText)doc.FindEntity(mtext.Handle));
        }

        [Fact]
        public void Row08_MTextWidthFactorAndTrackingClampAtUpperBounds()
        {
            // AutoCAD 2021 (05a-textbox-mtext-edges.txt:110-136): \W clamps to [0.1, 10.0], \T clamps to [0.75, 4.0].
            CadMTextLayout w10 = LayoutOf(@"{\W10;Hello}");
            CadMTextLayout w100 = LayoutOf(@"{\W100;Hello}");
            CadMTextLayout w1000 = LayoutOf(@"{\W1000;Hello}");
            Assert.Equal(w10.ActualWidth, w100.ActualWidth, 4);
            Assert.Equal(w10.ActualWidth, w1000.ActualWidth, 4);

            CadMTextLayout t4 = LayoutOf(@"{\T4;Hello}");
            CadMTextLayout t5 = LayoutOf(@"{\T5;Hello}");
            CadMTextLayout t10 = LayoutOf(@"{\T10;Hello}");
            Assert.Equal(t4.ActualWidth, t5.ActualWidth, 4);
            Assert.Equal(t4.ActualWidth, t10.ActualWidth, 4);
        }

        [Fact]
        public void Row09_DashMTextValidatesAndLoopsHeightWidthLineSpacingColumnsAndStyle()
        {
            var db = new DxfDatabase("AC1032");
            CadDocument doc = CadDocument.From(db, "mtextval.dxf");
            CadCommandSession session = Session(doc);

            // Height <= 0 loops with "Value must be positive and nonzero."
            Run(session, "-MTEXT", P(0, 0), "H", "0");
            Assert.Contains(session.History, line => line.Contains("Value must be positive and nonzero."));
            Assert.Contains("Specify height", session.PromptText);
            Run(session, "-5");
            Assert.Contains("Specify height", session.PromptText);
            Run(session, "10");

            // Style nonexistent loops instead of exiting back to opposite corner (AutoCAD 2021 prints "Invalid style name" for -MTEXT).
            Run(session, "S", "NOSUCH");
            Assert.Contains(session.History, line => line.Contains("Invalid style name"));
            Assert.Contains("Enter style name", session.PromptText);
            Run(session, "Standard");

            // Line spacing invalid value loops with AutoCAD message (after Style, since Style resets spacing).
            Run(session, "L", "E", "10x");
            Assert.Contains(session.History, line => line.Contains("(0.25x)") && line.Contains("(4x)"));
            Assert.Contains("Enter line spacing factor or distance", session.PromptText);
            Run(session, "1.5x");

            // Width < 0 loops with "Value must be positive." and 0 is accepted.
            Run(session, "W", "-5");
            Assert.Contains(session.History, line => line.Contains("Value must be positive."));
            Assert.Contains("Specify width", session.PromptText);
            Run(session, "0", "LineA", Enter);
            Assert.False(session.IsRunning);

            DxfMText first = doc.Database.ModelSpace.OfType<DxfMText>().Single();
            // AutoCAD 2021 (audit54 M2): choosing Style "Standard" (TextSize=0) after Height 10 resets height to TEXTSIZE (2.5).
            Assert.Equal(2.5, first.TextHeight, 6);
            Assert.Equal(0.0, first.Width, 6);
            Assert.Equal(1.5, first.LineSpacingFactor, 6);
            Assert.Equal(DxfLineSpacingStyle.Exactly, first.LineSpacingStyle);

            // Dynamic columns <= 0 validation loops.
            Run(session, "-MTEXT", P(0, 0), "C", "D", "0");
            Assert.Contains("Specify column width", session.PromptText);
            Run(session, "30", "-5");
            Assert.Contains("Specify gutter width", session.PromptText);
            Run(session, "5", "0");
            Assert.Contains("Specify column height", session.PromptText);
            Run(session, "20", "DynA", Enter);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void Row22_DynamicColumnsUpdateTotalReferenceWidthAcrossActualColumns()
        {
            // AutoCAD 2021 (03b-mtext-cols-mask-spacing.txt:252-292):
            // 4 paragraphs at H=10 in dynamic columns width=30, gutter=5, height=20 => 4 columns, Width (41) = 4*30 + 3*5 = 135.
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            CadDocument doc = CadDocument.From(db, "dyncols.dxf");
            doc.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            CadCommandSession session = Session(doc);

            Run(
                session,
                "-MTEXT",
                P(10, 20),
                "H",
                "10",
                "C",
                "D",
                "30",
                "5",
                "20",
                "Dyn1",
                "Dyn2",
                "Dyn3",
                "Dyn4",
                Enter
            );
            Assert.False(session.IsRunning);

            DxfMText mtext = doc.Database.ModelSpace.OfType<DxfMText>().Single();
            Assert.Equal(DxfColumnType.DynamicColumns, mtext.ColumnType);
            Assert.Equal(20.0, mtext.Height, 4);
            Assert.Equal(135.0, mtext.Width, 4);
        }
    }
}
