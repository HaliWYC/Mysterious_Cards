"""Compare saved Unity assets, including untracked cards. Never writes to Assets."""
import argparse
import difflib
import json
from pathlib import Path
import re
import tempfile


ROOT = Path(__file__).resolve().parents[1]
CACHE = ROOT / "Logs" / "GameDataReview"


def snapshot():
    files = {}
    for folder in ("Assets/GameData", "Assets/Locallization/Tables"):
        paths = sorted((ROOT / folder).rglob("*.asset"))
        if not paths:
            raise SystemExit(f"未找到 {folder}，无法核对。")
        for asset in paths:
            for path in (asset, asset.with_suffix(".asset.meta")):
                if path.is_file():
                    files[path.relative_to(ROOT).as_posix()] = path.read_text(encoding="utf-8-sig")
    return files


def users(files, path):
    # Include both old and new bindings, including removed shared effects.
    guid = re.search(r"^guid: (\w+)", files.get(path + ".meta", ""), re.M)
    if not guid:
        return set()
    return {Path(name).stem for name, text in files.items()
            if name.startswith("Assets/GameData/") and name.endswith(".asset")
            and "guid: " + guid[1] in text}


def report(old, new):
    changes = sorted(p for p in old.keys() | new.keys() if old.get(p) != new.get(p))
    if not changes:
        print("GameData 与语言表无变动。")
    for path in changes:
        kind = "新增" if path not in old else "移除" if path not in new else "修改"
        print(f"{kind}  {path}")
        refs = users(old, path) | users(new, path)
        if refs:
            print("  相关配置  " + "、".join(sorted(refs)))
        if kind == "修改":
            lines = difflib.unified_diff(old[path].splitlines(), new[path].splitlines(), n=1, lineterm="")
            for line in lines:
                if not line.startswith(("---", "+++")):
                    print(re.sub(r"\\u([0-9a-fA-F]{4})", lambda m: chr(int(m[1], 16)), line)
                          .encode("utf-8", "backslashreplace").decode())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--begin", action="store_true", help="检查上次更新后发生的变化，并留存本次动手前的状态")
    mode.add_argument("--since-begin", action="store_true", help="单独检查本次工作期间的变化")
    mode.add_argument("--record", action="store_true", help="核对完成后显式记录，供下一次更新比较")
    args = parser.parse_args()
    before = CACHE / "before.json"
    previous = CACHE / "reviewed.json"
    base = before if args.since_begin else previous
    current = snapshot()
    if base.exists():
        report(json.loads(base.read_text(encoding="utf-8")), current)
    elif args.since_begin:
        raise SystemExit("缺少本次更新前的记录。")
    else:
        print("尚无上次核对记录，请先核对已有导出或上次隔离工程。")
    if args.begin or args.record:
        CACHE.mkdir(parents=True, exist_ok=True)
        with tempfile.NamedTemporaryFile(dir=CACHE, mode="w", encoding="utf-8", delete=False) as f:
            json.dump(current, f, ensure_ascii=False)
        dest = before if args.begin else previous
        Path(f.name).replace(dest)
        print(f"已记录到 {dest.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
