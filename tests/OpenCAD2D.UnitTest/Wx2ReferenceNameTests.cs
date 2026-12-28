using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The records an external reference brings (<c>xr|DASHED</c>) used by the drawing's own objects: what AutoCAD 2021
    /// refuses is refused, and no drawing is written that it refuses to open.
    /// </summary>
    public sealed class Wx2ReferenceNameTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "Wx2Names-" + Guid.NewGuid().ToString("N"));

        public Wx2ReferenceNameTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            Directory.Delete(_folder, true);
        }

        // A reference with a linetype DASHED and a layer WALL, with AutoCAD's layer of dynamic constraints where asked.
        private string Reference(bool constraints)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var dashed = new DxfLinetypeTableRecord { Name = "DASHED", NumDashes = 2 };
            dashed.SetDashLengthAt(0, 5.0);
            dashed.SetDashLengthAt(1, -2.0);
            dashed.PatternLength = 7.0;
            database.LinetypeTable.Add(dashed);
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL", ColorIndex = 1 });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "ZZCON" });
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)) { Layer = "WALL" }
            );
            string text = database.ToText();
            string path = Path.Combine(_folder, "xr.dxf");

            // The library makes no layer of this name; a file of AutoCAD's holds it.
            File.WriteAllText(path, constraints ? text.Replace("ZZCON", "*ADSK_CONSTRAINTS") : text);
            return path;
        }

        private CadCommandSession Attached(bool constraints = false)
        {
            string path = Path.Combine(_folder, "host.dxf");
            CadTemplate.CreateMetric().Save(path);
            CadCommandSession session = Session(CadDocument.Open(path));
            Run(session, "-XREF", "A", Reference(constraints), P(0, 0), "1", "1", "0");
            Run(session, "LINE", P(0, 10), P(10, 10), Enter);
            return session;
        }

        private static DxfLine Own(CadCommandSession session) =>
            session.Document.Database.ModelSpace.OfType<DxfLine>().Single();

        [Fact]
        public void AReferenceWithTheLayerOfDynamicConstraints_Attaches()
        {
            CadCommandSession session = Attached(true);

            Assert.True(session.Document.Database.BlockTable.Has("xr"), string.Join("\n", session.History));
            Assert.True(session.Document.Database.LayerTable.Has("xr|WALL"));
        }

        [Theory]
        [InlineData("Cannot set CELTYPE to that value.", "CELTYPE", "xr|DASHED")]
        [InlineData("Invalid linetype name.", "-LINETYPE", "S", "xr|DASHED")]
        [InlineData("Invalid linetype name.", "CHPROP", "L", "", "LT", "xr|DASHED")]
        [InlineData("Invalid linetype name.", "-LAYER", "M", "HL", "L", "xr|DASHED")]
        [InlineData(
            "; error: AutoCAD variable setting rejected: \"CELTYPE\" \"xr|DASHED\"",
            "(setvar \"CELTYPE\" \"xr|DASHED\")"
        )]
        public void TheLinetypeOfAReference_IsRefused(string said, params string[] answers)
        {
            CadCommandSession session = Attached();
            Assert.True(session.Document.Database.LinetypeTable.Has("xr|DASHED"));

            foreach (string answer in answers)
            {
                if (answer.Length == 0)
                {
                    session.Enter();
                }
                else
                {
                    session.Feed(answer);
                }
            }

            Assert.Contains(session.History, h => h.Contains(said));
            Assert.Equal("ByLayer", session.Document.Database.Celtype, ignoreCase: true);
            Assert.Equal("ByLayer", Own(session).Linetype, ignoreCase: true);
            Assert.All(session.Document.Database.LayerTable.Where(l => !l.Name.Contains("|")), l =>
                Assert.DoesNotContain("|", l.LinetypeName)
            );
        }

        [Fact]
        public void TheLinetypeOfAReference_IsRefusedByEntmod_EntmakeAndProperties()
        {
            CadCommandSession session = Attached();
            Run(session, "(setq e (entlast))");

            Run(session, "(entmod (append (entget e) (list (cons 6 \"xr|DASHED\"))))");
            Assert.Equal("ByLayer", Own(session).Linetype, ignoreCase: true);

            Run(session, "(entmake '((0 . \"LINE\") (6 . \"xr|DASHED\") (10 0.0 20.0 0.0) (11 1.0 20.0 0.0)))");
            Run(session, "(vl-load-com)");
            Run(session, "(vla-put-Linetype (vlax-ename->vla-object e) \"xr|DASHED\")");
            Assert.DoesNotContain(session.Document.Database.ModelSpace.OfType<DxfLine>(), l =>
                l.Linetype.Contains("|")
            );

            CadEditResult set = CadPropertyEditor.Set(
                session.Document,
                new[] { Own(session).Handle },
                "Linetype",
                "xr|DASHED"
            );
            Assert.False(set.Succeeded);
        }

        // An object a file brought with such a linetype: entmod of another group writes its list back.
        [Fact]
        public void Entmod_ChangesAnObjectThatHasSuchALinetype()
        {
            CadCommandSession session = Attached();
            Own(session).Linetype = "xr|DASHED";
            Run(session, "(setq e (entlast))");

            Run(session, "(entmod (append (entget e) (list (cons 62 3))))");

            Assert.Equal(3, Own(session).ColorIndex);
            Assert.Equal("xr|DASHED", Own(session).Linetype);
        }

        [Fact]
        public void MatchProp_PassesOnAllButTheLinetypeOfAReference()
        {
            CadCommandSession session = Attached();
            Run(session, "LINE", P(0, 20), P(10, 20), Enter);
            DxfLine[] lines = session.Document.Database.ModelSpace.OfType<DxfLine>().ToArray();
            lines[0].Linetype = "xr|DASHED";
            lines[0].ColorIndex = 3;

            Run(session, "MATCHPROP", new[] { lines[0].Handle }, new[] { lines[1].Handle }, Enter);

            Assert.Equal(3, lines[1].ColorIndex);
            Assert.Equal("ByLayer", lines[1].Linetype, ignoreCase: true);
        }

        [Fact]
        public void AMultilineStyleMadeByEntmake_TakesNoLinetypeOfAReference()
        {
            CadCommandSession session = Attached();

            Run(
                session,
                "(setq m (entmakex '((0 . \"MLINESTYLE\") (100 . \"AcDbMlineStyle\") (2 . \"M\") (71 . 2) "
                    + "(49 . 0.5) (62 . 1) (6 . \"xr|DASHED\") (49 . -0.5))))",
                "(foreach g (entget m) (if (= (car g) 6) (princ (strcat \"linetype=\" (cdr g) \";\"))))"
            );

            Assert.Contains(session.History, h => h.Contains("linetype=Continuous;"));
            Assert.DoesNotContain(session.History, h => h.Contains("linetype=xr|DASHED;"));
        }

        [Fact]
        public void TheLayerOfAReference_IsGivenByEntmod_AsAutoCadGivesIt()
        {
            CadCommandSession session = Attached();
            Run(session, "(setq e (entlast))");

            Run(session, "(entmod (subst (cons 8 \"xr|WALL\") (assoc 8 (entget e)) (entget e)))");

            Assert.Equal("xr|WALL", Own(session).Layer);
        }

        // A drawing that names styles of a reference it has no record of, which only a file brings it.
        private CadDocument Broken()
        {
            CadCommandSession session = Attached();
            Run(session, "DIMLINEAR", P(0, 30), P(10, 30), P(5, 40));
            Run(session, "-TEXT", P(0, 50), "5", "0", "words", Enter);
            string text = session.Document.Database.ToText();
            text = Regex.Replace(text, @"(\n  3\r?\n)ISO-25\r?(?=\n)", "$1xr|NOSUCH");

            // The groups of the TEXT, from its words to the next record; its style's group is left out where it is Standard.
            Match words = Regex.Match(text, @"\nwords\r?\n(?:(?!  0\r?\n)[^\n]*\n[^\n]*\n)*");
            string groups = Regex.Replace(words.Value, @"  7\r?\nStandard\r?\n", string.Empty);
            int after = groups.IndexOf('\n', 1) + 1;
            text =
                text.Substring(0, words.Index)
                + groups.Insert(after, "  7\nxr|XS\n")
                + text.Substring(words.Index + words.Length);
            string broken = Path.Combine(_folder, "broken.dxf");
            File.WriteAllText(broken, text);
            CadDocument document = CadDocument.Open(broken);
            Assert.Equal("xr|NOSUCH", Dimension(document.Database).DimensionStyleName);
            Assert.Equal("xr|XS", Words(document.Database).TextStyleName);
            return document;
        }

        private static DxfDimension Dimension(DxfDatabase database) =>
            database.ModelSpace.OfType<DxfDimension>().Single();

        private static DxfDBText Words(DxfDatabase database) => database.ModelSpace.OfType<DxfDBText>().Single();

        // AutoCAD 2021 refuses a DXF with a dimension or a text in such a style, so the file goes without; the drawing
        // open keeps what it has, as AutoCAD's does.
        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void ADrawingThatNamesStylesOfAReference_IsWrittenWithout_AndKeepsThem(string kind)
        {
            CadDocument document = Broken();
            string path = Path.Combine(_folder, "written" + kind);

            document.SaveAs(path);

            DxfDatabase written = CadDrawingFile.Open(path);
            Assert.Equal("Standard", Dimension(written).DimensionStyleName);
            Assert.Equal("Standard", Words(written).TextStyleName);
            Assert.Equal("xr|NOSUCH", Dimension(document.Database).DimensionStyleName);
            Assert.Equal("xr|XS", Words(document.Database).TextStyleName);
            Assert.False(document.IsModified);
        }

        [Fact]
        public void ACopyAndASaveThatFails_ChangeNothing()
        {
            CadDocument document = Broken();
            string text = document.Database.ToText();
            bool modified = document.IsModified;
            bool undo = document.CanUndo;

            document.SaveCopy(Path.Combine(_folder, "copy.dxf"), null);
            Assert.ThrowsAny<IOException>(() =>
                document.SaveCopy(Path.Combine(_folder, "no", "such", "folder.dxf"), null)
            );

            Assert.Equal(text, document.Database.ToText());
            Assert.Equal(modified, document.IsModified);
            Assert.Equal(undo, document.CanUndo);
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void AStyleRecordWithABarNotMarkedAsAReferences_IsBoundInADxf_AndKeptInADwg(string kind)
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            foreach (string name in new[] { "USED", "UNUSED" })
            {
                DxfDimStyleTableRecord style = database.GetDimstyleData();
                style.Name = name;
                database.DimStyleTable.Add(style);
            }

            Run(
                Session(CadDocument.From(database, "made.dxf")),
                "-DIMSTYLE",
                "R",
                "USED",
                "DIMLINEAR",
                P(0, 0),
                P(10, 0),
                P(5, 5),
                "-DIMSTYLE",
                "R",
                "ISO-25"
            );
            string text = Regex.Replace(database.ToText(), @"(\n)(USED|UNUSED)(?=\r?\n)", "$1xr|$2");
            DxfDatabase broken = DxfDatabase.Parse(text);
            string path = Path.Combine(_folder, "written" + kind);

            CadDrawingFile.Save(broken, path);

            DxfDatabase written = CadDrawingFile.Open(path);
            // AutoCAD 2021 keeps such a style of a DWG as the drawing's own, its flags 0, and opens no DXF that has one.
            if (kind == ".dwg")
            {
                Assert.Equal(
                    new[] { "xr|UNUSED", "xr|USED" },
                    written.DimStyleTable.Select(s => s.Name).Where(n => n.Contains("|")).OrderBy(n => n)
                );
                Assert.All(new[] { "xr|UNUSED", "xr|USED" }, n => Assert.False(written.DimStyleTable[n].IsDependent));
                Assert.Equal("xr|USED", Dimension(written).DimensionStyleName);
            }
            else
            {
                Assert.DoesNotContain(written.DimStyleTable, s => s.Name.Contains("|"));
                Assert.True(written.DimStyleTable.Has("xr$0$UNUSED"));
                Assert.Equal("xr$0$USED", Dimension(written).DimensionStyleName);
            }

            Assert.True(broken.DimStyleTable.Has("xr|UNUSED"));
            Assert.Equal("xr|USED", Dimension(broken).DimensionStyleName);
        }

        // The text of a drawing without the symbol tables named, as a program that writes only some of them leaves it.
        private static string Without(string text, string[] tables)
        {
            foreach (string table in tables)
            {
                text = Regex.Replace(
                    text.Replace("\r", string.Empty),
                    @"  0\nTABLE\n  2\n" + table + @"\n[\s\S]*?\n  0\nENDTAB\n",
                    string.Empty
                );
            }

            return text;
        }

        // A drawing whose objects and header name records of a reference it has none of.
        private static DxfDatabase Naming(bool objects, params string[] without)
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            if (objects)
            {
                // Named xr_ here, where the library wants a record of each name, and xr| in the text.
                database.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "xr_D" });
                database.LayerTable.Add(new DxfLayerTableRecord { Name = "xr_L" });
                database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "xr_XS", FileName = "txt" });
                DxfDimStyleTableRecord dimensions = database.GetDimstyleData();
                dimensions.Name = "xr_XD";
                database.DimStyleTable.Add(dimensions);
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)) { Layer = "xr_L", Linetype = "xr_D" }
                );
                database.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(0, 5, 0),
                        TextString = "word",
                        Height = 2.5,
                        TextStyleName = "xr_XS",
                    }
                );
                database.ModelSpace.AppendEntity(new DxfTolerance { Text = "1", DimensionStyleName = "xr_XD" });
            }

            string text = Without(database.ToText().Replace("xr_", "xr|"), without);
            string header = string.Concat(
                new[]
                {
                    ("$CELTYPE", 6, "xr|D"),
                    ("$CLAYER", 8, "xr|L"),
                    ("$DIMSTYLE", 2, "xr|XD"),
                    ("$TEXTSTYLE", 7, "xr|XS"),
                }.Select(v => "  9\n" + v.Item1 + "\n  " + v.Item2 + "\n" + v.Item3 + "\n")
            );
            text = Regex.Replace(
                text.Replace("\r", string.Empty),
                @"  9\n\$(CELTYPE|CLAYER|DIMSTYLE|TEXTSTYLE)\n *\d+\n[^\n]*\n",
                string.Empty
            );
            text = text.Replace("  2\nHEADER\n", "  2\nHEADER\n" + header);
            return DxfDatabase.Parse(text);
        }

        [Theory]
        [InlineData(".dxf", true, "LTYPE")]
        [InlineData(".dxf", true, "STYLE")]
        [InlineData(".dxf", true, "DIMSTYLE")]
        [InlineData(".dxf", true, "LAYER")]
        [InlineData(".dxf", true, "LTYPE,STYLE,DIMSTYLE,LAYER")]
        [InlineData(".dxf", false, "STYLE,DIMSTYLE")]
        [InlineData(".dwg", true, "LTYPE")]
        [InlineData(".dwg", true, "STYLE")]
        [InlineData(".dwg", true, "DIMSTYLE")]
        [InlineData(".dwg", true, "LAYER")]
        [InlineData(".dwg", true, "LTYPE,STYLE,DIMSTYLE,LAYER")]
        [InlineData(".dwg", false, "STYLE,DIMSTYLE")]
        public void ADrawingMissingATable_IsSaved(string kind, bool objects, string tables)
        {
            DxfDatabase database = Naming(objects, tables.Split(','));
            string text = database.ToText();
            string path = Path.Combine(_folder, "written" + kind);

            CadDrawingFile.Save(database, path);

            Assert.Equal(text, database.ToText());
            DxfDatabase written = CadDrawingFile.Open(path);

            // A DWG keeps a record with a | of the drawing's own, as AutoCAD 2021 keeps it, and what names it; a name of a
            // table left out has no record, and it is let go as everything is in a DXF.
            void Named(string table, string name, params string[] found)
            {
                if (kind == ".dwg" && objects && !tables.Split(',').Contains(table))
                {
                    Assert.All(found, n => Assert.Equal(name, n));
                }
                else
                {
                    Assert.All(found, n => Assert.DoesNotContain("|", n));
                }
            }

            DxfEntity[] lines = written.ModelSpace.OfType<DxfLine>().ToArray();
            DxfDBText[] words = written.ModelSpace.OfType<DxfDBText>().ToArray();
            DxfTolerance[] frames = written.ModelSpace.OfType<DxfTolerance>().ToArray();
            Assert.Equal(objects ? 3 : 0, lines.Length + words.Length + frames.Length);
            Named("LTYPE", "xr|D", lines.Select(e => e.Linetype).ToArray());
            Named("LTYPE", "xr|D", written.Celtype);
            Named("LAYER", "xr|L", lines.Select(e => e.Layer).ToArray());
            Named("LAYER", "xr|L", written.Clayer);
            Named("STYLE", "xr|XS", words.Select(t => t.TextStyleName).Append(written.Textstyle).ToArray());
            Named("DIMSTYLE", "xr|XD", frames.Select(t => t.DimensionStyleName).Append(written.Dimstyle).ToArray());
        }

        // A header and entities and nothing else, as a small program writes a drawing.
        [Theory]
        [InlineData(".dxf", "AC1009")]
        [InlineData(".dwg", "AC1009")]
        [InlineData(".dxf", "AC1032")]
        [InlineData(".dwg", "AC1032")]
        public void ADrawingOfNoTables_IsSaved(string kind, string version)
        {
            string line =
                version == "AC1009"
                    ? "  0\nLINE\n  8\nA|B\n  6\nxr|D\n"
                    : "  0\nLINE\n  5\n30\n100\nAcDbEntity\n  8\nA|B\n  6\nxr|D\n100\nAcDbLine\n";
            DxfDatabase database = DxfDatabase.Parse(
                "  0\nSECTION\n  2\nHEADER\n  9\n$ACADVER\n  1\n"
                    + version
                    + "\n  9\n$TEXTSTYLE\n  7\nxr|XS\n  9\n$DIMSTYLE\n  2\nxr|XD\n  0\nENDSEC\n"
                    + "  0\nSECTION\n  2\nENTITIES\n"
                    + line
                    + " 10\n0.0\n 20\n0.0\n 30\n0.0\n 11\n5.0\n 21\n0.0\n 31\n0.0\n  0\nENDSEC\n  0\nEOF\n"
            );
            string path = Path.Combine(_folder, "written" + kind);

            CadDocument.From(database, "made.dxf").SaveAs(path);

            DxfDatabase written = CadDrawingFile.Open(path);
            DxfEntity saved = Assert.Single(written.ModelSpace);
            Assert.DoesNotContain("|", saved.Layer + saved.Linetype + written.Textstyle + written.Dimstyle);
        }

        // AutoCAD 2021 audits an object on a layer of such a name with an error, whatever it does with it: the file gets a
        // record of the legal name, as Bind names one.
        [Theory]
        [InlineData(".dxf", "xr|WALL", "xr$0$WALL")]
        [InlineData(".dxf", "A|B", "A$0$B")]
        [InlineData(".dwg", "xr|WALL", "xr$0$WALL")]
        [InlineData(".dwg", "A|B", "A$0$B")]
        [InlineData(".dxf", "A|B/C", "A$0$B_C")]
        [InlineData(".dwg", "A|B/C", "A$0$B_C")]
        [InlineData(".dxf", "xr|*ADSK_CONSTRAINTS", "xr$0$_ADSK_CONSTRAINTS")]
        [InlineData(".dwg", "xr|*ADSK_CONSTRAINTS", "xr$0$_ADSK_CONSTRAINTS")]
        public void AnObjectOnALayerWithABarAndNoRecord_IsWrittenOnALayerOfTheLegalName(
            string kind,
            string layer,
            string legal
        )
        {
            DxfDatabase broken = OnLayer(layer);
            string text = broken.ToText();
            string path = Path.Combine(_folder, "written" + kind);

            CadDrawingFile.Save(broken, path);

            Assert.Equal(text, broken.ToText());
            DxfDatabase written = CadDrawingFile.Open(path);
            Assert.True(written.LayerTable.Has(legal));
            Assert.Equal(legal, written.ModelSpace.OfType<DxfLine>().Single().Layer);
            Assert.Equal(legal, written.BlockTable["B"].OfType<DxfLine>().Single().Layer);
            DxfBlockReference insert = written.ModelSpace.OfType<DxfBlockReference>().Single();
            Assert.Equal(legal, insert.AttributeCollection.Cast<DxfAttributeReference>().Single().Layer);
            Assert.Equal(legal, written.Clayer);
        }

        // The legal name a layer of the drawing has already is passed over, as Bind passes over it.
        [Fact]
        public void ALayerWithABarWhoseLegalNameIsTaken_IsNumberedOn()
        {
            DxfDatabase broken = OnLayer("A|B", "A$0$B");
            string path = Path.Combine(_folder, "written.dxf");

            CadDrawingFile.Save(broken, path);

            DxfDatabase written = CadDrawingFile.Open(path);
            Assert.Equal("A$1$B", written.ModelSpace.OfType<DxfLine>().Single().Layer);
            Assert.True(written.LayerTable.Has("A$0$B"));
        }

        // A line, a line of a block, an attribute and the current layer on a layer the drawing has no record of.
        private DxfDatabase OnLayer(string layer, params string[] others)
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            foreach (string name in others.Concat(new[] { "LAYERX" }))
            {
                database.LayerTable.Add(new DxfLayerTableRecord { Name = name });
            }

            var block = new DxfBlockTableRecord { Name = "B" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)) { Layer = "LAYERX" });
            block.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "p", "T", "v", null) { Height = 2.5 }
            );
            var insert = new DxfBlockReference(new GeoPoint3(5, 5, 0), block);
            database.ModelSpace.AppendEntity(insert);
            var attribute = new DxfAttributeReference();
            attribute.SetAttributeFromBlock(block.OfType<DxfAttributeDefinition>().Single(), insert.BlockTransform);
            insert.AttributeCollection.AppendAttribute(attribute);
            attribute.Layer = "LAYERX";
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)) { Layer = "LAYERX" }
            );
            database.Clayer = "LAYERX";
            string text = database.ToText().Replace("\r", string.Empty);
            text = Regex.Replace(
                text,
                @"  0\nLAYER\n(?:(?!  0\n)[^\n]*\n[^\n]*\n)*?  2\nLAYERX\n[\s\S]*?(?=  0\n)",
                string.Empty
            );
            DxfDatabase broken = DxfDatabase.Parse(text.Replace("LAYERX", layer));
            Assert.Equal(layer, broken.ModelSpace.OfType<DxfLine>().Single().Layer);
            Assert.False(broken.LayerTable.Has(layer));
            return broken;
        }

        // What a program sets on a drawing and its text does not say goes to the copy that is written or saved aside.
        [Fact]
        public void ACopyOfADrawing_KeepsItsFileNameAndItsSearchFolders()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.Filename = Path.Combine(_folder, "plan.dxf");
            database.FontSearchPath = _folder;
            database.PatternSearchPath = _folder;

            DxfDatabase copy = CadDrawingFile.CopyOf(database);

            Assert.Equal(database.Filename, copy.Filename);
            Assert.Equal(_folder, copy.FontSearchPath);
            Assert.Equal(_folder, copy.PatternSearchPath);
        }

        // With no style named Standard the file takes another of the drawing's own.
        [Fact]
        public void ADrawingWithoutStandard_IsWritten()
        {
            CadDocument document = Broken();
            string text = Regex.Replace(document.Database.ToText(), @"(\n)(ISO-25|Standard)(?=\r?\n)", "$1OWN-$2");
            DxfDatabase database = DxfDatabase.Parse(text);
            Assert.False(database.DimStyleTable.Has("Standard"));
            Assert.False(database.TextStyleTable.Has("Standard"));
            string path = Path.Combine(_folder, "written.dxf");

            CadDrawingFile.Save(database, path);

            DxfDatabase written = CadDrawingFile.Open(path);
            Assert.True(written.DimStyleTable.Has(Dimension(written).DimensionStyleName));
            Assert.True(written.TextStyleTable.Has(Words(written).TextStyleName));
            Assert.DoesNotContain("|", Dimension(written).DimensionStyleName);
            Assert.DoesNotContain("|", Words(written).TextStyleName);
        }

        [Fact]
        public void TheCurrentLinetypeAndALayersLinetypeOfAReference_AreWrittenAsItsOwn()
        {
            CadDocument document = CadDocument.From(Attached().Document.Database, "host.dxf");
            DxfDatabase database = document.Database;
            database.Celtype = "xr|DASHED";
            database.LayerTable["0"].LinetypeName = "xr|DASHED";
            string path = Path.Combine(_folder, "written.dxf");

            CadDrawingFile.Save(database, path);

            DxfDatabase written = CadDrawingFile.Open(path);
            Assert.Equal("ByLayer", written.Celtype, ignoreCase: true);
            Assert.Equal("Continuous", written.LayerTable["0"].LinetypeName, ignoreCase: true);
            Assert.True(written.LinetypeTable.Has("xr|DASHED"));
            Assert.Equal("xr|DASHED", database.Celtype);
        }
    }
}
