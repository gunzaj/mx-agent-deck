namespace Loupedeck.AgentDeckPlugin.Actions
{
    using System;
    using Loupedeck.AgentDeckPlugin.Helpers;

    public class VerifyCommand : AgentDeckCommandBase
    {
        public VerifyCommand()
            : base("Run Verify", "Focuses the active coding agent and sends your configured verify command.", "Controls")
        {
        }

        protected override void RunCommand(String actionParameter)
        {
            this.FocusAgentWindow(this.Store.LastActiveAgent);
            var cmd = String.IsNullOrWhiteSpace(this.Config.VerifyCommand) ? "/verify" : this.Config.VerifyCommand;
            MacAutomation.TypeLineAndEnter(cmd, delayBeforeMs: 180);
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            var cmd = String.IsNullOrWhiteSpace(this.Config.VerifyCommand) ? "/verify" : this.Config.VerifyCommand;
            return KeyTileRenderer.RenderKey(
                imageSize, KeyTileRenderer.BgAction, KeyTileRenderer.AccentTeal,
                "CHECK", "VERIFY", cmd);
        }
    }
}
