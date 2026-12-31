namespace Loupedeck.AgentDeckPlugin.Helpers
{
    using System;
    using System.IO;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    public class AgentDeckConfig
    {
        [JsonPropertyName("port")]
        public Int32 Port { get; set; } = 17325;

        [JsonPropertyName("permissionTimeoutSeconds")]
        public Int32 PermissionTimeoutSeconds { get; set; } = 120;

        [JsonPropertyName("claudeApp")]
        public String ClaudeApp { get; set; } = "Claude";

        [JsonPropertyName("grokBuildApp")]
        public String GrokBuildApp { get; set; } = "Grok Build";

        [JsonPropertyName("grokBuildFallbackApp")]
        public String GrokBuildFallbackApp { get; set; } = "Cursor";

        [JsonPropertyName("verifyCommand")]
        public String VerifyCommand { get; set; } = "/verify";

        [JsonPropertyName("claudeNewSessionCommand")]
        public String ClaudeNewSessionCommand { get; set; } = "/clear";

        [JsonPropertyName("grokBuildNewSessionKey")]
        public String GrokBuildNewSessionKey { get; set; } = "l";

        [JsonPropertyName("grokBuildNewSessionModifiers")]
        public String[] GrokBuildNewSessionModifiers { get; set; } = new[] { "command" };

        // Desk & Calls tiles (Smart Meeting, Dayline, Focus/DND)
        [JsonPropertyName("dygmaGlowUrl")]
        public String DygmaGlowUrl { get; set; } = "http://127.0.0.1:17326";

        // Retained for compatibility with older configs. Joining never starts before the meeting.
        [JsonPropertyName("meetingLeadMinutes")]
        public Int32 MeetingLeadMinutes { get; set; } = 0;

        [JsonPropertyName("meetingGraceMinutes")]
        public Int32 MeetingGraceMinutes { get; set; } = 5;

        [JsonPropertyName("startNotionRecorder")]
        public Boolean StartNotionRecorder { get; set; } = true;

        [JsonPropertyName("calendarIcsUrl")]
        public String CalendarIcsUrl { get; set; } = "";

        [JsonPropertyName("daylineStatePath")]
        public String DaylineStatePath { get; set; } = "~/Library/Application Support/Dayline/state.json";

        [JsonPropertyName("focusShortcutName")]
        public String FocusShortcutName { get; set; } = "Toggle Focus";

        [JsonPropertyName("pauseMediaOnFocus")]
        public Boolean PauseMediaOnFocus { get; set; } = true;

        public static String ConfigDirectory =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".agent-deck");

        public static String ConfigPath => Path.Combine(ConfigDirectory, "config.json");

        public static AgentDeckConfig LoadOrCreateDefault()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    var json = File.ReadAllText(ConfigPath);
                    var loaded = JsonSerializer.Deserialize<AgentDeckConfig>(json);
                    if (loaded != null)
                    {
                        if (loaded.Port < 1024 || loaded.Port > 65535)
                            loaded.Port = 17325;
                        if (loaded.PermissionTimeoutSeconds < 5)
                            loaded.PermissionTimeoutSeconds = 120;
                        // Ignore early-start values left over from older configs.
                        loaded.MeetingLeadMinutes = 0;
                        if (loaded.MeetingGraceMinutes < 0 || loaded.MeetingGraceMinutes > 60)
                            loaded.MeetingGraceMinutes = 5;
                        if (String.IsNullOrWhiteSpace(loaded.ClaudeApp))
                            loaded.ClaudeApp = "Claude";
                        if (String.IsNullOrWhiteSpace(loaded.DygmaGlowUrl))
                            loaded.DygmaGlowUrl = "http://127.0.0.1:17326";
                        if (String.IsNullOrWhiteSpace(loaded.DaylineStatePath))
                            loaded.DaylineStatePath = "~/Library/Application Support/Dayline/state.json";
                        if (String.IsNullOrWhiteSpace(loaded.FocusShortcutName))
                            loaded.FocusShortcutName = "Toggle Focus";
                        return loaded;
                    }
                }

                var defaults = new AgentDeckConfig();
                Directory.CreateDirectory(ConfigDirectory);
                var serialized = JsonSerializer.Serialize(defaults, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(ConfigPath, serialized + Environment.NewLine);
                return defaults;
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, "Failed to load ~/.agent-deck/config.json; using defaults.");
                return new AgentDeckConfig();
            }
        }
    }
}
