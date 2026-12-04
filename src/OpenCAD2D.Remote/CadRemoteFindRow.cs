using GeometryHelper.Dxf;

namespace OpenCAD2D.Remote
{
    /// <summary>One row of the page of a <see cref="CadRemoteDocument.Find"/>: an entity, or one of the words of an entity.</summary>
    public sealed class CadRemoteFindRow
    {
        internal CadRemoteFindRow(string handle, int rowIndex, DxfEntity entity, double[] box)
        {
            Handle = handle;
            RowIndex = rowIndex;
            Object = entity;
            Box = box;
        }

        /// <summary>Gets the handle of the entity in the app's drawing.</summary>
        public string Handle { get; }

        /// <summary>Gets which row of its entity this is: nought for an entity, and for the words of an entity (a block reference's attributes) the number of the word, from 0.</summary>
        public int RowIndex { get; }

        /// <summary>Gets the entity as <see cref="CadRemoteDocument.GetObjectsByHandle"/> reads it, a copy; null where the request did not ask for the objects.</summary>
        public DxfEntity Object { get; }

        /// <summary>Gets the box the entity takes as the app draws it, <c>minX, minY, maxX, maxY</c>; null where the request did not ask for boxes or the entity draws nothing and keeps no extents (on a layer that is off or frozen); a hatch that draws no line has the box of its loops.</summary>
        public double[] Box { get; }
    }
}
