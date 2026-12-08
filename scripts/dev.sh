#!/usr/bin/env bash
# Development mode: API (5080) + Next.js dev server (3000) in the foreground. Ctrl+C stops both.
# Run the agent separately: ./scripts/build-agent.sh && open "agent/build/Activity Logger.app"
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
trap 'kill 0' EXIT
dotnet run --project "$ROOT/backend/ActivityLogger.Api" &
(cd "$ROOT/web" && npm run dev) &
wait
