using System;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Plugins;
using OpenCAD2D.Remote;
using OpenCAD2D.Remote.UnitTest;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// A tool's command called from outside (M19): by the Remote server, which the MCP server and the Python package drive
    /// the app through as well.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class CalledFromOutsideTests : IDisposable
    {
        private readonly BuiltTool _tools = new BuiltTool();

        public void Dispose() => _tools.Dispose();

        private const string Source = """
            using System;
            using OpenCAD2D.Runtime;
            using Application = OpenCAD2D.ApplicationServices.Core.Application;

            public class Outside
            {
                private static OpenCAD2D.EditorInput.Editor Ed => Application.DocumentManager.MdiActiveDocument.Editor;

                [CommandMethod("OUTASK")]
                public void Ask() => Ed.WriteMessage("\ngot " + Ed.GetString("\nName: ").StringResult);

                [CommandMethod("OUTDIALOG")]
                public void Dialog()
                {
                    try
                    {
                        OpenCAD2D.ApplicationServices.Application.ShowModalDialog(new System.Windows.Forms.Form());
                    }
                    catch (InvalidOperationException e)
                    {
                        Ed.WriteMessage("\n" + e.Message);
                    }
                }

                [LispFunction("outfun")]
                public object Fun(OpenCAD2D.DatabaseServices.ResultBuffer arguments) => 42;
            }
            """;

        private void With(Action<CadRemoteDocument, CadCommandSession> test)
        {
            string dll = _tools.Dll("M19Outside", Source);
            using CadPluginManager manager = _tools.Manager();
            using var harness = new Harness();
            var host = new TestHost();
            CadDocument document = host.Add(CadDocument.From(new DxfDatabase("AC1032"), "A-101.dxf"));
            manager.Attach(host.SessionOf(document).Registry);
            Assert.True(manager.Load(dll).Succeeded);
            harness.Serve(host);
            test(harness.Connect().Documents.Single(), host.SessionOf(document));
            Tool.AssertEnded(host.SessionOf(document));
        }

        private static string Said(CadRemoteCommandResult result) => string.Join("\n", result.Output);

        [Fact]
        public void AnAnswerGivenAhead_IsTheCommandsAnswer()
        {
            With(
                (drawing, session) =>
                {
                    CadRemoteCommandResult result = drawing.SendCommand("OUTASK\nStairs\n");

                    Assert.True(result.Completed, Said(result));
                    Assert.Contains("got Stairs", Said(result));
                    Assert.Contains("42", Said(drawing.SendCommand("(outfun)\n")));
                }
            );
        }

        [Fact]
        public void AQuestionNobodyAnswers_ComesBackWithItsPrompt_AndEndsWithEsc()
        {
            With(
                (drawing, session) =>
                {
                    CadRemoteCommandResult result = drawing.SendCommand("OUTASK", TimeSpan.FromMilliseconds(300));

                    Assert.False(result.Completed);
                    Assert.Contains("Name:", Said(result));
                    Assert.True(session.IsRunning);
                    session.Escape();
                }
            );
        }

        [Fact]
        public void ADialogIsRefused_InWordsThatComeBack()
        {
            With(
                (drawing, session) =>
                {
                    CadRemoteCommandResult result = drawing.SendCommand("OUTDIALOG\n");

                    Assert.True(result.Completed, Said(result));
                    Assert.Contains("A tool's dialog needs the window of OpenCAD2D", Said(result));
                }
            );
        }
    }
}
