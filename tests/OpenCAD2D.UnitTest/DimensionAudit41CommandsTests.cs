using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for the dimension-command rows of audit41 (package dim41b: rows 6, 7, 8, 10, 11, 12, 13, 15),
    /// verified against AutoCAD 2021 headless accoreconsole.
    /// </summary>
    public class DimensionAudit41CommandsTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static int? DimjustOverride(DxfDimension dimension)
        {
            IReadOnlyList<DxfTypedValue> xdata = dimension.GetXDataForApplication("ACAD");

            if (xdata == null)
            {
                return null;
            }

            for (int i = 0; i + 1 < xdata.Count; i++)
            {
                if (xdata[i].TypeCode == 1070 && xdata[i].Value.Trim() == "280")
                {
                    return int.Parse(xdata[i + 1].Value.Trim(), System.Globalization.CultureInfo.InvariantCulture);
                }
            }

            return null;
        }

        [Fact]
        public void Row06_DimTEdit_HomeResetsTextRotation_LeftRightCenterUseDimjustOnLinearAngularArcAndRadial()
        {
            // 1. Linear L->R: Left sets DIMJUST=1 with UsingDefaultTextPosition=true, Right sets 2, Center removes override
            // while keeping TextRotation; Home resets TextRotation to 0 without clearing DIMJUST.
            CadDocument doc = Blank();
            CadCommandSession s = Start(doc, "DLI", P(0, 0), P(100, 0), P(50, 20));
            string lin = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace)).Handle;

            Run(s, "DIMTEDIT", new[] { lin }, "Left");
            DxfRotatedDimension d = Entity<DxfRotatedDimension>(doc, lin);
            Assert.True(d.UsingDefaultTextPosition);
            Assert.Equal(1, DimjustOverride(d));
            Assert.True(d.TextPosition.X < 50.0);

            Run(s, "DIMTEDIT", new[] { lin }, "Right");
            d = Entity<DxfRotatedDimension>(doc, lin);
            Assert.True(d.UsingDefaultTextPosition);
            Assert.Equal(2, DimjustOverride(d));
            Assert.True(d.TextPosition.X > 50.0);

            Run(s, "DIMTEDIT", new[] { lin }, "Angle", "45");
            Assert.Equal(Math.PI / 4.0, Entity<DxfRotatedDimension>(doc, lin).TextRotation, 6);

            // Center clears DIMJUST override back to 0 but preserves TextRotation.
            Run(s, "DIMTEDIT", new[] { lin }, "Center");
            d = Entity<DxfRotatedDimension>(doc, lin);
            Assert.True(d.UsingDefaultTextPosition);
            Assert.Null(DimjustOverride(d));
            Assert.Equal(Math.PI / 4.0, d.TextRotation, 6);

            // Home resets TextRotation to 0.
            Run(s, "DIMTEDIT", new[] { lin }, "Home");
            d = Entity<DxfRotatedDimension>(doc, lin);
            Assert.True(d.UsingDefaultTextPosition);
            Assert.Equal(0.0, d.TextRotation, 9);

            // 2. Linear R->L reverses DIMJUST so Left stays visually left (DIMJUST=2) and Right stays visually right (1).
            Run(s, "DLI", P(100, 40), P(0, 40), P(50, 60));
            string linRl = All<DxfRotatedDimension>(doc.ModelSpace).Last().Handle;
            Run(s, "DIMTEDIT", new[] { linRl }, "Left");
            d = Entity<DxfRotatedDimension>(doc, linRl);
            Assert.True(d.UsingDefaultTextPosition);
            Assert.Equal(2, DimjustOverride(d));
            Assert.True(d.TextPosition.X < 50.0);

            // 3. Style with DIMJUST=1: DIMTEDIT Center writes DIMJUST=0 override; Home keeps it.
            doc.Database.DimStyleTable["Standard"].Dimjust = 1;
            StandardCurrent(doc.Database);
            Run(s, "DLI", P(0, 80), P(100, 80), P(50, 100));
            string linJ1 = All<DxfRotatedDimension>(doc.ModelSpace).Last().Handle;
            Run(s, "DIMTEDIT", new[] { linJ1 }, "Center");
            d = Entity<DxfRotatedDimension>(doc, linJ1);
            Assert.Equal(0, DimjustOverride(d));
            Assert.Equal(50.0, d.TextPosition.X, 2);
            doc.Database.DimStyleTable["Standard"].Dimjust = 0;
            StandardCurrent(doc.Database);

            // 4. Angular dimension accepts Left (DIMJUST=1), Right (DIMJUST=2), Center (removes override).
            Run(s, "DAN", Enter, P(100, 0), P(110, 0), P(100, 10), P(105, 5));
            string ang = Assert.Single(All<DxfPoint3AngularDimension>(doc.ModelSpace)).Handle;
            Run(s, "DIMTEDIT", new[] { ang }, "Left");
            DxfPoint3AngularDimension da = Entity<DxfPoint3AngularDimension>(doc, ang);
            Assert.True(da.UsingDefaultTextPosition);
            Assert.Equal(1, DimjustOverride(da));
            Run(s, "DIMTEDIT", new[] { ang }, "Right");
            da = Entity<DxfPoint3AngularDimension>(doc, ang);
            Assert.Equal(2, DimjustOverride(da));
            Run(s, "DIMTEDIT", new[] { ang }, "Center");
            da = Entity<DxfPoint3AngularDimension>(doc, ang);
            Assert.Null(DimjustOverride(da));

            // 5. Arc length dimension accepts Left (DIMJUST=2), Right (DIMJUST=1), Center (removes override), matching AutoCAD 2021.
            Run(s, "ARC", "C", P(150, 0), P(160, 0), P(150, 10));
            string arcHandle = Assert.Single(All<DxfArc>(doc.ModelSpace)).Handle;
            Run(s, "DIMARC", new[] { arcHandle }, P(166, 16));
            string darc = Assert.Single(All<DxfArcDimension>(doc.ModelSpace)).Handle;
            Run(s, "DIMTEDIT", new[] { darc }, "Left");
            DxfArcDimension arcDim = Entity<DxfArcDimension>(doc, darc);
            Assert.True(arcDim.UsingDefaultTextPosition);
            Assert.Equal(2, DimjustOverride(arcDim));
            Run(s, "DIMTEDIT", new[] { darc }, "Right");
            arcDim = Entity<DxfArcDimension>(doc, darc);
            Assert.Equal(1, DimjustOverride(arcDim));
            Run(s, "DIMTEDIT", new[] { darc }, "Center");
            arcDim = Entity<DxfArcDimension>(doc, darc);
            Assert.Null(DimjustOverride(arcDim));

            // 6. Radial dimension accepts Left (DIMJUST=1), Right (DIMJUST=2), Center (removes override).
            Run(s, "CIRCLE", P(200, 0), "10");
            string circleHandle = Assert.Single(All<DxfCircle>(doc.ModelSpace)).Handle;
            Run(s, "DIMRADIUS", new[] { circleHandle }, P(215, 0));
            string rad = Assert.Single(All<DxfRadialDimension>(doc.ModelSpace)).Handle;
            Run(s, "DIMTEDIT", new[] { rad }, "Left");
            DxfRadialDimension dr = Entity<DxfRadialDimension>(doc, rad);
            Assert.True(dr.UsingDefaultTextPosition);
            Assert.Equal(1, DimjustOverride(dr));
            Run(s, "DIMTEDIT", new[] { rad }, "Center");
            dr = Entity<DxfRadialDimension>(doc, rad);
            Assert.Null(DimjustOverride(dr));

            // 7. Ordinate dimension: Home resets TextRotation to 0; Left/Right/Center refuse with "Cannot justify text.".
            Run(s, "DIMORDINATE", P(50, 10), P(50, 20));
            string ord = Assert.Single(All<DxfOrdinateDimension>(doc.ModelSpace)).Handle;
            Run(s, "DIMTEDIT", new[] { ord }, "Angle", "45");
            Assert.Equal(Math.PI / 4.0, Entity<DxfOrdinateDimension>(doc, ord).TextRotation, 6);
            Run(s, "DIMTEDIT", new[] { ord }, "Home");
            Assert.Equal(0.0, Entity<DxfOrdinateDimension>(doc, ord).TextRotation, 9);

            foreach (string side in new[] { "Left", "Right", "Center" })
            {
                int before = s.History.Count;
                Run(s, "DIMTEDIT", new[] { ord }, side);
                Assert.Contains("Cannot justify text.", s.History.Skip(before));
                Assert.Null(DimjustOverride(Entity<DxfOrdinateDimension>(doc, ord)));
            }

            // 8. UCS Z 180: DIMTEDIT Left/Right on a WCS horizontal dimension follows the dimension's own plane,
            // not the current UCS (AutoCAD 2021 probe5: UCS180_H_L just=1, UCS180_H_R just=2).
            Run(s, "UCS", "Z", "180");
            Run(s, "DIMTEDIT", new[] { lin }, "Left");
            Assert.Equal(1, DimjustOverride(Entity<DxfRotatedDimension>(doc, lin)));
            Run(s, "DIMTEDIT", new[] { lin }, "Right");
            Assert.Equal(2, DimjustOverride(Entity<DxfRotatedDimension>(doc, lin)));
            Run(s, "UCS", "W");

            // 9. Changing DIMJUST leaves unrelated overrides untouched without rewriting every variable (e.g. a
            // loaded dimension whose style holds DIMTXT=0 or carries another override like DIMDEC=1).
            Run(s, "DIMOVERRIDE", "DIMDEC", "1", Enter, new[] { lin }, Enter);
            doc.Database.DimStyleTable["Standard"].Dimtxt = 0.0;
            Run(s, "DIMTEDIT", new[] { lin }, "Left");
            d = Entity<DxfRotatedDimension>(doc, lin);
            Assert.Equal(1, DimjustOverride(d));
            Assert.Equal(1, d.Dimdec);
            Run(s, "DIMTEDIT", new[] { lin }, "Center");
            d = Entity<DxfRotatedDimension>(doc, lin);
            Assert.Null(DimjustOverride(d));
            Assert.Equal(1, d.Dimdec);
        }

        [Fact]
        public void Row07_DimPost_WithPlaceholderSuppressesRadiusAndDiameterPrefix_WhilePlainSuffixKeepsIt()
        {
            CadDocument doc = Blank();
            doc.Database.DimStyleTable["Standard"].Dimzin = 0;
            doc.Database.DimStyleTable["Standard"].Dimdec = 4;
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc, "CIRCLE", P(0, 0), "10");
            string circle = Assert.Single(All<DxfCircle>(doc.ModelSpace)).Handle;

            // 1. DIMPOST = "L=<> mm": suppresses default R / %%c prefix on DIMRADIUS, DIMDIAMETER, DIMJOGGED, and QDIM.
            Run(s, "DIMPOST", "L=<> mm");
            Run(s, "DIMRADIUS", new[] { circle }, P(15, 0));
            DxfRadialDimension rad1 = All<DxfRadialDimension>(doc.ModelSpace).Last();
            Assert.Equal("\\A1;L=10.0000 mm", rad1.DimBlock.OfType<DxfMText>().Single().Contents);
            CadCommands.Redraw(rad1);
            Assert.Equal("\\A1;L=10.0000 mm", rad1.DimBlock.OfType<DxfMText>().Single().Contents);

            Run(s, "DIMDIAMETER", new[] { circle }, P(0, 15));
            DxfDiametricDimension dia1 = All<DxfDiametricDimension>(doc.ModelSpace).Last();
            Assert.Equal("\\A1;L=20.0000 mm", dia1.DimBlock.OfType<DxfMText>().Single().Contents);
            CadCommands.Redraw(dia1);
            Assert.Equal("\\A1;L=20.0000 mm", dia1.DimBlock.OfType<DxfMText>().Single().Contents);

            Run(s, "DIMJOGGED", new[] { circle }, P(2, 2), P(15, 15), P(8, 8));
            DxfRadialDimensionLarge jog1 = All<DxfRadialDimensionLarge>(doc.ModelSpace).Last();
            Assert.Equal("\\A1;L=10.0000 mm", jog1.DimBlock.OfType<DxfMText>().Single().Contents);

            Run(s, "QDIM", new[] { circle }, Enter, "Radius", P(-15, 0));
            DxfRadialDimension qrad = All<DxfRadialDimension>(doc.ModelSpace).Last();
            Assert.Equal("\\A1;L=10.0000 mm", qrad.DimBlock.OfType<DxfMText>().Single().Contents);

            // User text override "dia <>" with DIMPOST = "L=<> mm" produces "dia L=10.0000 mm" / "dia L=20.0000 mm".
            Run(s, "DIMRADIUS", new[] { circle }, "T", "dia <>", P(14, 14));
            Assert.Equal(
                "\\A1;dia L=10.0000 mm",
                All<DxfRadialDimension>(doc.ModelSpace).Last().DimBlock.OfType<DxfMText>().Single().Contents
            );

            // 2. DIMPOST = "<> mm" (empty prefix before <>) and "<>" also suppress R / %%c.
            Run(s, "DIMPOST", "<> mm");
            Run(s, "DIMRADIUS", new[] { circle }, P(15, 0));
            Assert.Equal(
                "\\A1;10.0000 mm",
                All<DxfRadialDimension>(doc.ModelSpace).Last().DimBlock.OfType<DxfMText>().Single().Contents
            );
            Run(s, "DIMDIAMETER", new[] { circle }, P(0, 15));
            Assert.Equal(
                "\\A1;20.0000 mm",
                All<DxfDiametricDimension>(doc.ModelSpace).Last().DimBlock.OfType<DxfMText>().Single().Contents
            );

            Run(s, "DIMPOST", "<>");
            Run(s, "DIMRADIUS", new[] { circle }, P(-15, 0));
            Assert.Equal(
                "\\A1;10.0000",
                All<DxfRadialDimension>(doc.ModelSpace).Last().DimBlock.OfType<DxfMText>().Single().Contents
            );

            // 3. Plain suffix without "<>" keeps R / %%c prefix.
            Run(s, "DIMPOST", "mm");
            Run(s, "DIMRADIUS", new[] { circle }, P(15, 0));
            Assert.Equal(
                "\\A1;R10.0000mm",
                All<DxfRadialDimension>(doc.ModelSpace).Last().DimBlock.OfType<DxfMText>().Single().Contents
            );
            Run(s, "DIMDIAMETER", new[] { circle }, P(0, 15));
            Assert.Equal(
                "\\A1;\u220520.0000mm",
                All<DxfDiametricDimension>(doc.ModelSpace).Last().DimBlock.OfType<DxfMText>().Single().Contents
            );
        }

        [Fact]
        public void Row08_DimRealVariables_RefuseOutOfRangeValuesInSetvarLispAndDimOverride_WithAutoCadMessages()
        {
            CadDocument doc = Blank();
            CadCommandSession s = Start(doc, "DLI", P(0, 0), P(100, 0), P(50, 20));
            string dim = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace)).Handle;

            // 1. Direct command / SETVAR refuses out-of-range real DIM* values with "Cannot set <NAME> to that value."
            // and LISP SetFromLisp returns false.
            var refused = new (string Name, double Bad)[]
            {
                ("DIMTXT", 0.0),
                ("DIMTXT", -1.0),
                ("DIMLFAC", 0.0),
                ("DIMTFAC", 0.0),
                ("DIMTFAC", -1.0),
                ("DIMALTF", 0.0),
                ("DIMALTF", -1.0),
                ("DIMRND", -1.0),
                ("DIMALTRND", -1.0),
                ("DIMASZ", -1.0),
            };

            foreach ((string name, double bad) in refused)
            {
                CadSystemVariable variable = s.Registry.FindVariable(name);
                string before = variable.GetValue(s);
                int count = s.History.Count;
                Run(s, name, bad.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Assert.Contains("Cannot set " + name + " to that value.", s.History.Skip(count));
                Assert.False(s.IsRunning);
                Assert.Equal(before, variable.GetValue(s));
                Assert.False(variable.SetFromLisp(s, bad), name + " should refuse " + bad + " from LISP");
            }

            // Allowed values stay accepted: negative DIMLFAC, negative DIMFXL, zero DIMRND/DIMALTRND/DIMASZ.
            Run(s, "DIMLFAC", "-2", "DIMFXL", "-1", "DIMRND", "0", "DIMALTRND", "0", "DIMASZ", "0");
            Assert.Equal(-2.0, doc.Database.Dimlfac, 9);
            Assert.Equal(-1.0, doc.Database.Dimfxlen, 9);
            Assert.Equal(0.0, doc.Database.Dimrnd, 9);
            Assert.Equal(0.0, doc.Database.Dimaltrnd, 9);
            Assert.Equal(0.0, doc.Database.Dimasz, 9);

            // 2. DIMOVERRIDE uses AutoCAD 2021's exact messages and re-prompts.
            var overrideChecks = new (string Name, string Bad, string Expected, string Good)[]
            {
                ("DIMTXT", "0", "Value must be positive and nonzero.", "3"),
                ("DIMTXT", "-1", "Value must be positive and nonzero.", "3"),
                ("DIMTFAC", "0", "Value must be positive and nonzero.", "0.5"),
                ("DIMTFAC", "-1", "Value must be positive and nonzero.", "0.5"),
                ("DIMALTF", "0", "Value must be positive and nonzero.", "25.4"),
                ("DIMALTF", "-1", "Value must be positive and nonzero.", "25.4"),
                ("DIMLFAC", "0", "Value must be nonzero.", "-2"),
                ("DIMRND", "-1", "Value must be positive.", "0"),
                ("DIMALTRND", "-1", "Value must be positive.", "0"),
            };

            foreach ((string name, string bad, string expected, string good) in overrideChecks)
            {
                int before = s.History.Count;
                Run(s, "DIMOVERRIDE", name, bad);
                Assert.Contains(expected, s.History.Skip(before));
                Assert.StartsWith("Enter new value for dimension variable <", s.PromptText, StringComparison.Ordinal);
                Run(s, good, Enter, new[] { dim }, Enter);
                Assert.False(s.IsRunning);
            }
        }

        [Fact]
        public void Row10_DimRadiusDimDiameterDimArcDimCenter_KeepAskingAfterWrongPickOrMiss_WithAutoCadMessages()
        {
            CadDocument doc = Blank();
            CadCommandSession s = Start(
                doc,
                "LINE",
                P(0, 0),
                P(10, 0),
                Enter,
                "CIRCLE",
                P(30, 0),
                "5",
                "ARC",
                "C",
                P(50, 0),
                P(60, 0),
                P(50, 10)
            );
            string line = Assert.Single(All<DxfLine>(doc.ModelSpace)).Handle;
            string circle = Assert.Single(All<DxfCircle>(doc.ModelSpace)).Handle;
            string arc = Assert.Single(All<DxfArc>(doc.ModelSpace)).Handle;

            // 1. DIMRADIUS: wrong entity re-prompts, miss re-prompts quietly, then valid circle succeeds.
            int before = s.History.Count;
            Run(s, "DIMRADIUS", new[] { line });
            Assert.True(s.IsRunning);
            Assert.Equal("Select arc or circle:", s.PromptText);
            Assert.Contains("Object selected is not a circle or arc.", s.History.Skip(before));
            int beforeMiss = s.History.Count;
            Run(s, P(20, 20));
            Assert.True(s.IsRunning);
            Assert.Equal("Select arc or circle:", s.PromptText);
            Assert.DoesNotContain("Nothing selected.", s.History.Skip(beforeMiss));
            Run(s, new[] { circle }, P(40, 0));
            Assert.False(s.IsRunning);
            Assert.Single(All<DxfRadialDimension>(doc.ModelSpace));

            // 2. DIMDIAMETER: wrong entity re-prompts, miss re-prompts quietly, then valid circle succeeds.
            before = s.History.Count;
            Run(s, "DIMDIAMETER", new[] { line });
            Assert.True(s.IsRunning);
            Assert.Equal("Select arc or circle:", s.PromptText);
            Assert.Contains("Object selected is not a circle or arc.", s.History.Skip(before));
            beforeMiss = s.History.Count;
            Run(s, P(20, 20));
            Assert.True(s.IsRunning);
            Assert.Equal("Select arc or circle:", s.PromptText);
            Assert.DoesNotContain("Nothing selected.", s.History.Skip(beforeMiss));
            Run(s, new[] { circle }, P(40, 5));
            Assert.False(s.IsRunning);
            Assert.Single(All<DxfDiametricDimension>(doc.ModelSpace));

            // 3. DIMARC: wrong entity (line and circle) re-prompts, miss re-prompts quietly, then valid arc succeeds.
            before = s.History.Count;
            Run(s, "DIMARC", new[] { line });
            Assert.True(s.IsRunning);
            Assert.Equal("Select arc or polyline arc segment:", s.PromptText);
            Assert.Contains("Object selected is not an arc or polyline arc segment.", s.History.Skip(before));
            Run(s, (object)new[] { circle });
            Assert.True(s.IsRunning);
            Assert.Equal("Select arc or polyline arc segment:", s.PromptText);
            beforeMiss = s.History.Count;
            Run(s, P(20, 20));
            Assert.True(s.IsRunning);
            Assert.Equal("Select arc or polyline arc segment:", s.PromptText);
            Assert.DoesNotContain("Nothing selected.", s.History.Skip(beforeMiss));
            Run(s, new[] { arc }, P(66, 16));
            Assert.False(s.IsRunning);
            Assert.Single(All<DxfArcDimension>(doc.ModelSpace));

            // 4. DIMCENTER: wrong entity re-prompts, miss writes "No Object Found." and re-prompts, then valid circle draws mark.
            int linesBefore = All<DxfLine>(doc.ModelSpace).Count;
            before = s.History.Count;
            Run(s, "DIMCENTER", new[] { line });
            Assert.True(s.IsRunning);
            Assert.Equal("Select arc or circle:", s.PromptText);
            Assert.Contains("Object selected is not a circle or arc.", s.History.Skip(before));
            beforeMiss = s.History.Count;
            Run(s, P(20, 20));
            Assert.True(s.IsRunning);
            Assert.Equal("Select arc or circle:", s.PromptText);
            Assert.Contains("No Object Found.", s.History.Skip(beforeMiss));
            Run(s, (object)new[] { circle });
            Assert.False(s.IsRunning);
            Assert.True(All<DxfLine>(doc.ModelSpace).Count > linesBefore);

            // 5. DIMJOGGED: miss re-prompts quietly (no message written, matching AutoCAD 2021), then valid circle succeeds.
            Run(s, "DIMJOGGED");
            Assert.Equal("Select arc or circle:", s.PromptText);
            beforeMiss = s.History.Count;
            Run(s, P(20, 20));
            Assert.True(s.IsRunning);
            Assert.Equal("Select arc or circle:", s.PromptText);
            Assert.DoesNotContain("No Object Found.", s.History.Skip(beforeMiss));
            Assert.DoesNotContain("Nothing selected.", s.History.Skip(beforeMiss));
            Run(s, new[] { circle }, P(31, 1), P(40, 10), P(35, 5));
            Assert.False(s.IsRunning);
            Assert.Single(All<DxfRadialDimensionLarge>(doc.ModelSpace));
        }

        [Fact]
        public void Row11_QDimStaggered_AlternatesDimjustTwoAndOneOnOuterNestedDimensions()
        {
            CadDocument doc = Blank();
            CadCommandSession s = Start(doc);
            double[] xs = { 0, 20, 40, 60, 120, 140, 160, 180 };

            foreach (double x in xs)
            {
                Run(s, "LINE", P(x, 0), P(x, 10), Enter);
            }

            string[] lines = All<DxfLine>(doc.ModelSpace).Select(l => l.Handle).ToArray();
            Run(s, "QDIM", lines, Enter, "Staggered", P(90, 30));

            List<DxfRotatedDimension> dims = All<DxfRotatedDimension>(doc.ModelSpace);
            Assert.Equal(4, dims.Count);

            // AutoCAD 2021 (probe1 STAG8_UP): innermost centred (no DIMJUST override), then alternating 2, 1, 2.
            Assert.Null(DimjustOverride(dims[0]));
            Assert.Equal(90.0, dims[0].TextPosition.X, 1);

            Assert.Equal(2, DimjustOverride(dims[1]));
            Assert.True(dims[1].TextPosition.X > 90.0);

            Assert.Equal(1, DimjustOverride(dims[2]));
            Assert.True(dims[2].TextPosition.X < 90.0);

            Assert.Equal(2, DimjustOverride(dims[3]));
            Assert.True(dims[3].TextPosition.X > 90.0);
        }

        [Fact]
        public void Row12_DimOrdinate_RefusesInvalidPoints_WritesNonAssociativeNotice_AndOffersNonNegativeTextDefault()
        {
            CadDocument doc = Blank();
            doc.Database.DimStyleTable["Standard"].Dimzin = 0;
            doc.Database.DimStyleTable["Standard"].Dimdec = 4;
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc);

            // 1. Both point prompts refuse invalid text with "Invalid point input." and unsnapped feature writes
            // "Non-associative dimension created." under DIMASSOC=2.
            int before = s.History.Count;
            Run(s, "DIMORDINATE", "abc");
            Assert.Contains("Invalid point input.", s.History.Skip(before));
            Assert.Equal("Specify feature location:", s.PromptText);

            before = s.History.Count;
            Run(s, P(-12.5, -7.25));
            Assert.Contains("Non-associative dimension created.", s.History.Skip(before));
            Assert.Equal("Specify leader endpoint or [Xdatum/Ydatum/Mtext/Text/Angle]:", s.PromptText);

            before = s.History.Count;
            Run(s, "abc");
            Assert.Contains("Invalid point input.", s.History.Skip(before));
            Assert.Equal("Specify leader endpoint or [Xdatum/Ydatum/Mtext/Text/Angle]:", s.PromptText);

            // 2. Negative feature coordinates offer non-negative default text for Xdatum and Ydatum (and under DIMLFAC=2).
            Run(s, "X", "T");
            Assert.Equal("Enter dimension text <12.5000>:", s.PromptText);
            Run(s, Enter, "Y", "T");
            Assert.Equal("Enter dimension text <7.2500>:", s.PromptText);
            Run(s, Enter, P(-25, -7.25));
            Assert.False(s.IsRunning);

            Run(s, "DIMLFAC", "2", "DIMORDINATE", P(-12.5, -7.25), "X", "T");
            Assert.Equal("Enter dimension text <25.0000>:", s.PromptText);
            s.Escape();

            // 3. Under DIMASSOC=1, no "Non-associative dimension created." notice is written.
            doc.Database.DimAssoc = 1;
            before = s.History.Count;
            Run(s, "DIMORDINATE", P(10, 20), P(10, 30));
            Assert.DoesNotContain("Non-associative dimension created.", s.History.Skip(before));
        }

        [Fact]
        public void Row13_SetvarAndDimOverride_DimadecMinusOne_ResolvesImmediatelyToCurrentDimdec()
        {
            CadDocument doc = Blank();
            doc.Database.DimStyleTable["Standard"].Dimazin = 0;
            doc.Database.DimStyleTable["Standard"].Dimzin = 0;
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc);

            // 1. SETVAR / direct command: DIMDEC=3 then DIMADEC=-1 resolves immediately to 3; changing DIMDEC=1 keeps 3.
            Run(s, "DIMDEC", "3", "DIMADEC", "-1");
            Assert.Equal(3, doc.Database.Dimadec);
            Run(s, "DIMDEC", "1");
            Assert.Equal(3, doc.Database.Dimadec);

            Run(s, "DIMANGULAR", Enter, P(0, 0), P(10, 0), P(10, 10), P(12, 5));
            DxfPoint3AngularDimension ang = Assert.Single(All<DxfPoint3AngularDimension>(doc.ModelSpace));
            Assert.Equal("\\A1;45.000°", ang.DimBlock.OfType<DxfMText>().Single().Contents);

            // 2. LISP SetFromLisp also resolves -1 immediately to current DIMDEC (1).
            CadSystemVariable dimadec = s.Registry.FindVariable("DIMADEC");
            Assert.True(dimadec.SetFromLisp(s, -1));
            s.CloseGroup();
            Assert.Equal(1, doc.Database.Dimadec);

            // 3. DIMOVERRIDE DIMADEC -1 resolves immediately to current DIMDEC (3).
            Run(s, "DIMDEC", "3", "DIMOVERRIDE", "DIMADEC", "-1", Enter, new[] { ang.Handle }, Enter);
            Assert.Equal(3, Entity<DxfPoint3AngularDimension>(doc, ang.Handle).Dimadec);
        }

        [Fact]
        public void Row15_DimensionPromptsAndMessages_MatchAutoCad2021()
        {
            CadDocument doc = Blank();
            doc.Database.DimStyleTable["Standard"].Dimzin = 0;
            doc.Database.DimStyleTable["Standard"].Dimdec = 4;
            doc.Database.DimStyleTable["Standard"].Dimadec = 0;
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc, "LINE", P(200, 200), P(220, 200), Enter);
            string line = Assert.Single(All<DxfLine>(doc.ModelSpace)).Handle;

            // 1. DIMLINEAR: origin prompts refuse with "Invalid point input.", Angle & Rotated refuse with "Invalid Input.",
            // and Text override echoes the measured value ("Dimension text = 10.0000"), not the override text.
            int before = s.History.Count;
            Run(s, "DIMLINEAR", "abc");
            Assert.Contains("Invalid point input.", s.History.Skip(before));
            before = s.History.Count;
            Run(s, P(0, 0), "abc");
            Assert.Contains("Invalid point input.", s.History.Skip(before));
            before = s.History.Count;
            Run(s, P(10, 0), "A", "abc");
            Assert.Contains("Invalid Input.", s.History.Skip(before));
            Assert.Equal("Specify angle of dimension text:", s.PromptText);
            before = s.History.Count;
            Run(s, "0", "R", "abc");
            Assert.Contains("Invalid Input.", s.History.Skip(before));
            Assert.Equal("Specify angle of dimension line <0>:", s.PromptText);
            before = s.History.Count;
            Run(s, "0", "T", "CustomText", P(5, 5));
            Assert.False(s.IsRunning);
            Assert.Contains("Dimension text = 10.0000", s.History.Skip(before));
            Assert.DoesNotContain("Dimension text = CustomText", s.History.Skip(before));
            DxfRotatedDimension lin = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            Assert.Equal("\\A1;CustomText", lin.DimBlock.OfType<DxfMText>().Single().Contents);

            // 2. DIMALIGNED: origin prompts refuse with "Invalid point input.", Angle with "Invalid Input.",
            // and Text override echoes measured value.
            before = s.History.Count;
            Run(s, "DIMALIGNED", "abc");
            Assert.Contains("Invalid point input.", s.History.Skip(before));
            before = s.History.Count;
            Run(s, P(0, 0), "abc");
            Assert.Contains("Invalid point input.", s.History.Skip(before));
            before = s.History.Count;
            Run(s, P(10, 0), "A", "abc");
            Assert.Contains("Invalid Input.", s.History.Skip(before));
            before = s.History.Count;
            Run(s, "0", "T", "AlignedCustom", P(5, 8));
            Assert.False(s.IsRunning);
            Assert.Contains("Dimension text = 10.0000", s.History.Skip(before));

            // 3. DIMANGULAR 3-point: vertex/endpoint prompts refuse with "Invalid point input.", unsnapped points write
            // "Non-associative dimension created.", Angle refuses with "Invalid Input.", Text override echoes measured angle.
            before = s.History.Count;
            Run(s, "DIMANGULAR", Enter, "abc");
            Assert.Contains("Invalid point input.", s.History.Skip(before));
            before = s.History.Count;
            Run(s, P(0, 0), "abc");
            Assert.Contains("Invalid point input.", s.History.Skip(before));
            before = s.History.Count;
            Run(s, P(10, 0), "abc");
            Assert.Contains("Invalid point input.", s.History.Skip(before));
            before = s.History.Count;
            Run(s, P(0, 10));
            Assert.Contains("Non-associative dimension created.", s.History.Skip(before));
            before = s.History.Count;
            Run(s, "A", "abc");
            Assert.Contains("Invalid Input.", s.History.Skip(before));
            before = s.History.Count;
            Run(s, "0", "T", "AngCustom", P(5, 5));
            Assert.False(s.IsRunning);
            Assert.Contains("Dimension text = 90", s.History.Skip(before));

            // 4. DIMEDIT Rotate 0 (and 360) writes "Assigning default text angle." and invalid angle re-prompts.
            before = s.History.Count;
            Run(s, "DIMEDIT", "R", "abc");
            Assert.True(s.IsRunning);
            Assert.Contains("Requires valid numeric angle or two points.", s.History.Skip(before));
            before = s.History.Count;
            Run(s, "0", new[] { lin.Handle }, Enter);
            Assert.Contains("Assigning default text angle.", s.History.Skip(before));

            before = s.History.Count;
            Run(s, "DIMEDIT", "R", "360", new[] { lin.Handle }, Enter);
            Assert.Contains("Assigning default text angle.", s.History.Skip(before));

            // 5. DIMTEDIT loops on wrong pick ("Selected object is not a dimension.") and miss ("No object selected."),
            // Angle refuses invalid input with "Invalid Input." and writes "Assigning default text angle." on 0/360.
            before = s.History.Count;
            Run(s, "DIMTEDIT", new[] { line });
            Assert.True(s.IsRunning);
            Assert.Equal("Select dimension:", s.PromptText);
            Assert.Contains("Selected object is not a dimension.", s.History.Skip(before));
            before = s.History.Count;
            Run(s, P(250, 250));
            Assert.True(s.IsRunning);
            Assert.Equal("Select dimension:", s.PromptText);
            Assert.Contains("No object selected.", s.History.Skip(before));
            before = s.History.Count;
            Run(s, new[] { lin.Handle }, "A", "abc");
            Assert.True(s.IsRunning);
            Assert.Contains("Invalid Input.", s.History.Skip(before));
            Assert.Equal("Specify angle for dimension text:", s.PromptText);
            before = s.History.Count;
            Run(s, "0");
            Assert.False(s.IsRunning);
            Assert.Contains("Assigning default text angle.", s.History.Skip(before));
        }
    }
}
