using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the library changed of dynamic blocks, seen through the app: a MINSERT of one is no dynamic block reference, a
    /// value is set on a mirrored INSERT and not on one scaled unlike along its axes, and an anonymous block nothing places is
    /// left out of a saved DWG while the drawing goes on and undoes.
    /// </summary>
    public class DynamicBlockG2Tests
    {
        private static CadDocument Plate(out string insert) =>
            CadDocument.From(PlateTableDrawing.Plate(out insert), "plate.dxf");

        private static DxfBlockReference Reference(CadDocument document, string handle) =>
            (DxfBlockReference)document.FindEntity(handle);

        [Fact]
        public void AMinsertOfADynamicBlockIsNoDynamicBlockReference()
        {
            // AutoCAD 2021: IsDynamicBlock is false for it, it has no properties and no grips of its parameters.
            CadDocument document = Plate(out string insert);
            string name = CadDynamicBlocks.NameOf(Reference(document, insert));
            CadCommandSession session = Session(document);
            Run(session, "MINSERT", name, P(2000, 0), "1", "1", "0", "1", "2", "500");
            DxfMInsertBlock array = Assert.Single(All<DxfMInsertBlock>(document.ModelSpace));

            Assert.NotEmpty(CadDynamicBlocks.PropertiesOf(Reference(document, insert)));
            Assert.Empty(CadDynamicBlocks.PropertiesOf(array));
            Assert.DoesNotContain(CadGrips.Of(array), g => g.Custom != null);
            CadSelectionInfo info = CadProperties.Describe(document, document.ModelSpace, new[] { array.Handle });
            Assert.DoesNotContain(info.Groups, g => g.Title == "Custom");

            Run(session, "LIST", new[] { array.Handle }, Enter);
            Assert.Contains(session.History, line => line.Contains(name));
        }

        [Fact]
        public void APropertyOfAMirroredInsertIsSetAndSaved()
        {
            CadDocument document = Scaled(out string insert, -1, 1);
            object was = Value(document, insert);

            CadEditResult result = CadDynamicBlocks.SetProperty(document, new[] { insert }, "Block Table1", "1");

            Assert.True(result.Succeeded, result.ToString());
            Assert.NotEqual(Convert.ToInt32(was), Convert.ToInt32(Value(document, insert)));
            Assert.Equal(-1.0, Reference(document, insert).ScaleFactors.X, 9);
            AssertReopens(document);
        }

        [Fact]
        public void AnUnevenlyScaledInsertOffersNoProperty()
        {
            // AutoCAD 2021: IsDynamicBlock is false for an INSERT scaled 2 along x and 3 along y, its properties list no
            // Block Table1 and setpropertyvalue of it fails.
            CadDocument document = Scaled(out string insert, 2, 3);

            Assert.Empty(CadDynamicBlocks.PropertiesOf(Reference(document, insert)));
            Assert.False(CadDynamicBlocks.SetProperty(document, new[] { insert }, "Block Table1", "1").Succeeded);
        }

        private static CadDocument Scaled(out string insert, double x, double y)
        {
            CadDocument document = Plate(out insert);
            string handle = insert;
            document.ApplyEdit(
                "SCALE",
                new[] { new CadEditRecord(CadEditRecordKind.Transformed, handle, "Scale", null, null) },
                s => Reference(s.Document, handle).ScaleFactors = new GeoVector3(x, y, 1)
            );
            return document;
        }

        private static object Value(CadDocument document, string insert) =>
            CadDynamicBlocks
                .PropertiesOf(Reference(document, insert))
                .First(p => p.PropertyName == "Block Table1")
                .Value;

        [Fact]
        public void TheDrawingSavedWithAnUnplacedAnonymousBlockIsUndoneAndSavedOn()
        {
            CadDocument document = Plate(out string insert);
            object was = Value(document, insert);
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { insert }, "Block Table1", "1").Succeeded);
            CadCommandSession session = Session(document);
            Run(session, "UNDO", "1");
            string folder = TestRun.Folder("g2-unplaced");
            string path = Path.Combine(folder, "plate.dwg");
            document.SaveAs(path, "AC1032", null);

            // The drawing goes on: the blocks the DWG left out are still here for REDO.
            Run(session, "REDO");
            Assert.NotEqual(Convert.ToInt32(was), Convert.ToInt32(Value(document, insert)));
            document.SaveAs(path, "AC1032", null);
            CadDocument back = CadDocument.Open(path);
            DxfBlockReference read = Assert.Single(All<DxfBlockReference>(back.ModelSpace));
            Assert.Equal(
                Convert.ToInt32(Value(document, insert)),
                Convert.ToInt32(CadDynamicBlocks.PropertiesOf(read).First(p => p.PropertyName == "Block Table1").Value)
            );
            Assert.Equal(
                DwgReader.Open(path).BlockTable.Count(b => b.IsAnonymous && b.Name.StartsWith("*U")),
                back.Database.BlockTable.Count(b => b.IsAnonymous && b.Name.StartsWith("*U"))
            );
        }
    }
}
