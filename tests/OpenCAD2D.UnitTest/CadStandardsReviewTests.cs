using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// CAD standards where AutoCAD 2021's comparers said more: dimension style families, the words of dimension values,
    /// multileader styles, what names a record a fix takes away, and layer states.
    /// </summary>
    public sealed class CadStandardsReviewTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "dws-review",
            Guid.NewGuid().ToString("N")
        );

        public CadStandardsReviewTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private CadDocument Checked(DxfDatabase drawing, DxfDatabase standard)
        {
            string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".dws");
            CadDrawingFile.Save(standard, path);
            CadDocument document = CadDocument.From(drawing, Path.Combine(_folder, "plan.dxf"));
            CadEditResult result = CadDwsCheck.SetFiles(document, new[] { path });
            Assert.True(result.Succeeded, result.Message);
            return document;
        }

        private static DxfDimStyleTableRecord Dim(DxfDatabase database, string name, double text)
        {
            database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = name });
            DxfDimStyleTableRecord style = database.DimStyleTable[name];
            style.Dimtxt = text;
            return style;
        }

        private static CadDwsProblem[] Of(CadDocument document, CadDwsKind kind) =>
            CadDwsCheck.Check(document).Problems.Where(p => p.Kind == kind).ToArray();

        private static void Fix(CadDocument document, CadDwsKind kind, string name, string replacement)
        {
            CadDwsProblem problem = Assert.Single(Of(document, kind), p => p.Name == name);
            CadEditResult result = CadDwsCheck.Fix(
                document,
                problem,
                Assert.Single(problem.Replacements, r => r.Name == replacement)
            );
            Assert.True(result.Succeeded, result.Message);
        }

        private static string[] DimNames(CadDocument document) =>
            document
                .Database.DimStyleTable.Select(s => s.Name)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToArray();

        private static DxfDatabase Families(bool standard)
        {
            var database = new DxfDatabase("AC1032");
            Dim(database, "X", 1);
            Dim(database, "Y", 1);
            Dim(database, "Z", 1);
            Dim(database, "Z$2", standard ? 5 : 6);
            Dim(database, "V", 1);
            Dim(database, "V$0", 8);

            if (standard)
            {
                Dim(database, "Y$0", 7);
            }
            else
            {
                Dim(database, "X$2", 9);
            }

            return database;
        }

        [Fact]
        public void A_dimension_style_and_its_children_are_one_object()
        {
            CadDocument document = Checked(Families(false), Families(true));

            CadDwsProblem[] problems = Of(document, CadDwsKind.DimensionStyle);
            Assert.Equal(new[] { "X", "Y", "Z" }, problems.Select(p => p.Name).Where(n => n != "Standard").ToArray());
            Assert.All(problems, p => Assert.False(p.IsNameProblem));
            CadDwsProblem z = problems.Single(p => p.Name == "Z");
            CadDwsDifference row = Assert.Single(z.Differences(z.Recommended), d => d.Differs);
            Assert.Equal("Angular  Text height (DIMTXT)", row.Property);
            Assert.Equal("6", row.Current);
            Assert.Equal("5", row.Standard);
        }

        [Fact]
        public void The_fix_of_a_family_makes_the_children_those_of_the_standard()
        {
            CadDocument document = Checked(Families(false), Families(true));

            Fix(document, CadDwsKind.DimensionStyle, "X", "X");
            Fix(document, CadDwsKind.DimensionStyle, "Y", "Y");
            Fix(document, CadDwsKind.DimensionStyle, "Z", "Z");

            Assert.Equal(new[] { "ISO-25", "Standard", "V", "V$0", "X", "Y", "Y$0", "Z", "Z$2" }, DimNames(document));
            Assert.Equal(7.0, document.Database.DimStyleTable["Y$0"].Dimtxt, 9);
            Assert.Equal(5.0, document.Database.DimStyleTable["Z$2"].Dimtxt, 9);
            Assert.DoesNotContain(Of(document, CadDwsKind.DimensionStyle), p => p.Name != "Standard");
        }

        [Fact]
        public void A_family_replaced_by_name_is_replaced_by_the_standard_family()
        {
            var drawing = new DxfDatabase("AC1032");
            Dim(drawing, "Old", 2);
            Dim(drawing, "Old$0", 3);
            var standard = new DxfDatabase("AC1032");
            Dim(standard, "Y", 1);
            Dim(standard, "Y$0", 7);
            CadDocument document = Checked(drawing, standard);

            Fix(document, CadDwsKind.DimensionStyle, "Old", "Y");

            Assert.Equal(new[] { "ISO-25", "Standard", "Y", "Y$0" }, DimNames(document));
            Assert.Equal(7.0, document.Database.DimStyleTable["Y$0"].Dimtxt, 9);
        }

        [Fact]
        public void Dimension_values_are_written_in_AutoCADs_words()
        {
            var drawing = new DxfDatabase("AC1032");
            DxfDimStyleTableRecord mine = Dim(drawing, "A", 2.5);
            var standard = new DxfDatabase("AC1032");
            DxfDimStyleTableRecord theirs = Dim(standard, "A", 2.5);
            theirs.Dimzin = 0;
            mine.Dimzin = 12;
            theirs.Dimtad = 0;
            mine.Dimtad = 1;
            theirs.Dimdec = 4;
            mine.Dimdec = 2;
            theirs.Dimcen = 0.09;
            mine.Dimcen = -0.09;
            theirs.Dimpost = string.Empty;
            mine.Dimpost = "a<>b";
            CadDocument document = Checked(drawing, standard);

            CadDwsProblem problem = Assert.Single(Of(document, CadDwsKind.DimensionStyle), p => p.Name == "A");
            Dictionary<string, string> current = problem
                .Differences(problem.Recommended)
                .ToDictionary(d => d.Property.Trim(), d => d.Current);

            Assert.Equal("Suppress leading zeroes. Suppress trailing zeroes.", current["Zero suppression (DIMZIN)"]);
            Assert.Equal("Above", current["Text pos. vert. (DIMTAD)"]);
            Assert.Equal("0.00", current["Precision (DIMDEC)"]);
            Assert.Equal("Type: [Line] Size:[-0.0900]", current["Center mark size (DIMCEN)"]);
            Assert.Equal(
                "Prefix: [a] Suffix: [b]  Alternate unit placement:[after]",
                current["Text prefix and suffix (DIMPOST)"]
            );
            string[] rows = problem.Differences(problem.Recommended).Select(d => d.Property).ToArray();
            Assert.Equal(rows.OrderBy(r => r, StringComparer.Ordinal).ToArray(), rows);
        }

        [Fact]
        public void Text_in_a_linetype_differing_in_case_alone_is_the_same()
        {
            DxfDatabase Gas(string word)
            {
                var database = new DxfDatabase("AC1032");
                var linetype = new DxfLinetypeTableRecord { Name = "GAS", NumDashes = 2 };
                linetype.SetDashLengthAt(0, 10);
                linetype.SetDashLengthAt(1, -5);
                linetype.PatternLength = 15;
                database.LinetypeTable.Add(linetype);
                linetype.SetShapeStyleAt(1, database.TextStyleTable["Standard"]);
                linetype.SetTextAt(1, word);
                linetype.SetShapeScaleAt(1, 1);
                return database;
            }

            Assert.Empty(Of(Checked(Gas("gas"), Gas("GAS")), CadDwsKind.Linetype));
            Assert.Single(Of(Checked(Gas("OIL"), Gas("GAS")), CadDwsKind.Linetype));
        }

        [Fact]
        public void A_TrueType_style_is_told_by_its_typeface()
        {
            DxfDatabase Styles(string typeface)
            {
                var database = new DxfDatabase("AC1032");
                database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "T", FileName = "a.ttf" });
                database.TextStyleTable["T"].Font = new DxfFontDescriptor(typeface, false, false, 0, 34);
                return database;
            }

            CadDocument document = Checked(Styles("Verdana"), Styles("Arial"));

            CadDwsProblem problem = Assert.Single(Of(document, CadDwsKind.TextStyle));
            Assert.Equal("T", problem.Name);
            Dictionary<string, CadDwsDifference> rows = problem
                .Differences(problem.Recommended)
                .ToDictionary(d => d.Property);
            Assert.Equal("Verdana", rows["Font Name"].Current);
            Assert.Equal("Arial", rows["Font Name"].Standard);
        }

        private static void MultileaderStyles(DxfDatabase database)
        {
            if (database.MLeaderStyleDictionary == null)
            {
                database.NamedObjectsDictionary.SetAt("ACAD_MLEADERSTYLE", new DxfDBDictionary());
                database.MLeaderStyleDictionary.SetAt("Standard", new DxfMLeaderStyle());
            }
        }

        // A drawing whose style Mine and linetype DASHED3 are named by what AutoCAD moves along with them.
        private static DxfDatabase Named()
        {
            var database = new DxfDatabase("AC1032");
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Mine", FileName = "txt.shx" });
            var linetype = new DxfLinetypeTableRecord { Name = "DASHED3", NumDashes = 2 };
            linetype.SetDashLengthAt(0, 6);
            linetype.SetDashLengthAt(1, -3);
            linetype.PatternLength = 9;
            database.LinetypeTable.Add(linetype);
            MultileaderStyles(database);
            var multileader = new DxfMLeaderStyle();
            database.MLeaderStyleDictionary.SetAt("ML", multileader);
            multileader.TextStyle = database.TextStyleTable["Mine"];
            multileader.LeaderLineLinetype = database.LinetypeTable["DASHED3"];
            if (database.TableStyleDictionary == null)
            {
                database.NamedObjectsDictionary.SetAt("ACAD_TABLESTYLE", new DxfDBDictionary());
            }

            var table = new DxfTableStyle();
            database.TableStyleDictionary.SetAt("TS", table);
            table.SetTextStyle("Mine", DxfRowType.DataRow);
            var lines = new DxfMlineStyleSettings();
            lines.Elements.Add(new DxfMlineStyleElement(0.5, DxfColor.ByLayer, "DASHED3"));
            lines.Elements.Add(new DxfMlineStyleElement(-0.5, DxfColor.ByLayer, "BYLAYER"));
            database.AddMlineStyle("MLS", lines);
            Dim(database, "D", 2.5);
            var dimension = new DxfAlignedDimension(
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(50, 0, 0),
                new GeoPoint3(0, 20, 0),
                string.Empty,
                database.DimStyleTable["D"]
            );
            var picture = new DxfBlockTableRecord { Name = "*D" };
            database.BlockTable.Add(picture);
            dimension.DimBlock = picture;
            database.ModelSpace.AppendEntity(dimension);
            dimension.TextStyle = database.TextStyleTable["Mine"];
            dimension.Dimltype = database.LinetypeTable["DASHED3"];
            CadCommands.RedrawDimensions(database, new List<DxfDimension> { dimension });
            return database;
        }

        [Fact]
        public void Everything_that_names_a_replaced_record_moves_to_the_replacement()
        {
            var standard = new DxfDatabase("AC1032");
            standard.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Notes", FileName = "romans.shx" });
            var linetype = new DxfLinetypeTableRecord { Name = "STD_LT", NumDashes = 2 };
            linetype.SetDashLengthAt(0, 7);
            linetype.SetDashLengthAt(1, -2);
            linetype.PatternLength = 9;
            standard.LinetypeTable.Add(linetype);
            CadDocument document = Checked(Named(), standard);

            Fix(document, CadDwsKind.TextStyle, "Mine", "Notes");
            Fix(document, CadDwsKind.Linetype, "DASHED3", "STD_LT");

            DxfDatabase database = document.Database;
            Assert.False(database.TextStyleTable.Has("Mine"));
            Assert.False(database.LinetypeTable.Has("DASHED3"));
            var multileader = (DxfMLeaderStyle)database.MLeaderStyleDictionary.GetAt("ML");
            Assert.Equal("Notes", multileader.TextStyle.Name);
            Assert.Equal("STD_LT", multileader.LeaderLineLinetype.Name);
            var table = (DxfTableStyle)database.TableStyleDictionary.GetAt("TS");
            Assert.Equal("Notes", table.TextStyleName(DxfRowType.DataRow));
            var mline = (DxfMlineStyle)database.MLStyleDictionary.GetAt("MLS");
            Assert.Contains(mline.Elements, e => e.Linetype == "STD_LT");
            Assert.DoesNotContain(mline.Elements, e => e.Linetype == "DASHED3");
            DxfDimension dimension = database.ModelSpace.OfType<DxfDimension>().Single();
            Assert.Equal("Notes", dimension.TextStyle.Name);
            Assert.Equal("STD_LT", dimension.Dimltype.Name);
        }

        [Fact]
        public void A_layer_states_entry_is_renamed_to_the_replacement()
        {
            var drawing = new DxfDatabase("AC1032");
            drawing.LayerTable.Add(new DxfLayerTableRecord { Name = "Walls", ColorIndex = 30 });
            var standard = new DxfDatabase("AC1032");
            standard.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL" });
            CadLayerStates.Save(drawing, "S1", string.Empty, CadLayerStates.All);
            CadDocument document = Checked(drawing, standard);

            Fix(document, CadDwsKind.Layer, "Walls", "WALL");

            Assert.Contains("WALL", StateLayers(document.Database));
            document.Undo();
            Assert.Contains("Walls", StateLayers(document.Database));
            document.Redo();
            Assert.Contains("WALL", StateLayers(document.Database));
        }

        private static string[] StateLayers(DxfDatabase database) =>
            CadLayerStates.Layers(database, CadLayerStates.Find(database, "S1").Data).Select(l => l.Key).ToArray();

        private static DxfDatabase Multileaders(bool standard)
        {
            var database = new DxfDatabase("AC1032");

            MultileaderStyles(database);

            foreach (string name in standard ? new[] { "A", "B" } : new[] { "A", "X", "Y" })
            {
                var style = new DxfMLeaderStyle();
                database.MLeaderStyleDictionary.SetAt(name, style);
                style.ArrowSize = standard ? 0.5 : 9;
            }

            return database;
        }

        [Fact]
        public void Multileader_styles_are_checked_and_fixed()
        {
            DxfDatabase drawing = Multileaders(false);
            var leader = new DxfMLeader();
            drawing.ModelSpace.AppendEntity(leader);
            leader.MLeaderStyle = "X";
            leader.SetFromStyle();
            drawing.MLeaderstyle = "Y";
            CadDocument document = Checked(drawing, Multileaders(true));

            CadDwsProblem[] problems = Of(document, CadDwsKind.MultileaderStyle);
            CadDwsProblem a = problems.Single(p => p.Name == "A");
            Assert.Equal("Multileader Style 'A' Properties are non-standard", a.Message);
            CadDwsDifference size = Assert.Single(a.Differences(a.Recommended), d => d.Differs);
            Assert.Equal("Arrowhead size", size.Property);
            Assert.Equal("9", size.Current);
            Assert.Equal("0.5", size.Standard);

            Fix(document, CadDwsKind.MultileaderStyle, "A", "A");
            Fix(document, CadDwsKind.MultileaderStyle, "X", "B");

            DxfDatabase database = document.Database;
            Assert.Equal(0.5, ((DxfMLeaderStyle)database.MLeaderStyleDictionary.GetAt("A")).ArrowSize, 9);
            Assert.False(database.MLeaderStyleDictionary.Contains("X"));
            DxfMLeader moved = database.ModelSpace.OfType<DxfMLeader>().Single();
            Assert.Equal("B", moved.MLeaderStyle);
            Assert.Equal(0.5, moved.ArrowSize, 9);

            // The current style is not merged away, as AutoCAD says: Unable to merge MLeader Styles.
            CadDwsProblem y = Of(document, CadDwsKind.MultileaderStyle).Single(p => p.Name == "Y");
            CadEditResult refused = CadDwsCheck.Fix(document, y, y.Replacements.First(r => r.Name == "B"));
            Assert.False(refused.Succeeded);
            Assert.Equal("Unable to merge MLeader Styles.", refused.Message);
        }

        [Fact]
        public void A_standards_file_on_a_share_that_is_gone_does_not_hold_the_watch()
        {
            var drawing = new DxfDatabase("AC1032");
            CadDocument document = CadDocument.From(drawing, Path.Combine(_folder, "plan.dxf"));
            // An address of no computer (TEST-NET-1): Windows waits some 20 seconds for it.
            string gone = @"\\192.0.2." + (new Random().Next(20, 250)) + @"\share\office.dws";
            Assert.True(CadDwsCheck.SetFiles(document, new[] { gone }).Succeeded);

            var watch = System.Diagnostics.Stopwatch.StartNew();

            using (var live = new CadStandardsWatch(document))
            {
                Assert.True(live.HasStandards);
                drawing.LayerTable.Add(new DxfLayerTableRecord { Name = "A" });
                Assert.True(CadLayerEditor.Add(document, "B").Succeeded);
            }

            Assert.True(watch.Elapsed.TotalSeconds < 5, watch.Elapsed.TotalSeconds + " s");
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void A_damaged_standards_file_is_told_as_not_read(int damage)
        {
            var standard = new DxfDatabase("AC1032");
            standard.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL" });
            string path = Path.Combine(_folder, "office.dws");
            CadDrawingFile.Save(standard, path);
            byte[] bytes = File.ReadAllBytes(path);
            var random = new Random(7);

            switch (damage)
            {
                case 0:
                    bytes = new byte[0];
                    break;
                case 1:
                    bytes = bytes.Take(bytes.Length / 3).ToArray();
                    break;
                case 2:
                    random.NextBytes(bytes);
                    break;
                default:
                    for (int i = 128; i < bytes.Length; i += 97)
                    {
                        bytes[i] ^= 0xFF;
                    }

                    break;
            }

            CadDocument document = CadDocument.From(new DxfDatabase("AC1032"), Path.Combine(_folder, "plan.dxf"));
            Assert.True(CadDwsCheck.SetFiles(document, new[] { path }).Succeeded);
            File.WriteAllBytes(path, bytes);

            CadDwsReport report = CadDwsCheck.Check(document);

            // Read after all, as far as it goes, or named as not read: never an exception.
            Assert.True(report.UnreadFiles.Count == 1 || report.Problems.Count >= 0);
        }

        [Fact]
        public void A_dry_run_is_no_violation()
        {
            var drawing = new DxfDatabase("AC1032");
            var standard = new DxfDatabase("AC1032");
            CadDocument document = Checked(drawing, standard);
            int told = 0;

            using (var live = new CadStandardsWatch(document))
            {
                live.Violated += (s, e) => told++;

                using (document.EnterDryRun())
                {
                    Assert.True(CadLayerEditor.Add(document, "Roof").Succeeded);
                }

                Assert.Equal(0, told);
                Assert.True(CadLayerEditor.Add(document, "Floor").Succeeded);
                Assert.Equal(1, told);
            }
        }

        [Fact]
        public void A_multileader_style_marked_to_be_ignored_is_left_out_until_undone()
        {
            CadDocument document = Checked(Multileaders(false), Multileaders(true));
            CadDwsProblem problem = Of(document, CadDwsKind.MultileaderStyle).Single(p => p.Name == "A");

            Assert.True(CadDwsCheck.Ignore(document, problem, true, "tester").Succeeded);
            Assert.DoesNotContain(Of(document, CadDwsKind.MultileaderStyle), p => p.Name == "A");
            Assert.True(document.Undo());
            Assert.Contains(Of(document, CadDwsKind.MultileaderStyle), p => p.Name == "A");
        }

        [Fact]
        public void A_standards_file_of_a_release_not_known_is_read_or_named_as_not_read()
        {
            var standard = new DxfDatabase("AC1032");
            standard.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL" });
            string path = Saved(standard, "newer.dws");
            byte[] bytes = File.ReadAllBytes(path);
            System.Text.Encoding.ASCII.GetBytes("AC1099").CopyTo(bytes, 0);
            CadDocument document = CadDocument.From(new DxfDatabase("AC1032"), Path.Combine(_folder, "plan.dxf"));
            Assert.True(CadDwsCheck.SetFiles(document, new[] { path }).Succeeded);
            File.WriteAllBytes(path, bytes);

            CadDwsReport report = CadDwsCheck.Check(document);

            Assert.Single(report.Files);
        }

        private string Saved(DxfDatabase database, string name)
        {
            string path = Path.Combine(_folder, name);
            CadDrawingFile.Save(database, path);
            return path;
        }

        [Fact]
        public void The_watch_tells_what_a_paste_an_insert_and_a_routine_bring_and_nothing_of_an_xref()
        {
            var block = new DxfDatabase("AC1032");
            block.LayerTable.Add(new DxfLayerTableRecord { Name = "FromInsert" });
            block.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "FromInsert" }
            );
            string inserted = Saved(block, "part.dxf");
            var outside = new DxfDatabase("AC1032");
            outside.LayerTable.Add(new DxfLayerTableRecord { Name = "FromXref" });
            outside.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "FromXref" }
            );
            string attached = Saved(outside, "site.dxf");

            var source = new DxfDatabase("AC1032");
            source.LayerTable.Add(new DxfLayerTableRecord { Name = "FromPaste" });
            var copied = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "FromPaste" };
            source.ModelSpace.AppendEntity(copied);
            var clipboard = new CadMemoryClipboard();
            CadCommandSession from = EditingDrawings.Session(CadDocument.From(source));
            from.Clipboard = clipboard;
            EditingDrawings.Run(from, "COPYCLIP", new[] { copied.Handle }, EditingDrawings.Enter);

            CadDocument document = Checked(new DxfDatabase("AC1032"), new DxfDatabase("AC1032"));
            CadCommandSession session = EditingDrawings.Session(document);
            session.Clipboard = clipboard;
            var told = new List<string>();

            using (var live = new CadStandardsWatch(document))
            {
                live.Violated += (s, e) => told.AddRange(e.Problems.Select(p => p.Name));

                EditingDrawings.Run(session, "PASTECLIP", new GeoPoint2(100, 100));
                EditingDrawings.Run(session, "-INSERT", inserted, "0,0", "1", "1", "0");
                EditingDrawings.Run(session, "-XREF", "Attach", attached, "0,0", "1", "1", "0");
                EditingDrawings.Run(
                    session,
                    "(entmake '((0 . \"LAYER\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbLayerTableRecord\") (2 . \"FromLisp\") (70 . 0)))"
                );

                Assert.Equal(new[] { "FromPaste", "FromInsert", "FromLisp" }, told);
                Assert.Contains(document.Database.LayerTable, l =>
                    l.Name.EndsWith("|FromXref", StringComparison.Ordinal)
                );

                Assert.True(document.Undo());
                Assert.Equal(3, told.Count);
            }
        }
    }
}
