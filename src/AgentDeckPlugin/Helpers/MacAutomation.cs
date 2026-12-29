namespace Loupedeck.AgentDeckPlugin.Helpers
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Linq;
    using System.Threading;

    public static class MacAutomation
    {
        public static Boolean FocusApp(String appName, String fallbackAppName = null)
        {
            if (!OperatingSystem.IsMacOS())
            {
                PluginLog.Warning("MacAutomation.FocusApp called on non-macOS platform.");
                return false;
            }

            if (!String.IsNullOrWhiteSpace(appName) && TryOpenApp(appName))
                return true;

            if (!String.IsNullOrWhiteSpace(fallbackAppName) && TryOpenApp(fallbackAppName))
                return true;

            return false;
        }

        private static Boolean TryOpenApp(String appName)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "/usr/bin/open",
                    UseShellExecute = false,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true,
                };
                psi.ArgumentList.Add("-a");
                psi.ArgumentList.Add(appName);

                using var proc = Process.Start(psi);
                if (proc == null) return false;
                proc.WaitForExit(3000);
                return proc.ExitCode == 0;
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, $"TryOpenApp failed for '{appName}'");
                return false;
            }
        }

        public static void SendEscape() => SendKeyCode(53, Array.Empty<String>());

        public static void SendReturn() => SendKeyCode(36, Array.Empty<String>());

        public static void SendKeyCode(Int32 keyCode, String[] modifiers)
        {
            var modClause = BuildModifierClause(modifiers);
            var script = $"tell application \"System Events\" to key code {keyCode}{modClause}";
            RunAppleScript(script);
        }

        public static void SendKeystroke(String key, String[] modifiers)
        {
            if (String.IsNullOrEmpty(key)) return;
            var escaped = EscapeAppleScriptString(key);
            var modClause = BuildModifierClause(modifiers);
            var script = $"tell application \"System Events\" to keystroke \"{escaped}\"{modClause}";
            RunAppleScript(script);
        }

        public static void TypeLineAndEnter(String text, Int32 delayBeforeMs = 150)
        {
            if (String.IsNullOrEmpty(text)) return;
            if (delayBeforeMs > 0) Thread.Sleep(delayBeforeMs);

            var escaped = EscapeAppleScriptString(text);
            var script =
                "tell application \"System Events\"\n" +
                $"  keystroke \"{escaped}\"\n" +
                "  delay 0.05\n" +
                "  key code 36\n" +
                "end tell";
            RunAppleScript(script);
        }

        private static String BuildModifierClause(String[] modifiers)
        {
            if (modifiers == null || modifiers.Length == 0)
                return String.Empty;

            var mapped = new List<String>();
            foreach (var m in modifiers)
            {
                switch (m?.Trim().ToLowerInvariant())
                {
                    case "cmd":
                    case "command":
                        mapped.Add("command down");
                        break;
                    case "opt":
                    case "option":
                    case "alt":
                        mapped.Add("option down");
                        break;
                    case "ctrl":
                    case "control":
                        mapped.Add("control down");
                        break;
                    case "shift":
                        mapped.Add("shift down");
                        break;
                }
            }

            if (mapped.Count == 0)
                return String.Empty;

            return $" using {{{String.Join(", ", mapped)}}}";
        }

        private static String EscapeAppleScriptString(String input) =>
            input.Replace("\\", "\\\\").Replace("\"", "\\\"");

        private static void RunAppleScript(String script)
        {
            if (!OperatingSystem.IsMacOS())
                return;

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "/usr/bin/osascript",
                    UseShellExecute = false,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true,
                };
                psi.ArgumentList.Add("-e");
                psi.ArgumentList.Add(script);

                using var proc = Process.Start(psi);
                if (proc == null) return;
                proc.WaitForExit(3000);
                if (proc.ExitCode != 0)
                {
                    var err = proc.StandardError.ReadToEnd();
                    PluginLog.Warning($"osascript exited {proc.ExitCode}: {err.Trim()}");
                }
            }
            catch (Exception ex)
            {
                PluginLog.Error(ex, "RunAppleScript failed");
            }
        }
    }
}
