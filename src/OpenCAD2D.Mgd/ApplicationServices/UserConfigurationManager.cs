using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.ApplicationServices
{
    /// <summary>One section of the settings a tool keeps between runs.</summary>
    public interface IConfigurationSection : IDisposable
    {
        /// <summary>Gets whether it can only be read.</summary>
        bool IsReadOnly { get; }

        /// <summary>Gets whether a value is kept under a name, in any case.</summary>
        /// <param name="name">The name.</param>
        /// <returns>Whether it is.</returns>
        bool Contains(string name);

        /// <summary>Gets whether a section of a name is in this one.</summary>
        /// <param name="name">The name.</param>
        /// <returns>Whether it is.</returns>
        bool ContainsSubsection(string name);

        /// <summary>Makes a section inside this one, or opens the one there.</summary>
        /// <param name="name">The name.</param>
        /// <returns>The section.</returns>
        IConfigurationSection CreateSubsection(string name);

        /// <summary>Opens a section inside this one.</summary>
        /// <param name="name">The name.</param>
        /// <returns>The section.</returns>
        IConfigurationSection OpenSubsection(string name);

        /// <summary>Takes a value away; nothing where there is none.</summary>
        /// <param name="name">The name.</param>
        void Delete(string name);

        /// <summary>Takes a section away with all it holds; nothing where there is none.</summary>
        /// <param name="name">The name.</param>
        void DeleteSubsection(string name);

        /// <summary>Reads a value as the type of the default given: a text kept, turned into an int for an int.</summary>
        /// <param name="name">The name.</param>
        /// <param name="defaultValue">What is given where nothing is kept, and what says the type; null for the text as it is.</param>
        /// <returns>The value.</returns>
        object ReadProperty(string name, object defaultValue);

        /// <summary>Keeps a value, as its text; an array of texts as it is.</summary>
        /// <param name="name">The name.</param>
        /// <param name="value">The value.</param>
        /// <exception cref="Runtime.Exception">Thrown eFileAccessErr where the file of the settings cannot be written.</exception>
        void WriteProperty(string name, object value);

        /// <summary>Lets go of the section.</summary>
        void Close();
    }

    /// <summary>Names the section <see cref="UserConfigurationManager.OpenDialogSection"/> opens for a class.</summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    public sealed class ConfigurationSectionNameAttribute : Attribute
    {
        /// <summary>Names the section.</summary>
        /// <param name="name">The name.</param>
        public ConfigurationSectionNameAttribute(string name) => Name = name;

        /// <summary>Gets the name.</summary>
        public string Name { get; }
    }

    /// <summary>
    /// The settings tools keep between runs, as AutoCAD's: here one file of the app's own folder,
    /// <c>%AppData%\OpenCAD2D\ToolSettings.json</c>, and never AutoCAD's registry.
    /// </summary>
    public sealed class UserConfigurationManager : MarshalByRefObject
    {
        internal UserConfigurationManager() { }

        /// <summary>Opens the settings of the profile.</summary>
        /// <returns>The section.</returns>
        public IConfigurationSection OpenCurrentProfile() => Open("Profile");

        /// <summary>Opens the settings every profile shares.</summary>
        /// <returns>The section.</returns>
        public IConfigurationSection OpenGlobalSection() => Open("Global");

        /// <summary>Opens the settings of a dialog, named by its class or by <see cref="ConfigurationSectionNameAttribute"/>.</summary>
        /// <param name="dialog">The dialog.</param>
        /// <returns>The section.</returns>
        public IConfigurationSection OpenDialogSection(object dialog)
        {
            if (dialog == null)
            {
                throw new ArgumentNullException(nameof(dialog));
            }

            Type type = dialog.GetType();
            var named = (ConfigurationSectionNameAttribute)
                Attribute.GetCustomAttribute(type, typeof(ConfigurationSectionNameAttribute));
            var section = new ConfigurationSection(new[] { "DialogSections", named?.Name ?? type.Name });
            MakeIfItCan(section.Path);
            return section;
        }

        private static IConfigurationSection Open(string root) => SectionAt(root);

        // A section by its path, made where it is not there: what a palette set reads and writes its settings in.
        internal static IConfigurationSection SectionAt(params string[] path)
        {
            var section = new ConfigurationSection(path);
            MakeIfItCan(section.Path);
            return section;
        }

        // A section opens in a file that cannot be written, to be read; a write to it says why it fails.
        private static void MakeIfItCan(string[] path)
        {
            try
            {
                ToolSettings.Make(path);
            }
            catch (Runtime.Exception refused) when (refused.ErrorStatus == ErrorStatus.FileAccessErr)
            {
                GeometryHelper.GeometryHelperLog.Warn("OpenCAD2D.Mgd: a section of settings was not made.", refused);
            }
        }

        private sealed class ConfigurationSection : IConfigurationSection
        {
            private bool _closed;

            internal ConfigurationSection(string[] path) => Path = path;

            internal string[] Path { get; }

            private string[] Open
            {
                get
                {
                    if (_closed)
                    {
                        throw new ObjectDisposedException(nameof(IConfigurationSection));
                    }

                    return Path;
                }
            }

            private string[] Under(string name) =>
                Open.Append(name ?? throw new ArgumentNullException(nameof(name))).ToArray();

            public bool IsReadOnly => false;

            public bool Contains(string name) =>
                ToolSettings.Read(Open, name ?? throw new ArgumentNullException(nameof(name))) != null;

            public bool ContainsSubsection(string name) => ToolSettings.Exists(Under(name));

            public IConfigurationSection CreateSubsection(string name)
            {
                var made = new ConfigurationSection(Under(name));
                ToolSettings.Make(made.Path);
                return made;
            }

            public IConfigurationSection OpenSubsection(string name)
            {
                string[] path = Under(name);
                return ToolSettings.Exists(path)
                    ? new ConfigurationSection(path)
                    : throw new Runtime.Exception(ErrorStatus.InvalidInput, "There is no section " + name + ".");
            }

            public void Delete(string name) =>
                ToolSettings.Delete(Open, name ?? throw new ArgumentNullException(nameof(name)), false);

            public void DeleteSubsection(string name) =>
                ToolSettings.Delete(Open, name ?? throw new ArgumentNullException(nameof(name)), true);

            public object ReadProperty(string name, object defaultValue)
            {
                object kept = ToolSettings.Read(Open, name ?? throw new ArgumentNullException(nameof(name)));

                if (kept == null)
                {
                    return defaultValue;
                }

                Type wanted = defaultValue?.GetType();

                if (wanted == null || wanted.IsInstanceOfType(kept))
                {
                    return kept;
                }

                // As AutoCAD 2021: an array of texts asked for as one text says what it is.
                return wanted == typeof(string)
                    ? Convert.ToString(kept is string[] ? "String[] Array" : kept, CultureInfo.InvariantCulture)
                    : TypeDescriptor.GetConverter(wanted).ConvertFrom(null, CultureInfo.InvariantCulture, kept);
            }

            public void WriteProperty(string name, object value)
            {
                if (name == null)
                {
                    throw new ArgumentNullException(nameof(name));
                }

                if (value == null)
                {
                    throw new ArgumentNullException(nameof(value));
                }

                ToolSettings.Write(
                    Open,
                    name,
                    value as string[] ?? (object)Convert.ToString(value, CultureInfo.InvariantCulture)
                );
            }

            public void Close() => _closed = true;

            public void Dispose() => Close();
        }
    }
}
