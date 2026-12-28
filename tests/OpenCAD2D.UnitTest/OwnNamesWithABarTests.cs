using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A drawing's own layer, linetype, text style and dimension style with a | in their names (not dependent on a reference),
    /// against AutoCAD 2021 (measured with accoreconsole): a DWG, WBLOCK * and SETVAR keep and take them, PURGE purges the
    /// unused, a name typed is refused, and an xref x attached, detached and bound leaves the layer x|z.
    /// </summary>
    public sealed class OwnNamesWithABarTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c37-" + Guid.NewGuid().ToString("N"));

        public OwnNamesWithABarTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        private static CadDocument Own()
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            var rename = new List<Action>();

            T Add<T>(DxfSymbolTable table, T record, string name)
                where T : DxfSymbolTableRecord
            {
                record.Name = name.Replace('|', '_');
                table.Add(record);
                rename.Add(() => record.Name = name);
                return record;
            }

            Add(db.LinetypeTable, new DxfLinetypeTableRecord(), "x|zl");
            Add(db.LinetypeTable, new DxfLinetypeTableRecord(), "x|unused");
            Add(db.LayerTable, new DxfLayerTableRecord(), "x|z");
            Add(db.LayerTable, new DxfLayerTableRecord(), "x|unused");
            Add(db.LayerTable, new DxfLayerTableRecord(), "plain");
            Add(db.TextStyleTable, new DxfTextStyleTableRecord(), "x|zs");
            Add(db.DimStyleTable, new DxfDimStyleTableRecord(), "x|zd");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Layer = "x_z" });
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(100, 10, 0)) { Layer = "plain", Linetype = "x_zl" }
            );
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 30, 0),
                TextString = "own",
                Height = 2.5,
            };
            db.ModelSpace.AppendEntity(text);
            text.TextStyleName = "x_zs";
            rename.ForEach(a => a());
            return document;
        }

        private static string[] Entities(DxfDatabase db) =>
            db
                .ModelSpace.OfType<DxfEntity>()
                .Select(e => e.Layer + " " + e.Linetype + (e is DxfDBText t ? " " + t.TextStyleName : string.Empty))
                .ToArray();

        private static void AssertOwn(DxfDatabase db)
        {
            Assert.True(db.LayerTable.Has("x|z"));
            Assert.True(db.LinetypeTable.Has("x|zl"));
            Assert.True(db.TextStyleTable.Has("x|zs"));
        }

        [Fact]
        public void ADwgSaved_KeepsTheNames()
        {
            CadDocument document = Own();
            string path = Path.Combine(_folder, "own.dwg");

            CadDrawingFile.Save(document.Database, path);

            DxfDatabase back = CadDrawingFile.Open(path);
            AssertOwn(back);
            Assert.True(back.DimStyleTable.Has("x|zd"));
            Assert.Equal(new[] { "x|z ByLayer", "plain x|zl", "0 ByLayer x|zs" }, Entities(back));
        }

        [Fact]
        public void ADxfSaved_HasNamesAutoCadOpens_AndTheDrawingKeepsItsOwn()
        {
            CadDocument document = Own();
            string path = Path.Combine(_folder, "own.dxf");

            CadDrawingFile.Save(document.Database, path);

            DxfDatabase back = CadDrawingFile.Open(path);
            Assert.DoesNotContain(back.LayerTable, l => l.Name.Contains("|"));
            Assert.DoesNotContain(Entities(back), e => e.Contains("|"));
            AssertOwn(document.Database);
        }

        [Theory]
        [InlineData("dwg")]
        [InlineData("dxf")]
        public void WblockOfTheWholeDrawing_TreatsThemAsASaveDoes(string kind)
        {
            CadDocument document = Own();
            string path = Path.Combine(_folder, "wb." + kind);

            Run(Session(document), "-WBLOCK", path, "*");

            DxfDatabase back = CadDrawingFile.Open(path);
            Assert.Equal(kind == "dwg", back.LayerTable.Has("x|z"));
            Assert.Equal(kind == "dwg", back.TextStyleTable.Has("x|zs"));
        }

        [Theory]
        [InlineData("dwg")]
        [InlineData("dxf")]
        public void WblockOfObjectsPicked_WritesTheFile(string kind)
        {
            CadDocument document = Own();
            document.Database.Clayer = "0";
            string path = Path.Combine(_folder, "some." + kind);

            CadCommandSession session = Run(Session(document), "-WBLOCK", path, Enter, "0,0", "ALL", Enter);

            Assert.True(File.Exists(path), string.Join(" | ", session.History));
            DxfDatabase back = CadDrawingFile.Open(path);
            Assert.Equal(3, back.ModelSpace.OfType<DxfEntity>().Count());
        }

        [Theory]
        [InlineData("dwg")]
        [InlineData("dxf")]
        public void WblockOfADimensionInAnOwnStyle_WritesTheFile(string kind)
        {
            CadDocument document = Own();
            document.Database.Clayer = "0";
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", P(0, 60), P(100, 60), P(50, 80));
            var named = new DxfDimStyleTableRecord { Name = "y_d" };
            document.Database.DimStyleTable.Add(named);
            document.Database.ModelSpace.OfType<DxfDimension>().Single().DimensionStyleName = "y_d";
            named.Name = "y|d";
            Assert.Equal("y|d", document.Database.ModelSpace.OfType<DxfDimension>().Single().DimensionStyleName);
            string path = Path.Combine(_folder, "dim." + kind);

            Run(session, "-WBLOCK", path, Enter, "0,0", "ALL", Enter);

            Assert.True(File.Exists(path), string.Join(" | ", session.History));
            DxfDatabase back = CadDrawingFile.Open(path);
            string style = back.ModelSpace.OfType<DxfDimension>().Single().DimensionStyleName;
            Assert.True(back.DimStyleTable.Has(style), style);
            Assert.Equal(kind == "dwg", style == "y|d");
        }

        [Fact]
        public void SetvarTakesThem_AndATypedNameIsRefused()
        {
            CadDocument document = Own();
            CadCommandSession session = Session(document);

            Run(session, "SETVAR", "CELTYPE", "x|zl");
            Assert.Equal("x|zl", document.Database.Celtype);
            Run(session, "CELTYPE", "ByLayer", "CELTYPE", "x|zl");
            Assert.Equal("x|zl", document.Database.Celtype);
            Run(session, "SETVAR", "TEXTSTYLE", "x|zs");
            Assert.Equal("x|zs", document.Database.Textstyle);
            Run(session, "CELTYPE", "ByLayer", "-LINETYPE", "Set", "x|zl", Enter);
            Assert.Contains("Invalid linetype name.", session.History);
            Assert.Equal("ByLayer", document.Database.Celtype);
        }

        [Fact]
        public void PurgeTakesTheUnusedOnes()
        {
            CadDocument document = Own();
            CadCommandSession session = Session(document);

            Run(session, "-PURGE", "Dimstyles", "x|zd", "No");
            Run(session, "-PURGE", "LAyers", "x|unused", "No");
            Run(session, "-PURGE", "LTypes", "x|unused", "No");

            Assert.False(document.Database.DimStyleTable.Has("x|zd"));
            Assert.False(document.Database.LayerTable.Has("x|unused"));
            Assert.False(document.Database.LinetypeTable.Has("x|unused"));
        }

        [Fact]
        public void AnXrefOfTheSameName_AttachedDetachedOrBound_LeavesTheOwnLayer()
        {
            var x = new DxfDatabase("AC1032");
            x.LayerTable.Add(new DxfLayerTableRecord { Name = "z" });
            x.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)) { Layer = "z" });
            string path = Path.Combine(_folder, "x.dwg");
            CadDrawingFile.Save(x, path);

            foreach (string end in new[] { "Detach", "Bind" })
            {
                CadDocument document = Own();
                CadCommandSession session = Session(document);

                Run(session, "-XREF", "Attach", path, P(0, 0), "1", "1", "0");
                Assert.False(document.Database.LayerTable["x|z"].IsDependent);
                Run(session, "-XREF", end, "x");

                Assert.True(document.Database.LayerTable.Has("x|z"), end);
                Assert.False(document.Database.LayerTable["x|z"].IsDependent, end);
                Assert.Equal("x|z", document.Database.ModelSpace.OfType<DxfLine>().First().Layer);
            }
        }

        // AutoCAD 2021 turns off the other layers where x|z is isolated.
        [Fact]
        public void LayisoOfAnOwnLayer_TurnsTheOthersOff()
        {
            CadDocument document = Own();
            CadCommandSession session = Session(document);

            Run(session, "LAYISO", new[] { All<DxfLine>(document.ModelSpace).First().Handle }, Enter);

            Assert.True(document.Database.LayerTable["plain"].IsOff, string.Join(" | ", session.History));
            Assert.DoesNotContain("The command was taken back after an edit of it failed.", session.History);
            Run(session, "LAYUNISO");
            Assert.False(document.Database.LayerTable["plain"].IsOff);
        }

        // AutoCAD 2021 takes x|z as the current layer (SETVAR, LAYMCUR, measured), x|zs and x|zl as the current style and
        // linetype, and draws on them; a name typed at -LAYER is refused.
        [Fact]
        public void AnOwnLayer_IsMadeCurrent_AndDrawnOn()
        {
            CadDocument document = Own();
            document.Database.Clayer = "0";
            CadCommandSession session = Session(document);

            CadEditResult set = CadLayerEditor.SetCurrent(document, "x|z");

            Assert.True(set.Succeeded, set.Message);
            Assert.Equal("x|z", document.Database.Clayer);
            Run(session, "SETVAR", "CLAYER", "0", "SETVAR", "CLAYER", "x|z");
            Assert.Equal("x|z", document.Database.Clayer);
            Run(
                session,
                "SETVAR",
                "CLAYER",
                "0",
                "LAYMCUR",
                new[] { All<DxfLine>(document.ModelSpace).First().Handle }
            );
            Assert.Equal("x|z", document.Database.Clayer);
            Run(session, "SETVAR", "CLAYER", "0");
            Assert.Equal("nil", Lisp(session, "(progn (setvar \"CLAYER\" \"x|z\") nil)"));
            Assert.Equal("x|z", document.Database.Clayer);
            Run(session, "SETVAR", "TEXTSTYLE", "x|zs", "SETVAR", "CELTYPE", "x|zl");
            Assert.True(CadTextStyleEditor.SetCurrent(document, "x|zs").Succeeded);
            Assert.True(CadDimStyleEditor.SetCurrent(document, "x|zd").Succeeded);

            Run(session, "LINE", P(0, 100), P(10, 100), Enter);
            Run(session, "CIRCLE", P(0, 120), "5");
            Run(session, "TEXT", P(0, 140), "2.5", "0", "drawn", Enter);
            Run(session, "DIMLINEAR", P(0, 160), P(100, 160), P(50, 180));
            Run(session, "RECTANG", P(200, 0), P(210, 10));
            Run(session, "-BLOCK", "b1", P(200, 0), P(200, 0), Enter);
            Run(session, "-INSERT", "b1", P(250, 0), "1", "1", "0");
            Run(session, "RECTANG", P(300, 0), P(310, 10));
            Run(session, "-HATCH", "S", "L", Enter, Enter);

            Assert.DoesNotContain("The command was taken back after an edit of it failed.", session.History);
            DxfEntity[] drawn = document.Database.ModelSpace.OfType<DxfEntity>().Skip(3).ToArray();
            Assert.Contains(drawn, e => e is DxfLine);
            Assert.Contains(drawn, e => e is DxfCircle);
            Assert.Contains(drawn, e => e is DxfDimension);
            Assert.Contains(drawn, e => e is DxfBlockReference);
            Assert.Contains(drawn, e => e is DxfHatch);
            Assert.All(drawn, e => Assert.Equal("x|z", e.Layer));
            Assert.All(drawn, e => Assert.Equal("x|zl", e.Linetype));
            Assert.Equal("x|zs", drawn.OfType<DxfDBText>().Single().TextStyleName);
            Assert.Equal("x|zd", drawn.OfType<DxfDimension>().Single().DimensionStyleName);
        }

        [Fact]
        public void ATypedNameOfAnOwnLayerOrStyle_IsStillRefused()
        {
            CadDocument document = Own();
            document.Database.Clayer = "0";
            CadCommandSession session = Session(document);

            Run(session, "-LAYER", "Set", "x|z");
            Assert.Equal("0", document.Database.Clayer);
            Run(session, Esc, Esc, "-STYLE", "x|zs");
            Assert.True(session.History.Contains("Invalid text style name."), string.Join(" | ", session.History));
            Run(session, Esc, "-DIMSTYLE", "Restore", "x|zd");
            Assert.Contains("Invalid style name.", session.History);
            Assert.Equal("ISO-25", document.Database.Dimstyle);
        }

        [Fact]
        public void LayerPrevious_GivesAnOwnCurrentLayerBack()
        {
            CadDocument document = Own();
            CadCommandSession session = Session(document);
            document.Database.Clayer = "0";
            Assert.True(CadLayerEditor.SetCurrent(document, "x|z").Succeeded);
            Assert.True(CadLayerEditor.SetCurrent(document, "plain").Succeeded);

            Run(session, "LAYERP");

            Assert.Equal("x|z", document.Database.Clayer);
        }

        [Fact]
        public void AddSelectedOfAnObjectOnAnOwnLayer_DrawsOnIt_AndLeavesTheCurrentOne()
        {
            CadDocument document = Own();
            document.Database.Clayer = "0";
            CadCommandSession session = Session(document);
            string first = All<DxfLine>(document.ModelSpace).First().Handle;

            Run(session, "ADDSELECTED", new[] { first }, P(0, 300), P(10, 300), Enter);

            Assert.Equal("x|z", All<DxfLine>(document.ModelSpace).Last().Layer);
            Assert.Equal("0", document.Database.Clayer);
        }

        private static string Lisp(CadCommandSession session, string code)
        {
            OpenCAD2D.Lisp.LispResult result = session.Lisp.Run(code);
            return result.Failed ? "error: " + result.Error : OpenCAD2D.Lisp.LispInterpreter.Print(result.Value, true);
        }

        // A DXF another program wrote, a reference's layer without flag 16: AutoCAD 2021 opens no such file, so the record can
        // only be the reference's, and it goes with it. In a DWG AutoCAD keeps it as the drawing's own.
        [Theory]
        [InlineData(".dxf", true)]
        [InlineData(".dwg", false)]
        public void AnUnflaggedLayerOfAnAttachedReference_IsTheReferencesInADxf_AndTheDrawingsOwnInADwg(
            string kind,
            bool theReferences
        )
        {
            var x = new DxfDatabase("AC1032");
            x.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "DASH" });
            x.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL", LinetypeName = "DASH" });
            x.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)) { Layer = "WALL" }
            );
            string reference = Path.Combine(_folder, "x.dwg");
            CadDrawingFile.Save(x, reference);
            CadDocument made = Blank();
            Run(Session(made), "-XREF", "Attach", reference, P(0, 0), "1", "1", "0");
            string text = Regex.Replace(
                made.Database.ToText(),
                @"(\n *2\r?\nx\|[^\r\n]*\r?\n *70\r?\n *)48(?=\r?\n)",
                "${1}0"
            );
            string path = Path.Combine(_folder, "other" + kind);

            if (kind == ".dxf")
            {
                File.WriteAllText(path, text);
            }
            else
            {
                DwgWriter.Write(DxfDatabase.Parse(text), path);
            }

            CadDocument document = CadDocument.Open(path);

            Assert.Equal(theReferences, document.Database.LayerTable["x|WALL"].IsDependent);
            Assert.Equal(theReferences, document.Database.LinetypeTable["x|DASH"].IsDependent);
            Run(Session(document), "-XREF", "Detach", "x");
            Assert.Equal(!theReferences, document.Database.LayerTable.Has("x|WALL"));
        }
    }
}
