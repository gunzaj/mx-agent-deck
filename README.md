# MX Agent Deck — Live Desk & Coding-Agent Tiles for Logitech MX Creative Console

Eleven stateful LCD tiles for the **Logitech MX Creative Console** on macOS: live call lifecycle & mic status, Dayline break/focus status, Do Not Disturb toggle, plus full control and live visual feedback for **Claude Code** and **Grok Build**.

Built on the official C# **Logi Actions SDK** (.NET 10) with an embedded local HTTP listener (`127.0.0.1:17325`), fail-open shell hooks, and automatic sync with [dygma-agent-glow](https://github.com/gunzaj/dygma-agent-glow).

---

## What It Does (All 11 LCD Tiles)

Every tile shows up individually in **Logi Options+ → Plugins → Agent Deck** so you can place them on any page.

### Desk & Calls (3 tiles)

| Tile | Live LCD Visual | On Press |
| --- | --- | --- |
| **Smart Meeting** | Idle: `NEXT 14:00` or `NO CALLS`. From meeting start through 5m after start: pulsing amber `JOIN · NOW` (first minute) or `JOIN · +3m` + title. In call: emerald `MIC LIVE` or magenta `MUTED` with remaining time badge (turns amber/red at ≤2m left). | From the start time up to 5 minutes after start (inclusive): opens the Meet/Zoom/Teams link and starts Notion's `/meet` recorder. Outside this window, including any time before the meeting starts: only refreshes the calendar. During call: **always toggles mic mute** (never auto-hangs up). |
| **Dayline** | Dim `IDLE` or `BREAK in 24m`; pulsing teal `BREAK DUE NOW`; green `ON BREAK`; indigo `FOCUS 18m`. Reads `Dayline/state.json` directly. | Brings **Dayline** to the foreground. |
| **Focus / DND** | Dark `FOCUS OFF` vs. clearly lit violet `FOCUS ON` (`DND ACTIVE`) so you never forget DND is still on. | Runs your `Toggle Focus` Apple Shortcut and pauses active Spotify/Music playback when turning Focus on (without launching Music.app). |

### Coding Agents (8 tiles)

| Group | Tile | Live LCD Visual | On Press |
| --- | --- | --- | --- |
| **Status** | **Claude Status** | Green `IDLE`, Blue `WORKING`, Amber `APPROVE?` + tool name, Teal `DONE`, Red `ERROR` | Focuses the Claude desktop app (`Claude`) by default |
| **Status** | **Grok Build Status** | Green `IDLE`, Blue `WORKING`, Teal `DONE`, Red `ERROR` | Focuses Grok Build (falls back to Cursor) |
| **Status** | **Agent Attention** | Dark `ALL CLEAR`, Amber `1 WAITING`, Teal `1 DONE`, Red `1 ERROR` | Cycles focus to the next agent needing you |
| **Controls** | **Approve Prompt** | Dim when idle; bright Green `ALLOW` + tool name (`Bash`, `Edit`, etc.) when waiting | Approves the waiting Claude Code permission prompt physically |
| **Controls** | **Stop / Deny** | Dim when idle; bright Red `DENY` (waiting) or `STOP` (working) | Denies a pending permission prompt, or sends `Esc` to interrupt |
| **Controls** | **Run Verify** | Teal `VERIFY` (`/verify`) | Focuses the active agent and sends `/verify` + Return |
| **Flow** | **Auto-Approve** | Dark `AUTO OFF` vs. Amber `AUTO ON` | Toggles hands-free auto-approval for Claude Code permission hooks |
| **Flow** | **New Session** | Green `NEW` (`/clear` or `NEW CHAT`) | Starts a clean session in the active agent (`/clear` + Return in Claude, `⌘L` in Grok Build) |

---

## Suggested 2-Page Layout

Keep your everyday desk tiles on **Page 1** and your coding agents on **Page 2**:

- **Page 1 (Global / Desk & Calls):** Put **Smart Meeting**, **Dayline**, **Focus / DND**, and **Agent Attention** alongside your favorite global shortcuts (End Call, window snaps, Slack/Notion). Even on Page 1, **Agent Attention** stays dark until Claude Code or Grok Build needs you.
- **Page 2 (Coding Agents):** Drag the 8 coding-agent tiles (**Status**, **Controls**, **Flow**) onto the 3×3 grid.

Use the physical `<` / `>` buttons on the Keypad to switch pages anytime.

---

## Why I Built It

