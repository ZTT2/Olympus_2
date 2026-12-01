#!/usr/bin/env bash
# PreToolUse hook for Read (AGENTS.md §0b): blocks a whole-file read of the three big docs.
# Reads with offset or limit pass. Exit 2 blocks the call and shows stderr to the agent.
input=$(cat)
path=$(printf '%s' "$input" | grep -oE '"file_path"[[:space:]]*:[[:space:]]*"[^"]*"' | head -n 1)
case "$path" in
  *CODEBASE.md\"|*glossary.md\"|*architecture.md\") ;;
  *) exit 0 ;;
esac
if printf '%s' "$input" | grep -qE '"(offset|limit)"[[:space:]]*:'; then
  exit 0
fi
name=$(printf '%s' "$path" | grep -oE '(CODEBASE|glossary|architecture)\.md')
cat >&2 <<MSG
Blocked: whole-file read of $name (AGENTS.md §0b: read docs by section).
Run: grep -n "^##" $name   then Read with offset/limit for the sections you need.
If the task really spans most of the app, say so in chat, then Read with an explicit offset and limit.
MSG
exit 2
