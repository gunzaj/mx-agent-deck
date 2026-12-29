namespace Loupedeck.AgentDeckPlugin.Actions
{
    using System;
    using Loupedeck.AgentDeckPlugin.Helpers;

    public class ApproveCommand : AgentDeckCommandBase
    {
        public ApproveCommand()
            : base("Approve Prompt", "Approves a waiting Claude Code permission prompt (or sends Return).", "Controls")
        {
        }

        protected override void RunCommand(String actionParameter)
        {
            if (this.Store.ResolveNextPermission(allow: true))
            {
                PluginLog.Info("Approved pending permission request via keypad.");
                return;
            }

            // Fallback when no hook request is queued: send Return to confirm focused prompt.
            MacAutomation.SendReturn();
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            var pending = this.Store.PeekPendingPermission();
            if (pending != null)
            {
                return KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgAllow, KeyTileRenderer.AccentGreen,
                    "APPROVE", "ALLOW", pending.Tool);
            }

            return KeyTileRenderer.RenderKey(
                imageSize, KeyTileRenderer.BgDark, KeyTileRenderer.AccentMuted,
                "APPROVE", "READY", "NO PROMPT", dimText: true);
        }
    }
}
