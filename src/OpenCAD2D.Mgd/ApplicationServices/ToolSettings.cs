using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using GeometryHelper;
using OpenCAD2D.Runtime;
using Exception = System.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.ApplicationServices
{
    // What tools keep between runs, as AutoCAD keeps it in the registry of its profile: texts, under sections, in one file of
    // the app's own folder, %AppData%\OpenCAD2D\ToolSettings.json. Read at each call, so that two apps do not undo each other.
    internal static class ToolSettings
    {
        // Set by a test: the user's own settings are not written by one.
        internal static string Folder { get; set; }

        private static string File =>
            Path.Combine(
                Folder
                    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenCAD2D"),
                "ToolSettings.json"
            );

        private static readonly object Gate = new object();

        internal sealed class Section
        {
            public Dictionary<string, Section> Sections { get; set; } = new Dictionary<string, Section>();

            public Dictionary<string, JsonElement> Values { get; set; } = new Dictionary<string, JsonElement>();
        }

        // Names are alike in any case, as those of the registry.
        private static string Find<T>(Dictionary<string, T> among, string name) =>
            among.Keys.FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));

        // One at a time in this app and in every other of the user's: a read, or a read and the write that follows it.
        private static T Alone<T>(Func<T> work)
        {
            lock (Gate)
            {
                using (var shared = new Mutex(false, "OpenCAD2D.ToolSettings"))
                {
                    bool held;

                    try
                    {
                        held = shared.WaitOne(TimeSpan.FromSeconds(5));
                    }
                    catch (AbandonedMutexException)
                    {
                        held = true;
                    }

                    try
                    {
                        return work();
                    }
                    finally
                    {
                        if (held)
                        {
                            shared.ReleaseMutex();
                        }
                    }
                }
            }
        }

        private static bool IsOfTheFile(Exception e) => e is IOException || e is UnauthorizedAccessException;

        private static Runtime.Exception Refused(Exception inner) =>
            new Runtime.Exception(ErrorStatus.FileAccessErr, File + " could not be written: " + inner.Message);

        // A file that cannot be read gives nothing to who reads, and is refused to who writes: what it holds is not written over.
        private static Section Load(bool toWrite)
        {
            string file = File;

            try
            {
                if (System.IO.File.Exists(file))
                {
                    Section root = JsonSerializer.Deserialize<Section>(System.IO.File.ReadAllText(file));

                    if (IsSound(root))
                    {
                        return root;
                    }

                    KeepAside(file, null);
                }
            }
            catch (JsonException exception)
            {
                KeepAside(file, exception);
            }
            catch (Exception exception) when (IsOfTheFile(exception))
            {
                if (toWrite)
                {
                    throw Refused(exception);
                }

                GeometryHelperLog.Warn("OpenCAD2D.Mgd: " + file + " could not be read.", exception);
            }

            return new Section();
        }

        // Kept aside, so that a tool's next write does not lose what it held.
        private static void KeepAside(string file, Exception exception)
        {
            GeometryHelperLog.Warn("OpenCAD2D.Mgd: " + file + " could not be read; it is kept as .bad.", exception);

            try
            {
                System.IO.File.Copy(file, file + ".bad", true);
            }
            catch (Exception refused) when (IsOfTheFile(refused))
            {
                throw Refused(refused);
            }
        }

        // JSON of another shape than what Save writes.
        private static bool IsSound(Section section) =>
            section?.Sections != null
            && section.Values != null
            && section.Sections.Values.All(IsSound)
            && section.Values.Values.All(v =>
                v.ValueKind == JsonValueKind.String
                || (
                    v.ValueKind == JsonValueKind.Array
                    && v.EnumerateArray().All(e => e.ValueKind == JsonValueKind.String)
                )
            );

        private static void Save(Section root)
        {
            string file = File;
            string fresh = file + "." + Environment.ProcessId + ".tmp";

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                System.IO.File.WriteAllText(fresh, JsonSerializer.Serialize(root));
                System.IO.File.Move(fresh, file, true);
            }
            catch (Exception exception) when (IsOfTheFile(exception))
            {
                try
                {
                    System.IO.File.Delete(fresh);
                }
                catch (Exception left) when (IsOfTheFile(left))
                {
                    GeometryHelperLog.Warn("OpenCAD2D.Mgd: " + fresh + " was left behind.", left);
                }

                throw Refused(exception);
            }
        }

        private static Section Walk(Section root, IEnumerable<string> path, bool make)
        {
            Section at = root;

            foreach (string name in path)
            {
                string key = Find(at.Sections, name);

                if (key != null)
                {
                    at = at.Sections[key];
                }
                else if (make)
                {
                    Section made = new Section();
                    at.Sections[name] = made;
                    at = made;
                }
                else
                {
                    return null;
                }
            }

            return at;
        }

        internal static bool Exists(IReadOnlyList<string> path) => Alone(() => Walk(Load(false), path, false) != null);

        // Writes only where a section is new, so that one there is opened in a file that cannot be written.
        internal static void Make(IReadOnlyList<string> path) =>
            Alone(() =>
            {
                if (Walk(Load(false), path, false) == null)
                {
                    Section root = Load(true);
                    Walk(root, path, true);
                    Save(root);
                }

                return true;
            });

        // A string, a string[], or null where nothing is kept under the name.
        internal static object Read(IReadOnlyList<string> path, string name) =>
            Alone(() =>
            {
                Section at = Walk(Load(false), path, false);
                string key = at == null ? null : Find(at.Values, name);

                if (key == null)
                {
                    return null;
                }

                JsonElement value = at.Values[key];
                return value.ValueKind == JsonValueKind.Array
                    ? value.EnumerateArray().Select(e => e.GetString()).ToArray()
                    : (object)value.GetString();
            });

        internal static void Write(IReadOnlyList<string> path, string name, object value) =>
            Alone(() =>
            {
                Section root = Load(true);
                Section at = Walk(root, path, true);
                string key = Find(at.Values, name);

                if (key != null)
                {
                    at.Values.Remove(key);
                }

                at.Values[name] = JsonSerializer.SerializeToElement(value, value.GetType());
                Save(root);
                return true;
            });

        internal static void Delete(IReadOnlyList<string> path, string name, bool section) =>
            Alone(() =>
            {
                Section root = Load(true);
                Section at = Walk(root, path, false);
                string key =
                    at == null ? null
                    : section ? Find(at.Sections, name)
                    : Find(at.Values, name);

                if (key == null)
                {
                    return false;
                }

                if (section)
                {
                    at.Sections.Remove(key);
                }
                else
                {
                    at.Values.Remove(key);
                }

                Save(root);
                return true;
            });
    }
}
