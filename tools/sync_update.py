#!/usr/bin/env python3
"""
Steam Playtest Update Maintenance Tool for INARI: The Seven Daughters Chinese Mod.

Features:
  1. Default mode (sync):
     - Auto-locates <GameRoot> (containing Inari_Data\\StreamingAssets\\aa\\StandaloneWindows64)
       and <ModDir> (InariChineseMod).
     - Parses updated Unity localization bundles in pure Python (zero external packages).
     - Compares against translations\\_source_snapshot.json and translations\\*.json.
     - NEVER overwrites existing zh-CN translations!
     - Generates:
         * update_reports\\pending_translation.json (only NEW + source-CHANGED + missing keys)
         * update_reports\\diff_report.md (clear Simplified Chinese update summary)
  2. Merge mode (--merge [pending_translation.json]):
     - Backs up current translations\\*.json before modifying anything.
     - Merges newly translated / updated entries into translations\\<Table>.json.
     - Runs tag / {Key:...} / {0} / Hangul / JSON integrity checks on merged entries.
     - Refreshes _source_snapshot.json for all resolved entries.

Zero external dependencies (Python 3 stdlib only).
"""

import argparse
import datetime
import json
import os
import re
import shutil
import sys
from collections import Counter
from typing import Any, Dict, List, Optional, Tuple

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

from unity_bundle_lite import extract_game_string_tables

HANGUL_RE = re.compile(r"[\uAC00-\uD7A3\u1100-\u11FF\u3130-\u318F]")
ANGLE_TAG_RE = re.compile(r"<(/?[a-zA-Z0-9_#-]+)(?:=[^>]*)?(?:\s+[^>]*)?>")
KEY_TOKEN_RE = re.compile(r"\{Key:[^{}]+\}")
FMT_TOKEN_RE = re.compile(r"\{\d+(?::[^{}]+)?\}")
IMPACT_TOKEN_RE = re.compile(r"\{/?impact(?:\s+[^{}]+)?\}")


def load_json(path: str) -> Any:
    with open(path, "r", encoding="utf-8") as f:
        return json.load(f)


def save_json(path: str, data: Any) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, ensure_ascii=False, indent=2)
        f.write("\n")


def is_game_root(path: str) -> bool:
    if not path:
        return False
    return os.path.isdir(os.path.join(path, "Inari_Data", "StreamingAssets", "aa", "StandaloneWindows64"))


def auto_locate_dirs(game_dir_arg: str = "", mod_dir_arg: str = "") -> Tuple[str, str]:
    """Auto-locate <ModDir> (InariChineseMod) and <GameRoot>."""
    # Determine mod_dir
    if mod_dir_arg:
        mod_dir = os.path.abspath(mod_dir_arg)
    else:
        # Typical layout: <GameRoot>/InariChineseMod/tools/sync_update.py
        parent = os.path.dirname(SCRIPT_DIR)
        if os.path.isdir(os.path.join(parent, "translations")):
            mod_dir = parent
        elif os.path.isdir(os.path.join(SCRIPT_DIR, "translations")):
            mod_dir = SCRIPT_DIR
        else:
            mod_dir = parent

    # Determine game_dir
    if game_dir_arg:
        game_dir = os.path.abspath(game_dir_arg)
    else:
        game_dir = ""
        # Walk up from mod_dir and SCRIPT_DIR
        for start in (mod_dir, SCRIPT_DIR, os.getcwd()):
            cur = os.path.abspath(start)
            for _ in range(5):
                if is_game_root(cur):
                    game_dir = cur
                    break
                nxt = os.path.dirname(cur)
                if nxt == cur:
                    break
                cur = nxt
            if game_dir:
                break
        # Fallback: scan common Steam install locations across drives
        if not game_dir:
            pf86 = os.environ.get("ProgramFiles(x86)", r"C:\Program Files (x86)")
            candidates = [os.path.join(pf86, "Steam", "steamapps", "common", "INARI Playtest")]
            for drv in ("C", "D", "E", "F", "G"):
                candidates.extend([
                    os.path.join(f"{drv}:\\", "Program Files (x86)", "Steam", "steamapps", "common", "INARI Playtest"),
                    os.path.join(f"{drv}:\\", "Steam", "steamapps", "common", "INARI Playtest"),
                    os.path.join(f"{drv}:\\", "SteamLibrary", "steamapps", "common", "INARI Playtest"),
                ])
            for cand in candidates:
                if is_game_root(cand):
                    game_dir = cand
                    break

    return game_dir, mod_dir


