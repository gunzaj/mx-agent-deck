namespace Loupedeck.AgentDeckPlugin.Actions
{
    using System;
    using Loupedeck.AgentDeckPlugin.Helpers;
    using Loupedeck.AgentDeckPlugin.State;

    public abstract class DeskCommandBase : PluginDynamicCommand
    {
        protected DeskCommandBase(String displayName, String description, String groupName)
            : base(displayName: displayName, description: description, groupName: groupName)
        {
        }

        protected DeskStatusMonitor DeskMonitor => AgentDeckPlugin.DeskMonitor;

        protected AgentDeckConfig Config => AgentDeckPlugin.Config;

        protected override Boolean OnLoad()
        {
            if (this.DeskMonitor != null)
            {
                this.DeskMonitor.StateChanged += this.OnDeskStateChanged;
            }
            return true;
        }

        protected override Boolean OnUnload()
        {
            if (this.DeskMonitor != null)
            {
                this.DeskMonitor.StateChanged -= this.OnDeskStateChanged;
            }
            return true;
        }

        private void OnDeskStateChanged()
        {
            this.ActionImageChanged();
        }

        protected override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize) => "";
    }
}
