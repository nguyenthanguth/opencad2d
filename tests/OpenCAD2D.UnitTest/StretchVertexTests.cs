using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// STRETCH of what has vertices of its own in the world: 3D polylines, 3D faces and meshes, measured in AutoCAD 2021
    /// (accoreconsole, 2026-12-27): a window moves the vertices inside it, of a spline-fitted polyline those of its frame,
    /// which is fitted again.
    /// </summary>
    public class StretchVertexTests
    {
        private static GeoPoint3 X(double x, double y, double z) => new GeoPoint3(x, y, z);

        private static (CadDocument, CadCommandSession, string) With(DxfEntity entity)
        {
            CadDocument document = Blank();
            document.Database.ModelSpace.AppendEntity(entity);
            return (document, Session(document), entity.Handle);
        }

        private static void Stretch(CadCommandSession s, double x0, double y0, double x1, double y1) =>
            Run(s, "STRETCH", "C", P(x0, y0), P(x1, y1), Enter, P(0, 0), P(5, 7));

        private static List<GeoPoint3> Points(CadDocument document, string handle) =>
            ((DxfPolyline3d)document.FindEntity(handle)).Select(v => v.Position).ToList();

        private static void Same(IReadOnlyList<GeoPoint3> expected, IReadOnlyList<GeoPoint3> actual)
        {
            Assert.Equal(expected.Count, actual.Count);

            for (int i = 0; i < expected.Count; i++)
            {
                Near(expected[i], actual[i], 1E-3);
            }
        }

        private static DxfPolyline3d Path(bool closed, params GeoPoint3[] points) =>
            new DxfPolyline3d(DxfPoly3dType.SimplePoly, points, closed);

        [Fact]
        public void A_window_about_one_vertex_of_a_3d_polyline_moves_that_vertex_alone()
        {
            var (document, s, handle) = With(Path(false, X(0, 0, 0), X(100, 0, 20), X(100, 100, 40), X(150, 100, 0)));

            Stretch(s, 90, -10, 110, 10);

            Same(new[] { X(0, 0, 0), X(105, 7, 20), X(100, 100, 40), X(150, 100, 0) }, Points(document, handle));
            Run(s, "U");
            Same(new[] { X(0, 0, 0), X(100, 0, 20), X(100, 100, 40), X(150, 100, 0) }, Points(document, handle));
            Run(s, "REDO");
            Near(X(105, 7, 20), Points(document, handle)[1], 1E-6);
            AssertReopens(document);
        }

        [Fact]
        public void A_window_across_a_leg_of_a_3d_polyline_and_no_vertex_moves_nothing()
        {
            var (document, s, handle) = With(Path(false, X(0, 0, 0), X(100, 0, 20), X(100, 100, 40)));

            Stretch(s, 40, -10, 60, 10);

            Same(new[] { X(0, 0, 0), X(100, 0, 20), X(100, 100, 40) }, Points(document, handle));
        }

        [Fact]
        public void A_spline_fitted_3d_polyline_moves_the_frame_vertex_and_is_fitted_again()
        {
            DxfPolyline3d fitted = Path(false, X(0, 0, 0), X(50, 50, 10), X(100, 0, 20), X(150, 50, 30));
            var (document, s, handle) = With(fitted);
            Run(s, "SETVAR", "SPLINESEGS", "4");
            fitted.ConvertToPolyType(DxfPoly3dType.CubicSplinePoly);

            Stretch(s, 30, 0, 70, 60);

            List<DxfPolylineVertex3d> after = ((DxfPolyline3d)document.FindEntity(handle)).ToList();
            Same(
                new[] { X(0, 0, 0), X(55, 57, 10), X(100, 0, 20), X(150, 50, 30) },
                after.Where(v => v.VertexType == DxfVertex3dType.ControlVertex).Select(v => v.Position).ToList()
            );
            Same(
                new[]
                {
                    X(0, 0, 0),
                    X(39.609, 24.828, 7.5),
                    X(76.875, 27.625, 15),
                    X(113.203, 29.109, 22.5),
                    X(150, 50, 30),
                },
                after.Where(v => v.VertexType == DxfVertex3dType.FitVertex).Select(v => v.Position).ToList()
            );
            AssertReopens(document);
        }

        [Fact]
        public void The_preview_of_a_3d_polyline_shows_the_vertex_moved()
        {
            var (_, s, _) = With(Path(false, X(0, 0, 0), X(100, 0, 0), X(200, 0, 0)));

            Run(s, "STRETCH", "C", P(90, -10), P(110, 10), Enter, P(0, 0));

            string shown = string.Join(" ", PreviewTests.Shapes(s.Prompt.Preview.Items(P(5, 7))));
            Assert.Contains("105.000000 7.000000", shown);
        }

        private static DxfFace Face(params GeoPoint3[] corners)
        {
            var face = new DxfFace();

            for (short i = 0; i < 4; i++)
            {
                face.SetVertexAt(i, corners[i]);
            }

            return face;
        }

        [Fact]
        public void A_window_about_a_corner_of_a_3d_face_moves_it_and_a_triangles_two_go_together()
        {
            var face = Face(X(0, 0, 0), X(100, 0, 10), X(100, 100, 20), X(0, 100, 30));
            var (document, s, handle) = With(face);
            var triangle = Face(X(0, 200, 0), X(100, 200, 10), X(100, 300, 20), X(100, 300, 20));
            document.Database.ModelSpace.AppendEntity(triangle);

            Stretch(s, 90, 90, 110, 110);

            var after = (DxfFace)document.FindEntity(handle);
            Near(X(105, 107, 20), after.GetVertexAt(2), 1E-9);
            Near(X(0, 100, 30), after.GetVertexAt(3), 1E-9);
            Near(X(0, 0, 0), after.GetVertexAt(0), 1E-9);

            Stretch(s, 90, 290, 110, 310);

            var moved = (DxfFace)document.FindEntity(triangle.Handle);
            Near(X(105, 307, 20), moved.GetVertexAt(2), 1E-9);
            Near(X(105, 307, 20), moved.GetVertexAt(3), 1E-9);
            AssertReopens(document);
        }

        private static DxfPolygonMesh Grid()
        {
            var points = new List<GeoPoint3>();

            for (int i = 0; i < 3; i++)
            {
                for (int j = 0; j < 3; j++)
                {
                    points.Add(X(i * 50, j * 50, i == 1 && j == 1 ? 20 : 0));
                }
            }

            return new DxfPolygonMesh(DxfPolyMeshType.SimpleMesh, 3, 3, points, false, false);
        }

        [Fact]
        public void A_window_about_one_point_of_a_3d_mesh_moves_that_point()
        {
            var (document, s, handle) = With(Grid());

            Stretch(s, 40, 40, 60, 60);

            List<GeoPoint3> after = ((DxfPolygonMesh)document.FindEntity(handle)).Select(v => v.Position).ToList();
            Near(X(55, 57, 20), after[4], 1E-9);
            Near(X(50, 0, 0), after[3], 1E-9);
            Assert.Equal(9, after.Count);
            Run(s, "U");
            Near(X(50, 50, 20), ((DxfPolygonMesh)document.FindEntity(handle)).ElementAt(4).Position, 1E-9);
            Run(s, "REDO");
            AssertReopens(document);
        }

        [Fact]
        public void A_smoothed_mesh_is_not_stretched_and_moves_only_whole()
        {
            DxfPolygonMesh grid = Grid();
            var (document, s, handle) = With(grid);
            grid.ConvertToPolyMeshType(DxfPolyMeshType.QuadSurfaceMesh);
            List<GeoPoint3> before = grid.Select(v => v.Position).ToList();

            Stretch(s, -5, -5, 60, 60);

            Same(before, ((DxfPolygonMesh)document.FindEntity(handle)).Select(v => v.Position).ToList());

            Stretch(s, -10, -10, 110, 110);

            Near(
                new GeoPoint3(before[0].X + 5, before[0].Y + 7, before[0].Z),
                ((DxfPolygonMesh)document.FindEntity(handle)).First().Position,
                1E-9
            );
        }

        [Fact]
        public void A_window_about_one_point_of_a_polyface_mesh_moves_that_point()
        {
            var mesh = new DxfPolyFaceMesh();
            CadDocument document = Blank();
            document.Database.ModelSpace.AppendEntity(mesh);

            foreach (GeoPoint3 at in new[] { X(0, 0, 0), X(100, 0, 0), X(100, 100, 20), X(0, 100, 0) })
            {
                mesh.AppendVertex(new DxfPolyFaceMeshVertex(at));
            }

            mesh.AppendFaceRecord(new DxfFaceRecord(1, 2, 3, 0));
            mesh.AppendFaceRecord(new DxfFaceRecord(1, 3, 4, 0));
            CadCommandSession s = Session(document);

            Stretch(s, 90, 90, 110, 110);

            List<GeoPoint3> after = ((DxfPolyFaceMesh)document.FindEntity(mesh.Handle))
                .OfType<DxfPolyFaceMeshVertex>()
                .Select(v => v.Position)
                .ToList();
            Same(new[] { X(0, 0, 0), X(100, 0, 0), X(105, 107, 20), X(0, 100, 0) }, after);
            AssertReopens(document);
        }

        // A polyface mesh is drawn by its faces, so that a window across an edge takes it, as AutoCAD 2021's does: a pyramid
        // of four triangles, whose shape the library gives as a solid.
        [Fact]
        public void A_window_across_an_edge_of_a_polyface_mesh_takes_it()
        {
            var mesh = new DxfPolyFaceMesh();
            CadDocument document = Blank();
            document.Database.ModelSpace.AppendEntity(mesh);

            foreach (GeoPoint3 at in new[] { X(0, 0, 0), X(100, 0, 0), X(100, 80, 0), X(0, 80, 0), X(50, 40, 15) })
            {
                mesh.AppendVertex(new DxfPolyFaceMeshVertex(at));
            }

            mesh.AppendFaceRecord(new DxfFaceRecord(1, 2, 5, 0));
            mesh.AppendFaceRecord(new DxfFaceRecord(2, 3, 5, 0));
            mesh.AppendFaceRecord(new DxfFaceRecord(3, 4, 5, 0));
            mesh.AppendFaceRecord(new DxfFaceRecord(4, 1, 5, 0));

            Run(Session(document), "ERASE", "C", P(60, 5), P(40, -5), Enter);

            Assert.True(mesh.IsErased);
        }

        [Fact]
        public void A_path_array_follows_its_3d_polyline_stretched()
        {
            CadDocument document = Blank();
            CadCommandSession s = Session(document);
            var item = new DxfLine(X(0, 0, 0), X(5, 0, 0));
            DxfPolyline3d path = Path(false, X(0, 0, 0), X(100, 0, 0), X(200, 0, 0));
            document.Database.ModelSpace.AppendEntity(item);
            document.Database.ModelSpace.AppendEntity(path);
            Run(s, "ARRAYPATH", new[] { item.Handle }, Enter, new[] { path.Handle }, "I", "50", Enter, Enter);

            // The end of the path up by 100: the items past the middle vertex go with the leg.
            Run(s, "STRETCH", "C", P(190, -10), P(210, 10), Enter, P(0, 0), P(0, 100));

            List<DxfBlockReference> arrays = All<DxfBlockReference>(document.ModelSpace);
            var items = arrays[0].BlockTableRecord.OfType<DxfEntity>().Cast<DxfBlockReference>().ToList();
            Assert.Contains(items, i => i.Position.Y > 20.0);
        }

        [Fact]
        public void The_grips_of_a_3d_mesh_stand_at_its_points_and_move_one()
        {
            var (document, _, handle) = With(Grid());
            var mesh = (DxfPolygonMesh)document.FindEntity(handle);

            IReadOnlyList<CadGrip> grips = CadGrips.Of(mesh);

            Assert.Equal(9, grips.Count);
            Assert.True(CadGrips.Drag(document, handle, 4, P(60, 70)).Succeeded);
            Near(X(60, 70, 20), ((DxfPolygonMesh)document.FindEntity(handle)).ElementAt(4).Position, 1E-9);
        }
    }
}
