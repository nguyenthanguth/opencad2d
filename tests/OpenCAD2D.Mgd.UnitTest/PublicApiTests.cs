using System;
using System.IO;
using System.Linq;
using OpenCAD2D.MgdNames;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The public surface of OpenCAD2D.Mgd against the files of PublicApi, one a namespace, so that no public member goes or
    /// changes unseen. After a change that is meant, write them again with <c>OpenCAD2D.MgdNames api</c> and read the
    /// difference.
    /// </summary>
    public sealed class PublicApiTests
    {
        [Fact]
        public void TheExportedTypes_AreAsTheFilesOfPublicApiHaveThem()
        {
            string approved = Path.Combine(
                GeneratedTests.Library,
                "..",
                "..",
                "tests",
                "OpenCAD2D.Mgd.UnitTest",
                "PublicApi"
            );
            var now = Surface.WriteByNamespace(
                typeof(Runtime.ErrorStatus).Assembly.GetExportedTypes().Select(Surface.Describe)
            );

            Assert.Equal(
                now.Keys,
                Directory.GetFiles(approved).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)
            );

            foreach ((string name, string text) in now)
            {
                string[] before = File.ReadAllText(Path.Combine(approved, name)).Split('\n');
                string[] after = text.Split('\n');

                if (!before.SequenceEqual(after))
                {
                    string written = Path.Combine(AppContext.BaseDirectory, "PublicApi.actual." + name);
                    File.WriteAllText(written, text);
                    Assert.Fail(
                        "The public surface is not that of PublicApi/"
                            + name
                            + ". Gone: "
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
}
