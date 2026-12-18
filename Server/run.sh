#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
version=$(awk '/^m_EditorVersion:/ { print $2 }' ../ProjectSettings/ProjectVersion.txt)
sdk=${UNITY_DOTNET_SDK:-/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/Resources/Scripting/DotNetSdk}
if [[ -x "$sdk/dotnet" ]]; then
    export DOTNET_ROOT="$sdk"
    export PATH="$sdk:$PATH"
elif ! command -v dotnet >/dev/null 2>&1; then
    echo '未找到 .NET 8 SDK，请指定 UNITY_DOTNET_SDK 或安装 .NET SDK。' >&2
    exit 2
fi
export DOTNET_CLI_HOME="$PWD/.dotnet" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true
project=Cards.Server
if [[ ${1:-} == --test ]]; then
    project=Tests/RoomTests
    shift
fi
dotnet build "$project.csproj" -c Release --nologo -p:UseSharedCompilation=false
exec dotnet "$(dirname "$project")/bin/Release/net8.0/${project##*/}.dll" "$@"
