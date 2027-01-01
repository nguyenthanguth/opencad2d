using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using OpenCAD2D.Remote;
using OpenCAD2D.Updates;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The pictures <c>--dialog updates:name</c> draws in screenshot mode: Check for Updates in each of its states
    /// (<c>checking</c>, <c>up-to-date</c>, <c>available</c>, <c>downloading</c>, <c>ready</c>, <c>no-connection</c>,
    /// <c>digest-mismatch</c>, <c>setup-failed</c>, <c>programs-open</c>), the start-up notice on the main window (<c>notice</c>) and the menu of the Help
    /// button (<c>help</c>). Each state is reached as the user reaches it, through the dialog's own commands, over a
    /// release of sample values that a handler of this class serves: nothing asks GitHub, nothing is downloaded and no setup is
    /// started.
    /// </summary>
    internal static class CadAppUpdateDialogs
    {
        /// <summary>The names <c>--dialog</c> takes for these pictures.</summary>
        internal static readonly string[] Names =
        {
            "updates:checking",
            "updates:up-to-date",
            "updates:available",
            "updates:downloading",
            "updates:ready",
            "updates:no-connection",
            "updates:digest-mismatch",
            "updates:setup-failed",
            "updates:programs-open",
            "updates:notice",
            "updates:help",
        };

        private const string Notes =
            // not translated: sample data of the screenshot tool
            "# OpenCAD2D 3.2.0\n\n## New\n\n- Options: the Display, Open and Save, Plot and Publish tabs as AutoCAD 2021's.\n"
            + "- Dynamic blocks stay dynamic when a drawing is attached as an external reference.\n"
            + "- Help > Check for Updates finds, downloads and installs a newer OpenCAD2D.\n\n## Fixed\n\n"
            + "- Footer buttons of Drawing Window Colors and Plot Style Table Settings are padded as in every other dialog.\n"
            + "- AutoLISP vla-getdynamicblockproperties returns the properties of a dynamic block reference.\n\n"
            + "Full list: github.com/nguyenthanguth/opencad2d/releases/tag/v3.2.0\n";

        // 86.4 MB, the size on the boards.
        private const long SetupSize = 90596966;

        /// <summary>Gets whether a <c>--dialog</c> names one of these pictures.</summary>
        /// <param name="dialogName">The name given to <c>--dialog</c>.</param>
        /// <returns>True when it is one of <see cref="Names"/>, whatever its case.</returns>
        internal static bool Knows(string dialogName) =>
            dialogName != null && Names.Contains(dialogName, StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Makes the dialog in a state, ready to be drawn; for <c>notice</c> and <c>help</c> makes the main window with the notice up
        /// and the content of the Help menu. The model is put over the sample release for this run.
        /// </summary>
        /// <param name="model">The view model of the screenshot.</param>
        /// <param name="dialogName">The name given to <c>--dialog</c>, one of <see cref="Names"/>.</param>
        /// <param name="appName">The name of the app, for the main window.</param>
        /// <param name="window">The window of the picture, not shown.</param>
        /// <param name="root">The content of the window that is drawn.</param>
        /// <param name="isWindow">True where the picture is the main window, which the caller lays out at the size of the run.</param>
        /// <returns>False when the state could not be reached, the reason written to the error output.</returns>
        internal static bool TryCreate(
            MainViewModel model,
            string dialogName,
            string appName,
            out Window window,
            out FrameworkElement root,
            out bool isWindow
        )
        {
            string state = dialogName.Substring("updates:".Length).ToLowerInvariant();
            var handler = new SampleHandler(state, ZeroDigest(SetupSize), state == "digest-mismatch");
            model.UpdateCurrentVersion = UpdateVersionOf(state == "up-to-date" ? "3.2.0" : "3.1.0");
            model.UpdateClient = new UpdateClient(new HttpClient(handler), model.UpdateCurrentVersion);
            model.UpdateFolder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(model.SettingsPath)), "update");
            model.StartSetup = info => throw new Win32Exception(1223);
            model.ProgramsInUse =
                state == "programs-open"
                    ? (Func<IReadOnlyList<string>>)(() => new[] { "OpenCAD2D.Mcp.exe", "python.exe (2)" })
                    : Array.Empty<string>;
            isWindow = false;
            window = null;
            root = null;

            // The steps run with no synchronisation context, so that each continues on a thread of its own while this one waits for it.
            SynchronizationContext context = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            CheckForUpdatesViewModel dialog;

            try
            {
                if (state == "notice" || state == "help")
                {
                    // The window as a plain screenshot draws it, the start-up check run over the sample release.
                    var main = new CadAppWindow(model, appName);
                    model.StubDialogs();
                    model.ApplySettings(new GlobalSettings());
                    model.CheckForUpdatesAtStartAsync().Wait();
                    window = main;
                    isWindow = state == "notice";
                    root = isWindow ? (FrameworkElement)main.Content : main.WorkspaceView.TakeHelpMenu();
                    return true;
                }

                dialog = Reach(model, state);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(context);
            }

            if (dialog == null)
            {
                Console.Error.WriteLine("--dialog " + dialogName + ": the state was not reached.");
                return false;
            }

            var shownWindow = new CheckForUpdatesWindow(dialog);
            window = shownWindow;
            root = shownWindow.Body;
            return true;
        }

        // The dialog taken to a state by the commands the user uses.
        private static CheckForUpdatesViewModel Reach(MainViewModel model, string state)
        {
            CheckForUpdatesViewModel dialog = null;
            model.ShowCheckForUpdates = shown => dialog = shown;
            model.OpenCheckForUpdates();

            if (state == "checking")
            {
                return dialog;
            }

            dialog.Completion.Wait(TimeSpan.FromSeconds(30));

            if (state == "up-to-date" || state == "available" || state == "no-connection")
            {
                return dialog;
            }

            dialog.DownloadCommand.Execute(null);

            if (state == "downloading")
            {
                SpinWait.SpinUntil(
                    () => dialog.Percent >= 40 && dialog.SpeedText.Length != 0,
                    TimeSpan.FromSeconds(20)
                );
                return dialog;
            }

            dialog.Completion.Wait(TimeSpan.FromSeconds(30));

            if (state == "setup-failed" || state == "programs-open")
            {
                dialog.InstallCommand.Execute(null);
                dialog.Completion.Wait(TimeSpan.FromSeconds(30));
            }

            return dialog;
        }

        private static UpdateVersion UpdateVersionOf(string text)
        {
            UpdateVersion.TryParse(text, out UpdateVersion version);
            return version;
        }

        // The SHA-256 of a file of that many zero bytes, which the sample setup is.
        private static string ZeroDigest(long size)
        {
            using (SHA256 hash = SHA256.Create())
            {
                var zeros = new byte[81920];

                for (long left = size; left > 0; left -= zeros.Length)
                {
                    hash.TransformBlock(zeros, 0, (int)Math.Min(zeros.Length, left), null, 0);
                }

                hash.TransformFinalBlock(zeros, 0, 0);
                return CadSettingsFile.ToLowerHex(hash.Hash);
            }
        }

        // Serves the sample release and its setup of zero bytes; offline for no-connection, and slow and stalled where it is downloading.
        private sealed class SampleHandler : HttpMessageHandler
        {
            private readonly string _state;
            private readonly string _digest;
            private readonly bool _wrongDigest;

            internal SampleHandler(string state, string digest, bool wrongDigest)
            {
                _state = state;
                _digest = digest;
                _wrongDigest = wrongDigest;
            }

            protected override async Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancel
            )
            {
                if (_state == "no-connection")
                {
                    // not translated: sample data of the screenshot tool
                    throw new HttpRequestException("No such host is known.");
                }

                if (_state == "checking")
                {
                    await Task.Delay(Timeout.Infinite, cancel).ConfigureAwait(false);
                }

                if (request.RequestUri.Host == "api.github.com")
                {
                    string url =
                        "https://github.com/nguyenthanguth/opencad2d/releases/download/v3.2.0/OpenCAD2D-Setup-3.2.0.exe";
                    string digest = _wrongDigest ? "9f2c41d0" + new string('1', 48) + "7be3e41a" : _digest;
                    var asset = new JsonObject()
                        .Set("name", "OpenCAD2D-Setup-3.2.0.exe")
                        .Set("size", SetupSize)
                        .Set("digest", "sha256:" + digest)
                        .Set("browser_download_url", url);
                    string json = RemoteJson.Write(
                        new JsonObject()
                            .Set("tag_name", "v3.2.0")
                            .Set("published_at", "2026-12-13T09:00:00Z")
                            .Set("body", Notes)
                            .Set("assets", new JsonArray(new object[] { asset }))
                    );
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
                    };
                }

                var content = new StreamContent(new ZeroStream(SetupSize, _state == "downloading"));
                content.Headers.ContentLength = SetupSize;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            }
        }

        // SetupSize zero bytes; slowly, and stopping at 42 percent for good, where the picture is the download going on.
        private sealed class ZeroStream : Stream
        {
            private readonly long _length;
            private readonly bool _slow;
            private long _read;

            internal ZeroStream(long length, bool slow)
            {
                _length = length;
                _slow = slow;
            }

            public override bool CanRead => true;

            public override bool CanSeek => false;

            public override bool CanWrite => false;

            public override long Length => _length;

            public override long Position
            {
                get => _read;
                set => throw new NotSupportedException();
            }

            public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancel)
            {
                if (_slow)
                {
                    await Task.Delay(_read >= _length * 42 / 100 ? Timeout.Infinite : 4, cancel).ConfigureAwait(false);
                }

                int n = (int)Math.Min(count, _length - _read);
                Array.Clear(buffer, offset, n);
                _read += n;
                return n;
            }

            public override int Read(byte[] buffer, int offset, int count) =>
                ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

            public override void Flush() { }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
