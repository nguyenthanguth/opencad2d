using System;
using System.IO;
using System.Linq;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.Remote;
using OpenCAD2D.TestSupport;
using OpenCAD2D.UnitTest;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>Remote's answer of an edit that reshaped a dynamic block names what the block lacks.</summary>
    public sealed class ReshapedBlockRemoteNoticeTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void APropertySetThroughRemote_AnswersWithTheNotice()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                DxfDatabase database = UnreadMeshPanel.Make(out DxfBlockReference insert);
                var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
                model.OpenDocument(CadDocument.From(database, "panel.dxf"));
                var host = new CadAppRemoteHost(model, () => "test", Dispatcher.CurrentDispatcher);
                string files = Path.Combine(_folder.FullPath, "remote");
                var server = new CadRemoteServer(
                    host,
                    host,
                    files,
                    "rsh-" + Guid.NewGuid().ToString("N").Substring(0, 8)
                );
                server.Start();

                using (server)
                {
                    WpfTestSync.RunClient(() =>
                    {
                        using (var app = new CadApplication(CadApplication.GetRunning(files).Single()))
                        {
                            CadRemoteDocument document = app.ActiveDocument;
                            document.Make(
                                "set_dynamic_property",
                                new CadMakeArgs()
                                    .Set("handles", new[] { insert.Handle })
                                    .Set("name", "Width")
                                    .Set("value", "200")
                                    .Values
                            );
                            Assert.Equal(new[] { UnreadMeshPanel.Said }, document.MadeNotices);
                        }

                        return true;
                    });
                }
            });
        }
    }
}
