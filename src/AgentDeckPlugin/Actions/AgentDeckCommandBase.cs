namespace Loupedeck.AgentDeckPlugin.Actions
{
    using System;
    using Loupedeck.AgentDeckPlugin.Helpers;
    using Loupedeck.AgentDeckPlugin.State;

    public abstract class AgentDeckCommandBase : PluginDynamicCommand
    {
        protected AgentDeckCommandBase(String displayName, String description, String groupName)
            : base(displayName: displayName, description: description, groupName: groupName)
        {
        }

        protected AgentStateStore Store => AgentDeckPlugin.Store;

        protected AgentDeckConfig Config => AgentDeckPlugin.Config;

        protected override Boolean OnLoad()
        {
            if (this.Store != null)
            {
                this.Store.StateChanged += this.OnStoreStateChanged;
            }
            return true;
        }

        protected override Boolean OnUnload()
        {
            if (this.Store != null)
            {
                this.Store.StateChanged -= this.OnStoreStateChanged;
            }
            return true;
        }

        private void OnStoreStateChanged()
        {
            this.ActionImageChanged();
        }

        // Return empty string so Logi Options+ renders our custom BitmapBuilder tile cleanly without overlapping text.
        protected override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize) => "";

        protected void FocusAgentWindow(String agentId)
        {
            var snap = this.Store.GetAgent(agentId);
            if (agentId == AgentIds.GrokBuild)
            {
                var app = !String.IsNullOrWhiteSpace(snap.AppName) ? snap.AppName : this.Config.GrokBuildApp;
                MacAutomation.FocusApp(app, this.Config.GrokBuildFallbackApp);
            }
            else
            {
                var app = !String.IsNullOrWhiteSpace(snap.AppName) ? snap.AppName : this.Config.ClaudeApp;
                if (String.IsNullOrWhiteSpace(app))
                    app = "Claude";
                MacAutomation.FocusApp(app, "Claude");
            }
            this.Store.MarkAgentFocused(agentId);
        }
    }
}
