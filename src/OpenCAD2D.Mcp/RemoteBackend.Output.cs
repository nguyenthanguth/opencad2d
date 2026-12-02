using System;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Remote;

namespace OpenCAD2D.Mcp
{
    /// <summary>What the app does with its drawing for the output tools, and the way the tools take where the app cannot.</summary>
    internal sealed partial class RemoteBackend
    {
        /// <summary>The words of the refusal of a host that has no drawing of its own, as the server says them.</summary>
        private const string CannotDraw = "cannot draw from outside";

        /// <summary>Gets whether the app announced a feature in its hello: a word of <see cref="CadApplication.Features"/>.</summary>
        public bool AppHas(string feature) => Document.Application.Features.Contains(feature, StringComparer.Ordinal);

        /// <summary>
        /// Asks the app to do a job of its own on its drawing, where it announced the feature. Gives false where the app did not, or
        /// where its host has no drawing of its own to do it with (a plugin's host, a test's): the tool then takes the copy of the
        /// drawing, as it did before the app could.
        /// </summary>
        /// <typeparam name="T">The type of the answer.</typeparam>
        /// <param name="feature">The word the job needs, as <c>plotPdf</c>.</param>
        /// <param name="ask">The request.</param>
        /// <param name="answer">What the app answered; the default where it did not.</param>
        public bool TryInApp<T>(string feature, Func<CadRemoteDocument, T> ask, out T answer) =>
            TryInApp(new[] { feature }, ask, out answer);

        /// <summary>As the one-word <c>TryInApp</c>, for a job that needs every one of several features.</summary>
        public bool TryInApp<T>(string[] features, Func<CadRemoteDocument, T> ask, out T answer)
        {
            answer = default(T);

            if (!features.All(AppHas))
            {
                return false;
            }

            try
            {
                answer = ask(Document);
                return true;
            }
            catch (CadRemoteException exception)
                when (exception.Message.IndexOf(CannotDraw, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }
        }

        /// <summary>
        /// The drawing as the app has it now, read as a copy: the whole drawing through the pipe, as the output tools did before the
        /// app could draw it itself. An app that announces no features at all is of an older version, and where the drawing is too
        /// large for the pipe the sentence that says to update it is added to what failed.
        /// </summary>
        /// <exception cref="CadRemoteException">Thrown when the copy cannot be read.</exception>
        public DxfDatabase ReadDatabase()
        {
            try
            {
                return Document.GetDatabase();
            }
            catch (CadRemoteException exception)
                when (Document.Application.Features.Count == 0
                    && (
                        exception.Message.IndexOf("memory", StringComparison.OrdinalIgnoreCase) >= 0
                        || exception.Message.IndexOf("channel takes", StringComparison.OrdinalIgnoreCase) >= 0
                    )
                )
            {
                throw new CadRemoteException(exception.Message + " " + McpSession.UpdateHint, exception);
            }
        }
    }
}
