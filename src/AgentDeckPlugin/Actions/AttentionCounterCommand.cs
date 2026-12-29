namespace Loupedeck.AgentDeckPlugin.Actions
{
    using System;
    using Loupedeck.AgentDeckPlugin.Helpers;

    public class AttentionCounterCommand : AgentDeckCommandBase
    {
        public AttentionCounterCommand()
            : base("Agent Attention", "Shows waiting, error, or finished agents. Tap to jump to the next one.", "Status")
        {
        }

        protected override void RunCommand(String actionParameter)
        {
            var nextAgent = this.Store.GetNextAttentionAgentId();
            this.FocusAgentWindow(nextAgent);
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            var (waiting, done, error) = this.Store.GetAttentionCounts();

            if (error > 0)
            {
                var label = error == 1 ? "1 ERROR" : $"{error} ERRORS";
                return KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgError, KeyTileRenderer.AccentRed,
                    "ATTENTION", label, "TAP TO FOCUS");
            }

            if (waiting > 0)
            {
                var label = waiting == 1 ? "1 WAITING" : $"{waiting} WAITING";
                var pending = this.Store.PeekPendingPermission();
                var sub = pending != null ? pending.Tool : "TAP TO FOCUS";
                return KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgWaiting, KeyTileRenderer.AccentAmber,
                    "ATTENTION", label, sub);
            }

            if (done > 0)
            {
                var label = done == 1 ? "1 DONE" : $"{done} DONE";
                return KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgDone, KeyTileRenderer.AccentTeal,
                    "ATTENTION", label, "TAP TO VIEW");
            }

            return KeyTileRenderer.RenderKey(
                imageSize, KeyTileRenderer.BgDark, KeyTileRenderer.AccentMuted,
                "AGENTS", "ALL CLEAR", null, dimText: true);
        }
    }
}
