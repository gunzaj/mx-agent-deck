#!/usr/bin/env bash
# Agent Deck hook for Grok Build / Cursor (~/.cursor/hooks.json)
# Intentionally does NOT hook preToolUse (avoids idle extension-host denial bug).
# Fails open silently if the MX Creative Console plugin is not running.

set -u

MODE="${1:-}"

# Always emit {"continue":true} for beforeSubmitPrompt so prompt submission is never blocked
emit_continue_if_needed() {
  if [ "$MODE" = "beforeSubmitPrompt" ]; then
    printf '{"continue":true}\n'
  fi
}

if ! command -v jq >/dev/null 2>&1 || ! command -v curl >/dev/null 2>&1; then
  emit_continue_if_needed
  exit 0
fi

CONFIG_FILE="${AGENT_DECK_CONFIG:-$HOME/.agent-deck/config.json}"
PORT="${AGENT_DECK_PORT:-}"
if [ -z "$PORT" ] && [ -f "$CONFIG_FILE" ]; then
  PORT="$(jq -r '.port // 17325' "$CONFIG_FILE" 2>/dev/null || echo 17325)"
fi
PORT="${PORT:-17325}"
BASE_URL="http://127.0.0.1:${PORT}"

INPUT="$(cat)"
EVENT="$MODE"
if [ -z "$EVENT" ] && [ -n "$INPUT" ]; then
  EVENT="$(printf '%s' "$INPUT" | jq -r '.hook_event_name // empty' 2>/dev/null || true)"
fi

SESSION_ID="$(printf '%s' "$INPUT" | jq -r '.conversation_id // .session_id // empty' 2>/dev/null || true)"
ROOT="$(printf '%s' "$INPUT" | jq -r '.workspace_roots[0] // .cwd // empty' 2>/dev/null || true)"
PROJECT=""
if [ -n "$ROOT" ]; then
  PROJECT="$(basename "$ROOT")"
fi

STATE=""
SUMMARY=""

case "$EVENT" in
  sessionStart)
    STATE="idle"
    ;;
  beforeSubmitPrompt)
    STATE="working"
    ;;
  stop)
    STATUS="$(printf '%s' "$INPUT" | jq -r '.status // "completed"' 2>/dev/null || echo "completed")"
    case "$STATUS" in
      error|failed) STATE="error" ;;
      aborted)      STATE="idle" ;;
      *)            STATE="done" ;;
    esac
    SUMMARY="$STATUS"
    ;;
  sessionEnd)
    STATE="idle"
    ;;
  *)
    emit_continue_if_needed
    exit 0
    ;;
esac

PAYLOAD="$(jq -cn \
  --arg agent "grok-build" \
  --arg event "$EVENT" \
  --arg state "$STATE" \
  --arg session_id "$SESSION_ID" \
  --arg project "$PROJECT" \
  --arg summary "$SUMMARY" \
  '{agent:$agent, event:$event, state:$state, session_id:$session_id, project:$project, summary:$summary}')"

curl -sS --connect-timeout 1 --max-time 2 \
  -H "Content-Type: application/json" \
  -d "$PAYLOAD" \
  "${BASE_URL}/api/event" >/dev/null 2>&1 || true

emit_continue_if_needed
exit 0
