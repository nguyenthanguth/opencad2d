using System;

namespace OpenCAD2D
{
    /// <summary>Where PDFIMPORT puts what it makes (PDFIMPORTLAYERS).</summary>
    internal enum PdfImportLayers
    {
        /// <summary>On PDF_ and the name of the PDF's layer; a thing on none goes to the layer of its kind.</summary>
        Pdf = 0,

        /// <summary>On PDF_Geometry, PDF_Solid Fills, PDF_Text and PDF_Images.</summary>
        Kinds = 1,

        /// <summary>On the current layer.</summary>
        Current = 2,
    }

    /// <summary>
    /// The choices of PDFIMPORT, as the dialogs show them and as AutoCAD 2021 keeps them in PDFIMPORTMODE (1 as a block,
    /// 2 lineweights, 4 join, 8 solid fills as hatches, 16 linetypes from dashes; 6 until set), PDFIMPORTFILTER (what is left
    /// out: 1 vector geometry and the fills with it, 2 TrueType text, 4 solid fills, 8 raster images; 8 until set) and
    /// PDFIMPORTLAYERS.
    /// </summary>
    internal sealed class PdfImportSettings
    {
        /// <summary>PDFIMPORTMODE as a new profile holds it.</summary>
        public const int DefaultMode = 6;

        /// <summary>PDFIMPORTFILTER as a new profile holds it.</summary>
        public const int DefaultFilter = 8;

        public bool Vector { get; set; } = true;

        public bool Fills { get; set; } = true;

        public bool Text { get; set; } = true;

        public bool Images { get; set; }

        public PdfImportLayers Layers { get; set; }

        public bool AsBlock { get; set; }

        public bool Join { get; set; } = true;

        public bool Hatches { get; set; }

        public bool Lineweights { get; set; } = true;

        public bool Linetypes { get; set; }

        /// <summary>Gets or sets PDFIMPORTMODE.</summary>
        public int Mode
        {
            get =>
                (AsBlock ? 1 : 0) | (Lineweights ? 2 : 0) | (Join ? 4 : 0) | (Hatches ? 8 : 0) | (Linetypes ? 16 : 0);
            set
            {
                AsBlock = (value & 1) != 0;
                Lineweights = (value & 2) != 0;
                Join = (value & 4) != 0;
                Hatches = (value & 8) != 0;
                Linetypes = (value & 16) != 0;
            }
        }

        /// <summary>Gets or sets PDFIMPORTFILTER.</summary>
        public int Filter
        {
            get => (Vector ? 0 : 1) | (Text ? 0 : 2) | (Fills ? 0 : 4) | (Images ? 0 : 8);
            set
            {
                Vector = (value & 1) == 0;
                Text = (value & 2) == 0;
                Fills = (value & 4) == 0;
                Images = (value & 8) == 0;
            }
        }

        /// <summary>The choices the variables of a command line hold.</summary>
        public static PdfImportSettings Of(CadCommandSession session)
        {
            int Kept(string key, int fallback) =>
                session.Remembered.TryGetValue(key, out double value) ? (int)value : fallback;

            return new PdfImportSettings
            {
                Mode = Kept(CadCommands.PdfImportModeKey, DefaultMode),
                Filter = Kept(CadCommands.PdfImportFilterKey, DefaultFilter),
                Layers = (PdfImportLayers)Kept(CadCommands.PdfImportLayersKey, 0),
            };
        }

        /// <summary>Keeps the choices in the variables.</summary>
        public void Keep(CadCommandSession session)
        {
            session.Remembered[CadCommands.PdfImportModeKey] = Mode;
            session.Remembered[CadCommands.PdfImportFilterKey] = Filter;
            session.Remembered[CadCommands.PdfImportLayersKey] = (int)Layers;
        }
    }
}
