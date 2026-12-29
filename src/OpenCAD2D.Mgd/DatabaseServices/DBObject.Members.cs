using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Matrix3d = OpenCAD2D.Geometry.Matrix3d;

namespace OpenCAD2D.DatabaseServices
{
    public abstract partial class DBObject
    {
        // What this open changed, and whether it erased or brought back.
        private bool _modified;
        private bool _modifiedXData;
        private bool _eraseToggled;

        /// <summary>Gets what WBLOCK and INSERT do where a name is taken: ignore.</summary>
        public virtual DuplicateRecordCloning MergeStyle
        {
            get => DuplicateRecordCloning.Ignore;
            set => throw new Exception(ErrorStatus.NotImplementedYet, "An object keeps its merge style.");
        }

        /// <summary>Gets whether something was written since the object was opened.</summary>
        public bool IsModified => _modified;

        /// <summary>Gets whether the extended data was written since the object was opened.</summary>
        public bool IsModifiedXData => _modifiedXData;

        /// <summary>Gets whether something that shows was written since the object was opened.</summary>
        public bool IsModifiedGraphics => _modified && this is Entity;

        /// <summary>Gets whether the object was erased, or brought back, since it was opened.</summary>
        public bool IsEraseStatusToggled => _eraseToggled;

        /// <summary>Gets whether a transaction holds the object open.</summary>
        public bool IsTransactionResident => Home != null && Home.TransactionManager.Resides(this);

        /// <summary>Gets whether the object stands for one of an application that is not loaded.</summary>
        public bool IsAProxy => Dxf is DxfEntity entity && entity.DxfName == "ACAD_PROXY_ENTITY";

        /// <summary>Gets whether the object has a representation at a context.</summary>
        /// <param name="context">The context: an annotation scale.</param>
        /// <returns>True where it has.</returns>
        public bool HasContext(ObjectContext context)
        {
            // AutoCAD 2021 throws the runtime's own for a context that is not given.
            DxfObjectContext given = (context ?? throw new NullReferenceException()).Context;
            bool has = false;
            Refusals.Run(() => has = Dxf.HasContext(given));
            return has;
        }

        /// <summary>Gives the object, open for write, a representation at a context.</summary>
        /// <param name="context">The context: an annotation scale of the drawing.</param>
        public void AddContext(ObjectContext context)
        {
            DxfObjectContext given = (context ?? throw new NullReferenceException()).Context;
            Change<DxfDBObject>(o => o.AddContext(given));
        }

        /// <summary>Takes a context's representation from the object, open for write.</summary>
        /// <param name="context">The context.</param>
        public void RemoveContext(ObjectContext context)
        {
            DxfObjectContext given = (context ?? throw new NullReferenceException()).Context;
            Change<DxfDBObject>(o => o.RemoveContext(given));
        }

        /// <summary>Gets or sets whether the object is drawn at the size of each annotation scale.</summary>
        public AnnotativeStates Annotative
        {
            get => (AnnotativeStates)Dxf.Annotative;
            set
            {
                if (Dxf.Annotative == DxfAnnotativeStates.NotApplicable)
                {
                    throw new Exception(ErrorStatus.NotImplementedYet, "An object of this kind is never annotative.");
                }

                Change<DxfDBObject>(o => o.Annotative = (DxfAnnotativeStates)value);
            }
        }

        /// <summary>Gets the id of the object's extension dictionary; <see cref="ObjectId.Null"/> where it has none.</summary>
        public ObjectId ExtensionDictionary => Home == null ? ObjectId.Null : Home.IdOf(Dxf.ExtensionDictionary);

        /// <summary>Gives the object an extension dictionary; nothing where it has one.</summary>
        public void CreateExtensionDictionary()
        {
            RequireWrite();

            if (Home == null)
            {
                throw new Exception(ErrorStatus.NoDatabase);
            }

            if (Dxf.ExtensionDictionary != null)
            {
                throw new Exception(ErrorStatus.AlreadyInDB);
            }

            Change<DxfDBObject>(o => o.CreateExtensionDictionary());
        }

