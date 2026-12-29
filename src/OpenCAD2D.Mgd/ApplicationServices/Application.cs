using System;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.ApplicationServices
{
    namespace Core
    {
        /// <summary>The app, as a tool reaches it.</summary>
        public abstract class Application
        {
            /// <summary>For <see cref="ApplicationServices.Application"/>.</summary>
            protected Application() { }

            /// <summary>
            /// Calls a command of AutoLISP of the drawing in front, "c:name", with the values after its name, and gives its
            /// value. A function that <c>defun</c> makes with another name is not called, nor one of AutoLISP's own, as in
            /// AutoCAD 2021; <c>[LispFunction]</c> is not there yet.
            /// </summary>
            /// <param name="args">The name, then the values.</param>
            /// <returns>The value; null for nil.</returns>
            /// <exception cref="Runtime.Exception">Thrown with eInvalidInput for a name that is no such function, and where it fails.</exception>
            public static ResultBuffer Invoke(ResultBuffer args)
            {
                Document document = DocumentManager.MdiActiveDocument
                    ?? throw new Runtime.Exception(ErrorStatus.InvalidInput);
                return document.OnOwner(() => LispCall.Run(document.Session, args?.AsArray()));
            }

            /// <summary>Gets the drawings open in the app.</summary>
            public static DocumentCollection DocumentManager { get; } = new DocumentCollection();

            /// <summary>Shows a message with an OK button; where there is no window its lines are written on the command line.</summary>
            /// <param name="message">The message.</param>
            /// <exception cref="InvalidOperationException">Thrown where no drawing is open.</exception>
            public static void ShowAlertDialog(string message)
            {
                Document document = DocumentManager.MdiActiveDocument
                    ?? throw new InvalidOperationException("No drawing is open.");
                document.OnOwner(() => document.Session.ShowAlert(message ?? string.Empty));
            }
        }
    }

    /// <summary>The app, as a tool reaches it: the same members as <see cref="Core.Application"/>.</summary>
    public abstract class Application : Core.Application
    {
        // AutoCAD's has no constructor a tool can reach.
        private protected Application() { }
    }
}
