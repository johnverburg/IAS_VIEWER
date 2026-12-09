#!/usr/bin/env bash
# usage: shot.sh out.png [theme] [lang] [tab] [dialog]   — renders the demo under Xvfb + Mono
OUT=$1; TH=${2:-light}; LG=${3:-nl}; TAB=${4:-}; DLG=${5:-}
export DISPLAY=:${SCR_D:-77}
pgrep -f "Xvfb :${SCR_D:-77} " >/dev/null || (Xvfb :${SCR_D:-77} -screen 0 ${SCR:-1380x840x24} >/dev/null 2>&1 &) ; sleep 1
ARGS="--shot x --theme $TH --lang $LG"; [ -n "$TAB" ] && ARGS="$ARGS --tab $TAB"; [ -n "$DLG" ] && ARGS="$ARGS --dialog $DLG"
mono out/JohnnyBravo-IASViewer.exe $ARGS >/tmp/mono-run.log 2>&1 &
PID=$!; sleep ${WAIT:-7}
import -window root "$OUT"; kill $PID 2>/dev/null; sleep 0.5; kill -9 $PID 2>/dev/null
true
