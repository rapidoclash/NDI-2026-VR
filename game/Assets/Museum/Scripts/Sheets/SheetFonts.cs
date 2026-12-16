using System;
using TMPro;
using UnityEngine;

namespace Museum.Sheets
{
    /// <summary>
    /// The museum's type, IBM Plex (docs/superpowers/specs/2026-12-16-game-ui-design.md): Serif for titles and
    /// reading text, Sans for labels, UI words and the visit code.
    /// </summary>
    [Serializable]
    public class SheetFonts
    {
        public TMP_FontAsset Serif;
        public TMP_FontAsset SerifItalic;
        public TMP_FontAsset SerifBold;
        public TMP_FontAsset Sans;
        public TMP_FontAsset SansBold;
        /// <summary>
        /// <see cref="SansBold"/> with a soft dark shadow under the glyphs: for words floating over the scene
        /// (hints, controller labels), legible on any wall without a card behind them.
        /// </summary>
        public Material SansBoldOnScene;
    }
}
