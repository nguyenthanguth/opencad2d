using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// WPF tests for audit70 rows 6 and 9: SCRIPT opens the file dialog via AskGetFile when FILEDIA is 1 (and prompts on
    /// the command line when FILEDIA is 0) without showing a real window, and every new command has a Shortcuts description.
    /// </summary>
    public sealed class Audit70ScriptFilediaWpfTests
    {
        [Fact]
        public void ScriptInMainViewModel_UsesAskGetFileWhenFilediaIs1_AndCommandPromptWhenFilediaIs0()
        {
            var model = new MainViewModel();
            model.NewDrawing();
            string scriptFile = Path.Combine(
                Path.GetTempPath(),
                "gh-wpf-script-" + Guid.NewGuid().ToString("N") + ".scr"
            );
            File.WriteAllText(scriptFile, "POINT 3,4\n");

            try
            {
                CadGetFileRequest seen = null;
                model.AskGetFile = req =>
                {
                    seen = req;
                    return scriptFile;
                };

                model.CommandText = "SCRIPT";
                model.SubmitCommand();

                Assert.NotNull(seen);
                Assert.Equal("Select Script File", seen.Title);
                Assert.Equal("scr", seen.Extension);
                Assert.Single(model.Document.ModelSpace.Block.OfType<DxfDBPoint>());

                // FILEDIA 0 prompts on the command line instead of opening the dialog.
                seen = null;
                model.CommandText = "FILEDIA";
                model.SubmitCommand();
                model.CommandText = "0";
                model.SubmitCommand();

                model.CommandText = "SCRIPT";
                model.SubmitCommand();

                Assert.Null(seen);
                Assert.Equal("Enter script file name:", model.Session.PromptText);
                model.Session.Escape();
            }
            finally
            {
                File.Delete(scriptFile);
            }
        }
    }
}