Static macro keys are fine, but the whole point of having tiny LCD screens on the MX Creative Console is seeing live state at a glance — whether my mic is muted on a call, whether a meeting starts in 3 minutes, whether Focus is still on, or whether an AI coding agent is blocked waiting for approval.

---

## How to Run It (macOS)

### Prerequisites
- **Logi Options+** installed (provides `/Applications/Utilities/LogiPluginService.app/Contents/MonoBundle/PluginApi.dll`)
- **.NET 10 SDK**: `brew install --cask dotnet-sdk`
  - *Note:* If your Logi Plugin Service is older than 6.4 (.NET 8), change `<TargetFramework>net10.0</TargetFramework>` to `net8.0` in `src/AgentDeckPlugin/AgentDeckPlugin.csproj`.
- **jq**: `brew install jq`

### Install & Build
```bash
git clone https://github.com/gunzaj/mx-agent-deck.git ~/mx-agent-deck
cd ~/mx-agent-deck
./install-mac.sh
```

`install-mac.sh` verifies your tools, installs the agent hooks to `~/.agent-deck/hooks/`, creates `~/.agent-deck/config.json` (without overwriting an existing one), compiles the C# plugin, links it into Logi Plugin Service, and reloads it.

### Quick macOS Setup for the 3 Desk Tiles
1. **Focus / DND (20-second Apple Shortcut):**
   - Open the **Shortcuts** app on your Mac → click **+** to create a new shortcut.
   - Name it **`Toggle Focus`** (exact name).
   - Add one action: **Set Focus** → change *Turn* to **Toggle** → **Do Not Disturb**.
   - Done! Pressing **Focus / DND** on the MX Console runs `shortcuts run "Toggle Focus"` directly.
2. **Smart Meeting calendar access:**
   - Queries macOS Calendar via EventKit without opening Calendar.app. Allow **Calendars** permission if macOS prompts for Logi Plugin Service — or paste a private Google Calendar iCal link into `calendarIcsUrl` in `~/.agent-deck/config.json`.
3. **Accessibility permission:**
   - Allow **Logi Plugin Service** in **System Settings → Privacy & Security → Accessibility** so Notion `/meet`, Verify, Stop, and New Session keystrokes work.
4. **Automatic sync with `dygma-agent-glow`:**
   - If [dygma-agent-glow](https://github.com/gunzaj/dygma-agent-glow) is running on `http://127.0.0.1:17326`, **Smart Meeting** automatically reads its live `call_muted` state and posts mute toggles back to `/api/signal` so your keyboard underglow and MX Console stay in lockstep.

---

## Connect Claude Code & Grok Build Hooks

The installer does **not** overwrite your existing hook configs. Merge these two snippets:

1. **Claude Code (`~/.claude/settings.json`):** merge `hooks/claude-settings.snippet.json`.
   - `claude-hook.sh` automatically ignores runs where `CURSOR_VERSION` is set so Grok Build's third-party hook import never double-fires as Claude.
2. **Grok Build (`~/.cursor/hooks.json`):** merge `hooks/cursor-hooks.snippet.json`.
   - Intentionally skips `preToolUse` to avoid the idle extension-host hook denial issue.

---

## Configuration (`~/.agent-deck/config.json`)

```json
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
```

`claudeApp` defaults to the Claude desktop app (`Claude`). Smart Meeting never joins or starts transcription before the scheduled start. It is available from the start time through `meetingGraceMinutes` (default `5`) after the start. `meetingLeadMinutes` remains in the config for compatibility and is always treated as `0`, including values saved by older versions.

Existing configs keep their saved values during installation. To update an existing config, run:

```bash
jq '.claudeApp = "Claude" | .meetingLeadMinutes = 0 | .meetingGraceMinutes = 5 | del(.dictateShortcutKeyCode, .dictateShortcutModifiers)' ~/.agent-deck/config.json > ~/.agent-deck/config.json.tmp && mv ~/.agent-deck/config.json.tmp ~/.agent-deck/config.json
```

After editing `config.json`, reload the plugin with:
```bash
open loupedeck:plugin/AgentDeck/reload
```

---

## Instant Smoke Test

```bash
# Check plugin server status
curl -s http://127.0.0.1:17325/api/status | jq .

# Light up Claude Status (Blue = WORKING)
curl -s -X POST http://127.0.0.1:17325/api/event \
  -H "Content-Type: application/json" \
  -d '{"agent":"claude","event":"UserPromptSubmit","state":"working","project":"trezor-suite"}'
```

---

## Status

**Active** — daily-driver plugin for macOS + Logitech MX Creative Console.
