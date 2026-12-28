using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace OpenCAD2D.Converter
{
    /// <summary>A folder of a test's own, with nothing taken from the folders above it, removed at the end.</summary>
    internal sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Root = Path.Combine(Path.GetTempPath(), "opencad2d-converter-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        public string Root { get; }

        public string Input => Path.Combine(Root, "tool");

        public string Output => Path.Combine(Root, "copy");

        /// <summary>Writes a file below the folder, with LF endings as given.</summary>
        public string Write(string relative, string text) => Write(relative, new UTF8Encoding(false).GetBytes(text));

        public string Write(string relative, byte[] bytes)
        {
            string path = Path.Combine(Root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, bytes);
            return path;
        }

        public string Read(string relative) => File.ReadAllText(Path.Combine(Root, relative));

        public bool Has(string relative) => File.Exists(Path.Combine(Root, relative));

        /// <summary>The names and contents of everything below a folder, to see that nothing was written there.</summary>
        public string Fingerprint(string relative)
        {
            string folder = Path.Combine(Root, relative);
            var text = new StringBuilder();
            foreach (
                string path in Directory
                    .EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories)
                    .OrderBy(p => p, StringComparer.Ordinal)
            )
            {
                text.Append(path).Append(' ');
                if (File.Exists(path))
                {
                    text.Append(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))))
                        .Append(' ')
                        .Append(File.GetLastWriteTimeUtc(path).Ticks);
                }

                text.Append('\n');
            }

            return text.ToString();
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, true);
            }
            catch (IOException)
            {
                // A build server of dotnet may still hold a file; what is left is in the temporary folder.
            }
            catch (UnauthorizedAccessException) { }
        }
    }
}
