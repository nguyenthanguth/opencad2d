using System;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>The session of the server keeps the abilities the app announced, for the tools that choose between a new operation and an old path.</summary>
    public class McpFeaturesTests
    {
        [Fact]
        public async Task AnAttachedSession_HasTheFeaturesOfItsApp_AndSaysNoToAWordTheAppDoesNotHave()
        {
            using TestApp app = TestApp.Start();
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );

            Assert.Equal(harness.Session.Application.Features, harness.Session.Features);
            Assert.False(harness.Session.HasFeature("noSuchFeature"));
            Assert.False(harness.Session.HasFeature(string.Empty));
            Assert.All(harness.Session.Features, word => Assert.True(harness.Session.HasFeature(word)));
        }

        [Fact]
        public async Task ASessionOnAFile_HasNoFeatures()
        {
            string path = Drawings.Plate(TestFolder.Make("features"));
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = path });

            Assert.Empty(harness.Session.Features);
            Assert.False(harness.Session.HasFeature("find"));
        }

        [Fact]
        public void TheUpdateHint_SaysTheAppIsOlderAndWhatToDo()
        {
            Assert.Contains("older than the MCP server", McpSession.UpdateHint);
            Assert.Contains("update OpenCAD2D", McpSession.UpdateHint);
        }
    }
}
