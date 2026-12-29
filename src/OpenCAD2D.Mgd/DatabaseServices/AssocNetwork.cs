using GeometryHelper.Dxf;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A network of associative actions, as AutoCAD's <c>AssocNetwork</c>: the drawing's lists those of its spaces, and a
    /// space's lists its constraint group and its variables. Read only here: what makes constraints and arrays lists them.
    /// </summary>
    public class AssocNetwork : DBObject
    {
        private const string Key = "ACAD_ASSOCNETWORK";

        internal AssocNetwork(Database database, ulong handle)
            : base(database, handle) { }

        /// <summary>Gets the network of a drawing.</summary>
        /// <param name="database">The drawing.</param>
        /// <param name="createIfDoesNotExist">Whether one is made where there is none.</param>
        /// <param name="dictionaryKey">Empty, or ACAD_ASSOCNETWORK.</param>
        /// <returns>Its id; null where there is none and none is made.</returns>
        /// <exception cref="Runtime.Exception">eNotImplementedYet for a network under any other key.</exception>
        public static ObjectId GetInstanceFromDatabase(
            Database database,
            bool createIfDoesNotExist,
            string dictionaryKey
        )
        {
            System.ArgumentNullException.ThrowIfNull(database);
            RequireOwnKey(dictionaryKey);
            ObjectId found = database.NetworkId(null);

            if (found.IsNull && createIfDoesNotExist)
            {
                database.MakeNetwork(database.Drawing.ModelSpace);
                found = database.NetworkId(null);
            }

            return found;
        }

        /// <summary>Gets the network of a space.</summary>
        /// <param name="owningObjectId">The block of the space.</param>
        /// <param name="createIfDoesNotExist">Whether one is made where there is none.</param>
        /// <param name="addToTopLevelNetwork">Ignored: a network made is listed in the drawing's.</param>
        /// <param name="dictionaryKey">Empty, or ACAD_ASSOCNETWORK.</param>
        /// <returns>Its id; null where there is none and none is made.</returns>
        /// <exception cref="Runtime.Exception">
        /// eNullObjectId for no object; eNotImplementedYet for an object that is no block, or another key.
        /// </exception>
        public static ObjectId GetInstanceFromObject(
            ObjectId owningObjectId,
            bool createIfDoesNotExist,
            bool addToTopLevelNetwork,
            string dictionaryKey
        )
        {
            RequireOwnKey(dictionaryKey);

            if (owningObjectId.IsNull)
            {
                throw new Exception(ErrorStatus.NullObjectId);
            }

            Database database = owningObjectId.Database;

            if (database.Find(owningObjectId.Number) is not DxfBlockTableRecord block)
            {
                throw new Exception(ErrorStatus.NotImplementedYet, "A network is kept for a space alone.");
            }

            ObjectId found = database.NetworkId(block);

            if (found.IsNull && createIfDoesNotExist)
            {
                database.MakeNetwork(block);
                found = database.NetworkId(block);
            }

            return found;
        }

        /// <summary>Gets what the network lists.</summary>
        public ObjectIdCollection GetActions => Home.ActionsOf(Dxf);

        private static void RequireOwnKey(string key)
        {
            if (!string.IsNullOrEmpty(key) && key != Key)
            {
                throw new Exception(ErrorStatus.NotImplementedYet, "A drawing has one network, " + Key + ".");
            }
        }
    }
}