def load_current_translations(trans_dir: str) -> Dict[str, Dict[str, str]]:
    result: Dict[str, Dict[str, str]] = {}
    if not os.path.isdir(trans_dir):
        return result
    for fn in sorted(os.listdir(trans_dir)):
        if not fn.endswith(".json"):
            continue
        if fn.startswith("_") or fn.lower() == "overrides.json":
            continue
        tname = os.path.splitext(fn)[0]
        try:
            d = load_json(os.path.join(trans_dir, fn))
            if isinstance(d, dict):
                result[tname] = {k: ("" if v is None else str(v)) for k, v in d.items() if not k.startswith("_")}
        except Exception as e:
            print(f"[警告] 读取翻译文件失败 {fn}: {e}")
    return result


def validate_single_entry(tname: str, key: str, zh: str, ko: str, en: str) -> List[str]:
    issues: List[str] = []
    src = ko if (ko or "").strip() else (en or "")
    if HANGUL_RE.search(zh):
        issues.append("包含未翻译的韩文字符 (Hangul)")
    # Check stray brackets
    c1 = ANGLE_TAG_RE.sub("", zh)
    if "<" in c1 or ">" in c1:
        issues.append("存在未闭合或格式错误的尖括号标签 <...>")
    c2 = IMPACT_TOKEN_RE.sub("", FMT_TOKEN_RE.sub("", KEY_TOKEN_RE.sub("", zh)))
    if "{" in c2 or "}" in c2:
        issues.append("存在未闭合或格式错误的花括号占位符 {...}")
    # Check {Key:...} and {0}
    src_keys = Counter(KEY_TOKEN_RE.findall(src))
    zh_keys = Counter(KEY_TOKEN_RE.findall(zh))
    if src_keys != zh_keys:
        alt = en if src == ko else ko
        if Counter(KEY_TOKEN_RE.findall(alt or "")) != zh_keys:
            issues.append(f"按键图标占位符不一致: 原文={dict(src_keys)}, 译文={dict(zh_keys)}")
    src_fmts = Counter(FMT_TOKEN_RE.findall(src))
    zh_fmts = Counter(FMT_TOKEN_RE.findall(zh))
    if src_fmts != zh_fmts:
        issues.append(f"格式化占位符不一致: 原文={dict(src_fmts)}, 译文={dict(zh_fmts)}")
    # Check {impact}
    src_imp = Counter(IMPACT_TOKEN_RE.findall(src))
    zh_imp = Counter(IMPACT_TOKEN_RE.findall(zh))
    if src_imp != zh_imp:
        alt = en if src == ko else ko
        if Counter(IMPACT_TOKEN_RE.findall(alt or "")) != zh_imp:
            issues.append(f"{{impact}} 标签不一致: 原文={dict(src_imp)}, 译文={dict(zh_imp)}")
    return issues


