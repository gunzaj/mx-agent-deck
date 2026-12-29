namespace Loupedeck.AgentDeckPlugin.Actions
{
    using System;
    using Loupedeck.AgentDeckPlugin.Helpers;
    using Loupedeck.AgentDeckPlugin.State;

    public class StopCommand : AgentDeckCommandBase
    {
        public StopCommand()
            : base("Stop / Deny", "Denies a waiting permission prompt, or sends Esc to interrupt the active agent.", "Controls")
        {
        }

        protected override void RunCommand(String actionParameter)
        {
            if (this.Store.ResolveNextPermission(allow: false, reason: "Denied from MX Creative Console"))
            {
                PluginLog.Info("Denied pending permission request via keypad.");
                return;
            }

            this.FocusAgentWindow(this.Store.LastActiveAgent);
            System.Threading.Thread.Sleep(100);
            MacAutomation.SendEscape();
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            var pending = this.Store.PeekPendingPermission();
            if (pending != null)
            {
                return KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgDeny, KeyTileRenderer.AccentRed,
                    "PERMISSION", "DENY", pending.Tool);
            }

            var claude = this.Store.GetAgent(AgentIds.Claude);
            var grok = this.Store.GetAgent(AgentIds.GrokBuild);
            if (claude.State == AgentStates.Working || grok.State == AgentStates.Working)
            {
                return KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgDeny, KeyTileRenderer.AccentRed,
                    "INTERRUPT", "STOP", "SEND ESC");
            }

            return KeyTileRenderer.RenderKey(
                imageSize, KeyTileRenderer.BgDark, KeyTileRenderer.AccentMuted,
                "STOP", "IDLE", null, dimText: true);
        }
    }
}
