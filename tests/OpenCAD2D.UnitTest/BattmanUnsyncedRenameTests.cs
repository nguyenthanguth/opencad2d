using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// BATTMAN's Apply with "Apply changes to existing references" off writes a renamed tag into the block and leaves the INSERTs
    /// as they are; the Sync pressed afterwards in the same dialog, or after Select block, brings them in line and keeps each
    /// value, as the Sync that writes the rename itself does. The tags the INSERTs still carry are kept on the request until a
    /// Sync of that block.
    /// </summary>
    public class BattmanUnsyncedRenameTests
    {
        private static readonly GeoVector3 Up = new GeoVector3(0, 0, 1);

        /// <summary>The block GB of the attributes GRID, LEVEL and a constant REV, two INSERTs of it valued B, L2 and C, L3.</summary>
        private static CadDocument Bubbles()
        {
            var db = new DxfDatabase("AC1027");
            var record = new DxfBlockTableRecord { Name = "GB" };
            db.BlockTable.Add(record);
            record.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), Up, 5));
            record.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "A", "GRID", "Grid letter", null) { Height = 2.5 }
            );
            record.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(0, -4, 0), "L1", "LEVEL", "Level name", null) { Height = 2.5 }
            );
            record.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(0, -8, 0), "0", "REV", "Revision", null)
                {
                    Height = 2.5,
                    Constant = true,
                }
            );
            Place(db.ModelSpace, record, new GeoPoint3(0, 0, 0), "B", "L2");
            Place(db.ModelSpace, record, new GeoPoint3(50, 0, 0), "C", "L3");
            return CadDocument.From(db, "bubbles.dxf");
        }

        private static void Place(
            DxfBlockTableRecord owner,
            DxfBlockTableRecord record,
            GeoPoint3 at,
            params string[] values
        )
        {
            var insert = new DxfBlockReference(at, record);
            owner.AppendEntity(insert);
            int i = 0;

            foreach (
                DxfAttributeDefinition definition in record.OfType<DxfAttributeDefinition>().Where(d => !d.Constant)
            )
            {
                var attribute = new DxfAttributeReference();
                attribute.SetAttributeFromBlock(definition, insert.BlockTransform);
                attribute.TextString = values[i++];
                insert.AttributeCollection.AppendAttribute(attribute);
            }
        }

        private static List<DxfBlockReference> Inserts(CadDocument document) =>
            All<DxfBlockReference>(document.ModelSpace);

        private static CadCommandSession Answering(CadDocument document, Func<CadAttributeManagerRequest, bool> handler)
        {
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "BATTMAN")
                {
                    e.Handled = handler((CadAttributeManagerRequest)e.Payload);
                }
            };
            return session;
        }

        [Fact]
        public void ARenameApplied_WithTheInsertsLeftAlone_KeepsTheirValuesOnTheSyncThatFollows()
        {
            CadDocument document = Bubbles();
            CadCommandSession session = Answering(document, request =>
            {
                request.Rows[0].Tag = "axis";
                request.Apply();
                Assert.Equal(new[] { "GRID", "LEVEL" }, Inserts(document)[0].AttributeCollection.Select(a => a.Tag));

                request.Sync();
                request.Action = CadDialogAction.Cancel;
                return true;
            });

            Run(session, "BATTMAN");

            Assert.All(Inserts(document), insert =>
                Assert.Equal(new[] { "AXIS", "LEVEL" }, insert.AttributeCollection.Select(a => a.Tag))
            );
            Assert.Equal(new[] { "B", "L2" }, Inserts(document)[0].AttributeCollection.Select(a => a.TextString));
            Assert.Equal(new[] { "C", "L3" }, Inserts(document)[1].AttributeCollection.Select(a => a.TextString));
        }

        [Fact]
        public void TwoRenamesApplied_OneAfterTheOther_AndSyncedOnce_KeepTheValuesOfTheFirstTag()
        {
            CadDocument document = Bubbles();
            CadCommandSession session = Answering(document, request =>
            {
                request.Rows[0].Tag = "axis";
                request.Apply();
                request.Rows[0].Tag = "column";
                request.Rows[1].Tag = "floor";
                request.Apply();
                request.Sync();
                request.Action = CadDialogAction.Cancel;
                return true;
            });

            Run(session, "BATTMAN");

            Assert.All(Inserts(document), insert =>
                Assert.Equal(new[] { "COLUMN", "FLOOR" }, insert.AttributeCollection.Select(a => a.Tag))
            );
            Assert.Equal(new[] { "B", "L2" }, Inserts(document)[0].AttributeCollection.Select(a => a.TextString));
            Assert.Equal(new[] { "C", "L3" }, Inserts(document)[1].AttributeCollection.Select(a => a.TextString));
        }

        [Fact]
        public void ARenameAndAMoveApplied_AndSyncedLater_KeepEachValueWithItsAttribute()
        {
            CadDocument document = Bubbles();
            CadCommandSession session = Answering(document, request =>
            {
                request.Rows[0].Tag = "axis";
                CadAttributeDefinitionRow first = request.Rows[0];
                request.Rows.RemoveAt(0);
                request.Rows.Insert(1, first);
                request.Apply();
                Assert.Equal(new[] { "LEVEL", "AXIS", "REV" }, request.Rows.Select(r => r.Tag));

                request.Sync();
                request.Action = CadDialogAction.Cancel;
                return true;
            });

            Run(session, "BATTMAN");

            Assert.All(Inserts(document), insert =>
                Assert.Equal(new[] { "LEVEL", "AXIS" }, insert.AttributeCollection.Select(a => a.Tag))
            );
            Assert.Equal(new[] { "L2", "B" }, Inserts(document)[0].AttributeCollection.Select(a => a.TextString));
            Assert.Equal(new[] { "L3", "C" }, Inserts(document)[1].AttributeCollection.Select(a => a.TextString));
        }

        [Fact]
        public void ARenameAppliedBeforeSelectBlock_IsStillKnownToTheSyncOfTheNextDialog()
        {
            CadDocument document = Bubbles();
            int shown = 0;
            CadCommandSession session = Answering(document, request =>
            {
                shown++;

                if (shown == 1)
                {
                    request.Rows[0].Tag = "axis";
                    request.Apply();
                    request.Action = CadDialogAction.SelectBlock;
                    return true;
                }

                request.Sync();
                request.Action = CadDialogAction.Cancel;
                return true;
            });

            Run(session, "BATTMAN");
            Assert.Equal("Select a block:", session.PromptText);
            Run(session, P(5, 0));

            Assert.Equal(2, shown);
            Assert.All(Inserts(document), insert =>
                Assert.Equal(new[] { "AXIS", "LEVEL" }, insert.AttributeCollection.Select(a => a.Tag))
            );
            Assert.Equal(new[] { "B", "L2" }, Inserts(document)[0].AttributeCollection.Select(a => a.TextString));
            Assert.Equal(new[] { "C", "L3" }, Inserts(document)[1].AttributeCollection.Select(a => a.TextString));
        }

        [Fact]
        public void ASyncWithNoRenameBefore_StillBringsTheInsertsInLine_AsItDid()
        {
            CadDocument document = Bubbles();
            CadCommandSession session = Answering(document, request =>
            {
                request.Rows.RemoveAt(1);
                request.Apply();
                request.Sync();
                request.Action = CadDialogAction.Cancel;
                return true;
            });

            Run(session, "BATTMAN");

            Assert.All(Inserts(document), insert =>
                Assert.Equal(new[] { "GRID" }, insert.AttributeCollection.Select(a => a.Tag))
            );
            Assert.Equal("B", Inserts(document)[0].AttributeCollection.Single().TextString);
            Assert.Equal("C", Inserts(document)[1].AttributeCollection.Single().TextString);
        }
    }
}
