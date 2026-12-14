#!/bin/bash
set -euo pipefail

# 只为这次启动打开 Unity 临时内存分配追踪，不改项目设置或清空 Console。
cd "$(dirname "$0")/.."
version=$(awk '/^m_EditorVersion:/ { print $2 }' ProjectSettings/ProjectVersion.txt)
editor="/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity"
if [[ ! -x "$editor" ]]; then
    echo "找不到 Unity $version，请检查 Hub 的安装路径。" >&2
    exit 1
fi
if [[ -e Temp/UnityLockfile ]]; then
    echo "请保存并关闭本工程的 Unity 窗口后再使用诊断启动。不会关闭现有窗口。" >&2
    exit 1
fi

mkdir -p Logs
log="$PWD/Logs/JobTemp-$(date +%Y%m%d-%H%M%S)-$$.log"
echo "本次 Unity 诊断日志保存在 $log"
status=0
"$editor" -projectPath "$PWD" -diag-job-temp-memory-leak-validation -logFile "$log" || status=$?
if ! grep -q 'JobTempMemoryLeakValidation: True' "$log"; then
    echo '没有检测到 Unity 的分配追踪标记，请查看启动日志。' >&2
    exit 1
fi
awk '
    /^Internal: JobTempAlloc/ { issues++ }
    /^Internal: deleting an allocation that is older than/ { late++ }
    /^Internal: There are remaining Allocations on the JobTempAlloc/ { remaining++ }
    END { printf "超期提示 %d 条，延迟释放 %d 条，退出时残留分配提示 %d 条。\n", issues, late, remaining }
' "$log"
exit "$status"
