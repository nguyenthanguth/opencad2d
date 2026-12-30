using System;
using System.IO;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// SCRIPT with a name that has no folder, as AutoCAD 2021 looks for it at LEGACYCODESEARCH 0: on the support path, neither
    /// in the current folder nor in the drawing's ("zz.scr": Can't find file.); at 1 in both as well.
    /// </summary>
    public sealed class BareScriptNameTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "c80-script-" + Guid.NewGuid().ToString("N")
        );
        private readonly string _current = "c80cwd" + Guid.NewGuid().ToString("N") + ".scr";

        public BareScriptNameTests()
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(Path.Combine(_folder, "beside.scr"), "_.LINE\n0,0\n5,5\n\n");
            File.WriteAllText(Path.Combine(Directory.GetCurrentDirectory(), _current), "_.LINE\n0,0\n5,5\n\n");
        }

        public void Dispose()
        {
            File.Delete(Path.Combine(Directory.GetCurrentDirectory(), _current));
            Directory.Delete(_folder, true);
        }

        [Theory]
        [InlineData(true, false, false)]
        [InlineData(true, true, true)]
        [InlineData(false, false, false)]
        [InlineData(false, true, true)]
        public void AScriptIsFoundBesideTheDrawingOrInTheCurrentFolder_OnlyAtLegacyCodeSearch1(
            bool besideDrawing,
            bool legacy,
            bool runs
        )
        {
            string path = Path.Combine(_folder, "a.dxf");
            new GeometryHelper.Dxf.DxfDatabase("AC1032").Save(path);
            CadDocument document = CadDocument.Open(path);
            CadCommandSession session = Session(document);
            session.LoadSecurity.LegacyCodeSearch = legacy;
            string name = besideDrawing ? "beside" : Path.GetFileNameWithoutExtension(_current);

            session.FeedLine("SCRIPT");
            session.FeedLine(name);

            Assert.True(runs == (document.Database.ModelSpace.Count == 1), string.Join(" | ", session.History));
            Assert.Equal(
                !runs,
                session.History[session.History.Count - 1].EndsWith(": Can't find file.", StringComparison.Ordinal)
            );
        }

        [Fact]
        public void AScriptOfTheSupportPath_IsRunByItsBareName()
        {
            CadDocument document = CadDocument.From(new GeometryHelper.Dxf.DxfDatabase("AC1032"), "a.dxf");
            CadCommandSession session = Session(document);
            document.SupportFolders = new[] { _folder };

            session.FeedLine("SCRIPT");
            session.FeedLine("beside");

            Assert.Equal(1, document.Database.ModelSpace.Count);
        }
    }
}
