using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// REFEDIT of a reference of a dynamic block whose values were changed, so that it places a *U block: the dynamic block is
    /// edited, and the *U blocks are worked out anew from it at the values the references keep.
    /// </summary>
    public class ChangedDynamicBlockRefEditTests
    {
        private static double WidestOf(CadDocument document, string insert) =>
            Entity<DxfBlockReference>(document, insert).BlockTableRecord.OfType<DxfLine>().Max(l => l.EndPoint.X);

        private static CadDocument Door(out CadCommandSession session, out string insert)
        {
            DxfDatabase database = DynamicBlockDrawings.Door(out insert);
            CadDocument document = CadDocument.From(database, "door.dxf");
            session = Session(document);
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { insert }, "Width", "1000").Succeeded);
            Assert.True(Entity<DxfBlockReference>(document, insert).BlockTableRecord.IsAnonymous);
            return document;
        }

        [Fact]
        public void TheDynamicBlockIsEdited_AndItsReferencesKeepTheirValues()
        {
            CadDocument document = Door(out CadCommandSession session, out string insert);
            DxfBlockTableRecord door = document.Database.BlockTable["DOOR"];
            string[] handles = door.Select(e => e.Handle).ToArray();

            CadEditResult opened = document.OpenRefEdit(new[] { insert }, null);
            Assert.True(opened.Succeeded, opened.Message);
            Assert.Equal("DOOR", document.RefEdit.Name);
            Run(session, "CIRCLE", P(100, 100), "20");
            Assert.True(document.CloseRefEdit(save: true).Succeeded);
            Run(session, "U");
            Assert.Empty(document.Database.BlockTable["DOOR"].OfType<DxfCircle>());
            Assert.Equal(1000.0, WidestOf(document, insert), 6);
            Run(session, "REDO");

            door = document.Database.BlockTable["DOOR"];
            Assert.Single(door.OfType<DxfCircle>());

            // The actions of the block name its objects by handle: the objects written back keep theirs.
            Assert.Equal(handles, door.Where(e => !(e is DxfCircle)).Select(e => e.Handle));

            DxfBlockReference reference = Entity<DxfBlockReference>(document, insert);
            Assert.True(reference.BlockTableRecord.IsAnonymous);
            Assert.Single(reference.BlockTableRecord.OfType<DxfCircle>());
            Assert.Equal(1000.0, WidestOf(document, insert), 6);
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { insert }, "Width", "1200").Succeeded);
            Assert.Equal(1200.0, WidestOf(document, insert), 6);
            AssertReopens(document);
        }

        [Fact]
        public void AnObjectPickedInTheReference_IsTheOneOfTheDefinition_AndDiscardingKeepsTheValues()
        {
            CadDocument document = Door(out CadCommandSession session, out string insert);
            DxfBlockTableRecord drawn = Entity<DxfBlockReference>(document, insert).BlockTableRecord;
            DxfLine wide = drawn.OfType<DxfLine>().OrderByDescending(l => l.StartPoint.X + l.EndPoint.X).First();
            var middle = new GeoPoint2(
                (wide.StartPoint.X + wide.EndPoint.X) / 2,
                (wide.StartPoint.Y + wide.EndPoint.Y) / 2
            );

            string found = document.FindRefEditObject(new[] { insert }, middle, 2.0);
            Assert.Contains(found, document.Database.BlockTable["DOOR"].Select(e => e.Handle));
            Assert.True(document.OpenRefEdit(new[] { insert }, new[] { found }).Succeeded);
            Assert.True(document.CloseRefEdit(save: false).Succeeded);
            Assert.Equal(1000.0, WidestOf(document, insert), 6);
        }
    }
}
