using OpenCAD2D.DatabaseServices;

namespace OpenCAD2D.ApplicationServices
{
    /// <summary>
    /// The transactions of a drawing as its document gives them, as AutoCAD's <c>ApplicationServices.TransactionManager</c>.
    /// </summary>
    public sealed class TransactionManager : DatabaseServices.TransactionManager
    {
        internal TransactionManager(Database database)
            : base(database) { }

        /// <summary>Starts a transaction, inside the one open where there is one.</summary>
        /// <returns>The transaction, to commit and dispose.</returns>
        public new Transaction StartTransaction() => base.StartTransaction();

        /// <summary>Gets the innermost transaction; null with none.</summary>
        public override Transaction TopTransaction => base.TopTransaction;
    }
}