def run_sync(game_dir: str, mod_dir: str, check_only: bool = False) -> int:
    if not is_game_root(game_dir):
        print(f"[错误] 找不到游戏目录或 Addressables 资源目录: {game_dir!r}")
        print("请使用 --game-dir 指定 INARI Playtest 根目录（包含 Inari.exe 和 Inari_Data）。")
        return 1

    trans_dir = os.path.join(mod_dir, "translations")
    reports_dir = os.path.join(mod_dir, "update_reports")
    snapshot_path = os.path.join(trans_dir, "_source_snapshot.json")

    print(f"[信息] 游戏目录: {game_dir}")
    print(f"[信息] 汉化目录: {mod_dir}")
    print("[信息] 正在解析游戏本地化 Bundle (纯 Python，只读)...")

    live = extract_game_string_tables(game_dir)
    live_meta = live["meta"]
    live_tables = live["tables"]
    print(
        f"[信息] 解析完成: Unity {live_meta['unity_version']} | catalog={live_meta['catalog_hash'][:12]} | "
        f"{len(live_tables)} 张表 / {live_meta['total_keys']} 个词条"
    )

    old_snapshot = load_json(snapshot_path) if os.path.isfile(snapshot_path) else {"_meta": {}, "tables": {}}
    old_tables = old_snapshot.get("tables", {})
    cur_trans = load_current_translations(trans_dir)

    pending: Dict[str, Any] = {
        "_meta": {
            "instructions": (
                "请在每个条目的 zh_CN 字段填入简体中文译文，保存后双击运行 合并新增翻译.bat（或执行 sync_update.py --merge）。"
                "对于 status='changed' 的条目，若确认现有译文无需修改，可将 keep_existing 改为 true。"
            ),
            "generated_at": datetime.datetime.now().isoformat(timespec="seconds"),
            "game_unity_version": live_meta["unity_version"],
            "old_catalog_hash": old_snapshot.get("_meta", {}).get("catalog_hash", ""),
            "new_catalog_hash": live_meta["catalog_hash"],
        },
        "tables": {},
    }

    summary_rows = []
    total_added = 0
    total_changed = 0
    total_missing = 0
    total_removed = 0
    new_table_names: List[str] = []
    removed_keys_by_table: Dict[str, List[str]] = {}

    all_tname_set = sorted(set(live_tables.keys()) | set(old_tables.keys()))
    for tname in all_tname_set:
        l_ents = live_tables.get(tname, {})
        o_ents = old_tables.get(tname, {})
        zh_ents = cur_trans.get(tname, {})

        if tname not in old_tables and tname not in cur_trans:
            new_table_names.append(tname)

        t_pending: Dict[str, Any] = {}
        t_added = 0
        t_changed = 0
        t_missing = 0

        for k, l_info in l_ents.items():
            l_ko = l_info.get("ko")
            l_en = l_info.get("en")
            has_source = bool((l_ko or "").strip() or (l_en or "").strip())
            cur_zh = zh_ents.get(k)

            if k not in o_ents and k not in zh_ents:
                if has_source:
                    t_added += 1
                    t_pending[k] = {
                        "status": "added",
                        "id": l_info.get("id"),
                        "ko": l_ko,
                        "en": l_en,
                        "tags": l_info.get("tags", []),
                        "placeholders": l_info.get("placeholders", []),
                        "comments": l_info.get("comments", []),
                        "zh_CN": "",
                    }
            else:
                o_info = o_ents.get(k, {})
                o_ko = o_info.get("ko")
                o_en = o_info.get("en")
                src_changed = (k in o_ents) and ((l_ko != o_ko) or (l_en != o_en))
                if src_changed:
                    t_changed += 1
                    t_pending[k] = {
                        "status": "changed",
                        "id": l_info.get("id"),
                        "old_ko": o_ko,
                        "ko": l_ko,
                        "old_en": o_en,
                        "en": l_en,
                        "tags": l_info.get("tags", []),
                        "placeholders": l_info.get("placeholders", []),
                        "current_zh_CN": cur_zh or "",
                        "zh_CN": cur_zh or "",
                        "keep_existing": False,
                    }
                elif has_source and (cur_zh is None or not cur_zh.strip()):
                    t_missing += 1
                    t_pending[k] = {
                        "status": "missing_translation",
                        "id": l_info.get("id"),
                        "ko": l_ko,
                        "en": l_en,
                        "tags": l_info.get("tags", []),
                        "placeholders": l_info.get("placeholders", []),
                        "zh_CN": "",
                    }

        removed = sorted(set(o_ents.keys()) - set(l_ents.keys()))
        if removed:
            removed_keys_by_table[tname] = removed
            total_removed += len(removed)

        if t_pending:
            pending["tables"][tname] = t_pending

        total_added += t_added
        total_changed += t_changed
        total_missing += t_missing
        summary_rows.append((tname, len(l_ents), len(zh_ents), t_added, t_changed, t_missing, len(removed)))

    pending["_meta"]["counts"] = {
        "added": total_added,
        "changed": total_changed,
        "missing_translation": total_missing,
        "removed_in_game": total_removed,
        "new_tables": new_table_names,
    }

    total_pending = total_added + total_changed + total_missing

    if check_only:
        print(f"[检查结果] 新增={total_added}, 原文变更={total_changed}, 缺译={total_missing}, 游戏已删除={total_removed}")
        return 0 if total_pending == 0 else 2

    os.makedirs(reports_dir, exist_ok=True)
    pending_path = os.path.join(reports_dir, "pending_translation.json")
    diff_md_path = os.path.join(reports_dir, "diff_report.md")
    live_snap_path = os.path.join(reports_dir, "_latest_live_snapshot.json")

    save_json(pending_path, pending)
    save_json(
        live_snap_path,
        {
            "_meta": {
                "game": "INARI: The Seven Daughters (Playtest)",
                "unity_version": live_meta["unity_version"],
                "catalog_hash": live_meta["catalog_hash"],
                "generated_at": datetime.datetime.now().isoformat(timespec="seconds"),
                "total_keys": live_meta["total_keys"],
            },
            "tables": live_tables,
        },
    )

    # Write friendly Simplified Chinese Markdown report
    md = []
    md.append("# INARI 游戏更新文本同步报告\n")
    md.append(f"- 检查时间：`{pending['_meta']['generated_at']}`")
    md.append(f"- 游戏版本：`Unity {live_meta['unity_version']}`")
    md.append(f"- Addressables Catalog Hash：`{pending['_meta']['old_catalog_hash'] or '(首次)'}` → `{live_meta['catalog_hash']}`")
    md.append(f"- 现有中文翻译：**未被修改或覆盖（100% 保留）**\n")

    if total_pending == 0 and total_removed == 0:
        md.append("> **全部文本已是最新！** 没有发现新增、改动或缺失的词条，可以直接启动游戏。\n")
    else:
        md.append(
            f"> **检测到待处理变更**：新增 **{total_added}** 条、原文改动 **{total_changed}** 条、"
            f"缺失译文 **{total_missing}** 条、游戏已移除旧词条 **{total_removed}** 条。\n"
        )

    if new_table_names:
        md.append(f"**注意**：游戏新增了以下本地化表：`{', '.join(new_table_names)}`\n")

    md.append("## 分表统计\n")
    md.append("| 文本表 | 游戏当前词条 | 现有汉化词条 | 新增 | 原文变更 | 缺译 | 游戏已移除 |")
    md.append("|---|---:|---:|---:|---:|---:|---:|")
    for tname, lcnt, zcnt, a, c, m, r in summary_rows:
        md.append(f"| `{tname}` | {lcnt} | {zcnt} | {a} | {c} | {m} | {r} |")
    md.append("")

    if total_pending > 0:
        md.append("## 下一步操作\n")
        md.append(f"1. 打开 `update_reports\\pending_translation.json`。")
        md.append("2. 为每条 `added` / `missing_translation` 填入 `\"zh_CN\"` 简体中文译文。")
        md.append("3. 对于 `changed` 条目，对照 `old_ko`/`ko` 和 `old_en`/`en` 更新 `\"zh_CN\"`；若原译文仍然合适，可将 `\"keep_existing\"` 改为 `true`。")
        md.append("4. 保存后双击运行 **`合并新增翻译.bat`**（或在终端运行 `python tools\\sync_update.py --merge`）。")
        md.append("5. 若游戏正在运行，按 **`F5`** 即可实时热重载生效！\n")

        # Preview first 30 pending entries
        md.append("## 待处理条目预览（最多显示前 30 条）\n")
        shown = 0
        for tname, ents in pending["tables"].items():
            for k, item in ents.items():
                if shown >= 30:
                    break
                st = item["status"]
                ko_p = repr((item.get("ko") or "")[:60])
                en_p = repr((item.get("en") or "")[:60])
                md.append(f"- **[{st}]** `{tname}` / `{k}` — ko={ko_p} | en={en_p}")
                shown += 1
        md.append("")

    if removed_keys_by_table:
        md.append("## 游戏已移除的旧词条（已保留在现有 JSON 中，不影响运行）\n")
        for tname, rkeys in removed_keys_by_table.items():
            md.append(f"- `{tname}` ({len(rkeys)} 条): {', '.join(f'`{k}`' for k in rkeys[:15])}" + (" ..." if len(rkeys) > 15 else ""))
        md.append("")

    with open(diff_md_path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(md))

    print(f"[完成] 新增={total_added} | 原文变更={total_changed} | 缺译={total_missing} | 已移除={total_removed}")
    print(f"[输出] 待翻译文件: {pending_path}")
    print(f"[输出] 差异报告:   {diff_md_path}")
    return 0


