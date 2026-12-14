#!/usr/bin/env bash
set -euo pipefail

# 直接编译工程中的规则源码，不加载 Unity、不还原 NuGet 包。
# 在其他机器上可以执行 Tests/run.sh /path/to/dotnet-sdk-root
cd "$(dirname "$0")/.."
version=$(awk '/^m_EditorVersion:/ { print $2 }' ProjectSettings/ProjectVersion.txt)
sdk=${1:-${UNITY_DOTNET_SDK:-/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/Resources/Scripting/DotNetSdk}}
compilers=("$sdk"/sdk/8.*/Roslyn/bincore/csc.dll)
packs=("$sdk"/packs/Microsoft.NETCore.App.Ref/8.*/ref/net8.0)
compiler=${compilers[${#compilers[@]}-1]}
pack=${packs[${#packs[@]}-1]}
if [[ ! -x "$sdk/dotnet" || ! -f "$compiler" || ! -d "$pack" ]]; then
    echo "未找到 .NET 8 SDK，请指定包含 dotnet、packs 和 sdk 的目录。当前路径为 $sdk" >&2
    exit 2
fi

out=$(mktemp -d "${TMPDIR:-/tmp}/MysteriousCards.XXXXXXXX")
trap 'rm -rf -- "$out"' EXIT
export DOTNET_CLI_HOME="$out" DOTNET_CLI_TELEMETRY_OPTOUT=1
references=()
for file in "$pack"/*.dll; do
    references+=("-reference:$file")
done

"$sdk/dotnet" "$compiler" -nologo -nostdlib -langversion:9.0 -debug:portable \
    -out:"$out/CombatTests.dll" "${references[@]}" \
    Assets/Scripts/Utilities/Enums.cs \
    Assets/Scripts/Cards/Data/{CardDefinition,UnitDefinition}.cs \
    Assets/Scripts/Cards/Logic/*.cs \
    Assets/Scripts/Combat/Logic/*.cs \
    Assets/Scripts/Ability/AbilityDefinition.cs \
    Assets/Scripts/Effects/EffectDefinition.cs \
    Tests/CombatTests.cs Tests/ApproachTests.cs Tests/ReserveTests.cs Tests/DeckTests.cs Tests/EventTests.cs

echo '{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}' > "$out/CombatTests.runtimeconfig.json"
"$sdk/dotnet" "$out/CombatTests.dll"
