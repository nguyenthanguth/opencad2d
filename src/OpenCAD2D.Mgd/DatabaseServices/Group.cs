using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Colors;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A named set of entities picked together, as AutoCAD's <c>Group</c>, an entry of
    /// <see cref="Database.GroupDictionaryId"/>.
    /// </summary>
    public class Group : DBObject
    {
        /// <summary>Makes a selectable group of nothing, in no drawing: <see cref="DBDictionary.SetAt"/> puts it in one.</summary>
        public Group()
            : base(new DxfGroup(string.Empty, true)) { }

        /// <summary>Makes a group of nothing, in no drawing.</summary>
        /// <param name="description">The words that describe it.</param>
        /// <param name="selectable">Whether a pick of one entity picks all.</param>
        public Group(string description, bool selectable)
            : base(new DxfGroup(description ?? string.Empty, selectable)) { }

        internal Group(Database database, ulong handle)
            : base(database, handle) { }

        private DxfGroup Own => (DxfGroup)Dxf;

        private void Write(Action<DxfGroup> write) => Change(write);

        /// <summary>
        /// Gets or sets the name, that of the dictionary's entry; an empty name changes nothing. A group in no drawing has
        /// none (eNotInDatabase), and a name the dictionary has is eDuplicateKey.
        /// </summary>
        public string Name
        {
            get => Own.Name ?? string.Empty;
            set
            {
                RequireWrite();

                if (Home == null)
                {
                    throw new Exception(ErrorStatus.NotInDatabase);
                }

                if (string.IsNullOrEmpty(value))
                {
                    return;
                }

                if (!SymbolUtilityServices.IsName(value, false))
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                DxfDBDictionary groups = Home.Drawing.GroupDictionary;

                if (groups.Contains(value) && !string.Equals(value, Name, StringComparison.OrdinalIgnoreCase))
                {
                    throw new Exception(ErrorStatus.DuplicateKey);
                }

                Write(group => group.Name = value);
            }
        }

        /// <summary>Gets or sets the words that describe the group.</summary>
        public string Description
        {
            get => Own.Description ?? string.Empty;
            set => Write(group => group.Description = value ?? string.Empty);
        }

        /// <summary>Gets or sets whether a pick of one of the entities picks all.</summary>
        public bool Selectable
        {
            get => Own.Selectable;
            set => Write(group => group.Selectable = value);
        }

        /// <summary>Gets whether the group was made with no name of its own.</summary>
        public bool IsAnonymous => Own.IsAnonymous;

        /// <summary>Gets false: no group is kept from being reached.</summary>
        public bool IsNotAccessible => Own.IsNotAccessible;

        /// <summary>Makes the group an anonymous one, its name one the drawing gives.</summary>
        public void SetAnonymous() => Write(group => group.SetAnonymous());

        /// <summary>Gets how many entities the group has.</summary>
        public int NumEntities => Own.NumEntities;

        /// <summary>Gets the entities, in the group's order.</summary>
        /// <returns>Their ids.</returns>
        public ObjectId[] GetAllEntityIds() =>
            Home == null ? Array.Empty<ObjectId>() : Own.GetAllEntityIds().Select(Home.IdOf).ToArray();

        /// <summary>Highlights the entities of the group, or takes their highlight away, as <see cref="Entity.Highlight()"/>.</summary>
        /// <param name="value">Whether they are highlighted.</param>
        public void SetHighlight(bool value)
        {
            foreach (ObjectId id in GetAllEntityIds())
            {
                if (id.Database?.Find(id.Number, out bool gone) is DxfEntity entity && !gone)
                {
                    Home.OnOwner(() =>
                        HostApplicationServices.SessionFor(Home.Document)?.Highlight(entity.Handle, value)
                    );
                }
            }
        }

        // The entity an id names; what is no entity of the drawing is eNotAnEntity.
        // A group in no drawing takes the entities of any: the drawing it is put into says which are its own.
        private DxfEntity Member(ObjectId id) =>
            id.Database != null
            && (Home == null || ReferenceEquals(id.Database, Home))
            && id.Database.Find(id.Number) is DxfEntity entity
                ? entity
                : throw new Exception(
                    Home != null && id.Database != null && !ReferenceEquals(id.Database, Home)
                        ? ErrorStatus.WrongDatabase
                        : ErrorStatus.NotAnEntity
                );

        private DxfEntity[] Members(ObjectIdCollection ids)
        {
            ArgumentNullException.ThrowIfNull(ids);
            return ids.Cast<ObjectId>().Select(Member).ToArray();
        }

        private void Fresh(IEnumerable<DxfEntity> entities)
        {
            if (entities.Any(Own.Has))
            {
                throw new Exception(ErrorStatus.AlreadyInGroup);
            }
        }

        private void Held(IEnumerable<DxfEntity> entities)
        {
            if (!entities.All(Own.Has))
            {
                throw new Exception(ErrorStatus.NotInGroup);
            }
        }

        private void Index(int index, int past)
        {
            if (index < 0 || index >= past)
            {
                throw new Exception(ErrorStatus.InvalidIndex);
            }
        }

        private void Put(int index, DxfEntity[] entities)
        {
            RequireWrite();
            Fresh(entities);
            Write(group => group.InsertAt(index, entities));
        }

        /// <summary>Adds an entity at the end; one the group has is eAlreadyInGroup.</summary>
        /// <param name="id">The entity.</param>
        public void Append(ObjectId id) => Put(NumEntities, new[] { Member(id) });

        /// <summary>Adds entities at the end.</summary>
        /// <param name="ids">The entities.</param>
        public void Append(ObjectIdCollection ids) => Put(NumEntities, Members(ids));

        /// <summary>Adds an entity before the others.</summary>
        /// <param name="id">The entity.</param>
        public void Prepend(ObjectId id) => Put(0, new[] { Member(id) });

        /// <summary>Adds entities before the others.</summary>
        /// <param name="ids">The entities.</param>
        public void Prepend(ObjectIdCollection ids) => Put(0, Members(ids));

        /// <summary>Puts an entity at a place, 0 to the number of entities.</summary>
        /// <param name="index">The place.</param>
        /// <param name="id">The entity.</param>
        public void InsertAt(int index, ObjectId id)
        {
            Index(index, NumEntities + 1);
            Put(index, new[] { Member(id) });
        }

        /// <summary>Puts entities at a place.</summary>
        /// <param name="index">The place.</param>
        /// <param name="ids">The entities.</param>
        public void InsertAt(int index, ObjectIdCollection ids)
        {
            Index(index, NumEntities + 1);
            Put(index, Members(ids));
        }

        /// <summary>Takes an entity out; one the group has not is eNotInGroup.</summary>
        /// <param name="id">The entity.</param>
        public void Remove(ObjectId id)
        {
            DxfEntity[] entities = { Member(id) };
            RequireWrite();
            Held(entities);
            Write(group => group.Remove(entities));
        }

        /// <summary>Takes entities out.</summary>
        /// <param name="ids">The entities.</param>
        public void Remove(ObjectIdCollection ids)
        {
            DxfEntity[] entities = Members(ids);
            RequireWrite();
            Held(entities);
            Write(group => group.Remove(entities));
        }

        /// <summary>Takes out the entity at a place.</summary>
        /// <param name="index">The place.</param>
        public void RemoveAt(int index)
        {
            Index(index, NumEntities);
            Write(group => group.RemoveAt(index));
        }

        /// <summary>Takes out entities that stand at a place or after it (eInvalidInput for one before).</summary>
        /// <param name="index">The place.</param>
        /// <param name="ids">The entities.</param>
        public void RemoveAt(int index, ObjectIdCollection ids)
        {
            DxfEntity[] entities = Members(ids);
            Index(index, NumEntities);
            RequireWrite();
            Held(entities);

            if (entities.Any(e => Own.GetIndex(e) < index))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            Write(group => group.Remove(entities));
        }

        /// <summary>Takes every entity out.</summary>
        public void Clear() => Write(group => group.Clear());

        /// <summary>Puts one entity in the place of another.</summary>
        /// <param name="oldId">The entity in the group.</param>
        /// <param name="newId">The entity that takes its place.</param>
        public void Replace(ObjectId oldId, ObjectId newId)
        {
            DxfEntity old = Member(oldId);
            DxfEntity made = Member(newId);
            RequireWrite();
            Held(new[] { old });
            Write(group => group.Replace(old, made));
        }

        /// <summary>Turns the order round.</summary>
        public void Reverse() => Write(group => group.Reverse());

        /// <summary>
        /// Moves entities to another place. AutoCAD 2021 loses them where they are moved towards the end; here they are
        /// moved.
        /// </summary>
        /// <param name="fromIndex">The first moved.</param>
        /// <param name="toIndex">The place they take.</param>
        /// <param name="numItems">How many.</param>
        public void Transfer(int fromIndex, int toIndex, int numItems) =>
            Write(group => group.Transfer(fromIndex, toIndex, numItems));

        /// <summary>Gets the place of an entity; eNotInGroup where the group has it not.</summary>
        /// <param name="id">The entity.</param>
        /// <returns>The place, from 0.</returns>
        public int GetIndex(ObjectId id)
        {
            return id.Database?.Find(id.Number) is DxfEntity entity && Own.Has(entity)
                ? Own.GetIndex(entity)
                : throw new Exception(ErrorStatus.NotInGroup);
        }

        /// <summary>Gets whether the group has an entity.</summary>
        /// <param name="entity">The entity.</param>
        /// <returns>True where it has.</returns>
        public bool Has(Entity entity)
        {
            ArgumentNullException.ThrowIfNull(entity);
            return Own.Has(Member(entity.ObjectId));
        }

        // Writes one thing into every entity of the group, each told to the open edit.
        private void Each(Action<DxfEntity> write)
        {
            RequireWrite();

            if (Home == null)
            {
                return;
            }

            Home.OnOwner(() =>
            {
                foreach (DxfEntity entity in Own.GetAllEntityIds())
                {
                    Home.Changing(entity);
                    Refusals.Run(() => write(entity));
                }
            });
        }

        /// <summary>Gives every entity a colour.</summary>
        /// <param name="color">The colour.</param>
        public void SetColor(Color color)
        {
            DxfColor given = (color ?? throw new NullReferenceException()).ToDxf();
            Each(e => e.Color = given);
        }

        /// <summary>Gives every entity a colour of the index, 0 by block to 256 by layer.</summary>
        /// <param name="color">The index.</param>
        public void SetColorIndex(int color)
        {
            if (color < 0 || color > 256)
            {
                throw new Exception(ErrorStatus.InvalidIndex);
            }

            SetColor(Color.FromColorIndex(ColorMethod.ByAci, (short)color));
        }

        /// <summary>Puts every entity on a layer; a name the drawing has not is eKeyNotFound.</summary>
        /// <param name="value">The layer's name.</param>
        public void SetLayer(string value)
        {
            RequireWrite();
            string name = Home?.LayerName(value) ?? value;
            Each(e => e.Layer = name);
        }

        /// <summary>Puts every entity on a layer.</summary>
        /// <param name="value">The layer.</param>
        public void SetLayer(ObjectId value) =>
            SetLayer(
                value.Database?.Find(value.Number) is DxfLayerTableRecord layer
                    ? layer.Name
                    : throw new Exception(ErrorStatus.NotThatKindOfClass)
            );

        /// <summary>Gives every entity a linetype.</summary>
        /// <param name="value">The linetype's name.</param>
        public void SetLinetype(string value)
        {
            RequireWrite();
            string name = Home?.LinetypeName(value) ?? value;
            Each(e => e.Linetype = name);
        }

        /// <summary>Gives every entity a linetype.</summary>
        /// <param name="value">The linetype.</param>
        public void SetLinetype(ObjectId value) =>
            SetLinetype(
                value.Database?.Find(value.Number) is DxfLinetypeTableRecord linetype
                    ? linetype.Name
                    : throw new Exception(ErrorStatus.NotThatKindOfClass)
            );

        /// <summary>Gives every entity a linetype scale.</summary>
        /// <param name="value">The scale; below nought is eNegativeValueNotAllowed.</param>
        public void SetLinetypeScale(double value)
        {
            if (value < 0.0)
            {
                throw new Exception(ErrorStatus.NegativeValueNotAllowed);
            }

            // The library keeps a scale above nought; AutoCAD 2021 takes nought and keeps the scale.
            if (value > 0.0)
            {
                Each(e => e.LinetypeScale = value);
            }
        }

        /// <summary>Shows or hides every entity.</summary>
        /// <param name="value">True to show.</param>
        public void SetVisibility(bool value) => Each(e => e.Visible = value);
    }
}
