#!/bin/bash
# Start one temporary invitation-only game service, never forward an existing port.
set -euo pipefail
umask 077
cd "$(dirname "$0")/.."
case "${1:-}" in
    ""|--check|--probe|--check-local) ;;
    *) echo "用法  ./Server/Cloudflare.command [--check|--probe|--check-local]" >&2; exit 2 ;;
esac
logs="$PWD/Logs/Cloudflare"
mkdir -p "$logs"
work=$(mktemp -d "${TMPDIR:-/tmp}/MC-Host.XXXXXXXX")
fail() { echo "$*" >&2; exit 1; }
cleanup() {
    trap - EXIT HUP INT TERM
    for pid in "${tunnel:-}" "${server:-}" "${player:-}"; do
        if [[ -n "$pid" ]]; then
            kill -TERM "$pid" 2>/dev/null || true
            wait "$pid" 2>/dev/null || true
        fi
    done
    # Includes the short-lived tunnel log, which may contain the invitation.
    rm -rf -- "$work"
    echo "本次服务和隧道已关闭。"
}
trap cleanup EXIT
trap 'exit 130' INT TERM HUP

if [[ -z "${1:-}" ]]; then
    # Keep the external launcher usable when the original Rooms ZIP ages out.
    for release in Manuscripts Prayer CustomDecks InviteFix Fulfillment Host Rooms; do
        package="MysteriousCards-macOS-$release"
        archive="Builds/$package.zip"
        if [[ -f "$archive" ]]; then break; fi
    done
    [[ -f "$archive" ]] || fail "没有找到 Mac 联机客户端。请先运行 ./Tests/BuildHosted.command macOS。"
    ditto -x -k "$archive" "$work"
    playerBin="$work/$package/Mysterious_Cards.app/Contents/MacOS/Mysterious_Cards"
    [[ -x "$playerBin" ]] || fail "无法读取 Mac 联机客户端，请检查安装包。"
fi

if [[ "${1:-}" != --check-local ]]; then
    # Use a pinned, signed connector in the project cache, with no system installation.
    version=2026.12.0
    case "$(uname -m)" in
        arm64) cpu=arm64; digest=898c3fbb9660b56c1badc03e9cb978e9c503c206dc9ce611126da681de726d60 ;;
        x86_64) cpu=amd64; digest=09d1bf18ac1659e14d008e4111be2e312b0227173ace39f96219c8e1fa3bf5a7 ;;
        *) fail "房主脚本需要 macOS。" ;;
    esac
    file="cloudflared-darwin-$cpu.tgz"
    cache="$logs/$version-$file"
    if [[ ! -f "$cache" ]]; then
        echo "首次启动，正在从 Cloudflare 官方仓库下载房主工具…"
        curl -q --proto '=https' --proto-redir '=https' -fLsS --retry 2 --max-time 120 \
            "https://github.com/cloudflare/cloudflared/releases/download/$version/$file" -o "$work/$file"
        mv "$work/$file" "$cache"
    fi
    [[ "$(shasum -a 256 "$cache" | awk '{print $1}')" = "$digest" ]] ||
        fail "工具校验失败，请移走 $cache 后重试。"
    tar -xzf "$cache" -C "$work" cloudflared
    codesign --verify --strict "$work/cloudflared" || fail "Cloudflare 工具签名验证失败。"
fi

echo "正在启动独立的本机房间服务…"
key=$(openssl rand -hex 16)
[[ "$key" =~ ^[0-9a-f]{32}$ ]] || fail "未生成邀请密钥。"
MC_TUNNEL_KEY="$key" ./Server/run.sh --urls http://127.0.0.1:0 >"$work/server.log" 2>&1 &
server=$!
for ((i=0; i<90; i++)); do
    origin=$(sed -nE 's/^.*Now listening on: (http:\/\/127\.0\.0\.1:[0-9]+).*$/\1/p' "$work/server.log" | head -1)
    [[ -n "$origin" ]] && break
    kill -0 "$server" 2>/dev/null || break
    sleep 1
done
if [[ -z "$origin" ]]; then
    tail -15 "$work/server.log" >&2
    fail "房间服务启动失败。请检查 Unity 随附的 .NET SDK。"
fi

