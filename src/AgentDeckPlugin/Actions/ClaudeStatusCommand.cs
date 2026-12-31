namespace Loupedeck.AgentDeckPlugin.Actions
{
    using System;
    using Loupedeck.AgentDeckPlugin.Helpers;
    using Loupedeck.AgentDeckPlugin.State;

    public class ClaudeStatusCommand : AgentDeckCommandBase
    {
        public ClaudeStatusCommand()
            : base("Claude Status", "Live Claude Code status. Tap to focus the Claude desktop app.", "Status")
        {
        }

        protected override void RunCommand(String actionParameter)
        {
            this.FocusAgentWindow(AgentIds.Claude);
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            var snap = this.Store.GetAgent(AgentIds.Claude);
            return snap.State switch
            {
                AgentStates.Working => KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgWorking, KeyTileRenderer.AccentBlue,
                    "CLAUDE", "WORKING", snap.Project),

                AgentStates.Waiting => KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgWaiting, KeyTileRenderer.AccentAmber,
                    "CLAUDE", "APPROVE?", !String.IsNullOrWhiteSpace(snap.Tool) ? snap.Tool : snap.Project),

                AgentStates.Done => KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgDone, KeyTileRenderer.AccentTeal,
                    "CLAUDE", "DONE", snap.Project),

                AgentStates.Error => KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgError, KeyTileRenderer.AccentRed,
                    "CLAUDE", "ERROR", snap.Project),

                _ => KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgIdle, KeyTileRenderer.AccentGreen,
                    "CLAUDE", "IDLE", snap.Project),
            };
        }
    }
}
