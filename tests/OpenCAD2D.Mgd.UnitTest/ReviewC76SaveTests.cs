using System;
using System.Collections.Generic;
using System.IO;
using OpenCAD2D.DatabaseServices;
using Xunit;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Review of C76: a save by a tool that the file system refuses tells BeginSave and AbortSave once each.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ReviewC76SaveTests : Drawings
    {
        [Fact]
        public void A_save_to_a_file_held_by_another_tells_one_begin_and_one_abort()
        {
            var side = new Database(true, true);
            var told = new List<string>();
            side.BeginSave += (s, e) => told.Add("begin");
            side.SaveComplete += (s, e) => told.Add("saved");
            side.AbortSave += (s, e) => told.Add("aborted");
            string folder = Directory.CreateTempSubdirectory("c76r").FullName;
            string path = Path.Combine(folder, "held.dwg");
            File.WriteAllText(path, "held");

            try
            {
                using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    var refused = Assert.ThrowsAny<OpenCAD2D.Runtime.Exception>(() =>
                        side.SaveAs(path, DwgVersion.AC1032)
                    );
                    Assert.Equal(OpenCAD2D.Runtime.ErrorStatus.FilerError, refused.ErrorStatus);
                }

                Assert.Equal(new[] { "begin", "aborted" }, told);
                told.Clear();
                side.SaveAs(path, DwgVersion.AC1032);
                Assert.Equal(new[] { "begin", "saved" }, told);
            }
            finally
            {
                side.Dispose();
                Directory.Delete(folder, true);
            }
        }
    }
}
