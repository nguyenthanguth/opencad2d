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
    /// CAD standards files (.dws): their link to a drawing, the check against them and its fixes. The drawing and the two files
    /// are those AutoCAD 2021's own comparers were run on, so the problems, the replacements and the values are AutoCAD's.
    /// </summary>
    public sealed class CadStandardsDwsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "dws-tests",
            Guid.NewGuid().ToString("N")
        );

        public CadStandardsDwsTests()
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

        private static void Layer(DxfDatabase database, string name, int color, DxfLineWeight? weight = null)
        {
            if (!database.LayerTable.Has(name))
            {
                database.LayerTable.Add(new DxfLayerTableRecord { Name = name });
            }

            DxfLayerTableRecord layer = database.LayerTable[name];
            layer.ColorIndex = color;
            layer.LineWeight = weight ?? DxfLineWeight.ByLineWeightDefault;
        }

        private static void Linetype(DxfDatabase database, string name, string description, params double[] dashes)
        {
            var linetype = new DxfLinetypeTableRecord
            {
                Name = name,
                AsciiDescription = description,
                NumDashes = dashes.Length,
            };

            for (int i = 0; i < dashes.Length; i++)
            {
                linetype.SetDashLengthAt(i, dashes[i]);
            }

            linetype.PatternLength = dashes.Sum(Math.Abs);
            database.LinetypeTable.Add(linetype);
        }

        private static void TextStyle(
            DxfDatabase database,
            string name,
            string font,
            double height = 0.0,
            double width = 1.0,
            double oblique = 0.0
        )
        {
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = name, FileName = font });
            DxfTextStyleTableRecord style = database.TextStyleTable[name];
            style.TextSize = height;
            style.XScale = width;
            style.ObliquingAngle = oblique;
        }

        private static DxfDimStyleTableRecord DimStyle(DxfDatabase database, string name, double text)
        {
            database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = name });
            DxfDimStyleTableRecord style = database.DimStyleTable[name];
            style.Dimtxt = text;
            return style;
        }

        private string FirstStandard()
        {
            var file = new DxfDatabase("AC1032");
            Layer(file, "WALL", 7, DxfLineWeight.LineWeight050);
            Layer(file, "DOOR", 3);
            Layer(file, "SAME", 1);
            Layer(file, "CASE", 1);
            Layer(file, "STATE", 1);
            Layer(file, "BOTH", 2);
            Linetype(file, "DASHED", "Dashed __ __", 12, -6);
            TextStyle(file, "Notes", "romans.shx");
            DimStyle(file, "Arch", 2.5).Dimtxsty = file.TextStyleTable["Standard"];
            return Saved(file, "first.dws");
        }

        private string SecondStandard()
        {
            var file = new DxfDatabase("AC1032");
            Layer(file, "PARTITION", 4, DxfLineWeight.LineWeight025);
            Layer(file, "BOTH", 5);
            Layer(file, "WALL", 6);
            TextStyle(file, "Titles", "arial.ttf", 5);
            return Saved(file, "second.dws");
        }

        private string Saved(DxfDatabase database, string name)
        {
            string path = Path.Combine(_folder, name);
            CadDrawingFile.Save(database, path);
            return path;
        }

        /// <summary>A drawing that breaks the two files in each kind, with objects on what it breaks them by.</summary>
        private CadDocument Drawing()
        {
            var database = new DxfDatabase("AC1027");
            Layer(database, "WALL", 30);
            Layer(database, "Walls", 30);
            Layer(database, "SAME", 1);
            Layer(database, "case", 1);
            Layer(database, "STATE", 1);
            DxfLayerTableRecord state = database.LayerTable["STATE"];
            state.IsOff = true;
            state.IsLocked = true;
            state.Description = "mine";
            state.IsPlottable = false;
            Layer(database, "BOTH", 5);
            Linetype(database, "DASHED", "Dashed other", 20, -6);
            Linetype(database, "DASHED3", "Three", 6, -3);
            TextStyle(database, "Notes", "ROMANS", 2.5, 0.8, 0.2);
            TextStyle(database, "Mine", "txt.shx");
            DxfDimStyleTableRecord arch = DimStyle(database, "Arch", 3.5);
            arch.Dimscale = 100;
            arch.Dimasz = 4;
            arch.Dimtxsty = database.TextStyleTable["Mine"];
            DimStyle(database, "Old", 2.0);

            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Layer = "Walls" };
            database.ModelSpace.AppendEntity(line);
            var dashed = new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(100, 5, 0)) { Linetype = "DASHED3" };
            database.ModelSpace.AppendEntity(dashed);
            var block = new DxfBlockTableRecord { Name = "BL" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 5) { Layer = "Walls" });
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 30, 0), block) { Layer = "WALL" });
            var text = new DxfDBText
            {
                TextString = "abc",
                Position = new GeoPoint3(0, 10, 0),
                Height = 2.5,
            };
            database.ModelSpace.AppendEntity(text);
            text.TextStyleName = "Mine";
            var dimension = new DxfAlignedDimension(
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(50, 0, 0),
                new GeoPoint3(0, 20, 0),
                string.Empty,
                database.DimStyleTable["Old"]
            );
            var picture = new DxfBlockTableRecord { Name = "*D" };
            database.BlockTable.Add(picture);
            dimension.DimBlock = picture;
            database.ModelSpace.AppendEntity(dimension);
            CadCommands.RedrawDimensions(database, new List<DxfDimension> { dimension });
            database.Clayer = "Walls";
            database.LayerTable["Walls"].IsLocked = true;
            return CadDocument.From(database, Path.Combine(_folder, "plan.dxf"));
        }

        private CadDocument Associated()
        {
            CadDocument document = Drawing();
            Succeeds(CadDwsCheck.SetFiles(document, new[] { FirstStandard(), SecondStandard() }));
            return document;
        }

        private static void Succeeds(CadEditResult result) => Assert.True(result.Succeeded, result.Message);

        private static CadDwsProblem Problem(CadDwsReport report, CadDwsKind kind, string name) =>
            Assert.Single(report.Problems, p => p.Kind == kind && p.Name == name);

        private static void Fix(CadDocument document, CadDwsKind kind, string name, string replacement)
        {
            CadDwsProblem problem = Problem(CadDwsCheck.Check(document), kind, name);
            Succeeds(
                CadDwsCheck.Fix(document, problem, Assert.Single(problem.Replacements, r => r.Name == replacement))
            );
        }

        private static void AuditsClean(CadDocument document)
        {
            foreach (string version in new[] { "AC1024", "AC1032" })
            {
                var bytes = new MemoryStream();
                document.Database.Save(bytes);
                bytes.Position = 0;
                DxfDatabase read = DxfDatabase.Open(bytes);
                Assert.Equal(0, read.Audit(false).Count);
            }
        }

        [Fact]
        public void TheFiles_AreKeptInOrder_AsAutoCadKeepsThem_ThroughDxfAndDwg()
        {
            CadDocument document = Drawing();
            string first = FirstStandard();
            string gone = Path.Combine(_folder, "gone.dws");
            SecondStandard();
            var paths = new[] { "second.dws", first, gone };
            Succeeds(CadDwsCheck.SetFiles(document, paths));

            IReadOnlyList<CadDwsFile> files = CadDwsCheck.Files(document);
            Assert.Equal(paths, files.Select(f => f.Path));
            Assert.Equal(new[] { true, true, false }, files.Select(f => f.Found));
            Assert.Equal(Path.Combine(_folder, "second.dws"), files[0].FullPath);
            Assert.Equal("second", files[0].Title);

            var held = (DxfDBDictionary)document.Database.NamedObjectsDictionary.GetAt("AcStStandard");
            Assert.Equal(new[] { "0", "1", "2" }, held.Select(e => e.Key));
            Assert.Equal(1, ((DxfXrecord)held.GetAt("0")).Data.Single().TypeCode);

            foreach (string name in new[] { "kept.dxf", "kept.dwg" })
            {
                foreach (string version in new[] { "AC1024", "AC1032" })
                {
                    string path = Path.Combine(_folder, version + name);
                    CadDrawingFile.Save(document.Database, path, version, null, null);
                    DxfDatabase read = CadDrawingFile.Open(path);
                    Assert.Equal(paths, CadDwsCheck.Paths(read));
                    Assert.Equal(0, read.Audit(false).Count);
                }
            }
        }

        [Fact]
        public void TheFiles_AreSetWithUndo_AndNotAStandardsFileOrOneNameTwiceIsRefused()
        {
            CadDocument document = Drawing();
            string first = FirstStandard();
            Succeeds(CadDwsCheck.SetFiles(document, new[] { first }));
            Assert.True(document.Undo());
            Assert.Empty(CadDwsCheck.Files(document));
            Assert.True(document.Redo());
            Assert.Single(CadDwsCheck.Files(document));

            CadEditResult refused = CadDwsCheck.SetFiles(document, new[] { "plan.dwg" });
            Assert.False(refused.Succeeded);
            Assert.Contains("not a standards file", refused.Message);
            refused = CadDwsCheck.SetFiles(document, new[] { first, Path.Combine("other", "first.dws") });
            Assert.Contains("Duplicate file name", refused.Message);
            Assert.Single(CadDwsCheck.Files(document));

            Succeeds(CadDwsCheck.SetFiles(document, Array.Empty<string>()));
            Assert.Empty(CadDwsCheck.Files(document));
        }

        [Fact]
        public void ACheck_TellsWhatAutoCadTells_InItsWords()
        {
            CadDwsReport report = CadDwsCheck.Check(Associated());

            Assert.Equal(
                new[]
                {
                    "Dimstyle 'Arch' Properties are non-standard",
                    "Dimstyle 'Old' Name is non-standard",
                    "Layer 'WALL' Properties are non-standard",
                    "Layer 'Walls' Name is non-standard",
                    "Layer 'BOTH' Properties are non-standard",
                    "Linetype 'DASHED' Properties are non-standard",
                    "Linetype 'DASHED3' Name is non-standard",
                    "Textstyle 'Notes' Properties are non-standard",
                    "Textstyle 'Mine' Name is non-standard",
                },
                report.Problems.Select(p => p.Message)
            );
            Assert.Equal(Enumerable.Range(1, 9), report.Problems.Select(p => p.Number));
        }

        [Fact]
        public void Replacements_AreEveryStandardOfTheKind_TheFirstFileWinningAName()
        {
            CadDwsReport report = CadDwsCheck.Check(Associated());
            CadDwsProblem walls = Problem(report, CadDwsKind.Layer, "Walls");
            Assert.Equal(
                new[] { "0", "WALL", "DOOR", "SAME", "CASE", "STATE", "BOTH", "PARTITION" },
                walls.Replacements.Select(r => r.Name)
            );
            Assert.Equal("second", walls.Replacements[7].FileTitle);
            Assert.Null(walls.Recommended);

            CadDwsProblem both = Problem(report, CadDwsKind.Layer, "BOTH");
            Assert.Equal("BOTH", both.Recommended.Name);
            Assert.Equal("first", both.Recommended.FileTitle);
            CadDwsDifference color = Assert.Single(both.Differences(both.Recommended), d => d.Differs);
            Assert.Equal("Color blue yellow", color.Property + " " + color.Current + " " + color.Standard);
        }

        [Fact]
        public void Differences_AreThoseAutoCadShows_WithItsWordsForTheValues()
        {
            CadDwsReport report = CadDwsCheck.Check(Associated());

            string Rows(CadDwsKind kind, string name)
            {
                CadDwsProblem problem = Problem(report, kind, name);
                return string.Join(
                    "; ",
                    problem
                        .Differences(problem.Recommended)
                        .Where(d => d.Differs)
                        .Select(d => d.Property + " " + d.Current + " > " + d.Standard)
                );
            }

            Assert.Equal("Color 30 > white; Lineweight Default > 0.50 mm", Rows(CadDwsKind.Layer, "WALL"));
            Assert.Equal(
                "Description Dashed other > Dashed __ __; Implementation Non-standard > Standard",
                Rows(CadDwsKind.Linetype, "DASHED")
            );
            Assert.Equal(
                "Fixed Height 2.5000 > 0.0000; Font Name ROMANS > romans.shx; Oblique Angle 11 > 0; Width Factor 0.8000 > 1.0000",
                Rows(CadDwsKind.TextStyle, "Notes")
            );
            Assert.Equal(
                "Arrow size (DIMASZ) 4 > 0.18; Overall scale (DIMSCALE) 100 > 1; Text Style (DIMTXSTY) Mine > Standard; "
                    + "Text height (DIMTXT) 3.5 > 2.5",
                Rows(CadDwsKind.DimensionStyle, "Arch")
            );

            // The rows of a layer are all the compared ones; of a dimension style only those that differ.
            CadDwsProblem wall = Problem(report, CadDwsKind.Layer, "WALL");
            Assert.Equal(
                new[] { "Color", "Linetype", "Lineweight" },
                wall.Differences(wall.Recommended).Select(d => d.Property)
            );
            CadDwsProblem arch = Problem(report, CadDwsKind.DimensionStyle, "Arch");
            Assert.Equal(4, arch.Differences(arch.Recommended).Count);
        }

        [Fact]
        public void ADifferenceAHairWide_IsTold_AndWhatAutoCadDoesNotCompareIsNot()
        {
            CadDocument document = Associated();
            document.Database.TextStyleTable["Notes"].TextSize = 1e-7;
            document.Database.TextStyleTable["Notes"].XScale = 1.0;
            document.Database.TextStyleTable["Notes"].ObliquingAngle = 0.0;
            document.Database.DimStyleTable["Arch"].Dimscale = 1;
            CadDwsReport report = CadDwsCheck.Check(document);
            Problem(report, CadDwsKind.TextStyle, "Notes");

            // STATE is off, locked, not plotted and described; "case" differs from CASE only in the case of its letters.
            Assert.DoesNotContain(report.Problems, p => p.Name == "STATE" || p.Name == "case" || p.Name == "SAME");
        }

        [Fact]
        public void AFixByTheSameName_GivesTheStandardsProperties()
        {
            CadDocument document = Associated();
            document.Database.LayerTable["WALL"].IsOff = true;
            Fix(document, CadDwsKind.Layer, "WALL", "WALL");

            DxfLayerTableRecord wall = document.Database.LayerTable["WALL"];
            Assert.Equal(7, wall.ColorIndex);
            Assert.Equal(DxfLineWeight.LineWeight050, wall.LineWeight);
            Assert.True(wall.IsOff);

            Fix(document, CadDwsKind.Linetype, "DASHED", "DASHED");
            DxfLinetypeTableRecord dashed = document.Database.LinetypeTable["DASHED"];
            Assert.Equal("Dashed __ __", dashed.AsciiDescription);
            Assert.Equal(12, dashed.DashLengthAt(0), 9);

            Fix(document, CadDwsKind.TextStyle, "Notes", "Notes");
            DxfTextStyleTableRecord notes = document.Database.TextStyleTable["Notes"];
            Assert.Equal(0, notes.TextSize, 9);
            Assert.Equal(1, notes.XScale, 9);

            Fix(document, CadDwsKind.DimensionStyle, "Arch", "Arch");
            DxfDimStyleTableRecord arch = document.Database.DimStyleTable["Arch"];
            Assert.Equal(2.5, arch.Dimtxt, 9);
            Assert.Equal("Standard", arch.Dimtxsty.Name);

            Assert.DoesNotContain(CadDwsCheck.Check(document).Problems, p =>
                p.Name == "WALL" || p.Name == "DASHED" || p.Name == "Notes" || p.Name == "Arch"
            );
            AuditsClean(document);
        }

        [Fact]
        public void AFixByAnotherName_TakesTheObjectsAlong_BlocksAndLockedLayersToo_InOneUndoStep()
        {
            CadDocument document = Associated();
            Fix(document, CadDwsKind.Layer, "Walls", "PARTITION");

            DxfDatabase database = document.Database;
            Assert.False(database.LayerTable.Has("Walls"));
            Assert.Equal(4, database.LayerTable["PARTITION"].ColorIndex);
            Assert.Equal(DxfLineWeight.LineWeight025, database.LayerTable["PARTITION"].LineWeight);
            Assert.Equal("PARTITION", database.Clayer);
            Assert.Equal("PARTITION", database.ModelSpace.First().Layer);
            Assert.Equal("PARTITION", database.BlockTable["BL"].First().Layer);
            AuditsClean(document);

            Assert.True(document.Undo());
            Assert.True(document.Database.LayerTable.Has("Walls"));
            Assert.False(document.Database.LayerTable.Has("PARTITION"));
            Assert.Equal("Walls", document.Database.ModelSpace.First().Layer);
            Assert.True(document.Redo());
            Assert.False(document.Database.LayerTable.Has("Walls"));
        }

        [Fact]
        public void AFixOfALinetypeATextStyleAndADimensionStyle_RepointsWhatNamedThem()
        {
            CadDocument document = Associated();
            Fix(document, CadDwsKind.Linetype, "DASHED3", "DASHED");
            DxfDatabase database = document.Database;
            Assert.False(database.LinetypeTable.Has("DASHED3"));
            Assert.Equal("DASHED", database.ModelSpace.OfType<DxfLine>().Last().Linetype);

            Fix(document, CadDwsKind.TextStyle, "Mine", "Notes");
            Assert.False(document.Database.TextStyleTable.Has("Mine"));
            Assert.Equal("Notes", document.Database.ModelSpace.OfType<DxfDBText>().First().TextStyleName);
            Assert.Equal("Notes", document.Database.DimStyleTable["Arch"].Dimtxsty.Name);

            Fix(document, CadDwsKind.DimensionStyle, "Old", "Arch");
            Assert.False(document.Database.DimStyleTable.Has("Old"));
            DxfDimension dimension = document.Database.ModelSpace.OfType<DxfDimension>().Single();
            Assert.Equal("Arch", dimension.DimensionStyleName);
            AuditsClean(document);

            Assert.True(document.Undo());
            Assert.True(document.Database.DimStyleTable.Has("Old"));
            Assert.Equal("Old", document.Database.ModelSpace.OfType<DxfDimension>().Single().DimensionStyleName);
        }

        [Fact]
        public void ADimensionStyleFixed_DrawsItsDimensionsAnew()
        {
            CadDocument document = Associated();
            double Height() =>
                document
                    .Database.ModelSpace.OfType<DxfDimension>()
                    .Single()
                    .DimBlock.OfType<DxfMText>()
                    .Single()
                    .TextHeight;

            Fix(document, CadDwsKind.DimensionStyle, "Old", "Arch");
            double before = Height();
            document.Database.DimStyleTable["Arch"].Dimtxt = 7;
            Fix(document, CadDwsKind.DimensionStyle, "Arch", "Arch");

            // Arch of the drawing is at DIMSCALE 100; the standard's is at 1.
            Assert.Equal(2.5, Height(), 9);
            Assert.Equal(350, before, 9);
        }

        [Fact]
        public void TheRecommendedFixes_AreOnlyThoseOfTheSameName_AsOneUndoStep()
        {
            CadDocument document = Associated();
            CadDwsReport report = CadDwsCheck.Check(document);
            IReadOnlyList<CadDwsProblem> done = CadDwsCheck.FixRecommended(document, report);

            Assert.Equal(new[] { "Arch", "WALL", "BOTH", "DASHED", "Notes" }, done.Select(p => p.Name));
            Assert.Equal(
                new[] { "Old", "Walls", "DASHED3", "Mine" },
                CadDwsCheck.Check(document).Problems.Select(p => p.Name)
            );
            AuditsClean(document);

            Assert.True(document.Undo());
            Assert.Equal(9, CadDwsCheck.Check(document).Problems.Count);
        }

        [Fact]
        public void WithAPreferredFile_OnlyWhatThatFileGivesIsFixedUnasked()
        {
            CadDocument document = Associated();
            IReadOnlyList<CadDwsProblem> done = CadDwsCheck.FixRecommended(
                document,
                CadDwsCheck.Check(document),
                "second.dws"
            );

            Assert.Empty(done);
        }

        [Fact]
        public void AnIgnoredProblem_IsMarkedOnTheObject_LeftOut_AndShownWhenAsked()
        {
            CadDocument document = Associated();
            CadDwsProblem walls = Problem(CadDwsCheck.Check(document), CadDwsKind.Layer, "Walls");
            Succeeds(CadDwsCheck.Ignore(document, walls, true, "drafter"));

            CadDwsReport report = CadDwsCheck.Check(document);
            Assert.DoesNotContain(report.Problems, p => p.Name == "Walls");
            Assert.Equal(1, report.Ignored);
            CadDwsProblem shown = Problem(
                CadDwsCheck.Check(document, new CadDwsOptions { ShowIgnored = true }),
                CadDwsKind.Layer,
                "Walls"
            );
            Assert.True(shown.IsIgnored);
            Assert.Equal("drafter", shown.IgnoredBy);

            foreach (string name in new[] { "ignored.dxf", "ignored.dwg" })
            {
                string path = Path.Combine(_folder, name);
                CadDrawingFile.Save(document.Database, path);
                DxfDatabase read = CadDrawingFile.Open(path);
                Assert.Equal(0, read.Audit(false).Count);
                var held = (DxfDBDictionary)read.LayerTable["Walls"].ExtensionDictionary.GetAt("AcStStandard");
                Assert.Equal(90, ((DxfXrecord)held.GetAt("AcStFlags")).Data[0].TypeCode);
            }

            Assert.True(document.Undo());
            Problem(CadDwsCheck.Check(document), CadDwsKind.Layer, "Walls");
        }

        [Fact]
        public void TheReport_ReadsAsTextAndAsJson()
        {
            CadDwsReport report = CadDwsCheck.Check(Associated());
            string text = report.ToText();
            Assert.Contains("Layer 'Walls' Name is non-standard\n   Recommended: none", text);
            Assert.Contains("Recommended: WALL (first)\n   Color: 30, standard white", text);
            Assert.EndsWith("9 problems found, 0 ignored.\n", text);

            string json = report.ToJson();
            Assert.Contains("\"type\":\"layer\",\"name\":\"Walls\",\"problem\":\"name\"", json);
            Assert.Contains("\"recommended\":\"WALL\"", json);
            Assert.Contains("\"property\":\"Color\",\"current\":\"30\",\"standard\":\"white\"", json);
        }

        [Fact]
        public void ADrawingWithNoFiles_HasNothingToTell()
        {
            CadDwsReport report = CadDwsCheck.Check(Drawing());
            Assert.Empty(report.Problems);
            Assert.Contains("There are no standards files", report.ToText());
        }
    }
}
