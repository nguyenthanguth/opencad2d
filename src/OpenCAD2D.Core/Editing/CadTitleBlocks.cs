using System;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The presenter's own title blocks, A3 and A1, which the Create Layout wizard offers: made in code, as the template is,
    /// and shipped in the TitleBlocks folder beside the program. No title block of Autodesk's is shipped.
    /// </summary>
    /// <remarks>
    /// Each is a drawing in millimetres whose origin is the lower left corner of the sheet's printable area: a border as large
    /// as that area (ISO A3 on its side 410 by 263, ISO A1 831 by 560, with the margins of <see cref="CadPaper"/>), and at its
    /// lower right a box of 180 by 40 for the title, the drawing's number, the scale, the date and who drew it, all on the
    /// layer Title block.
    /// </remarks>
    public static class CadTitleBlocks
    {
        /// <summary>The layer everything of a title block is on.</summary>
        public const string Layer = "Title block"; // not translated: written into the drawing

        /// <summary>Gets the folder the title blocks ship in, TitleBlocks beside the program; null where the program has no place on disk.</summary>
        public static string Folder =>
            CadSupportFolders.Default.ProgramFolder is string program ? Path.Combine(program, "TitleBlocks") : null;

        /// <summary>Makes the title block of a sheet on its side.</summary>
        /// <param name="paper">The sheet, ISO A3 or ISO A1 for those that ship.</param>
        /// <returns>The drawing.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the sheet is null.</exception>
        public static DxfDatabase Create(CadPaper paper)
        {
            if (paper == null)
            {
                throw new ArgumentNullException(nameof(paper));
            }

            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = Layer });
            double width = paper.Width - paper.MarginLeft - paper.MarginRight;
            double height = paper.Height - paper.MarginBottom - paper.MarginTop;
            double left = width - 180.0;

            Box(database, 0.0, 0.0, width, height);
            Box(database, left, 0.0, width, 40.0);
            Line(database, left, 20.0, width, 20.0);
            Line(database, left + 60.0, 0.0, left + 60.0, 20.0);
            Line(database, left + 100.0, 0.0, left + 100.0, 20.0);
            Line(database, left + 140.0, 0.0, left + 140.0, 20.0);

            Words(database, "Title", left + 2.0, 35.0);
            Words(database, "Drawing no.", left + 2.0, 15.0); // not translated: written into the drawing
            Words(database, "Scale", left + 62.0, 15.0);
            Words(database, "Date", left + 102.0, 15.0);
            Words(database, "Drawn by", left + 142.0, 15.0); // not translated: written into the drawing
            return database;
        }

        private static void Box(DxfDatabase database, double x1, double y1, double x2, double y2)
        {
            Line(database, x1, y1, x2, y1);
            Line(database, x2, y1, x2, y2);
            Line(database, x2, y2, x1, y2);
            Line(database, x1, y2, x1, y1);
        }

        private static void Line(DxfDatabase database, double x1, double y1, double x2, double y2) =>
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(x1, y1, 0.0), new GeoPoint3(x2, y2, 0.0)) { Layer = Layer }
            );

        private static void Words(DxfDatabase database, string words, double x, double y) =>
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = words,
                    Position = new GeoPoint3(x, y, 0.0),
                    Height = 2.5,
                    Layer = Layer,
                }
            );
    }
}
