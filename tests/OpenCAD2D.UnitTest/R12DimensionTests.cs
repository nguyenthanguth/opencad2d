using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A drawing of R12 is dimensioned as AutoCAD 2021 dimensions it (probed in its console): the dimension variables its
    /// header leaves out are AutoCAD's own (DIMTXT and DIMASZ 0.18, DIMSTYLE Standard), with or without a HEADER section,
    /// and one written without BLOCKS section or DIMSTYLE table is given them.
    /// </summary>
    public sealed class R12DimensionTests
    {
        private const string Header = "0|SECTION|2|HEADER|9|$ACADVER|1|AC1009|";
        private const string Blocks = "0|SECTION|2|BLOCKS|0|ENDSEC|";
        private const string Entities = "0|SECTION|2|ENTITIES|0|LINE|8|0|10|0|20|0|11|100|21|0|0|ENDSEC|0|EOF";

        private static CadDocument Open(string groups) =>
            CadDocument.Open(new MemoryStream(Encoding.ASCII.GetBytes(groups.Replace('|', '\n') + "\n")), "r12.dxf");

        // The drawing as its file is, a DXF of R12 left of R12, completed as AutoCAD reads one.
        private static CadDocument Unconverted(string groups) => CadDocument.OpenAsStored(FileOf(groups));

        // What a form gives, as the line after it.
        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        private static DxfRotatedDimension Dimension(CadCommandSession session)
        {
            Run(session, "DIMLINEAR", "0,0", "100,0", "50,20");
            return Assert.Single(session.Document.Database.ModelSpace.OfType<DxfRotatedDimension>());
        }

        // The drawing saved and opened again: the dimension, and the block that draws it.
        private static void AssertKeptWithItsBlock(CadDocument document)
        {
            CadDocument again = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "again.dxf");
            DxfDimension kept = Assert.Single(again.Database.ModelSpace.OfType<DxfDimension>());
            Assert.NotEmpty(kept.DimBlock);
        }

        [Theory]
        [InlineData(Header + "0|ENDSEC|" + Blocks + Entities)]
        [InlineData(Blocks + Entities)]
        [InlineData(Entities)]
        public void ADrawingWithNoDimensionVariables_ReadsAutoCadsOwn(string drawing)
        {
            CadCommandSession session = Session(Open(drawing));

            Assert.Equal(
                "(0.18 0.18 0.0625 4 0 1 1.0 \"Standard\")",
                Value(
                    session,
                    "(mapcar 'getvar '(\"DIMTXT\" \"DIMASZ\" \"DIMEXO\" \"DIMDEC\" \"DIMZIN\" \"DIMTIH\" \"DIMSCALE\" \"DIMSTYLE\"))"
                )
            );
        }

        [Fact]
        public void AVariableTheHeaderGives_IsKept_AndTheOthersAreAutoCadsOwn()
        {
            CadCommandSession session = Session(
                Open(Header + "9|$DIMTXT|40|1.5|9|$DIMSCALE|40|2.0|0|ENDSEC|" + Blocks + Entities)
            );

            Assert.Equal("(1.5 0.18 2.0)", Value(session, "(mapcar 'getvar '(\"DIMTXT\" \"DIMASZ\" \"DIMSCALE\"))"));
        }

        [Theory]
        [InlineData(Header + "0|ENDSEC|" + Blocks + Entities)]
        [InlineData(Header + "0|ENDSEC|" + Entities)]
        [InlineData(Entities)]
        public void ALinearDimension_IsDrawnInStandard_AfterRestoringItToo(string drawing)
        {
            CadCommandSession session = Session(Open(drawing));

            Run(session, "-DIMSTYLE", "Restore", "Standard");

            Assert.Equal("Standard", Dimension(session).DimensionStyleName);
            AssertKeptWithItsBlock(session.Document);
        }

        [Fact]
        public void ATableThatIsThere_IsLeft_AndTheMissingBlocksSectionIsMade()
        {
            CadDocument document = Open(
                Header
                    + "0|ENDSEC|0|SECTION|2|TABLES|0|TABLE|2|DIMSTYLE|70|1|0|DIMSTYLE|2|MINE|70|0|3||4||5||6||7||0|ENDTAB|"
                    + "0|ENDSEC|"
                    + Entities
            );

            Assert.Equal(new[] { "Standard", "MINE" }, document.Database.DimStyleTable.Select(s => s.Name));
            Assert.Equal("Standard", Dimension(Session(document)).DimensionStyleName);
            AssertKeptWithItsBlock(document);
        }

        // Left of R12, a table of dimension styles that is there gets Standard after its own.
        [Fact]
        public void ATableThatIsThere_IsGivenStandard_WhereTheDrawingIsLeftOfR12()
        {
            CadDocument document = Unconverted(
                Header
                    + "0|ENDSEC|0|SECTION|2|TABLES|0|TABLE|2|DIMSTYLE|70|1|0|DIMSTYLE|2|MINE|70|0|3||4||5||6||7||0|ENDTAB|"
                    + "0|ENDSEC|"
                    + Entities
            );

            Assert.Equal("AC1009", document.Database.Version);
            Assert.Equal(new[] { "MINE", "Standard" }, document.Database.DimStyleTable.Select(s => s.Name));
        }

        [Fact]
        public void ADrawingWithEveryTable_AndNoBlocksSection_IsDimensioned()
        {
            var tables = new StringBuilder("0|SECTION|2|TABLES|");

            foreach (string table in new[] { "LTYPE", "LAYER", "STYLE", "VIEW", "UCS", "APPID" })
            {
                tables.Append("0|TABLE|2|").Append(table).Append("|70|0|0|ENDTAB|");
            }

            tables.Append("0|TABLE|2|DIMSTYLE|70|1|0|DIMSTYLE|2|Standard|70|0|3||4||5||6||7||0|ENDTAB|0|ENDSEC|");
            CadDocument document = Open(Header + "0|ENDSEC|" + tables + Entities);

            Dimension(Session(document));

            AssertKeptWithItsBlock(document);
        }

        [Fact]
        public void ADrawingOfEntitiesAlone_TakesANewLayerAndABlock()
        {
            CadCommandSession session = Session(Open(Entities));

            Run(session, "-LAYER", "Make", "walls", Enter);
            Run(session, "-BLOCK", "b1", "0,0", "all", Enter);

            Assert.Equal("\"walls\"", Value(session, "(getvar \"CLAYER\")"));
            Assert.True(session.Document.Database.BlockTable.Has("b1"));
        }

        [Fact]
        public void TheStandardStyleMade_NamesItsArrows_AsAutoCadRequiresOfR12()
        {
            CadDocument document = Unconverted(Entities);

            string[] lines = document.Database.ToText().Replace("\r", "").Split('\n');
            var pairs = Enumerable
                .Range(0, lines.Length / 2)
                .Select(i => lines[2 * i].Trim() + "=" + lines[2 * i + 1])
                .ToList();
            int record = pairs.LastIndexOf("0=DIMSTYLE");

            Assert.Equal(
                new[] { "3=", "4=", "5=", "6=", "7=" },
                pairs.Skip(record + 1).SkipWhile(p => !p.StartsWith("3=")).Take(5).ToArray()
            );
        }

        [Fact]
        public void ADimensionDrawnOnACompletedDrawing_IsUndoneAndRedone()
        {
            CadCommandSession session = Session(Open(Entities));
            Dimension(session);

            Run(session, "U");
            Assert.Empty(session.Document.Database.ModelSpace.OfType<DxfDimension>());

            Run(session, "REDO");
            Assert.Single(session.Document.Database.ModelSpace.OfType<DxfDimension>());
        }

        // Tables of R12 as a file of AutoCAD's own has them: those named, each with one record.
        private static string Tables(params string[] names)
        {
            var text = new StringBuilder("0|SECTION|2|TABLES|");

            foreach (string name in names)
            {
                string record =
                    name == "LTYPE" ? "0|LTYPE|2|Continuous|70|0|3|Solid line|72|65|73|0|40|0.0|"
                    : name == "LAYER" ? "0|LAYER|2|0|70|0|62|7|6|Continuous|"
                    : name == "DIMSTYLE" ? "0|DIMSTYLE|2|Standard|70|0|3||4||5||6||7||40|1.0|"
                    : string.Empty;
                text.Append("0|TABLE|2|").Append(name).Append("|70|").Append(record.Length > 0 ? "1|" : "0|");
                text.Append(record).Append("0|ENDTAB|");
            }

            return text.Append("0|ENDSEC|").ToString();
        }

        private static int Count(string text, string part) =>
            (text.Length - text.Replace(part, string.Empty).Length) / part.Length;

        private static string Saved(CadDocument document) => document.Database.ToText().Replace("\r", "");

        // A file in a folder of its own, gone when the test is.
        private static string FileOf(string groups)
        {
            string path = Path.Combine(TestRun.Folder("r12", System.Guid.NewGuid().ToString("N")), "r12.dxf");
            File.WriteAllText(path, groups.Replace('|', '\n') + "\n");
            return path;
        }

        [Theory]
        [InlineData("AC1006")]
        [InlineData("AC1004")]
        [InlineData("AC1002")]
        public void ADrawingOlderThanR12_IsGivenNoSectionOrStyle(string version)
        {
            CadDocument document = Open("0|SECTION|2|HEADER|9|$ACADVER|1|" + version + "|0|ENDSEC|" + Entities);

            Assert.DoesNotContain("DIMSTYLE\n  2\n", Saved(document));
            Assert.DoesNotContain("TABLES", Saved(document));
        }

        [Fact]
        public void ADrawingOfR2000_IsWrittenItsValuesInTheOrderItAlwaysWas()
        {
            const string tables =
                "0|SECTION|2|TABLES|0|TABLE|2|LTYPE|70|1|0|LTYPE|2|Continuous|70|0|3|Solid line|72|65|73|0|40|0|0|ENDTAB|"
                + "0|TABLE|2|DIMSTYLE|70|1|0|DIMSTYLE|2|Standard|70|0|0|ENDTAB|0|ENDSEC|0|SECTION|2|ENTITIES|0|ENDSEC|0|EOF|";
            const string header = "0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|9|$HANDSEED|5|100|";
            const string written =
                "9|$MEASUREMENT|70|0|9|$DIMASZ|40|0.18|9|$DIMEXO|40|0.0625|9|$DIMDLI|40|0.38|9|$DIMEXE|40|0.18|"
                + "9|$DIMTXT|40|0.18|9|$DIMCEN|40|0.09|9|$DIMALTF|40|25.4|9|$DIMGAP|40|0.09|9|$DIMTIH|70|1|9|$DIMTOH|70|1|"
                + "9|$DIMTAD|70|0|9|$DIMZIN|70|0|9|$DIMALTD|70|2|9|$DIMTOFL|70|0|9|$DIMDEC|70|4|9|$DIMTDEC|70|4|"
                + "9|$DIMALTTD|70|2|9|$DIMDSEP|70|46|9|$DIMTOLJ|70|1|9|$DIMTZIN|70|0|9|$DIMSTYLE|2|Standard|"
                + "9|$CELTYPE|6|Continuous|";
            var bytes = Encoding.ASCII.GetBytes((header + "0|ENDSEC|" + tables).Replace('|', '\n'));

            CadDocument document = CadDocument.Open(new MemoryStream(bytes), "a.dxf");

            Assert.Equal((header + written + "0|ENDSEC|" + tables).Replace('|', '\n'), Saved(document));
        }

        [Fact]
        public void ACompleteDrawingOfR12_WithoutViewOrUcsTable_IsSavedByteForByteTheSame()
        {
            string file = (
                Header
                + "9|$HANDLING|70|1|9|$HANDSEED|5|100|9|$DIMASZ|40|0.18|9|$DIMEXO|40|0.0625|9|$DIMDLI|40|0.38|"
                + "9|$DIMEXE|40|0.18|9|$DIMTXT|40|0.18|9|$DIMCEN|40|0.09|9|$DIMALTF|40|25.4|9|$DIMGAP|40|0.09|"
                + "9|$DIMTIH|70|1|9|$DIMTOH|70|1|9|$DIMTAD|70|0|9|$DIMZIN|70|0|9|$DIMALTD|70|2|9|$DIMTOFL|70|0|"
                + "9|$DIMSTYLE|2|Standard|0|ENDSEC|"
                + Tables("LTYPE", "LAYER", "STYLE", "APPID", "DIMSTYLE")
                + Blocks
                + "0|SECTION|2|ENTITIES|0|LINE|5|20|8|0|10|0|20|0|11|100|21|0|0|ENDSEC|0|EOF|"
            ).Replace('|', '\n');

            string path = Path.Combine(TestRun.Folder("r12", System.Guid.NewGuid().ToString("N")), "r12.dxf");
            File.WriteAllText(path, file);
            CadDocument document = CadDocument.OpenAsStored(path);
            var saved = new MemoryStream();
            document.Database.Save(saved);

            Assert.Equal(file, Encoding.ASCII.GetString(saved.ToArray()));
        }

        [Fact]
        public void ADrawingWithNoAppidTable_IsGivenOne_AsAutoCadRefusesDataOfAnUnlistedApplication()
        {
            CadDocument document = Open(
                Header + "0|ENDSEC|" + Tables("LTYPE", "LAYER", "STYLE", "DIMSTYLE") + Blocks + Entities
            );

            Assert.Contains("TABLE\n  2\nAPPID\n", Saved(document).Replace("\n2\nAPPID", "\n  2\nAPPID"));
        }

        [Theory]
        [InlineData("999|a comment|")]
        [InlineData("5|2|")]
        public void ATableWhoseNameStandsAfterAnotherGroup_IsNotAddedAgain(string before)
        {
            string tables = Tables("LTYPE", "LAYER", "STYLE", "APPID", "DIMSTYLE")
                .Replace("TABLE|2|LAYER|", "TABLE|" + before + "2|LAYER|")
                .Replace("62|7|6|Continuous|", "62|7|6|Continuous|0|LAYER|2|W|70|0|62|1|6|Continuous|");
            CadDocument document = Open(Header + "0|ENDSEC|" + tables + Entities);

            Assert.Equal(1, Count(Saved(document), "0\nTABLE\n  2\nLAYER\n"));
            Assert.Single(document.Database.LayerTable, l => l.Name == "0");
            Assert.Single(document.Database.LayerTable, l => l.Name == "W");
        }

        [Fact]
        public void ADrawingWithStylesOfItsOwnAlone_IsGivenStandard_AndReadsIt()
        {
            string tables = Tables("LTYPE", "LAYER", "STYLE", "APPID", "DIMSTYLE")
                .Replace("DIMSTYLE|2|Standard|", "DIMSTYLE|2|MINE|");
            CadCommandSession session = Session(Open(Header + "0|ENDSEC|" + tables + Blocks + Entities));

            Assert.Equal("\"Standard\"", Value(session, "(getvar \"DIMSTYLE\")"));
            Assert.True(session.Document.Database.DimStyleTable.Has("MINE"));
        }

        [Theory]
        [InlineData(Entities)]
        [InlineData(Header + "0|ENDSEC|" + Blocks + Entities)]
        public void ADrawingReadAnew_StaysOfItsFile(string drawing)
        {
            string path = FileOf(drawing);

            Assert.Equal(path, CadDocument.Open(path).Database.Filename);
        }

        [Fact]
        public void ADrawingRecovered_ReadsAsOneOpenedDoes()
        {
            CadCommandSession session = Session(CadRecovery.Open(FileOf(Entities), out _));

            Assert.Equal("0.18", Value(session, "(getvar \"DIMTXT\")"));
            Assert.Equal("Standard", Dimension(session).DimensionStyleName);
        }

        [Fact]
        public void ADrawingWhoseDimStyleTableIsNotClosed_IsStillOpenedAndRecovered()
        {
            // The last table of a damaged file, DIMSTYLE, has no ENDTAB; the others are whole.
            string others = Tables("LTYPE", "LAYER", "STYLE", "APPID").Replace("0|ENDSEC|", string.Empty);
            string path = FileOf(
                Header
                    + "0|ENDSEC|"
                    + others
                    + "0|TABLE|2|DIMSTYLE|70|1|0|DIMSTYLE|2|MINE|70|0|3||4||5||6||7||40|1.0|0|ENDSEC|"
                    + Entities
            );

            Assert.Single(CadDocument.Open(path).Database.ModelSpace.OfType<DxfLine>());
            Assert.Single(CadRecovery.Open(path, out _).Database.ModelSpace.OfType<DxfLine>());
        }

        [Fact]
        public void ADrawingOfR2000WithoutAHeader_IsOpenedAsItIs()
        {
            CadDocument document = Open(
                "0|SECTION|2|ENTITIES|0|LINE|5|A1|100|AcDbEntity|8|0|100|AcDbLine|10|0|20|0|11|100|21|0|0|ENDSEC|0|EOF|"
            );

            Assert.Single(document.Database.ModelSpace.OfType<DxfLine>());
            Assert.DoesNotContain("HEADER", Saved(document));
        }
    }
}
