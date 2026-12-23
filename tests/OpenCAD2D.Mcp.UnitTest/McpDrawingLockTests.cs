using System;
using System.IO;
using GeometryHelper.Dxf;
using ModelContextProtocol;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>The drawing the server edits is held as the app and AutoCAD hold one; one that another holds is opened read-only.</summary>
    public sealed class McpDrawingLockTests
    {
        private static string Drawing(string folder, string name)
        {
            string path = Path.Combine(folder, name);
            CadDocument.From(CadTemplate.CreateMetric()).SaveAs(path);
            return path;
        }

        private static string Note(string path) => Path.ChangeExtension(path, ".dwl");

        [Fact]
        public void TheDrawingTheServerEdits_IsLocked_UntilAnotherTakesItsPlaceOrTheServerEnds()
        {
            string folder = Directory.CreateTempSubdirectory("gk-mcp-lock-").FullName;

            try
            {
                string path = Drawing(folder, "plan.dwg");
                string other = Drawing(folder, "other.dwg");

                using (var session = new McpSession(new McpOptions { File = path, LocksFiles = true }))
                {
                    session.Start();
                    Assert.True(File.Exists(Note(path)));

                    // Opened again by the same server: its own lock is no bar.
                    session.Open(path, true);
                    session.Run("save", true, drawing => drawing.Save(null));
                    Assert.True(File.Exists(Note(path)));

                    session.Open(other, true);
                    Assert.False(File.Exists(Note(path)));
                    Assert.True(File.Exists(Note(other)));
                }

                Assert.False(File.Exists(Note(other)));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ADrawingAnotherHasOpen_IsOpenedReadOnly_AndSaveSaysWho()
        {
            string folder = Directory.CreateTempSubdirectory("gk-mcp-lock-").FullName;

            try
            {
                string path = Drawing(folder, "plan.dwg");

                using (var first = new McpSession(new McpOptions { File = path, LocksFiles = true }))
                using (var second = new McpSession(new McpOptions { LocksFiles = true }))
                {
                    first.Start();
                    second.Open(path, true);

                    McpException refused = Assert.ThrowsAny<McpException>(() =>
                        second.Run("save", true, drawing => drawing.Save(null))
                    );

                    Assert.Contains("Drawing file is write protected.", refused.Message, StringComparison.Ordinal);
                    Assert.Contains(
                        "is currently in use by " + Environment.UserName,
                        refused.Message,
                        StringComparison.Ordinal
                    );

                    // Its own path given is its own file all the same.
                    McpException named = Assert.ThrowsAny<McpException>(() =>
                        second.Run("save", true, drawing => drawing.Save(path.ToUpperInvariant()))
                    );
                    Assert.Contains(
                        "is currently in use by " + Environment.UserName,
                        named.Message,
                        StringComparison.Ordinal
                    );
                    Assert.Contains("Give save another path.", named.Message, StringComparison.Ordinal);
                    second.Run("save", true, drawing => drawing.Save(Path.Combine(folder, "copy.dwg")));
                }

                Assert.False(File.Exists(Note(path)));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void AReadOnlyServer_HoldsNothing()
        {
            string folder = Directory.CreateTempSubdirectory("gk-mcp-lock-").FullName;

            try
            {
                string path = Drawing(folder, "plan.dwg");

                using var session = new McpSession(
                    new McpOptions
                    {
                        File = path,
                        LocksFiles = true,
                        ReadOnly = true,
                    }
                );
                session.Start();

                Assert.False(File.Exists(Note(path)));
                using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) { }
                session.Open(path, false);
                Assert.False(File.Exists(Note(path)));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void TheToolsSayThatADrawingIsOpenedReadOnly_AndWhoHasIt()
        {
            string folder = Directory.CreateTempSubdirectory("gk-mcp-lock-").FullName;

            try
            {
                string path = Drawing(folder, "plan.dwg");

                using var first = new McpSession(new McpOptions { File = path, LocksFiles = true });
                using var second = new McpSession(new McpOptions { LocksFiles = true });
                first.Start();
                var tools = new DrawingTools(second);

                string opened = tools.OpenDrawing(path).DrawingReadOnly;

                Assert.Contains("is currently in use by " + Environment.UserName, opened, StringComparison.Ordinal);
                Assert.Equal(opened, tools.Info().DrawingReadOnly);
                Assert.Null(new DrawingTools(first).Info().DrawingReadOnly);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void AServerNotToldToLock_WritesNothingBesideTheDrawing()
        {
            string folder = Directory.CreateTempSubdirectory("gk-mcp-lock-").FullName;

            try
            {
                string path = Drawing(folder, "plan.dwg");

                using var session = new McpSession(new McpOptions { File = path });
                session.Start();

                Assert.False(File.Exists(Note(path)));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
