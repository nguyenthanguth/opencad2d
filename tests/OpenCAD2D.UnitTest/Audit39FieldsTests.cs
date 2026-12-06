using System;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Regression tests for audit39 findings in Fields, Formulas, Formats, FIELD and UPDATEFIELD.</summary>
    public sealed class Audit39FieldsTests
    {
        private static CadDocument BlankDocument(out DxfMText mtext)
        {
            var db = new DxfDatabase("AC1032");
            mtext = new DxfMText
            {
                Contents = "x",
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
            };
            db.ModelSpace.AppendEntity(mtext);
            return CadDocument.From(db, "05c-dim-and-tc4.in.dxf");
        }

        [Fact]
        public void Row04_DimensionTextFieldEvaluatesAndUpdatesAndObjPropReadsMeasurement()
        {
            var db = new DxfDatabase("AC1032");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_UPD" });
            CadDocument doc = CadDocument.From(db, "dimfield.dxf");
            CadCommandSession session = Session(doc);

            Run(session, "DIMLINEAR", P(0, 0), P(10, 0), "T", "%<\\AcVar CLAYER>%", P(5, 5));
            DxfDimension dim = doc.Database.ModelSpace.OfType<DxfDimension>().Single();

            Assert.Equal("0", dim.DimensionText);
            Assert.True(CadFields.Has(dim));
            DxfMText blockText = dim.DimBlock.OfType<DxfMText>().Single();
            Assert.Equal("0", blockText.Contents);

            // Switch CLAYER and run UPDATEFIELD on the dimension.
            doc.Database.Clayer = "L_UPD";
            Run(session, "UPDATEFIELD", new[] { dim.Handle }, Enter);
            dim = Entity<DxfDimension>(doc, dim.Handle);
            Assert.Equal("L_UPD", dim.DimensionText);
            Assert.Equal("L_UPD", dim.DimBlock.OfType<DxfMText>().Single().Contents);

            // AcObjProp reading Measurement of the dimension.
            var mt = new DxfMText
            {
                Contents = "x",
                Location = new GeoPoint3(0, 20, 0),
                TextHeight = 2.5,
            };
            doc.Database.ModelSpace.AppendEntity(mt);
            string decHandle = ulong.Parse(dim.Handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                .ToString(CultureInfo.InvariantCulture);
            CadFields.Set(
                mt,
                "%<\\AcObjProp Object(%<\\_ObjId " + decHandle + ">%).Measurement \\f \"%lu2%pr2\">%",
                CadCommands.FieldContext(session, CadFieldContexts.Demand)
            );
            Assert.Equal("10.00", mt.Contents);

            // Finding 4: reopening a drawing with an unchanged dimension field leaves its *D block untouched.
            Run(session, "DIMLINEAR", P(0, 30), P(10, 30), "T", "%<\\AcExpr (2+3) \\f \"%lu2%pr0\">%", P(5, 35));
            DxfDimension exprDim = doc.Database.ModelSpace.OfType<DxfDimension>().Last();
            Assert.Equal("5", exprDim.DimensionText);
            DxfMText markerMText = exprDim.DimBlock.OfType<DxfMText>().Single();
            markerMText.Contents = "UNCHANGED_MARKER";
            string blockNameBefore = exprDim.DimBlock.Name;
            string markerHandle = markerMText.Handle;

            CadDocument reopened = CadDocument.From(doc.Database, "dimfield.dxf");
            DxfDimension afterOpen = Entity<DxfDimension>(reopened, exprDim.Handle);
            Assert.Equal(blockNameBefore, afterOpen.DimBlock.Name);
            DxfMText afterMText = afterOpen.DimBlock.OfType<DxfMText>().Single();
            Assert.Equal(markerHandle, afterMText.Handle);
            Assert.Equal("UNCHANGED_MARKER", afterMText.Contents);
        }

        [Fact]
        public void Row05_AcExprPowerIsLeftAssociativeAndSupportsAutoCadFunctions()
        {
            CadDocument doc = BlankDocument(out DxfMText mtext);
            var ctx = new CadFieldContext(doc, CadFieldContexts.Demand);

            CadFields.Set(mtext, "%<\\AcExpr (2^3^2) \\f \"%lu2%pr0\">%", ctx);
            Assert.Equal("64", mtext.Contents);

            // Unary minus still binds tighter than ^ as AutoCAD 2021 evaluates (-2^2) => 4.
            CadFields.Set(mtext, "%<\\AcExpr (-2^2) \\f \"%lu2%pr0\">%", ctx);
            Assert.Equal("4", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcExpr (round(2.5)) \\f \"%lu2%pr0\">%", ctx);
            Assert.Equal("3", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcExpr (round(-2.5)) \\f \"%lu2%pr0\">%", ctx);
            Assert.Equal("-2", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcExpr (trunc(-2.9)) \\f \"%lu2%pr0\">%", ctx);
            Assert.Equal("-2", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcExpr (asin(0.5)) \\f \"%lu2%pr2\">%", ctx);
            Assert.Equal("30.00", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcExpr (acos(0.5)) \\f \"%lu2%pr2\">%", ctx);
            Assert.Equal("60.00", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcExpr (d2r(180)) \\f \"%lu2%pr4\">%", ctx);
            Assert.Equal("3.1416", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcExpr (r2d(3.14159265)) \\f \"%lu2%pr2\">%", ctx);
            Assert.Equal("180.00", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcExpr (exp10(2)) \\f \"%lu2%pr2\">%", ctx);
            Assert.Equal("100.00", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcExpr (sqr(5)) \\f \"%lu2%pr2\">%", ctx);
            Assert.Equal("25.00", mtext.Contents);
        }

        [Fact]
        public void Row06_AngleFormatCodesApplyToAcExprAndNumericAcVar()
        {
            CadDocument doc = BlankDocument(out DxfMText mtext);
            var ctx = new CadFieldContext(doc, CadFieldContexts.Demand);

            CadFields.Set(mtext, "%<\\AcExpr (1.57079632679) \\f \"%au0%pr2\">%", ctx);
            Assert.Equal("90.00", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcExpr (1.57079632679) \\f \"%au1%pr4\">%", ctx);
            Assert.Equal("90d0'0\"", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcExpr (1.57079632679) \\f \"%au2%pr2\">%", ctx);
            Assert.Equal("100.00g", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcExpr (1.57079632679) \\f \"%au3%pr4\">%", ctx);
            Assert.Equal("1.5708r", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcExpr (0.78539816339) \\f \"%au4%pr4\">%", ctx);
            Assert.Equal("N 45d0'0\" E", mtext.Contents);

            // Numeric AcVar with %au format
            var varCtx = new CadFieldContext(doc, CadFieldContexts.Demand)
            {
                Variable = name =>
                    string.Equals(name, "SNAPANG", StringComparison.OrdinalIgnoreCase) ? "1.57079632679" : null,
            };
            CadFields.Set(mtext, "%<\\AcVar SNAPANG \\f \"%au0%pr2\">%", varCtx);
            Assert.Equal("90.00", mtext.Contents);
        }

        [Fact]
        public void Row14_AcDieselEmptyExpressionShowsHashAndEmptyResultShowsDashes()
        {
            CadDocument doc = BlankDocument(out DxfMText mtext);
            var ctx = new CadFieldContext(doc, CadFieldContexts.Demand);

            CadFields.Set(mtext, "%<\\AcDiesel >%", ctx);
            Assert.Equal("####", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcDiesel $(substr,hello,99,1)>%", ctx);
            Assert.Equal("----", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcDiesel $(if,0,yes)>%", ctx);
            Assert.Equal("----", mtext.Contents);
        }

        [Fact]
        public void Row15_TitleCaseOnlyCapitalizesAfterWhitespace()
        {
            CadDocument doc = BlankDocument(out DxfMText mtext);
            var ctx = new CadFieldContext(doc, CadFieldContexts.Demand);

            CadFields.Set(mtext, "%<\\AcVar Filename \\f \"%tc4%fn6\">%", ctx);
            Assert.Equal("05c-dim-and-tc4.in.dxf", mtext.Contents);

            Assert.Equal("Hello-world Foo.bar", CadFieldFormat.Parse("%tc4").Words("hello-world foo.bar"));
        }

        [Fact]
        public void Row17_FieldCommandValidatesHeightAndHonorsTextLayerFixedHeightAndElevation()
        {
            var db = new DxfDatabase("AC1032");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_TXT" });
            db.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "FIXED",
                    TextSize = 7.5,
                    FileName = "txt.shx",
                }
            );
            db.Textstyle = "FIXED";
            db.Elevation = 5.0;
            CadDocument doc = CadDocument.From(db, "fieldcmd.dxf");
            CadCommandSession session = Session(doc);
            session.TextLayer = "L_TXT";

            // Non-fixed style first to test Height <= 0 validation loop.
            db.Textstyle = "Standard";
            session.UiRequested += (_, e) =>
            {
                if (e.Payload is CadFieldRequest req)
                {
                    req.Load("%<\\AcVar CLAYER>%");
                    req.Action = CadFieldAction.Ok;
                    e.Handled = true;
                }
            };

            Run(session, "FIELD", "H", "-5");
            Assert.Contains(session.History, line => line.Contains("Value must be positive and nonzero."));
            Assert.Contains("Specify height", session.PromptText);
            Run(session, "12", P(10, 20));

            DxfMText first = doc.Database.ModelSpace.OfType<DxfMText>().Single();
            Assert.Equal("L_TXT", first.Layer);
            Assert.Equal(12.0, first.TextHeight, 6);
            Assert.Equal(5.0, first.Location.Z, 6);

            // Fixed-height style uses style.TextSize when Height is not overridden.
            db.Textstyle = "FIXED";
            Run(session, "FIELD", P(30, 40));
            DxfMText second = doc.Database.ModelSpace.OfType<DxfMText>().Last();
            Assert.Equal(7.5, second.TextHeight, 6);
            Assert.Equal("L_TXT", second.Layer);
            Assert.Equal(5.0, second.Location.Z, 6);

            // Annotative text style marks the created field MTEXT annotative.
            var annoStyle = new DxfTextStyleTableRecord { Name = "ANNO", FileName = "txt.shx" };
            db.TextStyleTable.Add(annoStyle);
            annoStyle.Annotative = DxfAnnotativeStates.True;
            db.Textstyle = "ANNO";
            Run(session, "FIELD", P(50, 60));
            DxfMText third = doc.Database.ModelSpace.OfType<DxfMText>().Last();
            Assert.Equal(DxfAnnotativeStates.True, third.Annotative);
        }

        [Fact]
        public void Row20_UpdateFieldConsumesPickfirstAndExcludesErrorTableCellsFromUpdatedCount()
        {
            var db = new DxfDatabase("AC1032");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L2" });
            var mt = new DxfMText
            {
                Contents = "0",
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
            };
            db.ModelSpace.AppendEntity(mt);
            CadDocument doc = CadDocument.From(db, "updfield.dxf");
            CadCommandSession session = Session(doc);
            CadFields.Set(mt, "%<\\AcVar CLAYER>%", CadCommands.FieldContext(session, CadFieldContexts.Demand));
            Assert.Equal("0", mt.Contents);

            // Change layer, preselect mt (pickfirst), and invoke UPDATEFIELD without a second selection.
            doc.Database.Clayer = "L2";
            doc.Selection.Set(new[] { mt.Handle });
            Run(session, "UPDATEFIELD");
            Assert.False(session.IsRunning);
            Assert.Equal("L2", mt.Contents);

            // Table with a broken field (%<\AcExpr (1/0)>% => ####) and broken formula (=1/0 => #####) should not be counted as updated.
            Run(session, "-TABLE", "2", "2", P(0, 50));
            DxfTable table = doc.Database.ModelSpace.OfType<DxfTable>().Single();
            Assert.True(CadTableEditor.InsertField(doc, table.Handle, 2, 0, "%<\\AcExpr (1/0)>%").Succeeded);
            Assert.True(CadTableEditor.InsertFormula(doc, table.Handle, 2, 1, "=1/0").Succeeded);
            doc.Selection.Clear();
            Run(session, "UPDATEFIELD", new[] { table.Handle }, Enter);
            Assert.Contains(session.History, line => line.Contains("2 field(s) found. 0 field(s) updated."));
        }
    }
}
