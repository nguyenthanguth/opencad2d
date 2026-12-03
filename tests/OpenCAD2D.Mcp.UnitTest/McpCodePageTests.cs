using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    /// decoded rather than mojibake in fresh .NET 8 processes (<c>OpenCAD2D.Mcp.exe</c>,
    /// <see cref="CadDrawingFile.Open(string)"/>, and <see cref="CadDocument.Open(Stream, string)"/>), and saving keeps the
    /// Korean text together with <c>AC1015</c> and <c>ANSI_949</c>.
    /// </summary>
    public class McpCodePageTests
    {
        // "도면" encoded in CP949 (ANSI_949), written as raw bytes so the test setup never registers CodePagesEncodingProvider itself.
        private static readonly byte[] KoreanTextBytes = { 0xB5, 0xB5, 0xB8, 0xE9 };
        private const string KoreanText = "도면";

        private static byte[] BuildKoreanR2000DxfBytes()
        {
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

            byte[] head = Encoding.ASCII.GetBytes(before);
            byte[] tail = Encoding.ASCII.GetBytes(after);
            var bytes = new byte[head.Length + KoreanTextBytes.Length + tail.Length];
            Buffer.BlockCopy(head, 0, bytes, 0, head.Length);
            Buffer.BlockCopy(KoreanTextBytes, 0, bytes, head.Length, KoreanTextBytes.Length);
            Buffer.BlockCopy(tail, 0, bytes, head.Length + KoreanTextBytes.Length, tail.Length);
            return bytes;
        }

        private static string WriteKoreanR2000Dxf(string folder, string fileName)
        {
            string path = Path.Combine(folder, fileName);
            File.WriteAllBytes(path, BuildKoreanR2000DxfBytes());
            return path;
        }

        private static Dictionary<string, string> ReadHeaderVariables(string dxfPath)
        {
            // HEADER variables and their ASCII values ($ACADVER, $DWGCODEPAGE) are pure ASCII.
            string[] lines = Encoding.ASCII.GetString(File.ReadAllBytes(dxfPath)).Replace("\r\n", "\n").Split('\n');
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            bool inHeader = false;
            string currentVar = null;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();
                string value = lines[i + 1].Trim();

                if (code == "2" && value == "HEADER")
                {
                    inHeader = true;
                    continue;
                }

                if (!inHeader)
                {
                    continue;
                }

                if (code == "0" && value == "ENDSEC")
                {
                    break;
                }

                if (code == "9")
                {
                    currentVar = value;
                }
                else if (currentVar != null)
                {
                    values[currentVar] = value;
                    currentVar = null;
                }
            }

            return values;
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
        public async Task The_exe_reads_an_R2000_ANSI_949_DXF_in_a_fresh_process_and_keeps_Korean_text_and_header_after_save_and_reopen()
        {
            string folder = TestFolder.Make("codepage-exe");
            string path = WriteKoreanR2000Dxf(folder, "korean_r2000.dxf");

            await using (McpClient client = await StartExe("--file", path))
            {
                JsonNode texts = ParseToolResult(await client.CallToolAsync("get_texts"), "get_texts");
                Assert.Equal(KoreanText, (string)texts["texts"][0]["text"]);

                ParseToolResult(await client.CallToolAsync("save"), "save");
            }

            Dictionary<string, string> header = ReadHeaderVariables(path);
            Assert.Equal("AC1015", header["$ACADVER"]);
            Assert.Equal("ANSI_949", header["$DWGCODEPAGE"]);

            await using (McpClient reopened = await StartExe("--file", path))
            {
                JsonNode texts = ParseToolResult(await reopened.CallToolAsync("get_texts"), "get_texts");
                Assert.Equal(KoreanText, (string)texts["texts"][0]["text"]);
            }
        }

        [Fact]
        public async Task A_fresh_net8_process_opening_an_R2000_ANSI_949_DXF_from_a_stream_reads_Korean_text()
        {
            string decoded = await ReadTextInFreshProcessAsync("stream");
            Assert.Equal(KoreanText, decoded);
        }

        [Fact]
        public async Task A_fresh_net8_process_opening_an_R2000_ANSI_949_DXF_via_CadDrawingFile_Open_reads_Korean_text()
        {
            string decoded = await ReadTextInFreshProcessAsync("file");
            Assert.Equal(KoreanText, decoded);
        }

        private static async Task<string> ReadTextInFreshProcessAsync(string mode)
        {
            string folder = TestFolder.Make("codepage-" + mode);
            string dxfPath = WriteKoreanR2000Dxf(folder, "korean_r2000.dxf");
            string outPath = Path.Combine(folder, "decoded.txt");
            string exe = TestApp.ExePath();

            var start = new ProcessStartInfo(exe)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(exe),
            };
            start.ArgumentList.Add("--read-text");
            start.ArgumentList.Add(mode);
            start.ArgumentList.Add(dxfPath);
            start.ArgumentList.Add(outPath);

            using (Process process = Process.Start(start))
            {
                Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
                Task<string> stderrTask = process.StandardError.ReadToEndAsync();

                if (!process.WaitForExit(30000))
                {
                    try
                    {
                        process.Kill(entireProcessTree: true);
                    }
                    catch (InvalidOperationException) { }

                    Assert.Fail(exe + " timed out after 30 s.");
                }

                string stdout = await stdoutTask;
                string stderr = await stderrTask;
                Assert.True(
                    process.ExitCode == 0,
                    exe + " exited with " + process.ExitCode + ".\nstdout: " + stdout + "\nstderr: " + stderr
                );
            }

            return File.ReadAllText(outPath, new UTF8Encoding(false));
        }
    }
}
