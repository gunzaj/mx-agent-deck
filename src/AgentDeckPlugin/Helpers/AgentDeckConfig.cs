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
        public String ClaudeApp { get; set; } = "Terminal";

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

        // Fluid Voice hotkey (macOS key code + modifiers).
        // Default: Option+Space (key code 49). Adjust to match your Fluid Voice shortcut.
        [JsonPropertyName("dictateShortcutKeyCode")]
        public Int32 DictateShortcutKeyCode { get; set; } = 49;

        [JsonPropertyName("dictateShortcutModifiers")]
        public String[] DictateShortcutModifiers { get; set; } = new[] { "option" };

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
