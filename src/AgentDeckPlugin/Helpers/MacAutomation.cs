namespace Loupedeck.AgentDeckPlugin.Helpers
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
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

        public static Boolean OpenUrl(String url)
        {
            if (!OperatingSystem.IsMacOS() || String.IsNullOrWhiteSpace(url))
                return false;

            var trimmed = url.Trim();
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
                return false;

            var scheme = uri.Scheme.ToLowerInvariant();
            if (scheme != "https" && scheme != "http" && scheme != "zoommtg" && scheme != "msteams")
                return false;

            var (ok, _, err) = RunProcessCapture("/usr/bin/open", new[] { trimmed }, 3000);
            if (!ok && !String.IsNullOrWhiteSpace(err))
                PluginLog.Warning($"OpenUrl failed for '{trimmed}': {err.Trim()}");
            return ok;
        }

        public static Int32? GetMicInputVolume()
        {
            if (!OperatingSystem.IsMacOS())
                return null;

            var (ok, stdout, _) = RunProcessCapture(
                "/usr/bin/osascript",
                new[] { "-e", "input volume of (get volume settings)" },
                1500);

            if (ok && Int32.TryParse(stdout.Trim(), out var vol))
                return Math.Clamp(vol, 0, 100);

            return null;
        }

        public static Boolean SetMicInputVolume(Int32 volume)
        {
            if (!OperatingSystem.IsMacOS())
                return false;

            var clamped = Math.Clamp(volume, 0, 100);
            var (ok, _, err) = RunProcessCapture(
                "/usr/bin/osascript",
                new[] { "-e", $"set volume input volume {clamped}" },
                2000);

            if (!ok && !String.IsNullOrWhiteSpace(err))
                PluginLog.Warning($"SetMicInputVolume({clamped}) failed: {err.Trim()}");
            return ok;
        }

        public static void StartNotionMeetRecorder()
        {
            if (!OperatingSystem.IsMacOS())
                return;

            if (!FocusApp("Notion"))
            {
                PluginLog.Warning("StartNotionMeetRecorder: Notion app could not be focused.");
                return;
            }

            Thread.Sleep(500);
            SendKeystroke("n", new[] { "command" });
            Thread.Sleep(350);
            TypeLineAndEnter("/meet", delayBeforeMs: 0);
        }

        public static (Boolean Success, String Error) RunShortcut(String shortcutName)
        {
            if (!OperatingSystem.IsMacOS() || String.IsNullOrWhiteSpace(shortcutName))
                return (false, "Unsupported platform or empty shortcut name.");

            var (ok, _, err) = RunProcessCapture(
                "/usr/bin/shortcuts",
                new[] { "run", shortcutName.Trim() },
                6000);

            if (!ok)
            {
                var msg = String.IsNullOrWhiteSpace(err)
                    ? $"Shortcut '{shortcutName}' failed. Create an Apple Shortcut named '{shortcutName}' with one action: Set Focus -> Toggle Do Not Disturb."
                    : err.Trim();
                PluginLog.Warning($"RunShortcut('{shortcutName}'): {msg}");
                return (false, msg);
            }

            return (true, String.Empty);
        }

        public static void PauseActiveMedia()
        {
            if (!OperatingSystem.IsMacOS())
                return;

            // Only pause apps that are ALREADY running so we never launch Music.app or Spotify.
            var script =
                "if application \"Spotify\" is running then\n" +
                "  tell application \"Spotify\" to if player state is playing then pause\n" +
                "end if\n" +
                "if application \"Music\" is running then\n" +
                "  tell application \"Music\" to if player state is playing then pause\n" +
                "end if";

            RunAppleScript(script);
        }

        public static (Boolean Success, String Stdout, String Stderr) RunProcessCapture(
            String fileName,
            IEnumerable<String> args,
            Int32 timeoutMs = 3000)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    UseShellExecute = false,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true,
                };

                if (args != null)
                {
                    foreach (var a in args)
                        psi.ArgumentList.Add(a);
                }

                using var proc = Process.Start(psi);
                if (proc == null)
                    return (false, String.Empty, "Process failed to start.");

                var stdoutTask = proc.StandardOutput.ReadToEndAsync();
                var stderrTask = proc.StandardError.ReadToEndAsync();

                if (!proc.WaitForExit(timeoutMs))
                {
                    try { proc.Kill(entireProcessTree: true); } catch { /* best effort */ }
                    return (false, String.Empty, $"Process timed out after {timeoutMs}ms.");
                }

                var stdout = stdoutTask.GetAwaiter().GetResult();
                var stderr = stderrTask.GetAwaiter().GetResult();
                return (proc.ExitCode == 0, stdout ?? String.Empty, stderr ?? String.Empty);
            }
            catch (Exception ex)
            {
                return (false, String.Empty, ex.Message);
            }
        }

        private static Boolean TryOpenApp(String appName)
        {
            var (ok, _, err) = RunProcessCapture("/usr/bin/open", new[] { "-a", appName }, 3000);
            if (!ok && !String.IsNullOrWhiteSpace(err))
                PluginLog.Warning($"TryOpenApp failed for '{appName}': {err.Trim()}");
            return ok;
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

            var (ok, _, err) = RunProcessCapture("/usr/bin/osascript", new[] { "-e", script }, 3000);
            if (!ok && !String.IsNullOrWhiteSpace(err))
                PluginLog.Warning($"osascript failed: {err.Trim()}");
        }
    }
}
