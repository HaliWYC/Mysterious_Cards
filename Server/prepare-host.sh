#!/bin/bash
# Stage a self-contained game server + connector for the editor and desktop builds.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -z "${1:-}" ]]; then
    case "$(uname -m)" in arm64) set -- osx-arm64 ;; x86_64) set -- osx-x64 ;; esac
fi
rid=${1:-}
case "$rid" in
    osx-arm64)
        file=cloudflared-darwin-arm64.tgz
        hash=898c3fbb9660b56c1badc03e9cb978e9c503c206dc9ce611126da681de726d60 ;;
    osx-x64)
        file=cloudflared-darwin-amd64.tgz
        hash=09d1bf18ac1659e14d008e4111be2e312b0227173ace39f96219c8e1fa3bf5a7 ;;
    win-x64)
        file=cloudflared-windows-amd64.exe
        hash=d0e5ea55d46d0d28e5b55029f5a960b08751594634eb75e43652aeeb0082bcba ;;
    *) echo "用法  ./Server/prepare-host.sh [osx-arm64|osx-x64|win-x64]" >&2; exit 2 ;;
esac
version=2026.12.0
cache="$PWD/Logs/HostConnectors/$version"
root="$PWD/Logs/RoomHost"
mkdir -p "$cache" "$root"
work=$(mktemp -d "$root/staging.XXXXXXXX")
trap 'rm -rf -- "$work"' EXIT
out="$work/$rid"
fetch() {
    local url=$1 dest="$cache/$2" expected=$3
    if [[ ! -f "$dest" ]]; then
        curl -q -fsSL --proto '=https' --proto-redir '=https' --max-time 150 --retry 2 "$url" -o "$work/$2"
        mv "$work/$2" "$dest"
    fi
    if [[ "$(shasum -a 256 "$dest" | awk '{print $1}')" != "$expected" ]]; then
        echo "校验失败，请检查 $dest" >&2
        exit 1
    fi
}
fetch "https://github.com/cloudflare/cloudflared/releases/download/$version/$file" "$file" "$hash"
fetch "https://raw.githubusercontent.com/cloudflare/cloudflared/$version/LICENSE" cloudflared-LICENSE.txt \
    58d1e17ffe5109a7ae296caafcadfdbe6a7d176f0bc4ab01e12a689b0499d8bd
./Server/publish-host.sh "$rid" "$out"
cp "$cache/cloudflared-LICENSE.txt" "$out/"
if [[ "$rid" = win-x64 ]]; then
    cp "$cache/$file" "$out/cloudflared.exe"
    test -s "$out/Cards.Server.exe"
else
    tar -xzf "$cache/$file" -C "$out" cloudflared
    codesign --verify --strict "$out/cloudflared"
    test -x "$out/Cards.Server"
    if ! codesign --verify "$out/Cards.Server" 2>/dev/null; then
        codesign --force -s - "$out/Cards.Server"
    fi
fi
cmp Server/game.json "$out/game.json"
if [[ -d "$root/$rid" ]]; then mv "$root/$rid" "$work/previous"; fi
mv "$out" "$root/$rid"
echo "已准备 $root/$rid"
