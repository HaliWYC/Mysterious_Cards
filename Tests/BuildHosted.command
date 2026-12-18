#!/bin/bash
# Build a non-development player in the same isolated project as LocalRooms.
set -euo pipefail
cd "$(dirname "$0")/.."
case "${1:-}" in
    Win64) target=Win64; ext=exe; rids=(win-x64) ;;
    macOS) target=OSXUniversal; ext=app; rids=(osx-arm64 osx-x64) ;;
    *) echo "用法  ./Tests/BuildHosted.command Win64|macOS [版本名]" >&2; exit 2 ;;
esac
label=${2:-Host}
[[ "$label" =~ ^[a-zA-Z0-9_-]+$ ]] || exit 2
name="MysteriousCards-$1-$label"
dest="$PWD/Builds/$name.zip"
if [[ -e "$dest" ]]; then
    echo "此版本已存在，请指定其他版本名。  $dest" >&2
    exit 1
fi
version=$(awk '/^m_EditorVersion:/ { print $2 }' ProjectSettings/ProjectVersion.txt)
unity="/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity"
work="${MC_ROOM_CACHE:-${TMPDIR:-/tmp}/MysteriousCards-Rooms-$UID}"
if mkdir -m 700 "$work" 2>/dev/null; then
    touch "$work/.rooms-cache"
fi
if [[ ! -f "$work/.rooms-cache" || ! -O "$work" || -L "$work" ]] || ! mkdir "$work/running"; then
    echo "隔离工程已占用或不可用  $work" >&2
    exit 1
fi
stage="$work/running"
trap 'rm -rf -- "$stage"' EXIT
trap 'exit 130' INT TERM HUP
project="$work/Cards"
folder="$stage/$name"
log="$PWD/Logs/HostedBuilds/$1.log"
mkdir -p "$project" "$folder" Builds Logs/HostedBuilds
for rid in "${rids[@]}"; do ./Server/prepare-host.sh "$rid"; done
for source in Assets Packages ProjectSettings; do
    rsync -ac --delete --exclude=.DS_Store "$source/" "$project/$source/"
done
cp Tests/RoomReleaseBuild.cs "$project/Assets/Tests/Editor/"
export MC_OUT_PLAYER="$folder/Mysterious_Cards.$ext" MC_HOST_LABEL="$label"
if ! "$unity" -batchmode -quit -projectPath "$project" -buildTarget "$target" \
        -executeMethod RoomReleaseBuild.Run -logFile "$log"; then
    tail -n 30 "$log" >&2
    exit 1
fi
grep 'Playtest Succeeded' "$log"
cmp "$project/Server/game.json" Server/game.json
# Stage after Unity finishes, so it cannot import or strip the server's .NET assemblies.
if [[ "$1" = macOS ]]; then
    data="$MC_OUT_PLAYER/Contents/Resources/Data"
else
    data="$folder/Mysterious_Cards_Data"
fi
for rid in "${rids[@]}"; do
    host="$data/StreamingAssets/RoomHost/$rid"
    ditto "Logs/RoomHost/$rid" "$host"
    cmp "$host/game.json" Server/game.json
done
guide=(-e "s/Mysterious_Cards/Mysterious_Cards.${ext}/")
if [[ "$label" = Manuscripts ]]; then
    test -s Tests/ManuscriptsStart.txt
    guide+=(-e '2r Tests/ManuscriptsStart.txt')
fi
sed "${guide[@]}" Tests/HostGuide.txt > "$folder/README.txt"
test -s "$folder/README.txt"
for backup in "$folder"/*DontShip*; do
    if [[ -d "$backup" ]]; then mv "$backup" "$stage/"; fi
done
archive="$stage/$name.zip"
if [[ "$1" = macOS ]]; then
    codesign --force -s - "$MC_OUT_PLAYER"
    codesign --verify --deep --strict "$MC_OUT_PLAYER"
    ditto -c -k --norsrc --noextattr --noacl --keepParent "$folder" "$archive"
else
    (cd "$stage" && zip -q -X -r "$archive" "$name" -x '*.pdb' '*.DS_Store')
fi
unzip -tq "$archive"
mv "$archive" "$dest"
shasum -a 256 "$dest"
