using System;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.GraphicsInterface;
using Xunit;
using Line = OpenCAD2D.DatabaseServices.Line;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>What a tool puts on the screen alone: vectors as grdraw's and the highlight of entities.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ScreenGraphicsTests : Drawings
    {
        private EditorInput.Editor Editor() => new ApplicationServices.Document(Session).Editor;

        [Fact]
        public void DrawVectorIsInTheCurrentUcs_AndGoneAtARegen()
        {
            EditorInput.Editor editor = Editor();
            editor.CurrentUserCoordinateSystem = Matrix3d.Displacement(new Vector3d(100, 0, 0));
            byte[] before = State();
            editor.DrawVector(Point3d.Origin, new Point3d(0, 5, 0), 1, true);

            CadTemporaryVector vector = Assert.Single(Session.TemporaryVectors);
            Assert.Equal((100.0, 0.0, 100.0, 5.0), (vector.From.X, vector.From.Y, vector.To.X, vector.To.Y));
            Assert.Equal((1, true), (vector.Colour, vector.Highlight));
            Assert.Equal(before, State());

            editor.Regen();
            Assert.Empty(Session.TemporaryVectors);
        }

        [Fact]
        public void DrawVectorsReadsAListAsGrvecsDoes()
        {
            var list = new ResultBuffer(
                new TypedValue((int)Runtime.LispDataType.Int16, (short)-3),
                new TypedValue((int)Runtime.LispDataType.Point2d, new Point2d(0, 0)),
                new TypedValue((int)Runtime.LispDataType.Point2d, new Point2d(1, 0)),
                new TypedValue((int)Runtime.LispDataType.Point3d, new Point3d(2, 0, 0)),
                new TypedValue((int)Runtime.LispDataType.Point3d, new Point3d(3, 0, 0))
            );

            Editor().DrawVectors(list, Matrix3d.Displacement(new Vector3d(0, 10, 0)));

            Assert.Equal(
                new[] { (0.0, 10.0, 3, true), (2.0, 10.0, 3, true) },
                Session.TemporaryVectors.Select(v => (v.From.X, v.From.Y, v.Colour, v.Highlight))
            );
            Assert.Throws<Runtime.Exception>(() =>
                Editor()
                    .DrawVectors(
                        new ResultBuffer(new TypedValue((int)Runtime.LispDataType.Point2d, new Point2d(0, 0))),
                        Matrix3d.Identity
                    )
            );
        }

        [Fact]
        public void HighlightIsOfTheScreenAlone_UntilUnhighlightOrRegen()
        {
            ObjectId first = Append(Db, NewLine(0));
            ObjectId second = Append(Db, NewLine(1));
            byte[] before = State();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var one = (Entity)tr.GetObject(first, OpenMode.ForRead);
                var two = (Entity)tr.GetObject(second, OpenMode.ForRead);
                one.Highlight();
                two.Highlight();
                Assert.Equal(2, Session.Highlighted.Count);
                one.Unhighlight();
                Assert.Equal(second.Handle.ToString(), Assert.Single(Session.Highlighted));
                tr.Commit();
            }

            Assert.Equal(before, State());
            Editor().Regen();
            Assert.Empty(Session.Highlighted);
            new Line(Point3d.Origin, new Point3d(1, 1, 0)).Highlight();
            Assert.Empty(Session.Highlighted);
        }

        private sealed class ByView : EditorInput.DrawJig
        {
            public int Views { get; private set; }

            protected override EditorInput.SamplerStatus Sampler(EditorInput.JigPrompts prompts) =>
                EditorInput.SamplerStatus.OK;

            protected override bool WorldDraw(WorldDraw draw) => false;

            protected override void ViewportDraw(ViewportDraw draw)
            {
                Views++;
                draw.Geometry.WorldLine(Point3d.Origin, new Point3d(1, 1, 0));
            }
        }

        [Fact]
        public void AJigWhoseWorldDrawGivesFalseIsAskedToDrawByTheView()
        {
            var jig = new ByView();
            var picture = new ShapePicture(Document.Database);

            jig.Show(picture, new ShapeContext(picture, Db, false, false));

            Assert.Equal(1, jig.Views);
            Assert.Single(picture.Parts);
        }
    }
}
