using System;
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
    /// A dimension copied with its line and then moved (PASTECLIP at another point, -BLOCK about a base point) keeps the
    /// points its DIMASSOC remembers where the line's ends now are, as AutoCAD 2021's exploded INSERT of a drawing at (500, 300)
    /// keeps the association of its dimension.
    /// </summary>
    public class DimAssocCopyMovedTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "dimassocmoved-" + Guid.NewGuid().ToString("N")
        );

        public DimAssocCopyMovedTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file a watcher still holds is left for the system to clear.
            }
        }

        private static CadDocument Drawing(out DxfLine line, out DxfRotatedDimension dimension)
        {
            var db = new DxfDatabase("AC1027");
            line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            db.ModelSpace.AppendEntity(line);
            var picture = new DxfBlockTableRecord { Name = "*D" };
            db.BlockTable.Add(picture);
            picture.AppendEntity(new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(100, 20, 0)));
            dimension = new DxfRotatedDimension(
                0.0,
                line.StartPoint,
                line.EndPoint,
                new GeoPoint3(50, 20, 0),
                string.Empty,
                db.DimStyleTable["Standard"]
            )
            {
                DimBlock = picture,
            };
            db.ModelSpace.AppendEntity(dimension);
            dimension.SetDimAssoc(
                new[]
                {
                    new DxfOsnapPointRef(0, DxfOsnapType.StartPoint, line.Handle, 0, 0.0, line.StartPoint, null),
                    new DxfOsnapPointRef(1, DxfOsnapType.Endpoint, line.Handle, 0, 1.0, line.EndPoint, null),
                }
            );
            return CadDocument.From(db, "dimassoc-moved.dxf");
        }

        private static void AssertPointsAreTheLinesEnds(DxfRotatedDimension dimension, DxfLine line)
        {
            DxfOsnapPointRef[] references = dimension.DimAssoc.PointReferences.ToArray();
            Assert.Equal(2, references.Length);
            Assert.Equal(line.Handle, references[0].ObjectHandle);
            Assert.True(
                references[0].Point.IsEqualTo(line.StartPoint, Tolerance.Default),
                references[0].Point.ToString()
            );
            Assert.True(
                references[1].Point.IsEqualTo(line.EndPoint, Tolerance.Default),
                references[1].Point.ToString()
            );
        }

        [Fact]
        public void PasteClip_OfADimensionAndItsLine_PutsTheDimAssocPointsWhereTheLineIsNow()
        {
            CadDocument document = Drawing(out DxfLine line, out DxfRotatedDimension dimension);
            var clipboard = new CadMemoryClipboard();
            CadCommandSession session = Session(document);
            session.Clipboard = clipboard;

            Run(session, "COPYCLIP", new[] { line.Handle, dimension.Handle }, Enter);
            Run(session, "PASTECLIP", P(500, 300));

            DxfLine pasted = All<DxfLine>(document.ModelSpace).Single(l => l.Handle != line.Handle);
            DxfRotatedDimension tied = All<DxfRotatedDimension>(document.ModelSpace)
                .Single(d => d.Handle != dimension.Handle);
            Assert.True(pasted.StartPoint.X > 400.0);
            AssertPointsAreTheLinesEnds(tied, pasted);
        }

        [Fact]
        public void MinusBlock_OfADimensionAndItsLine_AboutABasePoint_PutsTheDimAssocPointsWhereTheLineIsNow()
        {
            CadDocument document = Drawing(out DxfLine line, out DxfRotatedDimension dimension);
            CadCommandSession session = Session(document);

            Run(session, "-BLOCK", "MOVED", P(50, 0), new[] { line.Handle, dimension.Handle }, Enter);

            DxfBlockTableRecord block = document.Database.BlockTable["MOVED"];
            DxfLine inside = block.OfType<DxfLine>().Single();
            Assert.Equal(-50.0, inside.StartPoint.X, 6);
            AssertPointsAreTheLinesEnds(block.OfType<DxfRotatedDimension>().Single(), inside);
        }

        [Fact]
        public void RefEdit_OfAnXrefAtAnOffset_MovesTheDimAssocPointsIn_AndRefCloseSaveMovesThemBackToTheFile()
        {
            Drawing(out _, out _).Database.Save(Path.Combine(_folder, "part.dxf"));
            DxfDatabase plan = CadTemplate.CreateMetric();
            DxfBlockTableRecord xref = plan.AttachXref(".\\part.dxf", "PART");
            plan.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(500, 300, 0), xref));
            string hostPath = Path.Combine(_folder, "host.dxf");
            plan.Save(hostPath);
            CadDocument document = CadDocument.Open(hostPath);
            string insert = All<DxfBlockReference>(document.ModelSpace).Single().Handle;

            Assert.True(document.OpenRefEdit(new[] { insert }, null).Succeeded);

            DxfLine working = All<DxfLine>(document.ModelSpace).Single();
            Assert.Equal(500.0, working.StartPoint.X, 6);
            AssertPointsAreTheLinesEnds(All<DxfRotatedDimension>(document.ModelSpace).Single(), working);

            Assert.True(document.CloseRefEdit(save: true).Succeeded);

            DxfDatabase saved = CadDrawingFile.Open(Path.Combine(_folder, "part.dxf"));
            DxfLine line = saved.ModelSpace.OfType<DxfLine>().Single();
            Assert.Equal(0.0, line.StartPoint.X, 6);
            Assert.Equal(100.0, line.EndPoint.X, 6);
            AssertPointsAreTheLinesEnds(saved.ModelSpace.OfType<DxfRotatedDimension>().Single(), line);
        }
    }
}
