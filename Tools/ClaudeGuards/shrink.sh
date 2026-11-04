#!/bin/bash
# A small JPG of an image or a video frame, safe to Read in a Claude session (see guard.py). Prints the JPG's path.
#   shrink.sh <image-or-video> [seconds-into-video] [width, default 1280]
# Copies go to %TEMP%/claude-shrink, so they never land in the project.
src="$1"; at="$2"; width="${3:-1280}"
FF="/c/Users/aubre/AppData/Local/Microsoft/WinGet/Packages/Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe/ffmpeg-9.0-full_build/bin/ffmpeg.exe"
command -v "$FF" >/dev/null 2>&1 || FF=ffmpeg
out_dir="$(cygpath -u "${TEMP:-/tmp}")/claude-shrink"; mkdir -p "$out_dir"
name="$(basename "$src")"; name="${name%.*}"
out="$out_dir/${name}${at:+_t$at}_${width}.jpg"
seek=(); [ -n "$at" ] && seek=(-ss "$at")
"$FF" -hide_banner -loglevel error -y "${seek[@]}" -i "$src" -frames:v 1 -vf "scale='min($width,iw)':-2" -q:v 6 "$out" || exit 1
cygpath -w "$out"
