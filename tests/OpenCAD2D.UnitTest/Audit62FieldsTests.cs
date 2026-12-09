using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 parity tests for audit62 rows H2, H3, M1, M2 and M3: Date evaluation option, %lu6/%au5 and drawing
    /// precision with AcVar point/boolean formats, AcObjProp colour names/missing properties/entities/empty text,
    /// CustomDP/DeviceName/PlotDate, and %th == %ds suppression with AcExpr division number type.
    /// </summary>
    public class Audit62FieldsTests
    {
        private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

        private static CadDocument NewDrawing()
        {
            var db = new DxfDatabase("AC1032");
            return CadDocument.From(db, @"C:\drawings\plan.dwg");
        }

        private static DxfMText AddMText(CadDocument doc)
        {
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
                Contents = "x",
            };
            doc.Database.ModelSpace.AppendEntity(mtext);
            return mtext;
        }

        private static CadFieldContext DemandContext(CadDocument doc, DateTime? now = null) =>
            new CadFieldContext(doc, CadFieldContexts.Demand)
            {
                Now = now ?? new DateTime(2026, 12, 9, 10, 11, 0),
                Culture = English,
                Variable = CadCommands.VariableLookup(doc),
            };

        private static string DecHandle(DxfEntity entity) =>
            ulong.Parse(entity.Handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                .ToString(CultureInfo.InvariantCulture);

        // ---- H2: \AcVar Date evaluation option = 32 (OnDemand) ----

        [Fact]
        public void H2_DateFieldIsWrittenWithOnDemandOption_AndDoesNotAutoUpdateOnOpenSavePlotOrRegen()
        {
            CadDocument doc = NewDrawing();
            DxfMText mtext = AddMText(doc);
            var initialDate = new DateTime(2020, 5, 1, 9, 0, 0);
            Assert.True(CadFields.Set(mtext, "%<\\AcVar Date \\f \"yyyy-MM-dd\">%", DemandContext(doc, initialDate)));
            Assert.Equal("2020-05-01", mtext.Contents);

            Assert.Contains(
                "\n  2\n\\AcVar Date \\f \"yyyy-MM-dd\"\n 90\n0\n 97\n0\n 91\n32\n",
                doc.Database.ToText(),
                StringComparison.Ordinal
            );

            // Lowercase \AcVar date also receives OnDemand (32) in AutoCAD 2021.
            DxfMText lower = AddMText(doc);
            Assert.True(CadFields.Set(lower, "%<\\AcVar date \\f \"yyyy-MM-dd\">%", DemandContext(doc, initialDate)));
            Assert.Contains(
                "\n  2\n\\AcVar date \\f \"yyyy-MM-dd\"\n 90\n0\n 97\n0\n 91\n32\n",
                doc.Database.ToText(),
                StringComparison.Ordinal
            );

            // Open, Save, Plot and Regen with FIELDEVAL = 31 must leave the Date field untouched.
            CadFields.SetEval(doc.Database, 31);
            Assert.Equal(0, CadFields.UpdateAll(doc, CadFieldContexts.Open));
            Assert.Equal(0, CadFields.UpdateAll(doc, CadFieldContexts.Save));
            Assert.Equal(0, CadFields.UpdateAll(doc, CadFieldContexts.Plot));
            Assert.Equal(0, CadFields.UpdateAll(doc, CadFieldContexts.Regen));
            Assert.Equal("2020-05-01", mtext.Contents);

            // Only explicit Demand (UPDATEFIELD) updates Date.
            var laterDate = new DateTime(2026, 12, 9, 12, 0, 0);
            Assert.True(CadFields.Update(mtext, DemandContext(doc, laterDate)));
            Assert.Equal("2026-12-09", mtext.Contents);
        }

        // ---- H3: %lu6, %au5, LUPREC/AUPREC defaults, AcVar Point (%pt) & Bool (%bl) ----

        [Fact]
        public void H3_CurrentLinearAndAngleUnitsAndDrawingPrecisionApplyWhenOmitted()
        {
            CadDocument doc = NewDrawing();
            doc.Database.Lunits = 4; // Architectural
            doc.Database.Luprec = 3;
            doc.Database.Aunits = 1; // Degrees/Minutes/Seconds
            doc.Database.Auprec = 2;

            DxfMText mtext = AddMText(doc);
            CadFieldContext ctx = DemandContext(doc);

            CadFields.Set(mtext, "%<\\AcExpr (18.5) \\f \"%lu6\">%", ctx);
            Assert.Equal("1'-6 1/2\"", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcExpr (18.123456) \\f \"%lu2\">%", ctx);
            Assert.Equal("18.123", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcExpr (0.7853981634) \\f \"%au5\">%", ctx);
            Assert.Equal("45d0'", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcExpr (0.7853981634) \\f \"%au0\">%", ctx);
            Assert.Equal("45.00", mtext.Contents);

            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 40, 0));
            doc.Database.ModelSpace.AppendEntity(line);
            string id = DecHandle(line);

            CadFields.Set(mtext, "%<\\AcObjProp Object(%<\\_ObjId " + id + ">%).Length \\f \"%lu6\">%", ctx);
            Assert.Equal("4'-2\"", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcObjProp Object(%<\\_ObjId " + id + ">%).Length \\f \"%lu2\">%", ctx);
            Assert.Equal("50.000", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcObjProp Object(%<\\_ObjId " + id + ">%).Angle \\f \"%au5\">%", ctx);
            Assert.Equal("53d8'", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcObjProp Object(%<\\_ObjId " + id + ">%).Angle \\f \"%au0\">%", ctx);
            Assert.Equal("53.13", mtext.Contents);
        }

        [Fact]
        public void H3_AcVarPointAndBooleanSystemVariablesHonorPtAndBlFormats()
        {
            CadDocument doc = NewDrawing();
            doc.Database.Insbase = new GeoPoint3(1.25, 2.5, 3.75);
            doc.Database.Limmax = new GeoPoint2(12.0, 9.0);
            doc.Database.Orthomode = false;

            DxfMText mtext = AddMText(doc);
            CadFieldContext ctx = DemandContext(doc);

            CadFields.Set(mtext, "%<\\AcVar Insbase \\f \"%pt3%lu2%pr1\">%", ctx);
            Assert.Equal("1.3, 2.5", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcVar Insbase \\f \"%pt3\">%", ctx);
            Assert.Equal("1.250000, 2.500000", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcVar Insbase \\f \"%pt4%lu2%pr2\">%", ctx);
            Assert.Equal("3.75", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcVar Limmax \\f \"%pt3%lu2%pr1\">%", ctx);
            Assert.Equal("12.0, 9.0", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcVar Orthomode \\f \"%bl3\">%", ctx);
            Assert.Equal("Off", mtext.Contents);

            doc.Database.Orthomode = true;
            CadFields.Set(mtext, "%<\\AcVar Orthomode \\f \"%bl3\">%", ctx);
            Assert.Equal("On", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcVar Orthomode \\f \"%bl1\">%", ctx);
            Assert.Equal("True", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcVar Lunits \\f \"%bl1\">%", ctx);
            Assert.Equal("True", mtext.Contents);
        }

        // ---- M1: AcObjProp colour names, missing properties, SPLINE/VIEWPORT, empty text ----

        [Theory]
        [InlineData(1, "red")]
        [InlineData(2, "yellow")]
        [InlineData(3, "green")]
        [InlineData(4, "cyan")]
        [InlineData(5, "blue")]
        [InlineData(6, "magenta")]
        [InlineData(7, "white")]
        [InlineData(8, "8")]
        [InlineData(255, "255")]
        public void M1_AcObjPropColorUsesLowercaseNamesForAci1To7(short aci, string expected)
        {
            CadDocument doc = NewDrawing();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0))
            {
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, aci),
            };
            doc.Database.ModelSpace.AppendEntity(line);
            DxfMText mtext = AddMText(doc);

            CadFields.Set(
                mtext,
                "%<\\AcObjProp Object(%<\\_ObjId " + DecHandle(line) + ">%).Color>%",
                DemandContext(doc)
            );
            Assert.Equal(expected, mtext.Contents);
        }

        [Fact]
        public void M1_AcObjPropSupportsTransparencyPlotStyleNameMTextContentsArcEndpointsAndEmptyDashes()
        {
            CadDocument doc = NewDrawing();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0))
            {
                Transparency = new DxfTransparency(127),
            };
            doc.Database.ModelSpace.AppendEntity(line);

            var lineByLayer = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0));
            doc.Database.ModelSpace.AppendEntity(lineByLayer);

            var arc = new DxfArc(new GeoPoint3(0, 0, 0), 10.0, 0.0, Math.PI / 2.0);
            doc.Database.ModelSpace.AppendEntity(arc);

            var srcMText = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 5.0,
                Contents = "HelloMText",
            };
            doc.Database.ModelSpace.AppendEntity(srcMText);

            var emptyMText = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 5.0,
                Contents = string.Empty,
            };
            doc.Database.ModelSpace.AppendEntity(emptyMText);

            var dimBlock = new DxfBlockTableRecord { Name = "DimBlk1" };
            doc.Database.BlockTable.Add(dimBlock);
            var dim = new DxfRotatedDimension(
                0.0,
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(30, 0, 0),
                new GeoPoint3(15, 10, 0),
                string.Empty,
                null
            )
            {
                DimBlock = dimBlock,
            };
            doc.Database.ModelSpace.AppendEntity(dim);

            DxfMText host = AddMText(doc);
            CadFieldContext ctx = DemandContext(doc);

            CadFields.Set(
                host,
                "%<\\AcObjProp Object(%<\\_ObjId " + DecHandle(lineByLayer) + ">%).Transparency>%",
                ctx
            );
            Assert.Equal("ByLayer", host.Contents);

            CadFields.Set(host, "%<\\AcObjProp Object(%<\\_ObjId " + DecHandle(line) + ">%).Transparency>%", ctx);
            Assert.Equal("50", host.Contents);

            CadFields.Set(
                host,
                "%<\\AcObjProp Object(%<\\_ObjId " + DecHandle(lineByLayer) + ">%).PlotStyleName>%",
                ctx
            );
            Assert.Equal("ByColor", host.Contents);

            CadFields.Set(host, "%<\\AcObjProp Object(%<\\_ObjId " + DecHandle(srcMText) + ">%).Contents>%", ctx);
            Assert.Equal("HelloMText", host.Contents);

            CadFields.Set(
                host,
                "%<\\AcObjProp Object(%<\\_ObjId " + DecHandle(arc) + ">%).StartPoint \\f \"%pt3%lu2%pr1\">%",
                ctx
            );
            Assert.Equal("10.0, 0.0", host.Contents);

            CadFields.Set(
                host,
                "%<\\AcObjProp Object(%<\\_ObjId " + DecHandle(arc) + ">%).EndPoint \\f \"%pt3%lu2%pr1\">%",
                ctx
            );
            Assert.Equal("0.0, 10.0", host.Contents);

            // Empty string properties evaluate to "----" in AutoCAD 2021.
            CadFields.Set(host, "%<\\AcObjProp Object(%<\\_ObjId " + DecHandle(emptyMText) + ">%).Contents>%", ctx);
            Assert.Equal("----", host.Contents);

            CadFields.Set(host, "%<\\AcObjProp Object(%<\\_ObjId " + DecHandle(dim) + ">%).TextOverride>%", ctx);
            Assert.Equal("----", host.Contents);
        }

        [Fact]
        public void M1_AcObjPropSupportsSplineAndViewportProperties()
        {
            CadDocument doc = NewDrawing();
            // AutoCAD 2021 probe spline (fd62a-acad/measure.dxf: (command "_.SPLINE" "0,0" "10,10" "20,0" "" "" "")):
            // 5 control points, 9 chord knots, Area = 125.00.
            double chord = Math.Sqrt(200.0);
            var spline = new DxfSpline(
                3,
                false,
                false,
                false,
                new[]
                {
                    new GeoPoint3(0.0, 0.0, 0.0),
                    new GeoPoint3(10.0 / 3.0, 5.0, 0.0),
                    new GeoPoint3(10.0, 15.0, 0.0),
                    new GeoPoint3(50.0 / 3.0, 5.0, 0.0),
                    new GeoPoint3(20.0, 0.0, 0.0),
                },
                new[] { 0.0, 0.0, 0.0, 0.0, chord, 2.0 * chord, 2.0 * chord, 2.0 * chord, 2.0 * chord },
                null,
                1E-10,
                1E-10
            );
            doc.Database.ModelSpace.AppendEntity(spline);

            DxfLayout layout1 = doc.Database.Layouts.First(l => l.LayoutName == "Layout1");
            var vp = new DxfViewport
            {
                CenterPoint = new GeoPoint3(60, 35, 0),
                Width = 100.0,
                Height = 50.0,
                ViewHeight = 25.0,
                On = true,
                Locked = false,
            };
            layout1.BlockTableRecord.AppendEntity(vp);

            DxfMText host = AddMText(doc);
            CadFieldContext ctx = DemandContext(doc);
            string spId = DecHandle(spline);
            string vpId = DecHandle(vp);

            CadFields.Set(host, "%<\\AcObjProp Object(%<\\_ObjId " + spId + ">%).Degree>%", ctx);
            Assert.Equal("3", host.Contents);

            CadFields.Set(host, "%<\\AcObjProp Object(%<\\_ObjId " + spId + ">%).Closed>%", ctx);
            Assert.Equal("0", host.Contents);

            CadFields.Set(host, "%<\\AcObjProp Object(%<\\_ObjId " + spId + ">%).Area \\f \"%lu2%pr2\">%", ctx);
            Assert.Equal("125.00", host.Contents);

            CadFields.Set(host, "%<\\AcObjProp Object(%<\\_ObjId " + spId + ">%).NumberOfControlPoints>%", ctx);
            Assert.Equal("5", host.Contents);

            CadFields.Set(host, "%<\\AcObjProp Object(%<\\_ObjId " + vpId + ">%).Width \\f \"%lu2%pr2\">%", ctx);
            Assert.Equal("100.00", host.Contents);

            CadFields.Set(host, "%<\\AcObjProp Object(%<\\_ObjId " + vpId + ">%).Height \\f \"%lu2%pr2\">%", ctx);
            Assert.Equal("50.00", host.Contents);

            CadFields.Set(host, "%<\\AcObjProp Object(%<\\_ObjId " + vpId + ">%).CustomScale \\f \"%lu2%pr2\">%", ctx);
            Assert.Equal("2.00", host.Contents);

            CadFields.Set(host, "%<\\AcObjProp Object(%<\\_ObjId " + vpId + ">%).Center \\f \"%pt3%lu2%pr1\">%", ctx);
            Assert.Equal("60.0, 35.0", host.Contents);

            CadFields.Set(host, "%<\\AcObjProp Object(%<\\_ObjId " + vpId + ">%).ViewportOn>%", ctx);
            Assert.Equal("1", host.Contents);

            CadFields.Set(host, "%<\\AcObjProp Object(%<\\_ObjId " + vpId + ">%).DisplayLocked>%", ctx);
            Assert.Equal("0", host.Contents);
        }

        // ---- M2: CustomDP, PlotDeviceName/DeviceName, PlotDate ----

        [Fact]
        public void M2_CustomDrawingPropertiesEvaluateCaseInsensitivelyWithSpacesAndEmptyDashes()
        {
            CadDocument doc = NewDrawing();
            var builder = new DxfDatabaseSummaryInfoBuilder();
            builder.CustomPropertyTable.Add(new KeyValuePair<string, string>("ProjectNo", "P-01"));
            builder.CustomPropertyTable.Add(new KeyValuePair<string, string>("EmptyProp", string.Empty));
            builder.CustomPropertyTable.Add(new KeyValuePair<string, string>("My Prop", "Space Val"));
            doc.Database.SummaryInfo = builder.ToDatabaseSummaryInfo();

            DxfMText host = AddMText(doc);
            CadFieldContext ctx = DemandContext(doc);

            CadFields.Set(host, "%<\\AcVar CustomDP.ProjectNo>%", ctx);
            Assert.Equal("P-01", host.Contents);

            CadFields.Set(host, "%<\\AcVar customdp.projectno \\f \"%tc2\">%", ctx);
            Assert.Equal("p-01", host.Contents);

            CadFields.Set(host, "%<\\AcVar CustomDP.EmptyProp>%", ctx);
            Assert.Equal("----", host.Contents);

            CadFields.Set(host, "%<\\AcVar CustomDP.NoSuch>%", ctx);
            Assert.Equal("####", host.Contents);

            CadFields.Set(host, "%<\\AcVar CustomDP.My Prop \\f \"%tc1\">%", ctx);
            Assert.Equal("SPACE VAL", host.Contents);
        }

        [Fact]
        public void M2_PlotDeviceNameAndDeviceNameAndPlotDateMatchAutoCAD2021()
        {
            CadDocument doc = NewDrawing();
            DxfMText host = AddMText(doc);
            CadFieldContext demand = DemandContext(doc);

            // AutoCAD 2021: PlotDeviceName is not a valid AcVar (returns ####); DeviceName is the plotter variable ("None" until set).
            CadFields.Set(host, "%<\\AcVar PlotDeviceName>%", demand);
            Assert.Equal("####", host.Contents);

            CadFields.Set(host, "%<\\AcVar DeviceName>%", demand);
            Assert.Equal("None", host.Contents);

            DxfLayout model = doc.Database.Layouts.First(l => l.LayoutName == "Model");
            model.PlotConfigurationName = "Microsoft Print to PDF";
            CadFields.Set(host, "%<\\AcVar DeviceName>%", demand);
            Assert.Equal("Microsoft Print to PDF", host.Contents);

            // PlotDate: "----" before plotting, evaluated to plot date during Plot, and preserved across Regen.
            CadFields.Set(host, "%<\\AcVar PlotDate \\f \"yyyy-MM-dd\">%", demand);
            Assert.Equal("----", host.Contents);

            var plotCtx = new CadFieldContext(doc, CadFieldContexts.Plot)
            {
                Now = new DateTime(2026, 12, 9, 10, 30, 0),
                Culture = English,
            };
            Assert.True(CadFields.Update(host, plotCtx));
            Assert.Equal("2026-12-09", host.Contents);

            var regenCtx = new CadFieldContext(doc, CadFieldContexts.Regen)
            {
                Now = new DateTime(2027, 1, 1, 0, 0, 0),
                Culture = English,
            };
            CadFields.Update(host, regenCtx);
            Assert.Equal("2026-12-09", host.Contents);
        }

        // ---- M3: %th == %ds suppression & AcExpr division is always real ----

        [Fact]
        public void M3_ThousandsSeparatorIsSuppressedWhenEqualToDecimalSeparator()
        {
            CadDocument doc = NewDrawing();
            DxfMText host = AddMText(doc);
            CadFieldContext ctx = DemandContext(doc);

            CadFields.Set(host, "%<\\AcExpr (1234567.89) \\f \"%lu2%pr2%th1%ds44\">%", ctx);
            Assert.Equal("1234567,89", host.Contents);

            CadFields.Set(host, "%<\\AcExpr (1234567.89) \\f \"%lu2%pr2%th44%ds44\">%", ctx);
            Assert.Equal("1234567,89", host.Contents);

            CadFields.Set(host, "%<\\AcExpr (1234567.89) \\f \"%lu2%pr2%th46%ds46\">%", ctx);
            Assert.Equal("1234567.89", host.Contents);

            CadFields.Set(host, "%<\\AcExpr (1234567.89) \\f \"%lu2%pr2%th1\">%", ctx);
            Assert.Equal("1,234,567.89", host.Contents);

            CadFields.Set(host, "%<\\AcExpr (1234567.89) \\f \"%lu2%pr2%th46%ds44\">%", ctx);
            Assert.Equal("1.234.567,89", host.Contents);
        }

        [Fact]
        public void M3_AcExprDivisionAlwaysProducesRealNumberType()
        {
            CadDocument doc = NewDrawing();
            DxfMText host = AddMText(doc);
            CadFieldContext ctx = DemandContext(doc);

            CadFields.Set(host, "%<\\AcExpr (8/2)>%", ctx);
            Assert.Equal("4.000000", host.Contents);

            CadFields.Set(host, "%<\\AcExpr (2+3)>%", ctx);
            Assert.Equal("5", host.Contents);
        }
    }
}
