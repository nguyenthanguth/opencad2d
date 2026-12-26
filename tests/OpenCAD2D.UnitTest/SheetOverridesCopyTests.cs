using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What a layout's own viewport keeps of layers, frozen ones and overrides, after LAYOUT Copy, LAYOUT Template and WBLOCK *,
    /// as AutoCAD 2021 does (measured in accoreconsole): a copy takes the frozen layers and the overrides of colour, linetype
    /// and lineweight, not of transparency; a layout of a template takes the frozen layers only; a whole drawing keeps all.
    /// </summary>
    public class SheetOverridesCopyTests
    {
        private static CadCommandSession Sheet(out CadDocument document)
        {
            var db = new DxfDatabase("AC1032");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "A", ColorIndex = 3 });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "B", ColorIndex = 4 });
            document = CadDocument.From(db, "copied-sheet.dxf");
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            Run(session, "CLAYER", "A", "LINE", P(0, 150), P(100, 150), Enter, "CLAYER", "B");
            Run(session, "LINE", P(0, 160), P(100, 160), Enter, "CLAYER", "0");
            Run(session, "VPLAYER", "Color", "1", "A", "Current", "Ltype", "Hidden", "A", "Current");
            Run(
                session,
                "LWeight",
                "0.50",
                "A",
                "Current",
                "TRansparency",
                "50",
                "A",
                "Current",
                "Freeze",
                "B",
                "Current"
            );
            Run(session, Enter);
            return session;
        }

        private static DxfViewport SheetViewport(DxfDatabase database, string layout) =>
            database
                .Layouts.Single(l => l.LayoutName == layout)
                .BlockTableRecord.OfType<DxfViewport>()
                .Single(v => !v.IsErased && v.Number == 1);

        private static void Keeps(DxfDatabase database, string layout, bool colorAndLines, bool transparency)
        {
            DxfViewport sheet = SheetViewport(database, layout);
            Assert.Equal("B", Assert.Single(sheet.GetFrozenLayers()).Name);
            DxfLayerViewportProperties look = database.LayerTable["A"].GetViewportOverrides(sheet);
            Assert.Equal(colorAndLines, look.IsColorOverridden);
            Assert.Equal(colorAndLines, look.IsLinetypeOverridden);
            Assert.Equal(colorAndLines, look.IsLineWeightOverridden);
            Assert.Equal(transparency, look.IsTransparencyOverridden);
        }

        [Fact]
        public void ACopiedLayoutKeepsTheFrozenLayersAndAllOverridesButTransparency()
        {
            CadCommandSession session = Sheet(out CadDocument document);
            string from = document.Spaces[1].Name;

            Run(session, "LAYOUT", "Copy", from, "Again");

            Keeps(document.Database, "Again", colorAndLines: true, transparency: false);
            Keeps(document.Database, from, colorAndLines: true, transparency: true);
            Assert.True(document.Undo());
            Assert.DoesNotContain(document.Database.Layouts, l => l.LayoutName == "Again");
        }

        [Fact]
        public void ALayoutOfATemplateKeepsTheFrozenLayersAndNoOverride()
        {
            Sheet(out CadDocument source);
            string from = source.Spaces[1].Name;
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                source.SaveAs(path, null, null);
                CadDocument document = Blank();

                Run(Session(document), "LAYOUT", "Template", path, from);

                DxfLayout made = document.Database.Layouts.Single(l =>
                    l.LayoutName.EndsWith(from) && l.LayoutName != from
                );
                Keeps(document.Database, made.LayoutName, colorAndLines: false, transparency: false);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void AWholeDrawingWrittenByWblockKeepsThemAll()
        {
            CadCommandSession session = Sheet(out CadDocument document);
            string from = document.Spaces[1].Name;
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                Run(session, "-WBLOCK", path, "*");

                Keeps(CadDocument.Open(path).Database, from, colorAndLines: true, transparency: true);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
