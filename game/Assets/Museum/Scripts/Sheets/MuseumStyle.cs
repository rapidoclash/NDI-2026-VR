using TMPro;
using UnityEngine;

namespace Museum.Sheets
{
    /// <summary>
    /// Colours and type treatments shared by every panel of the game, after museum print design: card stock and
    /// ink, hairline rules, letterspaced small capitals for labels, the room colour as one solid accent.
    /// See docs/superpowers/specs/2026-12-16-game-ui-design.md.
    /// </summary>
    public static class MuseumStyle
    {
        /// <summary>Card stock of the sheets and the plan.</summary>
        public static readonly Color Paper = Hex("#f3efe6");
        /// <summary>Text on paper.</summary>
        public static readonly Color Ink = Hex("#1c1a17");
        /// <summary>Secondary text on paper (authors, captions).</summary>
        public static readonly Color Quiet = Hex("#5e584e");
        /// <summary>Hairline rules on paper.</summary>
        public static readonly Color Rule = new Color(0.11f, 0.10f, 0.09f, 0.22f);
        /// <summary>Dark enamel of the signs and the screen panels.</summary>
        public static readonly Color Enamel = Hex("#1c1a17");
        /// <summary>Text on enamel and over the scene.</summary>
        public static readonly Color Cream = Hex("#f3efe6");
        /// <summary>Secondary text on enamel.</summary>
        public static readonly Color CreamQuiet = new Color(0.95f, 0.94f, 0.90f, 0.62f);
        /// <summary>Hairline rules on enamel.</summary>
        public static readonly Color RuleOnEnamel = new Color(0.95f, 0.94f, 0.90f, 0.22f);

        /// <summary>Letter spacing of the small-capital labels (TextMeshPro em/100 units).</summary>
        public const float CapsSpacing = 12f;

        /// <summary>A label in letterspaced capitals (room and date lines, headings, speaker names).</summary>
        public static TMP_Text Caps(TMP_Text text)
        {
            text.fontStyle |= FontStyles.UpperCase;
            text.characterSpacing = CapsSpacing;
            return text;
        }

        /// <summary>
        /// Words over the scene: cream Sans with the soft shadow material, no outline, no card.
        /// </summary>
        public static TMP_Text OnScene(TMP_Text text, SheetFonts fonts)
        {
            text.font = fonts.SansBold;
            if (fonts.SansBoldOnScene != null) text.fontSharedMaterial = fonts.SansBoldOnScene;
            text.color = Cream;
            return text;
        }

        /// <summary>A room colour darkened enough to be read as text or a line on <see cref="Paper"/>.</summary>
        public static Color OnPaper(Color room) => Color.Lerp(room, Ink, 0.3f);

        public static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;
    }
}
