using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls.Primitives;
using OpenCAD2D.Remote;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonWave4Harness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// MCPCONFIG and the Copy MCP Config button of Manage, Applications: the settings an AI client needs, with the path of
    /// OpenCAD2D.Mcp.exe beside the exe and the argument --attach, put on the clipboard the window gives (here a list, never the
    /// real clipboard), with or without a drawing open; the refusal where the server is not beside the exe. The folder of the exe
    /// is a folder of the test's own holding an empty stand-in.
    /// </summary>
    public sealed class McpConfigTests : IDisposable
    {
        private const string Done = "MCP config copied: paste it into your MCP client's settings (mcpServers).";
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private string AppWithServer()
        {
            string app = Path.Combine(_folder.FullPath, "app");
            Directory.CreateDirectory(app);
            File.WriteAllText(Path.Combine(app, "OpenCAD2D.Mcp.exe"), string.Empty);
            return app;
        }

        private static MainViewModel ModelOver(string app, List<string> clipboard) =>
            new MainViewModel { AppFolder = app, WriteClipboardText = clipboard.Add };

        [Fact]
        public void McpConfig_WithNoDrawingOpen_CopiesTheSettingsOfTheServerBesideTheExe()
        {
            string app = AppWithServer();
            var clipboard = new List<string>();
            MainViewModel model = ModelOver(app, clipboard);

            model.Execute("MCPCONFIG");

            string text = Assert.Single(clipboard);
            var root = (JsonObject)RemoteJson.Parse(text);
            JsonObject server = root.GetObject("mcpServers").GetObject("opencad2d");
            string command = server.GetString("command");
            Assert.EndsWith("OpenCAD2D.Mcp.exe", command);
            Assert.Equal(Path.GetFullPath(app), Path.GetDirectoryName(command));
            Assert.Equal(new object[] { "--attach" }, server.GetArray("args").ToArray());
            Assert.Equal(new[] { "Command: MCPCONFIG", Done }, model.History.ToArray());
        }

        [Fact]
        public void McpConfig_IsWrittenIndentedWithTheBackslashesOfThePathDoubled()
        {
            string app = AppWithServer();
            var clipboard = new List<string>();

            ModelOver(app, clipboard).Execute("MCPCONFIG");

            string path = Path.Combine(Path.GetFullPath(app), "OpenCAD2D.Mcp.exe").Replace("\\", "\\\\");
            Assert.Equal(
                "{\n"
                    + "  \"mcpServers\": {\n"
                    + "    \"opencad2d\": {\n"
                    + "      \"command\": \""
                    + path
                    + "\",\n"
                    + "      \"args\": [\"--attach\"]\n"
                    + "    }\n"
                    + "  }\n"
                    + "}",
                Assert.Single(clipboard)
            );
        }

        [Fact]
        public void McpConfig_WithoutTheServerBesideTheExe_SaysSoAndCopiesNothing()
        {
            string empty = Path.Combine(_folder.FullPath, "empty");
            Directory.CreateDirectory(empty);
            var clipboard = new List<string>();
            MainViewModel model = ModelOver(empty, clipboard);

            model.Execute("MCPCONFIG");

            Assert.Empty(clipboard);
            Assert.Equal("Command: MCPCONFIG", model.History[0]);
            Assert.Equal(2, model.History.Count);
            Assert.Contains("OpenCAD2D.Mcp.exe is not beside OpenCAD2D.exe", model.History[1]);
            Assert.Contains("nothing was copied", model.History[1]);
            Assert.DoesNotContain(Done, model.History);
        }

        [Fact]
        public void McpConfig_WithADrawingOpen_IsTheSameCommandOfTheRegistry()
        {
            string app = AppWithServer();
            var clipboard = new List<string>();
            MainViewModel model = ModelOver(app, clipboard);
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));

            model.StartCommand("MCPCONFIG");

            Assert.NotNull(model.Session.Registry.Find("MCPCONFIG"));
            Assert.Single(clipboard);
            Assert.Contains("Command: MCPCONFIG", model.History);
            Assert.Equal(Done, model.History.Last());
            Assert.False(model.IsCommandRunning);
        }

        [Fact]
        public void McpConfig_WhereTheWindowHasNoClipboard_SaysSo()
        {
            var model = new MainViewModel { AppFolder = AppWithServer(), WriteClipboardText = null };

            model.Execute("MCPCONFIG");

            Assert.DoesNotContain(Done, model.History);
            Assert.Contains("needs the clipboard", model.History.Last());
        }

        [Fact]
        public void CopyMcpConfigIsTheLastButtonOfApplications_AfterRunScript_RunningMcpConfig()
        {
            string app = AppWithServer();
            var clipboard = new List<string>();

            OnTab(
                m => m.ManageTab,
                3000,
                (model, workspace, strip) =>
                {
                    model.AppFolder = app;
                    model.WriteClipboardText = clipboard.Add;
                    RibbonPanel panel = Panel(strip, "Applications");
                    List<FrameworkElement> controls = BodyControls(panel);

                    Assert.Equal("Run Script", NameOf(controls[5]));
                    Assert.Equal("SCRIPT", CommandWord(controls[5]));
                    FrameworkElement copy = controls[6];
                    Assert.Equal(7, controls.Count);
                    Assert.Equal("Copy MCP Config", NameOf(copy));
                    Assert.Equal("MCPCONFIG", CommandWord(copy));
                    Assert.Same(model.StartCommandCommand, ((ButtonBase)copy).Command);
                    Assert.Equal(72, copy.ActualHeight, 0.5);
                    Assert.True(HasText(copy));
                    Assert.True(Left(copy, panel.Body) > Left(controls[5], panel.Body), "It stands after Run Script.");
                    Assert.Equal(
                        "Copy MCP Config (MCPCONFIG): copies the settings an AI client needs to drive this OpenCAD2D",
                        copy.ToolTip
                    );

                    Click((ButtonBase)copy);

                    Assert.Single(clipboard);
                    Assert.Contains("Command: MCPCONFIG", model.History);
                    Assert.Equal(Done, model.History.Last());
                }
            );
        }

        [Fact]
        public void CopyMcpConfigIsEnabledWithNoDrawingOpen_WhereTheOtherApplicationsButtonsAreNot()
        {
            string app = AppWithServer();
            var clipboard = new List<string>();

            OnTab(
                m => m.ManageTab,
                3000,
                (model, workspace, strip) =>
                {
                    model.AppFolder = app;
                    model.WriteClipboardText = clipboard.Add;
                    Assert.True(model.CloseDocument());
                    Pump(workspace);
                    Assert.False(model.HasDocument);
                    List<FrameworkElement> controls = BodyControls(Panel(strip, "Applications"));
                    FrameworkElement runScript = Assert.Single(controls, c => NameOf(c) == "Run Script");
                    FrameworkElement copy = Assert.Single(controls, c => NameOf(c) == "Copy MCP Config");

                    Assert.False(runScript.IsEnabled);
                    Assert.True(copy.IsEnabled);

                    Click((ButtonBase)copy);

                    Assert.Single(clipboard);
                    Assert.Equal(Done, model.History.Last());
                }
            );
        }
    }
}
