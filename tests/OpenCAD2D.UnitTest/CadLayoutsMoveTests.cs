using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Core tests for E1 (U9 M1): <see cref="CadLayouts.Move(CadDocument, string, string)"/>, multi-layout move,
    /// <see cref="CadLayouts.Copy"/>, DXF TabOrder persistence, undo/redo, and <see cref="GlobalSettings"/> layout tab keys.
    /// </summary>
    public sealed class CadLayoutsMoveTests
    {
        private static CadDocument ThreeLayouts()
        {
            var db = new DxfDatabase("AC1027");
            CadTemplate.UseMillimetreSheet(db);
            CadDocument document = CadDocument.From(db, "sheets.dxf");
            CadLayouts.Add(document, "Layout2", "A3", true);
            CadLayouts.Add(document, "Layout3", "A3", true);
            return document;
        }

        private static string NewTempFolder()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gk", "uic2e1-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        private static void DeleteTempFolder(string folder)
        {
            try
            {
                Directory.Delete(folder, true);
            }
            catch (IOException) { }
        }

        private static string[] SpaceNames(CadDocument document) => document.Spaces.Select(s => s.Name).ToArray();

        [Fact]
        public void MovingALayoutToEnd_ReordersSpacesAndTabOrder_InOneUndoStep_AndSavesToDxf()
        {
            CadDocument document = ThreeLayouts();
            Assert.Equal(new[] { "Model", "Layout1", "Layout2", "Layout3" }, SpaceNames(document));

            CadLayouts.Move(document, "Layout1", null);

            Assert.Equal(new[] { "Model", "Layout2", "Layout3", "Layout1" }, SpaceNames(document));
            Assert.Equal("TABORDER", document.NextUndo.Name);
            Assert.Equal(1, document.Spaces[1].Layout.TabOrder);
            Assert.Equal(2, document.Spaces[2].Layout.TabOrder);
            Assert.Equal(3, document.Spaces[3].Layout.TabOrder);

            // Round-trip through DXF keeps the reordered TabOrder.
            string folder = NewTempFolder();

            try
            {
                string path = Path.Combine(folder, "reordered.dxf");
                document.SaveAs(path);
                CadDocument reopened = CadDocument.Open(path);
                Assert.Equal(new[] { "Model", "Layout2", "Layout3", "Layout1" }, SpaceNames(reopened));
            }
            finally
            {
                DeleteTempFolder(folder);
            }

            // One Undo restores the original order; Redo restores the move.
            Assert.True(document.Undo());
            Assert.Equal(new[] { "Model", "Layout1", "Layout2", "Layout3" }, SpaceNames(document));
            Assert.True(document.Redo());
            Assert.Equal(new[] { "Model", "Layout2", "Layout3", "Layout1" }, SpaceNames(document));
        }

        [Fact]
        public void MovingMultipleLayoutsBeforeTarget_PreservesRelativeOrder_InOneUndoStep()
        {
            CadDocument document = ThreeLayouts();
            CadLayouts.Add(document, "Layout4", "A3", true);
            Assert.Equal(new[] { "Model", "Layout1", "Layout2", "Layout3", "Layout4" }, SpaceNames(document));

            CadLayouts.Move(document, new[] { "Layout4", "Layout2" }, "Layout1");

            Assert.Equal(new[] { "Model", "Layout2", "Layout4", "Layout1", "Layout3" }, SpaceNames(document));
            Assert.Equal("TABORDER", document.NextUndo.Name);

            Assert.True(document.Undo());
            Assert.Equal(new[] { "Model", "Layout1", "Layout2", "Layout3", "Layout4" }, SpaceNames(document));
        }

        [Fact]
        public void MovingLayoutToSameSpot_CreatesNoUndoStep_AndRefusesModel()
        {
            CadDocument document = ThreeLayouts();
            CadUndoStep undoBefore = document.NextUndo;

            CadLayouts.Move(document, "Layout1", "Layout2");
            Assert.Same(undoBefore, document.NextUndo);

            Assert.Throws<ArgumentException>(() => CadLayouts.Move(document, "Model", "Layout1"));
            Assert.Throws<ArgumentException>(() => CadLayouts.Move(document, "Layout1", "Model"));
            Assert.Throws<ArgumentException>(() => CadLayouts.Move(document, "Missing", null));
        }

        [Fact]
        public void CopyingLayoutsBeforeTarget_NamesAsAutoCadAndPlacesInOneUndoStep()
        {
            CadDocument document = ThreeLayouts();

            var copies = CadLayouts.Copy(document, new[] { "Layout1" }, "Layout2");

            Assert.Single(copies);
            Assert.Equal("Layout1 (2)", copies[0].Name);
            Assert.Equal(new[] { "Model", "Layout1", "Layout1 (2)", "Layout2", "Layout3" }, SpaceNames(document));
            Assert.Equal("LAYOUT", document.NextUndo.Name);

            // Second copy of Layout1 gets (3) and goes to the end.
            var second = CadLayouts.Copy(document, new[] { "Layout1" }, null);
            Assert.Equal("Layout1 (3)", second[0].Name);
            Assert.Equal(
                new[] { "Model", "Layout1", "Layout1 (2)", "Layout2", "Layout3", "Layout1 (3)" },
                SpaceNames(document)
            );

            Assert.True(document.Undo());
            Assert.Equal(new[] { "Model", "Layout1", "Layout1 (2)", "Layout2", "Layout3" }, SpaceNames(document));
            Assert.True(document.Undo());
            Assert.Equal(new[] { "Model", "Layout1", "Layout2", "Layout3" }, SpaceNames(document));
        }

        [Fact]
        public void GlobalSettings_RoundTripsLayoutTabsAboveAndShowLayoutTabs()
        {
            string folder = NewTempFolder();

            try
            {
                string path = Path.Combine(folder, "settings.json");
                var settings = new GlobalSettings();
                Assert.True(settings.ShowLayoutTabs);
                Assert.False(settings.LayoutTabsAbove);

                settings.ShowLayoutTabs = false;
                settings.LayoutTabsAbove = true;
                settings.Save(path);

                GlobalSettings loaded = GlobalSettings.Load(path);
                Assert.False(loaded.ShowLayoutTabs);
                Assert.True(loaded.LayoutTabsAbove);

                GlobalSettings cloned = loaded.Clone();
                Assert.False(cloned.ShowLayoutTabs);
                Assert.True(cloned.LayoutTabsAbove);
            }
            finally
            {
                DeleteTempFolder(folder);
            }
        }
    }
}
