using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The rows of Properties AutoCAD 2021 gives that were missing, its values read with <c>dumpallproperties</c> in the
    /// console: the ends and normal of an arc, the axis vectors of an ellipse, the ends of a spline, the units of a block
    /// reference, the modes of an attribute definition and the variables of a leader and a tolerance.
    /// </summary>
    public class PropertiesAcadRowsTests
    {
        private static T Add<T>(CadDocument document, T entity)
            where T : DxfEntity
        {
            document.Database.ModelSpace.AppendEntity(entity);
            return entity;
        }

        private static CadPropertyRow Row(CadDocument document, DxfEntity entity, string label) =>
            CadProperties
                .Describe(document, null, new[] { entity.Handle })
                .Groups.SelectMany(g => g.Rows)
                .Single(r => r.Label == label);

        private static void Shows(CadDocument document, DxfEntity entity, params (string Label, string Value)[] rows)
        {
            foreach ((string label, string value) in rows)
            {
                Assert.Equal(label + " = " + value, label + " = " + Row(document, entity, label).Value);
            }
        }

        private static void Set(CadDocument document, DxfEntity entity, string label, string value)
        {
            CadEditResult result = CadPropertyEditor.Set(document, new[] { entity.Handle }, label, value);
            Assert.True(result.Succeeded, label + ": " + result.Message);
        }

        [Fact]
        public void An_arc_shows_its_ends_and_its_normal_read_only()
        {
            CadDocument document = Blank();
            var arc = Add(
                document,
                new DxfArc
                {
                    Center = new GeoPoint3(140, 0, 0),
                    Radius = 10,
                    StartAngle = System.Math.PI / 6,
                    EndAngle = 2 * System.Math.PI / 3,
                }
            );

            Shows(
                document,
                arc,
                ("Start X", "148.6603"),
                ("Start Y", "5.0000"),
                ("End X", "135.0000"),
                ("End Y", "8.6603"),
                ("Normal X", "0.0000"),
                ("Normal Z", "1.0000")
            );
            Assert.True(Row(document, arc, "Start X").IsReadOnly);
            Assert.True(Row(document, arc, "Normal Z").IsReadOnly);
        }

        [Fact]
        public void A_circle_shows_its_normal()
        {
            CadDocument document = Blank();
            var circle = Add(document, new DxfCircle { Center = new GeoPoint3(1, 2, 0), Radius = 10 });

            Shows(document, circle, ("Normal X", "0.0000"), ("Normal Y", "0.0000"), ("Normal Z", "1.0000"));
        }

        [Fact]
        public void An_ellipse_shows_its_axis_vectors_and_a_whole_one_ends_at_360()
        {
            CadDocument document = Blank();
            var ellipse = new DxfEllipse();
            ellipse.Set(
                new GeoPoint3(200, 0, 0),
                new GeoVector3(0, 0, 1),
                new GeoVector3(15, 5, 0),
                0.5,
                0.0,
                2 * System.Math.PI
            );
            Add(document, ellipse);

            Shows(
                document,
                ellipse,
                ("Major axis vector X", "15.0000"),
                ("Major axis vector Y", "5.0000"),
                ("Minor axis vector X", "-2.5000"),
                ("Minor axis vector Y", "7.5000"),
                ("Start angle", "0"),
                ("End angle", "360")
            );
        }

        [Fact]
        public void A_spline_shows_its_ends_and_whether_it_is_planar_and_periodic()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SPLINE", P(230, 0), P(240, 10), P(250, 0), P(260, 10), "", "", "");
            DxfSpline spline = All<DxfSpline>(document.ModelSpace).Single();

            Shows(
                document,
                spline,
                ("Start X", "230.0000"),
                ("Start Y", "0.0000"),
                ("End X", "260.0000"),
                ("End Y", "10.0000"),
                ("Planar", "Yes"),
                ("Periodic", "No")
            );
        }

        [Fact]
        public void A_block_reference_shows_the_units_of_its_block()
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "B1" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            var insert = Add(document, new DxfBlockReference(new GeoPoint3(200, 50, 0), block));

            Shows(document, insert, ("Block Unit", "Unitless"), ("Unit factor", "1.0000"));
            Assert.True(Row(document, insert, "Unit factor").IsReadOnly);
        }

        [Fact]
        public void An_attribute_definition_shows_its_modes_and_takes_them()
        {
            CadDocument document = Blank();
            var definition = Add(document, new DxfAttributeDefinition { Tag = "TAG1", Height = 3.5 });

            Shows(
                document,
                definition,
                ("Verify", "No"),
                ("Preset", "No"),
                ("Lock position", "No"),
                ("Multiple lines", "No")
            );
            Set(document, definition, "Verify", "Yes");
            Set(document, definition, "Preset", "Yes");
            Set(document, definition, "Lock position", "Yes");

            Assert.True(definition.Verifiable);
            Assert.True(definition.Preset);
            Assert.True(definition.LockPositionInBlock);
        }

        [Fact]
        public void A_leader_shows_the_variables_of_its_dimension_style_and_takes_them()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LEADER", P(0, 160), P(10, 170), "", "Note", "");
            DxfLeader leader = All<DxfLeader>(document.ModelSpace).Single();

            Shows(document, leader, ("Dim line color", "ByBlock"), ("Dim line lineweight", "ByBlock"));
            Set(document, leader, "Dim line color", "Red");
            Set(document, leader, "Dim line lineweight", "0.50 mm");
            Set(document, leader, "Dim scale overall", "2");
            Set(document, leader, "Text offset", "0.5");
            Set(document, leader, "Text pos vert", "Above");

            Shows(
                document,
                leader,
                ("Dim line color", "Red"),
                ("Dim line lineweight", "0.50 mm"),
                ("Dim scale overall", "2.0000"),
                ("Text offset", "0.5000"),
                ("Text pos vert", "Above")
            );
        }

        [Fact]
        public void A_tolerance_shows_its_overall_scale_and_takes_it()
        {
            CadDocument document = Blank();
            var frame = Add(
                document,
                new DxfTolerance { Location = new GeoPoint3(80, 160, 0), Text = "{\\Fgdt;j}%%v0.5" }
            );

            Set(document, frame, "Dim scale overall", "2");

            Shows(document, frame, ("Dim scale overall", "2.0000"));
        }
    }
}
