using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Where an address of the guide is opened from: the documentation site online, or the copy of it the setup installed in the
    /// <c>help</c> folder beside the exe. Every Help entry (HELP, F1, the "?" of the title bar, the Help button of each dialog)
    /// ends in <see cref="Open"/>, which decides. The site is used while Options' "Access online content when available" is on
    /// and the site answers; otherwise the same page, at the same heading, is opened from the folder, as
    /// <c>file:///C:/Users/me/AppData/Local/Programs/OpenCAD2D/help/guides/presenter/plot.html#the-page-setup</c> for
    /// <c>https://nguyenthanguth.github.io/opencad2d/guides/presenter/plot.html#the-page-setup</c>. Where the folder has no such
    /// file (a build run from its own folder, a setup made without the guides) the online address is opened.
    /// </summary>
    internal sealed class HelpSite
    {
        /// <summary>The documentation site: the address every page of the guide starts with, and the one asked whether it answers.</summary>
        internal const string Root = "https://nguyenthanguth.github.io/opencad2d/";

        /// <summary>How long, in seconds, the site is given to answer before it is taken as unreachable.</summary>
        internal const int ProbeSeconds = 2;

        /// <summary>How long, in minutes, an answer of the site, or its silence, is kept before it is asked again.</summary>
        internal const int CacheMinutes = 10;

        private static readonly Lazy<HttpClient> Http = new Lazy<HttpClient>(() =>
            new HttpClient { Timeout = TimeSpan.FromSeconds(ProbeSeconds) }
        );

        private readonly object _lock = new object();
        private Func<bool> _online;
        private readonly Func<bool> _probe;
        private readonly string _folder;
        private readonly Func<DateTime> _clock;
        private readonly Action<string> _starter;
        private bool _reachable;
        private DateTime _asked = DateTime.MinValue;

        /// <summary>Makes the site over what it reads and does, so that a test gives its own and nothing reaches the network or the browser.</summary>
        /// <param name="online">Whether Options' "Access online content when available" is on.</param>
        /// <param name="probe">Whether the site answers; it may take its time, being run off the thread that asked.</param>
        /// <param name="folder">The folder holding the local copy of the site, as <c>help</c> beside the exe.</param>
        /// <param name="clock">The time now, for the answer of the probe to be kept for <see cref="CacheMinutes"/>.</param>
        /// <param name="starter">What opens an address: the default browser, or the program of the file's type.</param>
        internal HelpSite(
            Func<bool> online,
            Func<bool> probe,
            string folder,
            Func<DateTime> clock,
            Action<string> starter
        )
        {
            _online = online ?? throw new ArgumentNullException(nameof(online));
            _probe = probe ?? throw new ArgumentNullException(nameof(probe));
            _folder = folder ?? throw new ArgumentNullException(nameof(folder));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _starter = starter ?? throw new ArgumentNullException(nameof(starter));
        }

        /// <summary>
        /// Gets the site the app opens its Help with: its <see cref="OnlineAccess"/> is on until the main window gives it the
        /// setting, the folder is <c>help</c> beside the exe, the probe is a HEAD of <see cref="Root"/>, and the address is opened
        /// in the browser. A test sets its own, so that nothing reaches the network or the browser.
        /// </summary>
        internal static HelpSite Current { get; set; } =
            new HelpSite(
                () => true,
                ProbeSite,
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "help"),
                () => DateTime.UtcNow,
                StartBrowser
            );

        /// <summary>Gets or sets what tells whether Options' "Access online content when available" is on; the main window gives it its setting.</summary>
        internal Func<bool> OnlineAccess
        {
            get => _online;
            set => _online = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>
        /// The address a page of the guide is opened at, in the folder: the file it names with the anchor kept, as
        /// <c>file:///.../help/guides/presenter/plot.html#the-page-setup</c>; an address that ends in a slash, or is the site's
        /// own, is its <c>index.html</c>.
        /// </summary>
        /// <param name="address">The address on the site.</param>
        /// <returns>The address of the file, or null where the address is not of the site or the folder has no such file.</returns>
        internal string LocalAddress(string address)
        {
            if (address == null || !address.StartsWith(Root, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string rest = address.Substring(Root.Length);
            int tail = rest.IndexOfAny(new[] { '#', '?' });
            string suffix = tail < 0 ? string.Empty : rest.Substring(tail);
            string page = tail < 0 ? rest : rest.Substring(0, tail);

            if (page.Length == 0 || page.EndsWith("/", StringComparison.Ordinal))
            {
                page += "index.html";
            }

            string folder =
                Path.GetFullPath(_folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string file;

            try
            {
                file = Path.GetFullPath(
                    Path.Combine(folder, Uri.UnescapeDataString(page).Replace('/', Path.DirectorySeparatorChar))
                );
            }
            catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException)
            {
                return null;
            }

            // A page that climbs out of the folder (../) is no page of the copy.
            if (!file.StartsWith(folder, StringComparison.OrdinalIgnoreCase) || !File.Exists(file))
            {
                return null;
            }

            return new Uri(file).AbsoluteUri + suffix;
        }

        /// <summary>
        /// Opens the address of the guide the way <see cref="Open"/> does and gives the task that ends when it is opened; for a
        /// test to wait on. The site is asked off the calling thread; the opening is done on the calling thread's context where
        /// it has one (the window's), so that the window is not held while the site is asked.
        /// </summary>
        /// <param name="address">The address on the site, or any other the shell opens (a file); null or empty opens nothing.</param>
        /// <returns>The task that ends when the address has been given to the browser.</returns>
        internal Task OpenAsync(string address)
        {
            if (string.IsNullOrEmpty(address))
            {
                return Task.CompletedTask;
            }

            string local = LocalAddress(address);

            if (local == null)
            {
                Start(address);
                return Task.CompletedTask;
            }

            if (!_online())
            {
                Start(local);
                return Task.CompletedTask;
            }

            if (TryCached(out bool cached))
            {
                Start(cached ? address : local);
                return Task.CompletedTask;
            }

            SynchronizationContext context = SynchronizationContext.Current;
            var opened = new TaskCompletionSource<bool>();

            void StartChosen(string chosen)
            {
                try
                {
                    Start(chosen);
                }
                finally
                {
                    opened.SetResult(true);
                }
            }

            _ = Task.Run(IsReachable)
                .ContinueWith(
                    asked =>
                    {
                        string chosen = asked.Status == TaskStatus.RanToCompletion && asked.Result ? address : local;

                        if (context != null)
                        {
                            context.Post(_ => StartChosen(chosen), null);
                        }
                        else
                        {
                            StartChosen(chosen);
                        }
                    },
                    TaskScheduler.Default
                );
            return opened.Task;
        }

        /// <summary>
        /// Opens the address of the guide: on the site where Options allows it and the site answers, from the folder otherwise.
        /// Returns at once; a browser that cannot be started is logged and left, never thrown.
        /// </summary>
        /// <param name="address">The address on the site, or any other the shell opens (a file); null or empty opens nothing.</param>
        internal void Open(string address) => _ = OpenAsync(address);

        // Whether the site answers, as it did within the last CacheMinutes where it was asked then.
        private bool TryCached(out bool reachable)
        {
            lock (_lock)
            {
                reachable = _reachable;
                return _clock() - _asked < TimeSpan.FromMinutes(CacheMinutes);
            }
        }

        private bool IsReachable()
        {
            if (TryCached(out bool cached))
            {
                return cached;
            }

            bool answered;

            try
            {
                answered = _probe();
            }
            catch (Exception exception)
                when (exception is HttpRequestException || exception is OperationCanceledException)
            {
                answered = false;
            }

            lock (_lock)
            {
                _reachable = answered;
                _asked = _clock();
            }

            return answered;
        }

        private void Start(string address)
        {
            try
            {
                _starter(address);
            }
            catch (Exception exception)
                when (exception is Win32Exception
                    || exception is InvalidOperationException
                    || exception is FileNotFoundException
                )
            {
                GeometryHelperLog.Warn("HelpSite: " + address + " could not be opened.", exception);
            }
        }

        // A HEAD of the site: it answers where the reply is a success, within ProbeSeconds.
        private static bool ProbeSite()
        {
            using (var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(ProbeSeconds)))
            using (var request = new HttpRequestMessage(HttpMethod.Head, Root))
            using (HttpResponseMessage response = Http.Value.SendAsync(request, cancel.Token).GetAwaiter().GetResult())
            {
                return response.IsSuccessStatusCode;
            }
        }

        private static void StartBrowser(string address) =>
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
    }
}
