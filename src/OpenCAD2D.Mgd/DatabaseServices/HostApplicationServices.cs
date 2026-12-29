using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenCAD2D.Runtime;
using Path = System.IO.Path;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>What the program that runs a tool gives it, as AutoCAD's <c>HostApplicationServices</c>.</summary>
    public abstract class HostApplicationServices
    {
        /// <summary>Makes the services of a program, as AutoCAD's constructor; none is asked anything yet.</summary>
        protected HostApplicationServices() { }

        private static Database _working;

        private static HostApplicationServices _current;

        /// <summary>Gets or sets the services of the program: OpenCAD2D's until a tool sets its own.</summary>
        public static HostApplicationServices Current
        {
            get => _current ?? (_current = new AppServices());
            set => _current = value;
        }

        /// <summary>
        /// Gets or sets the drawing new objects look names up in before they are appended: the active document's until another
        /// is set.
        /// </summary>
        public static Database WorkingDatabase
        {
            get
            {
                if (_working != null && !_working.IsDisposed)
                {
                    return _working;
                }

                CadDocument active = ActiveDocument != null ? ActiveDocument() : Here()?.Document;
                return active == null ? null : Database.Of(active);
            }
            set => _working = value;
        }

        /// <summary>Gets the product's name, OpenCAD2D.</summary>
        public virtual string Product => "OpenCAD2D";

        /// <summary>Gets the program's name, OpenCAD2D.</summary>
        public virtual string Program => "OpenCAD2D";

        /// <summary>Gets the maker's name, OpenCAD2D.</summary>
        public virtual string CompanyName => "OpenCAD2D";

        /// <summary>Gets 2021, the release of AutoCAD whose interface this is.</summary>
        public virtual string releaseMarketVersion => "2021";

        /// <summary>Gets the folder of the settings that go with the user: <c>%AppData%\OpenCAD2D</c>.</summary>
        public virtual string RoamableRootFolder => Folder(Environment.SpecialFolder.ApplicationData);

        /// <summary>Gets the folder of the user's files of this machine: <c>%LocalAppData%\OpenCAD2D</c>.</summary>
        public virtual string LocalRootFolder => Folder(Environment.SpecialFolder.LocalApplicationData);

        /// <summary>Gets the folder of the app.</summary>
        public virtual string AllUsersRootFolder => CadSupportFolders.Default.ProgramFolder ?? string.Empty;

        /// <summary>Gets the font used for one that is not found, FONTALT.</summary>
        public virtual string AlternateFontName =>
            ApplicationServices.Core.Application.TryGetSystemVariable("FONTALT") as string ?? "simplex.shx";

        private static string Folder(Environment.SpecialFolder folder) =>
            Path.Combine(Environment.GetFolderPath(folder), "OpenCAD2D");

        /// <summary>Gets a variable of the program's environment; empty where there is none.</summary>
        /// <param name="name">The name.</param>
        /// <returns>The value.</returns>
        public virtual string GetEnvironmentVariable(string name) =>
            Environment.GetEnvironmentVariable(name ?? throw new ArgumentNullException(nameof(name))) ?? string.Empty;

        /// <summary>Gets the password of a drawing that has one; none, as OpenCAD2D opens none.</summary>
        /// <param name="dwgName">The drawing.</param>
        /// <param name="options">How it is taken.</param>
        /// <returns>The password.</returns>
        public virtual string GetPassword(string dwgName, PasswordOptions options) => string.Empty;

        /// <summary>Gets whether a path is an address of the web.</summary>
        /// <param name="filePath">The path.</param>
        /// <returns>Whether it is.</returns>
        public virtual bool IsUrl(string filePath) =>
            Uri.TryCreate(filePath, UriKind.Absolute, out Uri uri) && !uri.IsFile && uri.Scheme.Length > 1;

        /// <summary>
        /// Finds a file as AutoCAD does: the path itself where it is a full one, else the drawing's folder and the support
        /// folders, the app's fonts, patterns and linetypes among them. A font or a shape with no extension is taken as
        /// <c>.shx</c>.
        /// </summary>
        /// <param name="fileName">The name.</param>
        /// <param name="database">The drawing whose folder is looked in first; null for none.</param>
        /// <param name="hint">What kind of file it is.</param>
        /// <returns>The file's full path.</returns>
        /// <exception cref="Runtime.Exception">Thrown eFilerError where there is no such file.</exception>
        public abstract string FindFile(string fileName, Database database, FindFileHint hint);

        // Set by a test, or by a program that runs tools without the app; null where the running command says.
        internal static Func<CadDocument> ActiveDocument { get; set; }

        internal static Func<CadDocument, CadCommandSession> SessionOf { get; set; }

        // The command line a tool's code works in: the running command's, else that of a plugin being loaded or of the
        // drawing shown; on a thread the tool started, that of the code that runs.
        internal static CadCommandSession Here() =>
            CadCodeRun.Current?.Session
            ?? CadCodeHost.Loading
            ?? CadCodeHost.ActiveSession?.Invoke()
            ?? CadCodeRun.Running;

        // The command line of a document, whose running command's undo step a transaction's changes join.
        internal static CadCommandSession SessionFor(CadDocument document)
        {
            if (SessionOf != null)
            {
                return SessionOf(document);
            }

            CadCommandSession here = Here();
            return ReferenceEquals(here?.Document, document)
                ? here
                : CadCodeRun.RunningIn(document) ?? here?.Documents?.SessionFor(document);
        }

        private sealed class AppServices : HostApplicationServices
        {
            public override string FindFile(string fileName, Database database, FindFileHint hint)
            {
                if (!string.IsNullOrEmpty(fileName))
                {
                    bool font = hint == FindFileHint.FontFile || hint == FindFileHint.CompiledShapeFile;
                    string name = font && !Path.HasExtension(fileName) ? fileName + ".shx" : fileName;

                    if (Path.IsPathRooted(name))
                    {
                        if (File.Exists(name))
                        {
                            return name;
                        }
                    }
                    else
                    {
                        foreach (string folder in Folders(database))
                        {
                            string candidate = Path.Combine(folder, name);

                            if (File.Exists(candidate))
                            {
                                return Path.GetFullPath(candidate);
                            }
                        }
                    }
                }

                throw new Runtime.Exception(ErrorStatus.FilerError);
            }

            private static IEnumerable<string> Folders(Database database)
            {
                CadDocument document = database?.Document;

                if (document != null && document.HasFile)
                {
                    yield return Path.GetDirectoryName(document.FileName);
                }

                CadDocument support = document ?? Here()?.Document;

                if (support != null)
                {
                    foreach (string folder in support.SupportFolders.Where(Path.IsPathRooted))
                    {
                        yield return folder;
                    }
                }

                CadSupportFolders roots = support?.SupportRoots ?? CadSupportFolders.Default;

                foreach (
                    CadSupportKind kind in new[]
                    {
                        CadSupportKind.Fonts,
                        CadSupportKind.Hatches,
                        CadSupportKind.Linetypes,
                        CadSupportKind.Lisps,
                    }
                )
                {
                    foreach (string folder in roots.ExistingOf(kind))
                    {
                        yield return folder;
                    }
                }
            }
        }
    }
}
