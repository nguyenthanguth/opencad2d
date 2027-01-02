using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using GeometryHelper;
using OpenCAD2D.Updates;

namespace OpenCAD2D.Wpf
{
    /// <summary>A row of About OpenCAD2D: what it tells and its value, <c>Product</c> and <c>OpenCAD2D 5.1.0</c>.</summary>
    public sealed class AboutRow
    {
        internal AboutRow(string name, string value)
        {
            Name = name;
            Value = value;
        }

        /// <summary>Gets what the row tells.</summary>
        public string Name { get; }

        /// <summary>Gets its value.</summary>
        public string Value { get; }
    }

    /// <summary>
    /// About OpenCAD2D, which ABOUT and the Help menu show: the version of the app, of GeometryHelper, of .NET and of Windows,
    /// the licence, and the whole text of the licence and the third-party notices. Copy puts the rows as <c>name: value</c>
    /// lines and the whole text on the clipboard.
    /// </summary>
    public sealed class AboutViewModel : ObservableObject
    {
        private static readonly Lazy<string> Notices = new Lazy<string>(() =>
            Embedded("OpenCAD2D.Wpf.LICENSE.txt").TrimEnd('\n')
            + "\n\n"
            + Embedded("OpenCAD2D.Wpf.THIRD-PARTY-NOTICES.md").TrimEnd('\n')
        );

        private static readonly Lazy<string> Flowed = new Lazy<string>(() => Flow(Notices.Value));

        private readonly Action<string> _write;
        private bool _isCopied;

        /// <summary>Makes the window's view model.</summary>
        /// <param name="writeClipboardText">How Copy writes the clipboard; null where nothing does.</param>
        public AboutViewModel(Action<string> writeClipboardText)
        {
            _write = writeClipboardText;
            Version windows = WindowsVersion();
            Rows = new[]
            {
                new AboutRow(CadTexts.Get("ui.about.product"), "OpenCAD2D " + UpdateVersion.Current),
                // not translated: names
                new AboutRow(CadTexts.Get("ui.about.geometry-library"), "GeometryHelper " + LibraryVersion()),
                new AboutRow(
                    ".NET",
                    RuntimeInformation
                        .FrameworkDescription.Replace(".NET Framework ", string.Empty)
                        .Replace(".NET ", "") + (Environment.Is64BitProcess ? ", 64-bit" : ", 32-bit")
                ),
                // Windows 11 calls itself 10.0 still: its builds start at 22000.
                // not translated: names
                new AboutRow("Windows", "Windows " + (windows.Build >= 22000 ? "11" : "10") + ", " + windows),
                new AboutRow(CadTexts.Get("ui.about.licence"), CadTexts.Get("ui.about.mit-free-for-any-use")),
            };
        }

        /// <summary>Gets the title: <c>About OpenCAD2D</c>.</summary>
        public string Title => CadTexts.Get("ui.about.title.about-opencad2d");

        /// <summary>Gets the versions and the licence.</summary>
        public IReadOnlyList<AboutRow> Rows { get; }

        /// <summary>Gets the licence and the third-party notices, whole, as the files hold them.</summary>
        public string Text => Notices.Value;

        /// <summary>
        /// Gets <see cref="Text"/> as the window's list shows it: the files wrap their prose by hand at about 78 letters,
        /// wider than the list, so such a line is joined to the next and the list wraps it once.
        /// </summary>
        public string ListText => Flowed.Value;

        /// <summary>Gets what Copy puts on the clipboard: a <c>name: value</c> line for each row, an empty line and <see cref="Text"/>.</summary>
        public string CopyText =>
            string.Join("\r\n", Rows.Select(r => r.Name + ": " + r.Value)) + "\r\n\r\n" + Text.Replace("\n", "\r\n");

        /// <summary>Gets whether the last Copy reached the clipboard, which the window says beside the button for two seconds.</summary>
        public bool IsCopied
        {
            get => _isCopied;
            private set => Set(ref _isCopied, value);
        }

        /// <summary>Gets or sets how a clipboard held by another program is told of; null for nowhere.</summary>
        internal Action<string> Tell { get; set; }

        /// <summary>Copy: puts <see cref="CopyText"/> on the clipboard.</summary>
        public void Copy() => IsCopied = _write != null && CadWindowsClipboard.Write(_write, CopyText, Tell);

        /// <summary>Takes away the word that the text was copied.</summary>
        public void ForgetCopied() => IsCopied = false;

        // A line of prose of 60 letters or more goes on in the next where that one starts with a letter, a quote or a bracket:
        // not a heading, a line set in, a list, a table or a fence.
        private static string Flow(string text)
        {
            string[] lines = text.Split('\n');
            var flowed = new StringBuilder(text.Length);

            for (int i = 0; i < lines.Length; i++)
            {
                flowed.Append(lines[i]);

                if (i + 1 == lines.Length)
                {
                    break;
                }

                string next = lines[i + 1];
                bool goesOn =
                    lines[i].Length >= 60
                    && !lines[i].StartsWith("#", StringComparison.Ordinal)
                    && next.Length > 0
                    && (char.IsLetter(next[0]) || next[0] == '"' || next[0] == '(');
                flowed.Append(goesOn ? ' ' : '\n');
            }

            return flowed.ToString();
        }

        private static string Embedded(string name)
        {
            using (Stream stream = typeof(AboutViewModel).Assembly.GetManifestResourceStream(name))
            using (var reader = new StreamReader(stream))
            {
                return reader.ReadToEnd().Replace("\r\n", "\n");
            }
        }

        // The informational version of GeometryHelper.dll is its version and the commit it was built from, 15.0.0+9f07….
        private static string LibraryVersion()
        {
            Assembly library = typeof(Tolerance).Assembly;
            string told = library.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

            if (told == null)
            {
                return library.GetName().Version.ToString(3);
            }

            int plus = told.IndexOf('+');
            return plus < 0
                ? told
                : told.Substring(0, plus) + " (" + told.Substring(plus + 1, Math.Min(8, told.Length - plus - 1)) + ")";
        }

        // Environment.OSVersion says 6.2 on .NET Framework in a program with no manifest; the description of the runtime does not.
        private static Version WindowsVersion()
        {
            string description = RuntimeInformation.OSDescription.Trim();
            string last = description.Substring(description.LastIndexOf(' ') + 1);
            return Version.TryParse(last, out Version version)
                ? new Version(version.Major, version.Minor, Math.Max(0, version.Build))
                : new Version(10, 0, 0);
        }
    }
}
