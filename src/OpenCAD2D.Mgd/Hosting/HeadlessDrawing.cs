using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Plugins;

namespace OpenCAD2D.Hosting
{
    /// <summary>
    /// A drawing with its command line and no window, in which a tool's own tests run its commands. AutoCAD has no such
    /// class: it is the one thing of this library that a tool's tests use and the tool itself never does. What a tool
    /// keeps through <c>Application.UserConfigurationManager</c> goes to a folder of the test run under the temporary
    /// folder, not to the user's settings. As in AutoCAD a tool is one for the program: two drawings that loaded it share
    /// its static fields and its handlers, and its <c>Terminate</c> runs once the last of them is let go. The library is
    /// not safe for two threads at once, so a test project of a tool runs its tests one after another:
    /// <c>[assembly: CollectionBehavior(DisableTestParallelization = true)]</c> in xUnit. A window the tool shows through
    /// <c>Application</c> is refused with words; one it shows by itself (<c>MessageBox.Show</c>) is shown.
    /// </summary>
    /// <example>
    /// A test that runs the command LINEIT of a tool and answers its two points:
    /// <code>
    /// using var drawing = new HeadlessDrawing();
    /// drawing.Load(typeof(MyTool.Commands).Assembly);
    /// string said = drawing.Run("LINEIT", "0,0", "30,40");
    /// Assert.False(drawing.IsRunning, said);
    /// </code>
    /// </example>
    public sealed class HeadlessDrawing : IDisposable
    {
        private readonly CadCommandSession _session;
        private readonly List<(Assembly Assembly, CadPlugin Plugin)> _tools = new List<(Assembly, CadPlugin)>();
        private bool _disposed;

        // How many drawings hold each tool, and those of a tool that wait to end with the last of them.
        private static readonly Dictionary<Assembly, int> Held = new Dictionary<Assembly, int>();
        private static readonly List<(Assembly Assembly, CadPlugin Plugin)> Waiting = new List<(Assembly, CadPlugin)>();

        /// <summary>Makes a new metric drawing, with nothing in model space.</summary>
        public HeadlessDrawing()
            : this(CadDocument.From(new GeometryHelper.Dxf.DxfDatabase("AC1032"), "Drawing1.dwg")) { }

        /// <summary>Opens a DWG or DXF file, as the app does.</summary>
        /// <param name="file">The path of the drawing.</param>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="System.IO.IOException">Thrown when the file cannot be read.</exception>
        public HeadlessDrawing(string file)
            : this(CadDocument.Open(file ?? throw new ArgumentNullException(nameof(file)))) { }

        private HeadlessDrawing(CadDocument drawing)
        {
            MgdHost.Register();
            ToolSettings.Folder ??= System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "OpenCAD2D-tool-tests",
                Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
            _session = new CadCommandSession(drawing, CadCommandRegistry.CreateDefault());
        }

        /// <summary>Gets the drawing, the same object a command of a tool gets as <c>MdiActiveDocument</c>.</summary>
        public Document Document => ApplicationServices.Core.Application.DocumentManager.Of(_session);

        /// <summary>Gets the drawing's database, to look at what a command made or to make what it needs.</summary>
        public Database Database => Document.Database;

        /// <summary>Gets whether a command still waits for an answer.</summary>
        public bool IsRunning => _session.IsRunning;

        /// <summary>
        /// Loads a tool as NETLOAD does: its <c>[CommandMethod]</c> and <c>[LispFunction]</c> methods, and the
        /// <c>Initialize</c> of its <c>IExtensionApplication</c>. Nothing is asked about trust.
        /// </summary>
        /// <param name="tool">The tool's assembly, as <c>typeof(Commands).Assembly</c>.</param>
        /// <returns>What was written on the command line meanwhile and what was left out, a line each.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the assembly is null.</exception>
        /// <exception cref="InvalidOperationException">Thrown when the assembly has no command and no application.</exception>
        /// <exception cref="ObjectDisposedException">Thrown when the drawing was let go.</exception>
        public string Load(Assembly tool)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (tool == null)
            {
                throw new ArgumentNullException(nameof(tool));
            }

            int from = _session.History.Count;
            CadCommandSession was = CadCodeHost.Loading;
            CadCodeHost.Loading = _session;

            try
            {
                CadPlugin plugin = CadPlugin.FromAssemblies(tool.GetName().Name, new[] { tool });
                IReadOnlyList<string> refused = plugin.AddTo(_session.Registry);
                _tools.Add((tool, plugin));

                lock (Held)
                {
                    Held[tool] = Held.GetValueOrDefault(tool) + 1;
                }

                return string.Join("\n", _session.History.Skip(from).Concat(plugin.Problems).Concat(refused));
            }
            catch (CadPluginException exception)
            {
                throw new InvalidOperationException(exception.Message, exception);
            }
            finally
            {
                CadCodeHost.Loading = was;
            }
        }

        /// <summary>
        /// Types each line at the command line: a command's name, then its answers. An empty line is Enter, and
        /// <c>"\u001b"</c> is Esc.
        /// </summary>
        /// <param name="lines">The lines.</param>
        /// <returns>
        /// What the command line wrote from the first line on, and last, where a command still waits, what it asks.
        /// </returns>
        /// <exception cref="ObjectDisposedException">Thrown when the drawing was let go.</exception>
        public string Run(params string[] lines)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            int from = _session.History.Count;

            // As the app: what a handler of the tool asks for between commands is this drawing, the one shown.
            Func<CadCommandSession> shown = CadCodeHost.ActiveSession;
            CadCodeHost.ActiveSession = () => _session;

            try
            {
                foreach (string line in lines ?? Array.Empty<string>())
                {
                    if (line == "\u001b")
                    {
                        _session.Escape();
                    }
                    else if (string.IsNullOrEmpty(line))
                    {
                        _session.Enter();
                    }
                    else
                    {
                        _session.Feed(line);
                    }
                }
            }
            finally
            {
                CadCodeHost.ActiveSession = shown;
            }

            IEnumerable<string> said = _session.History.Skip(from);

            if (_session.IsRunning && _session.Prompt?.Text is { Length: > 0 } asked)
            {
                said = said.Append(asked);
            }

            return string.Join("\n", said);
        }

        /// <summary>Ends a command that still waits, ends the tools as the app's close does, and lets the drawing go.</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            // As the app's close of a drawing: a command that asks again when told Cancel is ended too.
            _session.EndCommands(CadEndReason.DrawingClosed);
            var ended = new List<CadPlugin>();

            lock (Held)
            {
                foreach ((Assembly assembly, CadPlugin plugin) in _tools)
                {
                    Waiting.Add((assembly, plugin));

                    if (--Held[assembly] == 0)
                    {
                        Held.Remove(assembly);
                        ended.AddRange(Waiting.Where(w => w.Assembly == assembly).Select(w => w.Plugin));
                        Waiting.RemoveAll(w => w.Assembly == assembly);
                    }
                }
            }

            foreach (CadPlugin tool in ended)
            {
                tool.Terminate();
            }

            _tools.Clear();
            // What a test set outside its commands would stay for the tests that follow.
            HostApplicationServices.WorkingDatabase = null;
            CadCodeHost.DocumentClosed?.Invoke(_session.Document);
        }
    }
}
