namespace OpenCAD2D.Remote
{
    /// <summary>
    /// One group of a <see cref="CadRemoteDocument.Find"/>: a key (a kind, a layer, a block name, a colour) and how many rows have
    /// it, with, where the request asked to measure, what the measures of those rows add up to.
    /// </summary>
    public sealed class CadRemoteFindGroup
    {
        internal CadRemoteFindGroup(string key, int count, int skipped, double sum, double min, double max)
        {
            Key = key;
            Count = count;
            Skipped = skipped;
            Sum = sum;
            Min = min;
            Max = max;
        }

        /// <summary>Gets the key: <c>LINE</c>, a layer's name, a block's name, <c>7</c> or <c>255,128,0</c> for a colour, or <c>all</c> where the request had no key.</summary>
        public string Key { get; }

        /// <summary>Gets how many rows of the group have a measure (all of them where the request measured nothing).</summary>
        public int Count { get; }

        /// <summary>Gets how many rows of the group have none (a text has no length, an open polyline no area); nought where the request measured nothing.</summary>
        public int Skipped { get; }

        /// <summary>Gets the sum of the measures, in millimetres or square millimetres; nought where there are none.</summary>
        public double Sum { get; }

        /// <summary>Gets the least measure; nought where there are none.</summary>
        public double Min { get; }

        /// <summary>Gets the greatest measure; nought where there are none.</summary>
        public double Max { get; }
    }
}
