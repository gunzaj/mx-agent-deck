namespace Loupedeck.AgentDeckPlugin.Actions
{
    using System;
    using Loupedeck.AgentDeckPlugin.Helpers;
    using Loupedeck.AgentDeckPlugin.State;

    public class GrokBuildStatusCommand : AgentDeckCommandBase
    {
        public GrokBuildStatusCommand()
            : base("Grok Build Status", "Live Grok Build status. Tap to focus Grok Build.", "Status")
        {
        }

        protected override void RunCommand(String actionParameter)
        {
            this.FocusAgentWindow(AgentIds.GrokBuild);
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            var snap = this.Store.GetAgent(AgentIds.GrokBuild);
            return snap.State switch
            {
                AgentStates.Working => KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgWorking, KeyTileRenderer.AccentBlue,
                    "GROK BUILD", "WORKING", snap.Project),

                AgentStates.Waiting => KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgWaiting, KeyTileRenderer.AccentAmber,
                    "GROK BUILD", "WAITING", snap.Project),

                AgentStates.Done => KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgDone, KeyTileRenderer.AccentTeal,
                    "GROK BUILD", "DONE", snap.Project),

                AgentStates.Error => KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgError, KeyTileRenderer.AccentRed,
                    "GROK BUILD", "ERROR", snap.Project),

                _ => KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgIdle, KeyTileRenderer.AccentGreen,
                    "GROK BUILD", "IDLE", snap.Project),
            };
        }
    }
}
