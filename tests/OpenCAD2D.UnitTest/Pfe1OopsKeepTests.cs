using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// ERASE, BLOCK and -WBLOCK keep what they take out of the drawing for OOPS without cloning it into a drawing of its own,
    /// blocks and all, at every erase; OOPS brings back the same objects as before, whether the drawing was read again since
    /// the erase (an undo of a later command) or not, and inside a group that had already written.
    /// </summary>
    public sealed class Pfe1OopsKeepTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>
        /// A drawing of a nut (a circle and an attribute TAG), an assembly (a line and a nut), an INSERT of the assembly, an
        /// INSERT of the nut with its attribute "T-101", an aligned dimension with a picture of its own, and a line.
        /// </summary>
        internal static CadDocument Parts(out string assembly, out string nut, out string dimension, out string line)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "pfe1.dxf");
            DxfDatabase db = document.Database;
            var nutBlock = new DxfBlockTableRecord { Name = "PFE_NUT" };
            db.BlockTable.Add(nutBlock);
            nutBlock.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 5.0));
            var definition = new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "A", "TAG", "Tag", null);
            nutBlock.AppendEntity(definition);

            var assemblyBlock = new DxfBlockTableRecord { Name = "PFE_ASSEMBLY" };
            db.BlockTable.Add(assemblyBlock);
            assemblyBlock.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(40, 0, 0)));
            assemblyBlock.AppendEntity(new DxfBlockReference(new GeoPoint3(20, 0, 0), nutBlock));

            var assemblyInsert = new DxfBlockReference(new GeoPoint3(0, 0, 0), assemblyBlock);
            db.ModelSpace.AppendEntity(assemblyInsert);

            var nutInsert = new DxfBlockReference(new GeoPoint3(100, 0, 0), nutBlock);
            db.ModelSpace.AppendEntity(nutInsert);
            var tag = new DxfAttributeReference();
            tag.SetAttributeFromBlock(definition, nutInsert.BlockTransform);
            tag.TextString = "T-101";
            nutInsert.AttributeCollection.AppendAttribute(tag);

            var aligned = new DxfAlignedDimension(
                new GeoPoint3(0, 50, 0),
                new GeoPoint3(100, 50, 0),
                new GeoPoint3(50, 70, 0),
                "<>",
                null
            );
            var picture = new DxfBlockTableRecord { Name = "*D" };
            db.BlockTable.Add(picture);
            picture.AppendEntity(new DxfLine(new GeoPoint3(0, 70, 0), new GeoPoint3(100, 70, 0)));
            aligned.DimBlock = picture;
            db.ModelSpace.AppendEntity(aligned);

            var plain = new DxfLine(new GeoPoint3(0, -50, 0), new GeoPoint3(100, -50, 0));
            db.ModelSpace.AppendEntity(plain);
            document.Regen();
            assembly = assemblyInsert.Handle;
            nut = nutInsert.Handle;
            dimension = aligned.Handle;
            line = plain.Handle;
            return document;
        }

        private static void AssertPartsAreThere(CadDocument document, int lines = 1)
        {
            List<DxfBlockReference> inserts = All<DxfBlockReference>(document.ModelSpace);
            Assert.Equal(2, inserts.Count);
            DxfBlockReference assembly = inserts.Single(i => i.Name == "PFE_ASSEMBLY");
            DxfBlockReference nut = inserts.Single(i => i.Name == "PFE_NUT");
            Assert.Equal("T-101", Assert.Single(nut.AttributeCollection).TextString);
            Near(new GeoPoint3(100, 0, 0), nut.Position);
            Near(new GeoPoint3(0, 0, 0), assembly.Position);
            DxfBlockTableRecord block = document.Database.BlockTable["PFE_ASSEMBLY"];
            Assert.Single(block.OfType<DxfLine>());
            Assert.Equal("PFE_NUT", Assert.Single(block.OfType<DxfBlockReference>()).Name);
            DxfAlignedDimension dimension = Assert.Single(All<DxfAlignedDimension>(document.ModelSpace));
            Near(new GeoPoint3(50, 70, 0), dimension.DimLinePoint);
            Assert.NotNull(dimension.DimBlock);
            Assert.Single(dimension.DimBlock.OfType<DxfLine>());
            Assert.Equal(lines, All<DxfLine>(document.ModelSpace).Count);
        }

        private static void EraseThem(CadCommandSession session, params string[] handles) =>
            Run(session, "ERASE", handles, Enter);

        [Fact]
        public void Oops_AfterEraseOfInsertsADimensionAndALine_PutsTheSameObjectsBackWithTheirHandles()
        {
            CadDocument document = Parts(out string assembly, out string nut, out string dimension, out string line);
            CadCommandSession session = Session(document);

            EraseThem(session, assembly, nut, dimension, line);
            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
            Run(session, "OOPS");

            AssertPartsAreThere(document);
            Assert.Equal(
                new[] { assembly, nut, dimension, line }.OrderBy(h => h, StringComparer.Ordinal),
                All<DxfEntity>(document.ModelSpace).Select(e => e.Handle).OrderBy(h => h, StringComparer.Ordinal)
            );
        }

        [Fact]
        public void Oops_AfterEraseAndAnotherCommand_PutsTheObjectsBack()
        {
            CadDocument document = Parts(out string assembly, out string nut, out string dimension, out string line);
            CadCommandSession session = Session(document);

            EraseThem(session, assembly, nut, dimension, line);
            Run(session, "LINE", P(0, 300), P(10, 300), Enter);
            Run(session, "OOPS");

            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
            Assert.Equal(2, All<DxfBlockReference>(document.ModelSpace).Count);
            Assert.Single(All<DxfAlignedDimension>(document.ModelSpace));
        }

        [Fact]
        public void Oops_AfterTheDrawingWasReadAgain_PutsBackInsertsWithTheirAttributesNestedBlocksAndDimension()
        {
            CadDocument document = Parts(out string assembly, out string nut, out string dimension, out string line);
            CadCommandSession session = Session(document);
            EraseThem(session, assembly, nut, dimension, line);
            Run(session, "LINE", P(0, 300), P(10, 300), Enter);
            Assert.True(document.Undo());
            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));

            Run(session, "OOPS");

            AssertPartsAreThere(document);
            AssertReopens(document);
        }

        [Fact]
        public void Oops_AfterTheDrawingWasReadAgainByTwoUndos_PutsTheObjectsBackOnceTheEraseIsBack()
        {
            CadDocument document = Parts(out string assembly, out string nut, out string dimension, out string line);
            CadCommandSession session = Session(document);
            EraseThem(session, assembly, nut, dimension, line);
            Run(session, "LINE", P(0, 300), P(10, 300), Enter);
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.Equal(2, All<DxfBlockReference>(document.ModelSpace).Count);

            Run(session, "OOPS");

            Assert.Equal(2, All<DxfBlockReference>(document.ModelSpace).Count);
            Assert.Single(All<DxfAlignedDimension>(document.ModelSpace));
            Assert.Single(All<DxfLine>(document.ModelSpace));
        }

        [Fact]
        public void Oops_AfterAnEraseInAGroupThatAlreadyEditedTheDrawing_AndTheDrawingWasReadAgain_PutsTheObjectsBack()
        {
            CadDocument document = Parts(out string assembly, out string nut, out string dimension, out string line);
            CadCommandSession session = Session(document);
            document.BeginGroup("Several");
            Run(session, "LINE", P(0, 400), P(10, 400), Enter);
            string drawn = All<DxfLine>(document.ModelSpace).Single(l => l.StartPoint.Y > 300).Handle;
            EraseThem(session, assembly, nut, dimension, line, drawn);
            Assert.True(document.EndGroup(false));
            Run(session, "LINE", P(0, 300), P(10, 300), Enter);
            Assert.True(document.Undo());

            Run(session, "OOPS");

            AssertPartsAreThere(document, 2);
        }

        [Fact]
        public void Oops_AfterBlock_ThenTheDrawingWasReadAgain_PutsTheObjectsTheBlockTookBack()
        {
            CadDocument document = Parts(out string assembly, out string nut, out string dimension, out string line);
            CadCommandSession session = Session(document);
            Run(session, "-BLOCK", "PFE_MADE", P(0, 0), new[] { line, nut }, Enter);
            Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Run(session, "LINE", P(0, 300), P(10, 300), Enter);
            Assert.True(document.Undo());

            Run(session, "OOPS");

            Assert.True(document.Database.BlockTable.Has("PFE_MADE"));
            Assert.Equal(2, All<DxfBlockReference>(document.ModelSpace).Count(i => i.Name != "PFE_MADE"));
            Assert.Equal(
                "T-101",
                All<DxfBlockReference>(document.ModelSpace)
                    .Single(i => i.Name == "PFE_NUT")
                    .AttributeCollection.Single()
                    .TextString
            );
        }

        private sealed class KeepAliveOwner : ICadEntityOwner
        {
            public string Name => "Test.Pfe1KeepAlive";

            public CadEditRule GetEditRule(DxfEntity entity) => CadEditRule.Edit;

            public bool TryApply(CadDocument document, CadEdit edit) => true;
        }

        [Fact]
        public void Oops_AfterABlockInAGroupThatWrote_ThenTheDrawingWasReadAgain_PutsBackOnlyWhatWasTakenOut()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(0, 20), P(10, 20), Enter);
            DxfLine[] lines = All<DxfLine>(document.ModelSpace).ToArray();
            new CadOwnerTag("Test.Pfe1KeepAlive", "L2").WriteTo(lines[1]);
            document.Owners.Register(new KeepAliveOwner());
            document.BeginGroup("Several");
            Run(session, "LINE", P(0, 40), P(10, 40), Enter);
            Run(session, "-BLOCK", "PFE_PART", P(0, 0), new[] { lines[0].Handle, lines[1].Handle }, Enter);
            Assert.True(document.EndGroup(false));
            Assert.Null(document.FindEntity(lines[0].Handle));
            Assert.NotNull(document.FindEntity(lines[1].Handle));
            Run(session, "LINE", P(0, 60), P(10, 60), Enter);
            Assert.True(document.Undo());

            Run(session, "OOPS");

            Assert.Equal(3, All<DxfLine>(document.ModelSpace).Count);
            Assert.Single(All<DxfLine>(document.ModelSpace), l => Math.Abs(l.StartPoint.Y - 0.0) < 1e-6);
            Assert.Single(All<DxfLine>(document.ModelSpace), l => Math.Abs(l.StartPoint.Y - 20.0) < 1e-6);
            Assert.Single(All<DxfLine>(document.ModelSpace), l => Math.Abs(l.StartPoint.Y - 40.0) < 1e-6);
        }
    }
}
