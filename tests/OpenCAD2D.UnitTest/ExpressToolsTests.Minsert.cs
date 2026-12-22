using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    public partial class ExpressToolsTests
    {
        // 2 columns 30 apart by 3 rows 40 apart.
        private static DxfMInsertBlock Array2By3(DxfBlockTableRecord block, GeoVector3 normal)
        {
            var array = new DxfMInsertBlock(new GeoPoint3(0, 0, 0), block, 2, 3, 30, 40) { Normal = normal };
            array.Position = new GeoPoint3(0, 0, 0);
            return array;
        }

        private static string Box(DxfEntity entity)
        {
            GeoAabb3 box = entity.GeometricExtents;
            return FormattableString.Invariant(
                $"{Math.Round(box.Min.X, 6)},{Math.Round(box.Min.Y, 6)} {Math.Round(box.Max.X, 6)},{Math.Round(box.Max.Y, 6)}"
            );
        }

        // Tilted by (0, 0.6, 0.8) the rows are seen 32 apart, which the MINSERT's own row spacing of 40 does not say.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Flatten_LeavesATiltedMinsert(bool nested)
        {
            CadDocument document = Blank();
            DxfBlockTableRecord cell = Block(document, "M", Line(0, 0, 10, 0));
            DxfMInsertBlock array = Array2By3(cell, new GeoVector3(0, 0.6, 0.8));
            DxfEntity selected = array;

            if (nested)
            {
                DxfBlockTableRecord holder = Block(document, "H", array);
                selected = new DxfBlockReference(new GeoPoint3(0, 0, 0), holder);
            }

            Add(document, selected);
            string before = document.Database.ToText();
            CadCommandSession session = Session(document);

            Run(session, "FLATTEN", new[] { selected.Handle }, Enter, Enter);

            Assert.Contains("1 object(s) could not be flattened.", session.History);
            Assert.Equal(before, document.Database.ToText());
        }

        [Theory]
        [InlineData(1.0)]
        [InlineData(-1.0)]
        public void Flatten_FlattensAMinsertAlongZ_SeenAsBefore(double z)
        {
            CadDocument document = Blank();
            DxfBlockTableRecord cell = Block(document, "M", Line(0, 0, 10, 2));
            DxfMInsertBlock array = Array2By3(cell, new GeoVector3(0, 0, z));
            array.Rotation = 0.3;
            array.Position = new GeoPoint3(100, 50, 7);
            Add(document, array);
            string seen = Box(array);
            CadCommandSession session = Session(document);

            Run(session, "FLATTEN", new[] { array.Handle }, Enter, Enter);

            Assert.Equal(0.0, array.Position.Z, 9);
            Assert.Equal(1.0, array.Normal.Z, 9);
            Assert.Equal(seen, Box(array));
            Assert.DoesNotContain(session.History, h => h.Contains("could not"));
        }

        // What the guide says is left and counted.
        [Theory]
        [InlineData("text")]
        [InlineData("solid")]
        [InlineData("face")]
        public void Flatten_LeavesAndCounts(string kind)
        {
            CadDocument document = Blank();
            DxfEntity entity;

            if (kind == "text")
            {
                DxfDBText behind = Text("Hello", 10, 20);
                behind.Normal = new GeoVector3(0, 0, -1);
                entity = behind;
            }
            else if (kind == "solid")
            {
                var solid = new DxfSolid(
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 0, 0),
                    new GeoPoint3(0, 10, 0),
                    new GeoPoint3(10, 10, 0)
                );
                solid.TransformBy(GeoTransform3.RotationAxis(GeoPoint3.Origin, new GeoVector3(1, 0, 0), Math.PI / 2.0));
                entity = solid;
            }
            else
            {
                entity = new DxfFace(
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 0, 0),
                    new GeoPoint3(10, 0, 10),
                    new GeoPoint3(0, 0, 10),
                    true,
                    true,
                    true,
                    true
                );
            }

            Add(document, entity);
            string before = document.Database.ToText();
            CadCommandSession session = Session(document);

            Run(session, "FLATTEN", new[] { entity.Handle }, Enter, Enter);

            Assert.True(
                session.History.Contains("1 object(s) could not be flattened.") && before == document.Database.ToText(),
                string.Join("|", session.History) + " / changed " + (before != document.Database.ToText())
            );
        }
    }
}
