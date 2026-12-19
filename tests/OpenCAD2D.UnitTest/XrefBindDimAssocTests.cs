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
    /// -XREF Bind keeps an associative dimension of the reference tied to the line it was drawn on, as AutoCAD 2021's -XREF Bind
    /// does (measured in accoreconsole, BINDTYPE 0 and 1): a DIMLINEAR snapped to both ends of a line of the reference comes in
    /// the bound block with a DIMASSOC naming the dimension's copy and the copy of the line, not the handles of the reference's
    /// drawing, and the dimension and the line each list it among their reactors.
    /// </summary>
    public class XrefBindDimAssocTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "xbinddimassoc-" + Guid.NewGuid().ToString("N")
        );

        public XrefBindDimAssocTests()
        {
            Directory.CreateDirectory(Path.Combine(_folder, "xref"));
            Directory.CreateDirectory(Path.Combine(_folder, "plans"));
        }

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

        /// <summary>The reference's drawing: a line from (0, 0) to (100, 0) and a DIMLINEAR snapped to both of its ends.</summary>
        private string Grid()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            database.ModelSpace.AppendEntity(line);
            var picture = new DxfBlockTableRecord { Name = "*D" };
            database.BlockTable.Add(picture);
            picture.AppendEntity(new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(100, 20, 0)));
            var dimension = new DxfRotatedDimension(
                0.0,
                line.StartPoint,
                line.EndPoint,
                new GeoPoint3(50, 20, 0),
                string.Empty,
                database.DimStyleTable["Standard"]
            )
            {
                DimBlock = picture,
            };
            database.ModelSpace.AppendEntity(dimension);
            dimension.SetDimAssoc(
                new[]
                {
                    new DxfOsnapPointRef(0, DxfOsnapType.StartPoint, line.Handle, 0, 0.0, line.StartPoint, null),
                    new DxfOsnapPointRef(1, DxfOsnapType.Endpoint, line.Handle, 0, 1.0, line.EndPoint, null),
                }
            );
            string path = Path.Combine(_folder, "xref", "grid.dxf");
            database.Save(path);
            return path;
        }

        /// <summary>A drawing that holds some circles already, so that the handles of what is bound are not those of the reference's drawing, and the reference attached.</summary>
        private CadDocument Host(out CadCommandSession session)
        {
            string grid = Grid();
            string path = Path.Combine(_folder, "plans", "host.dxf");
            DxfDatabase plan = CadTemplate.CreateMetric();

            for (int i = 0; i < 9; i++)
            {
                plan.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(i * 10, 50, 0), GeoVector3.ZAxis, 1.0));
            }

            plan.Save(path);
            CadDocument document = CadDocument.Open(path);
            session = Session(document);
            Run(session, "-XREF", "A", grid, P(0, 0), Enter, Enter, Enter);
            return document;
        }

        private static void AssertTiedToBothEnds(DxfBlockTableRecord bound)
        {
            DxfLine line = Assert.Single(bound.Cast<DxfEntity>().OfType<DxfLine>());
            DxfRotatedDimension dimension = Assert.Single(bound.Cast<DxfEntity>().OfType<DxfRotatedDimension>());
            DxfDimAssoc assoc = dimension.DimAssoc;
            Assert.NotNull(assoc);
            Assert.Equal(dimension.Handle, assoc.DimensionHandle);
            Assert.Equal(3, assoc.AssociativityFlags);
            DxfOsnapPointRef[] references = assoc.PointReferences.ToArray();
            Assert.Equal(2, references.Length);
            Assert.Equal(DxfOsnapType.StartPoint, references[0].OsnapType);
            Assert.Equal(DxfOsnapType.Endpoint, references[1].OsnapType);
            Assert.All(references, r => Assert.Equal(line.Handle, r.ObjectHandle));
            Assert.Equal(new[] { assoc.Handle }, line.GetPersistentReactorIds());
            Assert.Equal(new[] { assoc.Handle }, dimension.GetPersistentReactorIds());
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void MinusXref_Bind_KeepsTheDimensionTiedToTheBoundCopyOfItsLine(int bindType)
        {
            CadDocument document = Host(out CadCommandSession session);
            Run(session, "BINDTYPE", bindType.ToString());

            Run(session, "-XREF", "B", "grid");

            DxfBlockTableRecord bound = document.Database.BlockTable["grid"];
            Assert.False(bound.IsFromExternalReference);
            AssertTiedToBothEnds(bound);
            var again = DxfDatabase.Parse(document.Database.ToText());
            AssertTiedToBothEnds(again.BlockTable["grid"]);
        }

        [Fact]
        public void MinusXref_Bind_Undone_LeavesTheDrawingAsItWas_AndRedone_AsTheBindLeftIt()
        {
            CadDocument document = Host(out CadCommandSession session);
            string before = document.Database.ToText();

            Run(session, "-XREF", "B", "grid");
            string bound = document.Database.ToText();
            Run(session, "U");

            Assert.Equal(before, document.Database.ToText());

            Run(session, "REDO");

            Assert.Equal(bound, document.Database.ToText());
            AssertTiedToBothEnds(document.Database.BlockTable["grid"]);
        }

        [Fact]
        public void MinusBlock_OfADimensionAndItsLine_KeepsTheDimensionInTheBlockTiedToTheLineInTheBlock()
        {
            CadDocument document = CadDocument.Open(Grid());
            CadCommandSession session = Session(document);
            DxfEntity line = document.Database.ModelSpace.Cast<DxfEntity>().OfType<DxfLine>().Single();
            DxfEntity dimension = document.Database.ModelSpace.Cast<DxfEntity>().OfType<DxfRotatedDimension>().Single();
            string before = document.Database.ToText();

            Run(session, "-BLOCK", "TIED", P(0, 0), new[] { line.Handle, dimension.Handle }, Enter);

            AssertTiedToBothEnds(document.Database.BlockTable["TIED"]);
            string made = document.Database.ToText();
            Run(session, "U");
            Assert.Equal(before, document.Database.ToText());
            Run(session, "REDO");
            Assert.Equal(made, document.Database.ToText());
        }
    }
}
