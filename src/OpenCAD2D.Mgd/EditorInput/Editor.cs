using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenCAD2D.ApplicationServices;

namespace OpenCAD2D.EditorInput
{
    /// <summary>
    /// The command line of a drawing, as a tool uses it: the <c>Get</c> calls ask a question and return when the user has
    /// answered it, with AutoCAD 2021's prompts and refusals.
    /// </summary>
    public sealed partial class Editor
    {
        internal Editor(Document document) => Document = document;

        /// <summary>Asks a question of any kind, by its own rules.</summary>
        /// <param name="opt">The question.</param>
        /// <returns>The answer.</returns>
        public PromptResult DoPrompt(PromptOptions opt) => opt.Ask(this);

        /// <summary>Gets the drawing.</summary>
        public Document Document { get; }

        private CadCommandSession Session => Document.Session;

        /// <summary>Writes a message on the command line; "\n" starts a line, and the text goes on where the last one ended.</summary>
        /// <param name="message">The message, written as it is.</param>
        public void WriteMessage(string message) =>
            Document.OnOwner(() => Session.WriteCode((message ?? string.Empty).Replace("\r\n", "\n")));

        /// <summary>Writes a message with values put in it, as <see cref="string.Format(string, object[])"/> does.</summary>
        /// <param name="message">The message, with "{0}" where a value goes.</param>
        /// <param name="parameter">The values.</param>
        public void WriteMessage(string message, params object[] parameter)
        {
            if (message == null)
            {
                throw new ArgumentException("Value does not fall within the expected range.");
            }

            WriteMessage(string.Format(CultureInfo.CurrentCulture, message, parameter));
        }

        private CadInput Ask(CadPrompt prompt)
        {
            CadCodeRun run = CadCodeRun.Current;

            if (run == null)
            {
                Document.VerifyThread();
                _asking++;

                try
                {
                    return CadCodeRun.AskOutside(Session, prompt);
                }
                finally
                {
                    _asking--;
                }
            }

            if (!ReferenceEquals(run.Session, Session))
            {
                throw new InvalidOperationException("A command asks its questions in its own drawing.");
            }

            _asking++;

            try
            {
                return run.Ask(prompt);
            }
            finally
            {
                _asking--;
            }
        }

        // A question's message and keywords as the command line takes them. The lines before the last of the message are
        // written once; the colon at its end is the command line's to write.
        private sealed class Asked
        {
            private readonly PromptOptions _options;
            private readonly Editor _editor;
            private readonly string[] _hidden;
            private string[] _before;

            internal Asked(Editor editor, PromptOptions options)
            {
                _editor = editor;
                _options = options ?? throw new ArgumentNullException(nameof(options));
                editor._lastMessage = options.Message;
                string message = (options.Message ?? string.Empty).Replace("\r\n", "\n");
                int end = message.LastIndexOf('\n');
                _before = end > 0 ? message.Substring(0, end).Split('\n') : Array.Empty<string>();
                Text = message.Substring(end + 1).TrimEnd(' ', ':');

                List<Keyword> shown = options.Keywords.Shown.ToList();
                bool listed = options.AppendKeywordsToMessage && shown.Count > 0;

                // The keywords are the prompt's, which the window offers to click, where what is written is what is typed.
                bool plain = listed && shown.All(k => k.DisplayName == k.LocalName);
                Words = plain ? shown.Select(k => k.LocalName).ToArray() : Array.Empty<string>();

                if (listed && !plain)
                {
                    Text += " [" + string.Join("/", shown.Select(k => k.DisplayName)) + "]";
                }

                // A default keyword is written only with the list, and taken by Enter either way (AutoCAD 2021).
                Keyword fallback = options.Keywords.DefaultKeyword;
                Fallback = fallback?.GlobalName;
                DefaultWord = listed ? fallback?.DisplayName : null;

                // Typed but not written: what is left out of the list, and the global names after "_".
                _hidden = options
                    .Keywords.Typed.Where(k => !Words.Contains(k.LocalName))
                    .Select(k => k.LocalName)
                    .Concat(options.Keywords.Typed.Select(k => "_" + k.GlobalName))
                    .ToArray();
            }

            internal string Text { get; }

            internal IReadOnlyList<string> Words { get; }

            internal string DefaultWord { get; }

            /// <summary>Gets the global name of the keyword Enter takes; null for none.</summary>
            internal string Fallback { get; }

            internal CadPrompt Finish(CadPrompt prompt)
            {
                foreach (string line in _before)
                {
                    _editor.Document.OnOwner(() => _editor.Session.Write(line));
                }

                _before = Array.Empty<string>();

                if (prompt.Kind != CadPromptKind.String)
                {
                    prompt = prompt.WithoutOr();
                }

                if (_hidden.Length > 0)
                {
                    prompt = prompt.Hiding(_hidden);
                }

                if (_options.Keywords.Count == 0 || prompt.Kind == CadPromptKind.String)
                {
                    return prompt;
                }

                // Matched as AutoCAD matches initget's keywords: a short form that no other keyword shares, "b" for "BEta".
                string[] typed = _options
                    .Keywords.Typed.Select(k => k.LocalName)
                    .Concat(_options.Keywords.Typed.Select(k => "_" + k.GlobalName))
                    .ToArray();
                return prompt.Abbreviating(typed, Array.Empty<string>()).WithInitgetKeywords().TakingTheFirstThatFits();
            }

            // The global name of the keyword the command line matched.
            internal string Global(string matched) =>
                _options
                    .Keywords.Typed.FirstOrDefault(k =>
                        string.Equals(k.LocalName, matched, StringComparison.OrdinalIgnoreCase)
                        || string.Equals("_" + k.GlobalName, matched, StringComparison.OrdinalIgnoreCase)
                    )
                    ?.GlobalName
                // Enter at a list's default gives the word written for it.
                ?? _options
                    .Keywords.Typed.FirstOrDefault(k =>
                        string.Equals(k.DisplayName, matched, StringComparison.OrdinalIgnoreCase)
                    )
                    ?.GlobalName
                ?? matched;
        }
    }
}
