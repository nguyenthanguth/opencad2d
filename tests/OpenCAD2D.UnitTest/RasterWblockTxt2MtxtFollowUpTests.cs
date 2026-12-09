using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Follow-up parity tests for GeometryHelper 136f59b4 integration (im58a):
    /// 1) <see cref="CadCommands.RasterUnitFromInsunits"/> delegating to <c>DxfRasterVariables.UnitNumber</c> across all
    ///    <c>INSUNITS</c> 0..24 (including 8, 9 and 11..20),
    /// 2) <c>WBLOCK</c>/<c>-WBLOCK</c> setting <c>$INSUNITS</c> on the target database before <c>WblockCloneObjects</c> so
    ///    <c>ACAD_IMAGE_VARS</c> group 72 matches AutoCAD 2021 when writing out an inches drawing and reading it back,
    /// 3) <c>TXT2MTXT</c> decoding <c>%%nnn</c> control codes through <c>DxfReader.TryReadControlCodeNumber</c>
    ///    (<c>%%065</c>, <c>%%c</c>, <c>%%d</c>, <c>%%p</c>, <c>%%%</c>, and 4-digit <c>%%9999</c>).
    /// </summary>
    public class RasterWblockTxt2MtxtFollowUpTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "im58a-" + Guid.NewGuid().ToString("N")
        );

        public RasterWblockTxt2MtxtFollowUpTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // Best effort cleanup for temp files.
            }
        }

        private string SampleTiff(string name)
        {
            string path = Path.Combine(_folder, name);
            var rgba = new byte[4 * 4 * 4];

            for (int i = 0; i < rgba.Length; i += 4)
            {
                rgba[i] = 255;
                rgba[i + 3] = 255;
            }

            File.WriteAllBytes(
                path,
                RasterFormatTests.Tiff(
                    4,
                    RasterFormatTests.RgbRows(rgba, 4, 4),
                    new RasterFormatTests.TiffOptions
                    {
                        Compression = 32773,
                        Resolution = 96,
                        ResolutionUnit = 2,
                    }
                )
            );
            return path;
        }

        [Theory]
        // Measured in AutoCAD 2021 headless accoreconsole (IMAGEFRAME 1 + SETVAR INSUNITS 0..24):
        // 0->0, 1->5, 2->6, 3->8, 4->1, 5->2, 6->3, 7->4, 8->9, 9->10, 10->7, 11..20->11..20, 21->0.
        // For US survey 22..24 AutoCAD writes out-of-range 68, 110, 109; GeometryHelper's DxfRasterVariables.UnitNumber maps them to 0.
        [InlineData(DxfUnits.Undefined, DxfUnit.None)]
        [InlineData(DxfUnits.Inches, DxfUnit.Inch)]
        [InlineData(DxfUnits.Feet, DxfUnit.Foot)]
        [InlineData(DxfUnits.Miles, DxfUnit.Mile)]
        [InlineData(DxfUnits.Millimeters, DxfUnit.Millimeter)]
        [InlineData(DxfUnits.Centimeters, DxfUnit.Centimeter)]
        [InlineData(DxfUnits.Meters, DxfUnit.Meter)]
        [InlineData(DxfUnits.Kilometers, DxfUnit.Kilometer)]
        [InlineData(DxfUnits.MicroInches, DxfUnit.Microinches)]
        [InlineData(DxfUnits.Mils, DxfUnit.Mils)]
        [InlineData(DxfUnits.Yards, DxfUnit.Yard)]
        [InlineData(DxfUnits.Angstroms, DxfUnit.Angstroms)]
        [InlineData(DxfUnits.Nanometers, DxfUnit.Nanometers)]
        [InlineData(DxfUnits.Microns, DxfUnit.Microns)]
        [InlineData(DxfUnits.Decimeters, DxfUnit.Decimeters)]
        [InlineData(DxfUnits.Dekameters, DxfUnit.Dekameters)]
        [InlineData(DxfUnits.Hectometers, DxfUnit.Hectometers)]
        [InlineData(DxfUnits.Gigameters, DxfUnit.GigaMeters)]
        [InlineData(DxfUnits.Astronomical, DxfUnit.Astronomical)]
        [InlineData(DxfUnits.LightYears, DxfUnit.LightYears)]
        [InlineData(DxfUnits.Parsecs, DxfUnit.Parsecs)]
        [InlineData(DxfUnits.USSurveyFeet, DxfUnit.None)]
        [InlineData(DxfUnits.USSurveyInch, DxfUnit.None)]
        [InlineData(DxfUnits.USSurveyYard, DxfUnit.None)]
        [InlineData(DxfUnits.USSurveyMile, DxfUnit.None)]
        public void RasterUnitFromInsunits_MapsAllInsunitsAsAutoCad2021_AndZeroForUsSurvey22To24WhereAutoCadWrites68_110_109(
            DxfUnits insunits,
            DxfUnit expected
        )
        {
            Assert.Equal(expected, CadCommands.RasterUnitFromInsunits(insunits));
        }

        [Fact]
        public void SetInsunits_SyncsRasterVariablesGroup72_ForMicroInchesMilsAndAngstromsThroughParsecs()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            string path = Path.Combine(_folder, "insunits_sync.dxf");
            database.Save(path);
            CadDocument document = CadDocument.Open(path);
            CadCommandSession session = Session(document);

            Run(session, "IMAGEFRAME", "1");
            DxfRasterVariables vars = DxfRasterVariables.GetRasterVariables(document.Database);
            Assert.Equal(DxfUnit.Millimeter, vars.UserScale);

            Run(session, "SETVAR", "INSUNITS", "8");
            Assert.Equal(DxfUnit.Microinches, vars.UserScale);

            Run(session, "SETVAR", "INSUNITS", "9");
            Assert.Equal(DxfUnit.Mils, vars.UserScale);

            Run(session, "SETVAR", "INSUNITS", "14");
            Assert.Equal(DxfUnit.Decimeters, vars.UserScale);

            Run(session, "SETVAR", "INSUNITS", "20");
            Assert.Equal(DxfUnit.Parsecs, vars.UserScale);
        }

        [Fact]
        public void Wblock_FromInchesDrawingWithImage_WritesInchesAndRasterVariablesUnitInch_WhenReadBack()
        {
            // AutoCAD 2021 headless accoreconsole:
            // INSUNITS=1, -IMAGE Attach -> SRC_INSUNITS=1 SRC_GRP72=5;
            // -WBLOCK objects and -WBLOCK * both read back with INSUNITS=1 and ACAD_IMAGE_VARS group 72=5 (Inch).
            string tif = SampleTiff("dot.tif");
            DxfDatabase database = CadTemplate.CreateMetric();
            string hostPath = Path.Combine(_folder, "inches_host.dxf");
            database.Save(hostPath);
            CadDocument document = CadDocument.Open(hostPath);
            CadCommandSession session = Session(document);

            Run(session, "SETVAR", "INSUNITS", "1");
            Run(session, "-IMAGE", "A", "dot=" + tif, "0,0", "1", "0");
            DxfRasterImage image = Assert.Single(All<DxfRasterImage>(document.ModelSpace));
            Assert.Equal(DxfUnits.Inches, document.Database.Insunits);
            Assert.Equal(DxfUnit.Inch, DxfRasterVariables.GetRasterVariables(document.Database).UserScale);

            // 1. -WBLOCK selected objects (mOde Retain so the image stays for * too)
            string objPath = Path.Combine(_folder, "wb_in_obj.dxf");
            Run(session, "-WBLOCK", objPath, Enter, "O", "R", P(0, 0), new[] { image.Handle }, Enter);
            DxfDatabase readObj = DxfDatabase.Open(objPath);
            Assert.Equal(DxfUnits.Inches, readObj.Insunits);
            Assert.True(readObj.NamedObjectsDictionary.Contains("ACAD_IMAGE_VARS"));
            Assert.Equal(
                DxfUnit.Inch,
                ((DxfRasterVariables)readObj.NamedObjectsDictionary.GetAt("ACAD_IMAGE_VARS")).UserScale
            );

            // 2. -WBLOCK * (entire drawing)
            string allPath = Path.Combine(_folder, "wb_in_all.dxf");
            Run(session, "-WBLOCK", allPath, "*");
            DxfDatabase readAll = DxfDatabase.Open(allPath);
            Assert.Equal(DxfUnits.Inches, readAll.Insunits);
            Assert.True(readAll.NamedObjectsDictionary.Contains("ACAD_IMAGE_VARS"));
            Assert.Equal(
                DxfUnit.Inch,
                ((DxfRasterVariables)readAll.NamedObjectsDictionary.GetAt("ACAD_IMAGE_VARS")).UserScale
            );

            // 3. -WBLOCK of an Inches block containing an image while the host drawing is switched back to Millimeters
            Run(session, "-BLOCK", "IMG_IN", P(0, 0), new[] { image.Handle }, Enter);
            Assert.Equal(DxfUnits.Inches, document.Database.BlockTable["IMG_IN"].Units);
            Run(session, "SETVAR", "INSUNITS", "4");
            string blkPath = Path.Combine(_folder, "wb_in_blk.dxf");
            Run(session, "-WBLOCK", blkPath, "IMG_IN");
            DxfDatabase readBlk = DxfDatabase.Open(blkPath);
            Assert.Equal(DxfUnits.Inches, readBlk.Insunits);
            Assert.True(readBlk.NamedObjectsDictionary.Contains("ACAD_IMAGE_VARS"));
            Assert.Equal(
                DxfUnit.Inch,
                ((DxfRasterVariables)readBlk.NamedObjectsDictionary.GetAt("ACAD_IMAGE_VARS")).UserScale
            );
        }

        [Theory]
        // AutoCAD 2021 headless accoreconsole measured only TEXT textbox widths (txt.shx and arial.ttf h=10): %%1234 and
        // {4 are both 13.333333 wide (the 3-digit rule). TXT2MTXT is not in accoreconsole, so the MTEXT contents below
        // pin how OpenCAD2D converts:
        // %%065 -> 'A', %%c/%%d/%%p kept for MTEXT (∅/°/±), %%% -> '%', %%9999 -> (char)999 + '9' (3-digit rule),
        // %%1234 -> escaped '{' + '4', %%000A -> NUL dropped leaving 'A'.
        [InlineData("%%065", "A", "A")]
        [InlineData("%%c", "%%c", "\u2205")]
        [InlineData("%%d", "%%d", "°")]
        [InlineData("%%p", "%%p", "±")]
        [InlineData("%%%", "%", "%")]
        [InlineData("%%9999", "\u03E79", "\u03E79")]
        [InlineData("%%1234", "\\{4", "{4")]
        [InlineData("%%000A", "A", "A")]
        public void Txt2Mtxt_DecodesPercentControlCodesThroughLibraryReader(
            string sourceText,
            string expectedMTextContents,
            string expectedShownText
        )
        {
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(null, null, TestDrawings.Text(0, 0, 10, sourceText, handle: "B1")),
                "txt2mtxt_codes.dxf"
            );

            Run(Session(document), "TXT2MTXT", new[] { "B1" }, Enter);
            DxfMText combined = Assert.Single(All<DxfMText>(document.ModelSpace));
            Assert.Equal(expectedMTextContents, combined.Contents);

            CadMTextContent parsed = CadMTextContent.Parse(combined.Contents, combined.TextHeight);
            string shown = string.Concat(parsed.Paragraphs.SelectMany(p => p.Runs).Select(r => r.Text));
            Assert.Equal(expectedShownText, shown);
        }
    }
}
