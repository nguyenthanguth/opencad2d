using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;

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

        /// <summary>
        /// Draws what was queued, as AutoCAD's does. It does nothing: OpenCAD2D draws a change once it is made.
        /// </summary>
        public void FlushGraphics() { }

        /// <summary>
        /// Turns the flushing of graphics on or off, as AutoCAD's does. Nothing is turned: OpenCAD2D draws a change once it
        /// is made. As in AutoCAD 2021 it is not turned off with no transaction open (an
        /// <see cref="OpenCloseTransaction"/> is none): eNoActiveTransactions.
        /// </summary>
        /// <param name="doEnable">Whether graphics are flushed.</param>
        public void EnableGraphicsFlush(bool doEnable)
        {
            if (!doEnable && NumberOfActiveTransactions == 0)
            {
                throw new Exception(ErrorStatus.NoActiveTransactions);
            }
        }

        /// <summary>Gets the innermost transaction; null with none.</summary>
        public override Transaction TopTransaction => base.TopTransaction;
    }
}
