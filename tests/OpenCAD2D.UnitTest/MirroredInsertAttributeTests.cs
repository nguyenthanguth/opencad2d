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
    /// The words of an attribute stay readable in an INSERT with a negative factor, as AutoCAD 2021's -INSERT and ATTSYNC make
    /// them: on the normal +Z, centred on the mirrored point. GeometryHelper 15.0.0 before its release gave them the normal
    /// -Z and stood centred ones a length of the words aside.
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
        public void ACentredAttribute_IsReadableAndStandsOnItsMirroredPoint(string x, string y, double atX, double atY)
        {
            double before = Inserted(Session(Drawing()), "1", "1").Position.X - 104;
            Assert.True(before < -1, "the words are measured: " + before);
            CadCommandSession session = Session(Drawing());

            Check(Inserted(session, x, y));
            Run(session, "ATTSYNC", "N", "TAG");
            Check(Attribute(session));

            void Check(DxfAttributeReference attribute)
            {
                Assert.Equal(1.0, attribute.Normal.Z, 9);
                Assert.Equal(0.0, attribute.Rotation, 9);
                Assert.Equal(atX, attribute.AlignmentPoint.X, 6);
                Assert.Equal(atY, attribute.AlignmentPoint.Y, 6);
                Assert.Equal(before, attribute.Position.X - atX, 6);
                Assert.Equal(atY, attribute.Position.Y, 6);
            }
        }
    }
}
