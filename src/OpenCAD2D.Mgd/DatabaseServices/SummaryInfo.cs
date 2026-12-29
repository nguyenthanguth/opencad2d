using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>The words DWGPROPS keeps of a drawing, as AutoCAD's <c>DatabaseSummaryInfo</c>: read only.</summary>
    public struct DatabaseSummaryInfo
    {
        private readonly DxfDatabaseSummaryInfo _words;

        internal DatabaseSummaryInfo(DxfDatabaseSummaryInfo words) => _words = words;

        internal DxfDatabaseSummaryInfo Words => _words ?? new DxfDatabaseSummaryInfoBuilder().ToDatabaseSummaryInfo();

        /// <summary>Gets the title.</summary>
        public string Title => Words.Title;

        /// <summary>Gets the subject.</summary>
        public string Subject => Words.Subject;

        /// <summary>Gets the author.</summary>
        public string Author => Words.Author;

        /// <summary>Gets the keywords.</summary>
        public string Keywords => Words.Keywords;

        /// <summary>Gets the comments.</summary>
        public string Comments => Words.Comments;

        /// <summary>Gets who saved the drawing last.</summary>
        public string LastSavedBy => Words.LastSavedBy;

        /// <summary>Gets the revision number.</summary>
        public string RevisionNumber => Words.RevisionNumber;

        /// <summary>Gets the address links are relative to.</summary>
        public string HyperlinkBase => Words.HyperlinkBase;

        /// <summary>Gets a walker of the custom properties, name and words, in the order they were given.</summary>
        public IDictionaryEnumerator CustomProperties => new PropertyWalker(Words.CustomProperties.ToArray());

        /// <summary>Whether two have the same words.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>True where they have.</returns>
        public static bool operator ==(DatabaseSummaryInfo a, DatabaseSummaryInfo b) => a.Words.Equals(b.Words);

        /// <summary>Whether two differ.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>True where they do.</returns>
        public static bool operator !=(DatabaseSummaryInfo a, DatabaseSummaryInfo b) => !(a == b);

        /// <summary>Whether an object has the same words.</summary>
        /// <param name="obj">The object.</param>
        /// <returns>True where it has.</returns>
        public override bool Equals(object obj) => obj is DatabaseSummaryInfo other && this == other;

        /// <summary>The hash of the words.</summary>
        /// <returns>The hash.</returns>
        public override int GetHashCode() => Words.GetHashCode();

        /// <summary>The words as <c>(title,subject,author,keywords,comments,saver,revision,base((name,value)))</c>.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => ToString(CultureInfo.CurrentCulture);

        /// <summary>The words in brackets.</summary>
        /// <param name="provider">The culture.</param>
        /// <returns>The words.</returns>
        public string ToString(IFormatProvider provider) =>
            "("
            + string.Join(",", Title, Subject, Author, Keywords, Comments, LastSavedBy, RevisionNumber, HyperlinkBase)
            + "("
            + string.Concat(Words.CustomProperties.Select(p => "(" + p.Key + "," + p.Value + ")"))
            + "))";

        private sealed class PropertyWalker : IDictionaryEnumerator
        {
            private readonly KeyValuePair<string, string>[] _pairs;
            private int _at = -1;

            public PropertyWalker(KeyValuePair<string, string>[] pairs) => _pairs = pairs;

            public DictionaryEntry Entry => new DictionaryEntry(_pairs[_at].Key, _pairs[_at].Value);

            public object Key => _pairs[_at].Key;

            public object Value => _pairs[_at].Value;

            public object Current => Entry;

            public bool MoveNext() => ++_at < _pairs.Length;

            public void Reset() => _at = -1;
        }
    }

    /// <summary>Makes a <see cref="DatabaseSummaryInfo"/>, as AutoCAD's <c>DatabaseSummaryInfoBuilder</c>.</summary>
    public class DatabaseSummaryInfoBuilder
    {
        // In the order added, which the drawing keeps.
        private readonly Dictionary<string, string> _custom = new Dictionary<string, string>();

        /// <summary>Makes a builder with no words.</summary>
        public DatabaseSummaryInfoBuilder() { }

        /// <summary>Makes a builder with the words a drawing has.</summary>
        /// <param name="value">The words.</param>
        public DatabaseSummaryInfoBuilder(DatabaseSummaryInfo value)
        {
            Title = value.Title;
            Subject = value.Subject;
            Author = value.Author;
            Keywords = value.Keywords;
            Comments = value.Comments;
            LastSavedBy = value.LastSavedBy;
            RevisionNumber = value.RevisionNumber;
            HyperlinkBase = value.HyperlinkBase;

            foreach (KeyValuePair<string, string> property in value.Words.CustomProperties)
            {
                _custom.Add(property.Key, property.Value);
            }
        }

        /// <summary>Gets or sets the title.</summary>
        public string Title { get; set; } = string.Empty;

        /// <summary>Gets or sets the subject.</summary>
        public string Subject { get; set; } = string.Empty;

        /// <summary>Gets or sets the author.</summary>
        public string Author { get; set; } = string.Empty;

        /// <summary>Gets or sets the keywords.</summary>
        public string Keywords { get; set; } = string.Empty;

        /// <summary>Gets or sets the comments.</summary>
        public string Comments { get; set; } = string.Empty;

        /// <summary>Gets or sets who saved the drawing last.</summary>
        public string LastSavedBy { get; set; } = string.Empty;

        /// <summary>Gets or sets the revision number.</summary>
        public string RevisionNumber { get; set; } = string.Empty;

        /// <summary>Gets or sets the address links are relative to.</summary>
        public string HyperlinkBase { get; set; } = string.Empty;

        /// <summary>Gets the custom properties, name and words, to be added to.</summary>
        public IDictionary CustomPropertyTable => _custom;

        /// <summary>Makes the words.</summary>
        /// <returns>The words.</returns>
        public DatabaseSummaryInfo ToDatabaseSummaryInfo()
        {
            var made = new DxfDatabaseSummaryInfoBuilder
            {
                Title = Title,
                Subject = Subject,
                Author = Author,
                Keywords = Keywords,
                Comments = Comments,
                LastSavedBy = LastSavedBy,
                RevisionNumber = RevisionNumber,
                HyperlinkBase = HyperlinkBase,
            };
            made.CustomPropertyTable.AddRange(_custom);
            return new DatabaseSummaryInfo(made.ToDatabaseSummaryInfo());
        }
    }

    /// <summary>
    /// How a drawing is protected when it is saved, as AutoCAD's <c>SecurityParameters</c>. OpenCAD2D writes no password and
    /// no signature: a drawing has none, and saving with one is refused.
    /// </summary>
    public sealed class SecurityParameters
    {
        /// <summary>Makes parameters that protect nothing.</summary>
        [Obsolete("Give the parameters.", true)]
        public SecurityParameters() { }

        /// <summary>Makes parameters of every value.</summary>
        /// <param name="password">The password.</param>
        /// <param name="providerName">The provider.</param>
        /// <param name="subject">The signer.</param>
        /// <param name="issuer">The authority.</param>
        /// <param name="serialNumber">The certificate's number.</param>
        /// <param name="comment">The comment.</param>
        /// <param name="timeServer">The time server.</param>
        /// <param name="actions">What is done.</param>
        /// <param name="algorithm">The algorithm.</param>
        /// <param name="keyLength">The length of the key.</param>
        /// <param name="providerType">The kind of provider.</param>
        public SecurityParameters(
            string password,
            string providerName,
            string subject,
            string issuer,
            string serialNumber,
            string comment,
            string timeServer,
            SecurityActions actions,
            SecurityAlgorithm algorithm,
            uint keyLength,
            uint providerType
        )
        {
            Password = password;
            ProviderName = providerName;
            Subject = subject;
            Issuer = issuer;
            SerialNumber = serialNumber;
            Comment = comment;
            TimeServer = timeServer;
            Action = actions;
            Algorithm = algorithm;
            KeyLength = (int)keyLength;
            ProviderType = (int)providerType;
        }

        /// <summary>Gets or sets the kind of provider.</summary>
        public int ProviderType { get; set; }

        /// <summary>Gets or sets the certificate's number.</summary>
        public string SerialNumber { get; set; }

        /// <summary>Gets or sets the signer.</summary>
        public string Subject { get; set; }

        /// <summary>Gets or sets the time server.</summary>
        public string TimeServer { get; set; }

        private (
            SecurityActions,
            SecurityAlgorithm,
            int,
            int,
            string,
            string,
            string,
            string,
            string,
            string,
            string
        ) All =>
            (
                Action,
                Algorithm,
                KeyLength,
                ProviderType,
                Password,
                ProviderName,
                Subject,
                Issuer,
                SerialNumber,
                Comment,
                TimeServer
            );

        /// <summary>Whether two have the same values.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>True where they have.</returns>
        public static bool operator ==(SecurityParameters a, SecurityParameters b) =>
            a is null ? b is null : a.Equals(b);

        /// <summary>Whether two differ.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>True where they do.</returns>
        public static bool operator !=(SecurityParameters a, SecurityParameters b) => !(a == b);

        /// <summary>Whether an object has the same values.</summary>
        /// <param name="obj">The object.</param>
        /// <returns>True where it has.</returns>
        public override bool Equals(object obj) => obj is SecurityParameters other && All.Equals(other.All);

        /// <summary>The hash of the values.</summary>
        /// <returns>The hash.</returns>
        public override int GetHashCode() => All.GetHashCode();

        /// <summary>What is done, the password left out.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => ToString(CultureInfo.CurrentCulture);

        /// <summary>What is done, the password left out.</summary>
        /// <param name="provider">The culture.</param>
        /// <returns>The words.</returns>
        public string ToString(IFormatProvider provider) => Action.ToString() + " " + KeyLength.ToString(provider);

        /// <summary>Gets or sets what is done with the drawing.</summary>
        public SecurityActions Action { get; set; }

        /// <summary>Gets or sets the algorithm.</summary>
        public SecurityAlgorithm Algorithm { get; set; }

        /// <summary>Gets or sets the comment of a signature.</summary>
        public string Comment { get; set; }

        /// <summary>Gets or sets the authority of a time stamp.</summary>
        public string Issuer { get; set; }

        /// <summary>Gets or sets the length of the key.</summary>
        public int KeyLength { get; set; }

        /// <summary>Gets or sets the password.</summary>
        public string Password { get; set; }

        /// <summary>Gets or sets the name of the provider.</summary>
        public string ProviderName { get; set; }
    }
}
