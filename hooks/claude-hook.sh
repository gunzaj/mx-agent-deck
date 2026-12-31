#!/usr/bin/env bash
# Agent Deck hook for Claude Code (~/.claude/settings.json)
# Fails open silently (exit 0) if the MX Creative Console plugin is not running.

set -u

# Cursor / Grok Build can also import and run Claude Code hooks by default.
# Skip here so Grok Build reports via grok-build-hook.sh instead of double-firing as Claude.
if [ -n "${CURSOR_VERSION:-}" ]; then
  exit 0
fi

# Require jq and curl; fail open if missing
command -v jq >/dev/null 2>&1 || exit 0
command -v curl >/dev/null 2>&1 || exit 0

CONFIG_FILE="${AGENT_DECK_CONFIG:-$HOME/.agent-deck/config.json}"
PORT="${AGENT_DECK_PORT:-}"
PERM_TIMEOUT="${AGENT_DECK_PERMISSION_TIMEOUT:-}"

if [ -z "$PORT" ] && [ -f "$CONFIG_FILE" ]; then
  PORT="$(jq -r '.port // 17325' "$CONFIG_FILE" 2>/dev/null || echo 17325)"
fi
PORT="${PORT:-17325}"

if [ -z "$PERM_TIMEOUT" ] && [ -f "$CONFIG_FILE" ]; then
  PERM_TIMEOUT="$(jq -r '.permissionTimeoutSeconds // 120' "$CONFIG_FILE" 2>/dev/null || echo 120)"
fi
PERM_TIMEOUT="${PERM_TIMEOUT:-120}"

BASE_URL="http://127.0.0.1:${PORT}"
INPUT="$(cat)"
[ -n "$INPUT" ] || exit 0

EVENT="$(printf '%s' "$INPUT" | jq -r '.hook_event_name // empty' 2>/dev/null || true)"
EVENT="${EVENT:-${1:-}}"
[ -n "$EVENT" ] || exit 0

SESSION_ID="$(printf '%s' "$INPUT" | jq -r '.session_id // empty' 2>/dev/null || true)"
CWD="$(printf '%s' "$INPUT" | jq -r '.cwd // empty' 2>/dev/null || true)"
PROJECT=""
if [ -n "$CWD" ]; then
  PROJECT="$(basename "$CWD")"
fi

# Detect the terminal/app hosting Claude Code. If none is detected, Agent Deck uses claudeApp (Claude desktop by default).
APP_NAME="${CLAUDE_APP_NAME:-}"
if [ -z "$APP_NAME" ]; then
  case "${TERM_PROGRAM:-}" in
    iTerm.app)       APP_NAME="iTerm2" ;;
    Apple_Terminal)  APP_NAME="Terminal" ;;
    ghostty)         APP_NAME="Ghostty" ;;
    WarpTerminal)    APP_NAME="Warp" ;;
    WezTerm)         APP_NAME="WezTerm" ;;
    vscode)          APP_NAME="Visual Studio Code" ;;
    *)               APP_NAME="" ;;
  esac
fi

if [ "$EVENT" = "PermissionRequest" ]; then
  TOOL="$(printf '%s' "$INPUT" | jq -r '.tool_name // "Tool"' 2>/dev/null || echo "Tool")"
  SUMMARY="$(printf '%s' "$INPUT" | jq -r '(.tool_input.command // .tool_input.file_path // .tool_input.path // .tool_input.pattern // "") | tostring | .[0:140]' 2>/dev/null || true)"

  PAYLOAD="$(jq -cn \
    --arg agent "claude" \
    --arg session_id "$SESSION_ID" \
    --arg project "$PROJECT" \
    --arg tool "$TOOL" \
    --arg summary "$SUMMARY" \
    --arg app_name "$APP_NAME" \
    '{agent:$agent, session_id:$session_id, project:$project, tool:$tool, summary:$summary, app_name:$app_name}')"

  CURL_TIMEOUT=$((PERM_TIMEOUT + 5))
  RESP="$(curl -sS --connect-timeout 1 --max-time "$CURL_TIMEOUT" \
    -H "Content-Type: application/json" \
    -d "$PAYLOAD" \
    "${BASE_URL}/api/permission-request" 2>/dev/null || true)"

  # If plugin is not running or unreachable, exit 0 silently so Claude Code shows its normal prompt
  [ -n "$RESP" ] || exit 0

  BEHAVIOR="$(printf '%s' "$RESP" | jq -r '.behavior // empty' 2>/dev/null || true)"
  MESSAGE="$(printf '%s' "$RESP" | jq -r '.message // "Denied from MX Creative Console"' 2>/dev/null || echo "Denied from MX Creative Console")"

  case "$BEHAVIOR" in
    allow)
      printf '{"hookSpecificOutput":{"hookEventName":"PermissionRequest","decision":{"behavior":"allow"}}}\n'
      ;;
    deny)
      jq -cn --arg msg "$MESSAGE" \
        '{hookSpecificOutput:{hookEventName:"PermissionRequest",decision:{behavior:"deny",message:$msg}}}'
      ;;
    *)
      printf '{"hookSpecificOutput":{"hookEventName":"PermissionRequest"}}\n'
      ;;
  esac
  exit 0
fi

STATE=""
SUMMARY=""
TOOL=""

case "$EVENT" in
  SessionStart)
    STATE="idle"
    ;;
  UserPromptSubmit)
    STATE="working"
    ;;
  Notification)
    NTYPE="$(printf '%s' "$INPUT" | jq -r '.notification_type // empty' 2>/dev/null || true)"
    case "$NTYPE" in
      permission_prompt|elicitation_dialog)
        STATE="waiting"
        TOOL="Prompt"
        ;;
      idle_prompt)
        STATE="done"
        ;;
      *)
        exit 0
        ;;
    esac
    SUMMARY="$(printf '%s' "$INPUT" | jq -r '.message // empty | .[0:120]' 2>/dev/null || true)"
    ;;
  Stop)
    STATE="done"
    ;;
  StopFailure)
    STATE="error"
    SUMMARY="$(printf '%s' "$INPUT" | jq -r '.error // .message // "Turn failed" | tostring | .[0:120]' 2>/dev/null || true)"
    ;;
  SessionEnd)
    STATE="idle"
    ;;
  *)
    exit 0
    ;;
esac

PAYLOAD="$(jq -cn \
  --arg agent "claude" \
  --arg event "$EVENT" \
  --arg state "$STATE" \
  --arg session_id "$SESSION_ID" \
  --arg project "$PROJECT" \
  --arg tool "$TOOL" \
  --arg summary "$SUMMARY" \
  --arg app_name "$APP_NAME" \
  '{agent:$agent, event:$event, state:$state, session_id:$session_id, project:$project, tool:$tool, summary:$summary, app_name:$app_name}')"

curl -sS --connect-timeout 1 --max-time 2 \
  -H "Content-Type: application/json" \
  -d "$PAYLOAD" \
  "${BASE_URL}/api/event" >/dev/null 2>&1 || true

exit 0
