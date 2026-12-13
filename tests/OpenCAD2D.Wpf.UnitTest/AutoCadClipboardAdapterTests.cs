using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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

        private static CadWindowsClipboard Over(IDataObject held) => new CadWindowsClipboard(_ => { }, () => held);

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

        private static BitmapSource Picture() =>
            BitmapSource.Create(4, 3, 96, 96, PixelFormats.Bgra32, null, new byte[4 * 3 * 4], 4 * 4);

        [Fact]
        public void APictureBesideAutoCadsObjects_IsKept_SoPasteSpecialOffersIt()
        {
            var held = new DataObject();
            held.SetData("AutoCAD.r22", Record);
            held.SetData(DataFormats.Bitmap, Picture());

            CadClipboardData data = Over(held).GetData();

            Assert.Equal(Record, data.AutoCad);
            Assert.NotNull(data.Picture);
            Assert.True(data.Picture.Length > 0);
            Assert.True(new PasteSpecialViewModel(data).Formats.Single(f => f.Name == "Image (PNG)").IsEnabled);
        }

        [Fact]
        public void APictureBesideWordsAndAutoCadsObjects_AreAllKept()
        {
            var held = new DataObject();
            held.SetData("AutoCAD.r22", Record);
            held.SetData(DataFormats.UnicodeText, "NOTE");
            held.SetData(DataFormats.Bitmap, Picture());

            CadClipboardData data = Over(held).GetData();

            Assert.Equal(Record, data.AutoCad);
            Assert.Equal("NOTE", data.Text);
            Assert.NotNull(data.Picture);
        }

        [Fact]
        public void WordsAndAPictureWithNoAutoCadObjects_ReadAsBefore_TheWordsAlone()
        {
            var held = new DataObject();
            held.SetData(DataFormats.UnicodeText, "NOTE");
            held.SetData(DataFormats.Bitmap, Picture());

            CadClipboardData data = Over(held).GetData();

            Assert.Equal("NOTE", data.Text);
            Assert.Null(data.Picture);
            Assert.Null(data.AutoCad);
        }

        /// <summary>A data object whose AutoCAD.r24 cannot be given, as Windows fails one it cannot render.</summary>
        private sealed class FailingFormat : IDataObject
        {
            private readonly DataObject _inner;
            private readonly Exception _failure;
            private readonly bool _listFails;

            public FailingFormat(DataObject inner, Exception failure, bool listFails = false)
            {
                _inner = inner;
                _failure = failure;
                _listFails = listFails;
            }

            public object GetData(string format) => GetData(format, true);

            public object GetData(string format, bool autoConvert) =>
                format == "AutoCAD.r24" ? throw _failure : _inner.GetData(format, autoConvert);

            public object GetData(Type format) => _inner.GetData(format);

            public bool GetDataPresent(string format) => _inner.GetDataPresent(format);

            public bool GetDataPresent(string format, bool autoConvert) => _inner.GetDataPresent(format, autoConvert);

            public bool GetDataPresent(Type format) => _inner.GetDataPresent(format);

            public string[] GetFormats() => GetFormats(true);

            public string[] GetFormats(bool autoConvert) =>
                _listFails ? throw _failure : _inner.GetFormats(autoConvert);

            public void SetData(object data) => _inner.SetData(data);

            public void SetData(string format, object data) => _inner.SetData(format, data);

            public void SetData(string format, object data, bool autoConvert) =>
                _inner.SetData(format, data, autoConvert);

            public void SetData(Type format, object data) => _inner.SetData(format, data);
        }

        [Theory]
        [InlineData(typeof(COMException))]
        [InlineData(typeof(ArgumentException))]
        [InlineData(typeof(NotSupportedException))]
        [InlineData(typeof(InvalidOperationException))]
        [InlineData(typeof(IOException))]
        public void AFormatThatThrows_IsPassedOverForTheNext_AndTheRestOfTheReadStillGoes(Type failure)
        {
            var inner = new DataObject();
            inner.SetData("AutoCAD.r24", Record);
            inner.SetData("AutoCAD.r22", Record.Take(1100).ToArray());
            inner.SetData(DataFormats.UnicodeText, "NOTE");
            var held = new FailingFormat(inner, (Exception)Activator.CreateInstance(failure));

            CadClipboardData data = Over(held).GetData();

            Assert.Equal(Record.Take(1100).ToArray(), data.AutoCad);
            Assert.Equal("NOTE", data.Text);
        }

        [Fact]
        public void WhereTheFormatsCannotBeListed_TheAutoCadDataIsNone_AndTheWordsAreStillRead()
        {
            var inner = new DataObject();
            inner.SetData(DataFormats.UnicodeText, "NOTE");
            var held = new FailingFormat(inner, new InvalidOperationException("no list"), listFails: true);

            CadClipboardData data = Over(held).GetData();

            Assert.Null(data.AutoCad);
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
