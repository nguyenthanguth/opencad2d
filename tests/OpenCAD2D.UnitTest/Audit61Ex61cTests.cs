using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 parity tests for audit61 package ex61c: -PURGE on locked layers (H6), SAVEAS/DXFOUT options,
    /// Template/Standards/Precision/Binary/Objects/Preview/format detection (H7, M5, M6, L1), RECOVER with FILEDIA (H8),
    /// and EXPORT / -EXPORT / EXPORTEPLOTFORMAT (M1).
    /// </summary>
    public class Audit61Ex61cTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "ex61c-" + Guid.NewGuid().ToString("N")
        );

        public Audit61Ex61cTests()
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
                // A file held briefly by a watcher is left for the system to clear.
            }
        }

        private static CadCommandSession NewDwg(out CadDocument document)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(1.23456789, 2.34567891, 5.0), new GeoPoint3(10.98765432, 20.87654321, 0.0))
            );
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(50, 50, 0), new GeoVector3(0, 0, 1), 10.0));
            document = CadDocument.From(database, "Drawing1.dwg");
            CadCommandSession session = Session(document);
            Run(session, "FILEDIA", "0");
            return session;
        }

        private static string Magic(string path) => Encoding.ASCII.GetString(File.ReadAllBytes(path), 0, 6);

        private static bool ContainsBytes(byte[] haystack, byte[] needle)
        {
            for (int i = 0; i <= haystack.Length - needle.Length; i++)
            {
                bool match = true;

                for (int j = 0; j < needle.Length; j++)
                {
                    if (haystack[i + j] != needle[j])
                    {
                        match = false;
                        break;
                    }
                }

                if (match)
                {
                    return true;
                }
            }

            return false;
        }

        #region H6 — -PURGE on locked layers

        [Fact]
        public void PurgeZeroLengthEmptyTextAndAll_KeepEntitiesOnLockedLayers()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "L_LOCK", IsLocked = true });
            var lockedZero = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 0, 0)) { Layer = "L_LOCK" };
            var lockedEmptyText = new DxfDBText
            {
                Layer = "L_LOCK",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.0,
                TextString = string.Empty,
            };
            var freeZero = new DxfLine(new GeoPoint3(5, 5, 0), new GeoPoint3(5, 5, 0)) { Layer = "0" };
            var freeEmptyText = new DxfDBText
            {
                Layer = "0",
                Position = new GeoPoint3(5, 5, 0),
                Height = 2.0,
                TextString = string.Empty,
            };
            database.ModelSpace.AppendEntity(lockedZero);
            database.ModelSpace.AppendEntity(lockedEmptyText);
            database.ModelSpace.AppendEntity(freeZero);
            database.ModelSpace.AppendEntity(freeEmptyText);

            CadDocument document = CadDocument.From(database, "locked-purge.dwg");
            CadCommandSession session = Session(document);

            Run(session, "-PURGE", "Z");
            Assert.NotNull(document.FindEntity(lockedZero.Handle));
            Assert.Null(document.FindEntity(freeZero.Handle));

            Run(session, "-PURGE", "E");
            Assert.NotNull(document.FindEntity(lockedEmptyText.Handle));
            Assert.Null(document.FindEntity(freeEmptyText.Handle));

            Run(session, "-PURGE", "A", "*", "N");
            Assert.NotNull(document.FindEntity(lockedZero.Handle));
            Assert.NotNull(document.FindEntity(lockedEmptyText.Handle));
        }

        #endregion

        #region H7, M5, M6, L1 — SAVEAS and DXFOUT

        [Fact]
        public void SaveAsTemplateTyped_SavesImmediatelyWithoutDescriptionOrMeasurementPrompts_AndRecognizesDwtAsCurrentFormat()
        {
            CadCommandSession session = NewDwg(out CadDocument document);
            string dwtPath = Path.Combine(_folder, "sa_tmpl.dwt");

            Run(session, "SAVEAS", "_T", dwtPath);

            Assert.False(session.IsRunning);
            Assert.Equal(dwtPath, document.FileName);
            Assert.Equal("AC1032", Magic(dwtPath));
            Assert.DoesNotContain("Enter template description:", session.History);

            Run(session, "SAVEAS");
            Assert.Contains("Current file format: AutoCAD Drawing Template (*.dwt)", session.History);
            Assert.EndsWith("/Standards/DXF/Template] <Template>:", session.PromptText, StringComparison.Ordinal);
        }

        [Fact]
        public void SaveAsStandardsTyped_WritesDwsFile_AndRecognizesDwsAsCurrentFormat()
        {
            CadCommandSession session = NewDwg(out CadDocument document);
            string dwsPath = Path.Combine(_folder, "sa_std.dws");

            Run(session, "SAVEAS", "_S", dwsPath);

            Assert.False(session.IsRunning);
            Assert.True(File.Exists(dwsPath));
            Assert.Equal(dwsPath, document.FileName);
            Assert.Equal("AC1032", Magic(dwsPath));

            Run(session, "SAVEAS");
            Assert.Contains("Current file format: AutoCAD Drawing Standards (*.dws)", session.History);
            Assert.EndsWith("/Standards/DXF/Template] <Standards>:", session.PromptText, StringComparison.Ordinal);
        }

        [Fact]
        public void SaveAsDxfAndDxfout_OfferAllFourOptions_RoundCoordinatesToPrecision_RememberPrecision_AndWarn()
        {
            CadCommandSession session = NewDwg(out CadDocument document);
            string dxfP4 = Path.Combine(_folder, "sa_p4.dxf");

            Run(session, "SAVEAS", "_D");
            Assert.Contains(
                "Current DXF settings: Precision= 16 Format= ASCII Preview= No Version= 2018",
                session.History
            );
            Assert.Equal(
                "Enter decimal places of accuracy (0 to 16) or [Binary/select Objects/Preview/Version] <16>:",
                session.PromptText
            );

            Run(session, "4", dxfP4);
            Assert.False(session.IsRunning);
            Assert.Contains(
                "Warning:  You have specified a lower precision for the DXF file, which may result in loss of drawing accuracy.",
                session.History
            );

            string p4Text = File.ReadAllText(dxfP4);
            Assert.Contains("1.2346", p4Text);
            Assert.Contains("2.3457", p4Text);
            Assert.Contains("10.9877", p4Text);
            Assert.Contains("20.8765", p4Text);
            Assert.DoesNotContain("1.23456789", p4Text);

            // Next DXFOUT remembers Precision= 4 in Current DXF settings and offers Save drawing as <...dxf>:.
            string dxfP3 = Path.Combine(_folder, "dxfout_p3.dxf");
            Run(session, "DXFOUT");
            Assert.Equal("Save drawing as <" + dxfP4 + ">:", session.PromptText);
            Run(session, dxfP3);
            Assert.Contains(
                "Current DXF settings: Precision= 4 Format= ASCII Preview= No Version= 2018",
                session.History
            );
            Run(session, "3");
            Assert.False(session.IsRunning);

            string p3Text = File.ReadAllText(dxfP3);
            Assert.Contains("1.235", p3Text);
            Assert.Contains("10.988", p3Text);
        }

        [Fact]
        public void SaveAsDxf_SelectObjects_Preview_AndBinaryOptionsWorkAsAutoCad2021()
        {
            CadCommandSession session = NewDwg(out CadDocument document);
            string selPath = Path.Combine(_folder, "sel_only.dxf");
            string binPath = Path.Combine(_folder, "bin_out.dxf");

            Run(session, "SAVEAS", "_D", "_P");
            Assert.Equal("Save thumbnail preview image? [Yes/No] <Yes>:", session.PromptText);
            Run(session, "_Y");
            Assert.Equal(
                "Enter decimal places of accuracy (0 to 16) or [Binary/select Objects/Preview/Version] <16>:",
                session.PromptText
            );

            Run(session, "_O", "_L", Enter);
            Assert.Equal(
                "Enter decimal places of accuracy (0 to 16) or [Binary/Preview/Version] <16>:",
                session.PromptText
            );
            Run(session, "16", selPath);
            Assert.False(session.IsRunning);

            DxfDatabase selDb = DxfDatabase.Open(selPath);
            Assert.Single(selDb.ModelSpace.OfType<DxfCircle>());
            Assert.Empty(selDb.ModelSpace.OfType<DxfLine>());

            // Binary option immediately proceeds to Save drawing as and writes AutoCAD Binary DXF header.
            Run(session, "SAVEAS", "_D");
            Assert.Contains(
                "Current DXF settings: Precision= 16 Format= ASCII Preview= Yes Version= 2018",
                session.History
            );
            Run(session, "_B", binPath);
            Assert.False(session.IsRunning);
            byte[] binBytes = File.ReadAllBytes(binPath);
            Assert.StartsWith(
                "AutoCAD Binary DXF",
                Encoding.ASCII.GetString(binBytes, 0, 18),
                StringComparison.Ordinal
            );
        }

        [Fact]
        public void SaveAsDxfGivenDwgName_AppendsDxf_AndReplacePromptRepeatsWithoutColonOnInvalidInput()
        {
            CadCommandSession session = NewDwg(out CadDocument document);
            string basePath = Path.Combine(_folder, "test_dxf_ext.dwg");
            string expectedPath = basePath + ".dxf";

            Run(session, "SAVEAS", "_D", "16", basePath);
            Assert.False(session.IsRunning);
            Assert.True(File.Exists(expectedPath));
            Assert.Equal(expectedPath, document.FileName);

            // Replace prompt: no colon after <N>, loops with "Yes or No, please." on invalid input.
            string otherPath = Path.Combine(_folder, "existing.dwg");
            File.WriteAllText(otherPath, "original");
            Run(session, "SAVEAS", "2018", otherPath);
            Assert.Equal("Do you want to replace it? <N>", session.PromptText);

            Run(session, "abc");
            Assert.True(session.IsRunning);
            Assert.Contains("Yes or No, please.", session.History);
            Assert.Equal("Do you want to replace it? <N>", session.PromptText);

            Run(session, "_N");
            Assert.False(session.IsRunning);
            Assert.Equal("original", File.ReadAllText(otherPath));
        }

        [Fact]
        public void SaveAs2000Dxf_PreservesCodePageBytesForNonAsciiText_AtPrecision6_Binary_AndSelectObjects()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    Position = new GeoPoint3(1.23456789, 2.34567891, 0),
                    Height = 2.5,
                    TextString = "Caf\u00E9 \u00B1 x",
                }
            );
            CadDocument document = CadDocument.From(database, "codepage.dwg");
            CadCommandSession session = Session(document);
            Run(session, "FILEDIA", "0");

            byte[] ansiText = { 0x43, 0x61, 0x66, 0xE9, 0x20, 0xB1, 0x20, 0x78 };
            byte[] ansiTextNul = { 0x43, 0x61, 0x66, 0xE9, 0x20, 0xB1, 0x20, 0x78, 0x00 };
            byte[] utf8Replacement = { 0xEF, 0xBF, 0xBD };

            // 1. 2000 ASCII DXF at precision 6 keeps ANSI_1252 bytes (E9 B1) and reads back equal.
            string p6Path = Path.Combine(_folder, "cp_p6_2000.dxf");
            Run(session, "SAVEAS", "_D", "_V", "2000", "6", p6Path);
            Assert.False(session.IsRunning);
            byte[] p6Bytes = File.ReadAllBytes(p6Path);
            Assert.True(ContainsBytes(p6Bytes, ansiText));
            Assert.False(ContainsBytes(p6Bytes, utf8Replacement));
            DxfDatabase reopenedP6 = DxfDatabase.Open(p6Path);
            Assert.Equal("Caf\u00E9 \u00B1 x", Assert.Single(reopenedP6.ModelSpace.OfType<DxfDBText>()).TextString);

            // 2. Binary 2000 DXF keeps ANSI_1252 bytes (E9 B1 + NUL).
            string binPath = Path.Combine(_folder, "cp_bin_2000.dxf");
            Run(session, "SAVEAS", "_D", "_V", "2000", "_B", binPath);
            Assert.False(session.IsRunning);
            byte[] binBytes = File.ReadAllBytes(binPath);
            Assert.StartsWith(
                "AutoCAD Binary DXF",
                Encoding.ASCII.GetString(binBytes, 0, 18),
                StringComparison.Ordinal
            );
            Assert.True(ContainsBytes(binBytes, ansiTextNul));
            Assert.False(ContainsBytes(binBytes, utf8Replacement));

            // 3. 2000 DXF with select Objects keeps ANSI_1252 bytes and reads back equal.
            string selPath = Path.Combine(_folder, "cp_sel_2000.dxf");
            Run(session, "SAVEAS", "_D", "_V", "2000", "_O", "_L", Enter, "16", selPath);
            Assert.False(session.IsRunning);
            byte[] selBytes = File.ReadAllBytes(selPath);
            Assert.True(ContainsBytes(selBytes, ansiText));
            Assert.False(ContainsBytes(selBytes, utf8Replacement));
            DxfDatabase reopenedSel = DxfDatabase.Open(selPath);
            Assert.Empty(reopenedSel.ModelSpace.OfType<DxfLine>());
            Assert.Equal("Caf\u00E9 \u00B1 x", Assert.Single(reopenedSel.ModelSpace.OfType<DxfDBText>()).TextString);
        }

        [Fact]
        public void SaveAsDxfPrecision0_PreservesCircleAndArcRadii_Normals_EllipseRatio_AndRayDirection()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var tiltedLine = new DxfLine(
                new GeoPoint3(1.23456789, 2.34567891, 3.45678912),
                new GeoPoint3(10.98765432, 20.87654321, 0.0)
            )
            {
                Normal = new GeoVector3(0.3, 0.4, 0.8660254037844386),
            };
            database.ModelSpace.AppendEntity(tiltedLine);
            database.ModelSpace.AppendEntity(
                new DxfCircle(new GeoPoint3(50.1234567, 50.2345678, 0.0), new GeoVector3(0, 0, 1), 12.3456789)
            );
            database.ModelSpace.AppendEntity(
                new DxfArc(
                    new GeoPoint3(5.1234567, 5.2345678, 0.0),
                    new GeoVector3(0, 0, 1),
                    3.3333333,
                    0.5432109,
                    1.9876543
                )
            );
            var srcEllipse = new DxfEllipse(
                new GeoPoint3(10.1234567, 20.2345678, 0.0),
                new GeoVector3(0, 0, 1),
                new GeoVector3(5.3456789, 0.0, 0.0),
                0.4567891,
                0.1234567,
                3.4567891
            );
            database.ModelSpace.AppendEntity(srcEllipse);
            double expectedStartParam = srcEllipse.StartParam;
            double expectedEndParam = srcEllipse.EndParam;
            database.ModelSpace.AppendEntity(
                new DxfRay
                {
                    BasePoint = new GeoPoint3(1.2345678, 2.3456789, 0.0),
                    UnitDir = new GeoVector3(0.6, 0.8, 0.0),
                }
            );
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    Position = new GeoPoint3(1.2345678, 2.3456789, 0.0),
                    Height = 2.3456789,
                    TextString = "H",
                }
            );

            CadDocument document = CadDocument.From(database, "prec0.dwg");
            CadCommandSession session = Session(document);
            Run(session, "FILEDIA", "0");

            string p0Path = Path.Combine(_folder, "prec0.dxf");
            Run(session, "SAVEAS", "_D", "0", p0Path);
            Assert.False(session.IsRunning);

            DxfDatabase reopened = DxfDatabase.Open(p0Path);
            DxfCircle circle = Assert.Single(reopened.ModelSpace.OfType<DxfCircle>());
            Assert.Equal(50.0, circle.Center.X, 6);
            Assert.Equal(50.0, circle.Center.Y, 6);
            Assert.Equal(12.3456789, circle.Radius, 6);

            DxfArc arc = Assert.Single(reopened.ModelSpace.OfType<DxfArc>());
            Assert.Equal(5.0, arc.Center.X, 6);
            Assert.Equal(3.3333333, arc.Radius, 6);
            Assert.Equal(31.0 * Math.PI / 180.0, arc.StartAngle, 6);
            Assert.Equal(114.0 * Math.PI / 180.0, arc.EndAngle, 6);

            DxfEllipse ellipse = Assert.Single(reopened.ModelSpace.OfType<DxfEllipse>());
            Assert.Equal(10.0, ellipse.Center.X, 6);
            Assert.Equal(20.0, ellipse.Center.Y, 6);
            Assert.Equal(5.3456789, ellipse.MajorAxis.X, 6);
            Assert.Equal(0.4567891, ellipse.RadiusRatio, 6);
            Assert.Equal(expectedStartParam, ellipse.StartParam, 6);
            Assert.Equal(expectedEndParam, ellipse.EndParam, 6);

            DxfRay ray = Assert.Single(reopened.ModelSpace.OfType<DxfRay>());
            Assert.Equal(1.0, ray.BasePoint.X, 6);
            Assert.Equal(2.0, ray.BasePoint.Y, 6);
            Assert.Equal(0.6, ray.UnitDir.X, 6);
            Assert.Equal(0.8, ray.UnitDir.Y, 6);

            DxfLine line = Assert.Single(reopened.ModelSpace.OfType<DxfLine>());
            Assert.Equal(1.0, line.StartPoint.X, 6);
            Assert.Equal(11.0, line.EndPoint.X, 6);
            Assert.Equal(0.3, line.Normal.X, 6);
            Assert.Equal(0.4, line.Normal.Y, 6);

            DxfDBText text = Assert.Single(reopened.ModelSpace.OfType<DxfDBText>());
            Assert.Equal(2.0, text.Height, 6);
        }

        [Fact]
        public void SaveAsDxfPrecision0_PreservesHatchBoundariesAndPattern_ImageAndWipeoutVectors_AndViewportUcs()
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            // 1. User-patterned HATCH on a circle edge (non-integer centre, radius, angle, spacing) + linetype scale 48.
            var circleHatch = new DxfHatch { LinetypeScale = 1.3456789 };
            circleHatch.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
            circleHatch.PatternAngle = 23.456789 * Math.PI / 180.0;
            circleHatch.PatternSpace = 1.2345678;
            circleHatch.AppendLoop(
                new DxfHatchLoop(
                    DxfHatchLoopTypes.External,
                    new object[]
                    {
                        new GeoCircle3(new GeoPoint3(30.1234567, 30.2345678, 0.0), new GeoVector3(0, 0, 1), 5.6789123),
                    }
                )
            );
            database.ModelSpace.AppendEntity(circleHatch);

            // 2. Solid HATCH on a closed bulged polyline loop.
            var polyHatch = new DxfHatch();
            polyHatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            polyHatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[]
                {
                    new GeoPoint2(60.1234567, 1.2345678),
                    new GeoPoint2(70.2345678, 2.3456789),
                    new GeoPoint2(65.3456789, 9.4567891),
                },
                new[] { 0.5678912, 0.0, 0.0 }
            );
            database.ModelSpace.AppendEntity(polyHatch);

            // 3. Solid HATCH on a full ellipse edge.
            var ellipseHatch = new DxfHatch();
            ellipseHatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            ellipseHatch.AppendLoop(
                new DxfHatchLoop(
                    DxfHatchLoopTypes.External,
                    new object[]
                    {
                        new GeoEllipse3(
                            new GeoPoint3(100.1234567, 20.2345678, 0.0),
                            new GeoVector3(0, 0, 1),
                            new GeoVector3(1.0, 0.0, 0.0),
                            5.3456789,
                            5.3456789 * 0.4567891
                        ),
                    }
                )
            );
            database.ModelSpace.AppendEntity(ellipseHatch);

            // 4. WIPEOUT (keeps U/V vectors 11/21/12/22 unrounded; rounds insertion point 10/20).
            var wipeout = new DxfWipeout();
            wipeout.SetFrom(
                new[]
                {
                    new GeoPoint2(-5.4321098, -3.2109876),
                    new GeoPoint2(20.3456789, 10.4567891),
                    new GeoPoint2(15.5678912, 18.6789123),
                    new GeoPoint2(-5.4321098, -3.2109876),
                },
                new GeoVector3(0, 0, 1)
            );
            database.ModelSpace.AppendEntity(wipeout);
            wipeout.GetOrientation(out _, out GeoVector3 expectedWipeU, out GeoVector3 expectedWipeV);

            // 5. IMAGE (keeps U/V vectors 11/21/12/22 unrounded; rounds insertion point 10/20).
            DxfDBDictionary imageDict = DxfRasterImageDef.CreateImageDictionary(database);
            var imageDef = new DxfRasterImageDef("tiny.bmp", new GeoVector2(1, 1));
            imageDict.SetAt("tiny", imageDef);
            var image = new DxfRasterImage(imageDef);
            image.SetOrientation(
                new GeoPoint3(1.2345678, 2.3456789, 0.0),
                new GeoVector3(3.3768523, 0.7390935, 0.0),
                new GeoVector3(-0.7390935, 3.3768523, 0.0)
            );
            database.ModelSpace.AppendEntity(image);

            // 6. VIEWPORT in Paper Space (keeps UCS 110..132 and elevation 146; rounds center/width/height).
            var viewport = new DxfViewport
            {
                CenterPoint = new GeoPoint3(25.8456784, 21.4567850, 0.0),
                Width = 49.2222213,
                Height = 38.2222123,
                UcsPerViewport = true,
                Ucs = new GeoCoordinateSystem3(
                    new GeoPoint3(1.2345678, 2.3456789, 0.0),
                    new GeoVector3(0.6, 0.8, 0.0),
                    new GeoVector3(-0.8, 0.6, 0.0)
                ),
                Elevation = 3.4567891,
            };
            database.PaperSpace.AppendEntity(viewport);

            CadDocument document = CadDocument.From(database, "prec0_hatch.dwg");
            CadCommandSession session = Session(document);
            Run(session, "FILEDIA", "0");

            string p0Path = Path.Combine(_folder, "prec0_hatch.dxf");
            Run(session, "SAVEAS", "_D", "0", p0Path);
            Assert.False(session.IsRunning);

            DxfDatabase reopened = DxfDatabase.Open(p0Path);
            List<DxfHatch> hatches = reopened.ModelSpace.OfType<DxfHatch>().ToList();
            Assert.Equal(3, hatches.Count);

            // HATCH 1: circle edge + user pattern kept; linetype scale 48 rounded to 1.
            DxfHatch reCircle = hatches[0];
            Assert.Equal(1.0, reCircle.LinetypeScale, 6);
            Assert.Equal(23.456789 * Math.PI / 180.0, reCircle.PatternAngle, 5);
            Assert.Equal(1.2345678, reCircle.PatternSpace, 6);
            var circleEdge = Assert.IsType<GeoCircle3>(Assert.Single(reCircle.GetLoopAt(0).Curves));
            Assert.Equal(30.1234567, circleEdge.Center.X, 6);
            Assert.Equal(30.2345678, circleEdge.Center.Y, 6);
            Assert.Equal(5.6789123, circleEdge.Radius, 6);

            // HATCH 2: bulged polyline vertices and bulge kept unrounded.
            DxfHatch rePoly = hatches[1];
            var polyLoop = Assert.IsType<GeoPolygonArc3>(rePoly.GetLoopAt(0).Polyline);
            Assert.Equal(60.1234567, polyLoop.Vertices[0].X, 6);
            Assert.Equal(1.2345678, polyLoop.Vertices[0].Y, 6);
            Assert.Equal(0.5678912, polyLoop.Bulges[0], 6);

            // HATCH 3: ellipse edge centre, major radius and minor radius kept unrounded (ratio not collapsed to 0).
            DxfHatch reEllipse = hatches[2];
            var ellipseEdge = Assert.IsType<GeoEllipse3>(Assert.Single(reEllipse.GetLoopAt(0).Curves));
            Assert.Equal(100.1234567, ellipseEdge.Center.X, 6);
            Assert.Equal(20.2345678, ellipseEdge.Center.Y, 6);
            Assert.Equal(5.3456789, ellipseEdge.MajorRadius, 6);
            Assert.Equal(5.3456789 * 0.4567891, ellipseEdge.MinorRadius, 5);

            // WIPEOUT: insertion point rounded, U/V vectors kept.
            DxfWipeout reWipeout = Assert.Single(reopened.ModelSpace.OfType<DxfWipeout>());
            reWipeout.GetOrientation(out GeoPoint3 reWipeOrigin, out GeoVector3 reWipeU, out GeoVector3 reWipeV);
            Assert.Equal(-5.0, reWipeOrigin.X, 6);
            Assert.Equal(-3.0, reWipeOrigin.Y, 6);
            Assert.Equal(expectedWipeU.X, reWipeU.X, 6);
            Assert.Equal(expectedWipeV.Y, reWipeV.Y, 6);

            // IMAGE: insertion point rounded, U/V vectors kept.
            DxfRasterImage reImage = Assert.Single(reopened.ModelSpace.OfType<DxfRasterImage>(), e =>
                !(e is DxfWipeout)
            );
            reImage.GetOrientation(out GeoPoint3 reImgOrigin, out GeoVector3 reImgU, out GeoVector3 reImgV);
            Assert.Equal(1.0, reImgOrigin.X, 6);
            Assert.Equal(2.0, reImgOrigin.Y, 6);
            Assert.Equal(3.3768523, reImgU.X, 6);
            Assert.Equal(0.7390935, reImgU.Y, 6);
            Assert.Equal(-0.7390935, reImgV.X, 6);
            Assert.Equal(3.3768523, reImgV.Y, 6);

            // VIEWPORT: center/width/height rounded; UCS origin/axes and elevation kept.
            DxfViewport reVp = reopened.PaperSpace.OfType<DxfViewport>().Last();
            Assert.Equal(26.0, reVp.CenterPoint.X, 6);
            Assert.Equal(49.0, reVp.Width, 6);
            Assert.Equal(38.0, reVp.Height, 6);
            Assert.Equal(1.2345678, reVp.Ucs.Origin.X, 6);
            Assert.Equal(2.3456789, reVp.Ucs.Origin.Y, 6);
            Assert.Equal(0.6, reVp.Ucs.XAxis.X, 6);
            Assert.Equal(0.8, reVp.Ucs.XAxis.Y, 6);
            Assert.Equal(3.4567891, reVp.Elevation, 6);
        }

        [Fact]
        public void SaveAsBinaryDxf_EncodesXdata1004AsLengthPrefixedBinaryChunk()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            database.ModelSpace.AppendEntity(line);
            line.XData = new[]
            {
                new DxfTypedValue(1001, "EX61CTEST"),
                new DxfTypedValue(1000, "hello"),
                new DxfTypedValue(1004, "DEADBEEF0123"),
            };
            CadDocument document = CadDocument.From(database, "xdata1004.dwg");
            CadCommandSession session = Session(document);
            Run(session, "FILEDIA", "0");

            string binPath = Path.Combine(_folder, "xdata1004_bin.dxf");
            Run(session, "SAVEAS", "_D", "_B", binPath);
            Assert.False(session.IsRunning);

            byte[] binBytes = File.ReadAllBytes(binPath);
            // Group code 1004 (0x03EC little-endian = EC 03), 1-byte length (06), then raw bytes DE AD BE EF 01 23.
            byte[] expectedChunk = { 0xEC, 0x03, 0x06, 0xDE, 0xAD, 0xBE, 0xEF, 0x01, 0x23 };
            Assert.True(ContainsBytes(binBytes, expectedChunk));
        }

        #endregion

        #region H8 — RECOVER with FILEDIA

        [Fact]
        public void Recover_HonorsFiledia1Dialog_AndWithFiledia0RepromptsAppendsDwgAndPrintsAuditFrame()
        {
            string validDwg = Path.Combine(_folder, "valid_src.dwg");
            DxfDatabase srcDb = CadTemplate.CreateMetric();
            srcDb.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            CadDrawingFile.Save(srcDb, validDwg);

            // 1. FILEDIA = 1 asks GETFILED dialog first.
            CadDocument shown1 = null;
            bool getFiledAsked = false;
            CadCommandSession s1 = Session(Blank());
            s1.UiRequested += (sender, e) =>
            {
                if (e.Name == "GETFILED" && e.GetFile != null)
                {
                    getFiledAsked = true;
                    e.Answer = validDwg;
                    e.Handled = true;
                }
                else if (e.Name == "RECOVER")
                {
                    shown1 = e.Document;
                    e.Handled = true;
                }
            };

            Run(s1, "RECOVER");
            Assert.True(getFiledAsked);
            Assert.False(s1.IsRunning);
            Assert.NotNull(shown1);
            Assert.Contains("Auditing Header", s1.History);
            Assert.Contains(s1.History, l => l.StartsWith("Total errors found ", StringComparison.Ordinal));

            // 2. FILEDIA = 0 uses AutoCAD prompt, repeats on missing file, appends .dwg for bare name.
            CadDocument shown2 = null;
            CadCommandSession s2 = Session(Blank());
            Run(s2, "FILEDIA", "0");
            s2.UiRequested += (sender, e) =>
            {
                if (e.Name == "RECOVER")
                {
                    shown2 = e.Document;
                    e.Handled = true;
                }
            };

            Run(s2, "RECOVER");
            Assert.Equal("Enter name of drawing to open:", s2.PromptText);

            Run(s2, Path.Combine(_folder, "no_such_file.dwg"));
            Assert.True(s2.IsRunning);
            Assert.Contains("Cannot find the specified drawing file.", s2.History);
            Assert.Equal("Enter name of drawing to open:", s2.PromptText);

            Run(s2, Path.Combine(_folder, "valid_src"));
            Assert.False(s2.IsRunning);
            Assert.NotNull(shown2);
            Assert.Equal("valid_src.dwg (recovered)", shown2.Title);
            Assert.Contains("Auditing Header", s2.History);
            Assert.Contains("Erased 0 objects", s2.History);
        }

        #endregion

        #region M1 — EXPORTEPLOTFORMAT, EXPORT FILEDIA=0, -EXPORT overwrite

        [Fact]
        public void ExportEplotFormatSystemVariable_AcceptsZeroToThree_AndDrivesDashExportDefault()
        {
            CadCommandSession session = NewDwg(out _);

            Assert.NotNull(session.Registry.FindVariable("EXPORTEPLOTFORMAT"));
            Run(session, "(setvar \"EXPORTEPLOTFORMAT\" 0)");
            Assert.Equal("0", session.Registry.FindVariable("EXPORTEPLOTFORMAT").GetValue(session));

            Run(session, "-EXPORT");
            Assert.Equal("Enter file format [Dwf/dwfX/Pdf] <Pdf>", session.PromptText);
            Run(session, Esc);

            Run(session, "(setvar \"EXPORTEPLOTFORMAT\" 1)");
            Run(session, "-EXPORT");
            Assert.Equal("Enter file format [Dwf/dwfX/Pdf] <Dwf>", session.PromptText);
            Run(session, Esc);

            Run(session, "(setvar \"EXPORTEPLOTFORMAT\" 3)");
            Assert.Equal("3", session.Registry.FindVariable("EXPORTEPLOTFORMAT").GetValue(session));
            Run(session, "-EXPORT");
            Assert.Equal("Enter file format [Dwf/dwfX/Pdf] <dwfX>", session.PromptText);
            Run(session, Esc);

            Run(session, "SETVAR", "EXPORTEPLOTFORMAT", "4");
            Assert.True(session.IsRunning);
            Assert.Equal("3", session.Registry.FindVariable("EXPORTEPLOTFORMAT").GetValue(session));
        }

        [Fact]
        public void ExportWithFiledia0_UsesAutoCadPromptWithWritableBmpDefault_AndDashExportAsksBeforeOverwritingExistingPdf()
        {
            CadCommandSession session = NewDwg(out CadDocument document);
            string ownPath = Path.Combine(_folder, "plan.dwg");
            document.SaveAs(ownPath);

            Run(session, "EXPORT");
            Assert.Equal(
                "Enter file name (extension defines export type) <" + Path.Combine(_folder, "plan.bmp") + ">:",
                session.PromptText
            );
            // Pressing Enter on the default chooses Bitmap (which has a writer) and prompts for objects, not "no writer".
            Run(session, Enter);
            Assert.Equal("Select objects or <all objects and viewports>:", session.PromptText);
            Run(session, Esc);

            // -EXPORT with FILEDIA=0 asks to replace an existing PDF file.
            string existingPdf = Path.Combine(_folder, "existing.pdf");
            File.WriteAllText(existingPdf, "keep-pdf");
            var written = new List<object>();
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "-PLOT")
                {
                    written.Add(e.Payload);
                    e.Handled = true;
                }
            };

            Run(session, "-EXPORT", "P", "E", "N", existingPdf);
            Assert.True(session.IsRunning);
            Assert.Contains("A drawing with this name already exists.", session.History);
            Assert.Equal("Do you want to replace it? <N>", session.PromptText);

            Run(session, "_N");
            Assert.False(session.IsRunning);
            Assert.Empty(written);
            Assert.Equal("keep-pdf", File.ReadAllText(existingPdf));
        }

        #endregion
    }
}
