using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for fix3-fu12: radius/diameter/jogged dimension prefix placement through
    /// <c>DxfDimFormat.Text(..., prefix)</c> (alternate units, DIMPOST/DIMAPOST, stacked tolerances, overrides and
    /// Properties Text override), and <c>DIMADEC = -1</c> resolution in <c>SETVAR</c>, saved styles and variable help,
    /// matched against AutoCAD 2021 headless <c>accoreconsole</c>.
    /// </summary>
    public class DimensionPrefixAndDimadecFollowUpTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static string BlockMText(DxfDimension dimension) =>
            Assert.Single(dimension.DimBlock.OfType<DxfMText>()).Contents;

        [Fact]
        public void RadialDiameterAndJogged_WithDimaltAndDimpost_MatchAutoCad2021OnCreateAndRedraw()
        {
            CadDocument doc = Blank();
            DxfDimStyleTableRecord std = doc.Database.DimStyleTable["Standard"];
            std.Dimzin = 0;
            std.Dimdec = 2;
            std.Dimalt = true;
            std.Dimaltf = 25.4;
            std.Dimaltd = 2;
            std.Dimaltz = 0;
            std.Dimtol = false;
            std.Dimlim = false;
            std.Dimpost = string.Empty;
            std.Dimapost = string.Empty;
            StandardCurrent(doc.Database);

            CadCommandSession s = Start(doc, "CIRCLE", P(0, 0), "25");
            string circle = Assert.Single(All<DxfCircle>(doc.ModelSpace)).Handle;

            // 1. DIMALT=1, DIMPOST="", DIMAPOST="": prefix goes on both primary and alternate.
            Run(s, "DIMRADIUS", new[] { circle }, P(40, 10));
            DxfRadialDimension rad = All<DxfRadialDimension>(doc.ModelSpace).Last();
            Assert.Equal(string.Empty, rad.DimensionText);
            Assert.Equal("\\A1;R25.00 [R635.00]", BlockMText(rad));
            CadCommands.Redraw(rad);
            Assert.Equal("\\A1;R25.00 [R635.00]", BlockMText(rad));

            Run(s, "DIMDIAMETER", new[] { circle }, P(40, 10));
            DxfDiametricDimension dia = All<DxfDiametricDimension>(doc.ModelSpace).Last();
            Assert.Equal(string.Empty, dia.DimensionText);
            Assert.Equal("\\A1;\u220550.00 [\u22051270.00]", BlockMText(dia));
            CadCommands.Redraw(dia);
            Assert.Equal("\\A1;\u220550.00 [\u22051270.00]", BlockMText(dia));

            Run(s, "DIMJOGGED", new[] { circle }, P(10, 5), P(40, 10), P(20, 5));
            DxfRadialDimensionLarge jog = All<DxfRadialDimensionLarge>(doc.ModelSpace).Last();
            Assert.Equal(string.Empty, jog.DimensionText);
            Assert.Equal("\\A1;R25.00 [R635.00]", BlockMText(jog));
            CadCommands.Redraw(jog);
            Assert.Equal("\\A1;R25.00 [R635.00]", BlockMText(jog));

            // 2. DIMPOST="R<>", DIMAPOST="": primary uses DIMPOST (no duplicate RR), alternate keeps R.
            Run(s, "DIMPOST", "R<>");
            Run(s, "DIMRADIUS", new[] { circle }, P(40, 10));
            Assert.Equal("\\A1;R25.00 [R635.00]", BlockMText(All<DxfRadialDimension>(doc.ModelSpace).Last()));

            // 3. DIMPOST="P<>S", DIMAPOST="": primary uses DIMPOST, alternate still gets R / %%c.
            Run(s, "DIMPOST", "P<>S");
            Run(s, "DIMRADIUS", new[] { circle }, P(40, 10));
            DxfRadialDimension radPs = All<DxfRadialDimension>(doc.ModelSpace).Last();
            Assert.Equal("\\A1;P25.00S [R635.00]", BlockMText(radPs));
            CadCommands.Redraw(radPs);
            Assert.Equal("\\A1;P25.00S [R635.00]", BlockMText(radPs));

            Run(s, "DIMDIAMETER", new[] { circle }, P(40, 10));
            DxfDiametricDimension diaPs = All<DxfDiametricDimension>(doc.ModelSpace).Last();
            Assert.Equal("\\A1;P50.00S [\u22051270.00]", BlockMText(diaPs));
            CadCommands.Redraw(diaPs);
            Assert.Equal("\\A1;P50.00S [\u22051270.00]", BlockMText(diaPs));

            // 4. Pure suffixes DIMPOST="mm", DIMAPOST="in": both primary and alternate keep R / %%c.
            Run(s, "DIMPOST", "mm", "DIMAPOST", "in");
            Run(s, "DIMRADIUS", new[] { circle }, P(40, 10));
            Assert.Equal("\\A1;R25.00mm [R635.00in]", BlockMText(All<DxfRadialDimension>(doc.ModelSpace).Last()));
            Run(s, "DIMDIAMETER", new[] { circle }, P(40, 10));
            Assert.Equal(
                "\\A1;\u220550.00mm [\u22051270.00in]",
                BlockMText(All<DxfDiametricDimension>(doc.ModelSpace).Last())
            );

            // 5. DIMPOST="P<>S", DIMAPOST="A[]B": placeholders suppress kind prefix on both primary and alternate.
            Run(s, "DIMPOST", "P<>S", "DIMAPOST", "A[]B");
            Run(s, "DIMRADIUS", new[] { circle }, P(40, 10));
            Assert.Equal("\\A1;P25.00S [A635.00B]", BlockMText(All<DxfRadialDimension>(doc.ModelSpace).Last()));
            Run(s, "DIMDIAMETER", new[] { circle }, P(40, 10));
            Assert.Equal("\\A1;P50.00S [A1270.00B]", BlockMText(All<DxfDiametricDimension>(doc.ModelSpace).Last()));
        }

        [Fact]
        public void RadialAndDiameter_WithTolerancesAndAlternateAndOverrides_PlacePrefixAfterAlignmentCode()
        {
            CadDocument doc = Blank();
            DxfDimStyleTableRecord std = doc.Database.DimStyleTable["Standard"];
            std.Dimzin = 0;
            std.Dimdec = 2;
            std.Dimtxt = 0.18;
            std.Dimscale = 1.0;
            std.Dimtfac = 1.0;
            std.Dimtol = true;
            std.Dimtp = 0.1;
            std.Dimtm = 0.2;
            std.Dimtolj = 1;
            std.Dimtdec = 2;
            std.Dimtzin = 0;
            std.Dimalt = true;
            std.Dimaltf = 25.4;
            std.Dimaltd = 2;
            std.Dimaltz = 0;
            std.Dimalttd = 2;
            std.Dimalttz = 0;
            std.Dimpost = string.Empty;
            std.Dimapost = string.Empty;
            StandardCurrent(doc.Database);

            CadCommandSession s = Start(doc, "CIRCLE", P(0, 0), "25");
            string circle = Assert.Single(All<DxfCircle>(doc.ModelSpace)).Handle;

            // 1. DIMTOL=1, DIMTOLJ=1, DIMALT=1, no DIMPOST: prefix follows \A1; on primary and bracket on alternate.
            Run(s, "DIMRADIUS", new[] { circle }, P(40, 10));
            DxfRadialDimension radTol = All<DxfRadialDimension>(doc.ModelSpace).Last();
            Assert.Equal(
                @"\A1;R25.00\S+0.10^-0.20; {\o\l\H0.432;[}R635.00\S+2.54^-5.08;{\o\l\H0.432;]}",
                BlockMText(radTol)
            );
            CadCommands.Redraw(radTol);
            Assert.Equal(
                @"\A1;R25.00\S+0.10^-0.20; {\o\l\H0.432;[}R635.00\S+2.54^-5.08;{\o\l\H0.432;]}",
                BlockMText(radTol)
            );

            Run(s, "DIMDIAMETER", new[] { circle }, P(40, 10));
            DxfDiametricDimension diaTol = All<DxfDiametricDimension>(doc.ModelSpace).Last();
            Assert.Equal(
                "\\A1;\u220550.00\\S+0.10^-0.20; {\\o\\l\\H0.432;[}\u22051270.00\\S+2.54^-5.08;{\\o\\l\\H0.432;]}",
                BlockMText(diaTol)
            );

            // 2. Pure suffixes DIMPOST="mm", DIMAPOST="in" with tolerance + alternate.
            Run(s, "DIMPOST", "mm", "DIMAPOST", "in");
            Run(s, "DIMRADIUS", new[] { circle }, P(40, 10));
            Assert.Equal(
                @"\A1;R25.00mm\S+0.10mm^-0.20mm; {\o\l\H0.432;[}R635.00in\S+2.54in^-5.08in;{\o\l\H0.432;]}",
                BlockMText(All<DxfRadialDimension>(doc.ModelSpace).Last())
            );

            // 3. Placeholder DIMPOST="P<>S", DIMAPOST="" with tolerance + alternate.
            Run(s, "DIMPOST", "P<>S", "DIMAPOST", ".");
            Run(s, "DIMRADIUS", new[] { circle }, P(40, 10));
            Assert.Equal(
                @"\A1;P25.00\S+0.10^-0.20;S {\o\l\H0.432;[}R635.00\S+2.54^-5.08;{\o\l\H0.432;]}",
                BlockMText(All<DxfRadialDimension>(doc.ModelSpace).Last())
            );

            // 4. Text overrides "<> TYP" and "<> ([])" with tolerance + alternate.
            Run(s, "DIMPOST", ".");
            Run(s, "DIMRADIUS", new[] { circle }, "T", "<> TYP", P(40, 10));
            DxfRadialDimension radTyp = All<DxfRadialDimension>(doc.ModelSpace).Last();
            Assert.Equal("<> TYP", radTyp.DimensionText);
            Assert.Equal(
                @"\A1;R25.00\S+0.10^-0.20; {\o\l\H0.432;[}R635.00\S+2.54^-5.08;{\o\l\H0.432;]} TYP",
                BlockMText(radTyp)
            );

            Run(s, "DIMDIAMETER", new[] { circle }, "T", "<> ([])", P(40, 10));
            DxfDiametricDimension diaBrk = All<DxfDiametricDimension>(doc.ModelSpace).Last();
            Assert.Equal("<> ([])", diaBrk.DimensionText);
            Assert.Equal(
                "\\A1;\u220550.00\\S+0.10^-0.20; ( {\\o\\l\\H0.432;[}\u22051270.00\\S+2.54^-5.08;{\\o\\l\\H0.432;]})",
                BlockMText(diaBrk)
            );

            // 5. Tolerance without alternate still puts prefix after \A1;.
            Run(s, "DIMALT", "OFF");
            Run(s, "DIMDIAMETER", new[] { circle }, P(40, 10));
            Assert.Equal(
                "\\A1;\u220550.00\\S+0.10^-0.20;",
                BlockMText(All<DxfDiametricDimension>(doc.ModelSpace).Last())
            );
        }

        [Fact]
        public void PropertiesTextOverride_OnRadialAndDiameter_PreservesKindPrefix()
        {
            CadDocument doc = Blank();
            DxfDimStyleTableRecord std = doc.Database.DimStyleTable["Standard"];
            std.Dimzin = 0;
            std.Dimdec = 2;
            std.Dimalt = true;
            std.Dimaltf = 25.4;
            std.Dimaltd = 2;
            std.Dimaltz = 0;
            std.Dimpost = string.Empty;
            std.Dimapost = string.Empty;
            StandardCurrent(doc.Database);

            CadCommandSession s = Start(doc, "CIRCLE", P(0, 0), "25");
            string circle = Assert.Single(All<DxfCircle>(doc.ModelSpace)).Handle;
            Run(s, "DIMRADIUS", new[] { circle }, P(40, 10));
            string radHandle = All<DxfRadialDimension>(doc.ModelSpace).Last().Handle;
            Run(s, "DIMDIAMETER", new[] { circle }, P(40, 10));
            string diaHandle = All<DxfDiametricDimension>(doc.ModelSpace).Last().Handle;

            Assert.True(CadPropertyEditor.Set(doc, new[] { radHandle }, "Text override", "<> TYP").Succeeded);
            Assert.Equal("\\A1;R25.00 [R635.00] TYP", BlockMText(Entity<DxfRadialDimension>(doc, radHandle)));

            Assert.True(CadPropertyEditor.Set(doc, new[] { diaHandle }, "Text override", "<> ([])").Succeeded);
            Assert.Equal(
                "\\A1;\u220550.00 ( [\u22051270.00])",
                BlockMText(Entity<DxfDiametricDimension>(doc, diaHandle))
            );

            Assert.True(CadPropertyEditor.Set(doc, new[] { radHandle }, "Text override", string.Empty).Succeeded);
            Assert.Equal("\\A1;R25.00 [R635.00]", BlockMText(Entity<DxfRadialDimension>(doc, radHandle)));
        }

        [Fact]
        public void DimadecMinusOne_SetvarAndSavedDimStyle_StoreResolvedDimdecAndHelpMentionsDimdec()
        {
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc);

            // AutoCAD 2021: SETVAR DIMDEC 3, SETVAR DIMADEC -1 => getvar DIMADEC is 3;
            // saving a style stores Dimadec=3 (not -1), and changing DIMDEC=1 keeps DIMADEC=3 in both getvar and later styles.
            Run(s, "SETVAR", "DIMDEC", "3", "SETVAR", "DIMADEC", "-1");
            Assert.Equal(3, doc.Database.Dimadec);
            Assert.Equal("3", s.Registry.FindVariable("DIMADEC").GetValue(s));

            Run(s, "-DIMSTYLE", "Save", "STYLE_M1_IMMED");
            DxfDimStyleTableRecord savedImmed = doc.Database.DimStyleTable["STYLE_M1_IMMED"];
            Assert.Equal(3, savedImmed.Dimadec);
            Assert.Equal(3, savedImmed.Dimdec);

            Run(s, "SETVAR", "DIMDEC", "1");
            Assert.Equal(3, doc.Database.Dimadec);
            Run(s, "-DIMSTYLE", "Save", "STYLE_M1_AFTER_DEC1");
            DxfDimStyleTableRecord savedLater = doc.Database.DimStyleTable["STYLE_M1_AFTER_DEC1"];
            Assert.Equal(3, savedLater.Dimadec);
            Assert.Equal(1, savedLater.Dimdec);

            string help = CadVariableDescriptions.Of("DIMADEC");
            Assert.Contains("DIMDEC", help, StringComparison.Ordinal);
            Assert.DoesNotContain("AUPREC", help, StringComparison.Ordinal);
        }
    }
}
