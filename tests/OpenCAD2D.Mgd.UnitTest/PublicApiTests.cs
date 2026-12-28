using System;
using System.IO;
using System.Linq;
using OpenCAD2D.MgdNames;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The public surface of OpenCAD2D.Mgd against PublicApi.txt, so that no public member goes or changes unseen. After a
    /// change that is meant, write the file again with <c>OpenCAD2D.MgdNames api</c> and read the difference.
    /// </summary>
    public sealed class PublicApiTests
    {
        [Fact]
        public void TheExportedTypes_AreAsPublicApiTxtHasThem()
        {
            string approved = Path.Combine(
                GeneratedTests.Library,
                "..",
                "..",
                "tests",
                "OpenCAD2D.Mgd.UnitTest",
                "PublicApi.txt"
            );
            string now = Surface.Write(
                typeof(Runtime.ErrorStatus).Assembly.GetExportedTypes().Select(Surface.Describe)
            );

            string[] before = File.Exists(approved) ? File.ReadAllText(approved).Split('\n') : Array.Empty<string>();
            string[] after = now.Split('\n');
            if (!before.SequenceEqual(after))
            {
                string written = Path.Combine(AppContext.BaseDirectory, "PublicApi.actual.txt");
                File.WriteAllText(written, now);
                Assert.Fail(
                    "The public surface is not that of PublicApi.txt. Gone: "
                        + string.Join(" | ", before.Except(after).Take(10))
                        + ". New: "
                        + string.Join(" | ", after.Except(before).Take(10))
                        + ". The whole of it is in "
                        + written
                );
            }
        }
    }
}
