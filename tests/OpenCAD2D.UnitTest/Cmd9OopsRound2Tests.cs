using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// OOPS after the review of cmd9: what DxfDatabase.UneraseObjects refuses is put back as a copy, a layout renamed since still
    /// gets its objects, OOPS after a PURGE does nothing as AutoCAD 2021 does (accoreconsole: ERASE an INSERT, -PURGE its block,
    /// OOPS: no INSERT and no block), and the copy is told as appended where the entity brought back is told as unerased.
    /// </summary>
    public class Cmd9OopsRound2Tests
    {
        [Fact]
        public void Oops_OfAViewportOfALayout_PutsItBackAsACopy()
        {
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), "vp.dxf");
            CadSpace layout = doc.Spaces.First(s => !s.IsModel);
            Assert.True(doc.ShowSpace(layout).Succeeded);
            CadCommandSession session = Session(doc);
            Run(session, "MVIEW", P(20, 20), P(150, 120));
            DxfViewport viewport = layout.Layout.GetViewports().Single(v => v.Number != 1 && !v.IsErased);

            Run(session, "ERASE", new[] { viewport.Handle }, Enter);
            Assert.DoesNotContain(layout.Layout.GetViewports(), v => v.Number != 1 && !v.IsErased);
            Run(session, "OOPS");

            Assert.Single(layout.Layout.GetViewports(), v => v.Number != 1 && !v.IsErased);
        }

        [Fact]
        public void Oops_AfterTheLayoutWasRenamed_PutsTheObjectsInThatLayout()
        {
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), "renamed.dxf");
            CadSpace layout = doc.Spaces.First(s => !s.IsModel);
            Assert.True(doc.ShowSpace(layout).Succeeded);
            CadCommandSession session = Session(doc);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            string handle = layout.Block.OfType<DxfLine>().Single().Handle;
            string oldName = layout.Name;

            Run(session, "ERASE", new[] { handle }, Enter);
            Run(session, "-LAYOUT", "Rename", oldName, "GH_SHEET");
            Assert.Equal("GH_SHEET", doc.Spaces.First(s => !s.IsModel && s.Block.Handle == layout.Block.Handle).Name);
            Run(session, "OOPS");

            CadSpace renamed = doc.Spaces.Single(s => s.Block.Handle == layout.Block.Handle);
            Assert.Equal(handle, renamed.Block.OfType<DxfLine>().Single().Handle);
            Assert.Empty(doc.ModelSpace.Block.OfType<DxfLine>());
        }

        [Fact]
        public void Oops_AfterAPurgeOfTheBlockOfAnInsertErased_DoesNothing_AsAutoCadDoes()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "GH_NUT" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            db.ModelSpace.AppendEntity(insert);
            CadDocument document = CadDocument.From(db, "purged.dxf");
            CadCommandSession session = Session(document);

            Run(session, "ERASE", new[] { insert.Handle }, Enter);
            Run(session, "-PURGE", "Blocks", "GH_NUT", "N");
            Assert.False(db.BlockTable.Has("GH_NUT"));
            Run(session, "OOPS");

            Assert.Empty(document.ModelSpace.Block.OfType<DxfBlockReference>());
            Assert.False(document.Database.BlockTable.Has("GH_NUT"));
        }

        [Fact]
        public void Oops_AfterTheDrawingWasReadAgain_PutsCopiesBack_ToldAsAppendedUnderNewHandles()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            var log = new List<string>();
            document.ObjectAppended += (s, e) => log.Add("Appended:" + e.Handle);
            document.ObjectErased += (s, e) => log.Add((e.Erased ? "Erased:" : "Unerased:") + e.Handle);

            Run(session, "ERASE", new[] { "A3" }, Enter);
            Run(session, "LINE", P(0, 300), P(10, 300), Enter);
            Assert.True(document.Undo());
            log.Clear();
            var before = new HashSet<string>(All<DxfEntity>(document.ModelSpace).Select(e => e.Handle));
            Run(session, "OOPS");

            string copy = All<DxfEntity>(document.ModelSpace).Select(e => e.Handle).Single(h => !before.Contains(h));
            Assert.Equal(new[] { "Appended:" + copy }, log);
        }
    }
}
