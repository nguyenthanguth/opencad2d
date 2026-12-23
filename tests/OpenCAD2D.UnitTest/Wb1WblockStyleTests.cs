using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Which dimension styles the file -WBLOCK writes has, and its MEASUREMENT, as AutoCAD 2021 writes them (accoreconsole,
    /// <c>.claude/tmp/wb1/ac</c>): the styles the head of the DIMSTYLE table lists (340), the current one and those the written
    /// objects are drawn in, and no other.
    /// </summary>
    public sealed class Wb1WblockStyleTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "Wb1Wblock-" + Guid.NewGuid().ToString("N"));

        public Wb1WblockStyleTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            Directory.Delete(_folder, true);
        }

        /// <summary>A new metric drawing with a line and, after it, a style of each name, its text 3 high and up by 0.1.</summary>
        private static CadDocument Source(params string[] styles)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));

            for (int i = 0; i < styles.Length; i++)
            {
                DxfDimStyleTableRecord style = database.GetDimstyleData();
                style.Name = styles[i];
                style.Dimtxt = 3.0 + (i / 10.0);
                database.DimStyleTable.Add(style);
            }

            return CadDocument.From(database, "source.dxf");
        }

        private DxfDatabase Wblock(CadDocument document, string kind, params object[] source)
        {
            string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + kind);
            CadCommandSession session = Run(
                Session(document),
                new object[] { "-WBLOCK", path }
                    .Concat(source)
                    .ToArray()
            );
            Assert.False(session.IsRunning, string.Join(Environment.NewLine, session.History));
            Assert.True(File.Exists(path), string.Join(Environment.NewLine, session.History));
            return CadDrawingFile.Open(path);
        }

        private DxfDatabase WblockLine(CadDocument document, string kind = ".dxf") =>
            Wblock(document, kind, Enter, "0,0", new[] { Line(document) }, Enter);

        private static string Line(CadDocument document) =>
            document.Database.ModelSpace.OfType<DxfLine>().First().Handle;

        private static string[] Names(DxfDatabase database) =>
            database
                .DimStyleTable.Cast<DxfDimStyleTableRecord>()
                .Select(s => s.Name)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();

        /// <summary>The drawing with a style taken out of the list in the head of its DIMSTYLE table.</summary>
        private static CadDocument Unlisted(CadDocument document, params string[] styles)
        {
            var handles = new HashSet<string>(
                styles.Select(s => document.Database.DimStyleTable[s].Handle),
                StringComparer.OrdinalIgnoreCase
            );
            List<string> lines = document.Database.ToText().Replace("\r", string.Empty).Split('\n').ToList();
            int count = lines.IndexOf("AcDbDimStyleTable") + 1;
            Assert.Equal("71", lines[count].Trim());
            int left = 0;

            for (int i = count + 2; lines[i].Trim() == "340"; )
            {
                if (handles.Contains(lines[i + 1].Trim()))
                {
                    lines.RemoveRange(i, 2);
                }
                else
                {
                    left++;
                    i += 2;
                }
            }

            lines[count + 1] = left.ToString(CultureInfo.InvariantCulture);
            return CadDocument.From(DxfDatabase.Parse(string.Join("\n", lines)), "unlisted.dxf");
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void TheFile_HasTheUsersStyles_ThatNothingUses(string kind)
        {
            CadDocument document = Source("ZZZ", "AAA", "CUR");
            CadDimStyleEditor.SetCurrent(document, "CUR");

            DxfDatabase written = WblockLine(document, kind);

            Assert.Equal(new[] { "AAA", "Annotative", "CUR", "ISO-25", "ZZZ" }, Names(written));
            Assert.Equal(3.0, written.DimStyleTable["ZZZ"].Dimtxt, 9);
            Assert.Equal("CUR", written.Dimstyle);

            // The written file lists them too, so that a WBLOCK of it writes them again.
            CadDocument again = CadDocument.From(written, "again.dxf");
            Assert.Equal(Names(written), Names(WblockLine(again, kind)));
        }

        [Fact]
        public void TheFile_HasNoUnusedChildStyle_AndTheChildADimensionInItUses()
        {
            CadDocument document = Source("ABC", "ABC$0", "ABC$4", "OTHER", "OTHER$2");
            CadDimStyleEditor.SetCurrent(document, "ABC");

            Assert.Equal(new[] { "ABC", "Annotative", "ISO-25", "OTHER" }, Names(WblockLine(document)));

            Run(Session(document), "DIMLINEAR", "0,0", "100,0", "50,50");
            DxfDatabase written = Wblock(document, ".dxf", Enter, "0,0", "ALL", Enter);

            Assert.Equal(new[] { "ABC", "ABC$0", "Annotative", "ISO-25", "OTHER" }, Names(written));
            Assert.Equal("ABC$0", written.ModelSpace.OfType<DxfDimension>().Single().DimensionStyleName);
        }

        [Fact]
        public void AStyleTheHeadDoesNotList_ComesOnlyWithWhatIsDrawnInIt()
        {
            CadDocument made = Source("LISTED", "OLD", "DRAWN", "PARENT", "PARENT$0");
            Run(Session(made), "-DIMSTYLE", "Restore", "DRAWN", "DIMLINEAR", "0,0", "100,0", "50,50");
            Run(Session(made), "-DIMSTYLE", "Restore", "PARENT", "DIMLINEAR", "0,9", "100,9", "50,59");
            Run(Session(made), "-DIMSTYLE", "Restore", "ISO-25");
            CadDocument document = Unlisted(made, "OLD", "DRAWN", "PARENT", "PARENT$0");

            Assert.Equal(new[] { "Annotative", "ISO-25", "LISTED" }, Names(WblockLine(document)));

            // A child that is used comes alone, as AutoCAD writes it.
            Assert.Equal(
                new[] { "Annotative", "DRAWN", "ISO-25", "LISTED", "PARENT$0" },
                Names(Wblock(document, ".dxf", Enter, "0,0", "ALL", Enter))
            );
        }

        [Fact]
        public void TheEntireDrawing_HasTheSameStyles()
        {
            CadDocument made = Source("LISTED", "LISTED$0", "OLD", "DRAWN");
            Run(Session(made), "-DIMSTYLE", "Restore", "DRAWN", "DIMLINEAR", "0,0", "100,0", "50,50");
            Run(Session(made), "-DIMSTYLE", "Restore", "ISO-25");
            CadDocument document = Unlisted(made, "OLD", "DRAWN");

            DxfDatabase written = Wblock(document, ".dxf", "*");

            Assert.Equal(new[] { "Annotative", "DRAWN", "ISO-25", "LISTED" }, Names(written));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TheFile_HasTheDrawingsMeasurement(bool metric)
        {
            DxfDatabase database = metric ? CadTemplate.CreateMetric() : CadTemplate.CreateImperial();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));
            CadDocument document = CadDocument.From(database, "source.dxf");
            DxfMeasurementValue expected = metric ? DxfMeasurementValue.Metric : DxfMeasurementValue.English;

            Assert.Equal(expected, WblockLine(document).Measurement);
            Run(Session(document), "-BLOCK", "DOOR", "0,0", "ALL", Enter);
            Assert.Equal(expected, Wblock(document, ".dwg", "DOOR").Measurement);
        }

        /// <summary>A drawing of R12: a line, a dimension style CUR (current) and OTHER, neither used.</summary>
        private static CadDocument R12() =>
            CadDocument.From(
                DxfDatabase.Parse(
                    string.Join(
                        "\n",
                        (
                            "0 SECTION 2 HEADER 9 $ACADVER 1 AC1009 9 $DIMSTYLE 2 CUR 9 $DIMTXT 40 5.0 0 ENDSEC "
                            + "0 SECTION 2 TABLES 0 TABLE 2 STYLE 70 1 0 STYLE 2 NOTES 70 0 40 0.0 41 0.8 50 0.0 71 0 "
                            + "42 2.5 3 romans.shx 4 x.shx 0 ENDTAB 0 TABLE 2 DIMSTYLE 70 3 "
                            + "0 DIMSTYLE 2 STANDARD 70 0 140 0.18 0 DIMSTYLE 2 CUR 70 0 140 5.0 41 4.0 "
                            + "0 DIMSTYLE 2 OTHER 70 0 140 7.0 0 ENDTAB 0 ENDSEC "
                            + "0 SECTION 2 ENTITIES 0 LINE 8 0 10 0 20 0 11 9 21 0 "
                            + "0 ENDSEC 0 EOF"
                        ).Split(' ')
                    )
                ),
                "r12.dxf"
            );

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void ADrawingOfR12_GivesItsCurrentStyle_AndNotTheNewDrawings(string kind)
        {
            DxfDatabase written = WblockLine(R12(), kind);

            Assert.Equal(new[] { "CUR" }, Names(written));
            Assert.Equal("CUR", written.Dimstyle);
            Assert.Equal(5.0, written.DimStyleTable["CUR"].Dimtxt, 9);
            Assert.Equal(4.0, written.DimStyleTable["CUR"].Dimasz, 9);
        }

        /// <summary>The drawing written as DXF text, every line that is <paramref name="old"/> replaced, and read again.</summary>
        private static CadDocument Rewritten(CadDocument document, string old, string now)
        {
            IEnumerable<string> lines = document
                .Database.ToText()
                .Replace("\r", string.Empty)
                .Split('\n')
                .Select(l => l == old ? now : l);
            return CadDocument.From(DxfDatabase.Parse(string.Join("\n", lines)), "rewritten.dxf");
        }

        [Fact]
        public void TwoStylesOfOneHandle_DoNotStopTheFile()
        {
            CadDocument made = Source("AA", "BB");
            DxfDimStyleTable table = made.Database.DimStyleTable;
            CadDocument document = Rewritten(made, table["BB"].Handle, table["AA"].Handle);

            DxfDatabase written = WblockLine(document);

            Assert.Contains("AA", Names(written));

            // Taking the other out of the entire drawing does not unlist the one that is listed.
            Assert.Contains("AA", Names(Wblock(document, ".dxf", "*")));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AStyleOfAnExternalReference_StaysOutOfAFileOfObjectsOrOfABlock(bool current)
        {
            CadDocument made = Source("XD");

            if (current)
            {
                CadDimStyleEditor.SetCurrent(made, "XD");
            }

            CadDocument document = Rewritten(made, "XD", "xr|XD");
            Assert.True(document.Database.DimStyleTable.Has("xr|XD"));

            DxfDatabase written = WblockLine(document);

            Assert.DoesNotContain(Names(written), n => n.Contains("|"));
            Assert.True(written.DimStyleTable.Has(written.Dimstyle));
            Run(Session(document), "-BLOCK", "DOOR", "0,0", "ALL", Enter);
            Assert.DoesNotContain(Names(Wblock(document, ".dxf", "DOOR")), n => n.Contains("|"));

            // The entire drawing keeps the record. AutoCAD 2021 refuses a DXF with a dimension style of such a name, so the
            // file has it as the drawing's own.
            Assert.Contains("xr$0$XD", Names(Wblock(document, ".dxf", "*")));
        }

        [Fact]
        public void TheEntireDrawing_KeepsAStyleAnXrecordPointsAt()
        {
            CadDocument made = Source("HELD", "GONE");
            Run(
                Session(made),
                "(dictadd (namedobjdict) \"MYREC\" (entmakex (list '(0 . \"XRECORD\") '(100 . \"AcDbXrecord\") "
                    + "(cons 340 (tblobjname \"DIMSTYLE\" \"HELD\")))))"
            );
            CadDocument document = Unlisted(made, "HELD", "GONE");

            DxfDatabase written = Wblock(document, ".dxf", "*");

            Assert.Contains("HELD", Names(written));
            Assert.DoesNotContain("GONE", Names(written));
        }

        [Fact]
        public void AnUnusedListedStyle_ComesWithItsTextStyleArrowheadAndLinetype()
        {
            CadDocument made = Source();
            DxfDatabase database = made.Database;
            Run(Session(made), "-STYLE", "NOTES", "romans.shx", "0", "0.9", "0", "No", "No", "No");
            Run(Session(made), "TEXTSTYLE", "Standard");
            Run(Session(made), "CIRCLE", "50,50", "1", "-BLOCK", "ARW", "50,50", "L", Enter);
            var dashed = new DxfLinetypeTableRecord { Name = "SITEDASH", NumDashes = 2 };
            dashed.SetDashLengthAt(0, 6.0);
            dashed.SetDashLengthAt(1, -3.0);
            dashed.PatternLength = 9.0;
            database.LinetypeTable.Add(dashed);
            DxfDimStyleTableRecord style = database.GetDimstyleData();
            style.Name = "FULL";
            style.Dimtxsty = database.TextStyleTable["NOTES"];
            style.Dimblk = database.BlockTable["ARW"];
            style.Dimltype = database.LinetypeTable["SITEDASH"];
            database.DimStyleTable.Add(style);

            DxfDimStyleTableRecord written = WblockLine(made).DimStyleTable["FULL"];

            Assert.Equal("NOTES", written.Dimtxsty.Name);
            Assert.Equal("ARW", written.Dimblk.Name);
            Assert.Equal("SITEDASH", written.Dimltype.Name);
        }
    }
}
