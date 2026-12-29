namespace Loupedeck.AgentDeckPlugin.Actions
{
    using System;
    using Loupedeck.AgentDeckPlugin.Helpers;
    using Loupedeck.AgentDeckPlugin.State;

    public class DaylineCommand : DeskCommandBase
    {
        public DaylineCommand()
            : base("Dayline", "Shows Dayline break and Focus status. Tap to open Dayline.", "Desk & Calls")
        {
        }

        protected override void RunCommand(String actionParameter)
        {
            MacAutomation.FocusApp("Dayline");
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            var snap = this.DeskMonitor?.Snapshot;
            if (snap == null)
            {
                return KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgDark, KeyTileRenderer.AccentMuted,
                    "DAYLINE", "IDLE", null, dimText: true);
            }

            switch (snap.DaylineState)
            {
                case DaylineTileState.BreakDue:
                    var bg = snap.PulsePhase ? KeyTileRenderer.BgDaylineDuePulse : KeyTileRenderer.BgDaylineDue;
                    return KeyTileRenderer.RenderKey(
                        imageSize, bg, KeyTileRenderer.AccentTeal,
                        "DAYLINE", "BREAK", "DUE NOW");

                case DaylineTileState.OnBreak:
                    var remSub = snap.DaylineMinutes > 0 ? $"{snap.DaylineMinutes}m left" : "ACTIVE";
                    return KeyTileRenderer.RenderKey(
                        imageSize, KeyTileRenderer.BgIdle, KeyTileRenderer.AccentGreen,
                        "DAYLINE", "ON BREAK", remSub);

                case DaylineTileState.Focus:
                    return KeyTileRenderer.RenderKey(
                        imageSize, KeyTileRenderer.BgDaylineFocus, KeyTileRenderer.AccentIndigo,
                        "DAYLINE", "FOCUS", $"{snap.DaylineMinutes}m");

                case DaylineTileState.UpcomingBreak:
                    return KeyTileRenderer.RenderKey(
                        imageSize, KeyTileRenderer.BgDark, KeyTileRenderer.AccentTeal,
                        "DAYLINE", "BREAK", $"in {snap.DaylineMinutes}m", dimText: true);

                default:
                    return KeyTileRenderer.RenderKey(
                        imageSize, KeyTileRenderer.BgDark, KeyTileRenderer.AccentMuted,
                        "DAYLINE", "IDLE", null, dimText: true);
            }
        }
    }
}
