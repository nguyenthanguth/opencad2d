using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>A request cancelled while the constraints of an edit are solved: nothing is changed.</summary>
    public class McpSolveCancelTests
    {
        // Lines level and upright in turns, end to start, AUTOCONSTRAIN joining them.
        private static (McpSession, DrawingTools, List<string>) Chain(string folder, int count)
        {
            var database = new DxfDatabase("AC1032");
            var lines = new List<DxfLine>();
            double x = 0.0;
            double y = 0.0;

            for (int i = 0; i < count; i++)
            {
                // No two of one length, so that AUTOCONSTRAIN finds no equal lines to try in pairs.
                double length = 10.0 + i;
                var from = new GeoPoint3(x, y, 0);
                var to = i % 2 == 0 ? new GeoPoint3(x += length, y, 0) : new GeoPoint3(x, y += length, 0);
                var line = new DxfLine(from, to);
                database.ModelSpace.AppendEntity(line);
                lines.Add(line);
            }

            string path = Path.Combine(folder, "chain.dxf");
            database.Save(path);
            var session = new McpSession(new McpOptions { File = path, AllowScripts = true });
            session.Start();
            var tools = new DrawingTools(session);
            tools.RunCommand("AUTOCONSTRAIN\nALL\n\n");
            return (session, tools, lines.Select(l => l.Handle).ToList());
        }

        private static string Ends(McpSession session) =>
            session.Run("info", false, drawing =>
                string.Join(
                    ";",
                    McpOutput
                        .Current(drawing)
                        .Database.ModelSpace.OfType<DxfLine>()
                        .Select(l => l.StartPoint + " " + l.EndPoint)
                )
            );

        [Fact]
        public void AMoveCancelledWhileItIsSolved_ChangesNothing_AndTheNextIsDone()
        {
            string folder = TestFolder.Make("solve-cancel");
            (McpSession session, DrawingTools tools, List<string> handles) = Chain(folder, 40);

            using (session)
            using (var cancel = new CancellationTokenSource())
            {
                string before = Ends(session);
                CadProgress progress = session.Run("info", false, drawing => ((LocalBackend)drawing).Session.Progress);
                int solves = 0;

                // Cancelled once the move is being solved; the work asks again a twentieth of a second later.
                progress.Changed += (s, e) =>
                {
                    if (progress.Shown?.Label == "Solving constraints" && ++solves == 1)
                    {
                        cancel.Cancel();
                        Thread.Sleep(100);
                    }
                };

                using (CheckedTool.Calling("move", cancel.Token))
                {
                    Assert.ThrowsAny<OperationCanceledException>(() =>
                        tools.Move(new[] { handles[20] }, new[] { 3.0, 4.0 })
                    );
                }

                Assert.True(solves > 0);
                Assert.Equal(before, Ends(session));
                tools.Move(new[] { handles[20] }, new[] { 3.0, 4.0 });
                Assert.NotEqual(before, Ends(session));
                Assert.True(tools.Undo().Undone);
                Assert.Equal(before, Ends(session));
            }
        }
    }
}
