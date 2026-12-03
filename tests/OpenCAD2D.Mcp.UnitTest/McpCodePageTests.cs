using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// R2000-R2004 DXF files with non-UTF-8 <c>$DWGCODEPAGE</c> (such as <c>ANSI_949</c> Korean) open with their text
    /// decoded rather than mojibake and keep that text after saving and reopening, both in-process and in the standalone
    /// <c>OpenCAD2D.Mcp.exe</c>.
    /// </summary>
    public class McpCodePageTests
    {
        // "도면" encoded in CP949 (ANSI_949), written as raw bytes so the test setup never registers CodePagesEncodingProvider itself.
        private static readonly byte[] KoreanTextBytes = { 0xB5, 0xB5, 0xB8, 0xE9 };
        private const string KoreanText = "도면";

        private static string WriteKoreanR2000Dxf(string folder, string fileName)
        {
            string path = Path.Combine(folder, fileName);
            string before =
                "0\nSECTION\n2\nHEADER\n"
                + "9\n$ACADVER\n1\nAC1015\n"
                + "9\n$DWGCODEPAGE\n3\nANSI_949\n"
                + "0\nENDSEC\n"
                + "0\nSECTION\n2\nTABLES\n"
                + "0\nTABLE\n2\nLTYPE\n70\n1\n0\nLTYPE\n2\nCONTINUOUS\n70\n0\n3\nSolid line\n72\n65\n73\n0\n40\n0\n0\nENDTAB\n"
                + "0\nTABLE\n2\nLAYER\n70\n1\n0\nLAYER\n2\n0\n70\n0\n62\n7\n6\nCONTINUOUS\n0\nENDTAB\n"
                + "0\nENDSEC\n"
                + "0\nSECTION\n2\nENTITIES\n"
                + "0\nTEXT\n5\nA1\n8\n0\n10\n0\n20\n0\n30\n0\n40\n10\n1\n";
            string after = "\n0\nENDSEC\n0\nEOF\n";

            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                byte[] head = Encoding.ASCII.GetBytes(before);
                byte[] tail = Encoding.ASCII.GetBytes(after);
                stream.Write(head, 0, head.Length);
                stream.Write(KoreanTextBytes, 0, KoreanTextBytes.Length);
                stream.Write(tail, 0, tail.Length);
            }

            return path;
        }

        private static string Exe()
        {
            string exe = Path.Combine(AppContext.BaseDirectory, "OpenCAD2D.Mcp.exe");
            Assert.True(File.Exists(exe), "OpenCAD2D.Mcp.exe is not beside the tests: " + exe);
            return exe;
        }

        private static Task<McpClient> StartExe(params string[] arguments) =>
            McpClient.CreateAsync(
                new StdioClientTransport(
                    new StdioClientTransportOptions
                    {
                        Name = "opencad2d",
                        Command = Exe(),
                        Arguments = arguments,
                    }
                )
            );

        private static JsonNode ParseToolResult(CallToolResult result, string tool)
        {
            string text = string.Join("\n", result.Content.OfType<TextContentBlock>().Select(t => t.Text));
            Assert.False(result.IsError == true, tool + " failed: " + text);
            return result.StructuredContent.HasValue
                ? JsonNode.Parse(result.StructuredContent.Value.GetRawText())
                : JsonNode.Parse(text);
        }

        [Fact]
        public async Task An_R2000_ANSI_949_DXF_opened_in_McpHarness_reads_Korean_text_and_keeps_it_after_save_and_reopen()
        {
            string folder = TestFolder.Make("codepage-harness");
            string path = WriteKoreanR2000Dxf(folder, "korean_r2000.dxf");

            await using (McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = path }))
            {
                JsonNode texts = await harness.CallAsync("get_texts");
                Assert.Equal(KoreanText, (string)texts["texts"][0]["text"]);

                await harness.CallAsync("save");
            }

            await using (McpHarness reopened = await McpHarness.StartAsync(new McpOptions { File = path }))
            {
                JsonNode texts = await reopened.CallAsync("get_texts");
                Assert.Equal(KoreanText, (string)texts["texts"][0]["text"]);
            }
        }

        [Fact]
        public async Task The_exe_reads_an_R2000_ANSI_949_DXF_in_a_fresh_process_and_keeps_Korean_text_after_save_and_reopen()
        {
            string folder = TestFolder.Make("codepage-exe");
            string path = WriteKoreanR2000Dxf(folder, "korean_r2000.dxf");

            await using (McpClient client = await StartExe("--file", path))
            {
                JsonNode texts = ParseToolResult(await client.CallToolAsync("get_texts"), "get_texts");
                Assert.Equal(KoreanText, (string)texts["texts"][0]["text"]);

                ParseToolResult(await client.CallToolAsync("save"), "save");
            }

            await using (McpClient reopened = await StartExe("--file", path))
            {
                JsonNode texts = ParseToolResult(await reopened.CallToolAsync("get_texts"), "get_texts");
                Assert.Equal(KoreanText, (string)texts["texts"][0]["text"]);
            }
        }
    }
}
