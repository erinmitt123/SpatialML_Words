using UnityEngine;

namespace WordWorld.UI
{
    /// <summary>
    /// "Soft pastel" colour tokens (DESIGN.md section 2): solid pastel panels with dark ink. Every UI
    /// script takes its colours from here so the look changes in one place. Text is always dark ink
    /// on a pastel, never pastel on pastel.
    /// Mixed reality rules behind the values (Nov 23 review: "pastel instead of white"):
    /// - No white surfaces. Near-white panels are the brightest thing in a passthrough view; they
    ///   glare, bloom on the display and pull the eye from the room. Pastels sit at about 65-80%
    ///   luminance instead of 88%+.
    /// - Solid, never see-through, so text reads the same over any room.
    /// - Ink at least 9.7:1 and muted ink at least 5:1 on every surface; accent text at least 4.5:1.
    /// - One hue per role: lavender surfaces and buttons, mint for selected, peach for the one main
    ///   action, sky for information, butter for hints, rose for mistakes. Words change with the
    ///   colour too, so colour never carries meaning alone.
    /// </summary>
    [CreateAssetMenu(menuName = "Word World/Theme", fileName = "WordWorldTheme")]
    public sealed class WordWorldTheme : ScriptableObject
    {
        [Header("Surfaces")]
        // Solid: on Swan, text over a see-through background rendered as dark blocks.
        [Tooltip("Pastel lavender: windows, cards and word labels.")]
        public Color Card = new Color32(0xE9, 0xE4, 0xF7, 0xFF);
        public Color CardDark = new Color32(0x1A, 0x20, 0x1D, 224); // #1A201D at 88%
        // Unselected buttons. A shade darker than Card so a button on a card still shows its shape.
        public Color Button = new Color32(0xD8, 0xD0, 0xF2, 0xFF);

        [Header("Text")]
        public Color Ink = new Color32(0x1F, 0x26, 0x33, 0xFF);
        public Color InkMuted = new Color32(0x46, 0x50, 0x66, 0xFF);

        [Header("Accent")]
        [Tooltip("Deep teal for accent text (pinyin, big numbers) and hover rings. At least 4.5:1 on every pastel.")]
        public Color Accent = new Color32(0x18, 0x5E, 0x4A, 0xFF);
        [Tooltip("Pastel mint: selected options.")]
        public Color AccentSoft = new Color32(0xC9, 0xEE, 0xDC, 0xFF);
        [Tooltip("Pastel peach: the one primary action on a card (warm against the lavender surface).")]
        public Color Primary = new Color32(0xFF, 0xD9, 0xC6, 0xFF);
        [Tooltip("Pastel sky: progress bars and information.")]
        public Color Info = new Color32(0xCC, 0xE3, 0xFA, 0xFF);

        [Header("Feedback")]
        public Color Correct = new Color32(0x92, 0xDE, 0xBE, 0xFF);
        [Tooltip("Pastel butter: hints and \"needs attention\" states.")]
        public Color Hint = new Color32(0xFF, 0xE7, 0xA8, 0xFF);
        public Color Wrong = new Color32(0xF8, 0xC8, 0xD2, 0xFF);

        [Header("Gender (article text only, off by default)")]
        public Color Masculine = new Color32(0x3A, 0x6E, 0xA5, 0xFF);
        public Color Feminine = new Color32(0xB0, 0x43, 0x6E, 0xFF);
        public Color Neuter = new Color32(0x6B, 0x7F, 0x3A, 0xFF);

        [Header("Shape (metres)")]
        // Panel edge (V3 review: panels should stand out from the room). Native text has no gradient
        // fill, so the depth comes from a rim that runs light at the top to darker at the bottom, a
        // bright inner top edge, and a soft shadow below.
        public Color PanelRimTop = new Color32(0xD4, 0xCC, 0xEE, 0xFF);
        public Color PanelRimBottom = new Color32(0x9C, 0x92, 0xC8, 0xFF);
        public Color PanelShadow = new Color32(0x1C, 0x14, 0x38, 0x38);
        // A soft lilac-white catch light on the top edge, not pure white.
        public Color PanelHighlight = new Color32(0xF6, 0xF3, 0xFF, 0xFF);
        public float PanelRimWidth = 0.003f;

        public float PanelCornerRadius = 0.016f;
        public float LabelCornerRadius = 0.01f;
    }
}
