using System;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A DXF of R12 is brought to AutoCAD 2018 as it is opened, as AutoCAD 2021 brings one: the commands of a later version
    /// work in it, it is not marked changed, and QSAVE asks for a name, so that the file of R12 is not written over.
    /// </summary>
    public sealed partial class R12OpenedAsCurrentTests : IDisposable
    {
        private const string Line = "0|LINE|5|A0|8|0|10|0|20|0|11|100|21|0|";

        private const string Circle = "0|CIRCLE|5|A2|8|0|10|20|20|40|30|0|40|5|";

        private const string Dimension =
            "0|DIMENSION|5|A1|8|0|2|*D1|10|100|20|20|11|50|21|20|70|0|13|0|23|0|14|100|24|0|";

        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "r12current-" + Guid.NewGuid().ToString("N")
        );

        public R12OpenedAsCurrentTests()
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
                // A file a watcher still holds is left for the system to clear.
            }
        }

        private static string Drawing(string entities, string blocks = "") =>
            (
                "0|SECTION|2|HEADER|9|$ACADVER|1|AC1009|0|ENDSEC|0|SECTION|2|BLOCKS|0|BLOCK|8|0|2|*D1|70|1|10|0|20|0|30|0|"
                + "0|LINE|8|0|10|0|20|20|11|100|21|20|0|ENDBLK|8|0|"
                + blocks
                + "0|ENDSEC|0|SECTION|2|ENTITIES|"
                + entities
                + "0|ENDSEC|0|EOF|"
            ).Replace('|', '\n');

        private string Written(string entities, string name = "old.dxf", string blocks = "")
        {
            string path = Path.Combine(_folder, name);
            File.WriteAllText(path, Drawing(entities, blocks), new UTF8Encoding(false));
            return path;
        }

        private CadCommandSession Opened(out CadDocument document, string entities = Line)
        {
            document = CadDocument.Open(Written(entities));
            CadCommandSession session = Session(document);
            Run(session, "FILEDIA", "0");
            return session;
        }

        [Fact]
        public void TheDrawingIsOfAutoCad2018_WithItsHandles_AndIsNotMarkedChanged()
        {
            CadDocument document = CadDocument.Open(Written(Line + Dimension));

            Assert.Equal("AC1032", document.Database.Version);
            Assert.Equal(new[] { "A0", "A1" }, document.Database.ModelSpace.Select(e => e.Handle));
            Assert.False(document.IsModified, "modified");
            Assert.False(document.CanUndo, "undo");
        }

        public static TheoryData<string, string> Commands =>
            new TheoryData<string, string>
            {
                { "PLINE|0,0|10,0|", "DxfPolyline" },
                { "RECTANG|0,0|10,10", "DxfPolyline" },
                { "POLYGON|5|0,0|I|5", "DxfPolyline" },
                { "DONUT|1|2|0,0|", "DxfPolyline" },
                { "ELLIPSE|0,0|10,0|3", "DxfEllipse" },
                { "SPLINE|0,0|10,10|20,0|", "DxfSpline" },
                { "XLINE|0,0|10,0|", "DxfXline" },
                { "CIRCLE|0,50|5|-HATCH|1,51|", "DxfHatch" },
                { "MLINE|0,0|10,0|", "DxfUnknownEntity" },
                { "LEADER|0,0|10,10||note|", "DxfLeader" },
                { "QLEADER|0,0|10,10|20,10||note|", "DxfLeader" },
                { "ARC|0,0|5,5|10,0|DIMARC|5,5|5,8", "DxfArcDimension" },
                { "ARC|0,0|5,5|10,0|DIMJOGGED|5,5|5,-10|7,7|6,2", "DxfRadialDimensionLarge" },
                { "MLEADER|0,0|10,10|note|", "DxfMLeader" },
                { "-TABLE|2|2|0,0", "DxfTable" },
            };

        [Theory]
        [MemberData(nameof(Commands))]
        public void ACommandOfALaterVersion_DrawsInADrawingOfR12(string inputs, string made)
        {
            CadCommandSession session = Opened(out CadDocument document);

            Run(session, inputs.Split('|').Select(i => i.Length == 0 ? Enter : (object)i).ToArray());

            Assert.True(
                document.Database.ModelSpace.Any(e => e.GetType().Name == made),
                string.Join("\n", session.History)
                    + string.Join(",", document.Database.ModelSpace.Select(e => e.GetType().Name))
            );
        }

        [Fact]
        public void SaveAs2018_WritesTheDrawing_AndQSaveThenSavesIt()
        {
            CadCommandSession session = Opened(out CadDocument document);
            string path = Path.Combine(_folder, "new");

            Run(session, "SAVEAS", "2018", path);

            Assert.Equal("AC1032", Encoding.ASCII.GetString(File.ReadAllBytes(path + ".dwg"), 0, 6));
            Assert.Equal(path + ".dwg", document.FileName);
            Run(session, "QSAVE");
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void QSave_AsksForAName_AndLeavesTheFileOfR12()
        {
            CadCommandSession session = Opened(out CadDocument document);
            byte[] before = File.ReadAllBytes(document.FileName);

            Run(session, "QSAVE");

            Assert.True(session.IsRunning, string.Join("\n", session.History));
            Run(session, Enter);
            Assert.Equal(
                "Save drawing as <" + Path.ChangeExtension(document.FileName, ".dwg") + ">:",
                session.PromptText
            );
            Assert.Equal(before, File.ReadAllBytes(Path.Combine(_folder, "old.dxf")));
        }

        [Fact]
        public void ASaveOverTheDrawingsOwnFileOfR12_AsksBeforeReplacingIt()
        {
            CadCommandSession session = Opened(out CadDocument document);
            byte[] before = File.ReadAllBytes(document.FileName);

            Run(session, "SAVEAS", Enter, Enter, document.FileName);

            Assert.True(
                session.History.Any(l => l.Contains("A drawing with this name already exists.")),
                string.Join("\n", session.History)
            );
            Assert.Equal(before, File.ReadAllBytes(document.FileName));
        }

        [Fact]
        public void Save_IsRefused_AndTheFileOfR12IsLeft()
        {
            Opened(out CadDocument document);
            byte[] before = File.ReadAllBytes(document.FileName);

            Assert.Throws<InvalidOperationException>(() => document.Save());

            Assert.Equal(before, File.ReadAllBytes(document.FileName));
            Assert.True(document.HasFile);
        }

        [Fact]
        public void ADimension_IsCopiedIntoADrawingOfR2018()
        {
            Opened(out CadDocument document, Dimension);
            DxfDatabase target = CadTemplate.CreateMetric();

            document.Database.WblockCloneObjects(document.Database.ModelSpace.ToArray(), target.ModelSpace);

            Assert.Single(target.ModelSpace.OfType<DxfRotatedDimension>());
        }

        [Fact]
        public void ADimension_IsWrittenOutByWblock()
        {
            CadCommandSession session = Opened(out _, Dimension);
            string path = Path.Combine(_folder, "part.dwg");

            Run(session, "-WBLOCK", path, Enter, "0,0", "all", Enter);

            Assert.True(File.Exists(path), string.Join("\n", session.History));
            Assert.Single(CadDrawingFile.Open(path).ModelSpace.OfType<DxfDimension>());
        }

        [Fact]
        public void AFileOfR12InsertedIsReadAsTheSame()
        {
            DxfDatabase read = CadDrawingFile.Open(Written(Line));

            Assert.Equal("AC1032", read.Version);
        }

        [Fact]
        public void ATransmittalThatChangesAFileOfR12_KeepsItsCopyOfR12()
        {
            // An unused block, which the transmittal's purge takes out of the copy.
            string path = Written(Line + "0|LINE|5|A6|8|My layer (1)|10|0|20|1|11|5|21|1|", "plan.dxf");
            string text = File.ReadAllText(path)
                .Replace(
                    "0\nBLOCK\n8\n0\n2\n*D1",
                    "0\nBLOCK\n8\n0\n2\nUNUSED\n70\n0\n10\n0\n20\n0\n30\n0\n0\nENDBLK\n8\n0\n0\nBLOCK\n8\n0\n2\n*D1"
                );
            File.WriteAllText(path, text, new UTF8Encoding(false));
            var setup = new CadTransmittalSetup
            {
                PackageType = CadTransmittalPackageType.Folder,
                IncludeFonts = false,
                Purge = true,
            };
            CadTransmittal transmittal = CadTransmittal.ForDrawing(
                CadDocument.Open(path),
                setup,
                Path.Combine(_folder, "styles")
            );
            string folder = Path.Combine(_folder, "out");

            CadTransmittalResult result = transmittal.Write(transmittal.Gather(null), folder);

            Assert.Contains(result.Changes, c => c.Contains("purged"));
            DxfDatabase copy = DxfDatabase.Open(Path.Combine(folder, "plan.dxf"));
            Assert.Equal("AC1009", copy.Version);
            Assert.Contains(copy.ModelSpace, e => e.Layer == "My layer (1)");
            Assert.Equal(text, File.ReadAllText(path));
        }

        // A POLYLINE of three vertices, the first segment a half circle, closed, at elevation 3 and 2 thick.
        private const string Polyline =
            "0|POLYLINE|5|B0|8|0|66|1|10|0|20|0|30|3|39|2|70|1|0|VERTEX|5|B1|8|0|10|0|20|100|30|3|42|1|"
            + "0|VERTEX|5|B2|8|0|10|50|20|100|30|3|0|VERTEX|5|B3|8|0|10|50|20|150|30|3|0|SEQEND|5|B4|8|0|";

        // A drawing whose one reference is part.dxf, of the entities given, opened for REFEDIT.
        private CadCommandSession Editing(
            out CadDocument document,
            string entities,
            string version = "AC1009",
            double scale = 1,
            double turn = 0,
            string blocks = "",
            double at = 0,
            string tables = "",
            bool definitions = false,
            bool handling = false,
            string bare = null
        )
        {
            string part = Written(entities, "part.dxf", blocks);

            if (tables.Length > 0)
            {
                string text = File.ReadAllText(part);
                int after = text.IndexOf("ENDSEC\n", StringComparison.Ordinal) + "ENDSEC\n".Length;
                File.WriteAllText(part, text.Insert(after, tables.Replace('|', '\n')), new UTF8Encoding(false));
            }

            if (handling)
            {
                File.WriteAllText(
                    part,
                    File.ReadAllText(part).Replace("AC1009\n", "AC1009\n9\n$HANDLING\n70\n1\n"),
                    new UTF8Encoding(false)
                );
            }

            if (bare != null)
            {
                File.WriteAllText(part, bare.Replace('|', '\n'), new UTF8Encoding(false));
            }

            if (version == null)
            {
                File.WriteAllText(
                    part,
                    ("0|SECTION|2|ENTITIES|" + entities + "0|ENDSEC|0|EOF|").Replace('|', '\n'),
                    new UTF8Encoding(false)
                );
            }

            DxfDatabase host = CadTemplate.CreateMetric();
            DxfBlockTableRecord xref = host.AttachXref("part.dxf", "PART");
            host.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(at, at, 0), xref)
                {
                    ScaleFactors = new GeoVector3(scale, scale, scale),
                    Rotation = turn,
                }
            );
            string path = Path.Combine(_folder, "host.dwg");
            CadDocument.From(host, "host.dwg").SaveAs(path, "AC1032", null);
            document = CadDocument.Open(path);
            CadCommandSession session = Session(document);
            Run(session, "REFEDIT", P(at + 100 * scale * Math.Cos(turn), at + 100 * scale * Math.Sin(turn)), Enter);

            // A reference with attribute definitions asks whether they are edited too: No.
            if (definitions)
            {
                Run(session, Enter);
            }

            Assert.True(document.RefEdit != null, string.Join("\n", session.History));
            return session;
        }

        // The line of 100 moved 5 up and the edit saved; the reference's file read as it is stored.
        private DxfDatabase Closed(CadCommandSession session, CadDocument document)
        {
            Run(session, "REFCLOSE", Enter);

            Assert.True(document.RefEdit == null, string.Join("\n", session.History));
            return DxfDatabase.Open(Path.Combine(_folder, "part.dxf"));
        }

        private static void MoveTheLine(CadCommandSession session, CadDocument document)
        {
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Run(session, "MOVE", new[] { line.Handle }, Enter, P(0, 0), P(0, 5));
        }

        [Theory]
        // No version and no handles.
        [InlineData(null, "0|LINE|8|0|10|0|20|0|11|100|21|0|0|CIRCLE|8|0|10|20|20|40|40|5|0|POINT|8|0|10|5|20|60|")]
        [InlineData("AC1009", "0|LINE|8|0|10|0|20|0|11|100|21|0|0|CIRCLE|8|0|10|20|20|40|40|5|0|POINT|8|0|10|5|20|60|")]
        // Two entities of one handle.
        [InlineData(
            "AC1009",
            "0|LINE|5|A0|8|0|10|0|20|0|11|100|21|0|0|CIRCLE|5|A0|8|0|10|20|20|40|40|5|0|POINT|5|A0|8|0|10|5|20|60|"
        )]
        public void RefcloseSaveOfAReferenceOfR12_HoldsNothingTwice(string version, string entities)
        {
            CadCommandSession session = Editing(out CadDocument document, entities, version);
            MoveTheLine(session, document);

            DxfDatabase written = Closed(session, document);

            Assert.Equal(3, written.ModelSpace.Count());
            Assert.Equal(5, Assert.Single(written.ModelSpace.OfType<DxfLine>()).StartPoint.Y, 9);
        }

        [Fact]
        public void RefcloseSaveOfAReferenceOfR12_LeavesAPolylineNotTouchedAsItIsStored()
        {
            CadCommandSession session = Editing(out CadDocument document, Polyline + Line);
            MoveTheLine(session, document);

            DxfDatabase written = Closed(session, document);

            Assert.Equal("AC1009", written.Version);
            Assert.Equal(2, written.ModelSpace.Count());
            Assert.Equal("B0", Assert.Single(written.ModelSpace.OfType<DxfPolyline2d>()).Handle);
            Assert.Equal(5, Assert.Single(written.ModelSpace.OfType<DxfLine>()).StartPoint.Y, 9);
        }

        [Theory]
        [InlineData(1.0, 0.0)]
        [InlineData(3.0, 0.7)]
        public void RefcloseSaveOfAReferenceOfR12_KeepsEveryObjectNotTouchedAsStored(double scale, double turn)
        {
            const string others =
                "0|TEXT|5|C0|8|0|10|5|20|7|40|2.5|1|abc|0|CIRCLE|5|C1|8|0|10|20|20|40|40|5|0|ARC|5|C2|8|0|10|7|20|8|40|3|50|10|51|200|"
                + "0|SOLID|5|C3|8|0|10|0|20|0|11|1|21|0|12|0|22|1|13|1|23|1|0|POINT|5|C4|8|0|10|5|20|60|";
            CadCommandSession session = Editing(
                out CadDocument document,
                Line + Polyline + others + Dimension,
                "AC1009",
                scale,
                turn
            );
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Run(session, "MOVE", new[] { line.Handle }, Enter, P(0, 0), P(0, 5));

            DxfDatabase written = Closed(session, document);

            string[] handles = written.ModelSpace.Select(entity => entity.Handle).ToArray();
            Assert.Equal(8, handles.Length);
            Assert.All(new[] { "B0", "C0", "C1", "C2", "C3", "C4", "A1" }, h => Assert.Contains(h, handles));
            Assert.NotEqual(0, Assert.Single(written.ModelSpace.OfType<DxfLine>()).StartPoint.Y, 6);
        }

        // Texts that read as numbers are texts: what the user typed is written.
        [Theory]
        [InlineData("10.0", "10.00")]
        [InlineData("5", "5.0")]
        [InlineData("7", "007")]
        [InlineData("12.5001", "12.5002")]
        [InlineData("1e3", "1000")]
        public void RefcloseSaveOfAReferenceOfR12_WritesATextThatOnlyReadsAsTheSameNumber(string was, string typed)
        {
            CadCommandSession session = Editing(
                out CadDocument document,
                Line + "0|TEXT|5|C0|8|0|10|5|20|7|40|2.5|1|" + was + "|"
            );
            Assert.Single(All<DxfDBText>(document.ModelSpace)).TextString = typed;

            DxfDatabase written = Closed(session, document);

            Assert.Equal(typed, Assert.Single(written.ModelSpace.OfType<DxfDBText>()).TextString);
        }

        // 0.4 of the host at a scale of 1000 is 0.0004 of the file.
        [Theory]
        [InlineData(1000.0, 0.4)]
        [InlineData(304.8, 0.3)]
        [InlineData(1.0, 0.0001)]
        public void RefcloseSaveOfAReferenceOfR12_WritesAChangeSmallerThanAThousandthOfTheFile(double scale, double by)
        {
            CadCommandSession session = Editing(out CadDocument document, Line + Circle, scale: scale);
            Assert.Single(All<DxfCircle>(document.ModelSpace)).Radius += by;

            DxfDatabase written = Closed(session, document);

            Assert.Equal(5 + by / scale, Assert.Single(written.ModelSpace.OfType<DxfCircle>()).Radius, 12);
        }

        public static TheoryData<double, double, double> Placings =>
            new TheoryData<double, double, double>
            {
                { 1, 0, 0 },
                { 2, 0, 0 },
                { -1, 0, 0 },
                { 25.4, 0, 0 },
                { 304.8, 0.7, 0 },
                { 1000, 0, 0 },
                { 0.001, 0, 0 },
                { 1, 0.7, 1234567 },
                { 25.4, 2.1, 1234567 },
                { 0.001, 0.7, 1234567 },
                { 1000, 0.7, 1234567 },
            };

        private const string Odd =
            "0|TEXT|5|C0|8|0|10|5|20|7|40|2.5|1|10.0|0|CIRCLE|5|C1|8|0|10|20|20|40|40|5|0|ARC|5|C2|8|0|10|7|20|8|40|3|50|10|51|200|"
            + "0|SOLID|5|C3|8|0|10|0|20|0|11|1|21|0|12|0|22|1|13|1|23|1|0|POINT|5|C4|8|0|10|5|20|60|";

        [Theory]
        [MemberData(nameof(Placings))]
        public void RefcloseSaveOfAReferenceOfR12_WithNothingChanged_LeavesTheFileByteForByte(
            double scale,
            double turn,
            double at
        )
        {
            CadCommandSession session = Editing(
                out CadDocument document,
                Line + Polyline + Odd + Dimension,
                scale: scale,
                turn: turn,
                at: at
            );
            string part = Path.Combine(_folder, "part.dxf");
            byte[] before = File.ReadAllBytes(part);

            Closed(session, document);

            Assert.Equal(before, File.ReadAllBytes(part));
        }

        [Theory]
        [MemberData(nameof(Placings))]
        public void RefcloseSaveOfAReferenceOfR12_WritesAChangeOfAMillionthOfTheSize(
            double scale,
            double turn,
            double at
        )
        {
            CadCommandSession session = Editing(
                out CadDocument document,
                Line + Circle,
                scale: scale,
                turn: turn,
                at: at
            );
            Assert.Single(All<DxfCircle>(document.ModelSpace)).Radius *= 1 + 1e-6;

            DxfDatabase written = Closed(session, document);

            double radius = Assert.Single(written.ModelSpace.OfType<DxfCircle>()).Radius;
            Assert.Equal(5 * (1 + 1e-6), radius, 9);
        }

        [Fact]
        public void RefcloseSaveOfAReferenceOfR12_WritesAChangedTextStyleOfADimension()
        {
            const string styles =
                "0|SECTION|2|TABLES|0|TABLE|2|STYLE|70|2|0|STYLE|5|F2|2|AAA|70|0|40|0|41|1|50|0|71|0|42|2.5|3|txt|4||"
                + "0|STYLE|5|F3|2|BBB|70|0|40|0|41|1|50|0|71|0|42|2.5|3|txt|4||0|ENDTAB|0|TABLE|2|APPID|70|1|0|APPID|2|ACAD|70|0|0|ENDTAB|0|ENDSEC|";
            const string overridden = "1001|ACAD|1000|DSTYLE|1002|{|1070|340|1005|F2|1002|}|";
            const string texts =
                "0|TEXT|5|C5|8|0|7|AAA|10|5|20|70|40|2.5|1|a|0|TEXT|5|C6|8|0|7|BBB|10|5|20|80|40|2.5|1|b|";
            string part = Path.Combine(_folder, "part.dxf");
            CadCommandSession session = Editing(
                out CadDocument document,
                Line + texts + Dimension + overridden,
                tables: styles
            );
            DxfDimension dimension = Assert.Single(All<DxfDimension>(document.ModelSpace));
            Assert.Equal("AAA", dimension.TextStyle.Name);
            dimension.TextStyle = document.Database.TextStyleTable.Single(style =>
                style.Name.EndsWith("BBB") && !style.IsDependent
            );

            DxfDatabase written = Closed(session, document);

            DxfDimension saved = Assert.Single(written.ModelSpace.OfType<DxfDimension>());
            Assert.Equal("BBB", saved.TextStyle.Name);
        }

        // What a later version alone holds of an object's look is left out, as SAVEAS to R12 leaves it out.
        [Theory]
        [InlineData("DIMLINEAR")]
        [InlineData("lineweight")]
        [InlineData("linetype scale")]
        [InlineData("block with a polyline")]
        public void RefcloseSaveOfAReferenceOfR12_WritesWhatHasMoreThanR12Holds_WithoutIt(string made)
        {
            CadCommandSession session = Editing(out CadDocument document, Line);

            if (made == "DIMLINEAR")
            {
                Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, -20));
                Assert.Single(All<DxfDimension>(document.ModelSpace));
            }
            else if (made == "lineweight")
            {
                Run(session, "CIRCLE", P(50, 50), "5");
                Assert.Single(All<DxfCircle>(document.ModelSpace)).LineWeight = DxfLineWeight.LineWeight050;
            }
            else if (made == "linetype scale")
            {
                Run(session, "CIRCLE", P(50, 50), "5");
                Assert.Single(All<DxfCircle>(document.ModelSpace)).LinetypeScale = 2;
            }
            else
            {
                var block = new DxfBlockTableRecord { Name = "MARK" };
                document.Database.BlockTable.Add(block);
                var outline = new DxfPolyline { LineWeight = DxfLineWeight.LineWeight050 };
                outline.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
                outline.AddVertexAt(1, new GeoPoint2(5, 0), 0, 0, 0);
                block.AppendEntity(outline);
                Run(session, "INSERT", "MARK", P(50, 50), "1", "1", "0");
            }

            DxfDatabase written = Closed(session, document);

            Assert.Equal("AC1009", written.Version);
            Assert.Equal(2, written.ModelSpace.Count());

            if (made == "block with a polyline")
            {
                Assert.Single(written.BlockTable["MARK"].OfType<DxfPolyline2d>());
            }
        }

        // The picture of a dimension of R12, the line from (0, 20) to (100, 20) of *D1, goes where the dimension goes.
        [Theory]
        [InlineData("MOVE", 0.0, 25.0, 100.0, 25.0)]
        [InlineData("COPY", 0.0, 25.0, 100.0, 25.0)]
        [InlineData("ROTATE", -20.0, 0.0, -20.0, 100.0)]
        [InlineData("SCALE", 0.0, 40.0, 200.0, 40.0)]
        [InlineData("MIRROR", 0.0, -20.0, 100.0, -20.0)]
        public void ADimensionOfR12_TakesItsPictureAlong(string command, double x1, double y1, double x2, double y2)
        {
            CadCommandSession session = Opened(out CadDocument document, Dimension);
            string handle = Assert.Single(All<DxfDimension>(document.ModelSpace)).Handle;

            Edit(session, command, handle);

            DxfDimension dimension = All<DxfDimension>(document.ModelSpace).Last();
            AssertPicture(dimension, x1, y1, x2, y2);
        }

        [Theory]
        [InlineData("MOVE", 0.0, 25.0, 100.0, 25.0)]
        [InlineData("ROTATE", -20.0, 0.0, -20.0, 100.0)]
        public void RefcloseSaveOfAReferenceOfR12_WritesAMovedDimensionWithItsPicture(
            string command,
            double x1,
            double y1,
            double x2,
            double y2
        )
        {
            CadCommandSession session = Editing(out CadDocument document, Line + Dimension);
            Edit(session, command, Assert.Single(All<DxfDimension>(document.ModelSpace)).Handle);

            DxfDatabase written = Closed(session, document);

            AssertPicture(Assert.Single(written.ModelSpace.OfType<DxfDimension>()), x1, y1, x2, y2);
        }

        private static void Edit(CadCommandSession session, string command, string handle)
        {
            string[] picked = { handle };

            switch (command)
            {
                case "MOVE":
                    Run(session, command, picked, Enter, P(0, 0), P(0, 5));
                    break;
                case "COPY":
                    Run(session, command, picked, Enter, P(0, 0), P(0, 5), Enter);
                    break;
                case "ROTATE":
                    Run(session, command, picked, Enter, P(0, 0), "90");
                    break;
                case "SCALE":
                    Run(session, command, picked, Enter, P(0, 0), "2");
                    break;
                default:
                    Run(session, command, picked, Enter, P(0, 0), P(10, 0), "Yes");
                    break;
            }
        }

        private static void AssertPicture(DxfDimension dimension, double x1, double y1, double x2, double y2)
        {
            // A mirrored dimension is drawn anew, in lines of its own, all on the far side of the mirror line.
            if (y1 < 0)
            {
                DxfLine[] drawn = dimension.DimBlock.OfType<DxfLine>().ToArray();
                Assert.All(drawn, l => Assert.True(Math.Max(l.StartPoint.Y, l.EndPoint.Y) <= 0.001));
                Assert.Contains(drawn, l =>
                    Math.Abs(l.StartPoint.Y - y1) < 0.001 && Math.Abs(l.EndPoint.Y - y2) < 0.001
                );
                return;
            }

            DxfLine line = Assert.Single(dimension.DimBlock.OfType<DxfLine>());
            Assert.Equal(x1, line.StartPoint.X, 6);
            Assert.Equal(y1, line.StartPoint.Y, 6);
            Assert.Equal(x2, line.EndPoint.X, 6);
            Assert.Equal(y2, line.EndPoint.Y, 6);
        }

        // Without handles the objects of a file of R12 are known by their places alone, which another's edit of the file
        // moves: an edit taken up again refuses such a file.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void RefcloseSaveOfAnEditTakenUpAgain_RefusesAFileWithoutHandlesThatWasChanged(bool changed)
        {
            const string bare = "0|LINE|8|0|10|0|20|0|11|100|21|0|0|CIRCLE|8|0|10|20|20|40|40|5|";
            const string other = "0|CIRCLE|8|0|10|20|20|40|40|5|0|LINE|8|0|10|0|20|0|11|100|21|0|";
            CadCommandSession session = Editing(out CadDocument document, bare);
            string host = Path.Combine(_folder, "host.dwg");
            document.SaveAs(host, "AC1032", null);
            string part = Path.Combine(_folder, "part.dxf");

            if (changed)
            {
                Written(other, "part.dxf");
            }

            byte[] before = File.ReadAllBytes(part);
            document = CadDocument.Open(host);
            Assert.NotNull(document.RefEdit);
            session = Session(document);
            MoveTheLine(session, document);

            Run(session, "REFCLOSE", Enter);

            if (changed)
            {
                Assert.NotNull(document.RefEdit);
                Assert.Contains("REFCLOSE Discard", string.Join("\n", session.History));
                Assert.Equal(before, File.ReadAllBytes(part));
            }
            else
            {
                Assert.True(document.RefEdit == null, string.Join("\n", session.History));
                Assert.Equal(5, Assert.Single(DxfDatabase.Open(part).ModelSpace.OfType<DxfLine>()).StartPoint.Y, 9);
            }
        }

        // A link of extended data between two objects that are both written anew names the new one, never nothing.
        [Theory]
        [InlineData("both")]
        [InlineData("the one linked to")]
        [InlineData("the one that links")]
        public void RefcloseSaveOfAReferenceOfR12_KeepsALinkOfExtendedData(string moved)
        {
            const string tables = "0|SECTION|2|TABLES|0|TABLE|2|APPID|70|1|0|APPID|2|FOO|70|0|0|ENDTAB|0|ENDSEC|";
            const string linking = "0|LINE|5|D9|8|0|10|0|20|50|11|100|21|50|1001|FOO|1005|A0|";
            CadCommandSession session = Editing(
                out CadDocument document,
                Line + linking,
                tables: tables,
                handling: true
            );
            DxfLine[] lines = All<DxfLine>(document.ModelSpace).OrderBy(l => l.StartPoint.Y).ToArray();
            string[] picked =
                moved == "both" ? new[] { lines[0].Handle, lines[1].Handle }
                : moved == "the one linked to" ? new[] { lines[0].Handle }
                : new[] { lines[1].Handle };
            Run(session, "MOVE", picked, Enter, P(0, 0), P(0, 5));

            DxfDatabase written = Closed(session, document);

            DxfLine[] saved = written.ModelSpace.OfType<DxfLine>().OrderBy(l => l.StartPoint.Y).ToArray();
            string link = saved[1].XData.Single(g => g.TypeCode == 1005).Value;
            Assert.Equal(saved[0].Handle, link);
        }

        // A link to an object REFEDIT leaves out of the set, as an attribute definition is, is no change.
        [Fact]
        public void RefcloseSaveOfAReferenceOfR12_LeavesAnObjectThatNamesOneOutsideTheSet()
        {
            const string tables = "0|SECTION|2|TABLES|0|TABLE|2|APPID|70|1|0|APPID|2|FOO|70|0|0|ENDTAB|0|ENDSEC|";
            const string linking = "0|LINE|5|D9|8|0|10|0|20|50|11|100|21|50|1001|FOO|1005|D8|";
            const string definition = "0|ATTDEF|5|D8|8|0|10|0|20|70|40|2|1|d|3|p|2|TT|70|0|";
            CadCommandSession session = Editing(
                out CadDocument document,
                Line + linking + definition,
                tables: tables,
                definitions: true
            );
            byte[] before = File.ReadAllBytes(Path.Combine(_folder, "part.dxf"));

            Closed(session, document);

            Assert.Equal(before, File.ReadAllBytes(Path.Combine(_folder, "part.dxf")));
        }

        // A name R12 does not hold is written as SAVEAS to R12 writes it: AutoCAD 2021 refuses a file with such a name.
        [Fact]
        public void RefcloseSaveOfAReferenceOfR12_GivesANewLayerANameR12Holds()
        {
            CadCommandSession session = Editing(out CadDocument document, Line);
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "New layer" });
            Run(session, "CIRCLE", P(50, 50), "5");
            Assert.Single(All<DxfCircle>(document.ModelSpace)).Layer = "New layer";

            DxfDatabase written = Closed(session, document);

            Assert.Equal("NEW_LAYER", Assert.Single(written.ModelSpace.OfType<DxfCircle>()).Layer);
        }

        // AutoCAD 2021 discards a file whose extended data names an application R12 does not take, or one no table holds.
        [Theory]
        [InlineData("My App", "MY_APP", false)]
        [InlineData("My App", "MY_APP", true)]
        [InlineData("PLAIN", "PLAIN", false)]
        public void RefcloseSaveOfAReferenceOfR12_NamesAnApplicationAsR12Does(string app, string written, bool table)
        {
            const string tables = "0|SECTION|2|TABLES|0|TABLE|2|APPID|70|1|0|APPID|2|ACAD|70|0|0|ENDTAB|0|ENDSEC|";
            CadCommandSession session = Editing(out CadDocument document, Line, tables: table ? tables : "");
            Run(session, "CIRCLE", P(50, 50), "5");
            Assert.Single(All<DxfCircle>(document.ModelSpace)).XData = new[]
            {
                new DxfTypedValue(1001, app),
                new DxfTypedValue(1000, "note"),
            };

            DxfDatabase saved = Closed(session, document);

            DxfCircle circle = Assert.Single(saved.ModelSpace.OfType<DxfCircle>());
            Assert.Equal(written, circle.XData[0].Value);
            // The records of the file carry handles, so the record added has one too.
            Assert.Matches(
                "0\nAPPID\n5\n[0-9A-F]+\n2\n" + written + "\n",
                File.ReadAllText(Path.Combine(_folder, "part.dxf")).Replace("\r", "")
            );
        }

        // A file that names an application and has no table of them is one AutoCAD 2021 discards: the table it is given
        // holds the applications its objects name already.
        [Fact]
        public void RefcloseSaveOfAReferenceOfR12_RegistersTheApplicationsTheFileNames()
        {
            CadCommandSession session = Editing(
                out CadDocument document,
                Line + "0|LINE|8|0|10|0|20|50|11|100|21|50|1001|FOO|1000|x|"
            );
            Run(session, "CIRCLE", P(50, 50), "5");

            Closed(session, document);

            Assert.Matches(
                "0\nAPPID\n5\n[0-9A-F]+\n2\nFOO\n",
                File.ReadAllText(Path.Combine(_folder, "part.dxf")).Replace("\r", "")
            );
        }

        // The layer a 1003 names takes the name the layer has in the file: AutoCAD 2021 discards a file whose 1003 names
        // no layer it has.
        [Fact]
        public void RefcloseSaveOfAReferenceOfR12_NamesTheLayerOfExtendedDataAsTheFileDoes()
        {
            CadCommandSession session = Editing(out CadDocument document, Line, tables: Appids);
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "New layer" });
            Run(session, "CIRCLE", P(50, 50), "5");
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            circle.Layer = "New layer";
            circle.XData = new[] { new DxfTypedValue(1001, "FOO"), new DxfTypedValue(1003, "New layer") };

            DxfDatabase saved = Closed(session, document);

            DxfCircle written = Assert.Single(saved.ModelSpace.OfType<DxfCircle>());
            Assert.Equal("NEW_LAYER", written.Layer);
            Assert.Equal("NEW_LAYER", written.XData[1].Value);
        }

        private const string Appids = "0|SECTION|2|TABLES|0|TABLE|2|APPID|70|1|0|APPID|2|FOO|70|0|0|ENDTAB|0|ENDSEC|";

        // A file without $HANDLING gives no handle to what is added: a new link cannot be written, and the file is left.
        [Theory]
        [InlineData("a new object")]
        [InlineData("an object moved")]
        public void RefcloseSaveOfAReferenceOfR12_RefusesANewLinkWhereTheFileKeepsNoHandles(string made)
        {
            const string linking = "0|LINE|8|0|10|0|20|50|11|100|21|50|";
            CadCommandSession session = Editing(
                out CadDocument document,
                "0|LINE|8|0|10|0|20|0|11|100|21|0|" + linking,
                tables: Appids
            );
            DxfLine[] lines = All<DxfLine>(document.ModelSpace).OrderBy(l => l.StartPoint.Y).ToArray();
            DxfEntity from = lines[1];

            if (made == "a new object")
            {
                Run(session, "CIRCLE", P(50, 100), "5");
                from = Assert.Single(All<DxfCircle>(document.ModelSpace));
            }
            else
            {
                Run(session, "MOVE", new[] { lines[0].Handle }, Enter, P(0, 0), P(0, 5));
            }

            from.XData = new[] { new DxfTypedValue(1001, "FOO"), new DxfTypedValue(1005, lines[0].Handle) };
            byte[] before = File.ReadAllBytes(Path.Combine(_folder, "part.dxf"));

            Run(session, "REFCLOSE", Enter);

            Assert.NotNull(document.RefEdit);
            Assert.True(
                string.Join("\n", session.History).Contains("keeps no handles"),
                string.Join("\n", session.History)
            );
            Assert.Equal(before, File.ReadAllBytes(Path.Combine(_folder, "part.dxf")));
        }

        // A link the file has from an object left alone to one that is written anew cannot be kept either.
        [Fact]
        public void RefcloseSaveOfAReferenceOfR12_KeepsTheLinkOfAnObjectLeftAlone()
        {
            // The file has no $HANDLING and its records carry handles: the save writes $HANDSEED, by which AutoCAD 2021 reads
            // them, and $HANDLING 1, so that the link can be written.
            const string linking = "0|LINE|5|B1|8|0|10|0|20|50|11|100|21|50|1001|FOO|1005|A0|";
            CadCommandSession session = Editing(out CadDocument document, Line + linking, tables: Appids);
            DxfLine target = Assert.Single(All<DxfLine>(document.ModelSpace), line => line.StartPoint.Y < 1);
            Run(session, "MOVE", new[] { target.Handle }, Enter, P(0, 0), P(0, 5));

            DxfDatabase saved = Closed(session, document);

            DxfLine[] lines = saved.ModelSpace.OfType<DxfLine>().ToArray();
            DxfLine linked = Assert.Single(lines, line => line.XData.Count > 0);
            DxfLine moved = Assert.Single(lines, line => line.StartPoint.Y < 40);
            Assert.Equal(5.0, moved.StartPoint.Y, 9);
            Assert.Equal(moved.Handle, linked.XData[1].Value);
            string text = File.ReadAllText(Path.Combine(_folder, "part.dxf")).Replace("\r\n", "\n");
            Assert.Contains("9\n$HANDSEED\n5\n", text);
            Assert.Contains("9\n$HANDLING\n70\n1\n", text);
        }

        [Fact]
        public void RefcloseSaveOfAReferenceOfR12_WritesTheSeed_WhereItsRecordsCarryHandles()
        {
            CadCommandSession session = Editing(out CadDocument document, Line, tables: Appids);
            Run(session, "CIRCLE", P(50, 100), "5");
            Assert.Single(All<DxfCircle>(document.ModelSpace)).XData = new[]
            {
                new DxfTypedValue(1001, "FOO"),
                new DxfTypedValue(1005, "0"),
            };

            Closed(session, document);

            // A link that names nothing asks for no handles; the file's records carry them, and are read by $HANDSEED.
            string text = File.ReadAllText(Path.Combine(_folder, "part.dxf")).Replace("\r\n", "\n");
            Assert.Contains("9\n$HANDSEED\n5\n", text);
        }

        private const string ByParts =
            "0|INSERT|5|E2|8|WALL|66|1|2|DOOR|10|20|20|30|0|ATTRIB|5|E3|8|OTHER|10|21|20|31|40|2|1|v|2|MARK|70|0|"
            + "0|SEQEND|5|E4|8|0|0|POLYLINE|5|10|8|WALL|66|1|10|0|20|0|30|0|70|0|0|VERTEX|5|11|8|WALL|10|0|20|0|30|0|"
            + "0|VERTEX|5|12|8|OTHER|10|10|20|10|30|0|0|SEQEND|5|1F|8|0|";

        private const string Door =
            "0|BLOCK|8|0|2|DOOR|70|2|10|0|20|0|30|0|0|ATTDEF|8|0|10|0|20|0|40|2|1|d|2|MARK|3|p|70|0|0|ENDBLK|8|0|";

        // The parts of an INSERT and of a polyline on layers of their own stay on them.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void RefcloseSaveOfAReferenceOfR12_KeepsTheLayersOfTheParts(bool moved, bool solid = false)
        {
            // A 3D polyline stays a POLYLINE in the drawing, where a 2D one is made lightweight.
            CadCommandSession session = Editing(
                out CadDocument document,
                Line
                    + (
                        solid
                            ? ByParts.Replace("|70|0|0|VERTEX|", "|70|8|0|VERTEX|").Replace("30|0|70|0|", "30|0|70|32|")
                            : ByParts
                    ),
                blocks: Door,
                definitions: true
            );
            string part = Path.Combine(_folder, "part.dxf");
            byte[] before = File.ReadAllBytes(part);

            if (moved)
            {
                string[] picked = All<DxfEntity>(document.ModelSpace)
                    .Where(e =>
                        e is DxfPolyline2d
                        || e is DxfPolyline3d
                        || e is DxfPolyline
                        || (e is DxfBlockReference r && r.Name == "DOOR")
                    )
                    .Select(e => e.Handle)
                    .ToArray();
                Assert.Equal(2, picked.Length);
                Run(session, "MOVE", picked, Enter, P(0, 0), P(0, 5));
            }

            DxfDatabase written = Closed(session, document);

            if (!moved)
            {
                Assert.Equal(before, File.ReadAllBytes(part));
                return;
            }

            DxfBlockReference insert = Assert.Single(written.ModelSpace.OfType<DxfBlockReference>());
            Assert.Equal("WALL", insert.Layer);
            Assert.Equal("OTHER", Assert.Single(insert.AttributeCollection).Layer);
            System.Collections.Generic.IEnumerable<DxfEntity> vertices = solid
                ? Assert.Single(written.ModelSpace.OfType<DxfPolyline3d>())
                : (System.Collections.Generic.IEnumerable<DxfEntity>)
                    Assert.Single(written.ModelSpace.OfType<DxfPolyline2d>());
            Assert.Equal(new[] { "WALL", "OTHER" }, vertices.Select(v => v.Layer));
        }

        // A POLYLINE whose third vertex is on a layer of its own: reversed, or given a vertex in front, it takes it along.
        [Theory]
        [InlineData("REVERSE")]
        [InlineData("vertex")]
        public void RefcloseSaveOfAReferenceOfR12_KeepsTheLayerOfAVertexThatMovedInTheOrder(string edit)
        {
            const string polyline =
                "0|POLYLINE|5|B0|8|0|66|1|10|0|20|0|30|0|0|VERTEX|5|B1|8|0|10|0|20|100|30|0|0|VERTEX|5|B2|8|0|10|50|20|100|30|0|"
                + "0|VERTEX|5|B3|8|RED|10|50|20|150|30|0|0|SEQEND|5|B4|8|0|";
            CadCommandSession session = Editing(out CadDocument document, polyline + Line);
            DxfPolyline drawn = Assert.Single(All<DxfPolyline>(document.ModelSpace));

            if (edit == "REVERSE")
            {
                Run(session, "REVERSE", new[] { drawn.Handle }, Enter);
            }
            else
            {
                document.ApplyEdit(
                    "VERTEX",
                    new[] { new CadEditRecord(CadEditRecordKind.Reshaped, drawn.Handle, "Vertex", null, null) },
                    s => drawn.AddVertexAt(0, new GeoPoint2(-10, 100), 0, 0, 0)
                );
            }

            DxfDatabase written = Closed(session, document);

            DxfVertex2d[] vertices = Assert.Single(written.ModelSpace.OfType<DxfPolyline2d>()).ToArray();
            DxfVertex2d red = Assert.Single(vertices, v => v.Layer == "RED");
            Assert.Equal(50.0, red.Position.X, 9);
            Assert.Equal(150.0, red.Position.Y, 9);
        }

        // A POLYLINE closed by its first point given again, the two vertices there on different layers: reversed, each
        // layer goes with its own vertex.
        [Fact]
        public void RefcloseSaveOfAReferenceOfR12_ReversedKeepsTheLayersOfVerticesOnOnePoint()
        {
            const string polyline =
                "0|POLYLINE|5|B0|8|0|66|1|10|0|20|0|30|0|0|VERTEX|5|B1|8|0|10|0|20|100|30|0|0|VERTEX|5|B2|8|0|10|50|20|100|30|0|"
                + "0|VERTEX|5|B3|8|0|10|50|20|150|30|0|0|VERTEX|5|B5|8|RED|10|0|20|100|30|0|0|SEQEND|5|B4|8|0|";
            CadCommandSession session = Editing(out CadDocument document, polyline + Line);
            DxfPolyline drawn = Assert.Single(All<DxfPolyline>(document.ModelSpace));

            Run(session, "REVERSE", new[] { drawn.Handle }, Enter);
            DxfDatabase written = Closed(session, document);

            DxfVertex2d[] vertices = Assert.Single(written.ModelSpace.OfType<DxfPolyline2d>()).ToArray();
            Assert.Equal(new[] { "RED", "0", "0", "0" }, vertices.Select(v => v.Layer));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void RefcloseSaveOfAReferenceOfR12_SaysTheDrawOrderItCannotHold(bool reordered)
        {
            // R12 has no SORTENTSTABLE, and AutoCAD 2021 writes a drawing of R12 in the order of the database.
            const string circle = "0|CIRCLE|5|C1|8|0|10|20|20|40|40|5|";
            CadCommandSession session = Editing(out CadDocument document, Line + circle);
            DxfCircle last = Assert.Single(All<DxfCircle>(document.ModelSpace));

            if (reordered)
            {
                Run(session, "DRAWORDER", new[] { last.Handle }, Enter, "Back");
            }
            else
            {
                Run(session, "MOVE", new[] { last.Handle }, Enter, P(0, 0), P(0, 5));
            }

            Closed(session, document);

            Assert.Equal(reordered, session.History.Any(l => l.Contains("The draw order is not saved")));
        }

        // A file of R12 without its TABLES or BLOCKS section is given them when something is written.
        [Theory]
        [InlineData("layer")]
        [InlineData("DIMLINEAR")]
        [InlineData("block")]
        public void RefcloseSaveOfAReferenceOfR12_WithoutTablesOrBlocks_TakesWhatNeedsThem(string made)
        {
            const string entities =
                "0|SECTION|2|HEADER|9|$ACADVER|1|AC1009|0|ENDSEC|0|SECTION|2|ENTITIES|" + Line + "0|ENDSEC|0|EOF|";
            string part = Path.Combine(_folder, "part.dxf");
            CadCommandSession session = Editing(out CadDocument document, Line, bare: entities);

            if (made == "layer")
            {
                document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "RED", ColorIndex = 1 });
                Run(session, "CIRCLE", P(50, 50), "5");
                Assert.Single(All<DxfCircle>(document.ModelSpace)).Layer = "RED";
            }
            else if (made == "DIMLINEAR")
            {
                Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, -20));
            }
            else
            {
                var block = new DxfBlockTableRecord { Name = "MARK" };
                document.Database.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
                Run(session, "INSERT", "MARK", P(50, 50), "1", "1", "0");
            }

            DxfDatabase written = Closed(session, document);

            Assert.Equal("AC1009", written.Version);
            Assert.Equal(2, written.ModelSpace.Count());

            if (made == "layer")
            {
                Assert.Equal(1, written.LayerTable["RED"].ColorIndex);
            }
        }

        // A linetype goes with what is on it, as SAVEAS to R12 writes it.
        [Theory]
        [InlineData("object")]
        [InlineData("CELTYPE")]
        [InlineData("layer")]
        public void RefcloseSaveOfAReferenceOfR12_TakesANewLinetype(string on)
        {
            CadCommandSession session = Editing(out CadDocument document, Line);
            var dashes = new DxfLinetypeTableRecord { Name = "DASHX" };
            dashes.NumDashes = 2;
            dashes.SetDashLengthAt(0, 5);
            dashes.SetDashLengthAt(1, -2);
            document.Database.LinetypeTable.Add(dashes);
            if (on == "CELTYPE")
            {
                Run(session, "CELTYPE", "DASHX");
            }

            Run(session, "CIRCLE", P(50, 50), "5");
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));

            if (on == "object")
            {
                circle.Linetype = "DASHX";
            }
            else if (on == "layer")
            {
                var layer = new DxfLayerTableRecord { Name = "DASHED" };
                document.Database.LayerTable.Add(layer);
                layer.LinetypeName = "DASHX";
                circle.Layer = "DASHED";
            }

            DxfDatabase written = Closed(session, document);

            Assert.Equal(
                on == "layer" ? "BYLAYER" : "DASHX",
                written.ModelSpace.OfType<DxfCircle>().Single().Linetype,
                true
            );
            DxfLinetypeTableRecord made = written.LinetypeTable["DASHX"];
            Assert.Equal(2, made.NumDashes);
            Assert.Equal(-2, made.DashLengthAt(1), 9);

            if (on == "layer")
            {
                Assert.Equal("DASHX", written.LayerTable["DASHED"].LinetypeName);
            }
        }

        // An edit taken up again knows the file by its content: a copy of the same file is taken; a changed one, whose
        // handles the conversion would not keep, is refused until the edit is discarded and begun again.
        [Theory]
        [InlineData("touched")]
        [InlineData("changed")]
        public void RefcloseSaveOfAnEditTakenUpAgain_KnowsTheFileByItsContent(string since)
        {
            const string twice = "0|LINE|5|A0|8|0|10|0|20|0|11|100|21|0|0|CIRCLE|5|A0|8|0|10|20|20|40|40|5|";
            const string other = "0|CIRCLE|5|A0|8|0|10|20|20|40|40|5|0|LINE|5|A0|8|0|10|0|20|0|11|100|21|0|";
            CadCommandSession session = Editing(out CadDocument document, twice);
            string host = Path.Combine(_folder, "host.dwg");
            document.SaveAs(host, "AC1032", null);
            string part = Path.Combine(_folder, "part.dxf");

            if (since == "changed")
            {
                Written(other, "part.dxf");
            }
            else
            {
                File.SetLastWriteTimeUtc(part, File.GetLastWriteTimeUtc(part).AddHours(1));
            }

            byte[] before = File.ReadAllBytes(part);
            document = CadDocument.Open(host);
            session = Session(document);
            MoveTheLine(session, document);

            Run(session, "REFCLOSE", Enter);

            if (since == "touched")
            {
                Assert.True(document.RefEdit == null, string.Join("\n", session.History));
                return;
            }

            Assert.NotNull(document.RefEdit);
            Assert.Contains("REFCLOSE Discard", string.Join("\n", session.History));
            Assert.Equal(before, File.ReadAllBytes(part));

            // What the sentence says to do works.
            Run(session, "REFCLOSE", "Discard");
            Assert.True(document.RefEdit == null, string.Join("\n", session.History));
            Run(session, "REFEDIT", P(100, 0), Enter);
            Assert.True(document.RefEdit != null, string.Join("\n", session.History));
            MoveTheLine(session, document);
            Run(session, "REFCLOSE", Enter);
            Assert.True(document.RefEdit == null, string.Join("\n", session.History));
        }

        [Fact]
        public void RefcloseSaveOfAReferenceOfR12_WritesAChangedTextAndDimensionOnce()
        {
            const string text = "0|TEXT|5|C0|8|0|10|5|20|7|40|2.5|1|abc|";
            CadCommandSession session = Editing(out CadDocument document, Line + text + Dimension);
            DxfDBText note = Assert.Single(All<DxfDBText>(document.ModelSpace));
            DxfDimension dimension = Assert.Single(All<DxfDimension>(document.ModelSpace));
            Run(session, "MOVE", new[] { note.Handle, dimension.Handle }, Enter, P(0, 0), P(0, 5));

            DxfDatabase written = Closed(session, document);

            Assert.Equal(3, written.ModelSpace.Count());
            Assert.Equal(12, Assert.Single(written.ModelSpace.OfType<DxfDBText>()).Position.Y, 9);
            Assert.Single(written.ModelSpace.OfType<DxfDimension>());
        }

        [Fact]
        public void RefcloseSaveOfAReferenceOfR12_RefusesWhereTheObjectsCannotBeMatched_AndLeavesTheFile()
        {
            // What a $MODEL_SPACE block holds is among the objects of the converted drawing, and not among the file's.
            const string space =
                "0|BLOCK|8|0|2|$MODEL_SPACE|70|0|10|0|20|0|30|0|0|CIRCLE|8|0|10|20|20|40|40|5|0|ENDBLK|8|0|";
            CadCommandSession session = Editing(out CadDocument document, Line, blocks: space);
            MoveTheLine(session, document);
            byte[] before = File.ReadAllBytes(Path.Combine(_folder, "part.dxf"));
            int said = session.History.Count;

            Run(session, "REFCLOSE", Enter);

            Assert.NotNull(document.RefEdit);
            Assert.Contains("cannot be matched", string.Join("\n", session.History.Skip(said)));
            Assert.Equal(before, File.ReadAllBytes(Path.Combine(_folder, "part.dxf")));
        }

        [Fact]
        public void RefcloseSaveOfAReferenceOfR12_WritesANewMTextAsText()
        {
            CadCommandSession session = Editing(out CadDocument document, Line);
            Run(session, "MTEXT", P(0, 10), P(50, 30), "note");
            Assert.Single(All<DxfMText>(document.ModelSpace));

            DxfDatabase written = Closed(session, document);

            Assert.Equal(2, written.ModelSpace.Count());
            Assert.Equal("note", Assert.Single(written.ModelSpace.OfType<DxfDBText>()).TextString);
        }

        [Fact]
        public void RefcloseSaveOfAReferenceOfR12_WritesAChangedPolylineAsAPolyline()
        {
            CadCommandSession session = Editing(out CadDocument document, Polyline + Line);
            DxfPolyline edited = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Run(session, "MOVE", new[] { edited.Handle }, Enter, P(0, 0), P(0, 5));

            DxfDatabase written = Closed(session, document);

            Assert.Equal(2, written.ModelSpace.Count());
            DxfPolyline2d polyline = Assert.Single(written.ModelSpace.OfType<DxfPolyline2d>());
            DxfVertex2d[] vertices = polyline.ToArray();
            Assert.True(polyline.Closed);
            Assert.Equal(3, vertices.Length);
            Assert.Equal(105, vertices[0].Position.Y, 9);
            Assert.Equal(1, vertices[0].Bulge, 9);
            Assert.Equal(3, polyline.Elevation, 9);
            Assert.Equal(2, polyline.Thickness, 9);
        }

        [Fact]
        public void RefcloseSaveOfAReferenceOfR12_WritesANewRectangleAsAPolyline()
        {
            CadCommandSession session = Editing(out CadDocument document, Line);
            Run(session, "RECTANG", P(0, 10), P(20, 30));

            DxfDatabase written = Closed(session, document);

            Assert.Equal(2, written.ModelSpace.Count());
            Assert.Equal(4, Assert.Single(written.ModelSpace.OfType<DxfPolyline2d>()).Count());
        }

        [Fact]
        public void RefcloseSaveOfAReferenceOfR12_RefusesAKindR12HasNot_NamingIt_AndLeavesTheFile()
        {
            CadCommandSession session = Editing(out CadDocument document, Line);
            Run(session, "SPLINE", P(0, 10), P(10, 20), P(20, 10), Enter);
            Assert.Single(All<DxfSpline>(document.ModelSpace));
            byte[] before = File.ReadAllBytes(Path.Combine(_folder, "part.dxf"));
            int said = session.History.Count;

            Run(session, "REFCLOSE", Enter);

            Assert.NotNull(document.RefEdit);
            Assert.Contains("SPLINE", string.Join("\n", session.History.Skip(said)));
            Assert.Equal(before, File.ReadAllBytes(Path.Combine(_folder, "part.dxf")));
        }

        [Fact]
        public void AFileOfNoVersionThatCannotBeConverted_IsOpenedWithNothingSaid()
        {
            string path = Path.Combine(_folder, "bare.dxf");
            File.WriteAllText(
                path,
                "0|SECTION|2|ENTITIES|0|LWPOLYLINE|8|0|90|2|70|0|10|0|20|0|10|5|20|5|0|ENDSEC|0|EOF|".Replace(
                    '|',
                    '\n'
                ),
                new UTF8Encoding(false)
            );

            CadDocument document = CadDocument.Open(path);

            Assert.Single(document.Database.ModelSpace);
            Assert.DoesNotContain(document.ReadLosses, l => l.Contains("R12"));
        }

        // Sixty lines of R12 whose handles are 1 to 3C, but for what is given: the header's seed and the last line's handle.
        private string Handled(string seed, string last)
        {
            var text = new StringBuilder("0|SECTION|2|HEADER|9|$ACADVER|1|AC1009|9|$HANDLING|70|1|");
            text.Append(seed == null ? string.Empty : "9|$HANDSEED|5|" + seed + "|")
                .Append("0|ENDSEC|0|SECTION|2|ENTITIES|");

            for (int i = 1; i <= 60; i++)
            {
                string handle = i == 60 && last != null ? last : i.ToString("X");
                text.Append("0|LINE|5|" + handle + "|8|0|10|" + i + "|20|0|11|100|21|0|");
            }

            string path = Path.Combine(_folder, "handles.dxf");
            File.WriteAllText(
                path,
                text.Append("0|ENDSEC|0|EOF|").ToString().Replace('|', '\n'),
                new UTF8Encoding(false)
            );
            return path;
        }

        [Theory]
        [InlineData("FFFFFFFFFFFFFFFF", null)]
        [InlineData("7FFFFFFFFFFFFFFF", null)]
        [InlineData(null, "7FFFFFFFFFFFFFF0")]
        public void ADrawingOfR12WithHandlesNearTheGreatest_IsSavedAndOpenedAgain(string seed, string last)
        {
            string path = Handled(seed, last);

            foreach (string version in new[] { "AC1032", "AC1015" })
            {
                foreach (string name in new[] { "again" + version + ".dwg", "again" + version + ".dxf" })
                {
                    string saved = Path.Combine(_folder, name);
                    CadDocument.Open(path).SaveAs(saved, version, null);

                    CadDocument again = CadDocument.Open(saved);

                    Assert.Equal(60, again.Database.ModelSpace.Count());
                    Assert.True(again.Database.LayerTable.Has("0"), name);
                }
            }
        }

        [Theory]
        [InlineData("FFFFFFFFFFFFFFFF")]
        [InlineData("FFFFFFFF00000001")]
        public void ADrawingOfR12WhoseHandleLeavesNoRoom_IsRefusedAtTheOpening(string last)
        {
            string path = Handled(null, last);

            NotSupportedException refused = Assert.Throws<NotSupportedException>(() => CadDocument.Open(path));

            Assert.Contains(last, refused.Message);
            Assert.Contains("leaves no room", refused.Message);
        }

        [Fact]
        public void RecoverGivesAHandleBeyondTheLimitANewOne_AndSaysSo()
        {
            string path = Handled(null, "FFFFFFFFFFFFFFFF");

            CadDocument document = CadRecovery.Open(path, out DxfRepairReport report);

            Assert.Contains(report.Repairs, r => r.Message.Contains("no room"));
            Assert.Equal("AC1032", document.Database.Version);
            document.SaveAs(Path.Combine(_folder, "recovered.dwg"), "AC1032", null);
        }

        // What the conversion says of the drawing is kept when RECOVER opens it.
        [Fact]
        public void RecoverKeepsWhatTheConversionSaid()
        {
            const string dimension =
                "0|DIMENSION|5|A1|8|0|2|*D1|10|100|20|20|11|50|21|20|70|0|3|MISSING|13|0|23|0|14|100|24|0|";
            string path = Written(Line + dimension);
            CadDocument opened = CadDocument.Open(path);
            Assert.Contains(opened.ReadLosses, l => l.Contains("style"));

            CadDocument recovered = CadRecovery.Open(path, out _);

            Assert.Contains(recovered.ReadLosses, l => l.Contains("style"));
        }

        [Fact]
        public void ADrawingThatCannotBeConverted_IsOpenedAsItWas_AndSaidSo()
        {
            Opened(out CadDocument document, Line + "0|LWPOLYLINE|5|A5|8|0|90|2|70|0|10|0|20|0|10|5|20|5|");

            Assert.Equal("AC1009", document.Database.Version);
            Assert.Contains(document.ReadLosses, l => l.Contains("LWPOLYLINE"));
            Assert.Equal(2, document.Database.ModelSpace.Count());
        }
    }
}
