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
    /// difference. Once the package is published, a member that goes or changes breaks tools built against it (see
    /// <see cref="Advice"/>, and the README of the library).
    /// </summary>
    public sealed class PublicApiTests
    {
        /// <summary>What a red test says to do.</summary>
        internal const string Advice =
            " A member NEW: write the files again (OpenCAD2D.MgdNames api, see the README) and read the difference."
            + " A member GONE or changed: once a release of OpenCAD2D.Mgd is out, a tool built against it stops with"
            + " MissingMethodException or MissingFieldException where it used it, so put the old member back beside the"
            + " new one. Take it out only in a major version, when AutoCAD 2021 is shown to do otherwise, and say it in"
            + " CHANGELOG.md as BREAKING with what to write in its place.";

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

            string[] files = Directory
                .GetFiles(approved)
                .Select(Path.GetFileName)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();
            Assert.True(
                now.Keys.SequenceEqual(files),
                "The namespaces are not those of the files of PublicApi: "
                    + string.Join(", ", now.Keys.Except(files).Concat(files.Except(now.Keys)))
                    + "."
                    + Advice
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
                            + "."
                            + Advice
                    );
                }
            }
        }
    }
}
