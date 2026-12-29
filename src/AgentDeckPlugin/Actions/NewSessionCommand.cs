namespace Loupedeck.AgentDeckPlugin.Actions
{
    using System;
    using System.Threading;
    using Loupedeck.AgentDeckPlugin.Helpers;
    using Loupedeck.AgentDeckPlugin.State;

    public class NewSessionCommand : AgentDeckCommandBase
    {
        public NewSessionCommand()
            : base("New Session", "Starts a fresh session (/clear in Claude Code, new chat in Grok Build).", "Flow")
        {
        }

        protected override void RunCommand(String actionParameter)
        {
            var target = this.Store.LastActiveAgent;
            this.FocusAgentWindow(target);

            if (target == AgentIds.GrokBuild)
            {
                Thread.Sleep(150);
                var key = String.IsNullOrWhiteSpace(this.Config.GrokBuildNewSessionKey) ? "l" : this.Config.GrokBuildNewSessionKey;
                MacAutomation.SendKeystroke(key, this.Config.GrokBuildNewSessionModifiers);
            }
            else
            {
                var cmd = String.IsNullOrWhiteSpace(this.Config.ClaudeNewSessionCommand) ? "/clear" : this.Config.ClaudeNewSessionCommand;
                MacAutomation.TypeLineAndEnter(cmd, delayBeforeMs: 180);
            }
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            var sub = this.Store.LastActiveAgent == AgentIds.GrokBuild ? "NEW CHAT" : "/clear";
            return KeyTileRenderer.RenderKey(
                imageSize, KeyTileRenderer.BgAction, KeyTileRenderer.AccentGreen,
                "SESSION", "NEW", sub);
        }
    }
}
