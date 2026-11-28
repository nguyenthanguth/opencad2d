using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// What the channel's JSON reader and frame reader refuse before they can hurt the app: text nested too deep (a stack
    /// overflow ends the whole process and cannot be caught) and a frame header that declares far more than ever arrives.
    /// </summary>
    public class RemoteLimitsTests
    {
        private const int Cap = 256;

        private static string Nested(int levels, bool objects) =>
            objects
                ? string.Concat(Enumerable.Repeat("{\"a\":", levels)) + "1" + new string('}', levels)
                : new string('[', levels) + new string(']', levels);

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AnArrayOrObjectNestedPastTheCap_IsAFormatError_AndOneAtTheCapIsRead(bool objects)
        {
            Assert.NotNull(RemoteJson.Parse(Nested(Cap, objects)));
            Assert.Throws<FormatException>(() => RemoteJson.Parse(Nested(Cap + 1, objects)));
            Assert.Throws<FormatException>(() => RemoteJson.Parse(Nested(300, objects)));
        }

        [Fact]
        public void APluginManifest_WithAMemberNestedPastTheCap_IsAFormatError_NotAStackOverflow()
        {
            string json = "{\"name\":\"Deep\",\"junk\":" + Nested(300, false) + "}";

            Assert.Throws<FormatException>(() => OpenCAD2D.Plugins.CadPluginManifest.Parse(json));
        }

        [Fact]
        public void AFrameWhoseBodyIsNestedPastTheCap_IsAnIOException()
        {
            byte[] body = Encoding.UTF8.GetBytes("{\"junk\":" + Nested(300, false) + "}");
            var frame = new MemoryStream();
            frame.Write(new[] { (byte)body.Length, (byte)(body.Length >> 8), (byte)0, (byte)0 }, 0, 4);
            frame.Write(body, 0, body.Length);
            frame.Position = 0;

            Assert.Throws<IOException>(() => RemoteFrames.Read(frame));
        }

        /// <summary>A stream that gives a few bytes and ends, and remembers the largest buffer it was asked to fill.</summary>
        private sealed class Recording : MemoryStream
        {
            public Recording(byte[] bytes)
                : base(bytes) { }

            public int LargestBuffer { get; private set; }

            public override int Read(byte[] buffer, int offset, int count)
            {
                LargestBuffer = Math.Max(LargestBuffer, buffer.Length);
                return base.Read(buffer, offset, count);
            }
        }

        [Fact]
        public void AHeaderDeclaring400MiB_FollowedBy10Bytes_IsAnIOException_WithoutAllocatingTheBody()
        {
            // 400 MiB is 0x19000000, least significant byte first.
            var stream = new Recording(new byte[] { 0, 0, 0, 0x19, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 });

            var ex = Assert.Throws<IOException>(() => RemoteFrames.Read(stream));

            Assert.Contains("closed inside a message", ex.Message, StringComparison.Ordinal);
            Assert.True(
                stream.LargestBuffer < 64 * 1024 * 1024,
                "A buffer of " + stream.LargestBuffer + " bytes was made."
            );
        }

        [Fact]
        public void AFrameOfSeveralChunks_ComesBackWhole()
        {
            string text = "{\"data\":\"" + new string('x', 3 * 1024 * 1024 + 17) + "\"}";
            var stream = new MemoryStream();
            RemoteFrames.Write(stream, (JsonObject)RemoteJson.Parse(text));
            stream.Position = 0;

            JsonObject back = RemoteFrames.Read(stream);

            Assert.Equal(3 * 1024 * 1024 + 17, back.GetString("data").Length);
        }
    }
}