# Supply the key through stdin, not the process arguments. No redirects.
probe() {
    local status
    status=$(printf 'url = "%s/ws/%s"\n' "$1" "$key" |
        curl -q -s --max-time 5 --config - -o "$work/reply" -w '%{http_code}') || { probeError=$?; return 1; }
    probeError="HTTP $status"
    [[ "$status" = 400 && "$(cat "$work/reply")" = "Use a WebSocket client." ]]
}
probe "$origin" || fail "本机房间服务校验未通过。"
port=${origin##*:}
if [[ "${1:-}" = --check-local ]]; then
    # No DNS lookup or connection to the dummy domain. Both clients use loopback.
    MC_ROOM_URL="wss://local-check.trycloudflare.com/ws/$key" MC_HOST_PORT="$port" \
        ./Tests/LocalRooms.command --check-private &
    player=$!
    wait "$player"
    player=
    exit 0
fi
echo "正在连接 Cloudflare，等待临时地址生效…"
# Isolate the connector from the host's regular tunnel credentials and configuration.
HOME="$work" "$work/cloudflared" tunnel --no-autoupdate --metrics 127.0.0.1:0 \
    --grace-period 2s --url "$origin" >"$work/tunnel.log" 2>&1 &
tunnel=$!
public=
untilTime=$((SECONDS + 65))
while ((SECONDS < untilTime)); do
    kill -0 "$tunnel" 2>/dev/null && kill -0 "$server" 2>/dev/null || break
    public=$(sed -nE 's#^.*[[:space:]](https://[a-z0-9-]+\.trycloudflare\.com)[[:space:]].*$#\1#p' "$work/tunnel.log" | head -1)
    if [[ -n "$public" ]] && grep -q 'Registered tunnel connection' "$work/tunnel.log"; then
        break
    fi
    sleep 1
done
if [[ -z "$public" ]] || ! grep -q 'Registered tunnel connection' "$work/tunnel.log"; then
    if grep -Eq 'status (code )?429|Too Many Requests' "$work/tunnel.log"; then
        fail "Cloudflare 暂时限制申请临时地址（429）。请过一段时间再开服，无需修改房间设置。"
    fi
    fail "临时隧道未就绪，请检查网络后重试。"
fi
echo "Cloudflare 已注册临时隧道，房主直连 Mac。"
if [[ "${1:-}" = --probe || "${1:-}" = --check ]]; then
    # Give the new record time to propagate before the first DNS lookup.
    sleep 8
    untilTime=$((SECONDS + 130))
    until probe "$public"; do
        if ((SECONDS >= untilTime)); then
            if [[ "$probeError" = 6 ]]; then fail "当前网络无法解析临时域名（DNS），尚未通过公网验证。"; fi
            fail "外网访问检查失败（curl $probeError），请检查网络。"
        fi
        kill -0 "$tunnel" 2>/dev/null || fail "临时隧道已停止。"
        sleep 4
    done
    for route in health ws; do
        [[ "$(curl -q -s --max-time 8 -o /dev/null -w '%{http_code}' "$public/$route")" = 404 ]] ||
            fail "公开路径检查未通过。"
    done
    echo "公网检查通过，未持有密钥的访问被拒绝。"
    if [[ "$1" = --probe ]]; then exit 0; fi
fi
endpoint="wss://${public#https://}/ws/$key"
if [[ "${1:-}" = --check ]]; then
    MC_ROOM_URL="$endpoint" MC_HOST_PORT="$port" ./Tests/LocalRooms.command --check-tunnel &
else
    echo "临时域名生效可能需要一点时间，朋友若连接失败可稍后再加入。"
    echo "在游戏中选 多人游戏 → 创建房间 → 复制邀请，私发给朋友。"
    echo "请保持这个终端和 Mac 唤醒。退出客户端或按 Ctrl+C 将结束本次服务。"
    MC_ROOM_URL="$endpoint" MC_HOST_PORT="$port" "$playerBin" -logFile "$logs/host.log" >"$work/player.console" 2>&1 &
fi
player=$!
while kill -0 "$player" 2>/dev/null; do
    if ! kill -0 "$tunnel" 2>/dev/null || ! kill -0 "$server" 2>/dev/null; then
        fail "房间服务或隧道已停止，请重新开服并发送新邀请。"
    fi
    sleep 1
done
wait "$player"
player=
