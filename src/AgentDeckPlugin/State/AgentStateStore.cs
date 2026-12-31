namespace Loupedeck.AgentDeckPlugin.State
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Loupedeck.AgentDeckPlugin.Helpers;

    public class AgentStateStore
    {
        private readonly Object _lock = new Object();
        private AgentDeckConfig _config;
        private readonly Dictionary<String, AgentStatusSnapshot> _agents;
        private readonly List<PendingPermission> _pendingPermissions = new List<PendingPermission>();

        private Boolean _autoApprove;
        private String _lastActiveAgent = AgentIds.Claude;
        private Int32 _attentionCycleIndex;

        public event Action StateChanged;

        public DateTimeOffset StartedAt { get; } = DateTimeOffset.UtcNow;

        public AgentStateStore(AgentDeckConfig config = null)
        {
            this._config = config ?? new AgentDeckConfig();
            this._agents = new Dictionary<String, AgentStatusSnapshot>(StringComparer.OrdinalIgnoreCase)
            {
                [AgentIds.Claude] = new AgentStatusSnapshot
                {
                    Agent = AgentIds.Claude,
                    State = AgentStates.Idle,
                    AppName = this._config.ClaudeApp,
                },
                [AgentIds.GrokBuild] = new AgentStatusSnapshot
                {
                    Agent = AgentIds.GrokBuild,
                    State = AgentStates.Idle,
                    AppName = this._config.GrokBuildApp,
                },
            };
        }

        public void Configure(AgentDeckConfig config)
        {
            if (config == null) return;
            lock (this._lock)
            {
                var previous = this._config;
                this._config = config;
                if (this._agents.TryGetValue(AgentIds.Claude, out var claude) &&
                    (String.IsNullOrWhiteSpace(claude.AppName) ||
                     String.Equals(claude.AppName, previous.ClaudeApp, StringComparison.OrdinalIgnoreCase)))
                    claude.AppName = String.IsNullOrWhiteSpace(config.ClaudeApp) ? "Claude" : config.ClaudeApp;
                if (this._agents.TryGetValue(AgentIds.GrokBuild, out var grok) && String.IsNullOrWhiteSpace(grok.AppName))
                    grok.AppName = config.GrokBuildApp;
            }
        }

        public Boolean AutoApprove
        {
            get { lock (this._lock) return this._autoApprove; }
        }

        public String LastActiveAgent
        {
            get { lock (this._lock) return this._lastActiveAgent; }
        }

        public AgentStatusSnapshot GetAgent(String agentId)
        {
            var normalized = NormalizeAgentId(agentId);
            lock (this._lock)
            {
                return this._agents.TryGetValue(normalized, out var snap)
                    ? snap.Clone()
                    : new AgentStatusSnapshot { Agent = normalized, State = AgentStates.Idle };
            }
        }

        public PendingPermission PeekPendingPermission()
        {
            lock (this._lock)
            {
                return this._pendingPermissions.Count > 0 ? this._pendingPermissions[0] : null;
            }
        }

        public Int32 PendingPermissionCount
        {
            get { lock (this._lock) return this._pendingPermissions.Count; }
        }

        public (Int32 WaitingCount, Int32 DoneCount, Int32 ErrorCount) GetAttentionCounts()
        {
            lock (this._lock)
            {
                var waiting = 0;
                var done = 0;
                var error = 0;
                foreach (var snap in this._agents.Values)
                {
                    if (snap.State == AgentStates.Waiting) waiting++;
                    else if (snap.State == AgentStates.Done) done++;
                    else if (snap.State == AgentStates.Error) error++;
                }
                // Count multiple queued permissions if present
                if (this._pendingPermissions.Count > waiting)
                    waiting = this._pendingPermissions.Count;
                return (waiting, done, error);
            }
        }

        public void ApplyEvent(HookEventPayload payload)
        {
            if (payload == null) return;

            var agentId = NormalizeAgentId(payload.Agent);
            var state = AgentStates.Normalize(payload.State);

            lock (this._lock)
            {
                if (!this._agents.TryGetValue(agentId, out var snap))
                {
                    snap = new AgentStatusSnapshot { Agent = agentId };
                    this._agents[agentId] = snap;
                }

                snap.State = state;
                snap.LastEvent = payload.Event ?? snap.LastEvent;
                if (!String.IsNullOrWhiteSpace(payload.SessionId)) snap.SessionId = payload.SessionId;
                if (!String.IsNullOrWhiteSpace(payload.Project))   snap.Project = payload.Project;
                if (payload.Tool != null)                          snap.Tool = payload.Tool;
                if (payload.Summary != null)                       snap.Summary = payload.Summary;
                if (!String.IsNullOrWhiteSpace(payload.AppName))   snap.AppName = payload.AppName;
                else if (agentId == AgentIds.Claude)
                    snap.AppName = String.IsNullOrWhiteSpace(this._config.ClaudeApp) ? "Claude" : this._config.ClaudeApp;
                snap.UpdatedAt = DateTimeOffset.UtcNow;

                this._lastActiveAgent = agentId;
            }

            this.NotifyChanged();
        }

        public PendingPermission EnqueuePermissionRequest(PermissionRequestPayload payload)
        {
            var agentId = NormalizeAgentId(payload?.Agent ?? AgentIds.Claude);
            var pending = new PendingPermission
            {
                Agent = agentId,
                SessionId = payload?.SessionId ?? String.Empty,
                Project = payload?.Project ?? String.Empty,
                Tool = String.IsNullOrWhiteSpace(payload?.Tool) ? "Permission" : payload.Tool,
                Summary = payload?.Summary ?? String.Empty,
            };

            lock (this._lock)
            {
                this._pendingPermissions.Add(pending);

                if (this._agents.TryGetValue(agentId, out var snap))
                {
                    snap.State = AgentStates.Waiting;
                    snap.LastEvent = "PermissionRequest";
                    snap.Tool = pending.Tool;
                    snap.Summary = pending.Summary;
                    if (!String.IsNullOrWhiteSpace(pending.SessionId)) snap.SessionId = pending.SessionId;
                    if (!String.IsNullOrWhiteSpace(pending.Project))   snap.Project = pending.Project;
                    if (!String.IsNullOrWhiteSpace(payload?.AppName))  snap.AppName = payload.AppName;
                    else if (agentId == AgentIds.Claude)
                        snap.AppName = String.IsNullOrWhiteSpace(this._config.ClaudeApp) ? "Claude" : this._config.ClaudeApp;
                    snap.UpdatedAt = DateTimeOffset.UtcNow;
                }

                this._lastActiveAgent = agentId;
            }

            this.NotifyChanged();
            return pending;
        }

        public void RemovePendingPermission(String id, Boolean resetStateIfEmpty = true)
        {
            Boolean changed = false;
            lock (this._lock)
            {
                var idx = this._pendingPermissions.FindIndex(p => p.Id == id);
                if (idx >= 0)
                {
                    var item = this._pendingPermissions[idx];
                    this._pendingPermissions.RemoveAt(idx);
                    changed = true;

                    if (resetStateIfEmpty &&
                        !this._pendingPermissions.Any(p => p.Agent == item.Agent) &&
                        this._agents.TryGetValue(item.Agent, out var snap) &&
                        snap.State == AgentStates.Waiting)
                    {
                        snap.State = AgentStates.Idle;
                        snap.Tool = String.Empty;
                        snap.UpdatedAt = DateTimeOffset.UtcNow;
                    }
                }
            }

            if (changed)
                this.NotifyChanged();
        }

        public Boolean ResolveNextPermission(Boolean allow, String reason = null)
        {
            PendingPermission next = null;
            lock (this._lock)
            {
                if (this._pendingPermissions.Count == 0)
                    return false;

                next = this._pendingPermissions[0];
                this._pendingPermissions.RemoveAt(0);

                if (this._agents.TryGetValue(next.Agent, out var snap))
                {
                    var stillWaiting = this._pendingPermissions.FirstOrDefault(p => p.Agent == next.Agent);
                    if (stillWaiting != null)
                    {
                        snap.State = AgentStates.Waiting;
                        snap.Tool = stillWaiting.Tool;
                        snap.Summary = stillWaiting.Summary;
                    }
                    else
                    {
                        snap.State = allow ? AgentStates.Working : AgentStates.Idle;
                        snap.Tool = String.Empty;
                    }
                    snap.UpdatedAt = DateTimeOffset.UtcNow;
                }
            }

            var decision = allow
                ? new PermissionDecision { Behavior = "allow", Source = "keypad" }
                : new PermissionDecision { Behavior = "deny", Message = reason ?? "Denied from MX Creative Console", Source = "keypad" };

            next.Completion.TrySetResult(decision);
            this.NotifyChanged();
            return true;
        }

        public Boolean ToggleAutoApprove()
        {
            List<PendingPermission> toAutoAllow = null;
            Boolean newValue;

            lock (this._lock)
            {
                this._autoApprove = !this._autoApprove;
                newValue = this._autoApprove;

                if (newValue && this._pendingPermissions.Count > 0)
                {
                    toAutoAllow = new List<PendingPermission>(this._pendingPermissions);
                    this._pendingPermissions.Clear();
                    foreach (var agentSnap in this._agents.Values.Where(a => a.State == AgentStates.Waiting))
                    {
                        agentSnap.State = AgentStates.Working;
                        agentSnap.Tool = String.Empty;
                        agentSnap.UpdatedAt = DateTimeOffset.UtcNow;
                    }
                }
            }

            if (toAutoAllow != null)
            {
                var decision = new PermissionDecision { Behavior = "allow", Source = "auto-approve" };
                foreach (var p in toAutoAllow)
                    p.Completion.TrySetResult(decision);
            }

            this.NotifyChanged();
            return newValue;
        }

        public void CancelAllPendingPermissions(String reason)
        {
            List<PendingPermission> items;
            lock (this._lock)
            {
                items = new List<PendingPermission>(this._pendingPermissions);
                this._pendingPermissions.Clear();
            }

            var fallback = new PermissionDecision { Behavior = "fallback", Message = reason, Source = "unload" };
            foreach (var p in items)
                p.Completion.TrySetResult(fallback);
        }

        public String GetNextAttentionAgentId()
        {
            lock (this._lock)
            {
                var ordered = new List<String>();

                // Waiting & Error first, then Done
                foreach (var a in this._agents.Values.Where(x => x.State == AgentStates.Waiting || x.State == AgentStates.Error))
                    ordered.Add(a.Agent);
                foreach (var a in this._agents.Values.Where(x => x.State == AgentStates.Done))
                    ordered.Add(a.Agent);

                if (ordered.Count == 0)
                    return this._lastActiveAgent;

                var pick = ordered[this._attentionCycleIndex % ordered.Count];
                this._attentionCycleIndex++;
                return pick;
            }
        }

        public void MarkAgentFocused(String agentId)
        {
            var normalized = NormalizeAgentId(agentId);
            Boolean changed = false;
            lock (this._lock)
            {
                this._lastActiveAgent = normalized;
                // Clearing "done" back to "idle" once Gunther jumps to the window keeps the LCD fresh
                if (this._agents.TryGetValue(normalized, out var snap) && snap.State == AgentStates.Done)
                {
                    snap.State = AgentStates.Idle;
                    snap.UpdatedAt = DateTimeOffset.UtcNow;
                    changed = true;
                }
            }

            if (changed)
                this.NotifyChanged();
        }

        public Object BuildStatusDto()
        {
            lock (this._lock)
            {
                return new
                {
                    ok = true,
                    port = this._config.Port,
                    auto_approve = this._autoApprove,
                    last_active_agent = this._lastActiveAgent,
                    pending_permissions = this._pendingPermissions.Select(p => new
                    {
                        id = p.Id,
                        agent = p.Agent,
                        tool = p.Tool,
                        summary = p.Summary,
                        project = p.Project,
                        created_at = p.CreatedAt,
                    }).ToArray(),
                    agents = this._agents.Values.ToDictionary(a => a.Agent, a => a.Clone()),
                    uptime_seconds = (Int64)(DateTimeOffset.UtcNow - this.StartedAt).TotalSeconds,
                };
            }
        }

        public static String NormalizeAgentId(String raw)
        {
            var clean = (raw ?? AgentIds.Claude).Trim().ToLowerInvariant();
            if (clean.Contains("grok") || clean.Contains("cursor"))
                return AgentIds.GrokBuild;
            return AgentIds.Claude;
        }

        private void NotifyChanged()
        {
            var handlers = this.StateChanged;
            if (handlers == null) return;

            foreach (var d in handlers.GetInvocationList())
            {
                try
                {
                    ((Action)d).Invoke();
                }
                catch (Exception ex)
                {
                    PluginLog.Warning(ex, "StateChanged subscriber threw an exception");
                }
            }
        }
    }
}
