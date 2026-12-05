using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.SpatialDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Verification tests for audit2 findings in linetypes, fonts, CAD standards, free-space search and tool palettes.
    /// </summary>
    public sealed class Audit2Misc52Tests : IDisposable
    {
        private static readonly Tolerance Mm = new Tolerance(1E-3, 1E-5);

        private readonly SpatialDrawings _drawings = new SpatialDrawings();
        private readonly FontFolder _folder = new FontFolder();

        public void Dispose()
        {
            _drawings.Dispose();
            _folder.Dispose();
        }

        private static CadStandard Standard(string members) =>
            CadStandard.Parse("{\"schema\":\"opencad2d.standard\",\"version\":1," + members + "}");

        private static CadStandardResult Check(CadDocument document, string members, double modelScale = 0.0) =>
            CadStandards.Check(document, Standard(members), modelScale, Mm);

        // ---- Row 18: UTF-8 BOM in .lin and .pat files ----------------------------------------------------------------

        [Fact]
        public void Row18_ReadLinAndPatFilesWithUtf8Bom_KeepsFirstDefinition()
        {
            string linPath = Path.Combine(_folder.FullPath, "bom.lin");
            File.WriteAllText(
                linPath,
                "*DASHED,Dashed __ __ __\r\nA,12.7,-6.35\r\n*SECOND,Second\r\nA,6,-3\r\n",
                new UTF8Encoding(true)
            );
            string patPath = Path.Combine(_folder.FullPath, "bom.pat");
            File.WriteAllText(patPath, "*FIRST,First pattern\r\n0, 0,0, 0,10\r\n", new UTF8Encoding(true));

            IReadOnlyList<CadLinetypeDefinition> linetypes = CadLinetypeFile.Read(linPath);
            IReadOnlyList<CadHatchPattern> patterns = CadPatternFile.Read(patPath);

            Assert.Equal(new[] { "DASHED", "SECOND" }, linetypes.Select(l => l.Name).ToArray());
            Assert.Null(linetypes[0].Fault);
            Assert.Equal(new[] { "FIRST" }, patterns.Select(p => p.Name).ToArray());
        }

        // ---- Row 19: Empty linetype name in Parse and ParsePattern ---------------------------------------------------

        [Fact]
        public void Row19_ParseAndParsePattern_WithEmptyName_ReturnsFaultyInsteadOfThrowing()
        {
            IReadOnlyList<CadLinetypeDefinition> parsed = CadLinetypeFile.Parse(
                "*,desc\nA,10,-5\n*OK,Valid\nA,5,-2.5\n"
            );
            CadLinetypeDefinition single = CadLinetypeFile.ParsePattern("", "desc", "10,-5");

            Assert.Equal(2, parsed.Count);
            Assert.NotNull(parsed[0].Fault);
            Assert.Empty(parsed[0].Elements);
            Assert.Equal("OK", parsed[1].Name);
            Assert.Null(parsed[1].Fault);
            Assert.NotNull(single.Fault);
            Assert.Empty(single.Elements);
        }

        // ---- Row 20: Multilingual localized Name ID 2 in CadFontFiles ------------------------------------------------

        [Fact]
        public void Row20_CadFontFiles_PicksRegularFaceWhenLocalizedNameId2IsNotRegular()
        {
            // Alphabetically MyFont-Bold.ttf comes before MyFont-Regular.ttf.
            // Regular has 0x0409 "Regular" plus German 0x0407 "Normal" and Russian 0x0419 "Обычный" like standard Windows fonts.
            _folder.Write(
                "MyFont-Bold.ttf",
                MinimalTtf(macStyle: 1, (0x0409, 1, "MyMultilingualFont"), (0x0409, 2, "Bold"))
            );
            _folder.Write(
                "MyFont-Regular.ttf",
                MinimalTtf(
                    macStyle: 0,
                    (0x0409, 1, "MyMultilingualFont"),
                    (0x0409, 2, "Regular"),
                    (0x0407, 2, "Normal"),
                    (0x0419, 2, "Обычный")
                )
            );

            string found = CadFontFiles.Find(new[] { _folder.FullPath }, "MyMultilingualFont");

            Assert.NotNull(found);
            Assert.Equal("MyFont-Regular.ttf", Path.GetFileName(found));
        }

        private static byte[] MinimalTtf(ushort macStyle, params (ushort Lang, ushort Id, string Text)[] records)
        {
            // Build name table: format(2), count(2), stringOffset(2), then count * 12 bytes, then UTF-16BE strings.
            var strBytes = new List<byte>();
            var recBytes = new List<byte>();

            foreach ((ushort lang, ushort id, string text) in records)
            {
                byte[] encoded = Encoding.BigEndianUnicode.GetBytes(text);
                int offset = strBytes.Count;
                strBytes.AddRange(encoded);
                WriteU16(recBytes, 3); // Windows platform
                WriteU16(recBytes, 1); // Unicode BMP
                WriteU16(recBytes, lang);
                WriteU16(recBytes, id);
                WriteU16(recBytes, (ushort)encoded.Length);
                WriteU16(recBytes, (ushort)offset);
            }

            var nameTable = new List<byte>();
            WriteU16(nameTable, 0);
            WriteU16(nameTable, (ushort)records.Length);
            WriteU16(nameTable, (ushort)(6 + recBytes.Count));
            nameTable.AddRange(recBytes);
            nameTable.AddRange(strBytes);

            // head table: 54 bytes, macStyle at offset 44.
            var headTable = new byte[54];
            headTable[44] = (byte)(macStyle >> 8);
            headTable[45] = (byte)(macStyle & 0xFF);

            // SFNT header (12 bytes) + 2 table directory entries (32 bytes) = 44 bytes.
            int headOffset = 44;
            int nameOffset = headOffset + headTable.Length;
            var sfnt = new List<byte>();
            WriteU32(sfnt, 0x00010000);
            WriteU16(sfnt, 2);
            WriteU16(sfnt, 32);
            WriteU16(sfnt, 1);
            WriteU16(sfnt, 0);

            sfnt.AddRange(Encoding.ASCII.GetBytes("head"));
            WriteU32(sfnt, 0);
            WriteU32(sfnt, (uint)headOffset);
            WriteU32(sfnt, (uint)headTable.Length);

            sfnt.AddRange(Encoding.ASCII.GetBytes("name"));
            WriteU32(sfnt, 0);
            WriteU32(sfnt, (uint)nameOffset);
            WriteU32(sfnt, (uint)nameTable.Count);

            sfnt.AddRange(headTable);
            sfnt.AddRange(nameTable);
            return sfnt.ToArray();
        }

        private static void WriteU16(List<byte> into, ushort value)
        {
            into.Add((byte)(value >> 8));
            into.Add((byte)(value & 0xFF));
        }

        private static void WriteU32(List<byte> into, uint value)
        {
            into.Add((byte)(value >> 24));
            into.Add((byte)((value >> 16) & 0xFF));
            into.Add((byte)((value >> 8) & 0xFF));
            into.Add((byte)(value & 0xFF));
        }

        // ---- Row 21: Invalid path characters in font names (net48) ---------------------------------------------------

        [Fact]
        public void Row21_CadFonts_HandlesInvalidPathCharactersWithoutThrowing()
        {
            var database = new DxfDatabase("AC1027");
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "BADSHX", FileName = "bad<font>.shx" });
            database.ModelSpace.AppendEntity(
                new DxfMText
                {
                    Location = GeoPoint3.Origin,
                    TextHeight = 5.0,
                    Contents = "\\f\"Arial\";Hello",
                }
            );
            CadDocument document = CadDocument.From(database, "badfonts.dxf");
            var fonts = new CadFonts(new[] { _folder.FullPath }, CadFonts.BuiltInName, null, f => f == "Arial");
            document.Fonts = fonts;

            CadFontFace shxFace = fonts.Resolve("bad<font>.shx", null, null, null, out _);
            CadFontFace quotedFace = fonts.FaceOf(null, null, "\"Arial\"", null);
            IReadOnlyList<CadMissingFont> missingShx = document.FindMissingFonts();
            IReadOnlyList<string> missingTtf = document.FindMissingTrueTypeFonts();

            Assert.NotNull(shxFace);
            Assert.NotNull(quotedFace);
            Assert.Contains(missingShx, m => m.Name == "bad<font>.shx");
            Assert.Contains("\"Arial\"", missingTtf);
        }

        // ---- Row 22: Layer color comparison (ColorMethod/ColorIndex) and null color guard ----------------------------

        [Fact]
        public void Row22_LayerProperties_DistinguishesAciFromTrueColorAndSameRgbAci()
        {
            const string rules = "\"layers\":{\"allowed\":[{\"name\":\"A-RED\",\"color\":1}],\"allowOthers\":true}";
            CadDocument document = _drawings.Blank();
            var redTrueColor = new DxfLayerTableRecord { Name = "A-RED", Color = DxfColor.FromRgb(255, 0, 0) };
            document.Database.LayerTable.Add(redTrueColor);

            CadStandardResult rgbResult = Check(document, rules);
            CadViolation rgbViolation = Assert.Single(rgbResult.Violations);
            Assert.Equal("layer-properties", rgbViolation.Rule);
            Assert.Equal("color #FF0000", rgbViolation.Measured);
            Assert.Equal("color 1", rgbViolation.Allowed);

            // ACI 10 shares 24-bit RGB (255, 0, 0) with ACI 1, but is a different ACI index.
            redTrueColor.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 10);
            CadStandardResult aci10Result = Check(document, rules);
            CadViolation aci10Violation = Assert.Single(aci10Result.Violations);
            Assert.Equal("color 10", aci10Violation.Measured);
            Assert.Equal("color 1", aci10Violation.Allowed);
        }

        // ---- Row 23: FreeSpace initial frame smaller than MinWidth/MinHeight -----------------------------------------

        [Fact]
        public void Row23_FreeSpace_EmptyFrameSmallerThanMinimumSize_ReturnsEmpty()
        {
            CadDocument document = _drawings.Blank();
            var frame = new DisplayBox(0, 0, 10, 10);
            var options = new CadFreeSpaceOptions { MinWidth = 20, MinHeight = 20 };

            CadFreeSpace result = CadSpatial.FreeSpace(document, document.ModelSpace, frame, options, Mm);

            Assert.Equal(0, result.Count);
        }

        // ---- Row 24: FreeSpace non-transitive Holds drops a valid piece via an already-dropped piece -----------------

        [Fact]
        public void Row24_FreeSpace_DroppedPieceDoesNotEliminateAnotherValidFreePiece()
        {
            // With eps = 1e-3, obstacle 7 (X=14, Y=2..14) cuts into pieces including p_a=[14, 10.0, 20, 10.0018]
            // and p_b=[14, 6.0, 20, 10.0012], while kept holds k=[14, 0.0, 20, 10.0006].
            // k holds p_b (so p_b is dropped), and p_b holds p_a (so InAnother drops p_a too!),
            // even though neither k nor any other kept rectangle holds p_a within eps.
            CadDocument document = _drawings.Blank();
            Put(document, Line(2.0, 4.0, 14.0, 4.0));
            Put(document, Line(4.0, 0.0, 4.0, 10.0));
            Put(document, Line(4.0, 10.0018, 4.0, 14.0));
            Put(document, Line(6.0, 10.0012, 10.0006, 10.0012));
            Put(document, Line(10.0018, 2.0, 10.0018, 6.0));
            Put(document, Line(10.0018, 10.0006, 20.0, 10.0006));
            Put(document, Line(14.0, 2.0, 14.0, 14.0));

            CadFreeSpace result = CadSpatial.FreeSpace(
                document,
                document.ModelSpace,
                new DisplayBox(0, 0, 20, 20),
                null,
                new Tolerance(1E-3, 1E-5)
            );

            bool holdsMissingStrip = Enumerable
                .Range(0, result.Count)
                .Any(i =>
                    result.Boxes[4 * i] <= 14.0 + 1E-3
                    && result.Boxes[4 * i + 1] <= 10.0 + 1E-3
                    && result.Boxes[4 * i + 2] >= 20.0 - 1E-3
                    && result.Boxes[4 * i + 3] >= 10.0018 - 1E-3
                );
            Assert.True(holdsMissingStrip);
        }

        // ---- Review Finding 2: FreeSpace drops kept piece held by a later kept piece within eps ---------------------

        [Fact]
        public void ReviewFinding2_FreeSpace_DropsNonMaximalPieceHeldByLaterPieceWithinEps()
        {
            // With eps = 1e-3, the final obstacle (y = 0, x = 10..90) cuts both [0,100]x[-2,1.001] and
            // [-0.005,100]x[-1,1], producing A = [0,100]x[0,1.001] (area 100.1) and B = [-0.005,100]x[0,1]
            // (area 100.005). A has larger area so it sorts first, yet B holds A within eps while A does not hold B.
            const double eps = 1E-3;
            CadDocument document = _drawings.Blank();
            Put(document, Line(-1.0, 1.0, 0.0, 1.0));
            Put(document, Line(-0.005, -2.0, -0.005, 1.0));
            Put(document, Line(-0.005, -1.0, 0.0, -1.0));
            Put(document, Line(0.0, 1.001, 100.0, 1.001));
            Put(document, Line(10.0, 0.0, 90.0, 0.0));

            CadFreeSpace result = CadSpatial.FreeSpace(
                document,
                document.ModelSpace,
                new DisplayBox(-1.0, -2.0, 100.0, 2.0),
                null,
                new Tolerance(eps, 1E-5)
            );

            for (int i = 0; i < result.Count; i++)
            {
                for (int j = 0; j < result.Count; j++)
                {
                    if (i == j)
                    {
                        continue;
                    }

                    bool holds =
                        result.Boxes[4 * i] <= result.Boxes[4 * j] + eps
                        && result.Boxes[4 * i + 1] <= result.Boxes[4 * j + 1] + eps
                        && result.Boxes[4 * i + 2] >= result.Boxes[4 * j + 2] - eps
                        && result.Boxes[4 * i + 3] >= result.Boxes[4 * j + 3] - eps;
                    Assert.False(holds);
                }
            }
        }

        [Fact]
        public void ReviewFinding2_MergePieces_ReviewABCaseWithEps1e3_DropsHeldPieceAAndKeepsB()
        {
            // Exact A/B case from REVIEW.md: eps = 1e-3, A = [-eps, 1+eps]x[0, 1] (area 1+2eps),
            // B = [0, 1]x[0, 1+1.5eps] (area 1+1.5eps). Holds(B, A, eps) is true and Holds(A, B, eps) is false.
            const double eps = 1E-3;
            var a = new CadSpatial.Rect(-eps, 0.0, 1.0 + eps, 1.0);
            var b = new CadSpatial.Rect(0.0, 0.0, 1.0, 1.0 + (1.5 * eps));
            var kept = new List<CadSpatial.Rect>();
            var pieces = new List<CadSpatial.Rect> { a, b };

            CadSpatial.MergePieces(kept, pieces, eps);

            CadSpatial.Rect only = Assert.Single(kept);
            Assert.Equal(0.0, only.X0, 9);
            Assert.Equal(0.0, only.Y0, 9);
            Assert.Equal(1.0, only.X1, 9);
            Assert.Equal(1.0 + (1.5 * eps), only.Y1, 9);
        }

        [Fact]
        public void ReviewFinding2_MergePieces_InteriorABCaseWithEps1e3_DropsHeldPieceAAndKeepsB()
        {
            // Interior variant (not on the exact tolerance boundary): eps = 1e-3,
            // A = [-0.9eps, 1+0.9eps]x[0, 1] (area 1+1.8eps), B = [0, 1]x[0, 1+1.5eps] (area 1+1.5eps).
            // A still sorts first, B holds A with 0.1eps to spare, and A misses holding B by 0.5eps.
            const double eps = 1E-3;
            var a = new CadSpatial.Rect(-0.9 * eps, 0.0, 1.0 + (0.9 * eps), 1.0);
            var b = new CadSpatial.Rect(0.0, 0.0, 1.0, 1.0 + (1.5 * eps));
            var kept = new List<CadSpatial.Rect>();
            var pieces = new List<CadSpatial.Rect> { a, b };

            CadSpatial.MergePieces(kept, pieces, eps);

            CadSpatial.Rect only = Assert.Single(kept);
            Assert.Equal(0.0, only.X0, 9);
            Assert.Equal(0.0, only.Y0, 9);
            Assert.Equal(1.0, only.X1, 9);
            Assert.Equal(1.0 + (1.5 * eps), only.Y1, 9);
        }

        // ---- Row 52: TryAngle overflow to Infinity in CadLinetypeFile ------------------------------------------------

        [Fact]
        public void Row52_ParseLinetype_AngleOverflowToInfinity_ReturnsFaultyInsteadOfThrowing()
        {
            IReadOnlyList<CadLinetypeDefinition> read = CadLinetypeFile.Parse(
                "*T,Test\nA,1,-1,[\"X\",STANDARD,R=1e308r]\n"
            );

            CadLinetypeDefinition item = Assert.Single(read);
            Assert.Equal("T", item.Name);
            Assert.NotNull(item.Fault);
            Assert.Empty(item.Elements);
        }

        // ---- Row 53: Mismatched/nested brackets in CadLinetypeFile ---------------------------------------------------

        [Fact]
        public void Row53_ParseLinetype_MalformedBrackets_ReturnsFaulty()
        {
            IReadOnlyList<CadLinetypeDefinition> a = CadLinetypeFile.Parse("*T1,Bad\nA,10,-5,[\"GAS\",S]foo[T]\n");
            IReadOnlyList<CadLinetypeDefinition> b = CadLinetypeFile.Parse(
                "*T2,Bad\nA,10,-5,[\"GAS\",STANDARD]extra\n"
            );
            IReadOnlyList<CadLinetypeDefinition> c = CadLinetypeFile.Parse("*T3,Bad\nA,10,-5,[\"GAS\",S[T]]\n");
            IReadOnlyList<CadLinetypeDefinition> ok = CadLinetypeFile.Parse(
                "*OK,QuotedBrackets\nA,10,-5,[\"[GAS]\",STANDARD,S=1]\n"
            );

            Assert.NotNull(Assert.Single(a).Fault);
            Assert.NotNull(Assert.Single(b).Fault);
            Assert.NotNull(Assert.Single(c).Fault);
            Assert.Null(Assert.Single(ok).Fault);
        }

        // ---- Row 54: TrueType family name containing a dot -----------------------------------------------------------

        [Fact]
        public void Row54_CadFonts_FindsTrueTypeFamilyWhoseNameContainsADot()
        {
            var fonts = new CadFonts(new[] { _folder.FullPath }, CadFonts.BuiltInName, null, f =>
                string.Equals(f, "VNI-Times 2.0", StringComparison.OrdinalIgnoreCase)
                || string.Equals(f, "Mr. Dafoe", StringComparison.OrdinalIgnoreCase)
            );

            CadFontFace vni = fonts.Resolve(null, null, "VNI-Times 2.0", null, out string vniReport);
            CadFontFace mr = fonts.Resolve(null, null, "Mr. Dafoe", null, out string mrReport);

            Assert.Null(vniReport);
            Assert.Equal("VNI-Times 2.0", vni.Name);
            Assert.Null(vni.Shx);
            Assert.Null(mrReport);
            Assert.Equal("Mr. Dafoe", mr.Name);
            Assert.Null(mr.Shx);
        }

        // ---- Row 55: Substitute trying name + ".shx" -----------------------------------------------------------------

        [Fact]
        public void Row55_CadFonts_SubstituteMatchesBareShxNameAgainstDotShxMapEntry()
        {
            _folder.Write("target.shx", ShxFiles.Unifont());
            var subs = new[] { new KeyValuePair<string, string>("romans.shx", "target.shx") };
            var fonts = new CadFonts(new[] { _folder.FullPath }, CadFonts.BuiltInName, subs);

            CadFontFace face = fonts.Resolve("romans", null, null, null, out string report);

            Assert.Null(report);
            Assert.NotNull(face.Shx);
            Assert.Equal("target.shx", face.Name);
        }

        // ---- Row 57 & Review Finding 1: CadLinetypes.Load all-refused and unreadable-path handling --------------------

        [Fact]
        public void Row57_CadLinetypesLoad_AllRefused_DoesNotAddUndoStepOrMarkModified()
        {
            CadLinetypeDefinition bad = CadLinetypeFile
                .Parse("*BADGAS,Gas\nA,12.7,-5.08,[\"GAS\",NOSUCHSTYLE,S=2.54]\n")
                .Single();
            string linPath = Path.Combine(_folder.FullPath, "refused.lin");
            File.WriteAllText(
                linPath,
                "*BADGAS,Gas\r\nA,12.7,-5.08,[\"GAS\",NOSUCHSTYLE,S=2.54]\r\n",
                new UTF8Encoding(false)
            );

            // Clean drawing: all-refused load (built-in and .lin file on disk) leaves CanUndo and IsModified false.
            CadDocument clean = Blank();
            Assert.False(clean.IsModified);
            CadLinetypeLoad cleanLoad = CadLinetypes.Load(clean, new[] { bad }, CadLinetypeFile.BuiltInName);
            Assert.Empty(cleanLoad.Loaded);
            Assert.Single(cleanLoad.Refused);
            Assert.False(clean.CanUndo);
            Assert.False(clean.IsModified);

            CadLinetypeLoad cleanFileLoad = CadLinetypes.Load(clean, CadLinetypeFile.Read(linPath), linPath);
            Assert.Empty(cleanFileLoad.Loaded);
            Assert.Single(cleanFileLoad.Refused);
            Assert.False(clean.CanUndo);
            Assert.False(clean.IsModified);

            // Drawing with a non-empty Redo stack (ADD then Undo keeps IsModified true per AutoCAD DBMOD):
            // all-refused load still commits no undo step and keeps Redo intact.
            CadDocument withRedo = Blank();
            CadEditResult setup = withRedo.ApplyEdit("ADD", null, s =>
                s.Append(withRedo.ModelSpace, Line(0, 0, 10, 0))
            );
            Assert.True(setup.Succeeded);
            Assert.True(withRedo.Undo());
            Assert.False(withRedo.CanUndo);
            Assert.True(withRedo.CanRedo);
            Assert.True(withRedo.IsModified);

            CadLinetypeLoad redoLoad = CadLinetypes.Load(withRedo, new[] { bad }, CadLinetypeFile.BuiltInName);
            Assert.Empty(redoLoad.Loaded);
            Assert.Single(redoLoad.Refused);
            Assert.False(withRedo.CanUndo);
            Assert.True(withRedo.CanRedo);

            CadLinetypeLoad redoFileLoad = CadLinetypes.Load(withRedo, CadLinetypeFile.Read(linPath), linPath);
            Assert.Empty(redoFileLoad.Loaded);
            Assert.Single(redoFileLoad.Refused);
            Assert.False(withRedo.CanUndo);
            Assert.True(withRedo.CanRedo);
        }

        [Fact]
        public void ReviewFinding1_CadLinetypesLoad_DirectoryPath_ReturnsFailedResultWithoutThrowing()
        {
            CadDocument document = Blank();
            CadLinetypeDefinition def = CadLinetypeFile.Parse("*MYDASH,x\nA,1,-1\n").Single();

            CadLinetypeLoad load = CadLinetypes.Load(document, new[] { def }, _folder.FullPath);

            Assert.False(load.Result.Succeeded);
            Assert.Empty(load.Loaded);
            Assert.Empty(load.Refused);
            Assert.False(document.CanUndo);
            Assert.False(document.IsModified);
        }

        // ---- Row 58: Defpoints case-insensitive and entity.Layer == null ---------------------------------------------

        [Fact]
        public void Row58_LayerName_IgnoresDefpointsCaseInsensitivelyAndHandlesNullLayer()
        {
            const string rules = "\"layers\":{\"allowed\":[{\"name\":\"WALL*\"}],\"allowLayer0\":true}";
            CadDocument document = _drawings.Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "DEFPOINTS" });
            DxfLine onDefpoints = Put(document, Line(0, 0, 10, 0));
            onDefpoints.Layer = "DEFPOINTS";

            CadStandardResult result = Check(document, rules);

            Assert.Empty(result.Violations);
        }

        // ---- Row 60: TextFont skips IsShapeFile entries in TextStyleTable --------------------------------------------

        [Fact]
        public void Row60_TextFont_SkipsShapeFileRecordsInTextStyleTable()
        {
            const string rules = "\"textStyles\":[{\"name\":\"*\",\"font\":\"Arial\"}]";
            CadDocument document = _drawings.Blank();
            document.Database.TextStyleTable["Standard"].Font = new DxfFontDescriptor("Arial", false, false, 0, 0);
            document.Database.TextStyleTable["OC_SHX"].Font = new DxfFontDescriptor("Arial", false, false, 0, 0);
            _folder.Write("ltypeshp.shx", ShxFiles.Shapes());
            string linPath = Path.Combine(_folder.FullPath, "shape.lin");
            File.WriteAllText(
                linPath,
                "*SHAPELT,Shape linetype\r\nA,6.35,-2.54,[65,ltypeshp.shx,S=1],-2.54\r\n",
                new UTF8Encoding(false)
            );
            document.Database.LoadLineTypeFile("SHAPELT", linPath);
            Assert.Contains(document.Database.TextStyleTable, t => t.IsShapeFile);

            CadStandardResult result = Check(document, rules);

            Assert.Empty(result.Violations);
        }

        // ---- Row 62: Fits R-tree query box covers rotated frame expanded by margin -----------------------------------

        [Fact]
        public void Row62_Fits_RotatedFrameWithMargin_CatchesSegmentNearRotatedCorner()
        {
            // Rotated 45 deg square [0..10]x[0..10] with margin 10 extends down to Y = -10*sqrt(2) = -14.142,
            // even though its unexpanded AABB MinY is 0 (0 - 10 = -10).
            CadDocument document = _drawings.Blank();
            Put(document, Line(-2, -11, 2, -11));
            var candidate = new CadFrame(0, 0, 10, 10, Math.PI / 4.0);
            var options = new CadFreeSpaceOptions { Margin = 10.0 };

            bool fits = CadSpatial.Fits(document, document.ModelSpace, candidate, options, new Tolerance(0.0, 1E-5));

            Assert.False(fits);
        }

        // ---- Row 64: CadToolRun.Words preserves empty Enter tokens from ';' ------------------------------------------

        [Fact]
        public void Row64_CommandMacroWithDoubleSemicolon_SendsEnterToFinishCommand()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Assert.True(session.StartTool(CadTool.ForCommand("Segment", "^C^C_line;0,0;10,0;;")));

            Assert.False(session.IsRunning);
            DxfLine line = Assert.Single(document.Database.ModelSpace.OfType<DxfLine>());
            Assert.True(line.StartPoint.DistanceTo(new GeoPoint3(0, 0, 0)) <= 1E-9);
            Assert.True(line.EndPoint.DistanceTo(new GeoPoint3(10, 0, 0)) <= 1E-9);
        }

        // ---- Row 69 (CadStandardRun part): LayerProperties uses document.DefaultLineWeight (LWDEFAULT) ---------------

        [Fact]
        public void Row69_LayerProperties_UsesDocumentDefaultLineWeightForDefaultLayers()
        {
            const string rules =
                "\"layers\":{\"allowed\":[{\"name\":\"A-WALL\",\"lineweight\":0.5}],\"allowOthers\":true}";
            CadDocument document = _drawings.Blank();
            document.DefaultLineWeight = 0.50;
            document.Database.LayerTable.Add(
                new DxfLayerTableRecord { Name = "A-WALL", LineWeight = DxfLineWeight.ByLineWeightDefault }
            );

            CadStandardResult result = Check(document, rules);

            Assert.Empty(result.Violations);
        }

        // ---- Row 88: FontMissing deduplication ignores case and .shx extension ---------------------------------------

        [Fact]
        public void Row88_FontMissing_DoesNotRepeatSameShxFontWithDifferentCaseOrExtension()
        {
            var database = new DxfDatabase("AC1027");
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "S1", FileName = "romans.shx" });
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "S2", FileName = "ROMANS" });
            // Put S2 first in model space so "ROMANS" triggers SayFontMissing before S1.
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "A",
                    Height = 5.0,
                    Position = GeoPoint3.Origin,
                    TextStyleName = "S2",
                }
            );
            CadDocument document = CadDocument.From(database, "dupfont.dxf");
            var events = new List<string>();
            document.FontMissing += (_, e) => events.Add(e.Message);
            document.Fonts = new CadFonts(new[] { _folder.FullPath }, CadFonts.BuiltInName, null);

            document.GetDisplay(document.ModelSpace);

            string only = Assert.Single(events);
            Assert.StartsWith("Missing SHX files:", only, StringComparison.Ordinal);
        }

        // ---- Row 91: ShxFont scale overflow produces finite strokes and advance --------------------------------------

        [Fact]
        public void Row91_ShxFont_RepeatedScaleUpOpcodeDoesNotProduceNaNOrInfinity()
        {
            var codes = new List<byte>();

            for (int k = 0; k < 135; k++)
            {
                codes.Add(4);
                codes.Add(255);
            }

            // Pen down, step 1 unit along +Y (StepX[4]=0, StepY[4]=1 => 0 * Infinity = NaN if unguarded), end.
            codes.Add(1);
            codes.Add(0x14);
            codes.Add(0);

            var bytes = new List<byte>(Encoding.ASCII.GetBytes("AutoCAD-86 unifont 1.0\r\n\x1A"));
            byte[] info = Encoding.ASCII.GetBytes("OVER\0").Concat(new byte[] { 10, 2, 0, 0, 0, 0 }).ToArray();
            bytes.Add(2);
            bytes.Add(0);
            bytes.Add(0);
            bytes.Add(0);
            bytes.Add((byte)info.Length);
            bytes.Add(0);
            bytes.AddRange(info);
            byte[] record = new byte[] { (byte)'n', 0 }
                .Concat(codes)
                .ToArray();
            bytes.Add((byte)'A');
            bytes.Add(0);
            bytes.Add((byte)(record.Length & 0xFF));
            bytes.Add((byte)(record.Length >> 8));
            bytes.AddRange(record);

            ShxFont font = ShxFont.Read(bytes.ToArray());
            ShxGlyph glyph = font.GlyphOf('A');

            Assert.NotNull(glyph);
            Assert.True(!double.IsNaN(glyph.Advance) && !double.IsInfinity(glyph.Advance));
            Assert.All(glyph.Strokes, stroke =>
                Assert.All(stroke, v => Assert.True(!double.IsNaN(v) && !double.IsInfinity(v)))
            );
        }

        // ---- Row 92: ShxText whitespace-only underlined text keeps full whitespace alignment box (AutoCAD 2021) ------

        [Fact]
        public void Row92_ShxText_UnderlinedSpacesKeepFullWhitespaceJustificationBox()
        {
            // ShxFiles.Unifont: Above = 10, space advance = 5. At height 10, each space advances 5, two spaces = 10.
            // MarkShift = 0.15 * 10 = 1.5.
            // For " %%u " (two spaces, second underlined): boxLeft = min(0, 5 - 1.5) = 0, boxRight = max(10, 10 - 1.5) = 10.
            // Centered at X=100: left = -5, so the underline starts at 100 - 5 + (5 - 1.5) = 98.5 and ends at 103.5.
            // Without the fix, boxLeft = 3.5, boxRight = 8.5, left = -6.0, underline would shift to [97.5, 102.5].
            ShxFont font = ShxFont.Read(ShxFiles.Unifont());
            var face = new CadFontFace("test.shx", font, null, null);
            byte[] marks = { 0, 1 };

            List<double[]> strokes = ShxText.Strokes(
                face,
                "  ",
                100.0,
                0.0,
                10.0,
                0.0,
                1.0,
                horizontal: 1,
                vertical: 0,
                oblique: 0.0,
                backward: false,
                descent: 2.0,
                out double width,
                marks: marks
            );

            double[] underline = Assert.Single(strokes);
            Assert.Equal(10.0, width, 6);
            Assert.Equal(98.5, underline[0], 6);
            Assert.Equal(103.5, underline[2], 6);
        }

        // ---- Row 94: CadDocument.Fonts concurrent setter does not lose _fontReads ------------------------------------

        [Fact]
        public async Task Row94_DocumentFonts_ConcurrentSameSettingDoesNotLoseFontReads()
        {
            CadDocument document = Blank();
            var same = new CadFonts(new[] { _folder.FullPath }, null, null);
            document.Fonts = same;

            const int threads = 4;
            const int iterations = 5000;
            Task[] tasks = Enumerable
                .Range(0, threads)
                .Select(_ =>
                    Task.Run(() =>
                    {
                        for (int i = 0; i < iterations; i++)
                        {
                            document.Fonts = same;
                        }
                    })
                )
                .ToArray();
            await Task.WhenAll(tasks);

            using (document.BorrowFonts("X"))
            {
                Assert.Equal(1 + 1 + (threads * iterations), document.Database.FontSearchPath.Length);
            }
        }

        // ---- Row 95: Invariant ASCII minus sign under Unicode-minus culture ------------------------------------------

        [Fact]
        public void Row95_NegativeIntegersFormatWithAsciiMinusUnderUnicodeMinusCulture()
        {
            CultureInfo original = Thread.CurrentThread.CurrentCulture;
            var unicodeMinus = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            unicodeMinus.NumberFormat.NegativeSign = "\u2212";

            try
            {
                Thread.CurrentThread.CurrentCulture = unicodeMinus;

                // CadToolRun: invalid negative lineweight message.
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                CadTool tool = CadTool.ForCommand("BadWeight", "LINE");
                tool.LineWeight = -99;
                session.StartTool(tool);
                Run(session, Esc);
                Assert.Contains(session.History, line => line.Contains("lineweight -99"));

                // OpenCad2dIso: invalid negative coordinate path error message.
                InvalidDataException ex = Assert.Throws<InvalidDataException>(() =>
                    OpenCad2dIso.Write(
                        new[]
                        {
                            new OpenCad2dIso.Glyph(
                                0x41,
                                0,
                                20,
                                0.0,
                                0.0,
                                new[]
                                {
                                    new OpenCad2dIso.Stroke(0, 0, new[] { new OpenCad2dIso.Step(-130, -1) }, false),
                                }
                            ),
                        }
                    )
                );
                Assert.Contains("-130,-1", ex.Message);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
            }
        }

        // ---- Row 96: dim-chain angle clustering across pi - tol boundary ---------------------------------------------

        [Fact]
        public void Row96_DimChain_GroupsDimensionsAcrossPiMinusToleranceBoundary()
        {
            const string rules = "\"dimensionChains\":{\"tolerance\":0.5,\"reach\":10}";
            CadDocument document = _drawings.Blank();
            CadCommandSession session = Session(document);

            // Two consecutive aligned dimensions at 179.92 deg and 179.86 deg (0.06 deg apart < 0.1 deg),
            // straddling pi - 0.1 deg = 179.90 deg, offset sideways by 2 mm (> 0.5 mm tolerance).
            double a1 = 179.92 * Math.PI / 180.0;
            double a2 = 179.86 * Math.PI / 180.0;
            GeoPoint2 p0 = P(0, 0);
            GeoPoint2 p1 = P(50.0 * Math.Cos(a1), 50.0 * Math.Sin(a1));
            GeoPoint2 p2 = P(p1.X + (50.0 * Math.Cos(a2)), p1.Y + (50.0 * Math.Sin(a2)));
            Run(session, "DIMALIGNED", p0, p1, P((p0.X + p1.X) / 2.0, -20.0));
            Run(session, "DIMALIGNED", p1, p2, P((p1.X + p2.X) / 2.0, -22.0));

            CadStandardResult result = Check(document, rules);

            CadViolation violation = Assert.Single(result.Violations, v => v.Rule == "dim-chain");
            Assert.True(violation.Value > 1.5 && violation.Value < 2.5);
        }

        // ---- Row 97: text-height guards against Infinity height/paper overflow ---------------------------------------

        [Fact]
        public void Row97_TextHeight_IgnoresNonFinitePaperHeightOverflow()
        {
            const string rules = "\"textHeights\":{\"paper\":[2.5,5]}";
            CadDocument document = _drawings.Blank();
            Put(document, Text("I", 0, 0, 0, 1e200));

            // Factor = modelScale = 1e120, so 1e200 * 1e120 overflows to +Infinity.
            CadStandardResult result = Check(document, rules, modelScale: 1e120);

            Assert.DoesNotContain(result.Violations, v => double.IsNaN(v.Limit) || double.IsInfinity(v.Value));
        }

        // ---- Row 98: FreeSpace piece count does not overflow int to negative -----------------------------------------

        [Fact]
        public void Row98_FreeSpace_HugeRotatedTextDoesNotOverflowPieceCountToOne()
        {
            // A 1x1 frame at (0,0)-(1,1) (step = 1/32 = 0.03125).
            // A 45-degree rotated text passing 2e6 above the frame with length ~2.4e8 (longest/step ~5.4e9 > int.MaxValue).
            // With int overflow count=1, its single AABB covers [0,1]x[0,1] and wipes out the frame!
            // With count clamped to 256, each strip is ~6.6e5 wide (< 2e6 clearance), leaving the whole frame free.
            CadDocument document = _drawings.Blank();
            DxfDBText text = Text("III", -1e8, -1e8 + 2e6, 45.0, 1.0);
            text.WidthFactor = 2e8;
            Put(document, text);

            CadFreeSpace result = CadSpatial.FreeSpace(
                document,
                document.ModelSpace,
                new DisplayBox(0, 0, 1, 1),
                null,
                new Tolerance(1E-6, 1E-6)
            );

            Assert.Equal(1, result.Count);
        }
    }
}