        /// <summary>Takes out the extension dictionary where it is empty.</summary>
        public void ReleaseExtensionDictionary()
        {
            RequireWrite();

            if (Dxf.ExtensionDictionary == null)
            {
                throw new Exception(ErrorStatus.NullObjectId);
            }

            if (Dxf.ExtensionDictionary.Count > 0)
            {
                throw new Exception(ErrorStatus.ContainerNotEmpty);
            }

            Change<DxfDBObject>(o => o.ReleaseExtensionDictionary());
        }

        /// <summary>
        /// Gets or sets the extended data: each application begins with its name at code 1001, registered in the drawing
        /// first (<see cref="RegAppTable"/>). Null where there is none; an application given its name alone loses its data,
        /// and those not named stay.
        /// </summary>
        public virtual ResultBuffer XData
        {
            get => Groups.Read(Dxf.XData, null);
            set
            {
                RequireWrite();

                if (value == null)
                {
                    return;
                }

                List<DxfTypedValue> groups = XDataGroups.Write(value);

                if (groups.Count == 0)
                {
                    return;
                }

                // An object in no drawing is held to the applications of the drawing in hand.
                (Home ?? HostApplicationServices.WorkingDatabase)?.RequireRegistered(groups);

                if (XDataGroups.SizeWith(Dxf.XData, groups) > XDataGroups.Room)
                {
                    // An object closed to writing is told that first.
                    RequireWrite();
                    throw new Exception(ErrorStatus.ExternalDataSizeExceeded);
                }

                Change<DxfDBObject>(o => o.XData = groups);

                _modifiedXData = true;
            }
        }

        /// <summary>Gets the extended data of one application, its name first; null where the object has none of it.</summary>
        /// <param name="applicationName">The application, letters of either case the same.</param>
        /// <returns>The data.</returns>
        public ResultBuffer GetXDataForApplication(string applicationName) =>
            Groups.Read(Dxf.GetXDataForApplication(applicationName ?? throw new NullReferenceException()), null);

        /// <summary>Moves the points, directions and lengths of the extended data by a transformation.</summary>
        /// <param name="transform">The transformation.</param>
        public void XDataTransformBy(Matrix3d transform) =>
            Change<DxfDBObject>(o => o.XDataTransformBy(Wrapping.To(transform)));

        /// <summary>Gets the binary data kept under a key; null where there is none.</summary>
        /// <param name="key">The key.</param>
        /// <returns>The bytes.</returns>
        public byte[] GetBinaryDataForKey(string key)
        {
            // Kept in the extension dictionary: AutoCAD 2021 says so where there is none.
            if (Home != null && Dxf.ExtensionDictionary == null)
            {
                throw new Exception(ErrorStatus.NullObjectId);
            }

            byte[] found = null;
            Refusals.Run(() => found = Dxf.GetBinaryDataForKey(key));
            return found;
        }

        /// <summary>Keeps binary data under a key.</summary>
        /// <param name="key">The key.</param>
        /// <param name="chunk">The bytes.</param>
        public void SetBinaryDataForKey(string key, byte[] chunk) =>
            Change<DxfDBObject>(o => o.SetBinaryDataForKey(key, chunk));

        /// <summary>Takes away what the object holds of its own over its style.</summary>
        /// <returns>Whether it has a style it is set from.</returns>
        public bool SetFromStyle()
        {
            bool has = false;
            Change<DxfDBObject>(o => has = o.SetFromStyle());
            return has;
        }

        /// <summary>Gets the ids of the objects that react to this one.</summary>
        /// <returns>A new list.</returns>
        public ObjectIdCollection GetPersistentReactorIds()
        {
            var ids = new ObjectIdCollection();

            if (Home != null)
            {
                foreach (string handle in Dxf.GetPersistentReactorIds())
                {
                    ids.Add(Home.IdOfHandle(handle));
                }
            }

            return ids;
        }

        /// <summary>Gets whether an object reacts to this one.</summary>
        /// <param name="objId">The object.</param>
        /// <returns>True where it does.</returns>
        public bool HasPersistentReactor(ObjectId objId) => GetPersistentReactorIds().Contains(objId);

        /// <summary>Gets whether an object is of a class a tool's own module defines: none is.</summary>
        /// <param name="id">The object.</param>
        /// <returns>False.</returns>
        public static bool IsCustomObject(ObjectId id) => false;

