#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
CSPROJ="$SCRIPT_DIR/src/AgentDeckPlugin/AgentDeckPlugin.csproj"
PLUGIN_API_DLL="/Applications/Utilities/LogiPluginService.app/Contents/MonoBundle/PluginApi.dll"
PLUGINS_DIR="$HOME/Library/Application Support/Logi/LogiPluginService/Plugins"
AGENT_DECK_DIR="$HOME/.agent-deck"
HOOKS_DEST="$AGENT_DECK_DIR/hooks"
CONFIG_FILE="$AGENT_DECK_DIR/config.json"
PACKAGE_OUT="$HOME/Downloads/AgentDeck.lplug4"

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
  cat > "$CONFIG_FILE" <<'JSON'
{
  "port": 17325,
  "permissionTimeoutSeconds": 120,
  "claudeApp": "Claude",
  "grokBuildApp": "Grok Build",
  "grokBuildFallbackApp": "Cursor",
  "verifyCommand": "/verify",
  "claudeNewSessionCommand": "/clear",
  "grokBuildNewSessionKey": "l",
  "grokBuildNewSessionModifiers": ["command"],
  "dygmaGlowUrl": "http://127.0.0.1:17326",
  "meetingLeadMinutes": 0,
  "meetingGraceMinutes": 5,
  "startNotionRecorder": true,
  "calendarIcsUrl": "",
  "daylineStatePath": "~/Library/Application Support/Dayline/state.json",
  "focusShortcutName": "Toggle Focus",
  "pauseMediaOnFocus": true
}
JSON
  echo "[ok] Created default config at $CONFIG_FILE"
else
  echo "[ok] Keeping existing config at $CONFIG_FILE (missing settings use new defaults; saved values are preserved)"
  echo "     To switch to the Claude desktop app and update meeting settings, run:"
  cat <<'MIGRATE'
jq '.claudeApp = "Claude" | .meetingLeadMinutes = 0 | .meetingGraceMinutes = 5 | del(.dictateShortcutKeyCode, .dictateShortcutModifiers)' ~/.agent-deck/config.json > ~/.agent-deck/config.json.tmp && mv ~/.agent-deck/config.json.tmp ~/.agent-deck/config.json
MIGRATE
fi

# 6. Remove any stale .link file (Logi Plugin Service 6.4+ rejects unsigned .link folders)
rm -f "$PLUGINS_DIR/AgentDeckPlugin.link"

# 7. Build the C# plugin
echo "Building AgentDeckPlugin..."
dotnet build "$CSPROJ" -c Release

# 8. Pack and verify .lplug4 using LogiPluginTool
export PATH="$HOME/.dotnet/tools:$PATH"
if ! command -v logiplugintool >/dev/null 2>&1; then
  echo "Installing LogiPluginTool..."
  dotnet tool install --global LogiPluginTool
fi

BUILT_DIR="$SCRIPT_DIR/bin/Release"
find "$BUILT_DIR" -name .DS_Store -delete
rm -f "$PACKAGE_OUT"
mkdir -p "$(dirname "$PACKAGE_OUT")"

echo "Packing $PACKAGE_OUT..."
DOTNET_ROLL_FORWARD=Major logiplugintool pack "$BUILT_DIR/" "$PACKAGE_OUT"
DOTNET_ROLL_FORWARD=Major logiplugintool verify "$PACKAGE_OUT"
echo "[ok] Verified package at: $PACKAGE_OUT"

echo ""
echo "=== Opening $PACKAGE_OUT in Logi Options+ ==="
echo "Make sure the Logi Options+ window is OPEN and signed in."
echo "Switch to the Logi Options+ window yourself:"
echo "  1. Click the '+' (Add plugin) button in Logi Options+ to see the Agent Deck prompt"
echo "  2. Check 'I understand the risk' -> click Install"
echo "  3. After 'Done', click Approve / Load in the right-hand panel"
echo "  4. Smoke test: curl -s http://127.0.0.1:17325/api/status | jq ."
echo ""
SERVICE_TOOL="/Applications/Utilities/LogiPluginService.app/Contents/Resources/LogiPluginServiceTool.app"
if [ -d "$SERVICE_TOOL" ]; then
  open -a "$SERVICE_TOOL" "$PACKAGE_OUT"
else
  open "$PACKAGE_OUT"
fi
