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
    /// AutoCAD 2021's typed-line rule: String prompts for names keep the whole typed line, while raw prompts that end at a space
    /// such as <c>(getstring)</c> split at spaces, and one-line commands ending in space-taking text keep the text whole. Driven with no window.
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
        public void Execute_KeepsTypedNamesWithSpacesWhole_AndSplitsGetstringWithoutT()
        {
            MainViewModel model = Opened();
            string initialLayer = model.Document.Database.Clayer;

            // AutoCAD 2021 typed (stdin, rev2-misc70 q2/q3/q5): -LAYER N given "L1 S L1" creates one layer
            // "L1 S L1" (CLAYER stays unchanged); -RENAME LA and SETVAR CLAYER keep spaces in typed names.
            model.Execute("-LAYER");
            model.Execute("N");
            model.Execute("L1 S L1");
            model.Execute(string.Empty);

            Assert.True(model.Document.Database.LayerTable.Has("L1 S L1"));
            Assert.False(model.Document.Database.LayerTable.Has("L1"));
            Assert.Equal(initialLayer, model.Document.Database.Clayer);

            model.Execute("-RENAME");
            model.Execute("LA");
            model.Execute("L1 S L1");
            model.Execute("New Name");

            Assert.False(model.Document.Database.LayerTable.Has("L1 S L1"));
            Assert.True(model.Document.Database.LayerTable.Has("New Name"));

            model.Execute("SETVAR");
            model.Execute("CLAYER");
            model.Execute("New Name");
            Assert.Equal("New Name", model.Document.Database.Clayer);

            // At (getstring) without T, "ab cd" ends at the space and answers two getstring prompts in a row;
            // a double-quoted token "\"ab cd\"" is kept whole with quotes stripped.
            model.Execute("(setq r1 (list (getstring \"A: \") (getstring \"B: \")))");
            model.Execute("ab cd");
            Assert.Equal("(\"ab\" \"cd\")", model.History.Last());

            model.Execute("(setq q1 (getstring \"Q: \"))");
            model.Execute("\"ab cd\"");
            Assert.Equal("\"ab cd\"", model.History.Last());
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

        [Fact]
        public void Execute_KeepsTypedBlockNamesWithSpacesWhole_WhileSpacebarStillEndsPrompt()
        {
            MainViewModel model = Opened();

            model.Execute("-BLOCK");
            Assert.Contains("Enter block name or", model.Session.Prompt.Text, StringComparison.Ordinal);
            Assert.False(model.PromptTakesSpaces);
            model.Execute("Door Frame");
            model.Execute("0,0");
            model.Execute("L");
            model.Execute(string.Empty);
            Assert.True(model.Document.Database.BlockTable.Has("Door Frame"));

            model.Execute("-INSERT Door Frame");
            Assert.Contains("Specify insertion point", model.Session.Prompt.Text, StringComparison.Ordinal);
            model.Execute("5,5");
            model.Execute("1");
            model.Execute("1");
            model.Execute("0");
            Assert.Contains(model.Document.ModelSpace.Block.OfType<DxfBlockReference>(), r =>
                r.Name == "Door Frame" && Math.Abs(r.Position.X - 5.0) < 1e-6
            );

            model.Execute("-BEDIT Door Frame");
            Assert.NotNull(model.Document.BlockEditor);
            Assert.Equal("Door Frame", model.Document.BlockEditor.Name);
            model.Execute("BCLOSE");
            Assert.Null(model.Document.BlockEditor);
        }
    }
}