def run_merge(mod_dir: str, pending_path: str) -> int:
    trans_dir = os.path.join(mod_dir, "translations")
    reports_dir = os.path.join(mod_dir, "update_reports")
    snapshot_path = os.path.join(trans_dir, "_source_snapshot.json")
    live_snap_path = os.path.join(reports_dir, "_latest_live_snapshot.json")

    if not pending_path:
        pending_path = os.path.join(reports_dir, "pending_translation.json")
    if not os.path.isfile(pending_path):
        print(f"[错误] 找不到待合并文件: {pending_path}")
        print("请先运行 同步游戏更新.bat 生成 update_reports\\pending_translation.json。")
        return 1

    try:
        pending = load_json(pending_path)
    except json.JSONDecodeError as e:
        print(f"[错误] pending_translation.json JSON 语法错误，请检查引号/逗号: {e}")
        return 1

    pending_tables = pending.get("tables", {})
    if not pending_tables:
        print("[信息] pending_translation.json 中没有待合并条目，无需修改。")
        return 0

    os.makedirs(trans_dir, exist_ok=True)
    # Create timestamped backup before editing any translation file
    ts = datetime.datetime.now().strftime("%Y%m%d_%H%M%S")
    backup_dir = os.path.join(reports_dir, f"backup_{ts}")
    os.makedirs(backup_dir, exist_ok=True)
    for fn in os.listdir(trans_dir):
        if fn.endswith(".json"):
            shutil.copy2(os.path.join(trans_dir, fn), os.path.join(backup_dir, fn))
    print(f"[备份] 已备份当前翻译文件至: {backup_dir}")

    snapshot = load_json(snapshot_path) if os.path.isfile(snapshot_path) else {"_meta": {}, "tables": {}}
    live_snap = load_json(live_snap_path) if os.path.isfile(live_snap_path) else {"_meta": {}, "tables": {}}

    merged_count = 0
    kept_count = 0
    skipped_unfilled = 0
    validation_warnings: List[str] = []

    for tname, p_ents in pending_tables.items():
        t_path = os.path.join(trans_dir, f"{tname}.json")
        t_data = load_json(t_path) if os.path.isfile(t_path) else {}
        snap_t = snapshot.setdefault("tables", {}).setdefault(tname, {})
        live_t = live_snap.get("tables", {}).get(tname, {})
        t_modified = False

        for k, item in p_ents.items():
            st = item.get("status", "added")
            zh = item.get("zh_CN", "")
            if zh is None:
                zh = ""
            zh = str(zh)
            keep_existing = bool(item.get("keep_existing", False))
            ko = item.get("ko") or ""
            en = item.get("en") or ""

            resolved = False
            if st in ("added", "missing_translation"):
                if zh.strip():
                    t_data[k] = zh
                    t_modified = True
                    merged_count += 1
                    resolved = True
                else:
                    skipped_unfilled += 1
            elif st == "changed":
                old_zh = str(item.get("current_zh_CN", ""))
                if keep_existing:
                    kept_count += 1
                    resolved = True
                elif zh.strip() and zh != old_zh:
                    t_data[k] = zh
                    t_modified = True
                    merged_count += 1
                    resolved = True
                else:
                    skipped_unfilled += 1

            if resolved:
                # Validate merged entry
                if zh.strip():
                    for iss in validate_single_entry(tname, k, zh, ko, en):
                        validation_warnings.append(f"[{tname} / {k}] {iss}")
                # Refresh snapshot for this key
                if k in live_t:
                    snap_t[k] = live_t[k]
                else:
                    snap_t[k] = {
                        "id": item.get("id"),
                        "ko": item.get("ko"),
                        "en": item.get("en"),
                        "smart": False,
                        "tags": item.get("tags", []),
                        "placeholders": item.get("placeholders", []),
                        "comments": item.get("comments", []),
                    }

        if t_modified:
            save_json(t_path, t_data)
            print(f"[更新] 已写入 {t_path}")

    # Refresh snapshot metadata if all pending items were resolved
    if live_snap.get("_meta"):
        snapshot.setdefault("_meta", {}).update({
            "unity_version": live_snap["_meta"].get("unity_version", snapshot.get("_meta", {}).get("unity_version", "")),
            "last_merged_at": datetime.datetime.now().isoformat(timespec="seconds"),
        })
        if skipped_unfilled == 0:
            snapshot["_meta"]["catalog_hash"] = live_snap["_meta"].get("catalog_hash", "")
    save_json(snapshot_path, snapshot)

    print("\n================ 合并完成 ================")
    print(f"成功合并译文: {merged_count} 条")
    print(f"确认沿用旧译文: {kept_count} 条")
    print(f"跳过（尚未填写/未确认）: {skipped_unfilled} 条")
    print(f"校验警告: {len(validation_warnings)} 条")
    for w in validation_warnings[:30]:
        print(f"  [警告] {w}")
    if len(validation_warnings) > 30:
        print(f"  ... 还有 {len(validation_warnings) - 30} 条警告")
    if skipped_unfilled == 0:
        print("所有待更新词条已全部合并并刷新基准快照！游戏中按 F5 即可热重载。")
    else:
        print("仍有未填写条目，下次运行 同步游戏更新.bat 时会继续保留提示。")
    return 0


def main() -> int:
    ap = argparse.ArgumentParser(description="INARI Playtest Steam-Update Sync & Merge Tool")
    ap.add_argument("--game-dir", default="", help="Path to INARI Playtest root directory")
    ap.add_argument("--mod-dir", default="", help="Path to InariChineseMod directory")
    ap.add_argument("--check-only", action="store_true", help="Only check for updates without writing files (exit 2 if updates exist)")
    ap.add_argument("--merge", nargs="?", const="", default=None, help="Merge translated entries from pending_translation.json back into translations/*.json")
    args = ap.parse_args()

    game_dir, mod_dir = auto_locate_dirs(args.game_dir, args.mod_dir)
    if args.merge is not None:
        return run_merge(mod_dir, args.merge)
    return run_sync(game_dir, mod_dir, check_only=args.check_only)


if __name__ == "__main__":
    sys.exit(main())