        /// <summary>Gives a copy in no drawing, of the same class and look, to be appended or added.</summary>
        /// <returns>The copy.</returns>
        public override object Clone()
        {
            if (!(Dxf is DxfEntity entity))
            {
                throw new Exception(ErrorStatus.NotImplementedYet, "Only an entity is cloned yet.");
            }

            DxfEntity copy = null;
            Refusals.Run(() => copy = entity.Clone());
            DBObject made = AsCopied(Detached(copy));
            made.ClonedFrom(this);
            Home?.Copied(Number, made);
            return made;
        }

        // What a kind of object keeps beside its data goes with a copy of it.
        private protected virtual DBObject AsCopied(DBObject copy) => copy;

        // What a copy in no drawing needs beyond the library's.
        private protected virtual void ClonedFrom(DBObject source) { }

        /// <summary>
        /// Takes what another object of the same class holds; the object keeps its handle and its extension dictionary.
        /// </summary>
        /// <param name="source">The other object.</param>
        public override void CopyFrom(RXObject source)
        {
            if (!(source is DBObject other))
            {
                throw new Exception(ErrorStatus.NotThatKindOfClass);
            }

            RequireWrite();

            if (other.Dxf.GetType() != Dxf.GetType() || !(other.Dxf is DxfEntity entity))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            Home?.Admit(other);
            DxfEntity copy = null;
            Refusals.Run(() => copy = ((DxfEntity)other.Dxf).Clone());
            Replace(copy, false, true);
            Took(other);
        }

        // What a kind of object keeps beside its data is taken with another's.
        private protected virtual void Took(DBObject source) { }

        /// <summary>
        /// Gives the object's place in the drawing, its id with it, to an object in no drawing; this one is in none from then
        /// on.
        /// </summary>
        /// <param name="newPointer">The object to take the place.</param>
        /// <param name="keepXData">Whether it takes this one's extended data.</param>
        /// <param name="keepExtensionDictionary">Whether it takes this one's extension dictionary.</param>
        public void HandOverTo(DBObject newPointer, bool keepXData, bool keepExtensionDictionary)
        {
            ArgumentNullException.ThrowIfNull(newPointer);

            // AutoCAD 2021 gives this both for an object of no drawing and for a newcomer that is in one.
            if (Home == null || newPointer.Home != null)
            {
                throw new Exception(ErrorStatus.IllegalReplacement);
            }

            RequireWrite();

            if (IsTransactionResident)
            {
                throw new Exception(ErrorStatus.InvalidContext);
            }

            Home.Admit(newPointer);
            DxfDBObject old = Dxf;
            Database home = Home;
            ulong handle = Number;
            Replace(newPointer.Dxf, keepXData, keepExtensionDictionary);

            // This wrapper keeps what was there, in no drawing; the other stands for the id, open as this one was.
            home.TransactionManager.HandOver(this, newPointer, handle);
            _own = old;
            Home = null;
            Number = 0;
            IsNewObject = true;
            Settle();
            newPointer.Appended();
        }

        // Puts an entity of no drawing in this one's place.
        private void Replace(DxfDBObject made, bool keepXData, bool keepDictionary)
        {
            if (Home == null)
            {
                _own = made;
                return;
            }

            Change<DxfDBObject>(old =>
            {
                old.HandOverTo(made, keepXData, keepDictionary);
                Home.Replaced(Number, (DxfEntity)made);
            });
        }

