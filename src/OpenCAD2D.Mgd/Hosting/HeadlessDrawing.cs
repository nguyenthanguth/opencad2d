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
    /// folder, not to the user's settings.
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
        private readonly List<CadPlugin> _tools = new List<CadPlugin>();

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
        public string Load(Assembly tool)
        {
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
                _tools.Add(plugin);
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
        /// <returns>What the command line wrote from the first line on.</returns>
        public string Run(params string[] lines)
        {
            int from = _session.History.Count;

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

            return string.Join("\n", _session.History.Skip(from));
        }

        /// <summary>Ends a command that still waits, ends the tools as the app's close does, and lets the drawing go.</summary>
        public void Dispose()
        {
            if (_session.IsRunning)
            {
                _session.Escape();
            }

            foreach (CadPlugin tool in _tools)
            {
                tool.Terminate();
            }

            _tools.Clear();
            // A working database a tool set would stay for the drawings of the tests that follow.
            HostApplicationServices.WorkingDatabase = null;
            CadCodeHost.DocumentClosed?.Invoke(_session.Document);
        }
    }
}
