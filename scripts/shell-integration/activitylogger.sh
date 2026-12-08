# Activity Logger — records each command you run to a local file (opt-in).
# Installed by the app (Data Sources → Install Terminal Integration) into ~/.zshrc / ~/.bashrc.
# Remove it from the app, or delete the marked block from your shell rc file.
ACTIVITYLOGGER_SPOOL="${ACTIVITYLOGGER_SPOOL:-$HOME/Library/Application Support/ActivityLogger/terminal-spool.jsonl}"

_al_json_escape() {
  local s=$1
  s=${s//\\/\\\\}
  s=${s//\"/\\\"}
  s=${s//$'\n'/\\n}
  s=${s//$'\t'/\\t}
  s=${s//$'\r'/}
  printf '%s' "$s"
}

_al_emit() {
  local cmd=$1 exitcode=$2 dur=$3 shell=$4
  [ -z "$cmd" ] && return
  local vscode=0; [ "$TERM_PROGRAM" = "vscode" ] && vscode=1
  printf '{"cmd":"%s","cwd":"%s","exit":%d,"durationMs":%d,"shell":"%s","vscode":%d,"ts":%d}\n' \
    "$(_al_json_escape "$cmd")" "$(_al_json_escape "$PWD")" "${exitcode:-0}" "${dur:-0}" "$shell" "$vscode" "$(date +%s)" \
    >> "$ACTIVITYLOGGER_SPOOL" 2>/dev/null
}

if [ -n "$ZSH_VERSION" ]; then
  _al_preexec() { _AL_CMD=$1; _AL_START=$SECONDS; }
  _al_precmd()  { local e=$?; local d=$(( (SECONDS - ${_AL_START:-$SECONDS}) * 1000 )); _al_emit "$_AL_CMD" "$e" "$d" zsh; _AL_CMD=""; }
  autoload -Uz add-zsh-hook 2>/dev/null && { add-zsh-hook preexec _al_preexec; add-zsh-hook precmd _al_precmd; }
elif [ -n "$BASH_VERSION" ]; then
  _al_preexec() { [ -n "$COMP_LINE" ] && return; case "$BASH_COMMAND" in _al_*|"$PROMPT_COMMAND") ;; *) _AL_CMD=$BASH_COMMAND; _AL_START=$SECONDS;; esac; }
  _al_precmd()  { local e=$?; local d=$(( (SECONDS - ${_AL_START:-$SECONDS}) * 1000 )); _al_emit "$_AL_CMD" "$e" "$d" bash; _AL_CMD=""; }
  trap '_al_preexec' DEBUG
  case "$PROMPT_COMMAND" in *_al_precmd*) ;; *) PROMPT_COMMAND="_al_precmd${PROMPT_COMMAND:+; $PROMPT_COMMAND}";; esac
fi
