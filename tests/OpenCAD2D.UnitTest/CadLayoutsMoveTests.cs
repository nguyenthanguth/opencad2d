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

        [Fact]
        public void MovingLayouts_WhenLayoutRecordLacksGroup71_Inserts71InsideAcDbLayoutAndSurvivesDxfAndDwg()
        {
            string folder = NewTempFolder();

            try
            {
                CadDocument seed = ThreeLayouts();
                string seedPath = Path.Combine(folder, "seed.dxf");
                seed.SaveAs(seedPath);
                string dxf = File.ReadAllText(seedPath);

                // Strip group 71 from every paper-space LAYOUT record's AcDbLayout subclass, and also add an AcDbObject
                // subclass marker before AcDbPlotSettings on Layout2 to mimic foreign DXF writers.
                string[] lines = dxf.Replace("\r\n", "\n").Split('\n');
                var rebuilt = new System.Collections.Generic.List<string>(lines.Length);
                bool inLayout = false;
                bool inAcDbLayout = false;
                int layoutIndex = 0;

                for (int i = 0; i + 1 < lines.Length; i += 2)
                {
                    string code = lines[i].Trim();
                    string value = lines[i + 1].Trim();

                    if (code == "0")
                    {
                        inLayout = string.Equals(value, "LAYOUT", StringComparison.Ordinal);
                        inAcDbLayout = false;

                        if (inLayout)
                        {
                            layoutIndex++;
                        }
                    }
                    else if (inLayout && code == "100")
                    {
                        if (layoutIndex == 3 && string.Equals(value, "AcDbPlotSettings", StringComparison.Ordinal))
                        {
                            rebuilt.Add("100");
                            rebuilt.Add("AcDbObject");
                        }

                        inAcDbLayout = string.Equals(value, "AcDbLayout", StringComparison.Ordinal);
                    }
                    else if (inAcDbLayout && code == "71" && layoutIndex > 1)
                    {
                        continue;
                    }

                    rebuilt.Add(lines[i]);
                    rebuilt.Add(lines[i + 1]);
                }

                if (lines.Length % 2 == 1)
                {
                    rebuilt.Add(lines[lines.Length - 1]);
                }

                DxfDatabase parsed = DxfDatabase.Parse(string.Join("\n", rebuilt));
                CadDocument document = CadDocument.From(parsed, "no71.dxf");
                Assert.Equal(new[] { "Model", "Layout1", "Layout2", "Layout3" }, SpaceNames(document));
                Assert.All(document.Spaces.Skip(1), s => Assert.Equal(0, s.Layout.TabOrder));

                CadLayouts.Move(document, "Layout1", null);

                Assert.Equal(new[] { "Model", "Layout2", "Layout3", "Layout1" }, SpaceNames(document));
                Assert.Equal(new[] { 1, 2, 3 }, document.Spaces.Skip(1).Select(s => s.Layout.TabOrder).ToArray());

                // Save as DXF and verify group 71 landed inside AcDbLayout (before group 10) for every paper layout.
                string dxfPath = Path.Combine(folder, "no71-reordered.dxf");
                document.SaveAs(dxfPath);
                string[] saved = File.ReadAllText(dxfPath).Replace("\r\n", "\n").Split('\n');
                var layout71Locations = new System.Collections.Generic.Dictionary<string, bool>(StringComparer.Ordinal);
                bool readingLayout = false;
                bool readingAcDbLayout = false;
                string currentName = null;
                bool saw71 = false;
                bool saw10Before71 = false;

                for (int i = 0; i + 1 < saved.Length; i += 2)
                {
                    string code = saved[i].Trim();
                    string value = saved[i + 1].Trim();

                    if (code == "0")
                    {
                        if (readingLayout && currentName != null)
                        {
                            layout71Locations[currentName] = saw71 && !saw10Before71;
                        }

                        readingLayout = string.Equals(value, "LAYOUT", StringComparison.Ordinal);
                        readingAcDbLayout = false;
                        currentName = null;
                        saw71 = false;
                        saw10Before71 = false;
                    }
                    else if (readingLayout && code == "100")
                    {
                        readingAcDbLayout = string.Equals(value, "AcDbLayout", StringComparison.Ordinal);
                    }
                    else if (readingAcDbLayout)
                    {
                        if (code == "1" && currentName == null)
                        {
                            currentName = value;
                        }
                        else if (code == "71")
                        {
                            saw71 = true;
                        }
                        else if (code == "10" && !saw71)
                        {
                            saw10Before71 = true;
                        }
                    }
                }

                if (readingLayout && currentName != null)
                {
                    layout71Locations[currentName] = saw71 && !saw10Before71;
                }

                Assert.True(
                    layout71Locations["Layout1"],
                    "Layout1 must place group 71 inside AcDbLayout before group 10."
                );
                Assert.True(
                    layout71Locations["Layout2"],
                    "Layout2 must place group 71 inside AcDbLayout before group 10."
                );
                Assert.True(
                    layout71Locations["Layout3"],
                    "Layout3 must place group 71 inside AcDbLayout before group 10."
                );

                CadDocument reopenedDxf = CadDocument.Open(dxfPath);
                Assert.Equal(new[] { "Model", "Layout2", "Layout3", "Layout1" }, SpaceNames(reopenedDxf));
                Assert.Equal(new[] { 1, 2, 3 }, reopenedDxf.Spaces.Skip(1).Select(s => s.Layout.TabOrder).ToArray());

                string dwgPath = Path.Combine(folder, "no71-reordered.dwg");
                document.SaveAs(dwgPath);
                CadDocument reopenedDwg = CadDocument.Open(dwgPath);
                Assert.Equal(new[] { "Model", "Layout2", "Layout3", "Layout1" }, SpaceNames(reopenedDwg));
                Assert.Equal(new[] { 1, 2, 3 }, reopenedDwg.Spaces.Skip(1).Select(s => s.Layout.TabOrder).ToArray());
            }
            finally
            {
                DeleteTempFolder(folder);
            }
        }
    }
}
