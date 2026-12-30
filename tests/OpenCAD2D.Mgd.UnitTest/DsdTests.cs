using System;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using OpenCAD2D.PlottingServices;
using Xunit;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>DsdData, DsdEntry and DsdEntryCollection, held to what AutoCAD 2021 answered in accoreconsole.</summary>
    public sealed class DsdTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "dsdt" + Guid.NewGuid().ToString("N"));

        public DsdTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        private string At(string name) => Path.Combine(_folder, name);

        private static DsdData Data(params DsdEntry[] entries)
        {
            var sheets = new DsdEntryCollection();
            entries.ToList().ForEach(e => sheets.Add(e));
            var data = new DsdData
            {
                SheetType = SheetType.MultiPdf,
                DestinationName = "C:\\p\\out.pdf",
                ProjectPath = "C:\\p",
                LogFilePath = "C:\\p\\publish.log",
                NoOfCopies = 1,
            };
            data.SetDsdEntryCollection(sheets);
            return data;
        }

        [Fact]
        public void ANewList_HoldsWhatAutoCADsHolds()
        {
            var data = new DsdData();
            Assert.Equal(SheetType.SingleDwf, data.SheetType);
            Assert.Equal((0, 1, 0), (data.NoOfCopies, data.MajorVersion, data.MinorVersion));
            Assert.True(data.PromptForDwfName);
            Assert.False(data.IsSheetSet || data.IsHomogeneous || data.PlotStampOn);
            Assert.Equal(string.Empty, data.DestinationName + data.ProjectPath + data.Password + data.LogFilePath);
            Assert.Empty(data.GetDsdEntryCollection());
            Assert.Empty(data.UnrecognizedDataSectionNames);
            var entry = new DsdEntry { Nps = null, Title = null };
            Assert.Equal(string.Empty, entry.Nps + entry.Title + entry.DwgName + entry.OriginalSheetPath);
        }

        [Fact]
        public void TheCollection_CopiesWhatItIsGivenAndGivesItsOwn()
        {
            var sheets = new DsdEntryCollection();
            var entry = new DsdEntry { Title = "a" };
            Assert.Equal(0, sheets.Add(entry));
            entry.Title = "changed";
            Assert.Equal("a", sheets[0].Title);
            sheets[0].Title = "b";
            Assert.Equal("b", sheets[0].Title);
            var data = new DsdData();
            data.SetDsdEntryCollection(sheets);
            data.GetDsdEntryCollection().Clear();
            sheets.Clear();
            Assert.Equal("b", data.GetDsdEntryCollection()[0].Title);

            sheets.RemoveAt(0);
            Assert.Throws<InvalidOperationException>(() => sheets[0]);
            Assert.Throws<ArgumentOutOfRangeException>(() => sheets[-1]);
            Assert.Throws<ArgumentOutOfRangeException>(() => sheets.Insert(1, entry));
            Assert.Throws<ArgumentOutOfRangeException>(() => sheets.RemoveAt(3));
            Assert.Throws<NullReferenceException>(() => sheets.Add(null));

            DsdData copy = data.Copy();
            copy.SheetSetName = "other";
            Assert.Equal(string.Empty, data.SheetSetName);
            Assert.Single(copy.GetDsdEntryCollection());
            Assert.Null(data.Clone());
        }

        [Fact]
        public void AListWritten_IsAutoCADsText()
        {
            DsdData data = Data(
                new DsdEntry
                {
                    DwgName = "C:\\p\\a.dwg",
                    Layout = "One",
                    Title = "a-One",
                },
                new DsdEntry
                {
                    DwgName = "rel.dwg",
                    Layout = "L",
                    Title = "rel",
                }
            );
            data.Password = "secret";
            data.SetUnrecognizedData("MySection", "k=v\r\nk2=v2\r\n");
            data.SetUnrecognizedData("B", "a line with no sign");
            data.SetUnrecognizedData("MySection", "k3=v3");
            data.WriteDsd(At("w.dsd"));

            // The bytes of AutoCAD 2021's WriteDsd of the same list, the password left out as it leaves it.
            string expected = string.Join(
                "\r\n",
                "[DWF6Version]",
                "Ver=1",
                "[DWF6MinorVersion]",
                "MinorVer=1",
                "[DWF6Sheet:a-One]",
                "DWG=C:\\p\\a.dwg",
                "Layout=One",
                "Setup=",
                "OriginalSheetPath=",
                "Has Plot Port=0",
                "Has3DDWF=0",
                "[DWF6Sheet:rel]",
                "DWG=rel.dwg",
                "Layout=L",
                "Setup=",
                "OriginalSheetPath=",
                "Has Plot Port=0",
                "Has3DDWF=0",
                "[Target]",
                "Type=6",
                "DWF=C:\\p\\out.pdf",
                "OUT=C:\\p",
                "PWD=",
                "[MySection]",
                "k=v",
                "k2=v2",
                "k3=v3",
                "[AutoCAD Block Data]",
                "IncludeBlockInfo=0",
                "BlockTmplFilePath=",
                "[SheetSet Properties]",
                "IsSheetSet=FALSE",
                "IsHomogeneous=FALSE",
                "SheetSet Name=",
                "NoOfCopies=1",
                "PlotStampOn=FALSE",
                "ViewFile=FALSE",
                "JobID=0",
                "SelectionSetName=",
                "AcadProfile=",
                "CategoryName=",
                "LogFilePath=C:\\p\\publish.log",
                "IncludeLayer=FALSE",
                "LineMerge=FALSE",
                "CurrentPrecision=",
                "PromptForDwfName=TRUE",
                "PwdProtectPublishedDWF=FALSE",
                "PromptForPwd=FALSE",
                "RepublishingMarkups=FALSE",
                "PublishSheetSetMetadata=FALSE",
                "PublishSheetMetadata=FALSE",
                "3DDWFOptions=0 0",
                string.Empty
            );
            Assert.Equal(expected, File.ReadAllText(At("w.dsd")));
        }

        [Fact]
        public void AListRead_HasEveryMemberUnknownKeysKeptAndNamesInOtherLanguages()
        {
            DsdData data = Data(
                new DsdEntry
                {
                    DwgName = "C:\\p\\bản vẽ.dwg",
                    Layout = "Mặt bằng 図",
                    Title = "Tầng 1",
                    Nps = "Big",
                    NpsSourceDwg = "C:\\p\\b.dwg",
                }
            );
            data.CategoryName = "cat";
            data.SheetSetName = "bộ é";
            data.IsSheetSet = data.IsHomogeneous = data.PlotStampOn = true;
            data.SelectionSetName = "sel";
            data.NoOfCopies = 3;
            data.PromptForDwfName = false;
            data.WriteDsd(At("u.dsd"));
            Assert.Contains("\\U+56F3", File.ReadAllText(At("u.dsd")));

            // A key and a section of another program.
            string text = File.ReadAllText(At("u.dsd"), System.Text.Encoding.Latin1)
                .Replace("PWD=\r\n", "PWD=abc\r\nMore=1\r\n[PdfOptions]\r\nIncludeHyperlinks=TRUE\r\n");
            File.WriteAllText(At("u.dsd"), text, System.Text.Encoding.Latin1);
            var read = new DsdData();
            read.SetUnrecognizedData("Old", "a=1");
            read.ReadDsd(At("u.dsd"));

            DsdEntry sheet = read.GetDsdEntryCollection()[0];
            Assert.Equal(
                ("Tầng 1", "C:\\p\\bản vẽ.dwg", "Mặt bằng 図", "Big", "C:\\p\\b.dwg"),
                (sheet.Title, sheet.DwgName, sheet.Layout, sheet.Nps, sheet.NpsSourceDwg)
            );
            Assert.Equal(
                ("cat", "bộ é", "sel", 3, SheetType.MultiPdf, "C:\\p\\out.pdf", "C:\\p", "C:\\p\\publish.log"),
                (
                    read.CategoryName,
                    read.SheetSetName,
                    read.SelectionSetName,
                    read.NoOfCopies,
                    read.SheetType,
                    read.DestinationName,
                    read.ProjectPath,
                    read.LogFilePath
                )
            );
            Assert.True(read.IsSheetSet && read.IsHomogeneous && read.PlotStampOn && !read.PromptForDwfName);
            Assert.Equal((1, 1, string.Empty), (read.MajorVersion, read.MinorVersion, read.Password));
            Assert.Equal(new[] { "PdfOptions" }, read.UnrecognizedDataSectionNames.Cast<string>());
            Assert.Equal(new[] { "IncludeHyperlinks=TRUE" }, read.UnrecognizedDataSections.Cast<string>());
            read.WriteDsd(At("again.dsd"));
            string again = File.ReadAllText(At("again.dsd"), System.Text.Encoding.Latin1);
            Assert.Contains("More=1\r\n", again);
            Assert.Contains("[PdfOptions]\r\nIncludeHyperlinks=TRUE\r\n", again);
        }

        [Fact]
        public void SheetsOfOneTitle_AreOneSectionInAFile_AsAutoCADWritesThem()
        {
            DsdData data = Data(
                new DsdEntry { Title = "t", Layout = "One" },
                new DsdEntry { Title = "t", Layout = "Two" }
            );
            data.WriteDsd(At("d.dsd"));
            var read = new DsdData();
            read.ReadDsd(At("d.dsd"));
            Assert.Equal("Two", Assert.Single(read.GetDsdEntryCollection().Cast<DsdEntry>()).Layout);
            Assert.Equal(2, data.GetDsdEntryCollection().Count);
        }

        [Fact]
        public void AFileThatIsNoListOrCannotBeWritten_IsRefused()
        {
            var data = new DsdData();
            File.WriteAllText(At("junk.dsd"), "hello\r\n");

            foreach (string file in new[] { At("no.dsd"), At("junk.dsd"), string.Empty, null })
            {
                Assert.Throws<InvalidOperationException>(() => data.ReadDsd(file));
            }

            Assert.Throws<InvalidOperationException>(() => data.WriteDsd(At("nofolder\\a.dsd")));
            Assert.Throws<InvalidOperationException>(() => data.WriteDsd(null));
            Assert.Throws<ArgumentException>(() =>
                data.SetUnrecognizedData(new StringCollection { "a", "b" }, new StringCollection { "c=1" })
            );

            // AutoCAD 2021 reads a list of a [Target] alone.
            File.WriteAllText(At("t.dsd"), "[Target]\r\nType=5\r\n");
            data.ReadDsd(At("t.dsd"));
            Assert.Equal(SheetType.SinglePdf, data.SheetType);
        }
    }
}
