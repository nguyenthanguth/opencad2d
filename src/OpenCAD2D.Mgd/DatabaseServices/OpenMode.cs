namespace OpenCAD2D.DatabaseServices
{
    /// <summary>What an object is opened for, as AutoCAD's <c>OpenMode</c>.</summary>
    public enum OpenMode
    {
        /// <summary>To be read; a write is refused with eNotOpenForWrite.</summary>
        ForRead = 0,

        /// <summary>To be changed.</summary>
        ForWrite = 1,

        /// <summary>To be told of; here as <see cref="ForRead"/>.</summary>
        ForNotify = 2,
    }
}
