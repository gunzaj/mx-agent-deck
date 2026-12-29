namespace Loupedeck.AgentDeckPlugin
{
    using System;

    public class AgentDeckApplication : ClientApplication
    {
        public AgentDeckApplication()
        {
        }

        protected override String GetProcessName() => "";

        protected override String GetBundleName() => "";

        public override ClientApplicationStatus GetApplicationStatus() => ClientApplicationStatus.Unknown;
    }
}
