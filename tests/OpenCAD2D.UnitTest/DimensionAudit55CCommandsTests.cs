using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit55 package dm55c (rows H6, M3, M5, M6, M7, M8), verified against AutoCAD 2021
    /// headless <c>accoreconsole</c>.
    /// </summary>
    public class DimensionAudit55CCommandsTests
    {
        private static readonly Tolerance Tol = Tolerance.Default;

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tol;
            return Run(session, inputs);
        }

        private static string BlockMText(DxfDimension dimension) =>
            Assert.Single(dimension.DimBlock.OfType<DxfMText>()).Contents;

        private static List<DxfLine> PictureLines(DxfDimension dimension) =>
            dimension.DimBlock.OfType<DxfLine>().Where(l => !l.IsErased && l.Layer != "Defpoints").ToList();

        [Fact]
        public void H6_DimEditOblique_EnterKeepsExistingAngleOnRotatedAndAlignedDimensions()
        {
            // AutoCAD 2021 (probe1.utf8.txt:58-163): DIMEDIT _O -> select -> Enter keeps existing obliquing angle.
            CadDocument doc = Blank();
            CadCommandSession s = Start(doc);
            Run(s, "DIMLINEAR", P(0, 0), P(20, 0), P(10, 10));
            DxfRotatedDimension rotated = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            Run(s, "DIMEDIT", "O", new[] { rotated.Handle }, Enter, "30");
            rotated = Entity<DxfRotatedDimension>(doc, rotated.Handle);
            double rotatedObliqueBefore = rotated.Oblique;
            Assert.True(Math.Abs(rotatedObliqueBefore - Math.PI / 6.0) < Tol.EqualPoint);
            string beforeEnter = doc.Database.ToText();

            Run(s, "DIMEDIT", "O", new[] { rotated.Handle }, Enter, Enter);
            Assert.False(s.IsRunning);
            rotated = Entity<DxfRotatedDimension>(doc, rotated.Handle);
            Assert.True(Math.Abs(rotated.Oblique - rotatedObliqueBefore) < Tol.EqualPoint);
            Assert.Equal(beforeEnter, doc.Database.ToText());

            Run(s, "DIMALIGNED", P(0, 30), P(20, 40), P(10, 50));
            DxfAlignedDimension aligned = Assert.Single(All<DxfAlignedDimension>(doc.ModelSpace));
            Run(s, "DIMEDIT", "O", new[] { aligned.Handle }, Enter, "60");
            aligned = Entity<DxfAlignedDimension>(doc, aligned.Handle);
            double alignedObliqueBefore = aligned.Oblique;
            Assert.True(Math.Abs(alignedObliqueBefore) > 0.1);

            Run(s, "DIMEDIT", "O", new[] { aligned.Handle }, Enter, Enter);
            Assert.False(s.IsRunning);
            aligned = Entity<DxfAlignedDimension>(doc, aligned.Handle);
            Assert.True(Math.Abs(aligned.Oblique - alignedObliqueBefore) < Tol.EqualPoint);
        }

        [Fact]
        public void M3_DimStyleTyped_RestoreAndVariables_SupportTildeComparisonAndRepromptOnInvalid()
        {
            // AutoCAD 2021 (probe1:212-491, probe1b:53-62, probe1c:55-65, p1:432-441, probe5:CASE1-5):
            // ~style prints 2-column comparison in DIMSTYLE group-code order (DxfDimVariable.All) or " No Differences."
            // and re-prompts; DIMTXSTY appears on one side only when one record has null Dimtxsty (as in blank.dxf).
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc);
            doc.Database.Dimasz = 2.5;
            doc.Database.Dimtxt = 2.5;
            doc.Database.Dimdec = 2;
            doc.Database.Dimpost = "mm";
            Run(s, "-DIMSTYLE", "Save", "MYSTYLE");
            Run(s, "-DIMSTYLE", "Save", "VERY_LONG_STYLE_NAME_1234");
            Run(s, "-DIMSTYLE", "Restore", "Standard");

            const string NamePrompt = "Enter a dimension style name, [?] or <select dimension>:";

            // Restore: ~MYSTYLE shows differences in DXF group-code order (3, 41, 140, 271) and re-prompts.
            int beforeDiff = s.History.Count;
            Run(s, "-DIMSTYLE", "Restore", "~MYSTYLE");
            Assert.Equal(NamePrompt, s.PromptText);
            Assert.Equal(
                new[]
                {
                    "Differences between MYSTYLE and current settings:",
                    "            MYSTYLE              Current Setting",
                    "DIMPOST     mm",
                    "DIMASZ      2.5000               0.1800",
                    "DIMTXT      2.5000               0.1800",
                    "DIMDEC      2                    4",
                },
                s.History.Skip(beforeDiff)
                    .Where(line =>
                        line.StartsWith("Differences ", StringComparison.Ordinal)
                        || line.StartsWith("            ", StringComparison.Ordinal)
                        || line.StartsWith("DIM", StringComparison.Ordinal)
                    )
                    .ToArray()
            );

            // Restore: ~Standard with matching settings writes " No Differences." and re-prompts.
            Run(s, "~Standard");
            Assert.Equal(NamePrompt, s.PromptText);
            Assert.Equal(" No Differences.", s.History.Last());

            // Restore: long style name keeps a space before "Current Setting".
            Run(s, "~VERY_LONG_STYLE_NAME_1234");
            Assert.Equal(NamePrompt, s.PromptText);
            Assert.Contains("            VERY_LONG_STYLE_NAME_1234 Current Setting", s.History);

            // Restore: ~NOPE, ~a:b, ~, and a:b all report their error and re-prompt.
            Run(s, "~NOPE");
            Assert.Equal(NamePrompt, s.PromptText);
            Assert.Equal("Unknown dimension style.", s.History.Last());

            Run(s, "~a:b");
            Assert.Equal(NamePrompt, s.PromptText);
            Assert.Equal("Invalid style name.", s.History.Last());

            Run(s, "~");
            Assert.Equal(NamePrompt, s.PromptText);
            Assert.Equal("Invalid style name.", s.History.Last());

            Run(s, "a:b");
            Assert.Equal(NamePrompt, s.PromptText);
            Assert.Equal("Invalid style name.", s.History.Last());

            // Still inside Restore: valid name restores it and ends the command.
            Run(s, "MYSTYLE");
            Assert.False(s.IsRunning);
            Assert.Equal("MYSTYLE", CadDimStyleEditor.Current(doc.Database));

            // Exact AutoCAD 2021 p1.utf8.txt:432-441 block order (DXF group codes 3, 40, 41, 42, 77, 176, 277)
            // and measured one-sided DIMTXSTY (probe5 CASE 2 when Standard omits group 340, as in blank.dxf,
            // vs saved S2 with Standard text style; CASE 1 omits DIMTXSTY when both styles have the same Dimtxsty).
            // Note: GeometryHelper's SetDimstyleData leaves $DIMTXSTY unchanged when restoring a style whose
            // Dimtxsty is null (a GH follow-up, not this package), so after Restore Standard current Dimtxsty
            // remains Standard and ~S2 differs only on the 7 variables through DIMLUNIT.
            Run(s, "-DIMSTYLE", "Restore", "Standard");
            doc.Database.DimStyleTable["Standard"].Dimtxsty = null;
            doc.Database.Dimscale = 2.0;
            doc.Database.Dimexo = 1.0;
            doc.Database.Dimtad = 1;
            doc.Database.Dimclrd = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            doc.Database.Dimlunit = 4;
            doc.Database.Dimasz = 2.5;
            doc.Database.Dimpost = "mm";
            doc.Database.Dimtxsty = doc.Database.TextStyleTable["Standard"];
            Run(s, "-DIMSTYLE", "Save", "S2");
            Run(s, "-DIMSTYLE", "Restore", "Standard");

            int beforeS2 = s.History.Count;
            Run(s, "-DIMSTYLE", "Restore", "~S2");
            Assert.Equal(NamePrompt, s.PromptText);
            Assert.Equal(
                new[]
                {
                    "Differences between S2 and current settings:",
                    "            S2                   Current Setting",
                    "DIMPOST     mm",
                    "DIMSCALE    2.0000               1.0000",
                    "DIMASZ      2.5000               0.1800",
                    "DIMEXO      1.0000               0.0625",
                    "DIMTAD      1                    0",
                    "DIMCLRD     1 (red)              BYBLOCK",
                    "DIMLUNIT    4                    2",
                },
                s.History.Skip(beforeS2)
                    .Where(line =>
                        line.StartsWith("Differences ", StringComparison.Ordinal)
                        || line.StartsWith("            ", StringComparison.Ordinal)
                        || line.StartsWith("DIM", StringComparison.Ordinal)
                    )
                    .ToArray()
            );
            Run(s, "S2");

            // STANDARD's record holds no text style, which is read as the style Standard (the library of G60): as in a
            // drawing AutoCAD 2021 makes, whose STANDARD names it, DIMTXSTY is no difference. A file that holds no 340
            // AutoCAD lists here with the left side blank; the library no longer tells the two apart.
            int beforeStd = s.History.Count;
            Run(s, "-DIMSTYLE", "Variables", "~Standard");
            Assert.Equal(NamePrompt, s.PromptText);
            Assert.Equal(
                new[]
                {
                    "Differences between STANDARD and current settings:",
                    "            STANDARD             Current Setting",
                    "DIMPOST                          mm",
                    "DIMSCALE    1.0000               2.0000",
                    "DIMASZ      0.1800               2.5000",
                    "DIMEXO      0.0625               1.0000",
                    "DIMTAD      0                    1",
                    "DIMCLRD     BYBLOCK              1 (red)",
                    "DIMLUNIT    2                    4",
                },
                s.History.Skip(beforeStd)
                    .Where(line =>
                        line.StartsWith("Differences ", StringComparison.Ordinal)
                        || line.StartsWith("            ", StringComparison.Ordinal)
                        || line.StartsWith("DIM", StringComparison.Ordinal)
                    )
                    .ToArray()
            );

            // AutoCAD 2021 probe5 CASE 1: two saved styles with the same Dimtxsty omit DIMTXSTY.
            Run(s, "NOPE");
            doc.Database.Dimasz = 3.5;
            Run(s, "-DIMSTYLE", "Save", "S3");
            Run(s, "-DIMSTYLE", "Restore", "S2");
            int beforeS3 = s.History.Count;
            Run(s, "-DIMSTYLE", "Variables", "~S3");
            Assert.Equal(NamePrompt, s.PromptText);
            Assert.Equal(
                new[]
                {
                    "Differences between S3 and current settings:",
                    "            S3                   Current Setting",
                    "DIMASZ      3.5000               2.5000",
                },
                s.History.Skip(beforeS3)
                    .Where(line =>
                        line.StartsWith("Differences ", StringComparison.Ordinal)
                        || line.StartsWith("            ", StringComparison.Ordinal)
                        || line.StartsWith("DIM", StringComparison.Ordinal)
                    )
                    .ToArray()
            );

            // Variables: invalid name re-prompts; unknown name without ~ prints error and exits.
            Run(s, "a:b");
            Assert.Equal(NamePrompt, s.PromptText);
            Assert.Equal("Invalid style name.", s.History.Last());

            Run(s, "NOPE");
            Assert.False(s.IsRunning);
            Assert.Equal("Unknown dimension style.", s.History.Last());
        }

        [Fact]
        public void M5_DimDiameterAndQDimDiameter_WriteUnicodeEmptySetInBlockMText()
        {
            // AutoCAD 2021 (probe1b:96, probe3:66,85,108): *D MTEXT uses U+2205 ('∅'), not "%%c".
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc, "CIRCLE", P(50, 50), "8");
            string circle = Assert.Single(All<DxfCircle>(doc.ModelSpace)).Handle;

            Run(s, "DIMDIAMETER", new[] { circle }, P(65, 50));
            DxfDiametricDimension dia = All<DxfDiametricDimension>(doc.ModelSpace).Last();
            Assert.Contains("\u220516.0000", BlockMText(dia), StringComparison.Ordinal);
            Assert.DoesNotContain("%%c", BlockMText(dia), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Dimension text = 16.0000", s.History);

            // Redraw and DIMTEDIT preserve U+2205.
            CadCommands.Redraw(dia);
            Assert.Contains("\u220516.0000", BlockMText(dia), StringComparison.Ordinal);
            Run(s, "DIMTEDIT", new[] { dia.Handle }, P(70, 55));
            Assert.Contains(
                "\u220516.0000",
                BlockMText(Entity<DxfDiametricDimension>(doc, dia.Handle)),
                StringComparison.Ordinal
            );

            // DIMALT=1 writes U+2205 on both primary and alternate values.
            doc.Database.Dimalt = true;
            Run(s, "DIMDIAMETER", new[] { circle }, P(50, 65));
            DxfDiametricDimension diaAlt = All<DxfDiametricDimension>(doc.ModelSpace).Last();
            Assert.Equal("\\A1;\u220516.0000 [\u2205406.40]", BlockMText(diaAlt));
            doc.Database.Dimalt = false;

            // QDIM -> Diameter also writes U+2205.
            Run(s, "QDIM", new[] { circle }, Enter, "D", P(65, 65));
            DxfDiametricDimension qdimDia = All<DxfDiametricDimension>(doc.ModelSpace).Last();
            Assert.Contains("\u220516.0000", BlockMText(qdimDia), StringComparison.Ordinal);
            Assert.DoesNotContain("%%c", BlockMText(qdimDia), StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void M6_DimBreak_PreservesLinetypeOnSplitLines_AndRepromptsOnWrongPick()
        {
            // AutoCAD 2021 (probe2:99-103, probe4:102-119): wrong pick reports "Selected object is not a dimension or multileader."
            // and re-prompts; broken line segments preserve the original linetype.
            CadDocument doc = Blank();
            var dashed = new DxfLinetypeTableRecord { Name = "DASHED", PatternLength = 0.75 };
            doc.Database.LinetypeTable.Add(dashed);
            doc.Database.Dimtad = 0;
            doc.Database.Dimltype = dashed;
            doc.Database.Dimltex1 = dashed;
            CadCommandSession s = Start(doc);
            Run(s, "DIMLINEAR", P(0, 0), P(20, 0), P(10, 10));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            Run(s, "LINE", P(5, -2), P(5, 15), Enter);
            string cutV = All<DxfLine>(doc.ModelSpace).Last().Handle;
            Run(s, "LINE", P(-2, 5), P(25, 5), Enter);

            Run(s, "DIMBREAK", new[] { cutV });
            Assert.Equal("Selected object is not a dimension or multileader.", s.History.Last());
            Assert.Equal("Select dimension to add/remove break or [Multiple]:", s.PromptText);

            Run(s, new[] { dim.Handle }, "Auto");
            Assert.False(s.IsRunning);

            List<DxfLine> lines = PictureLines(Entity<DxfRotatedDimension>(doc, dim.Handle));
            List<DxfLine> ext1 = lines
                .Where(l => Math.Abs(l.StartPoint.X) < Tol.EqualPoint && Math.Abs(l.EndPoint.X) < Tol.EqualPoint)
                .ToList();
            List<DxfLine> ext2 = lines
                .Where(l =>
                    Math.Abs(l.StartPoint.X - 20.0) < Tol.EqualPoint && Math.Abs(l.EndPoint.X - 20.0) < Tol.EqualPoint
                )
                .ToList();
            List<DxfLine> dimLines = lines
                .Where(l =>
                    Math.Abs(l.StartPoint.Y - 10.0) < Tol.EqualPoint && Math.Abs(l.EndPoint.Y - 10.0) < Tol.EqualPoint
                )
                .ToList();

            Assert.Equal(2, ext1.Count);
            Assert.All(ext1, l => Assert.Equal("DASHED", l.Linetype));
            Assert.Equal(2, ext2.Count);
            Assert.All(ext2, l => Assert.NotEqual("DASHED", l.Linetype));
            Assert.True(dimLines.Count >= 3);
            Assert.All(dimLines, l => Assert.Equal("DASHED", l.Linetype));
        }

        [Fact]
        public void M7_DimSpace_RepromptsOnWrongBaseAndNegativeSpacing()
        {
            // AutoCAD 2021 (probe2:155-182, p1:275-369, probe5:M7_CASE1-4):
            // non-dimension base prints "Selected object is not a dimension." and re-prompts;
            // radial/ordinate base is accepted with no message and prints "Ignoring unsupported dimension type."
            // after spacing value (spacing remaining linears from the first supported one);
            // negative spacing prints "Invalid spacing value, spacing value cannot be negative." and re-prompts.
            CadDocument doc = Blank();
            CadCommandSession s = Start(doc);
            Run(s, "LINE", P(0, 40), P(20, 40), Enter);
            string line = Assert.Single(All<DxfLine>(doc.ModelSpace)).Handle;
            Run(s, "CIRCLE", P(50, 40), "8");
            string circle = Assert.Single(All<DxfCircle>(doc.ModelSpace)).Handle;
            Run(s, "DIMRADIUS", new[] { circle }, P(65, 40));
            string rad = Assert.Single(All<DxfRadialDimension>(doc.ModelSpace)).Handle;
            Run(s, "DIMORDINATE", P(80, 90), P(80, 100));
            string ord = Assert.Single(All<DxfOrdinateDimension>(doc.ModelSpace)).Handle;
            Run(s, "DIMLINEAR", P(0, 60), P(20, 60), P(10, 70));
            Run(s, "DIMLINEAR", P(0, 60), P(25, 60), P(10, 73));
            List<DxfRotatedDimension> dims = All<DxfRotatedDimension>(doc.ModelSpace);

            // Non-dimension base re-prompts; radial base is accepted silently and spaces s1/s2 with message after value.
            Run(s, "DIMSPACE", new[] { line });
            Assert.Equal("Selected object is not a dimension.", s.History.Last());
            Assert.Equal("Select base dimension:", s.PromptText);

            Run(s, (object)new[] { rad });
            Assert.Equal("Select dimensions to space:", s.PromptText);

            Run(s, new[] { dims[0].Handle, dims[1].Handle }, Enter, "-2");
            Assert.Equal("Invalid spacing value, spacing value cannot be negative.", s.History.Last());
            Assert.Equal("Enter value or [Auto] <Auto>:", s.PromptText);

            Run(s, "5");
            Assert.False(s.IsRunning);
            Assert.Equal("Ignoring unsupported dimension type.", s.History.Last());
            Assert.True(
                Math.Abs(Entity<DxfRotatedDimension>(doc, dims[0].Handle).DimLinePoint.Y - 70.0) < Tol.EqualPoint
            );
            Assert.True(
                Math.Abs(Entity<DxfRotatedDimension>(doc, dims[1].Handle).DimLinePoint.Y - 75.0) < Tol.EqualPoint
            );

            // Linear base with an ordinate selected prints "Ignoring unsupported dimension type." once and spaces the linear.
            Run(s, "DIMLINEAR", P(0, 90), P(20, 90), P(10, 100));
            Run(s, "DIMLINEAR", P(0, 90), P(25, 90), P(10, 103));
            List<DxfRotatedDimension> secondPair = All<DxfRotatedDimension>(doc.ModelSpace).Skip(2).ToList();
            int beforeOrdRun = s.History.Count;
            Run(s, "DIMSPACE", new[] { secondPair[0].Handle }, new[] { ord, secondPair[1].Handle }, Enter, "5");
            Assert.False(s.IsRunning);
            List<string> ordRunLines = s.History.Skip(beforeOrdRun).ToList();
            Assert.Single(ordRunLines, l => l == "Ignoring unsupported dimension type.");
            Assert.DoesNotContain(ordRunLines, l => l.Contains("not parallel"));
            Assert.True(
                Math.Abs(Entity<DxfRotatedDimension>(doc, secondPair[1].Handle).DimLinePoint.Y - 105.0) < Tol.EqualPoint
            );

            // Radial base with only one supported dimension selected exits with "Invalid Input." (probe5 CASE 2).
            Run(s, "DIMSPACE", new[] { rad }, new[] { dims[0].Handle }, Enter);
            Assert.False(s.IsRunning);
            Assert.Equal("Invalid Input.", s.History.Last());

            // Linear base with only a radial dimension selected exits with "Invalid Input." and no value prompt (q1:199-219).
            Run(s, "DIMSPACE", new[] { dims[0].Handle }, new[] { rad }, Enter);
            Assert.False(s.IsRunning);
            Assert.Equal("Invalid Input.", s.History.Last());
            Assert.True(
                Math.Abs(Entity<DxfRotatedDimension>(doc, dims[0].Handle).DimLinePoint.Y - 70.0) < Tol.EqualPoint
            );
        }

        [Fact]
        public void M8_DimJogLine_RemoveKeepsPositionXData_AddEnterRestores_AndWrongPickReprompts()
        {
            // AutoCAD 2021 (probe2:197-260, probe3:165-190, probe4:125-155):
            // Wrong pick reports "Object selected is not a linear dimension." and re-prompts in both Add and Remove;
            // Remove clears bit 0 (3->2, 1->0) keeping 1010 position; Add+Enter restores saved custom position.
            CadDocument doc = Blank();
            CadCommandSession s = Start(doc);
            Run(s, "LINE", P(0, 40), P(20, 40), Enter);
            string line = Assert.Single(All<DxfLine>(doc.ModelSpace)).Handle;
            Run(s, "CIRCLE", P(50, 40), "8");
            string circle = Assert.Single(All<DxfCircle>(doc.ModelSpace)).Handle;
            Run(s, "DIMRADIUS", new[] { circle }, P(65, 40));
            string rad = Assert.Single(All<DxfRadialDimension>(doc.ModelSpace)).Handle;
            Run(s, "DIMLINEAR", P(0, 100), P(30, 100), P(15, 110));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            int baseLines = PictureLines(dim).Count;

            // Add: wrong picks re-prompt with AutoCAD's message.
            Run(s, "DIMJOGLINE", new[] { line });
            Assert.Equal("Object selected is not a linear dimension.", s.History.Last());
            Assert.Equal("Select dimension to add jog or [Remove]:", s.PromptText);

            Run(s, (object)new[] { rad });
            Assert.Equal("Object selected is not a linear dimension.", s.History.Last());
            Assert.Equal("Select dimension to add jog or [Remove]:", s.PromptText);

            Run(s, new[] { dim.Handle }, P(8, 110));
            Assert.False(s.IsRunning);
            dim = Entity<DxfRotatedDimension>(doc, dim.Handle);
            IReadOnlyList<DxfTypedValue> added = dim.GetXDataForApplication("ACAD_DSTYLE_DIMJAG_POSITION");
            Assert.NotNull(added);
            Assert.Equal("3", added[2].Value.Trim());
            Assert.True(Math.Abs(double.Parse(added[4].Value, CultureInfo.InvariantCulture) - 8.0) < Tol.EqualPoint);
            Assert.Equal(baseLines + 4, PictureLines(dim).Count);

            // Remove: wrong picks re-prompt; valid pick sets flag 2 while keeping (8, 110) and hides jog strokes.
            Run(s, "DIMJOGLINE", "R", new[] { line });
            Assert.Equal("Object selected is not a linear dimension.", s.History.Last());
            Assert.Equal("Select jog to remove:", s.PromptText);

            Run(s, (object)new[] { rad });
            Assert.Equal("Object selected is not a linear dimension.", s.History.Last());
            Assert.Equal("Select jog to remove:", s.PromptText);

            Run(s, (object)new[] { dim.Handle });
            Assert.False(s.IsRunning);
            dim = Entity<DxfRotatedDimension>(doc, dim.Handle);
            IReadOnlyList<DxfTypedValue> removed = dim.GetXDataForApplication("ACAD_DSTYLE_DIMJAG_POSITION");
            Assert.NotNull(removed);
            Assert.Equal("2", removed[2].Value.Trim());
            Assert.True(Math.Abs(double.Parse(removed[4].Value, CultureInfo.InvariantCulture) - 8.0) < Tol.EqualPoint);
            Assert.True(
                Math.Abs(double.Parse(removed[5].Value, CultureInfo.InvariantCulture) - 110.0) < Tol.EqualPoint
            );
            Assert.Equal(baseLines, PictureLines(dim).Count);

            // Removing again when jog is already hidden re-prompts "Select jog to remove:".
            Run(s, "DIMJOGLINE", "R", new[] { dim.Handle });
            Assert.Equal("Select jog to remove:", s.PromptText);
            Run(s, Enter);
            Assert.False(s.IsRunning);

            // Re-adding with Enter restores the saved custom position (8, 110) with flag 3.
            Run(s, "DIMJOGLINE", new[] { dim.Handle }, Enter);
            Assert.False(s.IsRunning);
            dim = Entity<DxfRotatedDimension>(doc, dim.Handle);
            IReadOnlyList<DxfTypedValue> restored = dim.GetXDataForApplication("ACAD_DSTYLE_DIMJAG_POSITION");
            Assert.NotNull(restored);
            Assert.Equal("3", restored[2].Value.Trim());
            Assert.True(Math.Abs(double.Parse(restored[4].Value, CultureInfo.InvariantCulture) - 8.0) < Tol.EqualPoint);
            Assert.Equal(baseLines + 4, PictureLines(dim).Count);

            // Fresh dim + Enter sets flag 1; Remove sets flag 0 while keeping position.
            Run(s, "DIMLINEAR", P(0, 140), P(30, 140), P(15, 150));
            DxfRotatedDimension fresh = All<DxfRotatedDimension>(doc.ModelSpace).Last();
            Run(s, "DIMJOGLINE", new[] { fresh.Handle }, Enter);
            fresh = Entity<DxfRotatedDimension>(doc, fresh.Handle);
            IReadOnlyList<DxfTypedValue> freshAdded = fresh.GetXDataForApplication("ACAD_DSTYLE_DIMJAG_POSITION");
            Assert.NotNull(freshAdded);
            Assert.Equal("1", freshAdded[2].Value.Trim());
            double freshX = double.Parse(freshAdded[4].Value, CultureInfo.InvariantCulture);

            Run(s, "DIMJOGLINE", "R", new[] { fresh.Handle });
            fresh = Entity<DxfRotatedDimension>(doc, fresh.Handle);
            IReadOnlyList<DxfTypedValue> freshRemoved = fresh.GetXDataForApplication("ACAD_DSTYLE_DIMJAG_POSITION");
            Assert.NotNull(freshRemoved);
            Assert.Equal("0", freshRemoved[2].Value.Trim());
            Assert.True(
                Math.Abs(double.Parse(freshRemoved[4].Value, CultureInfo.InvariantCulture) - freshX) < Tol.EqualPoint
            );
            Assert.Equal(baseLines, PictureLines(fresh).Count);
        }
    }
}
