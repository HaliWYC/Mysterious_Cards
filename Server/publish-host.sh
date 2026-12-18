#!/bin/bash
# Build-time only. The player runs Cards.Server directly without an installed SDK.
set -euo pipefail
if [[ $# != 2 || "$2" != /* ]]; then
    echo "用法  ./Server/publish-host.sh win-x64|osx-arm64|osx-x64 /绝对输出目录" >&2
    exit 2
fi
rid=$1
out=$2
cd "$(dirname "$0")/.."
sdk=10.0.405
runtime=10.0.16

# SHA-512 from https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json
case "$(uname -sm)" in
    "Darwin arm64") build=osx-arm64; sha=4930fde3d05c805ea811953d18fdad639dc5b06d865a24a5cbfa19552ec136b5cd30795d73c9cac5df4ec7e3f8c9236df154d2edb3ee3adbee0156f674cf4543 ;;
    "Darwin x86_64") build=osx-x64; sha=7bfabbb3225bf94932bbc22e2bd736b4198c4411845de25e0f20c890acc018d3748932e243110a378d328e4fef46869e484d74078b180fbf596f5ded22db77e5 ;;
    *) echo "此打包脚本在 macOS 上运行。" >&2; exit 2 ;;
esac

# SHA-256 of the Microsoft-signed runtime and apphost packages on NuGet.
case "$rid" in
    win-x64)
        core=e5ecd16b22cc7e7268a7974845e343f893749e17d60a0c5af3913401c534bcfc
        web=063a62b6b69c8c7bcbaf06cb3fdd3679a804724d00745c57dc624637ee88d97c
        host=d62e00bbc67dcf36519f938fc36cda246da8db8c06ac9df98f31bac9b3206555 ;;
    osx-arm64)
        core=b5abaf56d9c784e9e07571b513cd2c5ad51cfb637c745320e915e4096805386f
        web=8c5184ac73d554a8ea494dec7a401e233929330eb72696fca4c19dadf200e620
        host=bad3891a677ec252e26ccfbc4813b843516b0d825e6848d6d7763d1371ac5203 ;;
    osx-x64)
        core=488072e45175a391c6dacc1fe284f52ba47f083f3e1411a786a194ee80d70041
        web=368172f021be62e7ae927315876fb54a97e672eec68f874651fcba71180d793a
        host=548ce7f99d1cd0e085f790d47daedd87f05725b575882681d924410b56b9768f ;;
    *) echo "不支持的平台 $rid" >&2; exit 2 ;;
esac

cache="$PWD/Logs/HostTools"
mkdir -p "$cache/packages"
work=$(mktemp -d "$cache/publish.XXXXXXXX")
trap 'rm -rf -- "$work"' EXIT

fetch() {
    local file=$1 source=$2 digest=$3
    if [[ ! -f "$file" ]]; then
        curl -q --proto '=https' --proto-redir '=https' -fsSL --retry 2 --max-time 300 \
            "$source" -o "$work/download"
        mv "$work/download" "$file"
    fi
    if [[ "$(shasum -a "${4:-256}" "$file" | awk '{print $1}')" != "$digest" ]]; then
        echo "构建依赖校验失败，请移走 $file 后重试。" >&2
        exit 1
    fi
}

package() {
    local id="$1.$rid"
    local filename="$id.$runtime.nupkg"
    fetch "$cache/packages/$filename" "https://api.nuget.org/v3-flatcontainer/$id/$runtime/$filename" "$2"
}

archive="dotnet-sdk-$sdk-$build.tar.gz"
fetch "$cache/$archive" "https://builds.dotnet.microsoft.com/dotnet/Sdk/$sdk/$archive" "$sha" 512
package microsoft.netcore.app.runtime "$core"
package microsoft.aspnetcore.app.runtime "$web"
if [[ "$rid" != "$build" ]]; then package microsoft.netcore.app.host "$host"; fi

# Restore exclusively from the checked archives. Keep development builds and
# parallel RID publishes independent, including generated obj and bin files.
export DOTNET_ROOT="$work/sdk" DOTNET_CLI_HOME="$work/cli" NUGET_PACKAGES="$work/nuget"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true
mkdir "$DOTNET_ROOT"
tar -xzf "$cache/$archive" -C "$DOTNET_ROOT"
"$DOTNET_ROOT/dotnet" publish Server/Cards.Server.csproj -c Release -r "$rid" \
    --self-contained true -p:ServerFramework=net10.0 --source "$cache/packages" \
    -p:ArtifactsPath="$work/artifacts" -p:UseSharedCompilation=false \
    -p:DebugType=None -p:IsTransformWebConfigDisabled=true -o "$out"
cmp "$out/game.json" Server/game.json
for name in netcore aspnetcore; do
    pack="$cache/packages/microsoft.$name.app.runtime.$rid.$runtime.nupkg"
    unzip -p -C "$pack" LICENSE.txt > "$out/$name-LICENSE.txt"
    unzip -p "$pack" THIRD-PARTY-NOTICES.TXT > "$out/$name-THIRD-PARTY-NOTICES.txt"
done
