namespace OpenCAD2D.DatabaseServices
{
    /// <summary>How <see cref="Database.ReadDwgFile(string, FileOpenMode, bool, string)"/> shares the file, as AutoCAD's <c>FileOpenMode</c>. The file is read whole and let go, so it makes no difference here.</summary>
    public enum FileOpenMode
    {
        /// <summary>Others may read it.</summary>
        OpenForReadAndReadShare = 1,

        /// <summary>Nobody else opens it.</summary>
        OpenForReadAndWriteNoShare = 2,

        /// <summary>Others may read and write it.</summary>
        OpenForReadAndAllShare = 3,

        /// <summary>Tried with read sharing first.</summary>
        OpenTryForReadShare = 4,
    }
}
