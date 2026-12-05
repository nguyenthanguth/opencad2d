using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The window types a space only where AutoCAD 2021 takes it as part of the answer (<see cref="MainViewModel.PromptTakesSpaces"/>)
    /// and takes Space as Enter elsewhere: the text of TEXT and a text variable such as POLARADDANG take it, the list of object
    /// snap modes of -OSNAP and a layer name do not. Submitting a whole line through <see cref="MainViewModel.Execute"/> follows
    /// the same rule as scripts and MCP. Driven with no window.
    /// </summary>
    public sealed class StringPromptSpacesWindowTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Opened()
        {
            string room = _folder.Write("room-" + Guid.NewGuid().ToString("N") + ".dxf", TestFiles.Room(out _, out _));
            var model = new MainViewModel();
            Assert.True(model.Open(room));
            return model;
        }

        [Fact]
        public void TheListOfObjectSnapModes_AndALayerName_EndAtASpace()
        {
            MainViewModel model = Opened();

            model.Execute("-OSNAP");
            Assert.Contains("Enter list of object snap modes", model.Session.Prompt.Text, StringComparison.Ordinal);
            Assert.False(model.PromptTakesSpaces);
            model.Session.Escape();

            model.Execute("-LAYER");
            model.Execute("N");
            Assert.Contains("Enter name list for new layer", model.Session.Prompt.Text, StringComparison.Ordinal);
            Assert.False(model.PromptTakesSpaces);
            model.Session.Escape();
        }

        [Fact]
        public void TheTextOfTEXT_AndAFreeTextVariable_TakeSpaces()
        {
            MainViewModel model = Opened();

            model.Execute("TEXT");
            model.Execute("0,0");
            model.Execute("2");
            model.Execute("0");
            Assert.Contains("Enter text", model.Session.Prompt.Text, StringComparison.Ordinal);
            Assert.True(model.PromptTakesSpaces);
            model.Session.Escape();

            model.Execute("SETVAR");
            model.Execute("POLARADDANG");
            Assert.Contains("Enter new value for POLARADDANG", model.Session.Prompt.Text, StringComparison.Ordinal);
            Assert.True(model.PromptTakesSpaces);
            model.Session.Escape();
        }

        [Fact]
        public void Execute_AtAStringPromptWithoutTakesSpaces_SplitsAtSpaces_AsScriptsAndAutoCadDo()
        {
            MainViewModel model = Opened();

            // At -LAYER N ("Enter name list for new layer(s):", TakesSpaces == false), "L1 S L1" creates layer L1
            // and runs S -> L1 instead of creating one layer named "L1 S L1".
            model.Execute("-LAYER");
            model.Execute("N");
            model.Execute("L1 S L1");
            model.Execute(string.Empty);

            Assert.True(model.Document.Database.LayerTable.Has("L1"));
            Assert.False(model.Document.Database.LayerTable.Has("L1 S L1"));
            Assert.Equal("L1", model.Document.Database.Clayer);

            // At -RENAME LA ("Enter old layer name:", TakesSpaces == false), "L1 L2" renames L1 to L2.
            model.Execute("-RENAME");
            model.Execute("LA");
            model.Execute("L1 L2");

            Assert.False(model.Document.Database.LayerTable.Has("L1"));
            Assert.True(model.Document.Database.LayerTable.Has("L2"));

            // At (getstring), "ab cd" answers two getstring prompts in a row as AutoCAD 2021 does.
            model.Execute("(setq r1 (list (getstring \"A: \") (getstring \"B: \")))");
            model.Execute("ab cd");
            Assert.Equal("(\"ab\" \"cd\")", model.History.Last());
        }

        [Fact]
        public void Execute_KeepsSpacesWholeAtPromptsThatTakeSpaces_EvenOnOneLineWithTheCommand()
        {
            MainViewModel model = Opened();

            model.Execute("TEXT 0,0 2.5 0 Room 101");
            model.Execute(string.Empty);

            Assert.Contains(model.Document.ModelSpace.Block.OfType<DxfDBText>(), t => t.TextString == "Room 101");

            model.Execute("-TEXT 0,10 2.5 0 Hello World");
            Assert.False(model.Session.IsRunning);
            Assert.Contains(model.Document.ModelSpace.Block.OfType<DxfDBText>(), t => t.TextString == "Hello World");

            model.Execute("-MTEXT 0,20 50,10 One line MText");
            model.Execute(string.Empty);
            Assert.False(model.Session.IsRunning);
            Assert.Contains(model.Document.ModelSpace.Block.OfType<DxfMText>(), m => m.Text == "One line MText");

            model.Execute("(setq r2 (getstring T \"T2: \"))");
            model.Execute("  ab cd  ");
            Assert.Equal("\"  ab cd  \"", model.History.Last());
        }

        [Fact]
        public void DroppingAScriptWhoseFolderHasSpaces_StillRunsTheScript()
        {
            string sub = Path.Combine(_folder.FullPath, "folder with space");
            Directory.CreateDirectory(sub);
            string script = Path.Combine(sub, "draw line.scr");
            File.WriteAllText(script, "_.LINE\n0,0\n10,10\n\n");

            MainViewModel model = Opened();
            int before = model.Document.ModelSpace.Block.OfType<DxfLine>().Count();

            model.DropFiles(new[] { script });

            Assert.Equal(before + 1, model.Document.ModelSpace.Block.OfType<DxfLine>().Count());
        }
    }
}
