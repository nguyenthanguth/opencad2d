using System;
using System.IO;
using System.Security;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Guards <see cref="Path"/> calls over user-typed text or DXF fields against <see cref="ArgumentException"/> and
    /// <see cref="PathTooLongException"/> on .NET Framework 4.8.
    /// </summary>
    internal static class ViewModelPaths
    {
        internal static bool IsPathRooted(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            try
            {
                return Path.IsPathRooted(path);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        internal static string GetExtension(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }

            try
            {
                return Path.GetExtension(path);
            }
            catch (ArgumentException)
            {
                return string.Empty;
            }
        }

        internal static bool HasExtension(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            try
            {
                return Path.HasExtension(path);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        internal static string GetFileName(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }

            try
            {
                return Path.GetFileName(path);
            }
            catch (ArgumentException)
            {
                return path;
            }
        }

        internal static string GetFileNameWithoutExtension(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }

            try
            {
                return Path.GetFileNameWithoutExtension(path);
            }
            catch (ArgumentException)
            {
                return path;
            }
        }

        internal static string GetDirectoryName(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }

            try
            {
                return Path.GetDirectoryName(path) ?? string.Empty;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is PathTooLongException)
            {
                return string.Empty;
            }
        }

        internal static string ChangeExtension(string path, string extension)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }

            try
            {
                return Path.ChangeExtension(path, extension);
            }
            catch (ArgumentException)
            {
                return path;
            }
        }

        internal static string Combine(string path1, string path2)
        {
            try
            {
                return Path.Combine(path1 ?? string.Empty, path2 ?? string.Empty);
            }
            catch (ArgumentException)
            {
                return string.Empty;
            }
        }

        internal static string TryFullPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            try
            {
                return Path.GetFullPath(path);
            }
            catch (Exception ex)
                when (ex is ArgumentException
                    || ex is NotSupportedException
                    || ex is PathTooLongException
                    || ex is SecurityException
                )
            {
                return null;
            }
        }
    }
}
