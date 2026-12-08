using System;
using System.IO;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Audit44 WPF app-settings persistence tests for XREFTYPE and XLOADCTL (isolated to a temp settings file, never
    /// touching %AppData%).
    /// </summary>
    public sealed class XrefAudit44WpfTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void XrefTypeAndXloadCtl_RoundTripThroughGlobalSettingsAcrossSessions()
        {
            string settingsFile = Path.Combine(_folder.FullPath, "xref-app-vars.json");
            var first = new MainViewModel { SettingsPath = settingsFile };
            first.OpenDocument(CadDocument.From(TestFiles.Room(out _, out _), "room1.dxf"));

            CadSystemVariable xrefType = first.Session.Registry.FindVariable("XREFTYPE");
            CadSystemVariable xloadCtl = first.Session.Registry.FindVariable("XLOADCTL");
            Assert.NotNull(xrefType);
            Assert.NotNull(xloadCtl);
            Assert.Equal(CadVariableStorage.App, xrefType.Storage);
            Assert.Equal(CadVariableStorage.App, xloadCtl.Storage);
            Assert.Equal(0, xrefType.ValueForLisp(first.Session));
            Assert.Equal(2, xloadCtl.ValueForLisp(first.Session));

            first.Execute("SETVAR");
            first.Execute("XREFTYPE");
            first.Execute("1");
            Assert.False(first.IsCommandRunning);

            first.Execute("SETVAR");
            first.Execute("XLOADCTL");
            first.Execute("0");
            Assert.False(first.IsCommandRunning);

            first.Settings.Save(settingsFile);
            GlobalSettings loaded = GlobalSettings.Load(settingsFile);
            Assert.Equal("1", loaded.SavedVariables["XREFTYPE"]);
            Assert.Equal("0", loaded.SavedVariables["XLOADCTL"]);

            var second = new MainViewModel { SettingsPath = settingsFile };
            second.ApplySettings(loaded);
            second.OpenDocument(CadDocument.From(TestFiles.Room(out _, out _), "room2.dxf"));

            Assert.Equal(1, second.Session.Registry.FindVariable("XREFTYPE").ValueForLisp(second.Session));
            Assert.Equal(0, second.Session.Registry.FindVariable("XLOADCTL").ValueForLisp(second.Session));

            // XATTACH on the second session picks up the persisted XREFTYPE = 1 (Overlay).
            CadAttachRequest seen = null;
            second.Session.UiRequested += (sender, e) =>
            {
                if (e.Name == "XATTACH")
                {
                    seen = (CadAttachRequest)e.Payload;
                    e.Handled = true;
                }
            };
            second.Execute("XATTACH");
            Assert.NotNull(seen);
            Assert.True(seen.IsOverlay);
        }
    }
}
