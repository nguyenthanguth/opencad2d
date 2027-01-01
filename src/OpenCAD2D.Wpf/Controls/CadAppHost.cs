using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using OpenCAD2D.Plugins;
using OpenCAD2D.Wpf.Plugins;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Starts a standalone app of the presenter: the window on the drawing named on the command line, or, with
    /// <c>--screenshot</c>, a picture of the window or of one of its dialogs drawn into a PNG with no window shown. OpenCAD2D
    /// runs it as it is; a host that makes model drawings derives from it to add the model drawing and its own options.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>app.exe plan.dxf</c> opens the window on a drawing, reads the global settings from the user's file and loads the
    /// command plugins of the <c>Plugins</c> folder beside the app (<see cref="CadSupportKind.Plugins"/>) and of the startup list
    /// kept in <see cref="PluginFolder"/>. Where the app already runs for the same Windows user, a start with a file does not
    /// open a second window: it hands the file's full path to the running app, which opens it as a new drawing (a drawing
    /// already open is shown) and comes to the front, and the new start exits with 0. A drawing handed over while another
    /// still opens, or a dialog is up, waits and opens when the app can. A start with no file, or one the running app does not
    /// answer within 4 seconds (1 to connect, 3 to answer), opens a window of its own. The running app is found by the app's
    /// name and the session, not by its exe.
    /// </para>
    /// <para>
    /// <c>app.exe --register</c> associates .dxf and .dwg files with the app for the user alone, under
    /// <c>HKEY_CURRENT_USER\Software\Classes</c> with no administrator: the ProgID <c>OpenCAD2D.Drawing</c>, the icon
    /// <c>drawing-file.ico</c> beside the exe, the command <c>"app.exe" "%1"</c>, and the ProgID in the Open with list of each
    /// extension, made its default only where no program has it. <c>app.exe --unregister</c> takes that out, but only where the
    /// command names this exe: an association written by an OpenCAD2D in another folder is left. Both exit with
    /// 0 when done and 1 when the registry refuses.
    /// </para>
    /// <para>
    /// <c>app.exe --screenshot out.png [plan.dxf] [--size 1600 960] [--space "Layout1"] [--select H1,H2] [--run "MOVE;0,0"]
    /// [--canvas canvas.png] [--cursor x,y] [--toggle GRID,SNAP] [--layers] [--tab Insert] [--dialog name] [--plugin path.dll]</c> draws the window
    /// with the drawing open, 1 600 by 960 unless <c>--size</c> says otherwise, and exits: 0 when written, 2 for arguments or a
    /// file it cannot read. <c>--run</c> types lines on the command line, parted by semicolons, an empty part being Enter;
    /// <c>--canvas canvas.png</c> also writes the drawing canvas's own picture, the pixels under its overlays (grips, UCS icon,
    /// crosshair), as a PNG of 8-bit red, green and blue, and says where the canvas lies in the window, which the tests of the
    /// headless render compare byte for byte. With it the pictures of images are read before the canvas is drawn, not on the
    /// worker thread the app uses and a screenshot never waits for, so that an image is in the pictures and not its frame alone;
    /// <c>--cursor</c> puts the cursor on a point of the drawing, showing the snap and the rubber band of the prompt waiting;
    /// <c>--type REC</c> types text and leaves it unsent, the AutoComplete list shown for it, and <c>--type {Down}</c> opens
    /// the options menu of dynamic input; <c>--dialog plot:png</c>, <c>plot:jpg</c> and <c>plot-custom</c> draw PLOT's
    /// dialog on a raster device and its Custom Image Size, and <c>plot-view</c> its PDF form plotting the first named view;
    /// <c>--toggle</c> switches status toggles, as GRID or DYN; <c>--tab</c> shows a ribbon tab (Home, Insert, Annotate, Parametric, View, Manage, Output,
    /// Plugins, Express Tools, Settings, Layout or the header of a tab a host adds; another name exits with 2); <c>--plugin</c> loads a command
    /// plugin, every file trusted.
    /// <c>--layers</c> draws the Layer manager instead, and <c>--dialog</c> one of the presenter's dialogs or menus:
    /// <c>save-changes</c>, <c>mtext-unsaved</c>, <c>options</c> or <c>settings:Tab</c> (Options), <c>plugins</c>,
    /// <c>plugin-untrusted</c>, <c>plugin-settings</c> (Plugin Settings of the plugin or Python tool <c>--plugin</c> loads, which must declare settings), <c>color</c>, <c>truecolor</c>, <c>truecolor-rgb</c>,
    /// <c>dsettings[:Tab]</c>, <c>osnap-menu</c>, <c>snap-menu</c>, <c>canvas-menu</c>, <c>drawings-menu</c>, <c>scale-menu</c>,
    /// <c>missing-shx</c>, <c>missing-shx-replace</c>, <c>missing-fonts</c>, <c>missing-fonts-truetype</c>, <c>ptype</c>, <c>linetype</c>, <c>linetype-load</c>,
    /// <c>select-linetype</c>, <c>hatch</c>,
    /// <c>hatch-gradient</c>, <c>hatch-user</c>, <c>hatch-solid</c>, <c>hatch-file</c>, <c>block</c>, <c>insert</c>,
    /// <c>wblock</c>, <c>attdef</c>, <c>eattedit[:Tab]</c>, <c>style</c>, <c>style-new</c>, <c>dimstyle</c>,
    /// <c>dimstyle-new</c>, <c>dimstyle-modify[:Tab]</c>, <c>dimstyle-override[:Tab]</c>, <c>dimstyle-compare[:Other]</c>,
    /// <c>mleaderstyle</c>, <c>mleaderstyle-modify[:Tab]</c>, <c>matchprop</c> (of the first object selected, else the first
    /// of the space shown), the dialogs of rounds 5 to 9 (<c>mlstyle</c> to <c>filter</c>: Multiline Style,
    /// Plot Stamp, Image Adjust, Xbind, Check Spelling, Save As PDF, Rename, Viewports and the rest of rounds 5 to 9, each
    /// over the drawing open), the sheet set dialogs of A12 (<c>sheetset</c>, <c>subset</c>, <c>sheet</c>, <c>customprops</c>, <c>addprop</c>,
    /// <c>newsheet</c>, <c>sheettemplate</c>, <c>renumber</c> and <c>importlayouts</c>, some with a state after a hyphen: <c>-locked</c>, <c>-refused</c>,
    /// <c>-missing</c>, <c>-exists</c>, <c>-open</c> or <c>-listed</c>), over a sample sheet set, <c>pastespec</c>, <c>app-menu[:new|open|saveas|export|print|close]</c> (the application menu, on Recent Documents or the
    /// list of an item), <c>cmdline-menu</c>, <c>input-settings-menu</c> and <c>recent-commands-menu</c> (the command line's
    /// right-click menu and its two submenus) and <c>autocomplete:LA</c> (the AutoComplete list for what is typed), the lines of
    /// <c>--run</c> typed first where the dialog needs them. <c>--recent "D:\a.dxf|*D:\b.dxf"</c> fills Recent Documents, the
    /// newest first, a file written with * pinned.
    /// </para>
    /// <para>
    /// A host adds its own options through the protected members: <see cref="ReadOption"/> takes them off the command line,
    /// <see cref="Attach"/> and <see cref="AttachPlugins"/> put its parts into the view model, <see cref="Prepare"/> runs
    /// before the drawing is opened, <see cref="TryCreateDialog"/> draws a dialog the presenter does not know, and
    /// <see cref="SelectAfterTab"/> selects what its options name.
    /// </para>
    /// </remarks>
    public class CadAppHost
    {
        /// <summary>Makes the host of an app.</summary>
        /// <param name="appName">
        /// The name of the app, shown before the drawing's title in the title bar and on the start screen: "OpenCAD2D".
        /// </param>
        /// <param name="pluginFolder">
        /// The folder of the app's settings for command plugins: the startup list and the trusted folders in its
        /// <c>plugins.json</c>, as <c>%AppData%\OpenCAD2D</c>. The plugins themselves are those of the <c>Plugins</c>
        /// folder beside the app, not of a folder here.
        /// </param>
        /// <exception cref="ArgumentNullException">Thrown when the name or the folder is null.</exception>
        public CadAppHost(string appName, string pluginFolder)
        {
            AppName = appName ?? throw new ArgumentNullException(nameof(appName));
            PluginFolder = pluginFolder ?? throw new ArgumentNullException(nameof(pluginFolder));
        }

        /// <summary>Gets the name of the app, as "OpenCAD2D".</summary>
        public string AppName { get; }

        /// <summary>Gets the folder of the app's settings for command plugins: their startup list and their trusted folders.</summary>
        public string PluginFolder { get; }

        /// <summary>
        /// Gets or sets the icon of the window, shown on the taskbar and in Alt+Tab: an .ico of several sizes, as the app's
        /// <c>app.ico</c>. Null, the default, leaves the exe's icon.
        /// </summary>
        public ImageSource WindowIcon { get; set; }

        /// <summary>
        /// Gets or sets whether the window uses Python: the commands PYRUN and
        /// PYLOAD (the Python set in Global settings, else found on the machine). False by default, so that a presenter hosted
        /// in another program (as in Tekla Structures) loads nothing of Python; OpenCAD2D sets it. Python itself starts
        /// at the first run, not with the window, and an app with no Python installed works as it did.
        /// </summary>
        public bool EnablePython { get; set; }

        /// <summary>
        /// Gets or sets where <see cref="Run"/> reports the steps of the start, for a start-up window to show: starting, the ribbon
        /// and palettes, the settings, the plugins, Python, the drawing of the command line, Remote and the window, each with its
        /// place on the bar (<see cref="CadStartStep"/>), and last the end of the start, which comes when the window has drawn
        /// its content, when the start has handed its file to an app that is running, or as soon as a question of the
        /// start (a plugin outside the trusted folders, the packages of a C# plugin) is shown, which the report waits for the window
        /// to leave (<see cref="CadStartStep.IsQuestion"/>); steps after the end are not reported. A step the start skips is not
        /// reported. Called on the thread of <see cref="Run"/>, so a window that shows the steps takes them across to its own thread
        /// (<see cref="CadSplash.Report"/>). Null, the default, reports nothing, so a presenter hosted in another program, and a
        /// test, show no start-up window.
        /// </summary>
        public Action<CadStartStep> StartProgress { get; set; }

        /// <summary>
        /// Gets the line written to the error output when the arguments of <c>--screenshot</c> do not read: the options the
        /// presenter knows, after the name of the program.
        /// </summary>
        protected virtual string Usage =>
            // not translated: written to the console of the command line
            "Usage: "
            + (Assembly.GetEntryAssembly()?.GetName().Name ?? "app")
            + " --screenshot out.png [file.dxf] [--size 1600 960] [--space \"Layout1\"] [--select H1,H2] [--run \"MOVE;0,0\"] [--canvas canvas.png] [--cursor x,y] [--type REC|{Down}] [--toggle GRID,SNAP] [--layers] [--tab Home|Insert|Annotate|Parametric|View|Manage|Output|Plugins|\"Express Tools\"|Settings|Layout] [--dialog save-changes|mtext-unsaved|secureload|writable-folder|settings-security|command-aliases|window-colors[:Context]|plot-style-table|hidden-messages|right-click|field-update|grip-colors|options|settings:Tab|plugins|plugin-untrusted|plugin-settings|color|truecolor|truecolor-rgb|dsettings[:Tab]|constraints[:0|1|2]|parameters|osnap-menu|snap-menu|canvas-menu|drawings-menu|scale-menu|missing-shx|missing-shx-replace|missing-fonts|missing-fonts-truetype|ptype|linetype|linetype-load|select-linetype|hatch|hatch-gradient|hatch-user|hatch-solid|hatch-file|block|insert|wblock|attdef|eattedit[:Tab]|battman|battman-edit[:Tab]|battman-settings|attdia|purge|purge-nonpurgeable|classicgroup|group-order|layerstate|scalelist|qleader|qleader-line|qleader-attach|selectarrow|tolerance|tolerance-filled|tolerance-full|gdtsymbol|gdtmaterial|inputsearch|view|newview|units|units-direction|xref|xref-tree|plot:png|plot:jpg|plot-custom|plot-view|style|style-new|dimstyle|dimstyle-new|dimstyle-modify[:Tab]|dimstyle-override[:Tab]|dimstyle-compare[:Other]|mleaderstyle|mleaderstyle-modify[:Tab]|matchprop|mlstyle|mlstyle-new|mlstyle-new-page|mlstyle-modify|mlstyle-load|mledit|plotstamp|plotstamp-advanced|plotstamp-fields|imageadjust|attext|xbind|insertobject|recovery|spell|spell-settings|objectscale|objectscale-add|insertlayout|templateoptions|saveaspdf|pdf-override|pdf-options|rename|lweight|boundary|viewports|viewports-named|filter|layerfilter|sheetset[-locked]|subset[-refused]|sheet[-missing]|customprops|addprop[-refused]|newsheet[-exists]|sheettemplate|renumber[-open]|importlayouts[-listed]|pastespec|updates[:checking|up-to-date|available|downloading|ready|no-connection|digest-mismatch|setup-failed|programs-open|notice|help]|app-menu[:Item]|cmdline-menu|input-settings-menu|recent-commands-menu|autocomplete:Text] [--recent \"a.dxf|*b.dxf\"] [--plugin path.dll] [--language vi]";

        /// <summary>
        /// Gets whether <see cref="Run"/> opens the window for these arguments: false where the first is <c>--screenshot</c>,
        /// <c>--register</c> or <c>--unregister</c>, which draw a PNG or write the registry and exit. An app does its first
        /// start's work on the user's folders (as copying the old settings) only when this is true.
        /// </summary>
        /// <param name="args">The command-line arguments, as given to <see cref="Run"/>; null is no arguments.</param>
        /// <returns>True when the window opens.</returns>
        public static bool ShowsWindow(string[] args)
        {
            if (args == null || args.Length == 0)
            {
                return true;
            }

            return !string.Equals(args[0], "--screenshot", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(args[0], "--register", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(args[0], "--unregister", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Gets whether a start with these arguments hands its files to the app already running and so shows no window of its
        /// own: it has files, and the app's launch channel is taken. No start-up window is made for one.
        /// </summary>
        internal static bool HandsOver(string[] args, string appName) =>
            CadLaunchChannel.FilesToForward(args ?? Array.Empty<string>()).Count > 0
            && CadLaunchChannel.IsClaimed(CadLaunchChannel.NameFor(appName));

        /// <summary>
        /// Runs the app on the STA thread of its entry point: the window until it is closed, or the screenshot where the first
        /// argument is <c>--screenshot</c>, or the association of drawing files where it is <c>--register</c> or
        /// <c>--unregister</c>. Where the app already runs, a start with a file hands the file to it and returns 0 with no window
        /// of its own.
        /// </summary>
        /// <param name="args">
        /// The command-line arguments: DXF and DWG files to open; <c>--plugin path</c>, any number of times, to load a tool
        /// once those drawings are shown, as NETLOAD loads it; <c>--screenshot</c> and its options, <c>--register</c> or
        /// <c>--unregister</c>. A start with <c>--plugin</c> makes a window of its own, the app running or not, as a debugger
        /// that starts a tool needs.
        /// </param>
        /// <returns>
        /// The exit code: the window's; 0 for a file handed to the running app; for a screenshot 0 when written and 2 for
        /// arguments or a file it cannot read; for <c>--register</c> and <c>--unregister</c> 0 when done and 1 when the registry
        /// refused.
        /// </returns>
        public int Run(string[] args)
        {
            args = args ?? Array.Empty<string>();

            // Before any text box is made, so that the words a reader selects stay in sight (see CadTextSelection).
            CadTextSelection.UseWindowsRendering();

            if (args.Length > 0 && string.Equals(args[0], "--screenshot", StringComparison.OrdinalIgnoreCase))
            {
                // The settings and plugin folders of this run under the temporary folder go when the process ends (not at the end
                // of Screenshot: a caller in this process may still read them), and those an earlier run left go now: a plugin
                // loaded keeps its copy locked until its process has ended.
                CleanScreenshotFolders();
                AppDomain.CurrentDomain.ProcessExit += (sender, e) => CleanScreenshotFolders();

                try
                {
                    return Screenshot(args);
                }
                finally
                {
                    // The process of a Python tool a screenshot ran ends with the run, its venvs removed.
                    _screenshotPython?.Dispose();
                }
            }

            if (
                args.Length > 0
                && (
                    string.Equals(args[0], "--register", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(args[0], "--unregister", StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                string exe = Process.GetCurrentProcess().MainModule?.FileName;
                return Associate(args[0], new CadRegistryUserClasses(), exe, Console.Out);
            }

            // The first app of the name claims the channel at once, before its settings and plugins load, so that a drawing
            // opened from Explorer meanwhile is handed on; a start with a file that finds it taken hands the file over and ends.
            // A file handed over meanwhile is kept, not opened, until the window runs: a dialog of the start (the question of an
            // untrusted plugin) runs the messages and so the hand-over, long before the window and its view model exist.
            var steps = new CadStartSteps(StartProgress, AppName);
            steps.Starting();

            // A question of the start (a plugin outside the trusted folders, the NuGet packages of a C# plugin) is a dialog that makes
            // this thread modal, and a start-up window on a thread of its own could hide it for good: the end of the start is
            // reported then, and the window closes as the question is shown. Only the questions of the start count: the handler is
            // taken out when the window has drawn, when the start is handed over and when Run ends.
            EventHandler questionAsked = (s, e) => steps.DoneForQuestion();
            EventHandler leftModal = null;
            CadLaunchChannel channel = null;
            CadRemoteSwitch remote = null;
            CadPluginManager plugins = null;
            MainViewModel model = null;

            ComponentDispatcher.EnterThreadModal += questionAsked;

            try
            {
                Dispatcher ui = Dispatcher.CurrentDispatcher;
                CadAppWindow window = null;
                bool running = false;
                var forwarded = new CadForwardedFiles(
                    () => running && !model.IsOpening && !model.IsSaving && !ComponentDispatcher.IsThreadModal,
                    p => model.Open(p)
                );
                string channelName = CadLaunchChannel.NameFor(AppName);
                channel = CadLaunchChannel.TryClaim(channelName, HandOver(ui, () => window, forwarded));
                IReadOnlyList<string> forward =
                    channel == null ? CadLaunchChannel.FilesToForward(args) : Array.Empty<string>();

                if (
                    forward.Count > 0
                    && CadLaunchChannel.TryForward(
                        channelName,
                        forward[0],
                        CadLaunchChannel.ConnectTimeout,
                        CadLaunchChannel.AnswerTimeout
                    )
                )
                {
                    // The window this start would have opened never comes: the start-up window goes at once.
                    ComponentDispatcher.EnterThreadModal -= questionAsked;
                    steps.Done();

                    // Every file of the command line, in order; the running app opens them one after another.
                    for (int i = 1; i < forward.Count; i++)
                    {
                        CadLaunchChannel.TryForward(
                            channelName,
                            forward[i],
                            CadLaunchChannel.ConnectTimeout,
                            CadLaunchChannel.AnswerTimeout
                        );
                    }

                    return 0;
                }

                // The English words of the window, read while this thread makes it (app-languages.md).
                ThreadPool.QueueUserWorkItem(_ => CadTexts.Preload(CadLanguage.English));

                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                steps.Ribbon();
                model = new MainViewModel
                {
                    Clipboard = new CadWindowsClipboard(),
                    FilterListsPath = Path.Combine(PluginFolder, "filter.nfl"),
                    SpellDictionaryPath = Path.Combine(Path.GetDirectoryName(GlobalSettings.DefaultPath), "sample.cus"),
                    PgpPath = Path.Combine(Path.GetDirectoryName(GlobalSettings.DefaultPath), "acad.pgp"),
                };
                window = new CadAppWindow(model, AppName);

                // An exception nobody catches is written to crash.log; one of the window's thread is shown and the app goes on.
                CadCrashLog.Install(
                    app,
                    AppName,
                    () => model.Session?.LastCommandName,
                    autosave: model.AutosaveBeforeEnd
                );

                // Windows logging off, shutting down or restarting does not close the window by its x: the drawings with changes
                // are asked about here, and the end of the session is stopped where the answer is Cancel, as AutoCAD stops it.
                app.SessionEnding += SessionEndingHandler(model);

                // A session end another program vetoes is not reported: the answer is forgotten when the window is next activated or used.
                window.Activated += (s, e) => model.SessionEndAnswered = false;
                window.PreviewKeyDown += (s, e) => model.SessionEndAnswered = false;
                window.PreviewMouseDown += (s, e) => model.SessionEndAnswered = false;

                // What the engine could not work out and went on without (a field that threw) is written to crash.log too, not fatal.
                GeometryHelperLog.Writer = CadCrashLog.LogWriter(null, () => model.Session?.LastCommandName);

                if (WindowIcon != null)
                {
                    window.Icon = WindowIcon;
                }

                Attach(model, window.WorkspaceView);

                // Global settings: read from the user's file, a value that does not read falling back to its default; applied at once.
                steps.Settings();
                GlobalSettings settings = GlobalSettings.Load(model.SettingsPath);
                settings.ChooseFirstLanguage(CultureInfo.CurrentUICulture);
                model.ApplySettings(settings);

                // The window opens where it was closed, fitted to the monitors there are now, and notes where it stands as it closes;
                // asked after the window's own question about drawings with changes, so that a close the user cancels notes nothing.
                // At the first start, with none kept, it opens maximised, with a rectangle inside the work area.
                if (model.Settings.MainWindow == null)
                {
                    CadWindowPlacer.FirstRun(window);
                }
                else
                {
                    CadWindowPlacer.Restore(window, model.Settings.MainWindow);
                }

                window.Closing += (s, e) => CadWindowPlacer.OnClosing(model, e, () => CadWindowPlacer.Capture(window));

                AttachSettingsPersistence(model);

                // The font lists of the Text Style dialog and the MTEXT editor (2 500 font files and the SHX folders on a machine with
                // many fonts) are read once the window has drawn, on threads of their own at below normal priority, so that the first
                // STYLE finds them read; a font folder changed in Global settings is read as it is applied.
                EventHandler drawn = null;
                drawn = (s, e) =>
                {
                    window.ContentRendered -= drawn;
                    ComponentDispatcher.EnterThreadModal -= questionAsked;
                    steps.Done();
                    model.WarmUpFonts();
                    model.SettingsApplied += (sender, changed) => model.WarmUpFonts();
                };
                window.ContentRendered += drawn;

                // A tool's command written as plain code (OpenCAD2D.Mgd) waits for the user in the window's loop.
                CadCodeHost.Loop = new CadDispatcherLoop(window);
                CadCodeHost.ActiveSession = () => model.Session;
                CadCodeHost.Documents = () => model.PluginDocuments;
                CadCodeHost.MainWindow = new WindowInteropHelper(window).EnsureHandle();
                window.WorkspaceView.AttachToolStatus();
                window.WorkspaceView.AttachToolPalettes();
                bool quitting = false;
                CadCodeHost.Quit = () =>
                {
                    if (quitting)
                    {
                        return;
                    }

                    quitting = true;
                    QuitLater(
                        ui,
                        () => model.Session?.IsRunning == true || model.Session?.IsLispWaiting == true,
                        () =>
                        {
                            quitting = false;
                            window.Close();
                        }
                    );
                };
                CadCodeHost.RecentFiles = () => model.Settings.RecentFiles.Select(f => f.Path).ToList();

                // The command plugins: those of the Plugins folder beside the app and of the startup list loaded now, each result a line of the command line.
                steps.Plugins();
                var loader = new CadPluginAssemblyLoader();
                plugins = new CadPluginManager(loader, AppPluginsFolder(), Path.Combine(PluginFolder, "plugins.json"));
                // The question of SECURELOAD 1 is the window's: its workspace took it when the window was made, before the plugins of the start load.
                plugins.LoadSecurity = model.LoadSecurity;
                plugins.LoadingAtStart = steps.Plugin;

                // As AutoCAD's ApplicationPlugins: beside the app, for every user of the computer, and for this one.
                foreach (
                    string root in new[]
                    {
                        CadSupportFolders.Default.ProgramFolder,
                        Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                            "OpenCAD2D"
                        ),
                        PluginFolder,
                    }
                )
                {
                    if (root != null)
                    {
                        plugins.BundleFolders.Add(Path.Combine(root, "ApplicationPlugins"));
                    }
                }
#if NET8_0_OR_GREATER
                loader.ConfirmDownload = (tool, packages) => ConfirmPackages(window, loader, tool, packages);
#endif

                // A host's plugins of its own are found by the same manager, before the plugins of the start are loaded.
                AttachPlugins(plugins);
                model.UsePlugins(plugins, loadAtStart: true);

                // Python's commands go to every drawing opened from here on; the engine starts at the first run.
                if (EnablePython)
                {
                    steps.Python();

                    // The question of pip is a dialog over the window; the tool's environment waits for it on a thread of its own.
                    model.AskPythonPackages = question => PackageQuestionWindow.Ask(window, question);
                    model.UsePython(Dispatcher.CurrentDispatcher);
                }

                IReadOnlyList<string> files = CadLaunchChannel.DrawingsOf(args);

                // The window answers while a drawing is read and drawn; the drawing given here is shown once the window runs.
                model.OpensInBackground = true;

                // A drawing open here is told to others as AutoCAD tells it, and one another has open is asked about.
                model.LocksFiles = true;

                // The progress meter is seen to move while SAVE writes a drawing on the window's thread.
                model.RepaintsProgress = true;

                // Every file of the command line opens, one after another, the last one shown.
                foreach (string file in files)
                {
                    steps.Opening(file);
                    model.Open(file);
                }

                // The tools of --plugin, once the drawings of the command line are read, so that a tool's start finds one shown.
                var tools = new Queue<string>(CadLaunchChannel.PluginsOf(args));

                // A drawing handed over by a later start opens when no other is opening and no dialog is up, and is tried again
                // when either ends; a command running does not hold it back, as clicking another drawing's tab does not.
                Action retry = () =>
                {
                    while (tools.Count > 0 && !model.IsOpening)
                    {
                        model.LoadPlugin(tools.Dequeue());
                    }

                    forwarded.Retry();
                };
                model.PropertyChanged += (s, e) =>
                {
                    if (
                        e.PropertyName == nameof(MainViewModel.IsOpening)
                        || e.PropertyName == nameof(MainViewModel.IsSaving)
                    )
                    {
                        ui.BeginInvoke(DispatcherPriority.Background, retry);
                    }
                };
                leftModal = (s, e) => ui.BeginInvoke(DispatcherPriority.Background, retry);
                ComponentDispatcher.LeaveThreadModal += leftModal;

                if (channel != null)
                {
                    window.Closed += (s, e) => channel.Dispose();
                }

                // Other programs drive the app through a pipe of its own, while Global settings allow it; a failure to open the
                // pipe leaves the app running without it.
                if (model.Settings.AllowRemoteConnections)
                {
                    steps.Remote();
                }

                remote = StartRemote(model, window);

                // The window runs: a drawing handed over while the app started opens now.
                running = true;
                ui.BeginInvoke(DispatcherPriority.Background, retry);

                // The check for a newer release, once the window has drawn, at most once in 24 hours and where Options allow it. Only
                // this start makes it: a screenshot, a test and the MCP server never do.
                EventHandler updateCheck = null;
                updateCheck = (s, e) =>
                {
                    window.ContentRendered -= updateCheck;
                    _ = model.CheckForUpdatesAtStartAsync();
                };
                window.ContentRendered += updateCheck;

                steps.Window();
                return app.Run(window);
            }
            finally
            {
                ComponentDispatcher.EnterThreadModal -= questionAsked;

                if (leftModal != null)
                {
                    ComponentDispatcher.LeaveThreadModal -= leftModal;
                }

                channel?.Dispose();
                remote?.Stop();
                CadCodeHost.Loop = null;
                CadCodeHost.ActiveSession = null;
                CadCodeHost.Documents = null;
                CadCodeHost.MainWindow = IntPtr.Zero;
                CadCodeHost.Quit = null;
                CadCodeHost.RecentFiles = null;
                CadCodeHost.Palettes = null;
                model?.FlushSettings();
                model?.DisposePython();
                plugins?.Dispose();

                // Last: a plugin or a Python tool may set a variable as it ends.
                model?.FlushSettings();
            }
        }

        /// <summary>
        /// Closes the app for a tool that asks it (Application.Quit), once its command has ended and no dialog is up: looked at
        /// every tenth of a second, as a command waits for its answers in a loop that runs what is posted.
        /// </summary>
        /// <param name="ui">The window's dispatcher.</param>
        /// <param name="busy">Whether a command or an expression of AutoLISP runs.</param>
        /// <param name="close">Closes the window.</param>
        internal static void QuitLater(Dispatcher ui, Func<bool> busy, Action close) =>
            ui.BeginInvoke(
                new Action(() =>
                {
                    var timer = new DispatcherTimer(DispatcherPriority.Background, ui)
                    {
                        Interval = TimeSpan.FromMilliseconds(100),
                    };
                    timer.Tick += (s, e) =>
                    {
                        if (!busy() && !ComponentDispatcher.IsThreadModal)
                        {
                            timer.Stop();
                            close();
                        }
                    };
                    timer.Start();
                })
            );

        /// <summary>
        /// What the launch channel does with the path a later start hands over: on the window's thread, brings the window to
        /// the front where it exists yet, and gives the path to <paramref name="forwarded"/>, which keeps it until the app can open it.
        /// </summary>
        /// <param name="ui">The window's dispatcher.</param>
        /// <param name="window">Gives the main window; null before it is made.</param>
        /// <param name="forwarded">The paths waiting to open.</param>
        /// <returns>The callback of the channel.</returns>
        internal static Action<string> HandOver(Dispatcher ui, Func<Window> window, CadForwardedFiles forwarded) =>
            path =>
                ui.BeginInvoke(
                    new Action(() =>
                    {
                        Window shown = window();

                        if (shown != null)
                        {
                            BringToFront(shown);
                        }

                        forwarded.Add(path);
                    })
                );

        /// <summary>
        /// The handler of <see cref="Application.SessionEnding"/>: Windows logging off, shutting down or restarting does not close
        /// the window, so its question is asked here. The drawings with changes not saved are asked about once
        /// (<see cref="MainViewModel.AskSaveBeforeExit"/>, which lets no drawing go, as another program may still stop the session), and the end of the session is cancelled where the user answers Cancel,
        /// or a save fails.
        /// </summary>
        /// <param name="model">The view model of the window.</param>
        /// <returns>The handler.</returns>
        internal static SessionEndingCancelEventHandler SessionEndingHandler(MainViewModel model) =>
            (s, e) =>
            {
                e.Cancel = !model.AskSaveBeforeExit();
                model.FlushSettings();

                // The shutdown that follows closes the window, whose own question is not asked a second time.
                model.SessionEndAnswered = !e.Cancel;
            };

        /// <summary>
        /// Brings the window to the front for a drawing handed over: restored if minimized, then activated. The start that
        /// handed it over let this process take the foreground.
        /// </summary>
        private static void BringToFront(Window window)
        {
            if (window.WindowState == WindowState.Minimized)
            {
                window.WindowState = WindowState.Normal;
            }

            window.Activate();
        }

        /// <summary>
        /// Starts the remote server on the window's thread where the settings allow it: the pipe
        /// <c>OpenCAD2D.&lt;process id&gt;</c> for the user who runs the app, and the file that tells other programs it
        /// is there. The window announces itself again each time it is activated, which is how a program that connects to "the
        /// app" finds the one the user worked in last, and the server follows the setting each time the settings are applied.
        /// </summary>
        /// <returns>The switch that keeps the server.</returns>
        private static CadRemoteSwitch StartRemote(MainViewModel model, CadAppWindow window)
        {
            var remote = new CadRemoteSwitch(
                model,
                () => window.Title,
                window.Dispatcher,
                () => window.WorkspaceView?.DrawingCanvas
            );
            remote.Apply();
            model.SettingsApplied += (s, e) => remote.Apply();
            window.Activated += (s, e) => remote.NoteActivated();

            // The drawing given on the command line opens after the server starts, and the title of the window follows it:
            // announced again once the binding has put it on the window.
            model.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.Title))
                {
                    window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(remote.NoteTitleChanged));
                }
            };
            return remote;
        }

#if NET8_0_OR_GREATER
        /// <summary>
        /// Asks whether to download the NuGet packages of a plugin, with the question of the PackageQuestion board over the
        /// window, on the window's thread; the compile waits for the answer, as it waits for the question about a plugin
        /// outside the trusted folders. The window closed is No.
        /// </summary>
        private static bool ConfirmPackages(
            Window window,
            CadPluginAssemblyLoader loader,
            string tool,
            IReadOnlyList<CadPackage> packages
        )
        {
            PackageQuestionViewModel question = CadPackageQuestion.Question(tool, loader.CompilingProject, packages);
            return window.Dispatcher.CheckAccess()
                ? PackageQuestionWindow.Ask(window, question)
                : window.Dispatcher.Invoke(() => PackageQuestionWindow.Ask(window, question));
        }
#endif

        /// <summary>
        /// The folder the app loads its command plugins from at every start: <c>Plugins</c> beside OpenCAD2D.Core.dll
        /// (<see cref="CadSupportKind.Plugins"/>), which is the folder of the exe in the app; <c>Plugins</c> beside the program
        /// where the dll has no place on disk.
        /// </summary>
        internal static string AppPluginsFolder() =>
            CadSupportFolders.Default.FolderOf(CadSupportKind.Plugins)
            ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins");

        /// <summary>
        /// Associates .dxf and .dwg files with the app for the user (<c>--register</c>), or takes the association out
        /// (<c>--unregister</c>, only where the association names this exe: one that names another folder's exe is left), and
        /// says so: 0 when done, 1 when the registry refused.
        /// </summary>
        internal int Associate(string option, ICadUserClasses classes, string exePath, TextWriter output)
        {
            bool register = string.Equals(option, "--register", StringComparison.OrdinalIgnoreCase);

            try
            {
                if (register)
                {
                    // The icon of a drawing file is the one beside the exe; where it is missing, the exe's own.
                    string icon = Path.Combine(Path.GetDirectoryName(exePath) ?? "", "drawing-file.ico");
                    CadFileAssociation.Register(classes, AppName, exePath, File.Exists(icon) ? icon : exePath + ",0");
                    // not translated: written to the console of the command line
                    output.WriteLine(".dxf and .dwg files open with " + AppName + ": " + exePath + ".");
                }
                else if (CadFileAssociation.NamesAnotherExe(classes, exePath))
                {
                    // An OpenCAD2D registered from another folder keeps its association; the setup's uninstaller runs this
                    // unconditionally and relies on the exe to decide.
                    // not translated: written to the console of the command line
                    output.WriteLine(".dxf and .dwg files open with another " + AppName + ", which is left as it is.");
                }
                else
                {
                    CadFileAssociation.Unregister(classes);
                    // not translated: written to the console of the command line
                    output.WriteLine(".dxf and .dwg files no longer open with " + AppName + ".");
                }

                GeometryHelperLog.Info("Program: " + option + " for " + exePath + ".");
                return 0;
            }
            catch (Exception ex)
                when (ex is UnauthorizedAccessException || ex is IOException || ex is System.Security.SecurityException)
            {
                GeometryHelperLog.Warn("Program: " + option + " failed.", ex);
                output.WriteLine(
                    // not translated: written to the console of the command line
                    ".dxf and .dwg files could not be "
                        + (register ? "registered" : "unregistered")
                        + ": "
                        + ex.Message
                );
                return 1;
            }
        }

        /// <summary>
        /// Puts a host's parts into the view model before anything else is done with it: the tab, the commands and the panels
        /// of an extension. Nothing by default.
        /// </summary>
        /// <param name="model">The view model, its settings not yet applied and no drawing open.</param>
        /// <param name="workspace">
        /// The workspace of the window shown, over which the host shows its dialogs; null in screenshot mode, where no window
        /// is shown and a dialog asked for is drawn instead (see <see cref="TryCreateDialog"/>).
        /// </param>
        protected virtual void Attach(MainViewModel model, CadWorkspace workspace) { }

        /// <summary>
        /// Gives the plugin manager to a host's own plugins before any plugin is loaded, as the model drawing finds its drawing
        /// plugins through it. Nothing by default. In screenshot mode it is called only for <c>--plugin</c> or a plugin dialog.
        /// </summary>
        /// <param name="plugins">The plugin manager of the app.</param>
        protected virtual void AttachPlugins(CadPluginManager plugins) { }

        /// <summary>
        /// Reads an option of a host's own off the screenshot's command line, as <c>--new-drawing "Test bodies" Assembly</c>.
        /// False by default: the argument is then taken as the PNG's path, or the drawing's, or ignored.
        /// </summary>
        /// <param name="args">The command-line arguments.</param>
        /// <param name="index">The index of the argument read; moved on to the last argument the option takes.</param>
        /// <returns>True when the argument is an option of the host's, read.</returns>
        protected virtual bool ReadOption(string[] args, ref int index) => false;

        /// <summary>
        /// Does what a host's options ask before the status toggles are switched and the drawing is opened, as making a model
        /// drawing. True by default.
        /// </summary>
        /// <param name="model">The view model, its plugins given.</param>
        /// <returns>False when it cannot, the reason written to the error output: the screenshot then exits with 2.</returns>
        protected virtual bool Prepare(MainViewModel model) => true;

        /// <summary>
        /// Gets the drawing <c>--dialog save-changes</c> asks about, as a model drawing made by an option of the host's; null by
        /// default, for a blank drawing named plan-level2.dxf.
        /// </summary>
        protected virtual CadDocument SaveChangesDocument => null;

        /// <summary>
        /// Makes the window of a dialog that <c>--dialog</c> names and the presenter does not know, not shown, its size taken
        /// from it (a height not set being measured from its content). By default there is none: "--dialog name: no such
        /// dialog." is written and false given.
        /// </summary>
        /// <param name="model">The view model, the drawing open and the space shown.</param>
        /// <param name="dialogName">The name given to <c>--dialog</c>.</param>
        /// <param name="window">The dialog's window.</param>
        /// <param name="root">The content of the window that is drawn.</param>
        /// <returns>False when there is no such dialog, the reason written to the error output.</returns>
        protected virtual bool TryCreateDialog(
            MainViewModel model,
            string dialogName,
            out Window window,
            out FrameworkElement root
        )
        {
            Console.Error.WriteLine("--dialog " + dialogName + ": no such dialog.");
            window = null;
            root = null;
            return false;
        }

        /// <summary>
        /// Selects what a host's options name once the tab of <c>--tab</c> is shown and before <c>--select</c>, as the first
        /// view of a model drawing. True and nothing changed by default.
        /// </summary>
        /// <param name="model">The view model.</param>
        /// <param name="changed">True when something was selected, so that the window is laid out again.</param>
        /// <returns>False when it cannot, the reason written to the error output: the screenshot then exits with 2.</returns>
        protected virtual bool SelectAfterTab(MainViewModel model, out bool changed)
        {
            changed = false;
            return true;
        }

        private ScreenshotPythonTool _screenshotPython;

        /// <summary>
        /// The Python tool a screenshot loads and runs, given as a folder with a <c>requirements.txt</c> to <c>--plugin</c>: its venvs
        /// are made in a folder of the run's own under the temporary folder (never <c>%LocalAppData%\OpenCAD2D\python</c>), the
        /// question of pip is answered no (X
        /// </summary>
        private sealed class ScreenshotPythonTool : IDisposable
        {
            // The longest a command of the tool is waited for: a first run makes the tool's venv, which takes a few seconds.
            private const int Seconds = 100;

            private readonly MainViewModel _model;
            private readonly string _folder;
            private readonly string _root;
            private IReadOnlyList<string> _commands = Array.Empty<string>();
            private long _mark;
            private bool _refused;

            /// <summary>Makes the tool's venvs in a folder of this run's own and has the window use Python over them.</summary>
            /// <param name="model">The window's view model, with a drawing open.</param>
            /// <param name="folder">The full path of the tool's folder.</param>
            internal ScreenshotPythonTool(MainViewModel model, string folder)
            {
                _model = model;
                _folder = folder;
                _root = Path.Combine(
                    Path.GetTempPath(),
                    "OpenCAD2D",
                    "ScreenshotPython",
                    Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture)
                );
                string app = AppDomain.CurrentDomain.BaseDirectory;

                // The tool given is trusted, as every plugin file of a screenshot is: no warning is asked, which nobody could answer.
                model.LoadSecurity.Ask = path => CadLoadAnswer.LoadOnce;
                model.UsePython(
                    Dispatcher.CurrentDispatcher,
                    new PythonToolSetup
                    {
                        Environments = new PythonEnvironments(
                            Path.Combine(_root, "envs"),
                            Path.Combine(_root, "base"),
                            Path.Combine(app, "python"),
                            Path.Combine(app, "python", "wheels")
                        )
                        {
                            Confirm = (tool, packages) =>
                            {
                                _refused = true;
                                return false;
                            },
                        },
                    }
                );
            }

            /// <summary>Loads the tool into the drawing, as PYLOAD does; on a failure its reason is written to the error output.</summary>
            /// <returns>True when the tool loaded.</returns>
            internal bool Load()
            {
                AppLoadResult result = _model.LoadApplication(_folder);

                if (result.Kind != AppLoadStatusKind.Loaded)
                {
                    Console.Error.WriteLine(result.Message);
                    return false;
                }

                _commands = _model.PythonCommandsOf(_folder);
                _mark = _model.HistoryAdded;
                return true;
            }

            /// <summary>Waits for a line of <c>--run</c> that is a command of the tool to end, the window's thread kept running meanwhile.</summary>
            /// <param name="line">The line, as it was typed.</param>
            /// <returns>False when the command did not end in time, the reason written to the error output.</returns>
            internal bool Wait(string line)
            {
                if (!_commands.Contains(line.Trim(), StringComparer.OrdinalIgnoreCase))
                {
                    return true;
                }

                var watch = Stopwatch.StartNew();

                while (_model.IsCommandRunning)
                {
                    if (watch.Elapsed.TotalSeconds > Seconds)
                    {
                        Console.Error.WriteLine(line.Trim() + " did not end in " + Seconds + " seconds.");
                        return false;
                    }

                    // The tool's requests and the end of its environment are run by the window's thread.
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    Thread.Sleep(10);
                }

                return true;
            }

            /// <summary>Writes the lines the run wrote to the command line: to the output, or, for a tool refused or whose command did not end well, to the error output.</summary>
            /// <returns>False when the tool was refused or a command of it ended with an error.</returns>
            internal bool Report()
            {
                bool failed = _refused || _model.PythonRunsNotCompleted > 0;

                foreach (string line in _model.HistorySince(_mark))
                {
                    (failed ? Console.Error : Console.Out).WriteLine(line);
                }

                return !failed;
            }

            /// <summary>Ends the tool's process and removes the folder of the run's venvs.</summary>
            public void Dispose()
            {
                _model.DisposePython();

                try
                {
                    if (Directory.Exists(_root))
                    {
                        Directory.Delete(_root, true);
                    }
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    GeometryHelperLog.Warn(
                        "CadAppHost: the folder " + _root + " of a screenshot's Python was not removed.",
                        exception
                    );
                }
            }
        }

        /// <summary>
        /// Removes what screenshots kept under the temporary folder, in <c>ScreenshotSettings</c>, <c>ScreenshotPlugins</c> and
        /// <c>ScreenshotPython</c>: the folder of this process, those named by a process id no process has any more (a run
        /// that was killed, or whose loaded plugin kept a file locked while it ended), and any not named by a process id last
        /// written more than a day ago. The folder of a process that runs is left to it, however old. One that cannot be removed is left, and said in the log.
        /// </summary>
        internal static void CleanScreenshotFolders()
        {
            int own = Process.GetCurrentProcess().Id;
            DateTime stale = DateTime.UtcNow.AddDays(-1);

            foreach (string kind in new[] { "ScreenshotSettings", "ScreenshotPlugins", "ScreenshotPython" })
            {
                string parent = Path.Combine(Path.GetTempPath(), "OpenCAD2D", kind);

                if (!Directory.Exists(parent))
                {
                    continue;
                }

                foreach (string folder in Directory.GetDirectories(parent))
                {
                    try
                    {
                        bool named = int.TryParse(
                            Path.GetFileName(folder),
                            NumberStyles.None,
                            CultureInfo.InvariantCulture,
                            out int id
                        );

                        if (named ? id == own || !ProcessRuns(id) : Directory.GetLastWriteTimeUtc(folder) < stale)
                        {
                            Directory.Delete(folder, true);
                        }
                    }
                    catch (Exception exception)
                        when (exception is IOException || exception is UnauthorizedAccessException)
                    {
                        GeometryHelperLog.Warn(
                            "CadAppHost: the screenshot folder " + folder + " was not removed.",
                            exception
                        );
                    }
                }
            }
        }

        /// <summary>Tells whether a process with this id runs.</summary>
        private static bool ProcessRuns(int id)
        {
            try
            {
                using (Process.GetProcessById(id))
                {
                    return true;
                }
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        /// <summary>Gets the settings file a screenshot of this process keeps in, in a folder of its own under the temporary folder.</summary>
        internal static string ScreenshotSettingsPath =>
            Path.Combine(
                Path.GetTempPath(),
                "OpenCAD2D",
                "ScreenshotSettings",
                Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture),
                "settings.json"
            );

        /// <summary>Applies the <c>--toggle</c> names from screenshot mode to <paramref name="model"/>.</summary>
        internal static void ApplyScreenshotToggles(MainViewModel model, ICollection<string> toggles)
        {
            foreach (StatusToggleViewModel toggle in model.Toggles.Where(t => toggles.Contains(t.Name)))
            {
                model.SetToggle(toggle, !toggle.IsOn);
            }
        }

        /// <summary>Draws the window with a drawing open into a PNG, with no window shown.</summary>
        private int Screenshot(string[] args)
        {
            string output = null;
            string file = null;
            string spaceName = null;
            string run = null;
            string canvasOutput = null;
            double[] cursor = null;
            string typed = null;
            bool layers = false;
            string tab = null;
            string dialogName = null;
            string language = null;
            string pluginPath = null;
            string recent = null;
            var toggles = new List<string>();
            var select = new List<string>();
            int width = 1600;
            int height = 960;

            for (int i = 1; i < args.Length; i++)
            {
                string arg = args[i];

                if (string.Equals(arg, "--size", StringComparison.OrdinalIgnoreCase) && i + 2 < args.Length)
                {
                    width = int.Parse(args[++i], CultureInfo.InvariantCulture);
                    height = int.Parse(args[++i], CultureInfo.InvariantCulture);
                }
                else if (string.Equals(arg, "--space", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    spaceName = args[++i];
                }
                else if (string.Equals(arg, "--select", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    select.AddRange(
                        args[++i].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(h => h.Trim())
                    );
                }
                else if (string.Equals(arg, "--run", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    run = args[++i];
                }
                else if (string.Equals(arg, "--canvas", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    canvasOutput = args[++i];
                }
                else if (string.Equals(arg, "--cursor", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    cursor = args[++i].Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                }
                else if (string.Equals(arg, "--type", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    typed = args[++i];
                }
                else if (string.Equals(arg, "--toggle", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    toggles.AddRange(
                        args[++i]
                            .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                            .Select(t => t.Trim().ToUpperInvariant())
                    );
                }
                else if (string.Equals(arg, "--layers", StringComparison.OrdinalIgnoreCase))
                {
                    layers = true;
                }
                else if (string.Equals(arg, "--tab", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    tab = args[++i];
                }
                else if (string.Equals(arg, "--dialog", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    dialogName = args[++i];
                }
                else if (string.Equals(arg, "--plugin", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    pluginPath = Path.GetFullPath(args[++i]);
                }
                else if (string.Equals(arg, "--language", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    language = args[++i];
                }
                else if (string.Equals(arg, "--recent", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    recent = args[++i];
                }
                else if (ReadOption(args, ref i)) { }
                else if (output == null)
                {
                    output = arg;
                }
                else if (file == null)
                {
                    file = arg;
                }
            }

            if (output == null || width < 100 || height < 100 || (cursor != null && cursor.Length != 2))
            {
                Console.Error.WriteLine(Usage);
                return 2;
            }

            // A folder with a requirements.txt is a Python tool, loaded and run by the tools' host; any other path is a plugin.
            string pythonTool = pluginPath == null ? null : PythonToolFolder.Resolve(pluginPath);

            if (pythonTool != null)
            {
                pluginPath = null;
            }

            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher)
            );

            // The settings, tool palettes, plot styles and LISP registry of this run are kept in a folder of its own under the
            // temporary folder: a screenshot never reads or writes the user's (a plugin loaded is remembered in the settings).
            var model = new MainViewModel { SettingsPath = ScreenshotSettingsPath };
            CadUiLanguage.Use(CadLanguage.Find(language));

            // A host's parts, its dialogs not hooked: a dialog asked for is drawn below, not shown.
            Attach(model, null);
            model.StubDialogs();

            // Command plugins, kept in a folder of this run under the temporary folder, every file trusted.
            if (
                pluginPath != null
                || (dialogName ?? string.Empty).StartsWith("plugin", StringComparison.OrdinalIgnoreCase)
            )
            {
                string pluginRoot = Path.Combine(
                    Path.GetTempPath(),
                    "OpenCAD2D",
                    "ScreenshotPlugins",
                    Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture)
                );

                // The builds of plugins given as C# source stay in this run's folder too, never the user's PluginCache.
                var plugins = new CadPluginManager(
                    new CadPluginAssemblyLoader(Path.Combine(pluginRoot, "cache")),
                    Path.Combine(pluginRoot, "plugins"),
                    Path.Combine(pluginRoot, "plugins.json"),
                    Path.Combine(pluginRoot, "copies")
                )
                {
                    ConfirmUntrusted = path => true,
                };
                model.UsePlugins(plugins, loadAtStart: false);
                AttachPlugins(plugins);

                if (pluginPath != null && model.LoadPlugin(pluginPath)?.Succeeded != true)
                {
                    Console.Error.WriteLine(model.History.Last());
                    return 2;
                }
            }

            if (!Prepare(model))
            {
                return 2;
            }

            ApplyScreenshotToggles(model, toggles);

            if (file != null && !model.Open(file))
            {
                Console.Error.WriteLine(model.History.Last());
                return 2;
            }

            // Python comes after the drawing opens, so that the tools of the app's Pythons folder do not load as at the start: only the one given.
            if (pythonTool != null)
            {
                _screenshotPython = new ScreenshotPythonTool(model, pythonTool);

                if (!_screenshotPython.Load())
                {
                    return 2;
                }
            }

            if (spaceName != null)
            {
                CadSpace space = model.Document?.Spaces.FirstOrDefault(s =>
                    string.Equals(s.Name, spaceName, StringComparison.OrdinalIgnoreCase)
                );

                if (space == null)
                {
                    Console.Error.WriteLine("The drawing has no space named " + spaceName + ".");
                    return 2;
                }

                model.SelectSpace(space, asStep: false);
            }

            FrameworkElement root;
            Window window;

            if (layers)
            {
                // The lines of --run typed first, as MSPACE to show the VP columns of a viewport.
                foreach (string line in run == null ? Array.Empty<string>() : run.Split(';'))
                {
                    model.Execute(line);
                }

                run = null;
                LayerManagerViewModel manager = model.CreateLayerManager();

                if (manager == null)
                {
                    Console.Error.WriteLine("--layers needs a drawing.");
                    return 2;
                }

                var dialog = new LayerManagerWindow(manager);
                manager.SelectedRow = manager.Rows.FirstOrDefault(r => r.IsCurrent);
                root = dialog.Body;
                window = dialog;
                width = (int)dialog.Width;
                height = (int)dialog.Height;
            }
            else if (string.Equals(dialogName, "save-changes", StringComparison.OrdinalIgnoreCase))
            {
                // The question CLOSE asks of a drawing with changes not saved.
                var question = CadQuestionWindow.ForSave(
                    new[] { SaveChangesDocument ?? CadDocument.From(new DxfDatabase("AC1027"), "plan-level2.dxf") }
                );
                root = question.Body;
                window = question;
                width = (int)question.Width;
                height = MeasuredHeight(root, width);
            }
            else if (string.Equals(dialogName, "mtext-unsaved", StringComparison.OrdinalIgnoreCase))
            {
                // Multiline Text - Unsaved Changes, the question Esc asks in the MTEXT editor with changes.
                var question = new MTextUnsavedChangesWindow(new MTextUnsavedChangesViewModel());
                root = question.Body;
                window = question;
                width = (int)question.Width;
                height = MeasuredHeight(root, width);
            }
            else if (string.Equals(dialogName, "secureload", StringComparison.OrdinalIgnoreCase))
            {
                // Security - Unsigned Executable File, the warning of SECURELOAD 1, over a file made for the picture.
                string lispFolder = Path.Combine(Path.GetTempPath(), "OpenCAD2D", "ScreenshotSecurity", "lisp");
                Directory.CreateDirectory(lispFolder);
                string lisp = Path.Combine(lispFolder, "area-table.lsp");
                File.WriteAllText(lisp, "(defun c:AT () (princ))\n");
                var warning = new LoadSecurityWindow(new LoadSecurityViewModel(lisp));
                root = warning.Body;
                window = warning;
                width = (int)warning.Width;
                height = BoundHeight(root, width);
            }
            else if (string.Equals(dialogName, "writable-folder", StringComparison.OrdinalIgnoreCase))
            {
                // Trusted File Search Path - Security Concern, asked when Add folder… of the Security page picks a folder the app can write in.
                var question = CadQuestionWindow.ForWritableTrustedFolder(@"C:\Users\Public\Lisp");
                root = question.Body;
                window = question;
                width = (int)question.Width;
                height = MeasuredHeight(root, width);
            }
            else if (string.Equals(dialogName, "settings-security", StringComparison.OrdinalIgnoreCase))
            {
                // Security Options, the dialog of the System tab, with three trusted folders, the second selected, and three files always loaded.
                GlobalSettings sample = model.Settings.Clone();
                sample.TrustedPaths = @"D:\CAD\Lisp;D:\CAD\Company\...;%USERPROFILE%\Documents\Scripts";
                sample.AlwaysLoadedFiles = new[]
                {
                    new string('1', 64) + @"|D:\CAD\Lisp\area-table.lsp",
                    new string('2', 64) + @"|D:\CAD\Lisp\title-block.lsp",
                    new string('3', 64) + @"|D:\CAD\Company\level-marks.lsp",
                };
                model.ApplySettings(sample);
                GlobalSettingsViewModel settings = model.CreateGlobalSettings("Security");
                settings.SelectedTrustedFolder = settings.TrustedFolders.First(f => f.Entry == @"D:\CAD\Company\...");
                var dialog = new SecurityOptionsWindow(settings);
                root = dialog.Body;
                window = dialog;
                width = (int)dialog.Width;
                height = (int)dialog.Height;
            }
            else if (
                (dialogName ?? string.Empty).StartsWith("window-colors", StringComparison.OrdinalIgnoreCase)
                || string.Equals(dialogName, "plot-style-table", StringComparison.OrdinalIgnoreCase)
            )
            {
                // Drawing Window Colors on a context (window-colors:Sheet / layout, window-colors:Block editor) or Plot Style Table
                // Settings, the dialogs of the Display and Plot and Publish tabs, over the settings Options edits.
                GlobalSettingsViewModel settings = model.CreateGlobalSettings(
                    dialogName.StartsWith("window-colors", StringComparison.OrdinalIgnoreCase)
                        ? "Display"
                        // not translated: the names of Options' tabs and groups, found by their English
                        : "Plot and Publish"
                );

                if (dialogName.StartsWith("window-colors", StringComparison.OrdinalIgnoreCase))
                {
                    int colon = dialogName.IndexOf(':');
                    settings.BeginDrawingWindowColors(colon < 0 ? null : dialogName.Substring(colon + 1).Trim());
                    var dialog = new DrawingWindowColorsWindow(settings);
                    root = dialog.Body;
                    window = dialog;
                    width = (int)dialog.Width;
                    height = (int)dialog.Height;
                }
                else
                {
                    settings.BeginSubDialog(OptionsSubDialog.PlotStyleTableSettings);
                    var dialog = new PlotStyleTableSettingsWindow(settings);
                    root = dialog.Body;
                    window = dialog;
                    width = (int)dialog.Width;
                    height = (int)dialog.Height;
                }
            }
            else if (
                string.Equals(dialogName, "hidden-messages", StringComparison.OrdinalIgnoreCase)
                || string.Equals(dialogName, "right-click", StringComparison.OrdinalIgnoreCase)
                || string.Equals(dialogName, "field-update", StringComparison.OrdinalIgnoreCase)
                || string.Equals(dialogName, "grip-colors", StringComparison.OrdinalIgnoreCase)
            )
            {
                // Hidden Message Settings, Right-Click Customization, Field Update Settings or Grip Colors, the dialogs of the System,
                // User Preferences and Selection tabs, over the settings Options edits; the first one lists its Unsaved Changes message hidden.
                bool hidden = string.Equals(dialogName, "hidden-messages", StringComparison.OrdinalIgnoreCase);
                bool right = string.Equals(dialogName, "right-click", StringComparison.OrdinalIgnoreCase);
                bool field = string.Equals(dialogName, "field-update", StringComparison.OrdinalIgnoreCase);
                GlobalSettingsViewModel settings = model.CreateGlobalSettings(
                    hidden ? "System"
                    // not translated: the names of Options' tabs and groups, found by their English
                    : right || field ? "User Preferences"
                    : "Selection"
                );

                if (hidden)
                {
                    settings.Working.MTextUnsavedChanges = "Yes";
                }

                OptionsSubDialog which =
                    hidden ? OptionsSubDialog.HiddenMessages
                    : right ? OptionsSubDialog.RightClickCustomization
                    : field ? OptionsSubDialog.FieldUpdateSettings
                    : OptionsSubDialog.GripColors;
                settings.BeginSubDialog(which);
                Window dialog =
                    hidden ? new HiddenMessagesWindow(settings)
                    : right ? new RightClickCustomizationWindow(settings)
                    : field ? (Window)new FieldUpdateSettingsWindow(settings)
                    : new GripColorsWindow(settings);
                root = (FrameworkElement)dialog.Content;
                window = dialog;
                width = (int)dialog.Width;
                height = (int)dialog.Height;
            }
            else if (string.Equals(dialogName, "command-aliases", StringComparison.OrdinalIgnoreCase))
            {
                // Command Aliases and Keys, the dialog of User Preferences' button, with AutoCAD's defaults.
                var dialog = new CommandAliasesWindow(model.CreateGlobalSettings("Shortcuts"));
                root = dialog.Body;
                window = dialog;
                width = (int)dialog.Width;
                height = (int)dialog.Height;
            }
            else if (
                string.Equals(dialogName, "color", StringComparison.OrdinalIgnoreCase)
                || (dialogName ?? string.Empty).StartsWith("truecolor", StringComparison.OrdinalIgnoreCase)
            )
            {
                // Select Color on index 30, as the Layer manager shows it for a layer's colour cell; truecolor-rgb on the RGB model.
                var dialog = new SelectColorWindow(
                    new SelectColorViewModel(DxfColor.FromColorIndex(DxfColorMethod.ByAci, 30), true)
                );
                dialog.Model.IsTrueColorTab = dialogName.StartsWith("truecolor", StringComparison.OrdinalIgnoreCase);
                dialog.Model.ColorModel = string.Equals(dialogName, "truecolor-rgb", StringComparison.OrdinalIgnoreCase)
                    ? "RGB"
                    : "HSL";
                root = dialog.Body;
                window = dialog;
                width = (int)dialog.Width;
                height = (int)dialog.Height;
            }
            else if (dialogName != null && dialogName.StartsWith("constraints", StringComparison.OrdinalIgnoreCase))
            {
                // Constraint Settings on a tab, as CONSTRAINTSETTINGS shows it: --dialog constraints, or --dialog constraints:2
                // (0 Geometric, 1 Dimensional, 2 AutoConstrain).
                int colon = dialogName.IndexOf(':');
                int which =
                    colon >= 0
                    && int.TryParse(
                        dialogName.Substring(colon + 1),
                        System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out int given
                    )
                        ? given
                        : 0;
                var dialog = new ConstraintSettingsWindow(
                    new ConstraintSettingsViewModel(
                        new CadConstraintSettingsRequest(new CadConstraintSettings(), which)
                    )
                );
                root = dialog.Body;
                window = dialog;
                width = (int)dialog.Width;
                height = (int)dialog.Height;
            }
            else if (dialogName != null && string.Equals(dialogName, "parameters", StringComparison.OrdinalIgnoreCase))
            {
                // The Parameters Manager over the drawing open, as PARAMETERS shows it.
                var dialog = new ParametersPaletteWindow(new ParametersPaletteViewModel { Document = model.Document });
                root = dialog.Body;
                window = dialog;
                width = (int)dialog.Width;
                height = (int)dialog.Height;
            }
            else if (dialogName != null && dialogName.StartsWith("dsettings", StringComparison.OrdinalIgnoreCase))
            {
                // Drafting Settings on a tab, as DSETTINGS shows it: --dialog dsettings, or --dialog "dsettings:Snap and Grid".
                int colon = dialogName.IndexOf(':');
                var dialog = new DraftingSettingsWindow(
                    model.CreateDraftingSettings(colon < 0 ? null : dialogName.Substring(colon + 1))
                );
                root = dialog.Body;
                window = dialog;
                width = (int)dialog.Width;
                height = (int)dialog.Height;
            }
            else if (
                dialogName != null
                && model.Document != null
                && (
                    dialogName.StartsWith("plot:", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(dialogName, "plot-custom", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(dialogName, "plot-view", StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                bool viewShown = string.Equals(dialogName, "plot-view", StringComparison.OrdinalIgnoreCase);
                // PLOT's dialog on a raster device, --dialog plot:png or plot:jpg, and its Custom Image Size, --dialog plot-custom.
                var job = new CadPlotJob(
                    model.Space,
                    CadPlotSettings.Read(model.Document, model.Space),
                    DisplayBox.Empty,
                    null
                );
                if (!viewShown)
                {
                    job.Settings.UseDevice(
                        dialogName.EndsWith("jpg", StringComparison.OrdinalIgnoreCase)
                            ? CadPlotSettings.JpgDevice
                            : CadPlotSettings.PngDevice
                    );
                }

                job.Settings.Area = viewShown ? CadPlotArea.View : CadPlotArea.Extents;
                var plot = new PlotDialogViewModel(model.Document, job, false, null, model.Settings.CustomPixelSizes);

                if (string.Equals(dialogName, "plot-custom", StringComparison.OrdinalIgnoreCase))
                {
                    var custom = new CustomImageSizeWindow(new CustomImageSizeViewModel(CadPaper.Pixels(2480, 1754)));
                    (window, root) = (custom, custom.Body);
                }
                else
                {
                    var dialog = new PlotWindow(plot);
                    (window, root) = (dialog, dialog.Body);
                }

                width = (int)window.Width;
                height = (int)window.Height;
            }
            else if (
                dialogName != null
                && dialogName.EndsWith("-menu", StringComparison.OrdinalIgnoreCase)
                && !dialogName.StartsWith("app-menu", StringComparison.OrdinalIgnoreCase)
            )
            {
                // A menu of the window, drawn as it opens: the lines of --run typed first, for the menu of a point prompt.
                // Each part is one line of the command line; an empty part is Enter.
                foreach (string line in run == null ? Array.Empty<string>() : run.Split(';'))
                {
                    model.Execute(line);
                }

                run = null;
                if (string.Equals(dialogName, "drawings-menu", StringComparison.OrdinalIgnoreCase))
                {
                    // The menu is of a row of the list, which has rows only while it is shown.
                    model.IsFileListShown = true;
                }

                FileRowViewModel row = model.FileRows.FirstOrDefault(r => !r.IsHeader);

                if (row != null)
                {
                    model.SelectFileRow(row);
                }

                IReadOnlyList<CadMenuItemViewModel> items =
                    string.Equals(dialogName, "osnap-menu", StringComparison.OrdinalIgnoreCase) ? model.OsnapMenu()
                    : string.Equals(dialogName, "snap-menu", StringComparison.OrdinalIgnoreCase)
                        ? model.SnapOverrideMenu()
                    : string.Equals(dialogName, "canvas-menu", StringComparison.OrdinalIgnoreCase)
                        ? model.CanvasMenu() ?? Array.Empty<CadMenuItemViewModel>()
                    : string.Equals(dialogName, "drawings-menu", StringComparison.OrdinalIgnoreCase)
                        ? model.FileRowMenu(row)
                    : string.Equals(dialogName, "cmdline-menu", StringComparison.OrdinalIgnoreCase)
                        ? model.CommandLineMenu()
                    : string.Equals(dialogName, "recent-commands-menu", StringComparison.OrdinalIgnoreCase)
                        ? model.CommandLineMenu()[0].Items
                    : string.Equals(dialogName, "input-settings-menu", StringComparison.OrdinalIgnoreCase)
                        ? model.CommandLineMenu()[1].Items
                    : string.Equals(dialogName, "scale-menu", StringComparison.OrdinalIgnoreCase) ? model.ScaleMenu()
                    : Array.Empty<CadMenuItemViewModel>();

                if (items.Count == 0)
                {
                    Console.Error.WriteLine(
                        "--dialog "
                            + dialogName
                            + ": no such menu, or nothing to show: snap-menu needs a point asked (--run \"LINE\"), drawings-menu a drawing, scale-menu a scale shown."
                    );
                    return 2;
                }

                root = CadMenus.Make(items);
                window = new Window();
                width = 260;
                height = MeasuredHeight(root, width);
            }
            else if (
                dialogName != null
                && (
                    dialogName.StartsWith("missing-shx", StringComparison.OrdinalIgnoreCase)
                    || dialogName.StartsWith("missing-fonts", StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                // Missing SHX files for the drawing opened, or for a drawing of three styles whose SHX files are missing;
                // missing-shx-replace on Specify a replacement. missing-fonts adds two TrueType styles the machine has not
                // (Missing Fonts), and missing-fonts-truetype has those alone.
                CadDocument document = model.Document;
                IReadOnlyList<CadMissingFont> missing = document?.FindMissingFonts() ?? Array.Empty<CadMissingFont>();
                IReadOnlyList<string> trueType = document?.FindMissingTrueTypeFonts() ?? Array.Empty<string>();

                if (missing.Count == 0 && trueType.Count == 0)
                {
                    bool withTrueType = dialogName.StartsWith("missing-fonts", StringComparison.OrdinalIgnoreCase);
                    bool withShx = !dialogName.Contains("-truetype");
                    var database = new DxfDatabase("AC1027");

                    database.TextStyleTable["Standard"].FileName = CadFonts.BuiltInName + ".shx";

                    if (withShx)
                    {
                        database.TextStyleTable.Add(
                            new DxfTextStyleTableRecord
                            {
                                Name = "HZ",
                                FileName = CadFonts.BuiltInName + ".shx",
                                BigFontFileName = "hztxt.shx",
                            }
                        );
                        database.TextStyleTable.Add(
                            new DxfTextStyleTableRecord
                            {
                                Name = "Notes-CN",
                                FileName = CadFonts.BuiltInName + ".shx",
                                BigFontFileName = "hztxt.shx",
                            }
                        );
                        database.TextStyleTable.Add(
                            new DxfTextStyleTableRecord { Name = "Dims", FileName = "romand.shx" }
                        );
                        database.TextStyleTable.Add(
                            new DxfTextStyleTableRecord { Name = "TITLE", FileName = "romand.shx" }
                        );
                        database.TextStyleTable.Add(
                            new DxfTextStyleTableRecord { Name = "TSSD_Note", FileName = "tssdeng.shx" }
                        );
                    }

                    if (withTrueType)
                    {
                        database.TextStyleTable.Add(
                            new DxfTextStyleTableRecord
                            {
                                Name = "KR-Notes",
                                Font = new DxfFontDescriptor("DotumChe", false, false, 0, 34),
                            }
                        );
                        database.TextStyleTable.Add(
                            new DxfTextStyleTableRecord
                            {
                                Name = "KR-Title",
                                Font = new DxfFontDescriptor("Batang", false, false, 0, 18),
                            }
                        );
                    }

                    document = CadDocument.From(database, "plan-level2.dxf");
                    document.Fonts = new GlobalSettings().ToFonts(f => f == "Arial");
                    missing = document.FindMissingFonts();
                    trueType = document.FindMissingTrueTypeFonts();
                }

                var dialog = new MissingShxWindow(new MissingShxViewModel(document, missing, trueType, "Arial"));
                dialog.Model.Replace = dialogName.EndsWith("-replace", StringComparison.OrdinalIgnoreCase);
                root = dialog.Body;
                window = dialog;
                width = (int)dialog.Width;

                // The rows of the lists are made as the content is laid out the first time: lay it out, then measure.
                height = MeasuredHeight(root, width);
                root.Arrange(new Rect(0, 0, width, height));
                root.UpdateLayout();
                height = MeasuredHeight(root, width);
            }
            else if (string.Equals(dialogName, "ptype", StringComparison.OrdinalIgnoreCase))
            {
                // Point Style, as PTYPE shows it, for the drawing opened or a new one, the lines of --run typed first.
                foreach (string line in run == null ? Array.Empty<string>() : run.Split(';'))
                {
                    model.Execute(line);
                }

                run = null;
                var dialog = new PointStyleWindow(
                    model.CreatePointStyle()
                        ?? new PointStyleViewModel(CadDocument.From(new DxfDatabase("AC1027"), "plan-level2.dxf"))
                );
                root = dialog.Body;
                window = dialog;
                width = (int)dialog.Width;
                height = (int)dialog.Height;
            }
            else if (string.Equals(dialogName, "pastespec", StringComparison.OrdinalIgnoreCase))
            {
                // Paste Special for what the lines of --run copied, or for twelve objects of plan-level2.dxf, as the design has
                // it, where they copied none; Drawing entities as a block chosen, as the design shows.
                foreach (
                    string line in (run ?? string.Empty).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                )
                {
                    model.Execute(line);
                }

                run = null;
                CadClipboardData data = model.Clipboard.GetData()
                    ?? new CadClipboardData("  0\nEOF\n", null, null, "plan-level2.dxf", "Model", 12);
                var dialog = new PasteSpecialWindow(new PasteSpecialViewModel(data));
                dialog.Model.Selected = dialog.Model.Formats[1];
                root = dialog.Body;
                window = dialog;
                width = (int)dialog.Width;
                height = (int)dialog.Height;
            }
            else if (model.Document != null && LinetypeOrHatchDialog(model, dialogName, ref run, out window, out root))
            {
                // The Linetype Manager, its Load dialog, Select Linetype or the Hatch dialog, after the lines of --run.
                width = (int)window.Width;
                height = (int)window.Height;
            }
            else if (model.Document != null && BlockDialog(model, dialogName, ref run, out window, out root))
            {
                // The block dialogs, after the lines of --run.
                width = (int)window.Width;
                height = (int)window.Height;
            }
            else if (model.Document != null && ManagerDialog(model, dialogName, ref run, out window, out root))
            {
                // The managers of round six, after the lines of --run.
                width = (int)window.Width;
                height = (int)window.Height;
            }
            else if (model.Document != null && StyleDialog(model, dialogName, ref run, out window, out root))
            {
                // The Text Style dialog, the Dimension Style Manager and its dialogs, after the lines of --run.
                width = (int)window.Width;
                height = double.IsNaN(window.Height) ? MeasuredHeight(root, width) : (int)window.Height;
            }
            else if (CadAppSheetSetDialogs.Knows(dialogName))
            {
                // The sheet set dialogs of A12 4b, over a sample sheet set built in the temporary files.
                if (!CadAppSheetSetDialogs.TryCreate(dialogName, out window, out root))
                {
                    return 2;
                }

                width = (int)window.Width;

                // The rows of its grids and lists are made while the layout settles, not at the first measure.
                root.Measure(new Size(width, double.PositiveInfinity));
                root.Arrange(new Rect(0, 0, width, root.DesiredSize.Height));
                root.UpdateLayout();
                height = (int)Math.Ceiling(root.DesiredSize.Height);
            }
            else if (CadAppDialogs.Knows(dialogName))
            {
                // The dialogs of rounds 5 to 9 (Multiline Style to Object Selection Filters), after the lines of --run.
                if (model.Document == null)
                {
                    Console.Error.WriteLine("--dialog " + dialogName + ": needs a drawing.");
                    return 2;
                }

                if (!CadAppDialogs.TryCreate(model, dialogName, ref run, out window, out root))
                {
                    return 2;
                }

                width = (int)window.Width;
                height = double.IsNaN(window.Height) ? MeasuredHeight(root, width) : (int)window.Height;
            }
            else if (CadAppUpdateDialogs.Knows(dialogName))
            {
                // Check for Updates in each state, the start-up notice on the main window, and the menu of the Help button.
                if (
                    !CadAppUpdateDialogs.TryCreate(
                        model,
                        dialogName,
                        AppName,
                        out window,
                        out root,
                        out bool mainWindow
                    )
                )
                {
                    return 2;
                }

                if (window is CheckForUpdatesWindow)
                {
                    // Its panels show and hide by what its state binds, so the height is the one with the bindings let run.
                    width = (int)window.Width;
                    height = BoundHeight(root, width);
                }
                else if (!mainWindow)
                {
                    width = 260;
                    height = BoundHeight(root, width);
                }
            }
            else if (dialogName != null && dialogName.StartsWith("app-menu", StringComparison.OrdinalIgnoreCase))
            {
                // The application menu of the G button, on Recent Documents or, after a colon, the list of an item: app-menu:export.
                FillRecent(model, recent);
                AppMenuViewModel menu = model.CreateAppMenu(AppName);
                int colon = dialogName.IndexOf(':');

                if (colon > 0)
                {
                    menu.ShownItem = menu.Items.FirstOrDefault(m =>
                        string.Equals(m.Key, dialogName.Substring(colon + 1), StringComparison.OrdinalIgnoreCase)
                    );
                }

                root = new AppMenuView { DataContext = menu };
                window = new Window { DataContext = menu };
                width = 620;
                height = BoundHeight(root, width);
            }
            else if (dialogName != null && dialogName.StartsWith("autocomplete:", StringComparison.OrdinalIgnoreCase))
            {
                // The command line's AutoComplete list for what follows the colon, the lines of --run typed first.
                foreach (string line in run == null ? Array.Empty<string>() : run.Split(';'))
                {
                    model.Execute(line);
                }

                run = null;

                if (model.Document == null)
                {
                    model.NewDrawing();
                }

                model.CommandText = dialogName.Substring("autocomplete:".Length);
                model.ShowSuggestions();
                root = new CommandSuggestionList { DataContext = model };
                window = new Window { DataContext = model };
                width = 380;
                height = BoundHeight(root, width);
            }
            else if (dialogName != null && GlobalCategory(dialogName, out string category))
            {
                // Options on a tab, as OPTIONS shows it: --dialog options, or --dialog "settings:Selection" (an old category name opens its tab).
                var dialog = new GlobalSettingsWindow(model.CreateGlobalSettings(category));
                root = dialog.Body;
                window = dialog;
                width = (int)dialog.Width;
                height = (int)dialog.Height;
            }
            else if (string.Equals(dialogName, "plugin-settings", StringComparison.OrdinalIgnoreCase))
            {
                // Plugin Settings of the first plugin or Python tool loaded (--plugin) that declares settings, opened as Settings… opens it.
                PluginSettingsViewModel settings = null;
                var applications = new AppLoadViewModel(model);
                AppLoadRow declaring = applications.Rows.FirstOrDefault(r => r.HasSettings);

                if (declaring != null)
                {
                    applications.ChooseRows(new[] { declaring });
                    applications.ShowSettings = shown =>
                    {
                        settings = shown;
                        return false;
                    };
                    applications.OpenSettings();
                }

                applications.Dispose();

                if (settings == null)
                {
                    Console.Error.WriteLine(
                        "--dialog plugin-settings: needs --plugin of a plugin or a Python tool that declares settings."
                    );
                    return 2;
                }

                var dialog = new PluginSettingsWindow(settings);
                root = dialog.Body;
                window = dialog;
                width = (int)dialog.Width;

                // The rows of its items control are made while the layout settles, not at the first measure.
                root.Measure(new Size(width, double.PositiveInfinity));
                root.Arrange(new Rect(0, 0, width, root.DesiredSize.Height));
                root.UpdateLayout();
                height = (int)Math.Ceiling(root.DesiredSize.Height);
            }
            else if (dialogName != null && dialogName.StartsWith("plugin", StringComparison.OrdinalIgnoreCase))
            {
                // Load/Unload Applications, or the question asked before an untrusted load.
                if (string.Equals(dialogName, "plugin-untrusted", StringComparison.OrdinalIgnoreCase))
                {
                    // A plugin outside the trusted folders is asked about with the warning of SECURELOAD 1, as a LISP file is.
                    var warning = new LoadSecurityWindow(
                        new LoadSecurityViewModel(pluginPath ?? @"D:\Dev\CircleTools\bin\Debug\CircleTools.dll")
                    );
                    root = warning.Body;
                    window = warning;
                    width = (int)warning.Width;
                    height = BoundHeight(root, width);
                }
                else if (model.Plugins != null)
                {
                    var dialog = new AppLoadWindow(new AppLoadViewModel(model));
                    root = dialog.Body;
                    window = dialog;
                    width = (int)dialog.Width;
                    height = (int)dialog.Height;
                }
                else
                {
                    Console.Error.WriteLine("--dialog " + dialogName + ": needs --plugin.");
                    return 2;
                }
            }
            else if (dialogName != null)
            {
                // A dialog of the host's.
                if (!TryCreateDialog(model, dialogName, out window, out root))
                {
                    return 2;
                }

                width = (int)window.Width;
                height = double.IsNaN(window.Height) ? MeasuredHeight(root, width) : (int)window.Height;
            }
            else
            {
                window = new CadAppWindow(model, AppName);

                // The window hooks its dialogs; none may open here, so a command asking for a file or a dialog asks on the command line.
                model.StubDialogs();
                model.ApplySettings(new GlobalSettings());
                FillRecent(model, recent);
                root = (FrameworkElement)window.Content;
            }

            TakeOut(window, root);
            object context =
                layers ? (object)((LayerManagerWindow)window).Model
                : dialogName != null ? window.DataContext
                : model;
            root.DataContext = context;

            // The workspace hooks the window's dialogs again once it is given the view model; none may open here either, so
            // that WBLOCK typed by --run, as W, asks on the command line rather than showing Write Block.
            if (!layers && dialogName == null)
            {
                model.StubDialogs();
            }

            // A dialog sized to its content is measured again out of its window, its rows bound now.
            if (dialogName != null && window.SizeToContent != SizeToContent.Manual)
            {
                height = MeasuredHeight(root, width);
            }

            Layout(root, width, height);

            if (tab != null)
            {
                // Home is no extension: the tab shown where none is selected.
                bool home = string.Equals(tab, "Home", StringComparison.OrdinalIgnoreCase);
                CadWorkspaceExtension selected =
                    home ? null
                    : string.Equals(tab, "Plugins", StringComparison.OrdinalIgnoreCase) ? model.PluginsTab
                    : string.Equals(tab, "Settings", StringComparison.OrdinalIgnoreCase) ? model.SettingsTab
                    : string.Equals(tab, "Insert", StringComparison.OrdinalIgnoreCase) ? model.InsertTab
                    : string.Equals(tab, "Annotate", StringComparison.OrdinalIgnoreCase) ? model.AnnotateTab
                    : string.Equals(tab, "Parametric", StringComparison.OrdinalIgnoreCase) ? model.ParametricTab
                    : string.Equals(tab, "View", StringComparison.OrdinalIgnoreCase) ? model.ViewTab
                    : string.Equals(tab, "Manage", StringComparison.OrdinalIgnoreCase) ? model.ManageTab
                    : string.Equals(tab, "Output", StringComparison.OrdinalIgnoreCase) ? model.OutputTab
                    : string.Equals(tab, "Layout", StringComparison.OrdinalIgnoreCase) ? model.LayoutTab
                    : string.Equals(tab, "Express Tools", StringComparison.OrdinalIgnoreCase) ? model.ExpressToolsTab
                    : model.Extensions.FirstOrDefault(e =>
                        string.Equals(e.TabHeader, tab, StringComparison.OrdinalIgnoreCase)
                    );

                if (selected == null && !home)
                {
                    Console.Error.WriteLine("--tab " + tab + ": no such tab.");
                    return 2;
                }

                model.SelectedTab = selected;
                Layout(root, width, height);
            }

            if (!SelectAfterTab(model, out bool picked))
            {
                return 2;
            }

            if (picked)
            {
                Layout(root, width, height);
            }

            if (select.Count > 0 && model.Document != null)
            {
                model.Document.Selection.Set(select);
                Layout(root, width, height);
            }

            if (run != null)
            {
                // Each part is one line of the command line; an empty part is Enter.
                foreach (string line in run.Split(';'))
                {
                    model.Execute(line);

                    if (_screenshotPython != null && !_screenshotPython.Wait(line))
                    {
                        return 2;
                    }
                }

                // What a Python tool wrote is on the output; a tool refused is on the error output, with exit code 2.
                if (_screenshotPython != null && !_screenshotPython.Report())
                {
                    return 2;
                }

                Layout(root, width, height);
            }

            if (cursor != null && root is CadWorkspace workspace)
            {
                workspace.DrawingCanvas.MoveCursorTo(cursor[0], cursor[1]);
                Layout(root, width, height);
            }

            if (typed != null && root is CadWorkspace)
            {
                // What is typed and not yet sent, the AutoComplete list shown for it; {Down} opens the options menu of the prompt.
                if (typed == "{Down}")
                {
                    model.OpenDynamicInputMenu();
                }
                else
                {
                    model.CommandText = typed;
                    model.ShowSuggestions();
                }

                Layout(root, width, height);
            }

            if (canvasOutput != null)
            {
                // The canvas reads the pictures of images on a worker thread a screenshot never waits for; here they are read first.
                if (root is CadWorkspace imaged)
                {
                    imaged.DrawingCanvas.RenderNowWithImages();
                    root.UpdateLayout();
                }

                CadCanvas canvas = (root as CadWorkspace)?.DrawingCanvas;
                byte[] png = canvas?.BitmapPng();

                if (png == null)
                {
                    Console.Error.WriteLine("--canvas: there is no drawing canvas to write.");
                    return 2;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(canvasOutput)));
                File.WriteAllBytes(canvasOutput, png);
                Point corner = canvas.TranslatePoint(new Point(0, 0), root);
                Console.WriteLine(
                    "Wrote "
                        + Path.GetFullPath(canvasOutput)
                        + " ("
                        + canvas.PixelWidth
                        + " by "
                        + canvas.PixelHeight
                        + ", at "
                        + corner.X.ToString("0.###", CultureInfo.InvariantCulture)
                        + ","
                        + corner.Y.ToString("0.###", CultureInfo.InvariantCulture)
                        + " of the window)."
                );
            }

            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            string folder = Path.GetDirectoryName(Path.GetFullPath(output));
            Directory.CreateDirectory(folder);

            using (FileStream stream = File.Create(output))
            {
                encoder.Save(stream);
            }

            // A drawing --run changed is not asked about: the question is a dialog, which nobody answers here.
            model.AskSaveAll = documents => CadSaveChoice.DontSave;
            window.Close();
            Console.WriteLine("Wrote " + Path.GetFullPath(output) + " (" + width + " by " + height + ").");
            return 0;
        }

        /// <summary>
        /// The dialogs of C9 a --dialog names, the lines of --run typed first: linetype (the Linetype Manager, its details shown,
        /// the presenter's own linetypes waiting to be loaded), linetype-load (Load or Reload Linetypes on acadiso.lin or the
        /// presenter's own set), select-linetype (Select Linetype), hatch (the Hatch dialog on ANSI31), hatch-gradient (on a
        /// gradient), hatch-user (on lines of the user's, doubled), hatch-solid (on a solid fill) and hatch-file (a .pat file of
        /// the user's chosen, a pattern of it shown). False for any other name.
        /// </summary>
        private static bool LinetypeOrHatchDialog(
            MainViewModel model,
            string dialogName,
            ref string run,
            out Window window,
            out FrameworkElement root
        )
        {
            window = null;
            root = null;
            string name = (dialogName ?? string.Empty).ToLowerInvariant();

            if (
                name != "linetype"
                && name != "linetype-load"
                && name != "select-linetype"
                && !name.StartsWith("hatch", StringComparison.Ordinal)
            )
            {
                return false;
            }

            foreach (string line in run == null ? Array.Empty<string>() : run.Split(';'))
            {
                model.Execute(line);
            }

            run = null;

            switch (name)
            {
                case "linetype":
                    LinetypeManagerViewModel manager = model.CreateLinetypeManager();
                    manager.Add(
                        CadLinetypeFile.BuiltIn.Where(l => l.Name == "DASHDOT" || l.Name == "GAS_LINE"),
                        CadLinetypeFile.BuiltInName
                    );
                    manager.SelectedRow = manager.Rows.FirstOrDefault(r => r.Name == "DASHDOT");
                    manager.ShowDetails = true;
                    var managerWindow = new LinetypeManagerWindow(manager);
                    window = managerWindow;
                    root = managerWindow.Body;
                    break;
                case "linetype-load":
                    var load = new LoadLinetypesViewModel(model.Document);

                    foreach (LoadLinetypeRowViewModel row in load.Rows.Take(3))
                    {
                        row.IsChosen = true;
                    }

                    var loadWindow = new LoadLinetypesWindow(load);
                    window = loadWindow;
                    root = loadWindow.Body;
                    break;
                case "select-linetype":
                    var select = new SelectLinetypeViewModel(model.Document, model.Document.Database.Celtype);
                    var selectWindow = new SelectLinetypeWindow(select);
                    window = selectWindow;
                    root = selectWindow.Body;
                    break;
                default:
                    CadHatchSettings settings = model.Document.HatchSettings.Clone();
                    settings.Type =
                        name == "hatch-gradient" ? CadHatchType.Gradient
                        : name == "hatch-user" ? CadHatchType.UserDefined
                        : name == "hatch-solid" ? CadHatchType.Solid
                        : settings.Type;
                    settings.Double = name == "hatch-user";
                    settings.Spacing = 2.0;
                    settings.Angle = name == "hatch-user" ? 30.0 : settings.Angle;
                    var hatch = new HatchSettingsViewModel(model.Document, settings, false);

                    // hatch-file: a .pat file of six patterns chosen by Browse…, GRATING-30 of it chosen.
                    if (name == "hatch-file")
                    {
                        string folder = Path.Combine(Path.GetTempPath(), "OpenCAD2D", "ScreenshotPatterns");
                        Directory.CreateDirectory(folder);
                        string pat = Path.Combine(folder, "steel-works.pat");
                        File.WriteAllText(
                            pat,
                            "*GRATING-30,Grating at 30 degrees\n30, 0,0, 0,5\n120, 0,0, 0,5\n*CHEQUER,Chequer plate\n45, 0,0, 0,6, 3,-3\n135, 0,0, 0,6, 3,-3\n"
                                + "*MESH-50,Mesh 50\n0, 0,0, 0,50\n90, 0,0, 0,50\n*BOLTS,Bolt pattern\n0, 0,0, 10,10, 0,-10\n*FLOOR-PL,Floor plate\n60, 0,0, 0,8, 4,-4\n"
                                + "*ANSI31,Not the built-in one\n45, 0,0, 0,1\n*WELD,Weld\n45, 0,0, 0,2, 1,-1\n"
                        );
                        hatch.PatternFile = pat;
                        hatch.Pattern = hatch.Patterns.First(p => p.Name == "GRATING-30");
                    }

                    var hatchWindow = new HatchSettingsWindow(hatch);
                    window = hatchWindow;
                    root = hatchWindow.Body;
                    break;
            }

            return true;
        }

        /// <summary>
        /// The files of --recent put into Recent Documents, parted by |, the first opened last (an hour apart), a file written
        /// with * pinned in the order written; nothing for null.
        /// </summary>
        private static void FillRecent(MainViewModel model, string recent)
        {
            if (recent == null)
            {
                return;
            }

            GlobalSettings settings = model.Settings.Clone();
            string[] files = recent.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            DateTime now = DateTime.UtcNow;

            for (int i = files.Length - 1; i >= 0; i--)
            {
                settings.NoteFileOpened(Path.GetFullPath(files[i].TrimStart('*')), now.AddHours(-i));
            }

            foreach (string file in files.Where(f => f.StartsWith("*", StringComparison.Ordinal)))
            {
                settings.SetFilePinned(Path.GetFullPath(file.TrimStart('*')), true);
            }

            model.ApplySettings(settings);
        }

        /// <summary>Whether a --dialog names Options: options, or settings: and one of its tabs, or a category of the window before it had tabs, given back.</summary>
        private static bool GlobalCategory(string dialogName, out string category)
        {
            string[] categories =
            {
                "Files",
                "Display",
                // not translated: the names of Options' tabs and groups, found by their English
                "Open and Save",
                // not translated: the names of Options' tabs and groups, found by their English
                "Plot and Publish",
                "System",
                // not translated: the names of Options' tabs and groups, found by their English
                "User Preferences",
                "Drafting",
                "Selection",
                "Profiles",
                "OpenCAD2D",
                "Appearance",
                // not translated: the names of Options' tabs and groups, found by their English
                "Canvas and cursor",
                // not translated: the names of Options' tabs and groups, found by their English
                "Units and rounding",
                // not translated: the names of Options' tabs and groups, found by their English
                "Text and fonts",
                // not translated: the names of Options' tabs and groups, found by their English
                "Folder preference",
                "Security",
                "Shortcuts",
                // not translated: the names of Options' tabs and groups, found by their English
                "Save and export",
            };
            category = null;

            if (string.Equals(dialogName, "options", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!dialogName.StartsWith("settings:", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            category = categories.FirstOrDefault(c =>
                string.Equals(c, dialogName.Substring("settings:".Length), StringComparison.OrdinalIgnoreCase)
            );
            return category != null;
        }

        /// <summary>
        /// The block dialogs (C13), after the lines of --run: <c>block</c> (Block Definition, the objects selected given and the
        /// name GRID_BUBBLE), <c>insert</c> (the Blocks palette), <c>wblock</c> (Write Block), <c>attdef</c> (Attribute
        /// Definition, the attribute GRID), <c>eattedit[:Tab]</c> (the Enhanced Attribute Editor of the first INSERT with
        /// attributes, on a tab), <c>bedit[:Name]</c> (Edit Block Definition on a block, the first by default),
        /// <c>bsaveas[:Name]</c> (the same window titled Save Block As), <c>bvstate</c> (the Visibility States dialog over the Block Editor
        /// the lines opened), <c>battorder</c> (the Attribute Order dialog
        /// over it), <c>blookuptable:x,y</c> (the Property Lookup Table of the lookup action picked at the point),
        /// <c>baddproperties:x,y</c> (its Add Parameter Properties), <c>bcycleorder</c> (Insertion Cycling Order),
        /// <c>bauthorpalette</c> (the Block Authoring Palettes) and <c>bclose[:Name]</c> (BCLOSE's question about the
        /// block open, else the name given).
        /// </summary>
        private static bool BlockDialog(
            MainViewModel model,
            string dialogName,
            ref string run,
            out Window window,
            out FrameworkElement root
        )
        {
            window = null;
            root = null;
            string[] parts = (dialogName ?? string.Empty).Split(':');
            string kind = parts[0].ToLowerInvariant();

            if (
                kind != "block"
                && kind != "insert"
                && kind != "wblock"
                && kind != "attdef"
                && kind != "field"
                && kind != "eattedit"
                && kind != "bedit"
                && kind != "bsaveas"
                && kind != "bclose"
                && kind != "bvstate"
                && kind != "battorder"
                && kind != "blookuptable"
                && kind != "baddproperties"
                && kind != "bcycleorder"
                && kind != "bauthorpalette"
            )
            {
                return false;
            }

            foreach (string line in run == null ? Array.Empty<string>() : run.Split(';'))
            {
                model.Execute(line);
            }

            run = null;
            CadDocument document = model.Document;
            var selected = new List<string>(document.Selection.Handles);

            switch (kind)
            {
                case "block":
                    var block = new BlockDefinitionWindow(
                        new BlockDefinitionViewModel(
                            new CadBlockDefinitionRequest(document)
                            {
                                Objects = selected,
                                BasePoint = new GeometryHelper.Geometry.GeoPoint3(1200, 800, 0),
                                // not translated: sample data of the screenshot tool
                                Description = "Grid bubble, 10 mm circle, letter as attribute GRID.",
                            }
                        )
                        {
                            Name = "GRID_BUBBLE",
                        }
                    );
                    (window, root) = (block, block.Body);
                    return true;
                case "insert":
                    var palette = new BlocksPaletteWindow(
                        new BlocksPaletteViewModel(new CadInsertRequest(document) { Repeat = true }, model.RecentBlocks)
                    );

                    if (palette.Model.Tiles.Count > 0)
                    {
                        palette.Model.Tiles[0].IsSelected = true;
                    }

                    // A shot is taken at once: the pictures are drawn here, not off the window's thread as the palette draws them.
                    foreach (BlockTileViewModel tile in palette.Model.Tiles)
                    {
                        _ = tile.Picture;
                    }

                    (window, root) = (palette, palette.Body);
                    return true;
                case "wblock":
                    var write = new WriteBlockWindow(
                        new WriteBlockViewModel(
                            new CadWriteBlockRequest(document)
                            {
                                // not translated: sample data of the screenshot tool
                                FileName = @"D:\Plans\Workshop A\blocks\new block.dxf",
                            }
                        )
                    );
                    (window, root) = (write, write.Body);
                    return true;
                case "attdef":
                    var attdef = new AttributeDefinitionWindow(
                        new AttributeDefinitionViewModel(
                            new CadAttributeDefinitionRequest(document, null, 3.5)
                            {
                                Tag = "GRID",
                                // not translated: sample data of the screenshot tool
                                Prompt = "Grid letter",
                                Default = "A",
                                Justification = DxfAttachmentPoint.MiddleCenter,
                            }
                        )
                    );
                    (window, root) = (attdef, attdef.Body);
                    return true;
                case "field":
                    // The Field dialog on Date, or on the field named after the colon (field:Author).
                    var fieldRequest = new CadFieldRequest(new CadFieldContext(document));

                    if (parts.Length > 1)
                    {
                        CadFieldName named = CadFieldRequest
                            .NamesOf("All")
                            .FirstOrDefault(n => string.Equals(n.Name, parts[1], StringComparison.OrdinalIgnoreCase));

                        if (named != null)
                        {
                            fieldRequest.Choose(named);
                        }
                    }

                    var fieldWindow = new FieldWindow(new FieldDialogViewModel(fieldRequest));
                    (window, root) = (fieldWindow, fieldWindow.Body);
                    return true;
                case "bedit":
                case "bsaveas":
                    // Edit Block Definition on the block named after the colon, else the first of the drawing's; Save Block As empty.
                    string offered =
                        parts.Length > 1
                            ? parts[1]
                            : CadBlocks.Named(document.Database).Select(b => b.Name).FirstOrDefault()
                                ?? CadBlockEditor.CurrentDrawing;
                    var edit = new BlockEditWindow(
                        new BlockEditViewModel(
                            kind == "bedit"
                                ? new CadBlockEditRequest(
                                    document,
                                    CadTexts.Get("ui.app-host.title.edit-block-definition"),
                                    offered
                                )
                                : new CadBlockEditRequest(
                                    document,
                                    CadTexts.Get("ui.app-host.title.save-block-as"),
                                    parts.Length > 1 ? parts[1] : string.Empty
                                )
                        )
                    );
                    (window, root) = (edit, edit.Body);
                    return true;
                case "bvstate":
                    // The Visibility States dialog over the Block Editor the --run lines opened (-BEDIT;NAME;BPARAMETER;Visibility;...).
                    var states = new VisibilityStatesWindow(new VisibilityStatesViewModel(document));
                    (window, root) = (states, states.Body);
                    return true;
                case "battorder":
                    // The Attribute Order dialog over the Block Editor the --run lines opened.
                    Window ordering = null;
                    FrameworkElement ordered = null;
                    model.ShowAttributeOrder = shown =>
                    {
                        var dialog = new AttributeOrderWindow(shown);
                        (ordering, ordered) = (dialog, dialog.Body);
                    };
                    model.Execute("BATTORDER");
                    (window, root) = (ordering, ordered);
                    return ordering != null;
                case "blookuptable":
                case "baddproperties":
                    // Over the Block Editor the --run lines opened, on the lookup action at the point after the colon.
                    Window tabled = null;
                    FrameworkElement table = null;
                    model.ShowLookupTable = shown =>
                    {
                        if (kind == "blookuptable")
                        {
                            shown.Audit(out _, out _);
                            var dialog = new LookupTableWindow(shown);
                            (tabled, table) = (dialog, dialog.Body);
                        }
                        else
                        {
                            var dialog = new AddPropertiesWindow(shown);
                            (tabled, table) = (dialog, dialog.Body);
                        }
                    };
                    model.Execute("BLOOKUPTABLE");
                    model.Execute(parts.Length > 1 ? parts[1] : "0,0");
                    (window, root) = (tabled, table);
                    return tabled != null;
                case "bcycleorder":
                    Window cycling = null;
                    FrameworkElement cycled = null;
                    model.ShowCycleOrder = shown =>
                    {
                        var dialog = new CycleOrderWindow(shown);
                        (cycling, cycled) = (dialog, dialog.Body);
                    };
                    model.Execute("BCYCLEORDER");
                    (window, root) = (cycling, cycled);
                    return cycling != null;
                case "bauthorpalette":
                    // The Block Authoring Palettes, on the Parameters tab.
                    var authoring = new AuthoringPaletteWindow(new AuthoringPaletteViewModel(model));
                    (window, root) = (authoring, authoring.Body);
                    return true;
                case "bclose":
                    var close = new BlockCloseWindow(
                        document.BlockEditor?.Name ?? (parts.Length > 1 ? parts[1] : "DOOR_900")
                    );
                    (window, root) = (close, close.Body);
                    return true;
                default:
                    string insert = document
                        .ModelSpace.Block.OfType<DxfBlockReference>()
                        .Where(r => r.AttributeCollection.Count > 0)
                        .Select(r => r.Handle)
                        .FirstOrDefault();
                    CadAttributeEditRequest request =
                        insert == null ? null : CadAttributeEditRequest.Of(document, insert);

                    if (request == null)
                    {
                        Console.Error.WriteLine(
                            "--dialog eattedit: the drawing has no INSERT with attributes (--run \"-INSERT;...\")."
                        );
                        return false;
                    }

                    var editor = new AttributeEditorWindow(new AttributeEditorViewModel(request));
                    editor.ShowTab(parts.Length > 1 ? parts[1] : "Attribute");
                    (window, root) = (editor, editor.Body);
                    return true;
            }
        }

        /// <summary>
        /// The managers, after the lines of --run, each over the request its command hands the window: <c>battman</c> (the
        /// Block Attribute Manager on the first block with attributes), <c>battman-edit[:Tab]</c> (its Edit Attribute on the
        /// first row, on a tab), <c>battman-settings</c>; <c>attdia</c> (Edit Attributes of an INSERT of that block, ATTDIA
        /// set to 1); <c>purge</c> and <c>purge-nonpurgeable</c> (Purge in each mode, the current layer chosen in the second);
        /// <c>classicgroup</c> (Object Grouping, the first group chosen) and <c>group-order</c> (its Order Group); <c>layerstate</c>
        /// (the Layer States Manager, the first state chosen); <c>view</c> (the View Manager, the first named view chosen) and
        /// <c>newview</c> (its New View); <c>units</c> (Drawing Units) and <c>units-direction</c> (its Direction Control);
        /// <c>xref</c> and <c>xref-tree</c> (the External References palette in its list or tree view, the last nested
        /// reference chosen); <c>scalelist</c> (Edit Drawing Scales, the first scale chosen); <c>qleader</c>,
        /// <c>qleader-line</c> and <c>qleader-attach</c> (Leader Settings on each tab); <c>selectarrow</c> (its Select Custom
        /// Arrow Block); <c>tolerance</c>, <c>tolerance-filled</c> and <c>tolerance-full</c> (Geometric Tolerance empty, with
        /// the first row of board GeomToleranceFilled, and with both rows, the zone and the identifier of GeomToleranceFull),
        /// <c>gdtsymbol</c> and <c>gdtmaterial</c> (its Symbol and Material Condition, M chosen); <c>inputsearch</c> (Input
        /// Search Options).
        /// </summary>
        private static bool ManagerDialog(
            MainViewModel model,
            string dialogName,
            ref string run,
            out Window window,
            out FrameworkElement root
        )
        {
            window = null;
            root = null;
            string[] parts = (dialogName ?? string.Empty).Split(':');
            string kind = parts[0].ToLowerInvariant();

            if (
                kind != "battman"
                && kind != "battman-edit"
                && kind != "battman-settings"
                && kind != "attdia"
                && kind != "purge"
                && kind != "purge-nonpurgeable"
                && kind != "classicgroup"
                && kind != "group-order"
                && kind != "layerstate"
                && kind != "scalelist"
                && kind != "qleader"
                && kind != "qleader-line"
                && kind != "qleader-attach"
                && kind != "selectarrow"
                && kind != "tolerance"
                && kind != "tolerance-filled"
                && kind != "tolerance-full"
                && kind != "gdtsymbol"
                && kind != "gdtmaterial"
                && kind != "inputsearch"
                && kind != "view"
                && kind != "newview"
                && kind != "units"
                && kind != "units-direction"
                && kind != "xref"
                && kind != "xref-tree"
            )
            {
                return false;
            }

            foreach (string line in run == null ? Array.Empty<string>() : run.Split(';'))
            {
                model.Execute(line);
            }

            run = null;
            CadDocument document = model.Document;
            object shown = null;

            switch (kind)
            {
                case "battman":
                case "battman-edit":
                case "battman-settings":
                    model.ShowBlockAttributeManager = dialog =>
                    {
                        shown = dialog;
                        return true;
                    };
                    model.Execute("BATTMAN");
                    model.ShowBlockAttributeManager = null;

                    if (!(shown is BlockAttributeManagerViewModel manager))
                    {
                        Console.Error.WriteLine("--dialog " + kind + ": the drawing has no block with attributes.");
                        return false;
                    }

                    if (kind == "battman")
                    {
                        var list = new BlockAttributeManagerWindow(manager);
                        (window, root) = (list, list.Body);
                    }
                    else if (kind == "battman-edit")
                    {
                        var edit = new EditAttributeWindow(
                            new EditAttributeViewModel(document, manager.Block, manager.Request.Rows[0])
                        );
                        edit.ShowTab(parts.Length > 1 ? parts[1] : "Attribute");
                        (window, root) = (edit, edit.Body);
                    }
                    else
                    {
                        var settings = new AttributeManagerSettingsWindow(
                            new AttributeManagerSettingsViewModel(manager.Request.Settings)
                        );
                        (window, root) = (settings, settings.Body);
                    }

                    return true;
                case "attdia":
                    string block = CadBlocks
                        .Named(document.Database)
                        .Where(b => b.OfType<DxfAttributeDefinition>().Any(d => !d.Constant))
                        .Select(b => b.Name)
                        .FirstOrDefault();

                    if (block == null)
                    {
                        Console.Error.WriteLine("--dialog attdia: the drawing has no block with attributes.");
                        return false;
                    }

                    model.ShowEditAttributes = dialog =>
                    {
                        shown = dialog;
                        return true;
                    };

                    foreach (
                        string line in new[]
                        {
                            "ATTDIA",
                            "1",
                            "-INSERT",
                            block,
                            "0,0",
                            string.Empty,
                            string.Empty,
                            string.Empty,
                        }
                    )
                    {
                        model.Execute(line);
                    }

                    model.ShowEditAttributes = null;
                    var values = new EditAttributesWindow((EditAttributesViewModel)shown);
                    (window, root) = (values, values.Body);
                    return true;
                case "purge":
                case "purge-nonpurgeable":
                    model.ShowPurge = dialog =>
                    {
                        shown = dialog;
                        return true;
                    };
                    model.Execute("PURGE");
                    model.ShowPurge = null;
                    var purge = (PurgeViewModel)shown;

                    if (kind == "purge-nonpurgeable")
                    {
                        purge.Mode = purge.Modes[1];
                        PurgeNodeViewModel layers = purge.Nodes.FirstOrDefault(n => n.Name == "Layers");

                        if (layers != null)
                        {
                            layers.IsExpanded = true;
                            purge.Selected = layers.Children.FirstOrDefault(n =>
                                string.Equals(n.Name, document.Database.Clayer, StringComparison.OrdinalIgnoreCase)
                            ) ?? layers.Children.FirstOrDefault();
                        }
                    }

                    var dialogWindow = new PurgeWindow(purge);
                    (window, root) = (dialogWindow, dialogWindow.Body);
                    return true;
                case "xref":
                case "xref-tree":
                    model.ShowExternalReferences = palette => shown = palette;
                    model.Execute("XREF");
                    model.ShowExternalReferences = null;
                    var references = (ExternalReferencesViewModel)shown;
                    references.IsTreeView = kind == "xref-tree";
                    references.Selected = references.Rows.LastOrDefault(r => r.IsNested) ?? references.Selected;
                    var referencesWindow = new ExternalReferencesWindow(references);
                    (window, root) = (referencesWindow, referencesWindow.Root);
                    return true;
                case "layerstate":
                    model.ShowLayerStates = dialog =>
                    {
                        shown = dialog;
                        return true;
                    };
                    model.Execute("LAYERSTATE");
                    model.ShowLayerStates = null;
                    var states = (LayerStatesViewModel)shown;
                    states.Selected = states.States.FirstOrDefault();
                    var statesWindow = new LayerStatesWindow(states);
                    (window, root) = (statesWindow, statesWindow.Body);
                    return true;
                case "scalelist":
                    model.ShowScaleList = dialog =>
                    {
                        shown = dialog;
                        return true;
                    };
                    model.Execute("SCALELISTEDIT");
                    model.ShowScaleList = null;
                    var scalesWindow = new ScaleListEditWindow((ScaleListEditViewModel)shown);
                    (window, root) = (scalesWindow, scalesWindow.Body);
                    return true;
                case "qleader":
                case "qleader-line":
                case "qleader-attach":
                    model.ShowLeaderSettings = dialog =>
                    {
                        shown = dialog;
                        return true;
                    };
                    model.StartCommand("QLEADER");
                    model.Execute("S");
                    model.Escape();
                    model.ShowLeaderSettings = null;
                    var leader = (LeaderSettingsViewModel)shown;
                    leader.Tab =
                        kind == "qleader-line" ? LeaderSettingsViewModel.LineTab
                        : kind == "qleader-attach" ? LeaderSettingsViewModel.AttachmentTab
                        : LeaderSettingsViewModel.AnnotationTab;
                    var leaderWindow = new LeaderSettingsWindow(leader);
                    (window, root) = (leaderWindow, leaderWindow.Body);
                    return true;
                case "selectarrow":
                    model.ShowLeaderSettings = dialog =>
                    {
                        shown = dialog;
                        return true;
                    };
                    model.StartCommand("QLEADER");
                    model.Execute("S");
                    model.Escape();
                    model.ShowLeaderSettings = null;
                    var asking = (LeaderSettingsViewModel)shown;
                    asking.Arrow = LeaderSettingsViewModel.UserArrowEntry;
                    var arrowWindow = new SelectArrowBlockWindow(asking);
                    (window, root) = (arrowWindow, arrowWindow.Body);
                    return true;
                case "tolerance":
                case "tolerance-filled":
                case "tolerance-full":
                    model.ShowGeometricTolerance = dialog =>
                    {
                        shown = dialog;
                        return true;
                    };
                    model.Execute("TOLERANCE");
                    model.ShowGeometricTolerance = null;
                    var tolerance = (GeometricToleranceViewModel)shown;

                    // Board GeomToleranceFilled: the position, diameter 0.1 at MMC, datums A, B, C; GeomToleranceFull adds a
                    // second row of flatness 0.05, a zone 5 high with its P and the identifier D.
                    if (kind != "tolerance")
                    {
                        ToleranceRowViewModel first = tolerance.Rows[0];
                        first.Symbol = 'j';
                        first.Tolerance1.Diameter = true;
                        first.Tolerance1.Value = "0.1";
                        first.Tolerance1.Material = CadMaterialCondition.Maximum;
                        first.Datums[0].Letter = "A";
                        first.Datums[1].Letter = "B";
                        first.Datums[2].Letter = "C";
                    }

                    if (kind == "tolerance-full")
                    {
                        tolerance.Rows[1].Symbol = 'c';
                        tolerance.Rows[1].Tolerance1.Value = "0.05";
                        tolerance.Height = "5";
                        tolerance.ProjectedZone = true;
                        tolerance.DatumIdentifier = "D";
                    }

                    var toleranceWindow = new GeometricToleranceWindow(tolerance);
                    (window, root) = (toleranceWindow, toleranceWindow.Body);
                    return true;
                case "gdtsymbol":
                    var symbolWindow = new GdtSymbolWindow(null);
                    (window, root) = (symbolWindow, symbolWindow.Body);
                    return true;
                case "gdtmaterial":
                    var materialWindow = new GdtMaterialWindow(CadMaterialCondition.Maximum);
                    (window, root) = (materialWindow, materialWindow.Body);
                    return true;
                case "inputsearch":
                    model.ShowInputSearchOptions = dialog =>
                    {
                        shown = dialog;
                        return false;
                    };
                    model.Execute("INPUTSEARCHOPTIONS");
                    model.ShowInputSearchOptions = null;
                    var searchWindow = new InputSearchOptionsWindow((InputSearchOptionsViewModel)shown);
                    (window, root) = (searchWindow, searchWindow.Body);
                    return true;
                case "view":
                case "newview":
                    model.ShowViewManager = dialog =>
                    {
                        shown = dialog;
                        return true;
                    };
                    model.Execute("VIEW");
                    model.ShowViewManager = null;
                    var views = (ViewManagerViewModel)shown;
                    views.Selected = views.Nodes.FirstOrDefault(n => n.IsNamed) ?? views.Selected;

                    if (kind == "view")
                    {
                        var viewsWindow = new ViewManagerWindow(views);
                        (window, root) = (viewsWindow, viewsWindow.Body);
                    }
                    else
                    {
                        var newView = new NewViewWindow(
                            // not translated: sample data of the screenshot tool
                            new NewViewViewModel(views.Request) { ViewName = "Stair core" }
                        );
                        (window, root) = (newView, newView.Body);
                    }

                    return true;
                case "units":
                case "units-direction":
                    model.ShowDrawingUnits = dialog =>
                    {
                        shown = dialog;
                        return true;
                    };
                    model.Execute("UNITS");
                    model.ShowDrawingUnits = null;
                    var units = (DrawingUnitsViewModel)shown;

                    if (kind == "units")
                    {
                        var unitsWindow = new DrawingUnitsWindow(units);
                        (window, root) = (unitsWindow, unitsWindow.Body);
                    }
                    else
                    {
                        var direction = new DirectionControlWindow(new DirectionControlViewModel(units.Request));
                        (window, root) = (direction, direction.Body);
                    }

                    return true;
                default:
                    model.ShowGroupManager = dialog =>
                    {
                        shown = dialog;
                        return true;
                    };
                    model.Execute("CLASSICGROUP");
                    model.ShowGroupManager = null;
                    var groups = (GroupManagerViewModel)shown;
                    groups.Selected = groups.Groups.FirstOrDefault();

                    if (kind == "classicgroup")
                    {
                        var grouping = new GroupManagerWindow(groups);
                        (window, root) = (grouping, grouping.Body);
                    }
                    else
                    {
                        var order = new OrderGroupWindow(new OrderGroupViewModel(groups.Request));
                        (window, root) = (order, order.Body);
                    }

                    return true;
            }
        }

        /// <summary>
        /// The style dialogs (C10), after the lines of --run: <c>style</c> or <c>textstyle</c> (Text Style), <c>style-new</c> (its
        /// name asked), <c>dimstyle</c> (the Manager), <c>dimstyle-new</c> (Create New Dimension Style), <c>dimstyle-modify[:Tab]</c>
        /// (or <c>dimstyle-edit[:Tab]</c>) and
        /// <c>dimstyle-override[:Tab]</c> of the style selected or current, <c>dimstyle-compare[:Other]</c>; <c>mleaderstyle</c>
        /// (the Multileader Style Manager) and <c>mleaderstyle-modify[:Tab]</c> of the current style; <c>matchprop</c>, the
        /// Property Settings dialog of the first object selected, else the first of the space shown.
        /// </summary>
        private static bool StyleDialog(
            MainViewModel model,
            string dialogName,
            ref string run,
            out Window window,
            out FrameworkElement root
        )
        {
            window = null;
            root = null;
            string[] parts = (dialogName ?? string.Empty).Split(':');
            string kind = parts[0].ToLowerInvariant();
            kind =
                kind == "textstyle" ? "style"
                : kind == "dimstyle-edit" ? "dimstyle-modify"
                : kind;

            if (
                kind != "style"
                && kind != "style-new"
                && !kind.StartsWith("dimstyle", StringComparison.Ordinal)
                && kind != "mleaderstyle"
                && kind != "mleaderstyle-modify"
                && kind != "matchprop"
            )
            {
                return false;
            }

            foreach (string line in run == null ? Array.Empty<string>() : run.Split(';'))
            {
                model.Execute(line);
            }

            run = null;

            switch (kind)
            {
                case "mleaderstyle":
                case "mleaderstyle-modify":
                    MLeaderStyleManagerViewModel styles = model.CreateMLeaderStyleManager();

                    if (kind == "mleaderstyle")
                    {
                        var list = new MLeaderStyleManagerWindow(styles);
                        (window, root) = (list, list.Body);
                        return true;
                    }

                    MLeaderStyleEditViewModel modify = styles.CreateModify();

                    if (parts.Length > 1)
                    {
                        modify.Tab = modify.Tabs.FirstOrDefault(t =>
                            string.Equals(t, parts[1], StringComparison.OrdinalIgnoreCase)
                        ) ?? modify.Tab;
                    }

                    var change = new MLeaderStyleEditWindow(modify);
                    (window, root) = (change, change.Body);
                    return true;
                case "matchprop":
                    // The source is the first object selected (--select), else the first of the space shown.
                    string source = model.Document.Selection.Handles.FirstOrDefault()
                        ?? model.Document.CurrentSpace.Block.Cast<DxfEntity>().FirstOrDefault()?.Handle;
                    var settings = new MatchPropSettingsWindow(
                        new MatchPropSettingsViewModel(CadMatchProperties.All, model.Document, source)
                    );
                    (window, root) = (settings, settings.Body);
                    return true;
            }

            DimStyleManagerViewModel manager = model.CreateDimStyleManager();

            switch (kind)
            {
                case "style":
                    var text = new TextStyleWindow(model.CreateTextStyle());
                    (window, root) = (text, text.Body);
                    return true;
                case "style-new":
                    var name = new StyleNameWindow(
                        new StyleNameViewModel(CadTexts.Get("ui.app-host.title.new-text-style"), "style1", null)
                    );
                    (window, root) = (name, name.Body);
                    return true;
                case "dimstyle":
                    var dialog = new DimStyleManagerWindow(manager);
                    (window, root) = (dialog, dialog.Body);
                    return true;
                case "dimstyle-new":
                    string start = manager.SelectedStyle?.Name;
                    var ask = new StyleNameWindow(
                        new StyleNameViewModel(
                            CadTexts.Get("ui.app-host.title.create-new-dimension-style"),
                            // not translated: sample data of the screenshot tool
                            "Copy of " + start,
                            null,
                            manager.Styles.Select(s => s.Name).ToList(),
                            start
                        )
                    );
                    (window, root) = (ask, ask.Body);
                    return true;
                case "dimstyle-modify":
                case "dimstyle-override":
                    DimStyleEditViewModel editor =
                        kind == "dimstyle-modify" ? manager.CreateModify() : manager.CreateOverride();

                    if (parts.Length > 1)
                    {
                        editor.Tab = editor.Tabs.FirstOrDefault(t =>
                            string.Equals(t, parts[1], StringComparison.OrdinalIgnoreCase)
                        ) ?? editor.Tab;
                    }

                    var edit = new DimStyleEditWindow(editor);
                    (window, root) = (edit, edit.Body);
                    return true;
                case "dimstyle-compare":
                    DimStyleCompareViewModel compare = manager.CreateCompare();

                    if (parts.Length > 1)
                    {
                        compare.Second = parts[1];
                    }

                    var against = new DimStyleCompareWindow(compare);
                    (window, root) = (against, against.Body);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>The height a view sized to its content takes at a width, its bindings to its data context let run first.</summary>
        private static int BoundHeight(FrameworkElement root, int width)
        {
            root.Measure(new Size(width, double.PositiveInfinity));
            Dispatcher.CurrentDispatcher.Invoke(new Action(() => { }), DispatcherPriority.Background);
            return MeasuredHeight(root, width);
        }

        /// <summary>
        /// Takes the content out of the window it was made in, to be laid out and drawn alone, and gives it the window's resources:
        /// the styles a window sets for a kind of control (the dark scroll bar of the theme, a row's look) reach nothing of a
        /// content that has no window above it, so a picture drawn from it showed the controls of the system in their place.
        /// </summary>
        /// <param name="window">The window.</param>
        /// <param name="root">Its content.</param>
        internal static void TakeOut(Window window, FrameworkElement root)
        {
            window.Content = null;
            root.Resources.MergedDictionaries.Add(window.Resources);
        }

        /// <summary>The height a dialog sized to its content takes at a width.</summary>
        private static int MeasuredHeight(FrameworkElement root, int width)
        {
            root.Measure(new Size(width, double.PositiveInfinity));
            return (int)Math.Ceiling(root.DesiredSize.Height);
        }

        /// <summary>
        /// Lays the content out at a size and draws the canvas at once, as no frame will come to draw it. A screenshot's canvas
        /// draws its drawing with one band, as <c>CadRender</c> does, so that the two pictures are the same byte for byte.
        /// </summary>
        private static void Layout(FrameworkElement root, int width, int height)
        {
            if (root is CadWorkspace single)
            {
                single.DrawingCanvas.SceneBands = 1;
            }

            root.Width = width;
            root.Height = height;
            root.Measure(new Size(width, height));
            root.Arrange(new Rect(0, 0, width, height));
            root.UpdateLayout();

            if (root is CadWorkspace workspace)
            {
                workspace.DrawingCanvas.RenderNow();
                root.UpdateLayout();
            }
        }

        /// <summary>
        /// Keeps DYN, OSNAP and <see cref="MainViewModel.SettingsChanged"/> (including <see cref="MainViewModel.SaveCommandUse"/>)
        /// persisted to <see cref="MainViewModel.SettingsPath"/> by read-modify-writing only the changed keys under a file lock.
        /// </summary>
        internal static void AttachSettingsPersistence(MainViewModel model)
        {
            // DYN switched (F12, the status bar, DYN typed) is kept in the settings file at once, as AutoCAD keeps DYNMODE.
            // not translated: written into a log
            model.DynamicInput.PropertyChanged += (s, e) => model.SaveSettings("DYN was switched");

            // The object snaps ticked in the OSNAP menu or Drafting Settings are kept too, as AutoCAD keeps OSMODE.
            model.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.SnapModes))
                {
                    // not translated: written into a log
                    model.SaveSettings("the object snaps changed");
                }
            };

            // PICKBOX, APERTURE, POLARANG, LWDISPLAY, SaveCommandUse and the increment of Drafting Settings, too.
            // not translated: written into a log
            model.SettingsChanged += (s, e) => model.SaveSettings("a setting changed");
        }
    }
}
