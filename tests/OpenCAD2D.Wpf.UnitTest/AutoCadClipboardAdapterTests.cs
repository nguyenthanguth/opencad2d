using System.IO;
using System.Linq;
using System.Windows;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Windows clipboard's adapter reads the bytes AutoCAD puts under <c>AutoCAD.rNN</c> from a data object of the test's
    /// own (never the real clipboard) and hands them to PASTECLIP; the app's own objects, when held too, come first.
    /// </summary>
    public sealed class AutoCadClipboardAdapterTests
    {
        private static readonly byte[] Record = Enumerable.Range(0, 1120).Select(i => (byte)(i % 251)).ToArray();

        private static CadWindowsClipboard Over(DataObject held) => new CadWindowsClipboard(_ => { }, () => held);

        [Fact]
        public void TheBytesUnderAutoCadRNumber_AreHandedOnAsTheClipboardsAutoCadData()
        {
            var held = new DataObject();
            held.SetData("AutoCAD.r22", Record);

            CadClipboardData data = Over(held).GetData();

            Assert.NotNull(data);
            Assert.Equal(Record, data.AutoCad);
            Assert.False(data.HasObjects);
            Assert.Null(data.Text);
            Assert.Null(data.Picture);
        }

        [Fact]
        public void TheBytesOfAStream_AsWindowsGivesAFormatItDoesNotKnow_AreReadWhole()
        {
            var held = new DataObject();
            held.SetData("AutoCAD.r24", new MemoryStream(Record));

            Assert.Equal(Record, Over(held).GetData().AutoCad);
        }

        [Fact]
        public void TheNewestRelease_IsReadFirst_AndANameWithAnythingAfterTheNumberIsLeftAlone()
        {
            byte[] older = Record.Take(1100).ToArray();
            byte[] embed = Record.Take(1090).ToArray();
            var held = new DataObject();
            held.SetData("AutoCAD.r9", older);
            held.SetData("AutoCAD.r22", Record);
            held.SetData("AutoCAD.r24.Embed", embed);

            Assert.Equal(Record, Over(held).GetData().AutoCad);
        }

        [Fact]
        public void WhereTheNewestGivesNothing_TheNextIsRead()
        {
            var held = new DataObject();
            held.SetData("AutoCAD.r24", (object)"not bytes");
            held.SetData("AutoCAD.r22", Record);

            Assert.Equal(Record, Over(held).GetData().AutoCad);
        }

        [Fact]
        public void WordsBesideAutoCadsObjects_AreKept_AndAPictureDoesNotTakeTheirPlace()
        {
            var held = new DataObject();
            held.SetData("AutoCAD.r22", Record);
            held.SetData(DataFormats.UnicodeText, "NOTE");

            CadClipboardData data = Over(held).GetData();

            Assert.Equal(Record, data.AutoCad);
            Assert.Equal("NOTE", data.Text);
        }

        [Fact]
        public void TheAppsOwnObjects_WinOverAutoCads_WhenBothAreOnTheClipboard()
        {
            string own = new CadClipboardData("  0\nEOF\n", null, "src", "plan.dxf", "Model", 3).ToFormat();
            var held = new DataObject();
            held.SetData("AutoCAD.r22", Record);
            held.SetData(CadClipboardData.Format, own);

            CadClipboardData data = Over(held).GetData();

            Assert.True(data.HasObjects);
            Assert.Null(data.AutoCad);
            Assert.Equal("src", data.Source);
        }

        [Fact]
        public void AClipboardWithNoAutoCadFormat_HasNoAutoCadData()
        {
            var held = new DataObject();
            held.SetData(DataFormats.UnicodeText, "NOTE");
            held.SetData("Object Descriptor", Record);

            CadClipboardData data = Over(held).GetData();

            Assert.Null(data.AutoCad);
            Assert.Equal("NOTE", data.Text);
            Assert.Null(Over(new DataObject()).GetData());
        }

        [Fact]
        public void PasteSpecialOfAutoCadObjects_OffersTheThreePastesOfDrawingEntities()
        {
            var dialog = new PasteSpecialViewModel(new CadClipboardData(null, null, autoCad: Record));

            Assert.Equal("AutoCAD entities", dialog.Source);
            Assert.Equal("PASTECLIP", dialog.Answer);
            Assert.True(dialog.Formats.Single(f => f.Answer == "PASTEBLOCK").IsEnabled);
            Assert.True(dialog.Formats.Single(f => f.Answer == "PASTEORIG").IsEnabled);
            Assert.False(dialog.Formats.Single(f => f.Name == "Image (PNG)").IsEnabled);
        }
    }
}
