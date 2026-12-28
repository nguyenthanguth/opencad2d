namespace OpenCAD2D.Runtime
{
    /// <summary>The class of an object, as AutoCAD's <c>RXClass</c> names it: <c>AcDbLine</c>, <c>LINE</c> in a DXF.</summary>
    public sealed class RXClass
    {
        internal RXClass(string name, string dxfName)
        {
            Name = name;
            DxfName = dxfName;
        }

        /// <summary>Gets the name of the class, as <c>AcDbLine</c>.</summary>
        public string Name { get; }

        /// <summary>Gets the name a DXF writes the objects of the class under, as <c>LINE</c>; <c>TABLE</c> for a symbol table, null for a class that has none.</summary>
        public string DxfName { get; }
    }
}
