using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// BCONSTRUCTION, as AutoCAD 2021 keeps construction geometry: the extended data ACAD_BCONSTRUCTION with a 1070 of 1 on an
    /// invisible object, dashed and grey in the Block Editor and drawn by no block reference.
    /// </summary>
    public class BlockConstructionGeometryTests
    {
        private const string Application = "ACAD_BCONSTRUCTION";

        /// <summary>A block PLATE of two sides 100 long and a centre line, an INSERT of it at the origin, open in the Block Editor.</summary>
        private static CadCommandSession Plate(out CadDocument document, out string[] lines)
        {
            var database = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "PLATE", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            DxfLine[] made =
            {
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)),
                new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 50, 0)),
                new DxfLine(new GeoPoint3(-10, 25, 0), new GeoPoint3(110, 25, 0)),
            };

            foreach (DxfLine line in made)
            {
                block.AppendEntity(line);
            }

            lines = made.Select(l => l.Handle).ToArray();
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            document = CadDocument.From(database, "plate.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, "-BEDIT", "PLATE");
        }

        private static DxfEntity Entity(CadDocument document, string handle) => document.FindEntity(handle);

        private static bool IsConstruction(DxfEntity entity) =>
            entity.GetXDataForApplication(Application) is IReadOnlyList<DxfTypedValue> data
            && data.Any(g => g.TypeCode == 1070 && g.Value.Trim() == "1");

        private static List<DisplayItem2> Drawn(CadDocument document, CadSpace space, string handle) =>
            document.GetDisplay(space).Items.Where(i => i.Handle == handle).ToList();

        [Fact]
        public void Convert_MarksTheObjectsAsAutoCadDoes_AndTheEditorDrawsThemDashedAndGrey()
        {
            CadCommandSession session = Plate(out CadDocument document, out string[] lines);
            DisplayStyle solid = Assert.Single(Drawn(document, document.BlockEditor.Space, lines[2])).Style;

            Run(session, "BCONSTRUCTION", new[] { lines[2] }, Enter, "Convert");

            Assert.Contains("1 objects converted to construction geometry", session.History);
            DxfEntity line = Entity(document, lines[2]);
            Assert.True(IsConstruction(line));
            Assert.False(line.Visible);
            DisplayStyle dashed = Assert.Single(Drawn(document, document.BlockEditor.Space, lines[2])).Style;
            Assert.NotNull(dashed.Dashes);
            Assert.NotEqual(solid.Rgb, dashed.Rgb);
            Assert.Null(Assert.Single(Drawn(document, document.BlockEditor.Space, lines[0])).Style.Dashes);
        }

        [Fact]
        public void Convert_IsTheDefault_AndBsavedTheBlockReferenceDoesNotDrawThem()
        {
            CadCommandSession session = Plate(out CadDocument document, out string[] lines);

            Run(session, "BCONSTRUCTION", new[] { lines[2] }, Enter, Enter);
            SaveAndClose(session);

            string insert = All<DxfBlockReference>(document.ModelSpace)[0].Handle;
            List<DisplayItem2> drawn = Drawn(document, document.ModelSpace, insert);
            Assert.NotEmpty(drawn);
            Assert.Equal(100.0, drawn.Max(i => i.Bounds.MaxX), 6);
            Assert.Equal(0.0, drawn.Min(i => i.Bounds.MinX), 6);
            AssertReopens(document);
        }

        [Fact]
        public void Revert_GivesTheObjectBackAsItWas_AndUndoTakesEachStepBack()
        {
            CadCommandSession session = Plate(out CadDocument document, out string[] lines);
            Run(session, "BCONSTRUCTION", new[] { lines[2] }, Enter, "Convert");

            Run(session, "BCONSTRUCTION", new[] { lines[2], lines[0] }, Enter, "Revert");

            Assert.Contains("1 objects reverted.", session.History);
            DxfEntity line = Entity(document, lines[2]);
            Assert.Null(line.GetXDataForApplication(Application));
            Assert.True(line.Visible);
            Assert.Null(Assert.Single(Drawn(document, document.BlockEditor.Space, lines[2])).Style.Dashes);

            Run(session, "U");
            Assert.True(IsConstruction(Entity(document, lines[2])));
            Run(session, "U");
            Assert.False(IsConstruction(Entity(document, lines[2])));
            Assert.True(Entity(document, lines[2]).Visible);
        }

        [Fact]
        public void HideAllAndShowAll_SwitchWhatTheEditorDraws_AndChangeNothing()
        {
            CadCommandSession session = Plate(out CadDocument document, out string[] lines);
            Run(session, "BCONSTRUCTION", "Show all");
            Assert.Contains("No construction geometry exists in the block definition", session.History);

            Run(session, "BCONSTRUCTION", new[] { lines[2] }, Enter, "Convert");
            Run(session, "BCONSTRUCTION", "Hide all");
            Assert.Empty(Drawn(document, document.BlockEditor.Space, lines[2]));
            Assert.True(IsConstruction(Entity(document, lines[2])));

            Run(session, "BCONSTRUCTION", "Show all");
            Assert.Single(Drawn(document, document.BlockEditor.Space, lines[2]));
        }

        [Fact]
        public void ConstructionGeometry_IsSelectedMovedAndErasedInTheEditorAsAnyObject()
        {
            CadCommandSession session = Plate(out CadDocument document, out string[] lines);
            Run(session, "BCONSTRUCTION", new[] { lines[2] }, Enter, "Convert");

            Run(session, "MOVE", "ALL", Enter, P(0, 0), P(0, 5));

            var moved = (DxfLine)Entity(document, lines[2]);
            Assert.Equal(30.0, moved.StartPoint.Y, 9);
            Assert.True(IsConstruction(moved));

            Run(session, "ERASE", "ALL", Enter);
            Assert.True(Entity(document, lines[2]) == null || Entity(document, lines[2]).IsErased);
        }

        [Fact]
        public void Bconstruction_IsForTheBlockEditorAlone()
        {
            CadCommandSession session = Plate(out CadDocument document, out _);
            Run(session, "BCLOSE");

            Run(session, "BCONSTRUCTION");

            Assert.Contains("** BCONSTRUCTION command only allowed in Block Editor. **", session.History);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void AnInsertSetToAVisibilityState_KeepsTheConstructionGeometryHidden()
        {
            CadCommandSession session = Plate(out CadDocument document, out string[] lines);
            Run(session, "BPARAMETER", "Linear", P(0, 0), P(100, 0), P(50, -20), Enter);
            Run(session, "BPARAMETER", "Visibility", P(0, 80));
            Run(session, "BCONSTRUCTION", new[] { lines[2] }, Enter, "Convert");
            Run(session, "BVSTATE", "New", "Other", "Show all");
            SaveAndClose(session);

            var insert = All<DxfBlockReference>(document.ModelSpace)[0];
            CadEditResult set = CadDynamicBlocks.SetProperty(document, new[] { insert.Handle }, "Visibility1", "Other");
            Assert.True(set.Succeeded, set.Message);

            insert = All<DxfBlockReference>(document.ModelSpace)[0];
            List<DxfEntity> construction = insert
                .BlockTableRecord.Where(e => !e.IsErased && IsConstruction(e))
                .ToList();
            Assert.False(Assert.Single(construction).Visible);
            Assert.Equal(100.0, Drawn(document, document.ModelSpace, insert.Handle).Max(i => i.Bounds.MaxX), 6);
        }

        [Fact]
        public void TheEditorDrawsConstructionGeometryInEveryVisibilityState_AndBvshowLeavesItHiddenFromInserts()
        {
            CadCommandSession session = Plate(out CadDocument document, out string[] lines);
            Run(session, "BPARAMETER", "Visibility", P(0, 80));
            Run(session, "BCONSTRUCTION", new[] { lines[2] }, Enter, "Convert");
            Run(session, "BVSTATE", "New", "Other", "Hide all");

            Assert.Single(Drawn(document, document.BlockEditor.Space, lines[2]));
            Run(session, "BVSTATE", "Set", "VisibilityState0");
            Run(session, "BVSHOW", new[] { lines[2] }, Enter, "All");

            Assert.False(Entity(document, lines[2]).Visible);
            Assert.Single(Drawn(document, document.BlockEditor.Space, lines[2]));
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void TheMarkAndTheInvisibility_AreKeptInDxfAndDwg(string extension)
        {
            CadCommandSession session = Plate(out CadDocument document, out string[] lines);
            Run(session, "BCONSTRUCTION", new[] { lines[2] }, Enter, "Convert");
            SaveAndClose(session);
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + extension);

            try
            {
                document.Database.Save(path);
                DxfDatabase read = extension == ".dwg" ? DwgReader.Open(path) : DxfDatabase.Open(path);
                DxfEntity[] entities = read.BlockTable["PLATE"].ToArray();
                Assert.Equal(3, entities.Length);
                Assert.False(entities[2].Visible);
                Assert.True(IsConstruction(entities[2]));
                Assert.True(entities[0].Visible);
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static void SaveAndClose(CadCommandSession session)
        {
            Run(session, "BSAVE", "BCLOSE");
            Assert.Null(session.Document.BlockEditor);
        }
    }
}
