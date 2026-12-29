namespace Loupedeck.AgentDeckPlugin.Helpers
{
    using System;

    public static class KeyTileRenderer
    {
        // High-contrast palette tuned for MX Creative Console LCD keys
        public static readonly BitmapColor BgDark            = new BitmapColor(18,  20,  28);
        public static readonly BitmapColor BgIdle            = new BitmapColor(16,  52,  34);
        public static readonly BitmapColor BgWorking         = new BitmapColor(18,  46,  92);
        public static readonly BitmapColor BgWaiting         = new BitmapColor(168, 96,  10);
        public static readonly BitmapColor BgWaitingPulse    = new BitmapColor(204, 118, 16);
        public static readonly BitmapColor BgDone            = new BitmapColor(14,  88,  92);
        public static readonly BitmapColor BgError           = new BitmapColor(138, 24,  32);
        public static readonly BitmapColor BgAllow           = new BitmapColor(20,  118, 54);
        public static readonly BitmapColor BgDeny            = new BitmapColor(164, 28,  36);
        public static readonly BitmapColor BgAction          = new BitmapColor(32,  38,  54);
        public static readonly BitmapColor BgAutoOn          = new BitmapColor(148, 86,  12);

        // Desk & Calls tiles
        public static readonly BitmapColor BgCallMuted       = new BitmapColor(146, 22,  88);
        public static readonly BitmapColor BgCallLive        = new BitmapColor(16,  78,  58);
        public static readonly BitmapColor BgDaylineDue      = new BitmapColor(14,  108, 106);
        public static readonly BitmapColor BgDaylineDuePulse = new BitmapColor(20,  138, 132);
        public static readonly BitmapColor BgDaylineFocus    = new BitmapColor(46,  52,  134);
        public static readonly BitmapColor BgFocusOn         = new BitmapColor(84,  42,  156);

        public static readonly BitmapColor AccentMuted       = new BitmapColor(64,  70,  86);
        public static readonly BitmapColor AccentGreen       = new BitmapColor(52,  211, 153);
        public static readonly BitmapColor AccentBlue        = new BitmapColor(96,  165, 250);
        public static readonly BitmapColor AccentAmber       = new BitmapColor(251, 191, 36);
        public static readonly BitmapColor AccentTeal        = new BitmapColor(45,  212, 191);
        public static readonly BitmapColor AccentRed         = new BitmapColor(248, 113, 113);
        public static readonly BitmapColor AccentMagenta     = new BitmapColor(244, 114, 182);
        public static readonly BitmapColor AccentIndigo      = new BitmapColor(129, 140, 248);
        public static readonly BitmapColor AccentViolet      = new BitmapColor(167, 139, 250);
        public static readonly BitmapColor TextSoft          = new BitmapColor(205, 214, 230);
        public static readonly BitmapColor TextDim           = new BitmapColor(125, 134, 152);

        public static Int32 TilePixels(PluginImageSize imageSize)
        {
            var name = imageSize.ToString();
            if (name.Contains("116", StringComparison.Ordinal)) return 116;
            if (name.Contains("90", StringComparison.Ordinal))  return 80;
            if (name.Contains("60", StringComparison.Ordinal))  return 50;
            return 116;
        }

        public static BitmapImage RenderKey(
            PluginImageSize imageSize,
            BitmapColor background,
            BitmapColor accent,
            String header,
            String mainText,
            String subText = null,
            Boolean dimText = false)
        {
            var size = TilePixels(imageSize);
            var barHeight = Math.Max(6, size / 14);
            var pad = Math.Max(4, size / 18);

            using var b = new BitmapBuilder(size, size);
            b.Clear(background);

            // Top color-coded status bar
            b.FillRectangle(0, 0, size, barHeight, accent);

            // Subtle bottom accent strip
            b.FillRectangle(0, size - 3, size, 3, accent);

            var mainColor = dimText ? TextDim : BitmapColor.White;
            var headerColor = dimText ? TextDim : TextSoft;

            var headerSize = size >= 100 ? 12 : 10;
            var mainSize   = size >= 100 ? 17 : 13;
            var subSize    = size >= 100 ? 11 : 9;

            // Header label (top band)
            if (!String.IsNullOrWhiteSpace(header))
            {
                b.DrawText(
                    Truncate(header.ToUpperInvariant(), 12),
                    pad,
                    barHeight + 4,
                    size - pad * 2,
                    size / 4,
                    headerColor,
                    headerSize);
            }

            // Main status / action text (center band)
            if (!String.IsNullOrWhiteSpace(mainText))
            {
                var mainTop = String.IsNullOrWhiteSpace(subText) ? size / 3 : size / 3 - 4;
                var mainHeight = String.IsNullOrWhiteSpace(subText) ? size / 2 : size / 3 + 4;
                b.DrawText(
                    Truncate(mainText, 12),
                    pad,
                    mainTop,
                    size - pad * 2,
                    mainHeight,
                    mainColor,
                    mainSize);
            }

            // Optional detail / tool / project line (bottom band)
            if (!String.IsNullOrWhiteSpace(subText))
            {
                b.DrawText(
                    Truncate(subText, 14),
                    pad,
                    (size * 2) / 3 + 2,
                    size - pad * 2,
                    size / 4,
                    headerColor,
                    subSize);
            }

            return b.ToImage();
        }

        public static String Truncate(String value, Int32 maxLen)
        {
            if (String.IsNullOrEmpty(value)) return String.Empty;
            var clean = value.Trim();
            if (clean.Length <= maxLen) return clean;
            return clean.Substring(0, Math.Max(1, maxLen - 1)) + "…";
        }
    }
}
