using GeometryHelper.Dxf;
using OpenCAD2D.TestSupport;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>What a tool answers of a dynamic block reshaped without the entities of its definition that are not read.</summary>
    public class McpReshapedBlockNoticeTests
    {
        [Fact]
        public void SettingAPropertyOfSuchABlockInAFile_AnswersWithTheNotice_AndTheNextEditDoesNot()
        {
            DxfDatabase database = UnreadMeshPanel.Make(out DxfBlockReference insert);
            var backend = new LocalBackend(CadDocument.From(database, "panel.dxf"));

            backend.Make(
                "set_dynamic_property",
                new CadMakeArgs().Set("handles", new[] { insert.Handle }).Set("name", "Width").Set("value", "200")
            );

            Assert.Equal(new[] { UnreadMeshPanel.Said }, backend.MadeNotices);

            backend.Make("reset_block", new CadMakeArgs().Set("handles", new[] { insert.Handle }));

            Assert.Empty(backend.MadeNotices);
        }
    }
}
