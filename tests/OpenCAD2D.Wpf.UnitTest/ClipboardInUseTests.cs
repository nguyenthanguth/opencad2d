using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A copy while another program holds the clipboard (Windows answers CLIPBRD_E_CANT_OPEN, 0x800401D0, as a COMException): the
    /// Copy of the text window, MCPCONFIG, the Characters to copy of the character map and CUTCLIP try again a few times, and
    /// where the clipboard stays in use say "The clipboard is in use by another program: try again." and go on, never an
    /// error. Every clipboard here is a seam of the test's own, never the real one.
    /// </summary>
    public sealed class ClipboardInUseTests : IDisposable
    {
        private const int ClipboardCantOpen = unchecked((int)0x800401D0);
        private const string Busy = "The clipboard is in use by another program: try again.";
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        /// <summary>A clipboard write that is held for the first calls it gets, then goes through.</summary>
        private sealed class HeldClipboard
        {
            private readonly int _heldFor;

            public HeldClipboard(int heldFor) => _heldFor = heldFor;

            public int Calls { get; private set; }

            public List<string> Copied { get; } = new List<string>();

            public void Write(string text)
            {
                Calls++;

                if (Calls <= _heldFor)
                {
                    throw new COMException("OpenClipboard Failed", ClipboardCantOpen);
                }

                Copied.Add(text);
            }

            public string Read(string text)
            {
                Calls++;

                if (Calls <= _heldFor)
                {
                    throw new COMException("OpenClipboard Failed", ClipboardCantOpen);
                }

                return text;
            }
        }

        private static CadMTextEditBox OpenMText(string contents, out MainViewModel model)
        {
            var database = new DxfDatabase("AC1027");
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
                Width = 50.0,
                Contents = contents,
            };
            database.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(database, "notes.dxf");
            model = new MainViewModel();
            model.OpenDocument(document, "notes.dxf");
            Assert.True(model.EditTextAt(mtext.Handle));
            return new CadMTextEditBox { Document = document, Model = model.TextEditor };
        }

        private string AppWithServer()
        {
            string app = Path.Combine(_folder.FullPath, "app");
            Directory.CreateDirectory(app);
            File.WriteAllText(Path.Combine(app, "OpenCAD2D.Mcp.exe"), string.Empty);
            return app;
        }

        [Fact]
        public void CopyLines_WithTheClipboardHeldTwice_TriesAgainAndCopiesWithNothingSaid()
        {
            var clipboard = new HeldClipboard(2);
            var said = new List<string>();

            TextWindowTextBoxTests.OnSta(() =>
            {
                var model = new TextWindowViewModel(
                    new ObservableCollection<string> { "Command: LINE", "Command: ARC" }
                )
                {
                    WriteClipboardText = clipboard.Write,
                    Tell = said.Add,
                };
                var window = new TextWindow(model);

                try
                {
                    window.CopyLines();
                }
                finally
                {
                    window.Close();
                }
            });

            Assert.Equal(3, clipboard.Calls);
            Assert.Equal("Command: LINE\r\nCommand: ARC", Assert.Single(clipboard.Copied));
            Assert.Empty(said);
        }

        [Fact]
        public void CopyLines_WithTheClipboardAlwaysHeld_RaisesNothingAndSaysSo()
        {
            var clipboard = new HeldClipboard(int.MaxValue);
            var said = new List<string>();

            TextWindowTextBoxTests.OnSta(() =>
            {
                var model = new TextWindowViewModel(new ObservableCollection<string> { "Command: LINE" })
                {
                    WriteClipboardText = clipboard.Write,
                    Tell = said.Add,
                };
                var window = new TextWindow(model);

                try
                {
                    window.CopyLines();
                }
                finally
                {
                    window.Close();
                }
            });

            Assert.Equal(5, clipboard.Calls);
            Assert.Empty(clipboard.Copied);
            Assert.Equal(new[] { Busy }, said);
        }

        [Fact]
        public void McpConfig_WithTheClipboardHeldTwice_TriesAgainAndCopies()
        {
            var clipboard = new HeldClipboard(2);
            var model = new MainViewModel { AppFolder = AppWithServer(), WriteClipboardText = clipboard.Write };

            model.Execute("MCPCONFIG");

            Assert.Equal(3, clipboard.Calls);
            Assert.Contains("mcpServers", Assert.Single(clipboard.Copied));
            Assert.Equal(
                new[]
                {
                    "Command: MCPCONFIG",
                    "MCP config copied: paste it into your MCP client's settings (mcpServers).",
                },
                model.History.ToArray()
            );
        }

        [Fact]
        public void McpConfig_WithTheClipboardAlwaysHeld_SaysSoOnTheCommandLineAndDoesNotSayItCopied()
        {
            var clipboard = new HeldClipboard(int.MaxValue);
            var model = new MainViewModel { AppFolder = AppWithServer(), WriteClipboardText = clipboard.Write };

            model.Execute("MCPCONFIG");

            Assert.Equal(5, clipboard.Calls);
            Assert.Equal(new[] { "Command: MCPCONFIG", Busy }, model.History.ToArray());
        }

        [Fact]
        public void CopyOfTheCommandLineMenu_WithTheClipboardAlwaysHeld_SaysSoAndDoesNotThrow()
        {
            var clipboard = new HeldClipboard(int.MaxValue);
            var model = new MainViewModel { WriteClipboardText = clipboard.Write };

            bool copied = model.CopyHistorySelection("Command: LINE");

            Assert.False(copied);
            Assert.Equal(new[] { Busy }, model.History.ToArray());
        }

        [Fact]
        public void TheCharacterMap_WithTheClipboardHeldTwice_CopiesAndWithItAlwaysHeldSaysSoAndNotCopied()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                var held = new HeldClipboard(2);
                var map = new CharacterMapViewModel("Arial") { SetClipboardText = held.Write };
                map.Selected = map.Cells.First();
                map.Select();

                map.Copy();

                Assert.Equal(3, held.Calls);
                Assert.StartsWith("Copied", map.Message);

                var stuck = new HeldClipboard(int.MaxValue);
                var other = new CharacterMapViewModel("Arial") { SetClipboardText = stuck.Write };
                other.Selected = other.Cells.First();
                other.Select();

                other.Copy();

                Assert.Equal(Busy, other.Message);
                Assert.Empty(stuck.Copied);
            });
        }

        [Fact]
        public void CutClip_WithTheClipboardAlwaysHeld_KeepsTheObjectsAndSaysTheyWereNotCopied()
        {
            var held = new HeldClipboard(int.MaxValue);
            var model = new MainViewModel
            {
                Clipboard = new CadWindowsClipboard(data =>
                    held.Write(data.GetData(CadClipboardData.Format) as string)
                ),
            };
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(
                new DxfLine { StartPoint = new GeoPoint3(0, 0, 0), EndPoint = new GeoPoint3(100, 0, 0) }
            );
            CadDocument drawing = CadDocument.From(database, "plan.dxf");
            model.OpenDocument(drawing, "plan.dxf");

            model.Execute("CUTCLIP");
            model.Execute("ALL");
            model.Enter();

            Assert.Equal(5, held.Calls);
            Assert.Single(drawing.ModelSpace.Block.Cast<DxfEntity>());
            Assert.Contains("The objects could not be copied to the Clipboard: " + Busy, model.History.ToArray());
        }

        [Fact]
        public void CopyClip_WithTheClipboardHeldTwice_TriesAgainAndCopiesTheObjects()
        {
            var held = new HeldClipboard(2);
            var model = new MainViewModel
            {
                Clipboard = new CadWindowsClipboard(data =>
                    held.Write(data.GetData(CadClipboardData.Format) as string)
                ),
            };
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(
                new DxfLine { StartPoint = new GeoPoint3(0, 0, 0), EndPoint = new GeoPoint3(100, 0, 0) }
            );
            model.OpenDocument(CadDocument.From(database, "plan.dxf"), "plan.dxf");

            model.Execute("COPYCLIP");
            model.Execute("ALL");
            model.Enter();

            Assert.Equal(3, held.Calls);
            Assert.Single(held.Copied);
        }

        [Fact]
        public void MTextEditor_CtrlCAndCtrlX_WithTheClipboardAlwaysHeld_KeepTheTextAndSaySo()
        {
            var heldCopy = new HeldClipboard(int.MaxValue);
            var heldCut = new HeldClipboard(int.MaxValue);
            MainViewModel model = null;
            string afterCopy = null;
            string afterCut = null;

            TextWindowTextBoxTests.OnSta(() =>
            {
                CadMTextEditBox box = OpenMText("Hello World", out model);
                box.WriteClipboardText = heldCopy.Write;
                model.TextEditor.Editor.Select(0, 5);

                Assert.True(box.HandleKey(Key.C, ModifierKeys.Control));
                afterCopy = model.TextEditor.Editor.Text;

                box.WriteClipboardText = heldCut.Write;
                Assert.True(box.HandleKey(Key.X, ModifierKeys.Control));
                afterCut = model.TextEditor.Editor.Text;
            });

            Assert.Equal(5, heldCopy.Calls);
            Assert.Equal(5, heldCut.Calls);
            Assert.Empty(heldCopy.Copied);
            Assert.Empty(heldCut.Copied);
            Assert.Equal("Hello World", afterCopy);
            Assert.Equal("Hello World", afterCut);
            Assert.Equal(2, model.History.Count(line => line == Busy));
        }

        [Fact]
        public void MTextEditor_CtrlCAndCtrlX_WithTheClipboardHeldTwice_TryAgainCopyAndCutWithNothingSaid()
        {
            var heldCopy = new HeldClipboard(2);
            var heldCut = new HeldClipboard(2);
            MainViewModel model = null;
            string afterCut = null;

            TextWindowTextBoxTests.OnSta(() =>
            {
                CadMTextEditBox box = OpenMText("Hello World", out model);
                box.WriteClipboardText = heldCopy.Write;
                model.TextEditor.Editor.Select(0, 5);

                Assert.True(box.HandleKey(Key.C, ModifierKeys.Control));

                box.WriteClipboardText = heldCut.Write;
                Assert.True(box.HandleKey(Key.X, ModifierKeys.Control));
                afterCut = model.TextEditor.Editor.Text;
            });

            Assert.Equal(3, heldCopy.Calls);
            Assert.Equal(3, heldCut.Calls);
            Assert.Equal("Hello", Assert.Single(heldCopy.Copied));
            Assert.Equal("Hello", Assert.Single(heldCut.Copied));
            Assert.Equal(" World", afterCut);
            Assert.DoesNotContain(Busy, model.History.ToArray());
        }

        [Fact]
        public void MTextEditor_CtrlV_WithTheClipboardAlwaysHeld_PastesNothingAndSaysSo_AndHeldTwicePastes()
        {
            var stuck = new HeldClipboard(int.MaxValue);
            var held = new HeldClipboard(2);
            MainViewModel model = null;
            string afterStuck = null;
            string afterHeld = null;

            TextWindowTextBoxTests.OnSta(() =>
            {
                CadMTextEditBox box = OpenMText("Hello", out model);
                model.TextEditor.Editor.MoveTo(5, false);
                box.ReadClipboardText = () => stuck.Read(" World");

                Assert.True(box.HandleKey(Key.V, ModifierKeys.Control));
                afterStuck = model.TextEditor.Editor.Text;

                box.ReadClipboardText = () => held.Read(" World");
                Assert.True(box.HandleKey(Key.V, ModifierKeys.Control));
                afterHeld = model.TextEditor.Editor.Text;
            });

            Assert.Equal(5, stuck.Calls);
            Assert.Equal(3, held.Calls);
            Assert.Equal("Hello", afterStuck);
            Assert.Equal("Hello World", afterHeld);
            Assert.Equal(1, model.History.Count(line => line == Busy));
        }

        [Fact]
        public void SystemVariables_CtrlC_WithTheClipboardAlwaysHeld_TellsTheStatusLine_AndHeldTwiceCopies()
        {
            var model = new MainViewModel();
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            var stuck = new HeldClipboard(int.MaxValue);
            var held = new HeldClipboard(2);
            string statusWhenStuck = null;
            string statusLineText = null;
            string statusAfterSuccess = null;

            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var dialog = new SystemVariablesViewModel(model))
                {
                    dialog.Selected = dialog.Rows.Single(r => r.Name == "LTSCALE");
                    var window = new SystemVariablesWindow(dialog) { WriteClipboardText = stuck.Write };

                    try
                    {
                        FrameworkElement root = window.Body;
                        window.Content = null;
                        root.DataContext = dialog;
                        root.Measure(new Size(900, 560));
                        root.Arrange(new Rect(0, 0, 900, 560));
                        root.UpdateLayout();

                        Assert.False(window.CopySelected());
                        statusWhenStuck = dialog.StatusText;
                        statusLineText = ((TextBlock)window.FindName("StatusLine")).Text;

                        window.WriteClipboardText = held.Write;
                        Assert.True(window.CopySelected());
                        statusAfterSuccess = dialog.StatusText;
                    }
                    finally
                    {
                        window.Close();
                    }
                }
            });

            Assert.Equal(5, stuck.Calls);
            Assert.Empty(stuck.Copied);
            Assert.Equal(Busy, statusWhenStuck);
            Assert.Equal(Busy, statusLineText);
            Assert.Equal(3, held.Calls);
            Assert.Equal("LTSCALE = 1.0000", Assert.Single(held.Copied));
            Assert.DoesNotContain(Busy, statusAfterSuccess);
        }
    }
}
