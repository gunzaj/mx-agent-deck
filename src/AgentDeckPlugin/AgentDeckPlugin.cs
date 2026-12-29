namespace Loupedeck.AgentDeckPlugin
{
    using System;
    using Loupedeck.AgentDeckPlugin.Helpers;
    using Loupedeck.AgentDeckPlugin.Server;
    using Loupedeck.AgentDeckPlugin.State;

    public class AgentDeckPlugin : Plugin
    {
        public override Boolean UsesApplicationApiOnly => true;

        public override Boolean HasNoApplication => true;

        public static AgentDeckConfig Config { get; private set; } = AgentDeckConfig.LoadOrCreateDefault();

        public static AgentStateStore Store { get; } = new AgentStateStore();

        public static DeskStatusMonitor DeskMonitor { get; private set; }

        private LocalHookServer _server;

        public AgentDeckPlugin()
        {
            PluginLog.Init(this.Log);
            PluginResources.Init(this.Assembly);
        }

        public override void Load()
        {
            Config = AgentDeckConfig.LoadOrCreateDefault();
            Store.Configure(Config);

            try
            {
                DeskMonitor = new DeskStatusMonitor(Config);
                DeskMonitor.Start();
            }
            catch (Exception ex)
            {
                PluginLog.Error(ex, "AgentDeckPlugin failed to start DeskStatusMonitor");
            }

            try
            {
                this._server = new LocalHookServer(Store, Config);
                this._server.Start();
                PluginLog.Info($"AgentDeckPlugin loaded; listening on http://127.0.0.1:{Config.Port}/");
            }
            catch (Exception ex)
            {
                PluginLog.Error(ex, $"AgentDeckPlugin failed to start local hook server on port {Config.Port}");
            }
        }

        public override void Unload()
        {
            try
            {
                DeskMonitor?.Stop();
                DeskMonitor?.Dispose();
                DeskMonitor = null;

                Store?.CancelAllPendingPermissions("Plugin unloading");
                this._server?.Stop();
                this._server?.Dispose();
                this._server = null;
                PluginLog.Info("AgentDeckPlugin unloaded cleanly.");
            }
            catch (Exception ex)
            {
                PluginLog.Error(ex, "Error during AgentDeckPlugin unload");
            }
        }
    }
}
