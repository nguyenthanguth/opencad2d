using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Several hot grips of a block reference with attributes (fix3-fb3a, CMD-23): the grips of two attributes dragged together
    /// move those two attributes and leave the reference where it is, as each moves alone; with the insertion grip hot too the
    /// whole reference moves, its attributes with it. It was the whole reference for any two of them.
    /// </summary>
    public sealed class GripAttributeMultiDragTests
    {
        /// <summary>A reference of a block of one line at (100, 200), with attributes TAG1 at (110, 210) and TAG2 at (110, 190).</summary>
        private static CadDocument Reference(out DxfBlockReference insert)
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "BLK" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0)));
            insert = new DxfBlockReference(new GeoPoint3(100, 200, 0), block);
            database.ModelSpace.AppendEntity(insert);
            insert.AttributeCollection.AppendAttribute(
                new DxfAttributeReference(new GeoPoint3(110, 210, 0), "V1", "TAG1", null)
            );
            insert.AttributeCollection.AppendAttribute(
                new DxfAttributeReference(new GeoPoint3(110, 190, 0), "V2", "TAG2", null)
            );
            return CadDocument.From(database, "attributes.dxf");
        }

        private static CadCommandSession Dragged(
            CadDocument document,
            DxfBlockReference insert,
            Func<CadGrip, bool> wanted,
            GeoPoint2 to
        )
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            KeyValuePair<string, int>[] hot = CadGrips
                .Shown(document, insert)
                .Where(wanted)
                .Select(g => new KeyValuePair<string, int>(insert.Handle, g.Index))
                .ToArray();
            Assert.True(session.StartGripEdit(hot));
            Run(session, to);
            return session;
        }

        [Fact]
        public void TwoAttributeGripsDraggedTogether_MoveTheTwoAttributesAndNotTheReference()
        {
            CadDocument document = Reference(out DxfBlockReference insert);

            // The grip of TAG1 (110, 210) goes to (150, 250): the offset is (40, 40) for each hot grip.
            Dragged(document, insert, g => g.Role == CadGripRole.BlockAttribute, P(150, 250));

            DxfBlockReference after = Entity<DxfBlockReference>(document, insert.Handle);
            Near(new GeoPoint3(100, 200, 0), after.Position);
            Near(new GeoPoint3(150, 250, 0), after.AttributeCollection.First(a => a.Tag == "TAG1").Position);
            Near(new GeoPoint3(150, 230, 0), after.AttributeCollection.First(a => a.Tag == "TAG2").Position);
            Assert.True(document.Undo());
            Near(
                new GeoPoint3(110, 210, 0),
                Entity<DxfBlockReference>(document, insert.Handle)
                    .AttributeCollection.First(a => a.Tag == "TAG1")
                    .Position
            );
        }

        [Fact]
        public void TheInsertionGripHotWithAnAttributeGrip_MovesTheWholeReferenceWithItsAttributes()
        {
            CadDocument document = Reference(out DxfBlockReference insert);

            Dragged(
                document,
                insert,
                g => g.Role == CadGripRole.None || g.Role == CadGripRole.BlockAttribute && g.Point.Y > 200,
                P(140, 240)
            );

            DxfBlockReference after = Entity<DxfBlockReference>(document, insert.Handle);
            Near(new GeoPoint3(140, 240, 0), after.Position);
            Near(new GeoPoint3(150, 250, 0), after.AttributeCollection.First(a => a.Tag == "TAG1").Position);
            Near(new GeoPoint3(150, 230, 0), after.AttributeCollection.First(a => a.Tag == "TAG2").Position);
        }
    }
}
