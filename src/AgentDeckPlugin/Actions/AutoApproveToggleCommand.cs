namespace Loupedeck.AgentDeckPlugin.Actions
{
    using System;
    using Loupedeck.AgentDeckPlugin.Helpers;

    public class AutoApproveToggleCommand : AgentDeckCommandBase
    {
        public AutoApproveToggleCommand()
            : base("Auto-Approve", "Toggles instant auto-approval for Claude Code PermissionRequest hooks.", "Flow")
        {
        }

        protected override void RunCommand(String actionParameter)
        {
            var enabled = this.Store.ToggleAutoApprove();
            PluginLog.Info($"Auto-Approve toggled: {(enabled ? "ON" : "OFF")}");
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            if (this.Store.AutoApprove)
            {
                return KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgAutoOn, KeyTileRenderer.AccentAmber,
                    "HANDS-FREE", "AUTO ON", "ALLOWS ALL");
            }

            return KeyTileRenderer.RenderKey(
                imageSize, KeyTileRenderer.BgDark, KeyTileRenderer.AccentMuted,
                "HANDS-FREE", "AUTO OFF", "ASK FIRST", dimText: true);
        }
    }
}
