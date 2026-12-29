#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
CSPROJ="$SCRIPT_DIR/src/AgentDeckPlugin/AgentDeckPlugin.csproj"
PLUGIN_API_DLL="/Applications/Utilities/LogiPluginService.app/Contents/MonoBundle/PluginApi.dll"
PLUGINS_DIR="$HOME/Library/Application Support/Logi/LogiPluginService/Plugins"
AGENT_DECK_DIR="$HOME/.agent-deck"
HOOKS_DEST="$AGENT_DECK_DIR/hooks"
CONFIG_FILE="$AGENT_DECK_DIR/config.json"

echo "=== MX Agent Deck Installer (macOS) ==="

if [ "$(uname -s)" != "Darwin" ]; then
  echo "Error: install-mac.sh is intended for macOS." >&2
  exit 1
fi

# 1. Check Logi Plugin Service (comes with Logi Options+)
if [ ! -f "$PLUGIN_API_DLL" ]; then
  echo "Error: PluginApi.dll not found at:" >&2
  echo "  $PLUGIN_API_DLL" >&2
  echo "Please install or update Logi Options+ first, then re-run this script." >&2
  exit 1
fi
echo "[ok] Found Logi PluginApi.dll"

# 2. Check .NET SDK
if ! command -v dotnet >/dev/null 2>&1; then
  echo "Error: dotnet SDK not found." >&2
  echo "Install .NET 10 SDK with: brew install --cask dotnet-sdk" >&2
  exit 1
fi
DOTNET_VER="$(dotnet --version)"
echo "[ok] Found dotnet SDK $DOTNET_VER"
case "$DOTNET_VER" in
  10.*) ;;
  8.*)
    echo "[note] Detected .NET 8 SDK. If build fails targeting net10.0, either install .NET 10 SDK"
    echo "       or change <TargetFramework>net10.0</TargetFramework> to net8.0 in:"
    echo "       $CSPROJ"
    ;;
esac

# 3. Check jq (needed by hook scripts)
if ! command -v jq >/dev/null 2>&1; then
  echo "[warn] jq is not installed. Hook scripts need jq. Install it with: brew install jq"
else
  echo "[ok] Found jq ($(jq --version))"
fi

# 4. Install hook scripts to ~/.agent-deck/hooks/
mkdir -p "$HOOKS_DEST"
cp "$SCRIPT_DIR/hooks/claude-hook.sh" "$HOOKS_DEST/claude-hook.sh"
cp "$SCRIPT_DIR/hooks/grok-build-hook.sh" "$HOOKS_DEST/grok-build-hook.sh"
chmod +x "$HOOKS_DEST/claude-hook.sh" "$HOOKS_DEST/grok-build-hook.sh"
echo "[ok] Installed hook scripts to $HOOKS_DEST"

# 5. Create default ~/.agent-deck/config.json if missing (never overwrite existing)
if [ ! -f "$CONFIG_FILE" ]; then
  cat > "$CONFIG_FILE" <<'EOF'
{
  "port": 17325,
  "permissionTimeoutSeconds": 120,
  "claudeApp": "Terminal",
  "grokBuildApp": "Grok Build",
  "grokBuildFallbackApp": "Cursor",
  "verifyCommand": "/verify",
  "claudeNewSessionCommand": "/clear",
  "grokBuildNewSessionKey": "l",
  "grokBuildNewSessionModifiers": ["command"],
  "dictateShortcutKeyCode": 49,
  "dictateShortcutModifiers": ["option"],
  "dygmaGlowUrl": "http://127.0.0.1:17326",
  "meetingLeadMinutes": 5,
  "startNotionRecorder": true,
  "calendarIcsUrl": "",
  "daylineStatePath": "~/Library/Application Support/Dayline/state.json",
  "focusShortcutName": "Toggle Focus",
  "pauseMediaOnFocus": true
}
EOF
  echo "[ok] Created default config at $CONFIG_FILE"
else
  echo "[ok] Keeping existing config at $CONFIG_FILE (new defaults apply automatically)"
fi

# 6. Build the C# plugin (PostBuild automatically copies package/ and links to LogiPluginService)
echo "Building AgentDeckPlugin..."
dotnet build "$CSPROJ" -c Release

# Ensure .link file points cleanly to the built Release folder
mkdir -p "$PLUGINS_DIR"
BUILT_DIR="$SCRIPT_DIR/bin/Release/"
echo "$BUILT_DIR" > "$PLUGINS_DIR/AgentDeckPlugin.link"
echo "[ok] Linked plugin at: $PLUGINS_DIR/AgentDeckPlugin.link -> $BUILT_DIR"

# 7. Reload plugin in Logi Plugin Service
open "loupedeck:plugin/AgentDeck/reload" >/dev/null 2>&1 || true

echo ""
echo "=== Done! Next steps ==="
echo "1. If Agent Deck does not appear in Logi Options+ immediately, restart Logi Options+ / Logi Plugin Service."
echo "2. Grant Accessibility permission to Logi Plugin Service in:"
echo "   System Settings -> Privacy & Security -> Accessibility"
echo "   (Needed for Verify / Stop / Dictate / New Session / Notion /meet keystrokes.)"
echo "3. For Smart Meeting calendar countdowns, allow Calendar access for Logi Plugin Service (or set calendarIcsUrl in ~/.agent-deck/config.json)."
echo "4. For Focus / DND, create a 1-action Apple Shortcut named 'Toggle Focus' (Set Focus -> Toggle Do Not Disturb)."
echo "5. Merge the hook snippets into your agent configs (we did NOT touch your existing files):"
echo "   - Claude Code:  merge $SCRIPT_DIR/hooks/claude-settings.snippet.json -> ~/.claude/settings.json"
echo "   - Grok Build:   merge $SCRIPT_DIR/hooks/cursor-hooks.snippet.json    -> ~/.cursor/hooks.json"
echo "6. Smoke test right away:"
echo "   curl -s http://127.0.0.1:17325/api/status | jq ."
