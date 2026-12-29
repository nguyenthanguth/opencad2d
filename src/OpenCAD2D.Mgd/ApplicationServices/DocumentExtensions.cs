using System;
using System.IO;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;
using Path = System.IO.Path;

namespace OpenCAD2D.ApplicationServices
{
    /// <summary>Opening, making and closing drawings, as AutoCAD's <c>DocumentCollectionExtension</c>.</summary>
    public static class DocumentCollectionExtension
    {
        /// <summary>Starts a new drawing from a template and shows it.</summary>
        /// <param name="docCol">The drawings.</param>
        /// <param name="templateFileName">The template, a path or a name; empty for the app's own.</param>
        /// <returns>The drawing.</returns>
        public static Document Add(this DocumentCollection docCol, string templateFileName)
        {
            string template = string.IsNullOrEmpty(templateFileName) ? null : templateFileName;
            return Made(docCol, documents => documents.Add(template));
        }

        /// <summary>Opens a drawing and shows it; a file open already is shown.</summary>
        /// <param name="docCol">The drawings.</param>
        /// <param name="fileName">The file.</param>
        /// <returns>The drawing.</returns>
        public static Document Open(this DocumentCollection docCol, string fileName) => Open(docCol, fileName, false);

        /// <summary>Opens a drawing, read-only where asked, and shows it.</summary>
        /// <param name="docCol">The drawings.</param>
        /// <param name="fileName">The file.</param>
        /// <param name="forReadOnly">Whether to open it read-only.</param>
        /// <returns>The drawing.</returns>
        public static Document Open(this DocumentCollection docCol, string fileName, bool forReadOnly)
        {
            if (string.IsNullOrEmpty(fileName))
            {
                throw new ArgumentNullException(nameof(fileName));
            }

            if (!File.Exists(fileName))
            {
                throw new FileNotFoundException("No such file: " + fileName, fileName);
            }

            return Made(docCol, documents => documents.Open(Path.GetFullPath(fileName), forReadOnly));
        }

        /// <summary>Opens a drawing with a password, which OpenCAD2D does not take: only an empty one.</summary>
        /// <param name="docCol">The drawings.</param>
        /// <param name="fileName">The file.</param>
        /// <param name="forReadOnly">Whether to open it read-only.</param>
        /// <param name="password">Empty or null.</param>
        /// <returns>The drawing.</returns>
        /// <exception cref="Runtime.Exception">Thrown eNotImplementedYet for a password.</exception>
        public static Document Open(
            this DocumentCollection docCol,
            string fileName,
            bool forReadOnly,
            string password
        ) =>
            string.IsNullOrEmpty(password)
                ? Open(docCol, fileName, forReadOnly)
                : throw new Runtime.Exception(
                    ErrorStatus.NotImplementedYet,
                    "OpenCAD2D opens no drawing with a password."
                );

        /// <summary>
        /// Closes every drawing that has no changes unsaved. Where one has, none is closed: save it, or close it with
        /// <see cref="DocumentExtension.CloseAndDiscard"/>.
        /// </summary>
        /// <param name="docCol">The drawings.</param>
        public static void CloseAll(this DocumentCollection docCol)
        {
            Document[] all = docCol.Cast<Document>().ToArray();
            Document changed = all.FirstOrDefault(d => d.Session.Document.IsModified);

            if (changed != null)
            {
                throw new Runtime.Exception(
                    ErrorStatus.InvalidInput,
                    changed.Session.Document.Title + " has changes not saved: no drawing was closed."
                );
            }

            foreach (Document document in all)
            {
                document.CloseAndDiscard();
            }
        }

        private static Document Made(DocumentCollection docCol, Func<CadDocuments, CadDocument> make)
        {
            CadDocuments documents = CadCodeHost.Documents?.Invoke()
                ?? HostApplicationServices.Here()?.Documents
                ?? throw new Runtime.Exception(ErrorStatus.NoDocument);
            return DocumentExtension.Refusable(() =>
            {
                CadDocument made = make(documents);
                return docCol.Of(documents.SessionFor(made));
            });
        }
    }

    /// <summary>Closing a drawing, as AutoCAD's <c>DocumentExtension</c>.</summary>
    public static class DocumentExtension
    {
        /// <summary>Gets the status bar of a drawing's window: OpenCAD2D has one, the app's.</summary>
        /// <param name="doc">The drawing.</param>
        /// <returns>The status bar.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public static Windows.StatusBar GetStatusBar(this Document doc) =>
            doc == null ? throw new ArgumentNullException(nameof(doc)) : Windows.ToolStatus.Bar;

        /// <summary>Closes a drawing and throws away its changes.</summary>
        /// <param name="doc">The drawing.</param>
        public static void CloseAndDiscard(this Document doc) =>
            Close(doc, (documents, drawing) => documents.CloseAndDiscard(drawing));

        /// <summary>Saves a drawing under a name, then closes it.</summary>
        /// <param name="doc">The drawing.</param>
        /// <param name="fileName">The file; the drawing's own saves it where it is.</param>
        public static void CloseAndSave(this Document doc, string fileName)
        {
            if (doc == null)
            {
                throw new ArgumentNullException(nameof(doc));
            }

            if (string.IsNullOrEmpty(fileName))
            {
                throw new ArgumentNullException(nameof(fileName));
            }

            CadDocument drawing = doc.Session.Document;

            if (
                drawing.HasFile
                && string.Equals(
                    Path.GetFullPath(fileName),
                    Path.GetFullPath(drawing.FileName),
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                Close(doc, (documents, d) => documents.CloseAndSave(d));
                return;
            }

            RefuseFromItsCommandLine(doc);
            doc.Database.SaveAs(Path.GetFullPath(fileName), DwgVersion.Current);
            doc.CloseAndDiscard();
        }

        internal static T Refusable<T>(Func<T> call)
        {
            try
            {
                return call();
            }
            catch (InvalidOperationException refused)
            {
                throw new Runtime.Exception(ErrorStatus.InvalidInput, refused.Message);
            }
            catch (ArgumentException refused)
            {
                throw new Runtime.Exception(ErrorStatus.InvalidInput, refused.Message);
            }
        }

        // What the command line does goes on after its handlers return: the drawing is not closed under it.
        private static void RefuseFromItsCommandLine(Document doc)
        {
            if (doc.IsTelling)
            {
                throw new Runtime.Exception(
                    ErrorStatus.InvalidContext,
                    "A handler of a command or of AutoLISP cannot close the drawing it runs in."
                );
            }
        }

        private static void Close(Document doc, Action<CadDocuments, CadDocument> close)
        {
            if (doc == null)
            {
                throw new ArgumentNullException(nameof(doc));
            }

            RefuseFromItsCommandLine(doc);
            CadDocuments documents = doc.Session.Documents;
            Refusable(() =>
            {
                close(documents, doc.Session.Document);
                return true;
            });
        }
    }
}
