using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A polyline as AutoCAD 2021 writes one it has constrained: only the vertices of a constrained side have an identifier
    /// (group 91), here 30 and 31 for the third side of four vertices.
    /// </summary>
    public sealed class ConstraintPolylineVertexIdAcadTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Theory]
        [InlineData(0.0)]
        [InlineData(0.5)]
        public void ALineMoved_KeepsTheConstraintsOfASideNamedByItsVertexIdentifiers(double bulge)
        {
            CadDocument document = Blank();
            var polyline = new DxfPolyline(4);

            foreach (GeoPoint2 p in new[] { P(0, 0), P(100, 0), P(100, 60), P(40, 60) })
            {
                polyline.AddVertexAt(polyline.NumberOfVertices, p, 0.0, 0, 0);
            }

            var line = new DxfLine(new GeoPoint3(150, 30, 0), new GeoPoint3(150, 70, 0));
            document.Database.ModelSpace.AppendEntity(polyline);
            document.Database.ModelSpace.AppendEntity(line);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "GCHORIZONTAL", P(70, 60));
            Run(session, "GCPERPENDICULAR", P(70, 60), P(150, 50));
            polyline.SetBulgeAt(1, bulge);

            document = CadDocument.From(Identified(document.Database, 30, 31), "ids.dxf");
            session = Session(document);
            session.Tolerance = Tolerance.Default;
            int Kept() => CadConstraints.Open(document, document.ModelSpace).Set.Geometric.Count;

            if (bulge == 0.0)
            {
                Assert.Equal(2, Kept());
            }

            line = document.ModelSpace.Block.OfType<DxfLine>().Single();
            Run(session, "MOVE", new[] { line.Handle }, Enter, P(0, 0), P(5, -6));

            document.ModelSpace.Block.OfType<DxfPolyline>().Single().SetBulgeAt(1, 0.0);
            Assert.Equal(2, Kept());
        }

        // The drawing with the third and fourth vertex numbered, and the constraint naming the side by those numbers.
        private static DxfDatabase Identified(DxfDatabase database, int third, int fourth)
        {
            List<string> lines = database.ToText().Replace("\r", string.Empty).Split('\n').ToList();
            bool Code(int i, string code) => lines[i].Trim() == code;
            int polyline = Enumerable
                .Range(0, lines.Count - 1)
                .First(i => Code(i, "0") && lines[i + 1] == "LWPOLYLINE");
            var vertices = new List<int>();

            for (int i = polyline + 2; !Code(i, "0"); i += 2)
            {
                // The identifiers this writer gave go: only the two of the side are left.
                while (Code(i, "91"))
                {
                    lines.RemoveRange(i, 2);
                }

                if (Code(i, "0"))
                {
                    break;
                }

                if (Code(i, "20"))
                {
                    vertices.Add(i + 2);
                }
            }

            lines.InsertRange(vertices[3], new[] { " 91", fourth.ToString() });
            lines.InsertRange(vertices[2], new[] { " 91", third.ToString() });

            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i] == "AcDbAssocEdgePersSubentId")
                {
                    lines[i + 4] = third.ToString();
                    lines[i + 6] = fourth.ToString();
                }
            }

            string file = Path.Combine(Path.GetTempPath(), "c28ids-" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                File.WriteAllText(file, string.Join("\r\n", lines));
                return CadDrawingFile.Open(file);
            }
            finally
            {
                File.Delete(file);
            }
        }
    }
}
