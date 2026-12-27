using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An INSERT with a negative factor mirrors the words of its attributes, as AutoCAD 2021's -INSERT and ATTSYNC commands
    /// make them (accoreconsole): on the normal -Z, centred on the mirrored point, which is not how its
    /// <c>SetAttributeFromBlock</c> fills one.
    /// </summary>
    public class MirroredInsertAttributeTests
    {
        private static readonly string Fonts = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fonts");

        private static CadDocument Drawing()
        {
            var database = new DxfDatabase("AC1032") { FontSearchPath = Fonts };
            database.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            var block = new DxfBlockTableRecord { Name = "TAG", Units = DxfUnits.Millimeters };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            var definition = new DxfAttributeDefinition(new GeoPoint3(4, 11, 0), "WMI", "T", "p", null)
            {
                Height = 2.5,
            };
            block.AppendEntity(definition);
            definition.Justify = DxfAttachmentPoint.BaseCenter;
            definition.AlignmentPoint = new GeoPoint3(4, 11, 0);
            database.SetHeader("$INSUNITS", new DxfTypedValue(70, "4"));
            return CadDocument.From(database, "mirrored.dxf");
        }

        private static DxfAttributeReference Inserted(CadCommandSession session, string x, string y)
        {
            Run(session, "-INSERT", "TAG", P(100, 0), x, y, "0", "WMI");
            return Attribute(session);
        }

        private static DxfAttributeReference Attribute(CadCommandSession session) =>
            session
                .Document.Database.ModelSpace.OfType<DxfBlockReference>()
                .Single(i => !i.IsErased)
                .AttributeCollection.Single(a => !a.IsErased);

        [Theory]
        [InlineData("-1", "1", 96, 11)]
        [InlineData("1", "-1", 104, -11)]
        public void ACentredAttribute_IsMirroredAndStandsOnItsMirroredPoint(string x, string y, double atX, double atY)
        {
            double before = Inserted(Session(Drawing()), "1", "1").Position.X - 104;
            Assert.True(before < -1, "the words are measured: " + before);
            CadCommandSession session = Session(Drawing());

            Check(Inserted(session, x, y));
            Run(session, "ATTSYNC", "N", "TAG");
            Check(Attribute(session));

            void Check(DxfAttributeReference attribute)
            {
                // Seen from below: x of the words' own plane runs towards -x, so the points are written with x turned.
                Assert.Equal(-1.0, attribute.Normal.Z, 9);
                Assert.Equal(y == "1" ? 0.0 : Math.PI, attribute.Rotation, 9);
                Assert.Equal(atX, attribute.AlignmentPoint.X, 6);
                Assert.Equal(atY, attribute.AlignmentPoint.Y, 6);
                // Centred: the words start half their length before the point, along the way they run.
                Assert.Equal(-before, Math.Abs(attribute.Position.X - atX), 6);
                Assert.Equal(atY, attribute.Position.Y, 6);
            }
        }
    }
}
