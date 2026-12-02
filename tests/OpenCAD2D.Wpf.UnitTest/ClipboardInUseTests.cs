using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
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

                window.CopyLines();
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

                window.CopyLines();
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
    }
}