        /// <summary>
        /// Exchanges what two objects of one drawing hold, so that each id names what the other named.
        /// </summary>
        /// <param name="otherId">The other object.</param>
        /// <param name="swapExtendedData">Whether the extended data goes with the content.</param>
        /// <param name="swapExtensionDictionary">Whether the extension dictionary goes with it.</param>
        public void SwapIdWith(ObjectId otherId, bool swapExtendedData, bool swapExtensionDictionary)
        {
            // AutoCAD 2021 gives eNoDatabase for a null id too.
            if (Home == null || otherId.IsNull)
            {
                throw new Exception(ErrorStatus.NoDatabase);
            }

            if (!ReferenceEquals(otherId.Database, Home))
            {
                throw new Exception(ErrorStatus.WrongDatabase);
            }

            RequireWrite();

            if (otherId.Number == Number)
            {
                return;
            }

            DxfDBObject named = Home.Find(otherId.Number);

            if (!(Dxf is DxfEntity mine) || !(named is DxfEntity theirs))
            {
                throw new Exception(
                    Dxf is DxfEntity || named is DxfEntity
                        ? ErrorStatus.IllegalReplacement
                        : ErrorStatus.NotImplementedYet,
                    "Only entities exchange their ids yet."
                );
            }

            // One U or an abort took away is kept as a copy in no drawing: there is nothing to exchange.
            if (mine.IsErased || theirs.IsErased || Home.IsGone(Number) || Home.IsGone(otherId.Number))
            {
                throw new Exception(ErrorStatus.WasErased, "An erased entity does not exchange its id yet.");
            }

            Home.TransactionManager.RequireFree(otherId.Number);
            DxfEntity first = null;
            DxfEntity second = null;
            Refusals.Run(() =>
            {
                first = mine.Clone();
                second = theirs.Clone();
            });

            Database home = Home;
            home.OnOwner(() =>
            {
                home.Changing(mine);
                home.Changing(theirs);
                // As AutoCAD 2021: what is not swapped goes with what the object holds; "swap" leaves it with the id.
                Refusals.Run(() =>
                {
                    mine.HandOverTo(second, swapExtendedData, true);
                    theirs.HandOverTo(first, swapExtendedData, true);

                    if (!swapExtensionDictionary)
                    {
                        CadEntityCopy.SwapExtensions(second, first);
                    }
                });
                home.Replaced(Number, second);
                home.Replaced(otherId.Number, first);
                home.TransactionManager.Swapped(this, otherId.Number);
            });
        }

        /// <summary>Copies the object to an owner: a block of the drawing for an entity.</summary>
        /// <param name="ownerPointer">The block the copy goes into.</param>
        /// <param name="idMap">Where the pair of the object and its copy is noted.</param>
        /// <param name="isPrimary">Whether the object is one asked for.</param>
        /// <returns>The copy, open for write.</returns>
        public DBObject DeepClone(DBObject ownerPointer, IdMapping idMap, bool isPrimary) =>
            CloneInto(ownerPointer, idMap, isPrimary);

        /// <summary>Copies the object to an owner, as <see cref="DeepClone"/> does in one drawing.</summary>
        /// <param name="ownerPointer">The block the copy goes into.</param>
        /// <param name="idMap">Where the pair of the object and its copy is noted.</param>
        /// <param name="isPrimary">Whether the object is one asked for.</param>
        /// <returns>The copy, open for write.</returns>
        public DBObject WblockClone(RXObject ownerPointer, IdMapping idMap, bool isPrimary) =>
            CloneInto(ownerPointer as DBObject, idMap, isPrimary);

        private DBObject CloneInto(DBObject owner, IdMapping map, bool primary)
        {
            ArgumentNullException.ThrowIfNull(owner);
            ArgumentNullException.ThrowIfNull(map);

            if (!(owner is BlockTableRecord block))
            {
                throw new Exception(ErrorStatus.NotImplementedYet, "Only an entity is copied into a block yet.");
            }

            var copy = Clone() as Entity;

            if (!ReferenceEquals(block.Database, Database))
            {
                throw new Exception(ErrorStatus.WrongDatabase);
            }

            block.AppendEntity(copy);
            map.OriginalDatabase = Database;
            map.DestinationDatabase = block.Database;
            map.Add(new IdPair(ObjectId, copy.ObjectId, true, primary, true));
            return copy;
        }

        internal bool IsChanged => _modified;

        // A new object whose constructor set its values is not changed yet.
        private protected void AsMade() => _modified = false;

        // Called as a changed object is closed with its changes kept, while the edit is open: a dimension draws its picture.
        private protected virtual void Closing() { }

        internal void BeforeClose() => Closing();

        // An object just appended counts as changed.
        internal virtual void Appended() => _modified = true;

        // Forgets what an open changed, as it ends.
        private void Settle()
        {
            _modified = false;
            _modifiedXData = false;
            _eraseToggled = false;
        }
    }
}
