using System;
using System.IO;
using OpenCAD2D.TestSupport;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>A damaged DWG is recovered through MCP only where asked to, and is never written over.</summary>
    public class McpRecoverDamagedDwgTests
    {
        [Fact]
        public void ADamagedDwg_IsRefusedUnlessRecovered_AndSaveOntoItIsRefused()
        {
            string folder = Directory.CreateTempSubdirectory("gk-mcp-recover-").FullName;

            try
            {
                string path = Path.Combine(folder, "plan.dwg");
                LostDwgMap.Write(path);
                byte[] before = File.ReadAllBytes(path);

                using (var session = new McpSession(new McpOptions()))
                {
                    session.Start();
                    Exception refused = Assert.ThrowsAny<Exception>(() => session.Open(path, true));
                    Assert.Contains("ask for recover", refused.Message, StringComparison.Ordinal);

                    Assert.True(session.Open(path, true, true).Found > 0);
                    Exception over = Assert.ThrowsAny<Exception>(() =>
                        session.Run("save", true, drawing => drawing.Save(path))
                    );
                    Assert.Contains("it is not written over", over.Message, StringComparison.Ordinal);
                }

                Assert.Equal(before, File.ReadAllBytes(path));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
