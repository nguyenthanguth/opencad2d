using System;
using System.Collections;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>One hyperlink of an entity, as AutoCAD's <c>HyperLink</c>.</summary>
    public sealed class HyperLink : DisposableWrapper
    {
        /// <summary>Makes a link that names nothing.</summary>
        public HyperLink() => Link = new DxfHyperLink();

        internal HyperLink(DxfHyperLink link) => Link = link;

        internal DxfHyperLink Link { get; }

        /// <summary>Gets or sets the address or file.</summary>
        public string Name
        {
            get => Link.Name ?? string.Empty;
            set => Refusals.Run(() => Link.Name = value);
        }

        /// <summary>Gets or sets the words shown for it.</summary>
        public string Description
        {
            get => Link.Description ?? string.Empty;
            set => Refusals.Run(() => Link.Description = value);
        }

        /// <summary>Gets or sets the place in the file.</summary>
        public string SubLocation
        {
            get => Link.SubLocation ?? string.Empty;
            set => Refusals.Run(() => Link.SubLocation = value);
        }

        /// <summary>Gets what is shown: the description, else the name.</summary>
        public string DisplayString => Link.DisplayString;

        /// <summary>Gets how deep in blocks the link is, 0 for one of the entity itself.</summary>
        public int NestedLevel => Link.NestedLevel;

        /// <summary>Gets whether the link is of the entity and not of one inside it.</summary>
        public bool IsOutermostContainer => Link.IsOutermostContainer;

        /// <summary>Gets whether another link names the same.</summary>
        /// <param name="other">The other.</param>
        /// <returns>True where it does.</returns>
        public override bool Equals(object other) =>
            other is HyperLink link
            && Name == link.Name
            && Description == link.Description
            && SubLocation == link.SubLocation;

        /// <summary>The hash of the name.</summary>
        /// <returns>The hash.</returns>
        public override int GetHashCode() => Name.GetHashCode();
    }

    /// <summary>
    /// The hyperlinks of an entity, as AutoCAD's <c>HyperLinkCollection</c>: a change is written into the entity, which is
    /// open for write.
    /// </summary>
    public sealed class HyperLinkCollection : DisposableWrapper, IList
    {
        private readonly Entity _entity;

        internal HyperLinkCollection(Entity entity) => _entity = entity;

        private DxfHyperLinkCollection Links => _entity.Links;

        /// <summary>Gets how many links there are.</summary>
        public int Count => Links.Count;

        bool IList.IsReadOnly => false;

        bool IList.IsFixedSize => false;

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        /// <summary>Gets or sets the link at a place.</summary>
        /// <param name="index">The place, from 0.</param>
        /// <returns>The link.</returns>
        public HyperLink this[int index]
        {
            get => new HyperLink(Links[index]);
            set => _entity.ChangeLinks(links => links[index] = Given(value));
        }

        object IList.this[int index]
        {
            get => this[index];
            set => this[index] = (HyperLink)value;
        }

        /// <summary>Adds a link at the end.</summary>
        /// <param name="value">The link.</param>
        /// <returns>Its place.</returns>
        public int Add(HyperLink value)
        {
            int at = 0;
            _entity.ChangeLinks(links => at = links.Add(Given(value)));
            return at;
        }

        /// <summary>Takes every link off the entity.</summary>
        public void Clear() => _entity.ChangeLinks(links => links.Clear());

        /// <summary>Gets whether the entity has a link.</summary>
        /// <param name="value">The link.</param>
        /// <returns>True where it has.</returns>
        public bool Contains(HyperLink value) => Links.Contains(Given(value));

        /// <summary>Copies the links into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where the first link goes.</param>
        public void CopyTo(HyperLink[] array, int index)
        {
            for (int i = 0; i < Count; i++)
            {
                array[index + i] = this[i];
            }
        }

        /// <summary>Walks the links.</summary>
        /// <returns>The walker.</returns>
        public IEnumerator GetEnumerator()
        {
            var links = new List<HyperLink>();

            foreach (DxfHyperLink link in Links)
            {
                links.Add(new HyperLink(link));
            }

            return links.GetEnumerator();
        }

        /// <summary>Gets the place of a link; -1 where the entity has it not.</summary>
        /// <param name="value">The link.</param>
        /// <returns>The place.</returns>
        public int IndexOf(HyperLink value) => Links.IndexOf(Given(value));

        /// <summary>Puts a link at a place.</summary>
        /// <param name="index">The place.</param>
        /// <param name="value">The link.</param>
        public void Insert(int index, HyperLink value) =>
            _entity.ChangeLinks(links => links.Insert(index, Given(value)));

        /// <summary>Takes a link off the entity.</summary>
        /// <param name="value">The link.</param>
        public void Remove(HyperLink value) => _entity.ChangeLinks(links => links.Remove(Given(value)));

        /// <summary>Takes off the link at a place.</summary>
        /// <param name="index">The place.</param>
        public void RemoveAt(int index) => _entity.ChangeLinks(links => links.RemoveAt(index));

        int IList.Add(object value) => Add((HyperLink)value);

        bool IList.Contains(object value) => value is HyperLink link && Contains(link);

        int IList.IndexOf(object value) => value is HyperLink link ? IndexOf(link) : -1;

        void IList.Insert(int index, object value) => Insert(index, (HyperLink)value);

        void IList.Remove(object value)
        {
            if (value is HyperLink link)
            {
                Remove(link);
            }
        }

        void ICollection.CopyTo(Array array, int index)
        {
            for (int i = 0; i < Count; i++)
            {
                array.SetValue(this[i], index + i);
            }
        }

        private static DxfHyperLink Given(HyperLink value) => (value ?? throw new NullReferenceException()).Link;
    }
}
