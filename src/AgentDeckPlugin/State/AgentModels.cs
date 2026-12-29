namespace Loupedeck.AgentDeckPlugin.State
{
    using System;
    using System.Text.Json.Serialization;
    using System.Threading.Tasks;

    public static class AgentIds
    {
        public const String Claude = "claude";
        public const String GrokBuild = "grok-build";
    }

    public static class AgentStates
    {
        public const String Idle = "idle";
        public const String Working = "working";
        public const String Waiting = "waiting";
        public const String Done = "done";
        public const String Error = "error";

        public static String Normalize(String raw) =>
            (raw ?? Idle).Trim().ToLowerInvariant() switch
            {
                "idle" => Idle,
                "working" or "running" or "busy" => Working,
                "waiting" or "permission" or "attention" => Waiting,
                "done" or "completed" or "finished" => Done,
                "error" or "failed" => Error,
                _ => Idle,
            };
    }

    public class HookEventPayload
    {
        [JsonPropertyName("agent")]
        public String Agent { get; set; }

        [JsonPropertyName("event")]
        public String Event { get; set; }

        [JsonPropertyName("state")]
        public String State { get; set; }

        [JsonPropertyName("session_id")]
        public String SessionId { get; set; }

        [JsonPropertyName("project")]
        public String Project { get; set; }

        [JsonPropertyName("tool")]
        public String Tool { get; set; }

        [JsonPropertyName("summary")]
        public String Summary { get; set; }

        [JsonPropertyName("app_name")]
        public String AppName { get; set; }
    }

    public class PermissionRequestPayload
    {
        [JsonPropertyName("agent")]
        public String Agent { get; set; } = AgentIds.Claude;

        [JsonPropertyName("session_id")]
        public String SessionId { get; set; }

        [JsonPropertyName("project")]
        public String Project { get; set; }

        [JsonPropertyName("tool")]
        public String Tool { get; set; }

        [JsonPropertyName("summary")]
        public String Summary { get; set; }

        [JsonPropertyName("app_name")]
        public String AppName { get; set; }
    }

    public class PermissionDecision
    {
        [JsonPropertyName("behavior")]
        public String Behavior { get; set; } = "fallback";

        [JsonPropertyName("message")]
        public String Message { get; set; }

        [JsonPropertyName("source")]
        public String Source { get; set; }
    }

    public class AgentStatusSnapshot
    {
        [JsonPropertyName("agent")]
        public String Agent { get; set; }

        [JsonPropertyName("state")]
        public String State { get; set; } = AgentStates.Idle;

        [JsonPropertyName("event")]
        public String LastEvent { get; set; } = String.Empty;

        [JsonPropertyName("session_id")]
        public String SessionId { get; set; } = String.Empty;

        [JsonPropertyName("project")]
        public String Project { get; set; } = String.Empty;

        [JsonPropertyName("tool")]
        public String Tool { get; set; } = String.Empty;

        [JsonPropertyName("summary")]
        public String Summary { get; set; } = String.Empty;

        [JsonPropertyName("app_name")]
        public String AppName { get; set; } = String.Empty;

        [JsonPropertyName("updated_at")]
        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

        public AgentStatusSnapshot Clone() => (AgentStatusSnapshot)this.MemberwiseClone();
    }

    public class PendingPermission
    {
        public String Id { get; } = Guid.NewGuid().ToString("N");
        public String Agent { get; set; } = AgentIds.Claude;
        public String SessionId { get; set; } = String.Empty;
        public String Project { get; set; } = String.Empty;
        public String Tool { get; set; } = "Tool";
        public String Summary { get; set; } = String.Empty;
        public DateTimeOffset CreatedAt { get; } = DateTimeOffset.UtcNow;
        public TaskCompletionSource<PermissionDecision> Completion { get; } =
            new TaskCompletionSource<PermissionDecision>(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
