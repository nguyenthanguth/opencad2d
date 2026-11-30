using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The folders a test class makes under the temporary folder, each deleted when the class's test ends: a test that makes
    /// a folder of its own leaves nothing behind in the user's %TEMP%.
    /// </summary>
    internal sealed class ScratchFolders : IDisposable
    {
        private readonly List<string> _made = new List<string>();

        /// <summary>Makes an empty folder named from the prefix and a Guid, and gives its path.</summary>
        public string Make(string prefix)
        {
            string folder = Path.Combine(Path.GetTempPath(), prefix + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            _made.Add(folder);
            return folder;
        }

        /// <summary>Deletes every folder made.</summary>
        public void Dispose()
        {
            foreach (string folder in _made)
            {
                Delete(folder);
            }

            _made.Clear();
        }

        /// <summary>
        /// Deletes a folder and all it holds: a junction in it (a loop back to the top, as one test makes) is removed
        /// as the link it is, not followed, read-only files lose their mark, and a file a scanner or watcher still holds
        /// is tried again for about a second. A folder still held after that is left for the next clean of %TEMP%.
        /// </summary>
        /// <param name="folder">The folder; one that is not there is no error.</param>
        public static void Delete(string folder)
        {
            for (int attempt = 0; attempt < 10 && Directory.Exists(folder); attempt++)
            {
                try
                {
                    RemoveLinksAndMarks(new DirectoryInfo(folder));
                    Directory.Delete(folder, true);
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    Thread.Sleep(100);
                }
            }
        }

        private static void RemoveLinksAndMarks(DirectoryInfo folder)
        {
            foreach (FileInfo file in folder.GetFiles())
            {
                if ((file.Attributes & FileAttributes.ReadOnly) != 0)
                {
                    file.Attributes &= ~FileAttributes.ReadOnly;
                }
            }

            foreach (DirectoryInfo sub in folder.GetDirectories())
            {
                if ((sub.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    sub.Delete(false);
                }
                else
                {
                    RemoveLinksAndMarks(sub);
                }
            }
        }
    }
}
