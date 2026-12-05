#!/usr/bin/env bash
# PreToolUse hook for Bash and PowerShell (AGENTS.md §0a, §6).
#  1. dotnet build/test/run/watch/publish while an Olympus process runs -> blocked (it locks the build output).
#  2. sqlite on the user's database, or a delete/move/write into the data folder -> blocked.
# Exit 2 blocks the call and shows stderr to the agent. Reads of the data folder (logs) pass.
input=$(cat)
cmd=$(printf '%s' "$input" | grep -oE '"command"[[:space:]]*:[[:space:]]*"(\\.|[^"\\])*"' | head -n 1)
[ -z "$cmd" ] && exit 0

# Data folder: Windows AppData\Roaming\Olympus, %APPDATA%\Olympus, $env:APPDATA\Olympus; macOS Application Support/Olympus.
DATA='(Roaming|APPDATA%?)[\\/]+Olympus|Application[\\ ]+Support[\\/]+Olympus'

# --- 2. data guard ---
if printf '%s' "$cmd" | grep -qiE "$DATA|Olympus2[^ \"'\\\\/]*\\.db"; then
  if printf '%s' "$cmd" | grep -qiE 'sqlite'; then
    echo "Blocked: sqlite against the user's Olympus database (AGENTS.md §6: never write to it from a shell or script; add test data through the app)." >&2
    exit 2
  fi
fi
if printf '%s' "$cmd" | grep -qiE "$DATA"; then
  if printf '%s' "$cmd" | grep -qiE '(^|[^[:alnum:]_-])(rm|rmdir|del|erase|rd|mv|move|ren|Remove-Item|Move-Item|Rename-Item|Set-Content|Add-Content|Out-File|New-Item|Clear-Content|truncate|tee|sed[[:space:]]+-i)([^[:alnum:]_-]|$)' \
     || printf '%s' "$cmd" | grep -qiE ">[[:space:]]*[\"']?[^ |;&]*($DATA)"; then
    echo "Blocked: this command deletes, moves or writes inside the Olympus data folder (AGENTS.md §6). Reading logs is fine; changes to user data go through the app, or ask the user." >&2
    exit 2
  fi
fi

# --- 1. build guard ---
if printf '%s' "$cmd" | grep -qiE 'dotnet(\.exe)?[[:space:]]+(build|test|run|watch|publish)([^[:alnum:]]|$)'; then
  case "$(uname -s)" in
    MINGW*|MSYS*|CYGWIN*) running=$(tasklist //NH //FI "IMAGENAME eq Olympus*" 2>/dev/null | grep -iE '^Olympus' | awk '{print $1" (pid "$2")"}') ;;
    *) running=$(pgrep -l '^Olympus' 2>/dev/null) ;;
  esac
  if [ -n "$running" ]; then
    {
      echo "Blocked: Olympus is running, so the build output is locked (AGENTS.md §0a). Running:"
      echo "$running"
      echo "If the user started it, ask them to close it. If you started it, close it with the app's Exit button, never by killing the process. Then retry."
    } >&2
    exit 2
  fi
fi
exit 0
