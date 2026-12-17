using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace IslandUI.UI
{
    // A RICH TIP, CONSTRAINED BY CODE (direction B of
    // art/ref/job-tips/job-tips.png). Island UI's tooltips may carry structure,
    // but every rich tip is built from the same few blocks and KitTooltip alone
    // decides how each looks: a caller names WHAT a tip says, never how it is
    // printed. There is no colour, font, size or markup to pass, and text given
    // here is printed as text (a tag in it shows as written). The guideline for
    // when to use which block is docs/ui-kit.md §13.
    //
    //   Title    optional icon (the large one), the name, optional kind word
    //   Section  a small-caps heading, then ONE paragraph or rows
    //   Row      optional icon, text, optional right-aligned value, optional state
    //   Note     a quieter last line
    //
    //   string tip = TipCard.Titled(label, icon, kind)
    //       .Section(needs).Row(lumberYard)
    //       .Section(whatItDoes).Paragraph(text)
    //       .Note(footnote);
    //
    // A card travels as a string, so it fits every place a plain tip goes (a
    // sheet line's Tip, a form's Tips) and two cards with the same content are
    // equal - a tooltip ticked with a rebuilt card does not flicker. The string
    // is an encoding private to this file and KitTooltip: never write one by hand.
    internal enum TipState
    {
        None,
        Fits,       // a tick
        Missing,    // a cross, the row in red
        Optional,   // greyed
    }

    internal sealed class TipCard
    {
        // the encoding: a leading mark, then records split by RS, fields by US
        internal const char Mark = '\u0002';
        private const char Rs = '\u001E';
        private const char Us = '\u001F';

        internal const char KindTitle = 'T';
        internal const char KindHead = 'S';
        internal const char KindParagraph = 'P';
        internal const char KindRow = 'R';
        internal const char KindNote = 'N';

        private readonly StringBuilder _sb = new StringBuilder();
        private bool _sectionHasParagraph;
        private bool _sectionHasRows;
        private bool _noted;

        private TipCard()
        {
            _sb.Append(Mark);
        }

        // `icon`: the thing's own glyph (a job's, as the game draws it);
        // `kind`: one word under the name, printed in small capitals (JOB)
        public static TipCard Titled(string name, Sprite icon = null, string kind = null)
        {
            var card = new TipCard();
            card.Record(KindTitle, IconId(icon).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Clean(name), Clean(kind));
            return card;
        }

        // A card with no title: a section or a paragraph is enough
        public static TipCard Untitled()
        {
            return new TipCard();
        }

        // A new section under a small-caps heading; null for a paragraph with
        // no heading (a stance's one line of what it does)
        public TipCard Section(string heading)
        {
            _sectionHasParagraph = false;
            _sectionHasRows = false;
            if (!string.IsNullOrEmpty(heading))
            {
                Record(KindHead, Clean(heading));
            }
            return this;
        }

        // The section's one paragraph. A section is a paragraph OR rows, and at
        // most one paragraph: a second is dropped, so a card cannot grow into an
        // essay.
        public TipCard Paragraph(string text)
        {
            if (string.IsNullOrEmpty(text) || _sectionHasParagraph || _sectionHasRows || _noted)
            {
                return this;
            }
            _sectionHasParagraph = true;
            Record(KindParagraph, Clean(text));
            return this;
        }

        public TipCard Row(string text, string value = null, Sprite icon = null, TipState state = TipState.None)
        {
            if (string.IsNullOrEmpty(text) || _sectionHasParagraph || _noted)
            {
                return this;
            }
            _sectionHasRows = true;
            Record(KindRow, ((int)state).ToString(System.Globalization.CultureInfo.InvariantCulture),
                IconId(icon).ToString(System.Globalization.CultureInfo.InvariantCulture), Clean(text), Clean(value));
            return this;
        }

        // The quieter last line; there is one, and nothing comes after it
        public TipCard Note(string text)
        {
            if (string.IsNullOrEmpty(text) || _noted)
            {
                return this;
            }
            _noted = true;
            Record(KindNote, Clean(text));
            return this;
        }

        public override string ToString()
        {
            return _sb.ToString();
        }

        public static implicit operator string(TipCard card)
        {
            return card != null ? card.ToString() : null;
        }

        private void Record(char kind, params string[] fields)
        {
            if (_sb.Length > 1)
            {
                _sb.Append(Rs);
            }
            _sb.Append(kind);
            for (int i = 0; i < fields.Length; i++)
            {
                _sb.Append(Us).Append(fields[i] ?? string.Empty);
            }
        }

        // the separators cannot come from the text, and no markup survives it
        private static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            var sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == Mark || c == Rs || c == Us)
                {
                    continue;
                }
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        // ---- reading, for KitTooltip ----

        internal struct Block
        {
            public char Kind;
            public string Text;
            public string Value;     // a row's right-aligned value; a title's kind word
            public Sprite Icon;
            public TipState State;
        }

        internal static bool IsCard(string text)
        {
            return !string.IsNullOrEmpty(text) && text[0] == Mark;
        }

        internal static void Read(string text, List<Block> into)
        {
            into.Clear();
            if (!IsCard(text) || text.Length < 2)
            {
                return;
            }
            string[] records = text.Substring(1).Split(Rs);
            for (int i = 0; i < records.Length; i++)
            {
                string[] f = records[i].Split(Us);
                if (f.Length == 0 || f[0].Length != 1)
                {
                    continue;
                }
                var b = new Block { Kind = f[0][0] };
                switch (b.Kind)
                {
                    case KindTitle:
                        b.Icon = Icon(Field(f, 1));
                        b.Text = Field(f, 2);
                        b.Value = Field(f, 3);
                        break;
                    case KindRow:
                        int.TryParse(Field(f, 1), out int state);
                        b.State = (TipState)Mathf.Clamp(state, 0, 3);
                        b.Icon = Icon(Field(f, 2));
                        b.Text = Field(f, 3);
                        b.Value = Field(f, 4);
                        break;
                    case KindHead:
                    case KindParagraph:
                    case KindNote:
                        b.Text = Field(f, 1);
                        break;
                    default:
                        continue;
                }
                into.Add(b);
            }
        }

        // A tip's headline for a log or the harness: a card's title or first
        // block, a plain tip's first line
        internal static string Headline(string tip)
        {
            if (string.IsNullOrEmpty(tip))
            {
                return tip;
            }
            if (!IsCard(tip))
            {
                int cut = tip.IndexOf('\n');
                return cut > 0 ? tip.Substring(0, cut) : tip;
            }
            var blocks = new List<Block>();
            Read(tip, blocks);
            return blocks.Count > 0 ? blocks[0].Text : string.Empty;
        }

        // The card as readable lines, for the harness
        internal static string Describe(string tip)
        {
            if (!IsCard(tip))
            {
                return tip;
            }
            var blocks = new List<Block>();
            Read(tip, blocks);
            var sb = new StringBuilder();
            for (int i = 0; i < blocks.Count; i++)
            {
                Block b = blocks[i];
                if (sb.Length > 0) { sb.Append(" | "); }
                switch (b.Kind)
                {
                    case KindTitle:
                        sb.Append(b.Icon != null ? "[icon] " : string.Empty).Append(b.Text);
                        if (!string.IsNullOrEmpty(b.Value)) { sb.Append(" (").Append(b.Value).Append(')'); }
                        break;
                    case KindHead: sb.Append(b.Text.ToUpperInvariant()).Append(':'); break;
                    case KindRow:
                        sb.Append("- ").Append(b.Text);
                        if (!string.IsNullOrEmpty(b.Value)) { sb.Append(" = ").Append(b.Value); }
                        if (b.State != TipState.None) { sb.Append(" [").Append(b.State).Append(']'); }
                        break;
                    case KindNote: sb.Append("note: ").Append(b.Text); break;
                    default: sb.Append(b.Text); break;
                }
            }
            return sb.ToString().Replace('\n', ' ');
        }

        private static string Field(string[] f, int i)
        {
            return i < f.Length ? f[i] : string.Empty;
        }

        // Icons travel by number: a sprite is the game's or the kit's and lives
        // as long as the game, so the table only grows by the distinct glyphs
        // ever put on a card
        private static readonly List<Sprite> Icons = new List<Sprite>();
        private static readonly Dictionary<Sprite, int> IconIds = new Dictionary<Sprite, int>();

        private static int IconId(Sprite icon)
        {
            if (icon == null)
            {
                return -1;
            }
            if (!IconIds.TryGetValue(icon, out int id))
            {
                id = Icons.Count;
                Icons.Add(icon);
                IconIds[icon] = id;
            }
            return id;
        }

        private static Sprite Icon(string id)
        {
            return int.TryParse(id, out int i) && i >= 0 && i < Icons.Count ? Icons[i] : null;
        }
    }
}
