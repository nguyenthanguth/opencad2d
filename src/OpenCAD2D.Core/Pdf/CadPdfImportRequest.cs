using System;
using System.IO;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>What the dialog Import PDF is asked with and answers: the file, the page and how it comes in.</summary>
    internal sealed class CadPdfImportRequest
    {
        public CadPdfImportRequest(CadDocument document, string fileName, PdfImportSettings settings)
        {
            Document = document;
            Settings = settings;
            Read(fileName);
        }

        public CadDocument Document { get; }

        /// <summary>Gets the full path of the file chosen; null until one is.</summary>
        public string FileName { get; private set; }

        /// <summary>Gets the file as it was read, null where it could not be.</summary>
        public PdfDocument Pdf { get; private set; }

        /// <summary>Gets why the file cannot be read; null where it can, or where none is chosen.</summary>
        public string Error { get; private set; }

        /// <summary>Gets or sets the page, from 1.</summary>
        public int Page { get; set; } = 1;

        public PdfImportSettings Settings { get; }

        public bool SpecifyPointOnScreen { get; set; } = true;

        public double Scale { get; set; } = 1.0;

        /// <summary>Gets or sets the rotation in radians.</summary>
        public double Rotation { get; set; }

        /// <summary>Gets or sets whether OK was pressed.</summary>
        public bool Accepted { get; set; }

        /// <summary>Reads a file as the one to import from.</summary>
        public void Read(string fileName)
        {
            FileName = fileName;
            Pdf = null;
            Error = null;
            Page = 1;

            if (fileName == null)
            {
                return;
            }

            try
            {
                Pdf = PdfDocument.OpenFile(fileName);
            }
            catch (Exception exception)
                when (exception is PdfException
                    || exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                GeometryHelperLog.Warn("CadPdfImportRequest: " + fileName + " could not be read.", exception);
                Error = CadTexts.Get("error.pdf-import-request.this-file-cannot-be-opened");
            }
        }
    }
}
