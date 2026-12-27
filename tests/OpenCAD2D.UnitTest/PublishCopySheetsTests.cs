using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Copy Selected Sheets of the Publish list: each copy named as AutoCAD 2021 names it, <c>name-Copy(1)</c> (its resource
    /// string <c>%s-Copy(%d)</c>), just below its original, with the original's page setup and then one of its own.
    /// </summary>
    public sealed class PublishCopySheetsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "drawing",
            "uia-tests",
            Guid.NewGuid().ToString("N")
        );

        public PublishCopySheetsTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        private CadDocument Plan()
        {
            string path = Path.Combine(_folder, "Plan.dxf");
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), path);
            CadLayouts.Add(document, "Second", "ISO A3", true);
            CadSpace space = document.Spaces.Single(s => s.Name == "Second");
            Assert.True(CadPlotSettings.Read(document, space).SaveAsPageSetup(document, "A3 sheet").Succeeded);
            document.SaveAs(path);
            return document;
        }

        private static CadPublishSheet Sheet(CadPublishList list, string name) =>
            list.Sheets.Single(s => s.Name == name);

        private static string[] Names(CadPublishList list) => list.Sheets.Select(s => s.Name).ToArray();

        [Fact]
        public void EachCopyStandsBelowItsOriginalUnderTheNameAutoCadGives()
        {
            var list = new CadPublishList(Plan());
            list.AddCurrentDrawing();

            // Given out of order and one twice: the list's own order is kept and each is copied once.
            CadPublishSheet second = Sheet(list, "Plan-Second");
            CadPublishSheet model = Sheet(list, "Plan-Model");
            var copies = list.Copy(new[] { second, model, second });

            Assert.Equal(new[] { "Plan-Model-Copy(1)", "Plan-Second-Copy(1)" }, copies.Select(c => c.Name));
            Assert.Equal(
                new[] { "Plan-Model", "Plan-Model-Copy(1)", "Plan-Layout1", "Plan-Second", "Plan-Second-Copy(1)" },
                Names(list)
            );
        }

        [Fact]
        public void ACopyOfASheetCopiedAlreadyCountsOn()
        {
            var list = new CadPublishList(Plan());
            list.AddCurrentDrawing();
            CadPublishSheet model = Sheet(list, "Plan-Model");
            list.Copy(new[] { model });
            list.Copy(new[] { model });

            Assert.Equal(
                new[] { "Plan-Model", "Plan-Model-Copy(2)", "Plan-Model-Copy(1)", "Plan-Layout1", "Plan-Second" },
                Names(list)
            );
        }

        [Fact]
        public void ACopyHasThePageSetupOfItsOriginalAndThenItsOwn()
        {
            var list = new CadPublishList(Plan());
            list.AddCurrentDrawing();
            CadPublishSheet original = Sheet(list, "Plan-Second");
            Assert.Null(list.SetPageSetup(original, "A3 sheet"));

            CadPublishSheet copy = Assert.Single(list.Copy(new[] { original }));

            Assert.Equal("A3 sheet", copy.PageSetup);
            Assert.Equal(original.Status, copy.Status);
            Assert.Equal("Second", copy.LayoutName);
            Assert.Same(original.Space, copy.Space);
            Assert.Null(list.SetPageSetup(copy, string.Empty));
            Assert.Equal("A3 sheet", original.PageSetup);
        }

        [Fact]
        public void ASheetListFileKeepsTwoSheetsOfOneLayout()
        {
            CadDocument document = Plan();
            var list = new CadPublishList(document);
            list.AddCurrentDrawing();
            CadPublishSheet original = Sheet(list, "Plan-Second");
            CadPublishSheet copy = Assert.Single(list.Copy(new[] { original }));
            Assert.Null(list.SetPageSetup(copy, "A3 sheet"));
            string file = Path.Combine(_folder, "set.dsd");
            list.Save(file);

            var read = new CadPublishList(document);
            read.Load(file, false);

            Assert.Equal(Names(list), Names(read));
            Assert.Equal(string.Empty, Sheet(read, "Plan-Second").PageSetup);
            Assert.Equal("A3 sheet", Sheet(read, "Plan-Second-Copy(1)").PageSetup);
            Assert.Equal("Second", Sheet(read, "Plan-Second-Copy(1)").LayoutName);
        }

        [Fact]
        public void ASheetNotInTheListIsNotCopied()
        {
            var list = new CadPublishList(Plan());
            list.AddCurrentDrawing();
            CadPublishSheet gone = Sheet(list, "Plan-Model");
            list.Remove(gone);

            Assert.Empty(list.Copy(new[] { gone }));
            Assert.Equal(2, list.Sheets.Count);
            Assert.Throws<ArgumentNullException>(() => list.Copy(null));
        }
    }
}
