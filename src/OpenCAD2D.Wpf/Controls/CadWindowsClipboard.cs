using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The Windows clipboard as the presenter's (<see cref="ICadClipboard"/>): objects go under the private format
    /// <see cref="CadClipboardData.Format"/>, so that any copy of the app reads them, and their words as Unicode text, which
    /// every other app reads; text another app put there comes back as text, and a picture as the bytes of a PNG; the objects AutoCAD
    /// copied come back as the bytes of its own format (<c>AutoCAD.r</c> and the number of its release), which PASTECLIP reads. Windows may hold the clipboard for a moment for
    /// another app: each call tries a few times before it gives up (5 tries 20 ms apart, under a quarter of a second), and a
    /// read that gives up is logged and reads as empty, a write that gives up is logged and refused, never thrown as a COMException.
    /// A program that watches the clipboard asks the app that set it for the text, and the app answers only while its
    /// thread takes messages, so every wait between tries answers them.
    /// </summary>
    public sealed class CadWindowsClipboard : ICadClipboard, ICadClipboardSourceProbe
    {
        private const int Tries = 5;

        /// <summary>What the user is told when another program keeps the clipboard and a copy was given up.</summary>
        internal const string BusyMessage = "The clipboard is in use by another program: try again.";

        private readonly Action<DataObject> _write;
        private readonly Func<IDataObject> _readObject;

        /// <summary>The wait between the tries of the flush, as the clipboard of WPF has it.</summary>
        private const int FlushWait = 100;

        private const int FlushTries = 10;

        /// <summary>PM_NOREMOVE | PM_QS_SENDMESSAGE: look at no queue but the messages other threads and programs send.</summary>
        private const uint SentMessagesOnly = 0x00200000;

        [StructLayout(LayoutKind.Sequential)]
        private struct Message
        {
            public IntPtr Window;
            public uint Id;
            public IntPtr WParam;
            public IntPtr LParam;
            public uint Time;
            public int X;
            public int Y;
        }

        [DllImport("ole32.dll")]
        private static extern int OleFlushClipboard();

        [DllImport("user32.dll")]
        private static extern bool PeekMessage(out Message message, IntPtr window, uint min, uint max, uint remove);

        /// <summary>Makes the clipboard of Windows.</summary>
        public CadWindowsClipboard()
            : this(SetAndFlush, Clipboard.GetDataObject) { }

        /// <summary>Makes the clipboard over the way the data object is put on the real one, which a test replaces.</summary>
        /// <param name="write">Puts the data object on the clipboard; it throws a COMException where another app holds the clipboard.</param>
        internal CadWindowsClipboard(Action<DataObject> write)
            : this(write, Clipboard.GetDataObject) { }

        /// <summary>Makes the clipboard over test seams for writing and reading the data object, never touching the real Windows clipboard.</summary>
        /// <param name="write">Puts the data object on the clipboard.</param>
        /// <param name="readObject">Gets the clipboard's data object.</param>
        internal CadWindowsClipboard(Action<DataObject> write, Func<IDataObject> readObject)
        {
            _write = write;
            _readObject = readObject;
        }

        /// <inheritdoc/>
        /// <exception cref="InvalidOperationException">Another program kept the clipboard in use through every try: nothing was copied.</exception>
        public void SetData(CadClipboardData data)
        {
            if (data == null)
            {
                return;
            }

            var dataObject = new DataObject();
            string format = data.ToFormat();

            if (format != null)
            {
                dataObject.SetData(CadClipboardData.Format, format);
            }

            if (data.Text != null)
            {
                dataObject.SetData(DataFormats.UnicodeText, data.Text);
            }

            if (!Retry(() => _write(dataObject)))
            {
                throw new InvalidOperationException(BusyMessage);
            }
        }

        /// <inheritdoc/>
        public CadClipboardData GetData()
        {
            CadClipboardData read = null;
            Retry(() =>
            {
                IDataObject held = _readObject();

                if (held == null)
                {
                    read = null;
                    return;
                }

                string format = held.GetDataPresent(CadClipboardData.Format)
                    ? held.GetData(CadClipboardData.Format) as string
                    : null;
                string text = held.GetDataPresent(DataFormats.UnicodeText)
                    ? held.GetData(DataFormats.UnicodeText) as string
                    : null;
                read = CadClipboardData.FromFormat(format, string.IsNullOrEmpty(text) ? null : text);

                // Objects copied in AutoCAD, which comes second to the app's own: the bytes of its format, read by PASTECLIP.
                if (read == null || !read.HasObjects)
                {
                    byte[] autoCad = AutoCadBytesOf(held);

                    if (autoCad != null)
                    {
                        read = new CadClipboardData(null, read?.Text, autoCad: autoCad);
                    }
                }

                // A picture another app copied, taken as a PNG, which PASTECLIP pastes where there are no objects and no text; it is
                // read beside AutoCAD's objects too, as AutoCAD's Paste Special offers it, and PASTECLIP falls back on it where
                // AutoCAD's temporary drawing is gone.
                if (read == null || (!read.HasObjects && (read.Text == null || read.AutoCad != null)))
                {
                    byte[] picture = PictureOf(held);

                    if (picture != null)
                    {
                        read = new CadClipboardData(null, read?.Text, picture: picture, autoCad: read?.AutoCad);
                    }
                }
            });

            return read;
        }

        /// <summary>
        /// Reads only whether the clipboard holds <see cref="CadClipboardData.Format"/> and its source header, never
        /// reading plain text, the DXF body or any bitmap picture.
        /// </summary>
        internal string GetObjectsSource()
        {
            string source = null;
            Retry(() =>
            {
                IDataObject held = _readObject();

                if (held == null || !held.GetDataPresent(CadClipboardData.Format))
                {
                    source = null;
                    return;
                }

                string format = held.GetData(CadClipboardData.Format) as string;
                source = CadClipboardData.SourceFromFormat(format);
            });

            return source;
        }

        string ICadClipboardSourceProbe.GetObjectsSource() => GetObjectsSource();

        /// <summary>
        /// The bytes of the format AutoCAD put on the clipboard (<c>AutoCAD.r</c> and a release number, the newest of them that
        /// gives any); null where the clipboard holds none. They are only fetched here: <see cref="CadAutoCadClipboard"/> reads them.
        /// A format Windows cannot give is logged and passed over for the next one, never emptying the rest of the clipboard's read.
        /// </summary>
        private static byte[] AutoCadBytesOf(IDataObject held)
        {
            string[] names;

            try
            {
                names = held.GetFormats(false);
            }
            catch (Exception exception) when (IsUnreadable(exception))
            {
                GeometryHelperLog.Debug(
                    "CadWindowsClipboard: the formats on the clipboard could not be listed (" + exception.Message + ")."
                );
                return null;
            }

            foreach (string name in CadAutoCadClipboard.FormatsNewestFirst(names))
            {
                try
                {
                    object data = held.GetData(name, false);

                    if (data is byte[] bytes)
                    {
                        return bytes;
                    }

                    if (data is MemoryStream memory)
                    {
                        return memory.ToArray();
                    }

                    if (data is Stream stream)
                    {
                        using (var copy = new MemoryStream())
                        {
                            stream.CopyTo(copy);
                            return copy.ToArray();
                        }
                    }
                }
                catch (Exception exception) when (IsUnreadable(exception))
                {
                    GeometryHelperLog.Debug(
                        "CadWindowsClipboard: the format " + name + " could not be read (" + exception.Message + ")."
                    );
                }
            }

            return null;
        }

        /// <summary>Whether an exception is one Windows or the data raises for a format it cannot give, as <see cref="PictureOf"/> passes over.</summary>
        private static bool IsUnreadable(Exception exception) =>
            exception is COMException
            || exception is ArgumentException
            || exception is NotSupportedException
            || exception is InvalidOperationException
            || exception is IOException;

        /// <summary>The bitmap the clipboard holds written as a PNG, with its alpha; null where it holds none or Windows cannot give it.</summary>
        private static byte[] PictureOf(IDataObject held)
        {
            try
            {
                if (
                    !held.GetDataPresent(DataFormats.Bitmap)
                    || !(held.GetData(DataFormats.Bitmap) is BitmapSource image)
                )
                {
                    return null;
                }

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));

                using (var memory = new MemoryStream())
                {
                    encoder.Save(memory);
                    return memory.ToArray();
                }
            }
            catch (Exception exception)
                when (exception is COMException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is InvalidOperationException
                    || exception is IOException
                )
            {
                GeometryHelperLog.Debug(
                    "CadWindowsClipboard: the picture on the clipboard could not be read (" + exception.Message + ")."
                );
                return null;
            }
        }

        /// <summary>
        /// Puts plain text on the clipboard as every other app reads it, trying again while another app holds the
        /// clipboard; false, logged, where it stayed busy. Null is taken as empty text.
        /// </summary>
        internal static bool TrySetText(string text) => Retry(() => SetText(text));

        /// <summary>
        /// Puts plain text on the clipboard in one try, as every other app reads it; a COMException where another app holds the
        /// clipboard, for <see cref="Write"/> to try again. Null is taken as empty text.
        /// </summary>
        internal static void SetText(string text) =>
            SetAndFlush(new DataObject(DataFormats.UnicodeText, text ?? string.Empty));

        /// <summary>
        /// Copies text through the way a window puts it on the clipboard, trying again while another app holds it (5 tries, under a
        /// quarter of a second in all), and where it stays held tells the user in words and goes on: a copy that cannot be made
        /// is never an error box.
        /// </summary>
        /// <param name="write">How the text is put on the clipboard; it throws a COMException while another app holds it.</param>
        /// <param name="text">The text to copy.</param>
        /// <param name="tell">Where the user is told (the command line); null for nowhere.</param>
        /// <returns>True where the text was copied; false, with <see cref="BusyMessage"/> told, where it was not.</returns>
        internal static bool Write(Action<string> write, string text, Action<string> tell)
        {
            if (Retry(() => write(text)))
            {
                return true;
            }

            tell?.Invoke(BusyMessage);
            return false;
        }

        /// <summary>The text on the clipboard in one try; a COMException where another app holds the clipboard, null where there is none.</summary>
        internal static string GetText() => Clipboard.ContainsText() ? Clipboard.GetText() : null;

        /// <summary>
        /// Reads text through the way a window reads the clipboard, trying again while another app holds it (5 tries, under a
        /// quarter of a second in all), and where it stays held tells the user in words and reads nothing: a paste that cannot be
        /// made is never an error box.
        /// </summary>
        /// <param name="read">How the text is read from the clipboard; it throws a COMException while another app holds it.</param>
        /// <param name="tell">Where the user is told (the command line); null for nowhere.</param>
        /// <param name="text">The text read, or null where the clipboard held none or stayed busy.</param>
        /// <returns>True where the clipboard was read (even if it held no text); false, with <see cref="BusyMessage"/> told, where it stayed busy.</returns>
        internal static bool Read(Func<string> read, Action<string> tell, out string text)
        {
            string held = null;

            if (Retry(() => held = read()))
            {
                text = held;
                return true;
            }

            text = null;
            tell?.Invoke(BusyMessage);
            return false;
        }

        /// <summary>The text on the clipboard, trying again while another app holds it; null where there is none or it stayed busy.</summary>
        internal static string TryGetText()
        {
            string text = null;
            Retry(() => text = GetText());
            return text;
        }

        /// <summary>
        /// <c>Clipboard.SetDataObject(data, true)</c>, written out so that the waits answer the messages sent to this thread:
        /// the clipboard is set, then flushed (the data leaves the app, so that it stays on the clipboard after the app is
        /// closed) until Windows lets the flush open the clipboard. A program that watches the clipboard holds it open while
        /// it asks this thread for the text, so a flush that only slept never got in, where one that answers does at the
        /// second try, about 100 ms later.
        /// </summary>
        private static void SetAndFlush(DataObject data) =>
            SetAndFlush(data, d => Clipboard.SetDataObject(d, false), OleFlushClipboard, Wait);

        /// <summary>
        /// <see cref="SetAndFlush(DataObject)"/> over the clipboard set, flush and message-pumping waits, which a test replaces
        /// so it never touches the real Windows clipboard.
        /// </summary>
        internal static void SetAndFlush(
            DataObject data,
            Action<DataObject> setDataObject,
            Func<int> flush,
            Action<int> wait
        )
        {
            setDataObject(data);

            for (int i = 1; ; i++)
            {
                int result = flush();

                if (result >= 0)
                {
                    return;
                }

                if (i == FlushTries)
                {
                    Marshal.ThrowExceptionForHR(result);
                }

                wait(FlushWait);
            }
        }

        /// <summary>Waits the given milliseconds, answering what other programs send to this thread while it does.</summary>
        private static void Wait(int milliseconds)
        {
            var clock = Stopwatch.StartNew();

            do
            {
                PeekMessage(out _, IntPtr.Zero, 0, 0, SentMessagesOnly);
                Thread.Sleep(2);
            } while (clock.ElapsedMilliseconds < milliseconds);
        }

        /// <summary>
        /// Runs a clipboard call, trying it again a few times when Windows reports the clipboard held by another app
        /// (CLIPBRD_E_CANT_OPEN comes as a COMException); true when it went through, false, logged, when it stayed busy.
        /// </summary>
        internal static bool Retry(Action action)
        {
            for (int i = 1; ; i++)
            {
                try
                {
                    action();
                    return true;
                }
                catch (COMException exception) when (i < Tries)
                {
                    GeometryHelperLog.Debug(
                        "CadWindowsClipboard: the clipboard was busy (" + exception.Message + "), tried again."
                    );
                    Wait(20);
                }
                catch (COMException exception)
                {
                    GeometryHelperLog.Warn("CadWindowsClipboard: the clipboard stayed busy.", exception);
                    return false;
                }
            }
        }
    }
}
