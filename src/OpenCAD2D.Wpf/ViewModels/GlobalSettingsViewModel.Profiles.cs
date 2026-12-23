using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    // The Profiles tab. AutoCAD keeps several profiles in the registry; OpenCAD2D has one, the settings of this machine, so
    // the tab lists it and offers Export and Import as a copy of the settings file, and Reset.
    public sealed partial class GlobalSettingsViewModel
    {
        /// <summary>Gets the command of Export...: a file asked for through <see cref="ChooseProfileExportFile"/>, then <see cref="ExportProfile"/>.</summary>
        public ICommand ExportProfileCommand { get; private set; }

        /// <summary>Gets the command of Import...: a file asked for through <see cref="ChooseProfileImportFile"/>, then <see cref="ImportProfile"/>.</summary>
        public ICommand ImportProfileCommand { get; private set; }

        /// <summary>Gets or sets how the window asks where to write the profile: the path of a .json file, or null where none was chosen.</summary>
        public Func<string> ChooseProfileExportFile { get; set; }

        /// <summary>Gets or sets how the window asks for the profile to read: the path of a .json file, or null where none was chosen.</summary>
        public Func<string> ChooseProfileImportFile { get; set; }

        private void MakeProfileCommands()
        {
            ExportProfileCommand = new DelegateCommand(_ =>
            {
                string path = ChooseProfileExportFile?.Invoke();

                if (!string.IsNullOrWhiteSpace(path))
                {
                    ExportProfile(path);
                }
            });
            ImportProfileCommand = new DelegateCommand(_ =>
            {
                string path = ChooseProfileImportFile?.Invoke();

                if (!string.IsNullOrWhiteSpace(path))
                {
                    ImportProfile(path);
                }
            });
        }

        /// <summary>
        /// Writes a copy of the settings as edited, in the form of the settings file, UTF-8 and LF, to a file; the file is
        /// replaced where it is there. Nothing is applied or saved by it.
        /// </summary>
        /// <param name="path">The file, a .json.</param>
        /// <returns>Whether it was written; false, said in the notice, where a value is still refused or the file cannot be written.</returns>
        public bool ExportProfile(string path)
        {
            if (!Commit())
            {
                return false;
            }

            string name = CadTrueTypeFonts.SafeFileName(path) ?? (path ?? string.Empty);

            try
            {
                File.WriteAllText(path, _working.ToJson(), new UTF8Encoding(false));
            }
            catch (Exception ex)
                when (ex is IOException
                    || ex is UnauthorizedAccessException
                    || ex is ArgumentException
                    || ex is NotSupportedException
                    || ex is System.Security.SecurityException
                )
            {
                Notice = name + " was not written: " + ex.Message;
                return false;
            }

            Notice = "The settings are written to " + name + ".";
            return true;
        }

        /// <summary>
        /// Reads a copy of the settings written by <see cref="ExportProfile"/> (or the settings file itself) into the settings
        /// being edited, as Reset puts the defaults there: nothing is applied until Apply or OK. A value the file lacks or
        /// holds wrongly takes its default, as when the settings load. What this machine remembers (the commands used, the
        /// recent files) and what lets code load or other programs in, SECURELOAD, the trusted folders, LEGACYCODESEARCH, the files
        /// always loaded, the Python, the startup suites, the support file search folders (where AutoLISP files are looked for)
        /// and whether other programs may connect, are kept as they are: a file passed from another machine cannot widen what is
        /// trusted or let a program drive the app. The workspaces of this machine are kept too. The window layout and the panel
        /// sizes come from the file, while what is shown or open stays as it is.
        /// </summary>
        /// <param name="path">The file, a .json.</param>
        /// <returns>Whether it was read; false, said in the notice, where it was not, and nothing changes.</returns>
        public bool ImportProfile(string path)
        {
            string name = CadTrueTypeFonts.SafeFileName(path) ?? (path ?? string.Empty);
            GlobalSettings imported;

            try
            {
                imported = GlobalSettings.FromJson(File.ReadAllText(path), path);
            }
            catch (Exception ex)
                when (ex is IOException
                    || ex is UnauthorizedAccessException
                    || ex is ArgumentException
                    || ex is NotSupportedException
                    || ex is FormatException
                    || ex is InvalidOperationException
                    || ex is System.Security.SecurityException
                )
            {
                Notice = name + " was not read: " + ex.Message;
                return false;
            }

            imported.CopyRecordsFrom(_working);
            imported.KeepUnreadFrom(_working);
            imported.SecureLoad = _working.SecureLoad;
            imported.TrustedPaths = _working.TrustedPaths;
            imported.LegacyCodeSearch = _working.LegacyCodeSearch;
            imported.AlwaysLoadedFiles = _working.AlwaysLoadedFiles;
            imported.PythonPath = _working.PythonPath;
            imported.PythonStartupSuite = _working.PythonStartupSuite;
            imported.LispStartupSuite = _working.LispStartupSuite;
            imported.SupportSearchFolders = SupportFolders.Select(r => r.Folder).ToList();
            imported.AllowRemoteConnections = _working.AllowRemoteConnections;
            Load(imported);
            Notice =
                name
                + " is read; Apply or OK takes it. The security settings, the Python, the startup suites, the support search folders and whether other programs may connect are kept as on this machine. The workspaces of this machine are kept too; the window layout and panel sizes come from the file, while whether the ribbon, Properties, the Drawings list, the command line and the palettes that float or dock are shown stays as it is now.";
            return true;
        }
    }
}
