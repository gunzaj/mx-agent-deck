namespace Loupedeck.AgentDeckPlugin.Actions
{
    using System;
    using System.Threading;
    using Loupedeck.AgentDeckPlugin.Helpers;

    public class DictatePromptCommand : AgentDeckCommandBase
    {
        public DictatePromptCommand()
            : base("Dictate Prompt", "Focuses the active coding agent and triggers your Fluid Voice hotkey.", "Flow")
        {
        }

        protected override void RunCommand(String actionParameter)
        {
            this.FocusAgentWindow(this.Store.LastActiveAgent);
            Thread.Sleep(150);
            MacAutomation.SendKeyCode(this.Config.DictateShortcutKeyCode, this.Config.DictateShortcutModifiers);
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            return KeyTileRenderer.RenderKey(
                imageSize, KeyTileRenderer.BgAction, KeyTileRenderer.AccentBlue,
                "VOICE", "DICTATE", "FLUID VOICE");
        }
    }
}
