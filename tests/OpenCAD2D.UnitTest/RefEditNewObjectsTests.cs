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
    /// What is drawn while REFEDIT runs joins the working set, as in AutoCAD 2021: REFCLOSE Save writes it into the block (or
    /// into the file of an external reference) and REFCLOSE Discard erases it, so nothing drawn during the session stays loose in
    /// the space that holds the reference.
    /// </summary>
    public class RefEditNewObjectsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "refeditnew-" + Guid.NewGuid().ToString("N")
        );

        public RefEditNewObjectsTests()
        {
            Directory.CreateDirectory(_folder);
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

        /// <summary>A metric drawing with the block BOX (a line (0, 0)-(100, 0) and a circle of 10 about (50, 30)) placed at (1 000, 0).</summary>
        private static CadDocument Boxes()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var box = new DxfBlockTableRecord { Name = "BOX", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(box);
            box.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            box.AppendEntity(new DxfCircle(new GeoPoint3(50, 30, 0), new GeoVector3(0, 0, 1), 10.0));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(1000, 0, 0), box));
            return CadDocument.From(database, "boxes.dxf");
        }

        private static CadCommandSession OpenedWithNewLine(CadDocument document)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "REFEDIT", P(1050, 0), Enter);
            return Run(session, "LINE", "1000,100", "1100,100", Enter);
        }

        [Fact]
        public void ALineDrawnDuringRefedit_GoesIntoTheBlockOnSave_AndLeavesNothingLooseInModelSpace()
        {
            CadDocument document = Boxes();
            CadCommandSession session = OpenedWithNewLine(document);

            Run(session, "REFCLOSE", Enter);

            Assert.Contains("1 object added to BOX", session.History);
            Assert.Null(document.RefEdit);
            DxfBlockTableRecord box = document.Database.BlockTable["BOX"];
            Assert.Equal(3, box.Count(e => !e.IsErased));
            DxfLine drawn = box.OfType<DxfLine>().Single(l => !l.IsErased && Math.Abs(l.StartPoint.Y - 100) < 1E-9);
            Assert.Equal(0, drawn.StartPoint.X, 6);
            Assert.Equal(100, drawn.EndPoint.X, 6);
            Assert.Equal(0, document.ModelSpace.Block.OfType<DxfLine>().Count(l => !l.IsErased));
            Assert.Equal(1, document.ModelSpace.Block.OfType<DxfBlockReference>().Count(r => !r.IsErased));
        }

        [Fact]
        public void ALineDrawnDuringRefedit_IsErasedOnDiscard_AndTheBlockIsAsItWas()
        {
            CadDocument document = Boxes();
            CadCommandSession session = OpenedWithNewLine(document);

            Run(session, "REFCLOSE", "D");

            Assert.Null(document.RefEdit);
            Assert.Equal(2, document.Database.BlockTable["BOX"].Count(e => !e.IsErased));
            Assert.Equal(0, document.ModelSpace.Block.OfType<DxfLine>().Count(l => !l.IsErased));
            Assert.Equal(0, document.ModelSpace.Block.OfType<DxfCircle>().Count(c => !c.IsErased));
        }

        [Fact]
        public void AnObjectDrawnThenErasedDuringRefedit_LeavesNothingInTheBlockOnSave()
        {
            CadDocument document = Boxes();
            CadCommandSession session = OpenedWithNewLine(document);
            string made = document
                .ModelSpace.Block.OfType<DxfLine>()
                .Single(l => !l.IsErased && Math.Abs(l.StartPoint.Y - 100) < 1E-9)
                .Handle;

            Run(session, "ERASE", new[] { made }, Enter);
            Run(session, "REFCLOSE", Enter);

            Assert.Equal(2, document.Database.BlockTable["BOX"].Count(e => !e.IsErased));
            Assert.Equal(0, document.ModelSpace.Block.OfType<DxfLine>().Count(l => !l.IsErased));
        }

        private static string DrawnHandle(CadDocument document) =>
            document
                .ModelSpace.Block.OfType<DxfLine>()
                .Single(l => !l.IsErased && Math.Abs(l.StartPoint.Y - 100) < 1E-9)
                .Handle;

        [Fact]
        public void ALineDrawnDuringRefedit_IsInTheWorkingSet_AndRefsetSaysSo()
        {
            CadDocument document = Boxes();
            CadCommandSession session = OpenedWithNewLine(document);
            string made = DrawnHandle(document);

            Assert.Equal(3, document.RefEdit.WorkingSet.Count);
            Assert.Contains(made, document.RefEdit.WorkingSet);

            Run(session, "REFSET", Enter, new[] { made }, Enter);

            Assert.Contains("** 1 selected object is already in the working set **", session.History);
            Assert.Equal(3, document.RefEdit.WorkingSet.Count);
        }

        [Fact]
        public void ALineDrawnDuringRefeditAndTakenOutByRefsetRemove_StaysInModelSpace_OnSaveAndOnDiscard()
        {
            foreach (bool save in new[] { true, false })
            {
                CadDocument document = Boxes();
                CadCommandSession session = OpenedWithNewLine(document);
                string made = DrawnHandle(document);

                Run(session, "REFSET", "R", new[] { made }, Enter);

                Assert.Contains("1 Removed from working set", session.History);
                Assert.Equal(2, document.RefEdit.WorkingSet.Count);

                Run(session, "REFCLOSE", save ? (object)Enter : "D");

                Assert.Equal(2, document.Database.BlockTable["BOX"].Count(e => !e.IsErased));
                Assert.Equal(made, Assert.Single(document.ModelSpace.Block.OfType<DxfLine>(), l => !l.IsErased).Handle);
            }
        }

        [Fact]
        public void ALineDrawnDuringRefeditThenTakenOutAndPutBackByRefset_IsErasedOnDiscard()
        {
            CadDocument document = Boxes();
            CadCommandSession session = OpenedWithNewLine(document);
            string made = DrawnHandle(document);

            Run(session, "REFSET", "R", new[] { made }, Enter);
            Run(session, "REFSET", "A", new[] { made }, Enter);
            Assert.Equal(3, document.RefEdit.WorkingSet.Count);
            Run(session, "REFCLOSE", "D");

            Assert.Equal(0, document.ModelSpace.Block.OfType<DxfLine>().Count(l => !l.IsErased));
            Assert.Equal(2, document.Database.BlockTable["BOX"].Count(e => !e.IsErased));
        }

        private string Site()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(50, 30, 0), new GeoVector3(0, 0, 1), 10.0));
            string path = Path.Combine(_folder, "site.dxf");
            Assert.Equal(string.Empty, CadDrawingFile.Save(database, path, null, null, null));
            return path;
        }

        private CadDocument HostOfSite()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(1000, 0, 0), database.AttachXref(".\\site.dxf", "SITE"))
            );
            string path = Path.Combine(_folder, "host.dxf");
            database.Save(path);
            return CadDocument.Open(path);
        }

        [Fact]
        public void ALineDrawnDuringRefeditOfAnXref_IsWrittenIntoTheFileOnSave()
        {
            string site = Site();
            CadDocument document = HostOfSite();
            CadCommandSession session = OpenedWithNewLine(document);

            Run(session, "REFCLOSE", Enter);

            DxfDatabase file = CadDrawingFile.Open(site);
            Assert.Equal(2, file.ModelSpace.OfType<DxfLine>().Count(l => !l.IsErased));
            DxfLine drawn = file.ModelSpace.OfType<DxfLine>().Single(l => Math.Abs(l.StartPoint.Y - 100) < 1E-9);
            Assert.Equal(0, drawn.StartPoint.X, 6);
            Assert.Equal(100, drawn.EndPoint.X, 6);
            Assert.Equal(0, document.ModelSpace.Block.OfType<DxfLine>().Count(l => !l.IsErased));
        }

        [Fact]
        public void ALineDrawnDuringRefeditOfAnXref_IsErasedOnDiscard_AndTheFileIsUntouched()
        {
            string site = Site();
            byte[] before = File.ReadAllBytes(site);
            CadDocument document = HostOfSite();
            CadCommandSession session = OpenedWithNewLine(document);

            Run(session, "REFCLOSE", "D");

            Assert.Equal(before, File.ReadAllBytes(site));
            Assert.Equal(0, document.ModelSpace.Block.OfType<DxfLine>().Count(l => !l.IsErased));
        }
    }
}
