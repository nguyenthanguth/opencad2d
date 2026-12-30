using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.ApplicationServices
{
    namespace Core
    {
        /// <summary>The app, as a tool reaches it.</summary>
        public abstract partial class Application
        {
            /// <summary>For <see cref="ApplicationServices.Application"/>.</summary>
            protected Application() { }

            /// <summary>
            /// Calls a function of AutoLISP of the drawing in front with the values after its name, and gives its value: a
            /// command "c:name", a tool's <c>[LispFunction]</c> by its name, or one <c>vl-acad-defun</c> offers. A function
            /// that <c>defun</c> makes with another name is not called, nor one of AutoLISP's own, as in AutoCAD 2021.
            /// </summary>
            /// <param name="args">The name, then the values.</param>
            /// <returns>The value; null for nil.</returns>
            /// <exception cref="Runtime.Exception">Thrown with eInvalidInput for a name that is no such function, and where it fails.</exception>
            public static ResultBuffer Invoke(ResultBuffer args)
            {
                Document document = DocumentManager.MdiActiveDocument
                    ?? throw new Runtime.Exception(ErrorStatus.InvalidInput);
                TypedValue[] values = args?.AsArray();

                // In a [LispFunction] the evaluation going on calls it, as AutoCAD 2021 lets a function call another.
                return CadCodeRun.Current is { IsInLisp: true } run && run.Session == document.Session
                    ? LispCall.Nested(document, values)
                    : document.OnOwner(() => LispCall.Run(document.Session, values));
            }

            /// <summary>Gets what publishes lists of sheets and tells of every publish.</summary>
            public static Publishing.Publisher Publisher => Publishing.Publisher.Instance;

            /// <summary>Gets the drawings open in the app.</summary>
            public static DocumentCollection DocumentManager { get; } = new DocumentCollection();

            /// <summary>Gets 24.0, the version of the AutoCAD 2021 whose interface this is.</summary>
            public static Version Version => new Version(24, 0, 0, 0);

            /// <summary>Gets whether no command and no expression of AutoLISP runs in the drawing.</summary>
            public static bool IsQuiescent
            {
                get
                {
                    CadCommandSession session = HostApplicationServices.Here();
                    return session == null
                        || (!session.IsRunning && !session.IsLispWaiting && CadCodeRun.Current == null);
                }
            }

            /// <summary>Gets whether objects were selected before the command, while PICKFIRST lets a command take them.</summary>
            public static bool HasPickFirst
            {
                get
                {
                    CadCommandSession session = HostApplicationServices.Here();
                    return session != null && session.Document.PickFirst != 0 && session.Document.Selection.Count > 0;
                }
            }

            /// <summary>Gets whether there is no window: a tool run by a program, a script in a console or a test.</summary>
            public static bool IsInBackgroundMode => CadCodeHost.MainWindow == IntPtr.Zero;

            /// <summary>Gets false: OpenCAD2D does not run inside another program's document.</summary>
            public static bool IsInPlaceServer => false;

            /// <summary>Gets whether a file is held by another program or drawing; false for a file that is not there.</summary>
            /// <param name="pathname">The file.</param>
            /// <returns>Whether it is held.</returns>
            public static bool IsFileLocked(string pathname)
            {
                if (pathname == null)
                {
                    throw new ArgumentNullException(nameof(pathname));
                }

                try
                {
                    using (File.Open(pathname, FileMode.Open, FileAccess.Read, FileShare.None))
                    {
                        return false;
                    }
                }
                catch (FileNotFoundException)
                {
                    return false;
                }
                catch (DirectoryNotFoundException)
                {
                    return false;
                }
                catch (IOException)
                {
                    return true;
                }
                catch (UnauthorizedAccessException)
                {
                    return true;
                }
            }

            /// <summary>Evaluates a DIESEL expression, as <c>$(+,1,2)</c>, which is "3".</summary>
            /// <param name="dieselCmd">The expression.</param>
            /// <returns>The text.</returns>
            public static string EvaluateDiesel(string dieselCmd)
            {
                if (dieselCmd == null)
                {
                    throw new ArgumentNullException(nameof(dieselCmd));
                }

                CadCommandSession session = HostApplicationServices.Here()
                    ?? throw new Runtime.Exception(ErrorStatus.NoDocument);
                Document document = DocumentManager.Of(session);
                return document.OnOwner(() =>
                    new CadDiesel(
                        name =>
                        {
                            CadSystemVariable variable = session.Registry.FindVariable(name);
                            return variable == null ? null : (variable.GetValue(session) ?? string.Empty).Trim('"');
                        },
                        DateTime.Now,
                        CultureInfo.CurrentCulture
                    ).Evaluate(dieselCmd)
                );
            }

            /// <summary>Gets the files opened last, the latest first.</summary>
            public static RecentDocumentCollection RecentDocuments => RecentDocumentCollection.Instance;

            /// <summary>Gets where a tool keeps its settings, in the app's own folder.</summary>
            public static UserConfigurationManager UserConfigurationManager { get; } = new UserConfigurationManager();

            /// <summary>Gets the app's main window.</summary>
            public static Windows.Window MainWindow => new Windows.Window(CadCodeHost.MainWindow);

            /// <summary>
            /// Closes the app, as QUIT does: its questions about drawings not saved are asked, once the command has ended and no
            /// dialog is open.
            /// </summary>
            /// <exception cref="Runtime.Exception">Thrown eNotApplicable where there is no window.</exception>
            public static void Quit()
            {
                Action quit = CadCodeHost.Quit
                    ?? throw new Runtime.Exception(
                        ErrorStatus.NotApplicable,
                        "There is no OpenCAD2D window to close: the program that runs the tool ends it."
                    );
                quit();
            }
        }
    }

    /// <summary>The app, as a tool reaches it: the same members as <see cref="Core.Application"/>.</summary>
    public abstract partial class Application : Core.Application
    {
        // AutoCAD's has no constructor a tool can reach.
        private protected Application() { }
    }
}
