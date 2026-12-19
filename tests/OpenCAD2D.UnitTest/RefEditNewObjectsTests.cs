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

        private static int Alive<T>(DxfBlockTableRecord block)
            where T : DxfEntity => block.OfType<T>().Count(e => !e.IsErased);

        [Fact]
        public void RefsetAddOfAnObjectMadeDuringTheEdit_WritesNoPairAndAStepOfNoEdits_SoRemoveTakesItOut()
        {
            CadDocument document = Boxes();
            CadCommandSession session = OpenedWithNewLine(document);
            string made = DrawnHandle(document);

            Run(session, "REFSET", Enter, new[] { made }, Enter);

            Assert.Contains("** 1 selected object is already in the working set **", session.History);

            // A step of no edits (AutoCAD 2021 makes one of every command), on the step before.
            Assert.Equal("REFSET", document.NextUndo.Name);
            Assert.True(document.NextUndo.IsEmpty);

            Run(session, "REFSET", "R", new[] { made }, Enter);

            Assert.Contains("1 Removed from working set", session.History);
            Assert.Equal(2, document.RefEdit.WorkingSet.Count);

            Run(session, "REFCLOSE", "D");

            Assert.Equal(made, Assert.Single(document.ModelSpace.Block.OfType<DxfLine>(), l => !l.IsErased).Handle);
        }

        [Fact]
        public void RefsetRemoveAddRemoveOfAnObjectMadeDuringTheEdit_LeavesItOutOfTheSet_AndSaveKeepsItInTheDrawing()
        {
            CadDocument document = Boxes();
            CadCommandSession session = OpenedWithNewLine(document);
            string made = DrawnHandle(document);

            Run(session, "REFSET", "R", new[] { made }, Enter);
            Assert.Equal(2, document.RefEdit.WorkingSet.Count);
            Run(session, "REFSET", "A", new[] { made }, Enter);
            Assert.Equal(3, document.RefEdit.WorkingSet.Count);
            Run(session, "REFSET", "R", new[] { made }, Enter);
            Assert.Equal(2, document.RefEdit.WorkingSet.Count);

            Run(session, "REFCLOSE", Enter);

            Assert.Equal(
                2,
                Alive<DxfLine>(document.Database.BlockTable["BOX"])
                    + Alive<DxfCircle>(document.Database.BlockTable["BOX"])
            );
            Assert.Equal(made, Assert.Single(document.ModelSpace.Block.OfType<DxfLine>(), l => !l.IsErased).Handle);
        }

        [Fact]
        public void AnInsertOfTheEditedBlock_MadeDuringTheEdit_StaysInTheDrawing_AndSaveSucceeds()
        {
            CadDocument document = Boxes();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "REFEDIT", P(1050, 0), Enter);
            Run(session, "-INSERT", "BOX", P(3000, 0), "1", "1", "0");

            // It would make BOX place itself, so it is not in the working set.
            Assert.Equal(2, document.RefEdit.WorkingSet.Count);

            Run(session, "REFCLOSE", Enter);

            Assert.Null(document.RefEdit);
            Assert.Equal(
                2,
                Alive<DxfLine>(document.Database.BlockTable["BOX"])
                    + Alive<DxfCircle>(document.Database.BlockTable["BOX"])
            );
            Assert.Equal(0, Alive<DxfBlockReference>(document.Database.BlockTable["BOX"]));
            Assert.Equal(2, document.ModelSpace.Block.OfType<DxfBlockReference>().Count(r => !r.IsErased));
        }

        [Fact]
        public void AnInsertOfABlockThatPlacesTheEditedBlock_MadeDuringTheEdit_StaysInTheDrawing_AndSaveSucceeds()
        {
            CadDocument document = Boxes();
            var outer = new DxfBlockTableRecord { Name = "OUTER", Origin = new GeoPoint3(0, 0, 0) };
            document.Database.BlockTable.Add(outer);
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), document.Database.BlockTable["BOX"]));
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "REFEDIT", P(1050, 0), Enter);
            Run(session, "-INSERT", "OUTER", P(3000, 0), "1", "1", "0");

            Run(session, "REFCLOSE", Enter);

            Assert.Null(document.RefEdit);
            Assert.Equal(0, Alive<DxfBlockReference>(document.Database.BlockTable["BOX"]));
            Assert.Equal(2, document.ModelSpace.Block.OfType<DxfBlockReference>().Count(r => !r.IsErased));
        }

        [Fact]
        public void AnInsertOfTheEditedXref_MadeDuringTheEdit_IsNotWrittenIntoItsOwnFile()
        {
            string site = Site();
            CadDocument document = HostOfSite();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "REFEDIT", P(1050, 0), Enter);
            DxfBlockTableRecord xref = All<DxfBlockReference>(document.ModelSpace).Single().BlockTableRecord;
            document.ModelSpace.Block.AppendEntity(new DxfBlockReference(new GeoPoint3(3000, 0, 0), xref));

            Run(session, "REFCLOSE", Enter);

            Assert.Null(document.RefEdit);
            DxfDatabase file = CadDrawingFile.Open(site);
            Assert.Equal(0, file.ModelSpace.OfType<DxfBlockReference>().Count(r => !r.IsErased));
        }

        private static CadCommandSession Opened(CadDocument document)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, "REFEDIT", P(1050, 0), Enter);
        }

        private static string HostLineHandle(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfLine>().Single(l => !l.IsErased).Handle;

        [Fact]
        public void AnObjectTakenOutByRefset_IsLockedLikeTheOthersOutsideTheSet_SoNoCommandCutsItIntoNewObjects()
        {
            CadDocument document = Boxes();
            CadCommandSession session = Opened(document);
            string line = HostLineHandle(document);
            Run(session, "REFSET", "R", new[] { line }, Enter);
            int objects = document.ModelSpace.Block.Count(e => !e.IsErased);

            Assert.Contains(line, document.RefEditLockedHandles());

            Run(session, "BREAK", P(1030, 0), P(1060, 0));
            Run(session, "ERASE", new[] { line }, Enter);

            Assert.False(Entity<DxfLine>(document, line).IsErased);
            Assert.Equal(objects, document.ModelSpace.Block.Count(e => !e.IsErased));

            Run(session, "REFCLOSE", Enter);

            // The block lost the line it came from; the drawing holds the line whole.
            Assert.Equal(0, Alive<DxfLine>(document.Database.BlockTable["BOX"]));
            Assert.Equal(line, Assert.Single(document.ModelSpace.Block.OfType<DxfLine>(), l => !l.IsErased).Handle);
        }

        [Fact]
        public void ACopyAnOffsetAMirrorAndAnExplodeDuringTheEdit_JoinTheSet_AndAreSavedIntoTheBlock()
        {
            CadDocument document = Boxes();
            CadCommandSession session = Opened(document);
            string circle = Assert.Single(document.ModelSpace.Block.OfType<DxfCircle>(), c => !c.IsErased).Handle;
            string line = HostLineHandle(document);

            Run(session, "COPY", new[] { circle }, Enter, P(0, 0), P(0, 200), Enter);
            Assert.Equal(3, document.RefEdit.WorkingSet.Count);
            Run(session, "OFFSET", "5", new[] { circle }, P(1050, 30), Enter);
            Assert.Equal(4, document.RefEdit.WorkingSet.Count);
            Run(session, "MIRROR", new[] { line }, Enter, P(1000, 100), P(1100, 100), "N");
            Assert.Equal(5, document.RefEdit.WorkingSet.Count);
            Run(session, "PLINE", P(1000, 300), P(1100, 300), P(1100, 400), Enter);
            Assert.Equal(6, document.RefEdit.WorkingSet.Count);
            string pline = Assert.Single(document.ModelSpace.Block.OfType<DxfPolyline>(), p => !p.IsErased).Handle;
            Run(session, "EXPLODE", new[] { pline }, Enter);
            Assert.Equal(7, document.RefEdit.WorkingSet.Count);

            Run(session, "REFCLOSE", Enter);

            DxfBlockTableRecord box = document.Database.BlockTable["BOX"];
            Assert.Equal(7, box.Count(e => !e.IsErased));
            Assert.Equal(
                0,
                document.ModelSpace.Block.Count(e =>
                    !e.IsErased
                    && !(e is DxfBlockReference)
                    && !(e is DxfLine own && Math.Abs(own.StartPoint.Y - 500) < 1E-9)
                )
            );
        }

        [Fact]
        public void UndoAfterASaveWithObjectsMadeDuringTheEdit_TakesTheWholeSessionBack()
        {
            CadDocument document = Boxes();
            string start = document.Database.ToText();
            CadCommandSession session = OpenedWithNewLine(document);

            Run(session, "REFCLOSE", Enter);
            Assert.Equal("REFEDIT", document.NextUndo.Name);
            Assert.True(document.Undo());

            Assert.Equal(start, document.Database.ToText());
            Assert.False(document.CanUndo);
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
