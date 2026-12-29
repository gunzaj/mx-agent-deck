# MX Agent Deck

A plugin for the Logitech MX Creative Console that shows what Claude Code and Grok Build are doing on the LCD keys, with one-tap buttons to approve, stop, verify, dictate and start a new session.

<!-- Add a quick phone photo or GIF here -->

## Why I built it

I run coding agents while doing other things, and I kept switching windows just to see if one of them was waiting for me. I wanted that on the console next to my keyboard, and I wanted to keep my normal shortcuts on page 1.

## The 9 LCD keys

Each action shows up as its own tile in Logi Options+ under **Plugins → Agent Deck**, so you can put them wherever you like.

| Row | Key | What the key shows | On press |
| --- | --- | --- | --- |
| 1 | **Claude Status** | Green `IDLE`, blue `WORKING`, amber `APPROVE?` + tool name, teal `DONE`, red `ERROR` | Focuses your Claude Code window |
| 1 | **Grok Build Status** | Green `IDLE`, blue `WORKING`, teal `DONE`, red `ERROR` | Focuses Grok Build (falls back to Cursor) |
| 1 | **Agent Attention** | Dark `ALL CLEAR`, amber `1 WAITING`, teal `1 DONE`, red `1 ERROR` | Jumps to the next agent that needs you |
| 2 | **Approve Prompt** | Dim when idle; bright green `ALLOW` + tool name when waiting | Approves the waiting Claude Code permission prompt |
| 2 | **Stop / Deny** | Dim when idle; bright red `DENY` or `STOP` | Denies a pending prompt, or sends `Esc` to interrupt |
| 2 | **Run Verify** | Teal `VERIFY` | Focuses the active agent and sends `/verify` |
| 3 | **Auto-Approve** | `AUTO OFF` or amber `AUTO ON` | Toggles auto-approval for Claude Code permission prompts |
| 3 | **Dictate Prompt** | Blue `DICTATE` | Focuses the active agent and triggers your Fluid Voice hotkey |
| 3 | **New Session** | Green `NEW` | Starts a clean session in the active agent |

## Page 1 for your shortcuts, page 2 for Agent Deck

1. In **Logi Options+**, select your MX Creative Keypad and keep your **Global** profile.
2. **Page 1:** keep your everyday shortcuts. If you like, put **Agent Attention** in one slot. It stays dark until an agent needs you, even while you're on page 1.
3. **Page 2:** add a page and drag the 9 Agent Deck tiles onto the 3×3 grid.
4. Flip between pages with the `<` / `>` buttons on the keypad.

## What you need (macOS)

- **Logi Options+**
- **.NET 10 SDK**: `brew install --cask dotnet-sdk`
  - If your Logi Plugin Service is older than 6.4 (it runs .NET 8), change `<TargetFramework>net10.0</TargetFramework>` to `net8.0` in `src/AgentDeckPlugin/AgentDeckPlugin.csproj`.
- **jq**: `brew install jq`

## Install

```bash
git clone https://github.com/gunzaj/mx-agent-deck.git
cd mx-agent-deck
./install-mac.sh
```

The installer checks for Logi Options+, .NET and jq, copies the hook scripts to `~/.agent-deck/hooks/`, creates `~/.agent-deck/config.json` if you don't have one, builds the plugin and links it into Logi Plugin Service.

> **Accessibility permission:** Run Verify, Stop / Deny, Dictate Prompt and New Session send keystrokes. Allow **Logi Plugin Service** in **System Settings → Privacy & Security → Accessibility**.

## Connect Claude Code and Grok Build

The installer doesn't overwrite your existing hook files, so merge the two snippets yourself:

1. **Claude Code (`~/.claude/settings.json`):** merge the `hooks` block from `hooks/claude-settings.snippet.json`.
   - With **PermissionRequest**, the Approve Prompt and Stop / Deny keys answer the prompt directly. If you don't press within 120 seconds, Claude Code shows its normal prompt.
2. **Grok Build (`~/.cursor/hooks.json`):** merge the entries from `hooks/cursor-hooks.snippet.json`.
   - It uses `sessionStart`, `beforeSubmitPrompt`, `stop` and `sessionEnd`, and skips `preToolUse` on purpose.

The plugin listens on `127.0.0.1:17325`.

## Configuration (`~/.agent-deck/config.json`)

```json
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
  "dictateShortcutModifiers": ["option"]
}
```

- **`claudeApp`**: which app to focus for Claude Code, for example `"Terminal"`, `"iTerm2"`, `"Ghostty"` or `"Visual Studio Code"`.
- **`dictateShortcutKeyCode` / `dictateShortcutModifiers`**: your Fluid Voice hotkey (default is Option + Space).
- After editing, reload the plugin with `open loupedeck:plugin/AgentDeck/reload`.

## Quick test

```bash
curl -s http://127.0.0.1:17325/api/status | jq .
```

Claude Status should turn blue:

```bash
curl -s -X POST http://127.0.0.1:17325/api/event \
  -H "Content-Type: application/json" \
  -d '{"agent":"claude","event":"UserPromptSubmit","state":"working","project":"my-project"}'
```

Approve Prompt should light up until you press it:

```bash
curl -s -X POST http://127.0.0.1:17325/api/permission-request \
  -H "Content-Type: application/json" \
  -d '{"agent":"claude","tool":"Bash","summary":"npm test","project":"my-project"}'
```

Back to idle:

```bash
curl -s -X POST http://127.0.0.1:17325/api/event \
  -H "Content-Type: application/json" \
  -d '{"agent":"claude","event":"SessionStart","state":"idle","project":"my-project"}'
```

## Status

Weekend experiment. Built with the Logi Actions SDK and checked against a local test server. If something doesn't work on your setup, open an issue.

## License

MIT
