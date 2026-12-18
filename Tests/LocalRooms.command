#!/bin/bash
# One isolated Unity import cache, one temporary Player, two independent processes.
set -euo pipefail
cd "$(dirname "$0")/.."
version=$(awk '/^m_EditorVersion:/ { print $2 }' ProjectSettings/ProjectVersion.txt)
unity="/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity"
if [[ ! -x "$unity" ]]; then
    echo "请先安装 Unity $version 的 Mac 编辑器。" >&2
    exit 1
fi
check=false
integrated=false
relay=
hostPort=
case "${1:-}" in
    "") ;;
    --check) check=true ;;
    --check-host|--check-host-local)
        check=true
        integrated=true
        ./Server/prepare-host.sh
        ;;
    --check-tunnel|--check-private)
        check=true
        relay=${MC_ROOM_URL:?请用 ./Server/Cloudflare.command --check 启动公网检查}
        hostPort=${MC_HOST_PORT:?未指定本机测试房间端口}
        ;;
    *) echo "用法  ./Tests/LocalRooms.command [--check|--check-host-local|--check-host]" >&2; exit 2 ;;
esac
unset MC_ROOM_URL MC_HOST_PORT
work="${MC_ROOM_CACHE:-${TMPDIR:-/tmp}/MysteriousCards-Rooms-$UID}"
if mkdir -m 700 "$work" 2>/dev/null; then
    touch "$work/.rooms-cache"
elif [[ ! -f "$work/.rooms-cache" || ! -O "$work" || -L "$work" ]]; then
    echo "临时目录已被其他程序占用  $work" >&2
    exit 1
fi
if ! mkdir "$work/running" 2>/dev/null; then
    echo "双窗口测试已在运行。请关闭两个窗口后再试。" >&2
    exit 1
fi
project="$work/Cards"
out="$work/running"
logs="$PWD/Logs/LocalRooms"
mkdir -p "$logs" "$project"
cleanup() {
    trap - EXIT INT TERM
    for pid in "${first:-}" "${second:-}" "${server:-}"; do
        if [[ -n "$pid" ]]; then
            kill -TERM "$pid" 2>/dev/null || true
            wait "$pid" 2>/dev/null || true
        fi
    done
    # Only temporary artifacts in the private directory created for this run.
    rm -rf -- "$out"
}
trap cleanup EXIT
trap 'exit 130' INT TERM HUP
echo "正在准备测试窗口，首次导入需要一些时间。日志在 $logs"
for source in Assets Packages ProjectSettings; do
    mkdir -p "$project/$source"
    rsync -ac --delete --exclude=.DS_Store "$source/" "$project/$source/"
done
app="$out/Mysterious_Cards.app"
if ! "$unity" -batchmode -quit -buildTarget OSXUniversal -projectPath "$project" -logFile "$logs/build.log" \
        -executeMethod CombatSceneChecks.Build -combatBuildPath "$app" -roomClient; then
    tail -n 30 "$logs/build.log" >&2
    exit 1
fi
if ! cmp -s "$project/Server/game.json" Server/game.json; then
    echo "卡表有变化，请先在 Unity 选择 Mysterious Cards → 导出联机对战配置。" >&2
    exit 1
fi
health() {
    curl -fsS --max-time 2 --noproxy '*' http://127.0.0.1:8787/health 2>/dev/null | grep -q '"status":"ok"'
}
if [[ "$integrated" = true ]]; then
    rid=osx-arm64
    if [[ "$(uname -m)" = x86_64 ]]; then rid=osx-x64; fi
    target="$app/Contents/Resources/Data/StreamingAssets/RoomHost/$rid"
    ditto "Logs/RoomHost/$rid" "$target"
    if [[ "$1" = --check-host-local ]]; then
        # Only in this temporary test Player. The server still chooses the
        # random key, starts its own connector process, and must reap it.
        cat > "$target/cloudflared" <<'MOCK'
#!/bin/sh
echo ' | https://in-game-check.trycloudflare.com |'
echo 'Registered tunnel connection'
exec /bin/sleep 240
MOCK
        chmod +x "$target/cloudflared"
        echo "游戏内建房测试，使用本机模拟隧道。"
    else
        echo "游戏内建房测试，由第一个客户端启动 Cloudflare，第二个客户端通过公网加入。"
    fi
    codesign --force -s - "$app"
elif [[ "${1:-}" = --check-private ]]; then
    echo "本机密钥路径测试，两个客户端都走回环地址。"
elif [[ -n "$relay" ]]; then
    echo "通过临时隧道测试，第二个客户端仅通过邀请加入。"
elif health; then
    echo "复用本机已启动的 8787 服务。"
else
    ./Server/run.sh > "$logs/server.log" 2>&1 &
    server=$!
    for ((i=0; i<60; i++)); do
        if health; then break; fi
        if ! kill -0 "$server" 2>/dev/null; then break; fi
        sleep 1
    done
    if ! health; then
        tail -n 25 "$logs/server.log" >&2
        exit 1
    fi
fi
if [[ "$check" = false ]]; then
    echo "在一个窗口创建房间，在另一个窗口输入房间码。都点准备后开始。两个窗口关闭后会清理临时客户端。"
fi
for seat in 0 1; do
    flags=(-screen-fullscreen 0 -screen-width 1088 -screen-height 680
        -screen-position "$((seat * 470 + 30))" 60 -logFile "$logs/P$((seat + 1)).log")
    if [[ "$check" = true ]]; then flags+=(-roomCheck "$out" "$seat"); fi
    if [[ "$integrated" = true ]]; then
        flags+=(-testHosting "$1")
    elif [[ "${1:-}" != --check-tunnel && "${1:-}" != --check-private ]]; then
        flags+=(-roomUrl "ws://127.0.0.1:8787/ws")
    fi
    MC_ROOM_URL="$relay" MC_HOST_PORT="$hostPort" "$app/Contents/MacOS/Mysterious_Cards" "${flags[@]}" > "$logs/P$((seat + 1)).console" 2>&1 &
    pid=$!
    if [[ "${1:-}" != --check-private ]]; then relay=; hostPort=; fi
    if [[ "$seat" == 0 ]]; then first=$pid; else second=$pid; fi
done
wait "$first"
first=
wait "$second"
second=
if [[ "$check" = true ]]; then
    for client in P1 P2; do grep -q 'RoomPlayChecks DONE' "$logs/$client.log"; done
    if [[ "${1:-}" = --check-tunnel || "${1:-}" = --check-private || "$integrated" = true ]]; then
        grep -q 'PASS invite contains only URL and code' "$logs/P1.log"
        grep -q 'PASS invitation awaits join click' "$logs/P2.log"
    fi
    if [[ "$integrated" = true ]]; then
        grep -q 'PASS automatic host ready' "$logs/P1.log"
        grep -q 'PASS guest launches no service' "$logs/P2.log"
        grep -q 'PASS room host stopped' "$logs/P1.log"
    fi
    if [[ "${1:-}" = --check-host-local ]]; then
        grep -q 'PASS cancel retry keeps the invitation' "$logs/P2.log"
        grep -q 'PASS join failure schedules retry 1' "$logs/P2.log"
        [[ $(grep -c ' v=.* join lobby$' "$logs/P2.log") -eq 1 ]]
    fi
    mkdir -p "$logs/Screenshots"
    cp "$out"/*.png "$logs/Screenshots/"
    echo "双端联机回归通过。"
fi
