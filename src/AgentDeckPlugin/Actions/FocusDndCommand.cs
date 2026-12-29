namespace Loupedeck.AgentDeckPlugin.Actions
{
    using System;
    using Loupedeck.AgentDeckPlugin.Helpers;

    public class FocusDndCommand : DeskCommandBase
    {
        public FocusDndCommand()
            : base("Focus / DND", "Toggle macOS Do Not Disturb via Apple Shortcuts and pause active media.", "Desk & Calls")
        {
        }

        protected override void RunCommand(String actionParameter)
        {
            this.DeskMonitor?.ToggleFocusDnd();
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            var focusOn = this.DeskMonitor?.Snapshot?.FocusOn ?? false;

            if (focusOn)
            {
                return KeyTileRenderer.RenderKey(
                    imageSize, KeyTileRenderer.BgFocusOn, KeyTileRenderer.AccentViolet,
                    "FOCUS", "ON", "DND ACTIVE");
            }

            return KeyTileRenderer.RenderKey(
                imageSize, KeyTileRenderer.BgDark, KeyTileRenderer.AccentMuted,
                "FOCUS", "OFF", "TAP TOGGLE", dimText: true);
        }
    }
}
