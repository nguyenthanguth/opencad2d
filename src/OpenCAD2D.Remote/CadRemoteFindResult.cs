using System.Collections.Generic;

namespace OpenCAD2D.Remote
{
    /// <summary>What <see cref="CadRemoteDocument.Find"/> gives back: the number of rows that passed, the groups, and the page.</summary>
    public sealed class CadRemoteFindResult
    {
        internal CadRemoteFindResult(
            int total,
            string layout,
            IReadOnlyList<CadRemoteFindGroup> groups,
            IReadOnlyList<CadRemoteFindRow> rows,
            double[] extents
        )
        {
            Total = total;
            Layout = layout;
            Groups = groups;
            Rows = rows;
            Extents = extents;
        }

        /// <summary>Gets how many rows passed the filters, of which <see cref="Rows"/> is a page.</summary>
        public int Total { get; }

        /// <summary>Gets the name of the layout the rows are of: <c>Model</c> or a layout's name as the drawing spells it.</summary>
        public string Layout { get; }

        /// <summary>Gets the groups in order of key (whole numbers by value, the rest by text without regard to case); empty where the request had no <see cref="CadRemoteFindRequest.GroupBy"/> or <see cref="CadRemoteFindRequest.Measure"/>.</summary>
        public IReadOnlyList<CadRemoteFindGroup> Groups { get; }

        /// <summary>Gets the page, in the order the layout draws its entities.</summary>
        public IReadOnlyList<CadRemoteFindRow> Rows { get; }

        /// <summary>Gets the box everything of the layout takes as drawn, <c>minX, minY, maxX, maxY</c>; null where the request did not ask or the layout draws nothing.</summary>
        public double[] Extents { get; }
    }
}
