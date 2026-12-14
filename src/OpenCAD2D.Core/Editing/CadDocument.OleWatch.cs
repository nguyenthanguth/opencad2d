namespace OpenCAD2D
{
    /// <summary>The documents of embedded OLE objects an application is editing.</summary>
    public sealed partial class CadDocument
    {
        private CadOleWatch _oleWatch;

        /// <summary>
        /// Gets the files OLEOPEN wrote for the application of an embedded object, followed so that what is saved there is put
        /// back into the drawing (<see cref="CadOleWatch"/>). Made when first asked for; <see cref="DisposeOleWatch"/> ends it.
        /// </summary>
        internal CadOleWatch OleWatch => _oleWatch ?? (_oleWatch = new CadOleWatch(this));

        /// <summary>Ends the following of the files of OLE objects, if there is one: no poll runs after it, and the files are deleted where the application does not hold them.</summary>
        internal void DisposeOleWatch()
        {
            _oleWatch?.Dispose();
            _oleWatch = null;
        }
    }
}
