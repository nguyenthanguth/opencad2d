using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit35 HIGH findings (#1, #2, #3, #4, #7): atomic save safety without backup,
    /// atomic REFCLOSE Save with long paths, long-path and junction drawing Open/SaveAs on net48,
    /// QSAVE error handling on read-only drawings, and Windows reserved device name blocking.
    /// </summary>
    public sealed class Audit35HighIoSafetyTests : IDisposable
    {
        private readonly string _root = Path.Combine(
            Path.GetTempPath(),
            "oc2d-a35high-" + Guid.NewGuid().ToString("N")
        );

        public Audit35HighIoSafetyTests()
        {
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            DeleteTreeSafe(_root);
        }

        private static void DeleteTreeSafe(string folder)
        {
            try
            {
                string longFolder = CadPaths.ToExtendedPath(folder);

                if (!Directory.Exists(longFolder))
                {
                    return;
                }

                var info = new DirectoryInfo(longFolder);

                if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    Directory.Delete(longFolder, false);
                    return;
                }

                foreach (string sub in Directory.GetDirectories(longFolder))
                {
                    DeleteTreeSafe(sub);
                }

                foreach (string file in Directory.GetFiles(longFolder))
                {
                    try
                    {
                        File.SetAttributes(file, FileAttributes.Normal);
                        File.Delete(file);
                    }
                    catch { }
                }

                try
                {
                    File.SetAttributes(longFolder, FileAttributes.Normal);
                    Directory.Delete(longFolder, false);
                }
                catch { }
            }
            catch { }
        }

        private static CadDocument MakeDrawing(string label)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = label,
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 10,
                    Layer = "0",
                }
            );
            return CadDocument.From(database);
        }

        private static void CreateJunction(string linkPath, string targetDir)
        {
            var start = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{linkPath}\" \"{targetDir}\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            using (Process process = Process.Start(start))
            {
                string err = process.StandardError.ReadToEnd();
                process.WaitForExit();
                Assert.True(process.ExitCode == 0, "mklink /J failed: " + err);
            }
        }

        // Row #1
        [Fact]
        public void Row01_Copy_over_failure_without_backup_keeps_the_finished_temporary_file()
        {
            string folder = Path.Combine(_root, "row01");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "plan.dxf");
            File.WriteAllText(path, "OLD_COMPLETE_CONTENT");

            IOException failure = Assert.Throws<IOException>(() =>
                CadDrawingFile.WriteAtomicallyWithReplace(
                    path,
                    temporary => File.WriteAllText(temporary, "NEW_COMPLETE_CONTENT"),
                    keepBackup: false,
                    (temporary, target) =>
                    {
                        using (
                            var stream = new FileStream(target, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)
                        )
                        {
                            stream.SetLength(0);
                            byte[] half = Encoding.ASCII.GetBytes("HALF");
                            stream.Write(half, 0, half.Length);
                        }

                        throw new IOException("The disk is full.");
                    }
                )
            );

            Assert.Contains("The disk is full.", failure.Message);
            string[] temps = Directory.GetFiles(folder, "plan.dxf.*.tmp");
            Assert.Single(temps);
            Assert.Equal("NEW_COMPLETE_CONTENT", File.ReadAllText(temps[0]));
            Assert.Contains(temps[0], failure.Message);
        }

        [Fact]
        public void Row01_CadSettingsFile_Replacing_keeps_finished_temp_file_when_copy_over_throws_mid_copy()
        {
            string folder = Path.Combine(_root, "row01-settings");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "settings.json");
            File.WriteAllText(path, "{\"old\":true}\n");

            // Hold target open with FileShare.ReadWrite so File.Replace is refused and falls back to copy-over.
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                IOException failure = Assert.Throws<IOException>(() =>
                    CadSettingsFile.ReplacingWithCopyOver(
                        path,
                        temp => File.WriteAllText(temp, "{\"new\":true}\n"),
                        (temp, target) =>
                        {
                            using (var src = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.Read))
                            using (
                                var dst = new FileStream(target, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)
                            )
                            {
                                dst.SetLength(0);
                                var partial = new byte[4];
                                int read = src.Read(partial, 0, partial.Length);
                                dst.Write(partial, 0, read);
                                dst.Flush();
                            }

                            throw new IOException("The disk is full.");
                        }
                    )
                );

                Assert.Contains("The disk is full.", failure.Message);
                string[] temps = Directory.GetFiles(folder, "settings.json.*.tmp");
                Assert.Single(temps);
                Assert.Equal("{\"new\":true}\n", File.ReadAllText(temps[0]));
                Assert.Contains(temps[0], failure.Message);
            }
        }

        [Fact]
        public void Row01_Byte_range_locked_target_preserves_old_target_and_kept_temp_across_all_save_paths()
        {
            string oldText = new string('A', 200000);
            string newText = new string('B', 300000);
            byte[] oldBytes = Encoding.ASCII.GetBytes(oldText);
            byte[] newBytes = Encoding.ASCII.GetBytes(newText);

            // 1. CadSettingsFile.ReplacingText with byte-range lock at offset 4096.
            string dir1 = Path.Combine(_root, "row01-brl-replacing");
            Directory.CreateDirectory(dir1);
            string path1 = Path.Combine(dir1, "plan.json");
            File.WriteAllBytes(path1, oldBytes);

            using (var holder = new FileStream(path1, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                holder.Lock(4096, 4096);
                try
                {
                    IOException ex = Assert.Throws<IOException>(() =>
                        CadSettingsFile.ReplacingText(path1, newText, new UTF8Encoding(false))
                    );
                    string[] temps = Directory.GetFiles(dir1, "plan.json.*.tmp");
                    Assert.Single(temps);
                    Assert.Contains(temps[0], ex.Message);
                    Assert.Contains("left unchanged", ex.Message, StringComparison.OrdinalIgnoreCase);
                    Assert.Equal(newBytes, File.ReadAllBytes(temps[0]));
                }
                finally
                {
                    holder.Unlock(4096, 4096);
                }
            }

            Assert.Equal(oldBytes, File.ReadAllBytes(path1));

            // 2. CadDrawingFile.WriteAtomically (keepBackup: false, lock from 0) and (keepBackup: true, lock from 4096).
            foreach (bool keepBackup in new[] { false, true })
            {
                string dir2 = Path.Combine(_root, keepBackup ? "row01-brl-dwg-bak" : "row01-brl-dwg-nobak");
                Directory.CreateDirectory(dir2);
                string path2 = Path.Combine(dir2, "plan.dxf");
                File.WriteAllBytes(path2, oldBytes);
                long offset = keepBackup ? 4096 : 0;

                using (var holder = new FileStream(path2, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                {
                    holder.Lock(offset, 4096);
                    try
                    {
                        IOException ex = Assert.Throws<IOException>(() =>
                            CadDrawingFile.WriteAtomically(
                                path2,
                                tmp => File.WriteAllBytes(tmp, newBytes),
                                keepBackup: keepBackup
                            )
                        );
                        string[] temps = Directory.GetFiles(dir2, "plan.dxf.*.tmp");
                        Assert.Single(temps);
                        Assert.Contains(temps[0], ex.Message);
                        Assert.Equal(newBytes, File.ReadAllBytes(temps[0]));
                    }
                    finally
                    {
                        holder.Unlock(offset, 4096);
                    }
                }

                Assert.Equal(oldBytes, File.ReadAllBytes(path2));
            }

            // 3. 2-argument and 3-argument CadSettingsFile.Replace followed by CadSettingsFile.Discard (as CadWorkbook calls it).
            foreach (bool useThreeArg in new[] { false, true })
            {
                string dir3 = Path.Combine(_root, useThreeArg ? "row01-brl-rep3" : "row01-brl-rep2");
                Directory.CreateDirectory(dir3);
                string path3 = Path.Combine(dir3, "book.xlsx");
                string temp3 = CadSettingsFile.TempName(path3);
                File.WriteAllBytes(path3, oldBytes);
                File.WriteAllBytes(temp3, newBytes);

                using (var holder = new FileStream(path3, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                {
                    holder.Lock(4096, 4096);
                    try
                    {
                        IOException ex = Assert.Throws<IOException>(() =>
                        {
                            try
                            {
                                if (useThreeArg)
                                {
                                    CadSettingsFile.Replace(temp3, path3, () => { });
                                }
                                else
                                {
                                    CadSettingsFile.Replace(temp3, path3);
                                }
                            }
                            finally
                            {
                                CadSettingsFile.Discard(temp3);
                            }
                        });

                        Assert.Contains(temp3, ex.Message);
                        Assert.True(
                            File.Exists(temp3),
                            "Discard after a failed Replace must keep the temporary copy named in the exception."
                        );
                        Assert.Equal(newBytes, File.ReadAllBytes(temp3));
                    }
                    finally
                    {
                        holder.Unlock(4096, 4096);
                    }
                }

                Assert.Equal(oldBytes, File.ReadAllBytes(path3));
            }

            // 4. Regression check: unlocked FileShare.ReadWrite (S4) still succeeds via copy-over with no temp left,
            //    and FileShare.None (S2) leaves old file intact with no temp left.
            string dir4 = Path.Combine(_root, "row01-s4-s2");
            Directory.CreateDirectory(dir4);
            string path4 = Path.Combine(dir4, "shared.json");
            File.WriteAllBytes(path4, oldBytes);

            using (new FileStream(path4, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                CadSettingsFile.ReplacingText(path4, newText, new UTF8Encoding(false));
            }

            Assert.Equal(newBytes, File.ReadAllBytes(path4));
            Assert.Empty(Directory.GetFiles(dir4, "shared.json.*.tmp"));

            using (new FileStream(path4, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.Throws<IOException>(() =>
                    CadSettingsFile.ReplacingText(path4, oldText, new UTF8Encoding(false))
                );
            }

            Assert.Equal(newBytes, File.ReadAllBytes(path4));
            Assert.Empty(Directory.GetFiles(dir4, "shared.json.*.tmp"));
        }

        [Fact]
        public void Row01_Byte_range_lock_past_written_and_truncated_range_still_allows_save()
        {
            string oldText = new string('A', 200000);
            string newText = new string('B', 300000);
            byte[] oldBytes = Encoding.ASCII.GetBytes(oldText);
            byte[] newBytes = Encoding.ASCII.GetBytes(newText);

            // 1. CadSettingsFile.ReplacingText with lock at 1,000,000 (past max(200k, 300k)).
            string dir1 = Path.Combine(_root, "row01-highlock-replacing");
            Directory.CreateDirectory(dir1);
            string path1 = Path.Combine(dir1, "plan.json");
            File.WriteAllBytes(path1, oldBytes);

            using (var holder = new FileStream(path1, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                holder.Lock(1000000, 4096);
                try
                {
                    CadSettingsFile.ReplacingText(path1, newText, new UTF8Encoding(false));
                }
                finally
                {
                    holder.Unlock(1000000, 4096);
                }
            }

            Assert.Equal(newBytes, File.ReadAllBytes(path1));
            Assert.Empty(Directory.GetFiles(dir1, "plan.json.*.tmp"));

            // 2. CadDrawingFile.WriteAtomically (with and without backup) with lock at 1,000,000.
            foreach (bool keepBackup in new[] { false, true })
            {
                string dir2 = Path.Combine(_root, keepBackup ? "row01-highlock-dwg-bak" : "row01-highlock-dwg-nobak");
                Directory.CreateDirectory(dir2);
                string path2 = Path.Combine(dir2, "plan.dxf");
                File.WriteAllBytes(path2, oldBytes);

                using (var holder = new FileStream(path2, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                {
                    holder.Lock(1000000, 4096);
                    try
                    {
                        CadDrawingFile.WriteAtomically(
                            path2,
                            tmp => File.WriteAllBytes(tmp, newBytes),
                            keepBackup: keepBackup
                        );
                    }
                    finally
                    {
                        holder.Unlock(1000000, 4096);
                    }
                }

                Assert.Equal(newBytes, File.ReadAllBytes(path2));
                Assert.Empty(Directory.GetFiles(dir2, "plan.dxf.*.tmp"));
            }

            // 3. CadSettingsFile.Replace followed by Discard with lock at 1,000,000.
            string dir3 = Path.Combine(_root, "row01-highlock-rep");
            Directory.CreateDirectory(dir3);
            string path3 = Path.Combine(dir3, "book.xlsx");
            string temp3 = CadSettingsFile.TempName(path3);
            File.WriteAllBytes(path3, oldBytes);
            File.WriteAllBytes(temp3, newBytes);

            using (var holder = new FileStream(path3, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                holder.Lock(1000000, 4096);
                try
                {
                    try
                    {
                        CadSettingsFile.Replace(temp3, path3);
                    }
                    finally
                    {
                        CadSettingsFile.Discard(temp3);
                    }
                }
                finally
                {
                    holder.Unlock(1000000, 4096);
                }
            }

            Assert.Equal(newBytes, File.ReadAllBytes(path3));
            Assert.False(File.Exists(temp3));
        }

        // Row #2
        [Fact]
        public void Row02_RefClose_Save_uses_atomic_replace_when_xref_is_held_with_FileShare_Read_and_Delete()
        {
            string folder = Path.Combine(_root, "row02a");
            Directory.CreateDirectory(folder);
            string xrefPath = Path.Combine(folder, "site.dxf");
            DxfDatabase site = CadTemplate.CreateMetric();
            site.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            CadDrawingFile.Save(site, xrefPath);

            DxfDatabase hostDb = CadTemplate.CreateMetric();
            hostDb.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(1000, 0, 0), hostDb.AttachXref(".\\site.dxf", "SITE"))
            );
            string hostPath = Path.Combine(folder, "host.dxf");
            hostDb.Save(hostPath);

            CadDocument host = CadDocument.Open(hostPath);

            try
            {
                CadCommandSession session = Session(host);
                session.Tolerance = Tolerance.Default;
                Run(session, "REFEDIT", P(1050, 0), Enter);
                Assert.NotNull(host.RefEdit);
                Run(session, "MOVE", P(1050, 0), Enter, P(0, 0), P(0, 50));

                // Atomic File.Replace succeeds while a reader holds FileShare.Read | FileShare.Delete;
                // non-atomic File.Copy fails with IOException.
                using (new FileStream(xrefPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                {
                    Run(session, "REFCLOSE", "Save");
                }

                Assert.Null(host.RefEdit);
            }
            finally
            {
                host.Xrefs.Dispose();
            }

            DxfDatabase reloaded = CadDrawingFile.Open(xrefPath);
            DxfLine moved = Assert.Single(reloaded.ModelSpace.OfType<DxfLine>());
            Near(new GeoPoint3(0, 50, 0), moved.StartPoint);
        }

        [Fact]
        public void Row02_RefClose_Save_works_when_xref_path_exceeds_220_characters_on_net48()
        {
            string deep = _root;

            while (deep.Length < 210)
            {
                deep = Path.Combine(deep, "xref_subfolder_segment");
            }

            Directory.CreateDirectory(CadSettingsFile.LongDirectoryIfNeeded(deep));
            string xrefPath = Path.Combine(deep, "site.dxf");
            Assert.True(xrefPath.Length >= 215 && xrefPath.Length < 250, "Length=" + xrefPath.Length);

            DxfDatabase site = CadTemplate.CreateMetric();
            site.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            CadDrawingFile.Save(site, xrefPath);

            DxfDatabase hostDb = CadTemplate.CreateMetric();
            hostDb.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(1000, 0, 0), hostDb.AttachXref(".\\site.dxf", "SITE"))
            );
            string hostPath = Path.Combine(deep, "host.dxf");
            CadDrawingFile.Save(hostDb, hostPath);

            CadDocument host = CadDocument.Open(hostPath);

            try
            {
                CadCommandSession session = Session(host);
                session.Tolerance = Tolerance.Default;
                Run(session, "REFEDIT", P(1050, 0), Enter);
                Assert.NotNull(host.RefEdit);
                Run(session, "REFCLOSE", "Save");
                Assert.Null(host.RefEdit);
            }
            finally
            {
                host.Xrefs.Dispose();
            }
        }

        // Row #3
        [Fact]
        public void Row03_SaveAs_and_Open_succeed_on_paths_over_260_characters_for_dxf_and_dwg()
        {
            string deep = _root;

            while (deep.Length < 255)
            {
                deep = Path.Combine(deep, "long_path_segment_12345");
            }

            Directory.CreateDirectory(CadSettingsFile.LongDirectoryIfNeeded(deep));
            string longDxf = deep + "\\plan_long.dxf";
            string longDwg = deep + "\\plan_long.dwg";
            Assert.True(longDxf.Length >= 265, "DXF path length: " + longDxf.Length);
            Assert.True(longDwg.Length >= 265, "DWG path length: " + longDwg.Length);

            CadDocument dxfDoc = MakeDrawing("LONG_DXF");
            dxfDoc.SaveAs(longDxf, null, keepBackup: true);
            dxfDoc.SaveAs(longDxf, null, keepBackup: true);

            Assert.False(CadDrawingFile.IsDwg(longDxf));

            CadDocument reopenedDxf = CadDocument.Open(longDxf);
            reopenedDxf.Xrefs.Dispose();
            Assert.Single(reopenedDxf.Database.ModelSpace.OfType<DxfDBText>());

            CadDocument dwgDoc = MakeDrawing("LONG_DWG");
            dwgDoc.SaveAs(longDwg, null, keepBackup: true);
            dwgDoc.SaveAs(longDwg, null, keepBackup: true);

            Assert.True(CadDrawingFile.IsDwg(longDwg));

            CadDocument reopenedDwg = CadDocument.Open(longDwg);
            reopenedDwg.Xrefs.Dispose();
            Assert.Single(reopenedDwg.Database.ModelSpace.OfType<DxfDBText>());

            // Verify WriteAtomicallyWithReplace uses the \\?\ extended prefix for target when >= 260 chars
            // so saves work even on Windows machines where LongPathsEnabled is 0.
            string seenTarget = null;
            CadDrawingFile.WriteAtomicallyWithReplace(
                longDxf,
                temp => File.WriteAllText(temp, "UPDATED"),
                keepBackup: false,
                (temp, target) =>
                {
                    seenTarget = target;
                    CadSettingsFile.Replace(temp, target);
                }
            );
            Assert.NotNull(seenTarget);
            Assert.StartsWith(@"\\?\", seenTarget, StringComparison.Ordinal);
        }

        [Fact]
        public void Row03_SaveAs_through_a_junction_to_a_235_char_target_succeeds_and_clears_IsModified()
        {
            string targetDir = _root;

            while (targetDir.Length < 224)
            {
                targetDir = Path.Combine(targetDir, "junc_dir_segment_1234");
            }

            Directory.CreateDirectory(targetDir);
            string junction = Path.Combine(_root, "j");
            CreateJunction(junction, targetDir);

            string throughJunction = Path.Combine(junction, "plan.dxf");
            string realTarget = Path.Combine(targetDir, "plan.dxf");
            Assert.True(realTarget.Length >= 225 && realTarget.Length < 260, "Real target len=" + realTarget.Length);

            CadDocument doc = MakeDrawing("FIRST");
            doc.SaveAs(throughJunction, null, keepBackup: false);
            Assert.False(doc.IsModified);

            CadCommandSession session = Session(doc);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Assert.True(doc.IsModified);
            doc.SaveAs(throughJunction, null, keepBackup: true);
            Assert.False(doc.IsModified);

            Run(session, "LINE", P(0, 5), P(10, 5), Enter);
            doc.SaveAs(throughJunction, null, keepBackup: false);
            Assert.False(doc.IsModified);
        }

        // Row #4
        [Fact]
        public void Row04_QSave_on_read_only_drawing_reports_friendly_message_instead_of_unhandled_error()
        {
            string folder = Path.Combine(_root, "row04");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "ro-plan.dxf");

            MakeDrawing("ORIGINAL").SaveAs(path);
            byte[] originalBytes = File.ReadAllBytes(path);
            File.SetAttributes(path, FileAttributes.ReadOnly);

            try
            {
                CadDocument doc = CadDocument.Open(path);

                try
                {
                    CadCommandSession session = Session(doc);
                    Run(session, "LINE", P(0, 0), P(10, 0), Enter);

                    Run(session, "QSAVE");

                    Assert.False(session.IsRunning);
                    Assert.DoesNotContain(session.History, line =>
                        line.StartsWith("*Error*", StringComparison.Ordinal)
                    );
                    Assert.Contains(session.History, line => line.StartsWith("Cannot save ", StringComparison.Ordinal));
                    Assert.Equal(originalBytes, File.ReadAllBytes(path));
                }
                finally
                {
                    doc.Xrefs.Dispose();
                }
            }
            finally
            {
                File.SetAttributes(path, FileAttributes.Normal);
            }
        }

        // Row #7
        [Theory]
        [InlineData("CON.dxf")]
        [InlineData("NUL.dxf")]
        [InlineData("PRN.dwg")]
        [InlineData("AUX.dwg")]
        [InlineData("COM1.dxf")]
        [InlineData("LPT1.dwg")]
        public void Row07_IsDwg_and_Open_reject_reserved_Windows_device_names(string reservedName)
        {
            string path = Path.Combine(_root, reservedName);

            Assert.Throws<ArgumentException>(() => CadDrawingFile.IsDwg(path));
            Assert.Throws<ArgumentException>(() => CadDocument.Open(path));
        }

        [Fact]
        public void Row07_SaveAs_and_SvgOut_reject_reserved_Windows_device_names_before_writing()
        {
            string folder = Path.Combine(_root, "row07");
            Directory.CreateDirectory(folder);

            CadDocument doc = MakeDrawing("TEST");
            CadCommandSession session = Session(doc);
            Run(session, "FILEDIA", "0");

            string conDwg = Path.Combine(folder, "CON.dwg");
            Run(session, "SAVEAS", "2018", conDwg);
            Assert.False(session.IsRunning);
            Assert.Contains(session.History, line =>
                line.IndexOf("Cannot save", StringComparison.OrdinalIgnoreCase) >= 0
                || line.IndexOf("Invalid file name", StringComparison.OrdinalIgnoreCase) >= 0
                || line.IndexOf("Path does not exist", StringComparison.OrdinalIgnoreCase) >= 0
            );
            Assert.Empty(Directory.GetFiles(folder));

            string nulSvg = Path.Combine(folder, "NUL.svg");
            Run(session, "SVGOUT", nulSvg);
            Assert.Contains("Invalid file name.", session.History);
        }

        [Fact]
        public void Row07_Open_allows_existing_reserved_name_disk_file_while_Save_still_refuses_it()
        {
            string folder = Path.Combine(_root, "row07-existing");
            Directory.CreateDirectory(folder);

            string plainDwg = Path.Combine(folder, "plain.dwg");
            string plainDxf = Path.Combine(folder, "plain.dxf");
            MakeDrawing("AUX_DWG").SaveAs(plainDwg);
            MakeDrawing("COM1_DXF").SaveAs(plainDxf);

            string auxDwg = Path.Combine(folder, "aux.dwg");
            string com1Dxf = Path.Combine(folder, "com1.dxf");
            File.Move(plainDwg, auxDwg);
            File.Move(plainDxf, com1Dxf);

            // Existing ordinary files with reserved stems (permitted on Windows 11) must probe and open cleanly.
            Assert.Equal(CadFileProbe.Exists, CadPaths.ProbeFile(auxDwg));
            Assert.Equal(CadFileProbe.Exists, CadPaths.ProbeFile(com1Dxf));
            Assert.True(CadDrawingFile.IsDwg(auxDwg));
            Assert.False(CadDrawingFile.IsDwg(com1Dxf));

            CadDocument openedDwg = CadDocument.Open(auxDwg);
            openedDwg.Xrefs.Dispose();
            Assert.Single(openedDwg.Database.ModelSpace.OfType<DxfDBText>());

            CadDocument openedDxf = CadDocument.Open(com1Dxf);
            openedDxf.Xrefs.Dispose();
            Assert.Single(openedDxf.Database.ModelSpace.OfType<DxfDBText>());

            CadDocument recoveredDxf = CadRecovery.Open(com1Dxf, out _);
            recoveredDxf.Xrefs.Dispose();
            Assert.Single(recoveredDxf.Database.ModelSpace.OfType<DxfDBText>());

            // Saving to a reserved name is still refused unconditionally (matching AutoCAD 2021).
            Assert.Throws<ArgumentException>(() => CadDrawingFile.Save(openedDwg.Database, auxDwg));
            Assert.Throws<ArgumentException>(() => CadDrawingFile.Save(openedDxf.Database, com1Dxf));
        }
    }
}
