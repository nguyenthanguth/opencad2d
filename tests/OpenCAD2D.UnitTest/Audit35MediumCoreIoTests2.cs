using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Plugins;
using OpenCAD2D.Share;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit35 MEDIUM Core findings (#20, #21, #22, #23, #24, #25).
    /// </summary>
    public sealed class Audit35MediumCoreIoTests2 : IDisposable
    {
        private readonly string _root = Path.Combine(
            Path.GetTempPath(),
            "oc2d-a35med2-" + Guid.NewGuid().ToString("N")
        );

        public Audit35MediumCoreIoTests2()
        {
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            try
            {
                foreach (string file in Directory.GetFiles(_root, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        File.SetAttributes(file, FileAttributes.Normal);
                    }
                    catch { }
                }

                Directory.Delete(_root, true);
            }
            catch { }
        }

        private sealed class NullPluginLoader : CadPluginLoader
        {
            public override bool CanUnload => false;

            public override IReadOnlyList<System.Reflection.Assembly> Load(
                string name,
                IReadOnlyList<string> files,
                string probeFolder
            ) => Array.Empty<System.Reflection.Assembly>();

            public override void Unload(IReadOnlyList<System.Reflection.Assembly> assemblies) { }
        }

        // Row #20
        [Fact]
        public void Row20_SaveAs_failure_restores_TDUPDATE_and_SaveDate_field()
        {
            string folder = Path.Combine(_root, "row20");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "fields.dxf");

            DxfDatabase db = CadTemplate.CreateMetric();
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
                Contents = "x",
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument doc = CadDocument.From(db);
            doc.SaveAs(path);

            // Set an older $TDUPDATE and attach a SaveDate field evaluated with an older date.
            const string oldJulian = "2450000.25";
            doc.Database.SetHeader("$TDUPDATE", new DxfTypedValue(40, oldJulian));
            var ctx = new CadFieldContext(doc)
            {
                Now = new DateTime(1995, 10, 9, 12, 0, 0),
                Culture = CultureInfo.InvariantCulture,
            };
            Assert.True(CadFields.Set(mtext, "%<\\AcVar SaveDate \\f \"yyyy-MM-dd\">%", ctx));
            string beforeUpdate = doc.Database.GetHeader("$TDUPDATE")[0].Value?.ToString();
            string beforeField = mtext.Contents;

            File.SetAttributes(path, FileAttributes.ReadOnly);

            try
            {
                Assert.Throws<UnauthorizedAccessException>(() => doc.SaveAs(path));

                Assert.Equal(beforeUpdate, doc.Database.GetHeader("$TDUPDATE")[0].Value?.ToString());
                Assert.Equal(beforeField, mtext.Contents);
            }
            finally
            {
                File.SetAttributes(path, FileAttributes.Normal);
            }
        }

        [Fact]
        public void Row20_SaveAs_failure_restores_table_date_field_and_attribute_field_record_when_words_stay_same()
        {
            string folder = Path.Combine(_root, "row20-table-att");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "fields-table-att.dxf");

            DxfDatabase db = CadTemplate.CreateMetric();
            var table = new DxfTable(new GeoPoint3(0, 0, 0), 2, 2, 10.0, 20.0);
            db.ModelSpace.AppendEntity(table);

            var block = new DxfBlockTableRecord { Name = "TITLEBLK" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            var attDef = new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "init", "YEAR", "Year", null)
            {
                Height = 2.5,
            };
            block.AppendEntity(attDef);

            var insert = new DxfBlockReference(new GeoPoint3(50, 0, 0), block);
            db.ModelSpace.AppendEntity(insert);
            var attRef = new DxfAttributeReference();
            attRef.SetAttributeFromBlock(attDef, insert.BlockTransform);
            insert.AttributeCollection.AppendAttribute(attRef);

            CadDocument doc = CadDocument.From(db);
            doc.SaveAs(path);

            // Pick a different calendar day in the same year so \AcVar Date \f "yyyy" produces the exact same shown text
            // during SaveAs (Update returns false) while its stored FIELD date record changes unless undone.
            DateTime now = DateTime.Now;
            DateTime sameYearDifferentDay =
                now.Month == 1 && now.Day == 1
                    ? new DateTime(now.Year, 12, 31, 12, 0, 0)
                    : new DateTime(now.Year, 1, 1, 12, 0, 0);
            var sameYearCtx = new CadFieldContext(doc)
            {
                Now = sameYearDifferentDay,
                Culture = CultureInfo.InvariantCulture,
            };

            // Table cell uses \AcVar Date (independent of $TDUPDATE) so re-evaluating on failure would not restore "1995-10-09".
            CadEditResult inserted = CadTableEditor.InsertField(
                doc,
                table.Handle,
                0,
                0,
                "%<\\AcVar Date \\f \"yyyy-MM-dd\">%"
            );
            Assert.True(inserted.Succeeded);
            table.SetFieldValue(0, 0, "1995-10-09");
            Assert.True(CadFields.Set(attRef, "%<\\AcVar Date \\f \"yyyy\">%", sameYearCtx));

            string beforeTableCell = table.GetValue(0, 0, 0) as string;
            string beforeAttText = attRef.TextString;
            string beforeAttRecord = StoredFieldDateHex(db, attRef);
            Assert.Equal("1995-10-09", beforeTableCell);
            Assert.Equal(now.Year.ToString(CultureInfo.InvariantCulture), beforeAttText);
            Assert.False(string.IsNullOrEmpty(beforeAttRecord));

            File.SetAttributes(path, FileAttributes.ReadOnly);

            try
            {
                Assert.Throws<UnauthorizedAccessException>(() => doc.SaveAs(path));

                Assert.Equal(beforeTableCell, table.GetValue(0, 0, 0) as string);
                Assert.Equal(beforeAttText, attRef.TextString);
                Assert.Equal(beforeAttRecord, StoredFieldDateHex(db, attRef));
            }
            finally
            {
                File.SetAttributes(path, FileAttributes.Normal);
            }
        }

        private static string StoredFieldDateHex(DxfDatabase db, DxfEntity entity)
        {
            DxfField child = entity.GetField().GetChildren()[0];

            using (var ms = new MemoryStream())
            {
                db.Save(ms);
                string[] lines = Encoding.UTF8.GetString(ms.ToArray()).Replace("\r\n", "\n").Split('\n');
                bool inChild = false;
                bool inValue = false;

                for (int i = 0; i + 1 < lines.Length; i += 2)
                {
                    string code = lines[i].Trim();
                    string val = lines[i + 1].Trim();

                    if (code == "0")
                    {
                        if (inChild)
                        {
                            break;
                        }

                        inValue = false;
                    }
                    else if (code == "5" && string.Equals(val, child.Handle, StringComparison.OrdinalIgnoreCase))
                    {
                        inChild = true;
                    }
                    else if (inChild && code == "7" && val == "ACFD_FIELD_VALUE")
                    {
                        inValue = true;
                    }
                    else if (inChild && inValue && code == "310")
                    {
                        return val;
                    }
                }
            }

            return string.Empty;
        }

        // Row #21
        [Fact]
        public void Row21_GlobalSettings_SaveChanged_does_not_overwrite_when_on_disk_file_cannot_be_read()
        {
            string folder = Path.Combine(_root, "row21");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "settings.json");

            var initial = new GlobalSettings { AutosaveMinutes = 5, AutoComplete = true };
            initial.Save(path);

            GlobalSettings session = GlobalSettings.Load(path);
            session.AutosaveMinutes = 12;

            // Another process updates settings.json on disk, then holds a write-share-only handle
            // (so Load fails to read it while a blind File.Copy overwrite would succeed and clobber AutoComplete=false).
            var other = GlobalSettings.Load(path);
            other.AutoComplete = false;
            other.Save(path);

            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Write))
            {
                Assert.Throws<IOException>(() => session.SaveChanged(path));
            }

            GlobalSettings after = GlobalSettings.Load(path);
            Assert.False(
                after.AutoComplete,
                "Other process's setting must not be clobbered when on-disk file was unreadable."
            );
        }

        // Row #22
        [Fact]
        public void Row22_CadToolPalettes_Load_handles_invalid_path_and_roundtrips_xml_control_chars()
        {
            // 1. Invalid path characters must not throw from Load (which promises never throwing).
            CadToolPalettes fromBad = CadToolPalettes.Load(@"C:\bad|path\palettes.json");
            Assert.NotNull(fromBad);

            // 2. XML 1.0 control characters (\u0001) saved by ToJson must load back without tripping XmlException / .bad.
            string folder = Path.Combine(_root, "row22");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "tool-palettes.json");

            var palettes = new CadToolPalettes();
            var palette = new CadToolPalette("Custom");
            CadTool tool = CadTool.ForCommand("MyLine", "LINE");
            tool.Description = "Desc\u0001WithControl";
            palette.Add(tool);
            palettes.Add(palette);
            palettes.Save(path);

            CadToolPalettes loaded = CadToolPalettes.Load(path);
            Assert.Single(loaded.Palettes);
            Assert.Equal("Desc\u0001WithControl", loaded.Palettes[0].Tools[0].Description);
            Assert.False(File.Exists(path + ".bad"));
        }

        // Row #23
        [Fact]
        public async Task Row23_ShareInstaller_InstallAsync_wraps_invalid_folder_in_ShareException()
        {
            string sha = new string('a', 64);
            string json =
                "{\"slug\":\"demo\",\"name\":\"Demo\",\"kind\":\"lisp\",\"version\":{\"number\":\"1.0.0\"},"
                + "\"files\":[{\"name\":\"a.lsp\",\"size\":4,\"sha256\":\""
                + sha
                + "\",\"url\":\"https://opencad2d.com/api/files/a.lsp\"}]}";
            ShareTool tool = ShareTool.Parse(json, ShareLink.Site, "demo");

            using (var http = new System.Net.Http.HttpClient())
            {
                var client = new ShareClient(http, ShareLink.Site);
                await Assert.ThrowsAsync<ShareException>(() =>
                    ShareInstaller.InstallAsync(client, tool, @"C:\bad|folder\demo", null, CancellationToken.None)
                );
            }
        }

        [Fact]
        public async Task Row23_ShareInstaller_lock_excludes_concurrent_install_when_parent_is_created_in_between()
        {
            string parent = Path.Combine(_root, "row23-race-parent");
            string target = Path.Combine(parent, "demo-tool");

            // Install A starts before parent exists; parent is then created while A still holds the lock.
            using (
                FileStream lockA = await ShareInstaller.AcquireFolderLockAsync(
                    target,
                    CancellationToken.None,
                    timeoutMilliseconds: 500
                )
            )
            {
                Directory.CreateDirectory(parent);

                // Install B must contend on the exact same lock file and time out instead of acquiring a second lock.
                ShareException blocked = await Assert.ThrowsAsync<ShareException>(() =>
                    ShareInstaller.AcquireFolderLockAsync(target, CancellationToken.None, timeoutMilliseconds: 200)
                );
                Assert.Contains("did not finish in time", blocked.Message, StringComparison.OrdinalIgnoreCase);
            }

            // Once A releases the lock, B acquires it immediately.
            using (
                FileStream lockB = await ShareInstaller.AcquireFolderLockAsync(
                    target,
                    CancellationToken.None,
                    timeoutMilliseconds: 500
                )
            )
            {
                Assert.NotNull(lockB);
            }
        }

        // Row #24
        [Fact]
        public void Row24_CadTransmittal_Write_allows_source_open_for_writing_and_leaves_no_empty_folder_on_failure()
        {
            string folder = Path.Combine(_root, "row24");
            Directory.CreateDirectory(folder);
            string drawing = Path.Combine(folder, "sheet.dxf");
            CadDocument.From(CadTemplate.CreateMetric()).SaveAs(drawing);
            string attach = Path.Combine(folder, "schedule.txt");
            File.WriteAllText(attach, "DATA");

            var transmittal = new CadTransmittal(drawing, null, null);
            IReadOnlyList<CadTransmittalFile> files = transmittal.Gather(null);
            string zipOk = Path.Combine(folder, "out", "pkg.zip");

            // 1. Source drawing held open with write access and ReadWrite | Delete sharing must still transmit.
            using (new FileStream(drawing, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
            {
                CadTransmittalResult result = transmittal.Write(files, zipOk);
                Assert.True(File.Exists(zipOk));
                Assert.True(result.ZipSize > 0);
            }

            // 2. When a source file is deleted after Collect, writing into nested new output folders must leave none behind.
            File.Delete(drawing);
            string nestedParent = Path.Combine(folder, "nested-parent");
            string newOutDir = Path.Combine(nestedParent, "should-not-remain");
            string zipFail = Path.Combine(newOutDir, "fail.zip");

            Assert.ThrowsAny<IOException>(() =>
            {
                transmittal.Write(files, zipFail);
            });
            Assert.False(
                Directory.Exists(newOutDir),
                "Output leaf folder should not be left empty when transmittal fails."
            );
            Assert.False(
                Directory.Exists(nestedParent),
                "Created parent folder should not be left empty when transmittal fails."
            );
        }

        // Row #25
        [Fact]
        public void Row25_CadPluginManager_reports_settings_error_without_logging_fake_plugin_load()
        {
            string folder = Path.Combine(_root, "row25");
            Directory.CreateDirectory(folder);
            string pluginsDir = Path.Combine(folder, "Plugins");
            Directory.CreateDirectory(pluginsDir);
            string settingsPath = Path.Combine(folder, "plugins.json");
            File.WriteAllText(settingsPath, "{\"startup\":[],\"trusted\":[]}\n");
            File.SetAttributes(settingsPath, FileAttributes.ReadOnly);

            try
            {
                using (
                    var manager = new CadPluginManager(
                        new NullPluginLoader(),
                        pluginsDir,
                        settingsPath,
                        Path.Combine(folder, "shadow")
                    )
                )
                {
                    string notified = null;
                    manager.SettingsSaveFailed += (s, msg) => notified = msg;
                    string trustedDir = Path.Combine(folder, "trusted-sub");
                    Directory.CreateDirectory(trustedDir);

                    manager.AddTrustedFolder(trustedDir);

                    Assert.NotNull(manager.LastSettingsError);
                    Assert.Contains(
                        "could not be saved",
                        manager.LastSettingsError,
                        StringComparison.OrdinalIgnoreCase
                    );
                    Assert.Equal(manager.LastSettingsError, notified);
                    Assert.DoesNotContain(manager.Log, entry => entry.Action == CadPluginAction.Load);
                }
            }
            finally
            {
                File.SetAttributes(settingsPath, FileAttributes.Normal);
            }
        }
    }
}
