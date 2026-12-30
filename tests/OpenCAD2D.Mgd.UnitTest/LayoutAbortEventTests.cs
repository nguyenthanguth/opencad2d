using System;
using System.Collections.Generic;
using System.IO;
using OpenCAD2D.DatabaseServices;
using Xunit;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// What a tool hears where its work is taken back or cannot be done. A layout renamed in a transaction aborted has told
    /// LayoutRenamed at the call and tells no AbortLayoutRename, as AutoCAD 2021 (probed in accoreconsole for rename, copy
    /// and new layout: no Abort event of the layout manager at a transaction's abort); a save that begins and fails for any
    /// reason tells AbortSave.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class LayoutAbortEventTests : Drawings
    {
        private readonly List<string> _log = new List<string>();

        private void Hear()
        {
            LayoutManager layouts = LayoutManager.Current;
            layouts.LayoutRenamed += Renamed;
            layouts.AbortLayoutRename += Aborted;
        }

        private void Renamed(object sender, LayoutRenamedEventArgs e) => _log.Add("renamed " + e.Name + " " + e.NewName);

        private void Aborted(object sender, LayoutRenamedEventArgs e) => _log.Add("abort " + e.Name + " " + e.NewName);

        [Fact]
        public void A_layout_renamed_in_a_transaction_aborted_tells_the_rename_alone_as_AutoCAD_does()
        {
            Hear();

            try
            {
                Command(() =>
                {
                    using Transaction tr = Db.TransactionManager.StartTransaction();
                    LayoutManager.Current.RenameLayout("Layout1", "Sheet");
                });

                Assert.Equal(new[] { "renamed Layout1 Sheet" }, _log);
                Assert.True(LayoutManager.Current.LayoutExists("Layout1"));
            }
            finally
            {
                LayoutManager layouts = LayoutManager.Current;
                layouts.LayoutRenamed -= Renamed;
                layouts.AbortLayoutRename -= Aborted;
            }
        }

        [Fact]
        public void A_layout_renamed_in_a_transaction_committed_tells_the_rename()
        {
            Hear();

            try
            {
                Command(() =>
                {
                    using Transaction tr = Db.TransactionManager.StartTransaction();
                    LayoutManager.Current.RenameLayout("Layout1", "Sheet");
                    tr.Commit();
                });

                Assert.Equal(new[] { "renamed Layout1 Sheet" }, _log);
            }
            finally
            {
                LayoutManager layouts = LayoutManager.Current;
                layouts.LayoutRenamed -= Renamed;
                layouts.AbortLayoutRename -= Aborted;
            }
        }

        [Fact]
        public void A_save_that_fails_for_another_reason_than_the_file_tells_AbortSave()
        {
            var side = new Database(true, true);
            var told = new List<string>();
            side.BeginSave += (s, e) =>
            {
                told.Add("begin");
                side.Dispose();
            };
            side.SaveComplete += (s, e) => told.Add("saved");
            side.AbortSave += (s, e) => told.Add("aborted");
            string folder = Directory.CreateTempSubdirectory("c76").FullName;

            try
            {
                Assert.ThrowsAny<System.Exception>(() =>
                    side.SaveAs(Path.Combine(folder, "a.dwg"), DwgVersion.AC1032)
                );
                Assert.Equal(new[] { "begin", "aborted" }, told);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
