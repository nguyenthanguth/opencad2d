using System;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The default folders of the Files tab, under Working Support File Search Path, are listed whole: every kind ("Hatch
    /// patterns", "Drawing templates") is written with its full path and "(default)", as "Hatch patterns: D:\...\Hatches
    /// (default)", and none is cut off, as the rows of AutoCAD's Options > Files are not.
    /// </summary>
    public sealed class FolderPreferenceLabelTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void EveryDefaultFolderKindIsListedWhole_AsKindPathAndDefault_UnderTheWorkingSupportPath()
        {
            string program = Path.Combine(_folder.FullPath, "dll");
            Directory.CreateDirectory(Path.Combine(program, "Fonts"));
            Directory.CreateDirectory(Path.Combine(program, "Hatches"));
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Files");
            dialog.SupportRoots = new CadSupportFolders(program);

            OptionsFileNode working = dialog.FileNodes.Single(n => n.Label == "Working Support File Search Path");
            string[] texts = working.Children.Select(c => c.Text).ToArray();
            var expected = new[]
            {
                ("Fonts", CadSupportKind.Fonts, true),
                ("Hatch patterns", CadSupportKind.Hatches, true),
                ("Linetypes", CadSupportKind.Linetypes, false),
                ("Lisps", CadSupportKind.Lisps, false),
                ("Drawing templates", CadSupportKind.DrawingTemplates, false),
            };

            foreach ((string kind, CadSupportKind support, bool exists) in expected)
            {
                string folder = new CadSupportFolders(program).FolderOf(support);
                string whole = kind + ": " + folder + (exists ? " (default)" : " (default) not found");
                Assert.Contains(whole, texts);
            }

            // None is cut off: the text of an entry is the whole of it, and the tree trims nothing by itself.
            Assert.Equal(expected.Length, texts.Count(t => t.Contains("(default)")));
            Assert.Equal(
                new[] { "Fonts", "Hatch patterns", "Linetypes", "Lisps", "Drawing templates" },
                texts.Select(t => t.Substring(0, t.IndexOf(':'))).ToArray()
            );
        }
    }
}
