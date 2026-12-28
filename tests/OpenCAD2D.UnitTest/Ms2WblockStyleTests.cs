using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The styles of the file -WBLOCK writes of objects: the drawing's own, never those of the new drawing it is made in,
    /// as AutoCAD 2021 writes them (accoreconsole, <c>.claude/tmp/ms2r2/ac</c> m_line, m_all, m_curan, m_bare, i_*, m_p*).
    /// </summary>
    public sealed class Ms2WblockStyleTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "Ms2Wblock-" + Guid.NewGuid().ToString("N"));

        public Ms2WblockStyleTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            Directory.Delete(_folder, true);
        }

        /// <summary>A new drawing whose every style a new drawing has is changed.</summary>
        private static CadDocument Source(bool metric)
        {
            DxfDatabase database = metric ? CadTemplate.CreateMetric() : CadTemplate.CreateImperial();
            database.TextStyleTable["Standard"].XScale = 0.71;
            database.TextStyleTable["Annotative"].XScale = 0.72;
            database.DimStyleTable["Standard"].Dimtxt = 7.1;
            database.DimStyleTable["Annotative"].Dimtxt = 7.0;
            database.DimStyleTable["Annotative"].Dimasz = 6.0;

            if (metric)
            {
                database.DimStyleTable["ISO-25"].Dimtxt = 7.2;
            }

            database.SetDimstyleData(database.DimStyleTable[database.Dimstyle]);
            ((DxfMLeaderStyle)database.MLeaderStyleDictionary.GetAt("Standard")).TextHeight = 7.4;
            ((DxfMLeaderStyle)database.MLeaderStyleDictionary.GetAt("Annotative")).TextHeight = 7.5;
            CadTableStyleEditor.Find(database, "Standard").SetTextHeight(7.6, DxfRowType.DataRow);
            ((DxfMlineStyle)database.MLStyleDictionary.GetAt("Standard")).Apply(
                new DxfMlineStyleSettings { Description = "SOURCE" }
            );
            database.LayerTable["0"].Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3);
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));
            return CadDocument.From(database, "source.dxf");
        }

        private DxfDatabase Wblock(CadDocument document, params object[] selection)
        {
            string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".dxf");
            var inputs = new object[] { "-WBLOCK", path, Enter, "0,0" }
                .Concat(selection)
                .ToArray();
            CadCommandSession session = Run(Session(document), inputs);
            Assert.False(session.IsRunning, string.Join(Environment.NewLine, session.History));
            return CadDrawingFile.Open(path);
        }

        private static string[] Names(DxfDatabase database) =>
            database
                .DimStyleTable.Cast<DxfDimStyleTableRecord>()
                .Select(s => s.Name)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();

        private static double MLeaderHeight(DxfDatabase database, string name) =>
            ((DxfMLeaderStyle)database.MLeaderStyleDictionary.GetAt(name)).TextHeight;

        [Fact]
        public void TheFile_KeepsTheDrawingsAnnotativeDimensionStyle_OfADimensionInIt()
        {
            CadDocument document = Source(false);
            Run(Session(document), "-DIMSTYLE", "Restore", "Annotative", "DIMLINEAR", "0,0", "100,0", "50,50");

            DxfDatabase written = Wblock(document, "ALL", Enter);

            Assert.Equal(7.0, written.DimStyleTable["Annotative"].Dimtxt, 9);
            Assert.Equal(6.0, written.DimStyleTable["Annotative"].Dimasz, 9);
            Assert.Equal(DxfAnnotativeStates.True, written.DimStyleTable["Annotative"].Annotative);
            Assert.Equal("Annotative", written.ModelSpace.OfType<DxfDimension>().Single().DimensionStyleName);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TheFile_OfALine_HasTheDrawingsStyles_UsedOrNot(bool metric)
        {
            DxfDatabase written = Wblock(Source(metric), "ALL", Enter);

            // The metric drawing's Standard is neither used nor current, and is left out; the imperial one's is current.
            Assert.Equal(
                metric ? new[] { "Annotative", "ISO-25" } : new[] { "Annotative", "Standard" },
                Names(written)
            );

            if (!metric)
            {
                Assert.Equal(7.1, written.DimStyleTable["Standard"].Dimtxt, 9);
            }

            Assert.Equal(7.0, written.DimStyleTable["Annotative"].Dimtxt, 9);
            Assert.Equal(metric ? "ISO-25" : "Standard", written.Dimstyle);
            Assert.Equal(metric ? 7.2 : 7.1, written.Dimtxt, 9);
            Assert.Equal(0.71, written.TextStyleTable["Standard"].XScale, 9);
            Assert.False(written.TextStyleTable.Has("Annotative"));
            Assert.Equal(7.6, CadTableStyleEditor.Find(written, "Standard").TextHeight(DxfRowType.DataRow), 9);
            Assert.Equal("SOURCE", ((DxfMlineStyle)written.MLStyleDictionary.GetAt("Standard")).Description);
            Assert.Equal(3, written.LayerTable["0"].Color.ColorIndex);

            // An unused multileader style is a new drawing's Standard, and there is no Annotative.
            Assert.NotEqual(7.4, MLeaderHeight(written, "Standard"), 9);
            Assert.False(written.MLeaderStyleDictionary.Contains("Annotative"));
        }

        [Fact]
        public void TheFile_KeepsTheDrawingsMultileaderStyles_OfMultileadersInIt()
        {
            CadDocument document = Source(true);
            foreach (string name in new[] { "Standard", "Annotative" })
            {
                document.Database.MLeaderstyle = name;
                Run(Session(document), "MLEADER", "0,50", "10,60", "c", Enter);
            }

            Assert.Equal(
                new[] { "Annotative", "Standard" },
                document
                    .Database.ModelSpace.OfType<DxfMLeader>()
                    .Select(m => m.MLeaderStyle)
                    .OrderBy(n => n, StringComparer.Ordinal)
            );

            DxfDatabase written = Wblock(document, "ALL", Enter);

            Assert.Equal(7.4, MLeaderHeight(written, "Standard"), 9);
            Assert.Equal(7.5, MLeaderHeight(written, "Annotative"), 9);
            Assert.Equal(
                new[] { "Annotative", "Standard" },
                written
                    .ModelSpace.OfType<DxfMLeader>()
                    .Select(m => m.MLeaderStyle)
                    .OrderBy(n => n, StringComparer.Ordinal)
            );
        }

        /// <summary>What AutoCAD 2021 writes of one line in a new drawing of acadiso.dwt and of acad.dwt (meas1, item 6).</summary>
        [Theory]
        [InlineData(true, new[] { "Annotative", "ISO-25" }, "ISO-25")]
        [InlineData(false, new[] { "Annotative", "Standard" }, "Standard")]
        public void TheFile_OfALineInANewDrawing_HasTheStylesAutoCadWrites(bool metric, string[] styles, string current)
        {
            CadDocument document = CadDocument.From(
                metric ? CadTemplate.CreateMetric() : CadTemplate.CreateImperial(),
                "new.dxf"
            );
            Run(Session(document), "LINE", "0,0", "10,0", Enter);

            DxfDatabase written = Wblock(document, "ALL", Enter);

            Assert.Equal(styles, Names(written));
            Assert.Equal(current, written.Dimstyle);
            Assert.Equal(
                new[] { "Standard" },
                written.TextStyleTable.Cast<DxfTextStyleTableRecord>().Select(t => t.Name)
            );
            Assert.Equal(new[] { "Standard" }, written.MLeaderStyleDictionary.Select(e => e.Key));
            Assert.Equal(new[] { "Standard" }, written.TableStyleDictionary.Select(e => e.Key));
        }

        [Fact]
        public void TheCurrentStyle_ComesWithItsArrowheadTextStyleAndLinetype()
        {
            CadDocument document = Source(true);
            Run(Session(document), "-STYLE", "NOTES", "romans.shx", "0", "0.9", "0", "No", "No", "No");
            var dashed = new DxfLinetypeTableRecord { Name = "SITEDASH", NumDashes = 2 };
            dashed.SetDashLengthAt(0, 6.0);
            dashed.SetDashLengthAt(1, -3.0);
            dashed.PatternLength = 9.0;
            document.Database.LinetypeTable.Add(dashed);
            DxfDimStyleTableRecord style = document.Database.GetDimstyleData();
            style.Name = "SITE";
            style.Dimtxsty = document.Database.TextStyleTable["NOTES"];
            style.Dimltype = document.Database.LinetypeTable["SITEDASH"];
            document.Database.DimStyleTable.Add(style);
            CadDimStyleEditor.Apply(
                document,
                "SITE",
                new Dictionary<string, object> { ["Dimblk"] = "Architectural tick" }
            );
            CadDimStyleEditor.SetCurrent(document, "SITE");

            DxfDatabase written = Wblock(document, "ALL", Enter);

            DxfDimStyleTableRecord made = written.DimStyleTable["SITE"];
            Assert.Equal("SITE", written.Dimstyle);
            Assert.Equal("NOTES", made.Dimtxsty.Name);
            Assert.Equal("SITEDASH", made.Dimltype.Name);
            Assert.Equal("_ArchTick", made.Dimblk.Name, ignoreCase: true);
        }

        [Theory]
        [InlineData("AC1009")]
        [InlineData("AC1015")]
        public void ADrawingOfAnOlderVersion_IsWritten(string version)
        {
            // A DXF of nothing but its version and a line, with no tables.
            DxfDatabase database = DxfDatabase.Parse(
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\n"
                    + version
                    + "\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nLINE\n8\n0\n10\n0\n20\n0\n11\n1\n21\n0\n"
                    + "0\nENDSEC\n0\nEOF\n"
            );
            CadDocument document = CadDocument.From(database, "old.dxf");

            DxfDatabase written = Wblock(document, "ALL", Enter);

            Assert.Single(written.ModelSpace.OfType<DxfLine>());
            Assert.True(written.DimStyleTable.Has(written.Dimstyle));
            Assert.True(written.TextStyleTable.Has("Standard"));
            Assert.True(written.LayerTable.Has("0"));
        }

        [Fact]
        public void AMultilineInTheFile_NamesItsStyle()
        {
            CadDocument document = Source(true);
            Run(Session(document), "MLINE", "0,90", "10,90", Enter);

            DxfDatabase written = Wblock(document, "ALL", Enter);

            // Its 340 is the file's style: AutoCAD 2021 refuses a DXF with a MLINE that has none.
            string text = written.ToText();
            int at = text.IndexOf("\nAcDbMline\n", StringComparison.Ordinal);
            string handle = written.MLStyleDictionary.GetAt("Standard").Handle;
            Assert.Contains("\n340\n" + handle + "\n", text.Substring(at, 120), StringComparison.Ordinal);
        }

        [Fact]
        public void TheFile_OfABlock_KeepsTheDrawingsStyles()
        {
            CadDocument document = Source(true);
            Run(Session(document), "-BLOCK", "DOOR", "0,0", "ALL", Enter);
            string path = Path.Combine(_folder, "door.dxf");

            CadCommandSession session = Run(Session(document), "-WBLOCK", path, "DOOR");

            Assert.False(session.IsRunning, string.Join(Environment.NewLine, session.History));
            DxfDatabase written = CadDrawingFile.Open(path);
            Assert.Equal(7.2, written.DimStyleTable["ISO-25"].Dimtxt, 9);
            Assert.Equal(0.71, written.TextStyleTable["Standard"].XScale, 9);
        }

        [Fact]
        public void TheFile_CarriesTheTextStyleAnnotative_WhereItIsCurrent()
        {
            CadDocument document = Source(true);
            Run(Session(document), "TEXTSTYLE", "Annotative");

            DxfDatabase written = Wblock(document, "ALL", Enter);

            Assert.Equal(0.72, written.TextStyleTable["Annotative"].XScale, 9);
        }

        [Fact]
        public void TheFile_HasNoDimensionStyle_TheDrawingHasNot()
        {
            CadDocument document = Source(true);
            Run(Session(document), "-PURGE", "Dimstyles", "*", "No");

            DxfDatabase written = Wblock(document, "ALL", Enter);

            Assert.Equal(new[] { "ISO-25" }, Names(written));
        }

        [Fact]
        public void TheFile_KeepsStandard_WhereADimensionOfTheDrawingIsDrawnInIt()
        {
            CadDocument document = Source(true);
            Run(Session(document), "-DIMSTYLE", "Restore", "Standard", "DIMLINEAR", "0,0", "100,0", "50,50");
            Run(Session(document), "-DIMSTYLE", "Restore", "ISO-25");
            string line = document.Database.ModelSpace.OfType<DxfLine>().Single().Handle;

            DxfDatabase written = Wblock(document, new[] { line }, Enter);

            Assert.Equal(7.1, written.DimStyleTable["Standard"].Dimtxt, 9);
        }

        /// <summary>A drawing of an older version whose layer 0 and text style Standard are changed.</summary>
        private static CadDocument Older(string version) =>
            CadDocument.From(
                DxfDatabase.Parse(
                    Pairs(
                        "0 SECTION 2 HEADER 9 $ACADVER 1 " + version + " 0 ENDSEC 0 SECTION 2 TABLES",
                        "0 TABLE 2 LAYER 70 1 0 LAYER 2 0 70 0 62 3 6 CONTINUOUS 0 ENDTAB",
                        "0 TABLE 2 STYLE 70 1 0 STYLE 2 STANDARD 70 0 40 0.0 41 0.71 50 0.0 71 0 42 2.5 3 txt 4",
                        " ",
                        "0 ENDTAB 0 ENDSEC 0 SECTION 2 ENTITIES 0 LINE 8 0 10 0 20 0 11 9 21 0 0 ENDSEC 0 EOF"
                    )
                ),
                "older.dxf"
            );

        /// <summary>The lines of a DXF of codes and values written one after another; a line of one blank is an empty value.</summary>
        private static string Pairs(params string[] parts) =>
            string.Join(
                "\n",
                parts.SelectMany(p =>
                    p == " " ? new[] { string.Empty } : p.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                )
            ) + "\n";

        private string WblockText(CadDocument document)
        {
            string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".dxf");
            CadCommandSession session = Run(Session(document), "-WBLOCK", path, Enter, "0,0", "ALL", Enter);
            Assert.False(session.IsRunning, string.Join(Environment.NewLine, session.History));
            Assert.True(File.Exists(path), string.Join(Environment.NewLine, session.History));
            return File.ReadAllText(path);
        }

        /// <summary>The records of a DXF, each the pairs from one group 0 to the next.</summary>
        private static List<List<(int Code, string Value)>> Records(string dxf)
        {
            string[] lines = dxf.Replace("\r", string.Empty).Split('\n');
            var records = new List<List<(int, string)>>();

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                int code = int.Parse(lines[i].Trim(), System.Globalization.CultureInfo.InvariantCulture);

                if (code == 0 || records.Count == 0)
                {
                    records.Add(new List<(int, string)>());
                }

                records[records.Count - 1].Add((code, lines[i + 1].Trim()));
            }

            return records;
        }

        /// <summary>The pointers and handles of extended data that name a handle no record of the file has.</summary>
        private static List<string> Dangling(string dxf)
        {
            List<List<(int Code, string Value)>> records = Records(dxf);
            var handles = new HashSet<string>(
                records.SelectMany(r => r.Where(g => g.Code == 5 || g.Code == 105).Select(g => g.Value)),
                StringComparer.OrdinalIgnoreCase
            );
            return records
                .SelectMany(r =>
                    r.Where(g =>
                            ((g.Code >= 320 && g.Code <= 369) || (g.Code >= 390 && g.Code <= 399) || g.Code == 1005)
                            && g.Value != "0"
                            && g.Value.Length > 0
                            && !handles.Contains(g.Value)
                        )
                        .Select(g => r[0].Value + ":" + g.Code + "=" + g.Value)
                )
                .ToList();
        }

        [Theory]
        [InlineData("AC1009")]
        [InlineData("AC1015")]
        public void TheDxfOfAnOlderDrawing_GivesEveryLayerAPlotStyle(string version)
        {
            string written = WblockText(Older(version));

            List<List<(int Code, string Value)>> layers = Records(written).Where(r => r[0].Value == "LAYER").ToList();
            Assert.NotEmpty(layers);
            Assert.All(layers, l => Assert.Contains(l, g => g.Code == 390));
            DxfDatabase file = DxfDatabase.Parse(written);
            Assert.Equal(3, file.LayerTable["0"].Color.ColorIndex);
            Assert.Equal(0.71, file.TextStyleTable["Standard"].XScale, 9);
        }

        [Theory]
        [InlineData("AC1009")]
        [InlineData("AC1015")]
        [InlineData("metric")]
        [InlineData("imperial")]
        public void TheDxf_PointsAtNoObjectThatIsNotThere(string source)
        {
            CadDocument document = source.StartsWith("AC", StringComparison.Ordinal)
                ? Older(source)
                : Source(source == "metric");

            Assert.Empty(Dangling(WblockText(document)));
        }

        [Fact]
        public void TheFile_KeepsTheExtendedDataOfLayerZeroAndStandard()
        {
            CadDocument document = Source(true);
            DxfLayerTableRecord zero = document.Database.LayerTable["0"];
            zero.Description = "walls of the site";
            zero.LineWeight = DxfLineWeight.LineWeight050;
            document.Database.TextStyleTable["Standard"].Font = new DxfFontDescriptor("Arial", false, false, 0, 34);

            DxfDatabase written = Wblock(document, "ALL", Enter);

            Assert.Equal("walls of the site", written.LayerTable["0"].Description);
            Assert.Equal(DxfLineWeight.LineWeight050, written.LayerTable["0"].LineWeight);
            Assert.Equal("Arial", written.TextStyleTable["Standard"].Font.TypeFace);
        }

        [Fact]
        public void TheFile_HasTheCurrentLayer_LayerZeroFrozen()
        {
            CadDocument document = Source(true);
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "W" });
            document.Database.Clayer = "W";
            document.Database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(1, 5, 0)) { Layer = "W" }
            );
            document.Database.LayerTable["0"].IsFrozen = true;

            DxfDatabase written = Wblock(document, "ALL", Enter);

            Assert.Equal("W", written.Clayer);
            Assert.True(written.LayerTable["0"].IsFrozen);
        }

        [Fact]
        public void TheFile_HasTheDrawingsDimensionOverrides()
        {
            CadDocument document = Source(true);
            Run(Session(document), "DIMTXT", "9", "DIMASZ", "8");

            DxfDatabase written = Wblock(document, "ALL", Enter);

            Assert.Equal(9.0, written.Dimtxt, 9);
            Assert.Equal(8.0, written.Dimasz, 9);
            Assert.Equal(7.2, written.DimStyleTable["ISO-25"].Dimtxt, 9);
        }

        [Theory]
        [InlineData(".dxf", false)]
        [InlineData(".dwg", false)]
        [InlineData(".dxf", true)]
        public void TheFile_KeepsTheMultilineMultileaderAndTableStyles_OfTheUsersOwnNames(string kind, bool nested)
        {
            CadDocument document = Source(true);
            DxfDatabase database = document.Database;
            Run(Session(document), "-STYLE", "NOTES", "romans.shx", "0", "0.9", "0", "No", "No", "No");
            Run(Session(document), "TEXTSTYLE", "Standard");
            database.AddMlineStyle("WALL", new DxfMlineStyleSettings { Description = "OWN WALL" });
            database.MLeaderStyleDictionary.SetAt("CALLOUT", new DxfMLeaderStyle());
            var callout = (DxfMLeaderStyle)database.MLeaderStyleDictionary.GetAt("CALLOUT");
            callout.TextHeight = 3.3;
            callout.TextStyle = database.TextStyleTable["NOTES"];
            CadTableStyleSettings settings = CadTableStyleSettings.Of(CadTableStyleEditor.Find(database, "Standard"));
            settings.Description = "OWN PARTS";
            CadTableStyleEditor.WriteNew(database, "PARTS", settings);
            database.MLeaderstyle = "CALLOUT";
            Run(Session(document), "CTABLESTYLE", "PARTS");
            Run(Session(document), "MLINE", "ST", "WALL", "0,90", "10,90", Enter);
            Run(Session(document), "MLEADER", "0,50", "10,60", "c", Enter);
            Run(Session(document), "-TABLE", "2", "2", "0,200");

            if (nested)
            {
                Run(Session(document), "-BLOCK", "INNER", "0,0", "ALL", Enter);
                Run(Session(document), "-INSERT", "INNER", "0,0", "1", "1", "0");
                Run(Session(document), "-BLOCK", "OUTER", "0,0", "ALL", Enter);
                Run(Session(document), "-INSERT", "OUTER", "0,0", "1", "1", "0");
            }

            string path = Path.Combine(_folder, "own" + kind);
            CadCommandSession session = Run(Session(document), "-WBLOCK", path, Enter, "0,0", "ALL", Enter);
            Assert.False(session.IsRunning, string.Join(Environment.NewLine, session.History));
            DxfDatabase written = CadDrawingFile.Open(path);

            List<DxfEntity> all = written.BlockTable.SelectMany(b => b).ToList();
            var wall = (DxfMlineStyle)written.MLStyleDictionary.GetAt("WALL");
            Assert.Equal("OWN WALL", wall.Description);
            List<(int Code, string Value)> mline = Records(written.ToText()).Single(r => r[0].Value == "MLINE");
            Assert.Contains((2, "WALL"), mline);
            Assert.Contains((340, wall.Handle), mline);
            Assert.Equal("CALLOUT", all.OfType<DxfMLeader>().Single().MLeaderStyle);
            Assert.Equal(3.3, MLeaderHeight(written, "CALLOUT"), 9);
            Assert.Equal("NOTES", ((DxfMLeaderStyle)written.MLeaderStyleDictionary.GetAt("CALLOUT")).TextStyle.Name);
            Assert.Equal("PARTS", all.OfType<DxfTable>().Single().TableStyleName);
            Assert.Equal("OWN PARTS", CadTableStyleEditor.Find(written, "PARTS").Description);

            if (kind == ".dxf")
            {
                Assert.Empty(Dangling(File.ReadAllText(path)));
            }
        }
    }
}
