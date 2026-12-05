using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Regression tests for audit12 LOW findings 77-83 in scope.</summary>
    public sealed class Audit12ViewLowTests
    {
        // Row 77: CadDocument.Handles truncated DXF without trailing newline and max ulong handle overflow.
        [Fact]
        public void CadDocument_Handles_HandlesTruncatedHeaderLineAndMaxUlongHandle()
        {
            string r12MaxHandle = string.Join(
                "\n",
                "  0",
                "SECTION",
                "  2",
                "HEADER",
                "  9",
                "$ACADVER",
                "  1",
                "AC1009",
                "  9",
                "$HANDLING",
                " 70",
                "     0",
                "  9",
                "$HANDSEED",
                "  5",
                "FFFFFFFFFFFFFFFF",
                "  0",
                "ENDSEC",
                "  0",
                "SECTION",
                "  2",
                "ENTITIES",
                "  0",
                "LINE",
                "  8",
                "0",
                " 10",
                "0.0",
                " 20",
                "0.0",
                " 11",
                "10.0",
                " 21",
                "0.0",
                "  0",
                "ENDSEC",
                "  0",
                "EOF",
                ""
            );
            using (var ms = new MemoryStream(Encoding.ASCII.GetBytes(r12MaxHandle)))
            {
                DxfDatabase db = DxfDatabase.Open(ms);
                CadDocument doc = CadDocument.From(db, "maxhandle.dxf");
                DxfLine line = Assert.Single(All<DxfLine>(doc.ModelSpace));
                Assert.False(string.IsNullOrEmpty(line.Handle));
                Assert.NotEqual("0", line.Handle);
            }
        }

        // Row 78: Degenerate bounds/scales in MaximizeViewport and CadViewports.
        [Fact]
        public void Viewports_DegenerateInfinityAndTinyScale_AreRejectedSafely()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            doc.CurrentSpace = doc.Spaces[1];
            Run(session, "MV", P(10, 10), P(110, 110));
            string vp = All<DxfViewport>(doc.CurrentSpace).Last().Handle;

            CadEditResult infBox = doc.MaximizeViewport(
                vp,
                new DisplayBox(double.NegativeInfinity, 0, double.PositiveInfinity, 100)
            );
            Assert.False(infBox.Succeeded);

            Assert.Equal(string.Empty, CadViewports.ScaleName(1E-320));

            DxfViewport viewport = Entity<DxfViewport>(doc, vp);
            CadViewports.Fit(viewport, DisplayBox.Empty, out GeoPoint2 center, out double height);
            Assert.False(double.IsNaN(center.X));
            Assert.False(double.IsNaN(height));
        }

        // Row 79: CadDrawingFile.ClearReadOnly must preserve Hidden attribute on existing .bak or target.
        [Fact]
        public void CadDrawingFile_WriteAtomically_PreservesHiddenAttributeWhenClearingReadOnly()
        {
            string folder = TestRun.Folder("audit12-r79", Guid.NewGuid().ToString("N"));
            string target = Path.Combine(folder, "plan.dxf");
            string bak = Path.Combine(folder, "plan.bak");
            File.WriteAllText(target, "OLD");
            File.WriteAllText(bak, "OLDER_BAK");
            File.SetAttributes(bak, FileAttributes.ReadOnly | FileAttributes.Hidden);

            try
            {
                // Hold bak with FileShare.Read so SetAside cannot move it, and mark target ReadOnly so save fails
                // after ClearReadOnly(bak) runs: bak's Hidden flag must survive.
                File.SetAttributes(target, FileAttributes.ReadOnly);
                using (new FileStream(bak, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    Assert.Throws<UnauthorizedAccessException>(() =>
                        CadDrawingFile.WriteAtomically(target, temp => File.WriteAllText(temp, "NEW"), keepBackup: true)
                    );
                }

                FileAttributes attrs = File.GetAttributes(bak);
                Assert.True((attrs & FileAttributes.Hidden) != 0, "Hidden attribute on .bak must not be stripped.");
            }
            finally
            {
                if (File.Exists(target))
                {
                    File.SetAttributes(target, FileAttributes.Normal);
                }

                if (File.Exists(bak))
                {
                    File.SetAttributes(bak, FileAttributes.Normal);
                }
            }
        }

        // Row 80: CadPaths.CompareFiles normalizes slashes/dot-segments before LongPath for missing files.
        [Fact]
        public void CadPaths_CompareFiles_MissingFilesWithSlashesAndDotDotMatch()
        {
            string folder = TestRun.Folder("audit12-r80", Guid.NewGuid().ToString("N"));
            string a = Path.Combine(folder, "sub", "..", "new.dwg").Replace('\\', '/');
            string b = Path.Combine(folder, "new.dwg");

            Assert.Equal(CadFileComparison.Same, CadPaths.CompareFiles(a, b));
        }

        // Row 81: CadProgressMeter stops mutating after Stop() and reports 29% for 0.29.
        [Fact]
        public void CadProgressMeter_StopsUpdatingAfterStopAndRoundsIeee754DecimalsAccurately()
        {
            var progress = new CadProgress();
            CadProgressMeter meter = progress.Start("Work");

            meter.Report(0.29);
            Assert.Equal(29, meter.Percent);
            meter.Report(0.57);
            Assert.Equal(57, meter.Percent);
            meter.Report(0.58);
            Assert.Equal(58, meter.Percent);
            meter.Report(0.405);
            Assert.Equal(40, meter.Percent);

            meter.SetLimit(10);
            meter.MeterProgress();
            Assert.Equal(1, meter.Position);
            meter.Stop();

            meter.MeterProgress();
            Assert.Equal(1, meter.Position);
            meter.SetLimit(99);
            Assert.Equal(10, meter.Limit);
        }

        // Row 82: CadProperties deduplicates handles, handles null setter input, DxfColorMethod.None, and Dimdsep == '\0'.
        [Fact]
        public void CadProperties_EdgeCases_DedupNullSetterNoneColorAndNullDimdsep()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            string h = All<DxfLine>(doc.ModelSpace).Single().Handle;

            // Duplicate handles in Describe -> "Line (1)", not "Line (2)".
            CadSelectionInfo info = CadProperties.Describe(doc, doc.ModelSpace, new[] { h, h.ToLowerInvariant() });
            Assert.Equal("Line (1)", info.Label);

            // Null input to typed setters returns validation message instead of throwing NRE.
            CadPropertyRow numRow = CadPropertyRow.Number("X", 1.0, _ => null);
            Assert.NotNull(numRow.Setter(null));
            CadPropertyRow colorRow = CadPropertyRow.Color(
                "Color",
                DxfColor.FromColorIndex(DxfColorMethod.None, 0),
                _ => null
            );
            Assert.Equal("None", colorRow.Value);
            Assert.NotNull(colorRow.Setter(null));
            CadPropertyRow lwRow = CadPropertyRow.Lineweight("LW", DxfLineWeight.ByLayer, _ => null);
            Assert.NotNull(lwRow.Setter(null));

            // Dimdsep == '\0' displays "." rather than "\0".
            Run(session, "DIMLINEAR", P(0, 0), P(20, 0), P(10, 5));
            DxfDimension dim = All<DxfDimension>(doc.ModelSpace).Single();
            doc.ApplyEdit(
                "SEP",
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.PropertyChanged, dim.Handle, "Decimal separator", null, null),
                },
                s => ((DxfDimension)s.Document.FindEntity(dim.Handle)).Dimdsep = '\0'
            );
            string sep = CadProperties
                .Describe(doc, doc.ModelSpace, new[] { dim.Handle })
                .Groups.SelectMany(g => g.Rows)
                .First(r => r.Label == "Decimal separator")
                .Value;
            Assert.Equal(".", sep);
        }

        // Row 83: PickIndex.Polygons NaN fence/polygon safety and case-insensitive handle dedup.
        [Fact]
        public void PickIndex_Polygons_HandlesNaNAndMixedCaseHandlesWithoutDuplicates()
        {
            var list = new DisplayList2();
            var style = new DisplayStyle(0xFFFFFF, 0.25, null);
            list.Add(new DisplayPolyline2(new[] { 0.0, 0.0, 10.0, 0.0 }, false, style, "a1", "0"));
            list.Add(new DisplayPolyline2(new[] { 5.0, -5.0, 5.0, 5.0 }, false, style, "A1", "0"));
            var index = new PickIndex(list);

            GeoPoint2[] nanFence = { new GeoPoint2(double.NaN, 0), new GeoPoint2(10, 0) };
            Assert.Empty(index.Fence(nanFence));

            GeoPoint2[] fence = { new GeoPoint2(5, -1), new GeoPoint2(5, 1) };
            Assert.Single(index.Fence(fence));

            GeoPoint2[] sq =
            {
                new GeoPoint2(-1, -1),
                new GeoPoint2(11, -1),
                new GeoPoint2(11, 11),
                new GeoPoint2(-1, 11),
            };
            Assert.Single(index.CrossingPolygon(sq));
        }
    }
}
