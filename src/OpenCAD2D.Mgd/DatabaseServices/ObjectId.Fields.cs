using System;

namespace OpenCAD2D.DatabaseServices
{
    /// <content>The number a field's code names an object by.</content>
    public readonly partial struct ObjectId
    {
        /// <summary>
        /// Gets the number of the object, which a field's code names it by, as in <c>%&lt;\_ObjId 122&gt;%</c>: here the
        /// handle, where AutoCAD gives an address.
        /// </summary>
        public IntPtr OldIdPtr => new IntPtr(unchecked((long)Number));
    }
}
