#!/usr/bin/env python3
"""
Merge translation shards (or validate existing per-table JSONs) and run
strict automated QA validation against _source_snapshot.json and glossary_locked.json.

Outputs:
  - Per-table flat UTF-8 JSONs: UITable.json, ReportTable.json, TutorialTable.json,
    ItemTable.json, BarkTable.json, DialogueTable.json + overrides.json
  - _source_snapshot.json (source baseline for future Steam Playtest update diffs)
  - qa_report.json + qa_report.md

Zero external dependencies (Python 3 stdlib only).
"""

import argparse
import datetime
import json
import os
import re
import sys
from collections import Counter, defaultdict
from typing import Any, Dict, List, Optional, Tuple

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
MOD_ROOT = os.path.dirname(SCRIPT_DIR)

DEFAULT_TEMPLATE = os.path.join(MOD_ROOT, "translations", "_source_snapshot.json")
DEFAULT_GLOSSARY = os.path.join(MOD_ROOT, "reference", "glossary_locked.json")
DEFAULT_SHARDS_DIR = os.path.join(MOD_ROOT, "translations")
DEFAULT_OUT_DIR = os.path.join(MOD_ROOT, "translations")
DEFAULT_REPORT_DIR = os.path.join(MOD_ROOT, "update_reports", "qa_reports")

EXPECTED_TABLES = [
    "BarkTable",
    "DialogueTable",
    "ItemTable",
    "ReportTable",
    "TutorialTable",
    "UITable",
]

DEFAULT_SHARD_FILES = [
    "part_ui_tut_rep.json",
    "part_item_bark.json",
    "part_dlg_a.json",
    "part_dlg_b.json",
]

HANGUL_RE = re.compile(r"[\uAC00-\uD7A3\u1100-\u11FF\u3130-\u318F]")
ANGLE_TAG_RE = re.compile(r"<(/?[a-zA-Z0-9_#-]+)(?:=[^>]*)?(?:\s+[^>]*)?>")
KEY_TOKEN_RE = re.compile(r"\{Key:[^{}]+\}")
FMT_TOKEN_RE = re.compile(r"\{\d+(?::[^{}]+)?\}")
IMPACT_TOKEN_RE = re.compile(r"\{/?impact(?:\s+[^{}]+)?\}")
ANY_TAG_STRIP_RE = re.compile(r"<[^>]+>|\{/?impact(?:\s+[^{}]+)?\}|\{Key:[^{}]+\}")

# Forbidden/inconsistent terms strictly banned by glossary_locked.json
FORBIDDEN_PATTERNS = [
    ("龙王", "Glossary bans '龙王' in-game (use 天神 / 青龙天神 / 天龙 / 主君)"),
    ("七皇女", "Glossary locks 七位公主 / 公主 (never 七皇女 in-game)"),
    ("伊兹那", "Glossary locks Izuna -> 泉奈"),
    ("卡娜埃", "Glossary locks Kanae -> 佳奈惠"),
    ("卡纳埃", "Glossary locks Kanae -> 佳奈惠"),
    ("卡纳艾", "Glossary locks Kanae -> 佳奈惠"),
    ("阿基", "Glossary locks Aki -> 亚树"),
    ("手里剑", "Glossary locks 수리검/Kunai -> 苦无 (never 手里剑)"),
    ("绯红花园", "Glossary locks 화륜성/Crimson Gardens -> 花轮城"),
    ("绯红之园", "Glossary locks 화륜성/Crimson Gardens -> 花轮城"),
    ("红莲城", "Glossary locks 화륜성 -> 花轮城"),
]

# Soft source-to-target glossary consistency checks (checked when Korean source contains term)
TERM_EXPECTATIONS = [
    ("이즈나", ["泉奈"], "Izuna -> 泉奈"),
    ("카나에", ["佳奈惠"], "Kanae -> 佳奈惠"),
    ("유키", ["由纪"], "Yuki -> 由纪"),
    ("이카네", ["伊兼"], "Ikane -> 伊兼"),
    ("카토리", ["香取"], "Katori -> 香取"),
    ("유메", ["悠芽"], "Yume -> 悠芽"),
    ("카무라", ["神村"], "Kamura -> 神村"),
    ("사하", ["佐羽"], "Saha -> 佐羽"),
    ("우보", ["宇保"], "Ubo -> 宇保"),
    ("키루", ["希琉"], "Kiru -> 希琉"),
    ("츠무기", ["紬"], "Tsumugi -> 紬"),
    ("쿄로", ["巧洛"], "Kyoro -> 巧洛"),
    ("화륜성", ["花轮城"], "Crimson Gardens -> 花轮城"),
    ("청동성", ["青铜城"], "Bronze Citadel -> 青铜城"),
    ("코토센", ["琴川"], "Kotosen -> 琴川"),
    ("뭉치벌레", ["团团虫"], "Bundlebug -> 团团虫"),
    ("도화 수리검", ["桃花苦无"], "Explosive Kunai -> 桃花苦无"),
    ("영혼 불꽃", ["魂火"], "Soul Flame -> 魂火"),
    ("영혼 파편", ["灵魂碎片"], "Soul Shard -> 灵魂碎片"),
    ("저스트 회피", ["完美闪避"], "Perfect Dodge -> 完美闪避"),
    ("보스 챌린지", ["首领挑战"], "Boss Challenge -> 首领挑战"),
    ("천계경", ["天界经"], "The Codex -> 天界经"),
]


def load_json(path: str) -> Any:
    with open(path, "r", encoding="utf-8") as f:
        return json.load(f)


def save_json(path: str, data: Any) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, ensure_ascii=False, indent=2)
        f.write("\n")


def get_en_override_keys(glossary: Dict[str, Any]) -> set:
    """Return set of (table, key) where glossary_locked.json designates `en` as authoritative source."""
    overrides = set()
    ar = glossary.get("anomaly_resolutions", {})
    for k in ar.get("DialogueTable", {}).get("template4_use_en_korean_text_instead_of_ko_stub", []):
        overrides.add(("DialogueTable", k))
    for k in ar.get("ItemTable", {}).get("use_en_field_real_content_ignore_ko_stub_or_duplicate", {}).keys():
        overrides.add(("ItemTable", k))
    overrides.add(("TutorialTable", "kunai_teleport_popup_p1_keyboard_1"))
    return overrides


def authoritative_source(table: str, key: str, entry: Dict[str, Any], en_overrides: set) -> Tuple[str, str]:
    """Return (source_lang_used, text) according to glossary_locked.json rules."""
    ko = entry.get("ko")
    en = entry.get("en")
    ko_s = "" if ko is None else str(ko)
    en_s = "" if en is None else str(en)
    if (table, key) in en_overrides:
        return "en", en_s
    if ko_s.strip():
        return "ko", ko_s
    if en_s.strip():
        return "en", en_s
    return "ko", ""


def extract_structural_tags(text: str) -> Dict[str, Counter]:
    angle_full = Counter(m.group(0) for m in ANGLE_TAG_RE.finditer(text))
    angle_names = Counter(m.group(1).lower() for m in ANGLE_TAG_RE.finditer(text))
    keys = Counter(KEY_TOKEN_RE.findall(text))
    fmts = Counter(FMT_TOKEN_RE.findall(text))
    impacts = Counter(IMPACT_TOKEN_RE.findall(text))
    return {
        "angle_full": angle_full,
        "angle_names": angle_names,
        "keys": keys,
        "fmts": fmts,
        "impacts": impacts,
    }


def check_unbalanced_brackets(text: str) -> List[str]:
    issues = []
    # Check stray unclosed < or > outside known tags
    cleaned = ANGLE_TAG_RE.sub("", text)
    if "<" in cleaned or ">" in cleaned:
        issues.append(f"Stray angle bracket outside valid tag: {cleaned[:80]!r}")
    # Check stray unclosed { or } outside valid {Key:...}, {0}, {impact...}, {/impact}
    c2 = KEY_TOKEN_RE.sub("", text)
    c2 = FMT_TOKEN_RE.sub("", c2)
    c2 = IMPACT_TOKEN_RE.sub("", c2)
    if "{" in c2 or "}" in c2:
        issues.append(f"Stray/malformed brace token: {c2[:80]!r}")
    # Check open/close parity for {impact ...} / {/impact}
    imp_open = len(re.findall(r"\{impact(?:\s+[^{}]+)?\}", text))
    imp_close = len(re.findall(r"\{/impact\}", text))
    # Note: a few original ko strings omit {/impact} at end-of-line; we check against source separately.
    return issues


def merge_shards(shard_paths: List[str]) -> Tuple[Dict[str, Dict[str, str]], List[str]]:
    merged: Dict[str, Dict[str, str]] = {t: {} for t in EXPECTED_TABLES}
    merge_errors: List[str] = []
    for sp in shard_paths:
        if not os.path.isfile(sp):
            merge_errors.append(f"Missing shard file: {sp}")
            continue
        data = load_json(sp)
        if not isinstance(data, dict):
            merge_errors.append(f"Shard root is not a JSON object: {sp}")
            continue
        for tname, entries in data.items():
            if tname.startswith("_"):
                continue
            if tname not in merged:
                merge_errors.append(f"Unknown table {tname!r} in shard {os.path.basename(sp)}")
                merged[tname] = {}
            if not isinstance(entries, dict):
                merge_errors.append(f"Table {tname!r} in {os.path.basename(sp)} is not a dict")
                continue
            for k, v in entries.items():
                if k in merged[tname]:
                    merge_errors.append(f"Duplicate key {tname}.{k} across shards (seen again in {os.path.basename(sp)})")
                if not isinstance(v, str):
                    merge_errors.append(f"Non-string translation value for {tname}.{k}: {type(v).__name__}")
                    v = "" if v is None else str(v)
                merged[tname][k] = v
    return merged, merge_errors


def load_per_table_dir(input_dir: str) -> Tuple[Dict[str, Dict[str, str]], List[str]]:
    merged: Dict[str, Dict[str, str]] = {}
    errors: List[str] = []
    for tname in EXPECTED_TABLES:
        p = os.path.join(input_dir, f"{tname}.json")
        if not os.path.isfile(p):
            errors.append(f"Missing table file: {p}")
            merged[tname] = {}
            continue
        d = load_json(p)
        if not isinstance(d, dict):
            errors.append(f"Table file is not a dict: {p}")
            merged[tname] = {}
            continue
        merged[tname] = {k: ("" if v is None else str(v)) for k, v in d.items() if not k.startswith("_")}
    return merged, errors


def build_dry_run_from_template(template: Dict[str, Any]) -> Dict[str, Dict[str, str]]:
    """Build synthetic placeholder zh-CN data from template solely to test validator & pipeline."""
    out: Dict[str, Dict[str, str]] = {}
    for tname, entries in template["tables"].items():
        out[tname] = {}
        for k, info in entries.items():
            ko = info.get("ko") or ""
            en = info.get("en") or ""
            zh = info.get("zh_CN") or ""
            if zh:
                out[tname][k] = zh
            elif not ko and not en:
                out[tname][k] = ""
            else:
                out[tname][k] = en if en else ko
    return out


def validate_translations(
    merged: Dict[str, Dict[str, str]],
    template: Dict[str, Any],
    glossary: Dict[str, Any],
    merge_errors: List[str],
) -> Dict[str, Any]:
    errors: List[Dict[str, Any]] = [{"table": "_merge", "key": "", "code": "MERGE_ERROR", "msg": e} for e in merge_errors]
    warnings: List[Dict[str, Any]] = []
    stats_by_table: Dict[str, Dict[str, Any]] = {}

    en_overrides = get_en_override_keys(glossary)
    ui_locked = glossary.get("ui_locked", {})
    report_unit = glossary.get("anomaly_resolutions", {}).get("ReportTable", {}).get("REPORT_LABEL_UNIT", "名")

    tpl_tables = template.get("tables", {})
    all_table_names = sorted(set(tpl_tables.keys()) | set(merged.keys()))

    for tname in all_table_names:
        expected_entries = tpl_tables.get(tname, {})
        actual_entries = merged.get(tname, {})
        exp_keys = set(expected_entries.keys())
        act_keys = set(actual_entries.keys())

        missing_keys = sorted(exp_keys - act_keys)
        extra_keys = sorted(act_keys - exp_keys)
        for k in missing_keys:
            errors.append({"table": tname, "key": k, "code": "MISSING_KEY", "msg": "Key missing from translation"})
        for k in extra_keys:
            errors.append({"table": tname, "key": k, "code": "EXTRA_KEY", "msg": "Unexpected key not in SharedTableData"})

        t_err_cnt = len(missing_keys) + len(extra_keys)
        t_warn_cnt = 0
        non_empty_zh = 0
        total_zh_chars = 0

        for k in sorted(exp_keys & act_keys):
            info = expected_entries[k]
            zh = actual_entries[k]
            if zh:
                non_empty_zh += 1
                total_zh_chars += len(zh)

            src_lang, src_txt = authoritative_source(tname, k, info, en_overrides)
            ko_txt = info.get("ko") or ""
            en_txt = info.get("en") or ""

            # 1. Empty / non-empty parity
            if src_txt.strip() and not zh.strip():
                errors.append({"table": tname, "key": k, "code": "EMPTY_TRANSLATION", "msg": f"Non-empty {src_lang} source translated to empty string", "src": src_txt[:80]})
                t_err_cnt += 1
                continue
            if not ko_txt.strip() and not en_txt.strip() and zh.strip():
                errors.append({"table": tname, "key": k, "code": "POLLUTED_EMPTY", "msg": f"Genuinely empty source has non-empty zh_CN: {zh[:60]!r}"})
                t_err_cnt += 1
                continue
            if not zh:
                continue

            # 2. Zero leftover Hangul
            if HANGUL_RE.search(zh):
                errors.append({"table": tname, "key": k, "code": "LEFTOVER_HANGUL", "msg": f"Untranslated Korean Hangul detected: {zh[:100]!r}"})
                t_err_cnt += 1

            # 3. Malformed brackets
            for b_issue in check_unbalanced_brackets(zh):
                errors.append({"table": tname, "key": k, "code": "MALFORMED_TAG", "msg": b_issue})
                t_err_cnt += 1

            # 4. Exact {Key:...} and {0} placeholder parity against authoritative source
            src_tags = extract_structural_tags(src_txt)
            zh_tags = extract_structural_tags(zh)
            if src_tags["keys"] != zh_tags["keys"]:
                errors.append({
                    "table": tname, "key": k, "code": "KEY_TOKEN_MISMATCH",
                    "msg": f"{{Key:...}} mismatch vs {src_lang}: expected {dict(src_tags['keys'])}, got {dict(zh_tags['keys'])}",
                })
                t_err_cnt += 1
            if src_tags["fmts"] != zh_tags["fmts"]:
                errors.append({
                    "table": tname, "key": k, "code": "FMT_PLACEHOLDER_MISMATCH",
                    "msg": f"Format placeholder mismatch vs {src_lang}: expected {dict(src_tags['fmts'])}, got {dict(zh_tags['fmts'])}",
                })
                t_err_cnt += 1

            # 5. {impact ...} / {/impact} parity
            if src_tags["impacts"] != zh_tags["impacts"]:
                # Check if matches the other locale (en/ko) verbatim
                alt_txt = en_txt if src_lang == "ko" else ko_txt
                alt_tags = extract_structural_tags(alt_txt)
                if alt_tags["impacts"] == zh_tags["impacts"] and alt_txt.strip():
                    warnings.append({
                        "table": tname, "key": k, "code": "IMPACT_MATCHES_ALT_LOCALE",
                        "msg": f"{{impact}} matches alt locale rather than {src_lang}: src={dict(src_tags['impacts'])}, zh={dict(zh_tags['impacts'])}",
                    })
                    t_warn_cnt += 1
                else:
                    errors.append({
                        "table": tname, "key": k, "code": "IMPACT_TAG_MISMATCH",
                        "msg": f"{{impact}} mismatch vs {src_lang}: expected {dict(src_tags['impacts'])}, got {dict(zh_tags['impacts'])}",
                    })
                    t_err_cnt += 1

            # 6. Angle-bracket TMP / TextAnimator tag parity
            # Separate critical animation/style tags from layout-only <br> / <i>
            critical_tags = {"waitfor", "color", "/color", "size", "shake", "/shake", "speed", "emotion", "/emotion", "wave", "/wave", "bounce", "/bounce", "shine", "/shine", "camshake", "b", "/b"}
            src_crit = Counter({tg: c for tg, c in src_tags["angle_names"].items() if tg in critical_tags})
            zh_crit = Counter({tg: c for tg, c in zh_tags["angle_names"].items() if tg in critical_tags})
            if src_crit != zh_crit:
                alt_txt = en_txt if src_lang == "ko" else ko_txt
                alt_tags = extract_structural_tags(alt_txt)
                alt_crit = Counter({tg: c for tg, c in alt_tags["angle_names"].items() if tg in critical_tags})
                # Compare non-waitfor tags strictly as ERROR, waitfor delta as WARNING if close
                src_no_wf = Counter({tg: c for tg, c in src_crit.items() if tg != "waitfor"})
                zh_no_wf = Counter({tg: c for tg, c in zh_crit.items() if tg != "waitfor"})
                alt_no_wf = Counter({tg: c for tg, c in alt_crit.items() if tg != "waitfor"})
                if src_no_wf != zh_no_wf and not (alt_no_wf == zh_no_wf and alt_txt.strip()):
                    errors.append({
                        "table": tname, "key": k, "code": "TAG_MISMATCH",
                        "msg": f"TMP/TextAnimator tag mismatch vs {src_lang}: expected {dict(src_crit)}, got {dict(zh_crit)}",
                    })
                    t_err_cnt += 1
                else:
                    warnings.append({
                        "table": tname, "key": k, "code": "TAG_DELTA_SOFT",
                        "msg": f"Tag count differs from {src_lang} (waitfor or matches alt locale): src={dict(src_crit)}, zh={dict(zh_crit)}",
                    })
                    t_warn_cnt += 1

            # Check pipe '|' separator parity (if used for multi-choice strings)
            if "|" in src_txt and src_txt.count("|") != zh.count("|"):
                errors.append({
                    "table": tname, "key": k, "code": "PIPE_SEPARATOR_MISMATCH",
                    "msg": f"Pipe '|' count mismatch: src={src_txt.count('|')}, zh={zh.count('|')}",
                })
                t_err_cnt += 1

            # 7. Glossary compliance checks
            for bad_term, reason in FORBIDDEN_PATTERNS:
                if bad_term in zh:
                    errors.append({
                        "table": tname, "key": k, "code": "FORBIDDEN_TERM",
                        "msg": f"Contains forbidden term {bad_term!r}: {reason}",
                        "zh": zh[:100],
                    })
                    t_err_cnt += 1

            if k in ui_locked and zh != ui_locked[k]:
                errors.append({
                    "table": tname, "key": k, "code": "LOCKED_UI_MISMATCH",
                    "msg": f"Locked glossary value mismatch: expected {ui_locked[k]!r}, got {zh!r}",
                })
                t_err_cnt += 1

            if tname == "ReportTable" and k == "REPORT_LABEL_UNIT" and zh != report_unit:
                errors.append({
                    "table": tname, "key": k, "code": "LOCKED_REPORT_UNIT_MISMATCH",
                    "msg": f"Expected {report_unit!r}, got {zh!r}",
                })
                t_err_cnt += 1

            # Soft Korean-term expectation checks (warnings for human review)
            if src_lang == "ko":
                for ko_term, expected_zh_opts, label in TERM_EXPECTATIONS:
                    # Require word-start boundary before Korean syllable so e.g. 노심초사하다 doesn't match 사하
                    if re.search(r"(?<![\uAC00-\uD7A3])" + re.escape(ko_term), src_txt) and not any(opt in zh for opt in expected_zh_opts):
                        warnings.append({
                            "table": tname, "key": k, "code": "GLOSSARY_TERM_CHECK",
                            "msg": f"Source has {ko_term!r} ({label}) but zh lacks {expected_zh_opts}: zh={zh[:80]!r}",
                        })
                        t_warn_cnt += 1

            # 8. UI / Report line-length audit
            visible_zh = ANY_TAG_STRIP_RE.sub("", zh)
            visible_ko = ANY_TAG_STRIP_RE.sub("", ko_txt)
            if tname == "UITable" and len(visible_ko) <= 12 and len(visible_zh) > 20:
                warnings.append({
                    "table": tname, "key": k, "code": "UI_LENGTH_WARNING",
                    "msg": f"Compact UI label may overflow (ko={len(visible_ko)}ch -> zh={len(visible_zh)}ch): {visible_zh!r}",
                })
                t_warn_cnt += 1
            if tname == "ReportTable" and k.endswith("_BODY"):
                body_lines = re.split(r"\n|<br\s*/?>", visible_zh)
                longest = max((len(ln.strip()) for ln in body_lines), default=0)
                if longest > 28:
                    warnings.append({
                        "table": tname, "key": k, "code": "REPORT_LINE_LENGTH",
                        "msg": f"ReportTable line length {longest}ch (>28ch; relies on runtime CJK wrap patch): {visible_zh[:80]!r}",
                    })
                    t_warn_cnt += 1

        stats_by_table[tname] = {
            "expected_keys": len(exp_keys),
            "actual_keys": len(act_keys),
            "missing_keys": len(missing_keys),
            "extra_keys": len(extra_keys),
            "non_empty_zh": non_empty_zh,
            "total_zh_chars": total_zh_chars,
            "errors": t_err_cnt,
            "warnings": t_warn_cnt,
        }

    return {
        "timestamp": datetime.datetime.now().isoformat(timespec="seconds"),
        "passed": len(errors) == 0,
        "total_expected_keys": sum(len(v) for v in tpl_tables.values()),
        "total_actual_keys": sum(len(v) for v in merged.values()),
        "error_count": len(errors),
        "warning_count": len(warnings),
        "error_breakdown": dict(Counter(e["code"] for e in errors)),
        "warning_breakdown": dict(Counter(w["code"] for w in warnings)),
        "tables": stats_by_table,
        "errors": errors,
        "warnings": warnings,
    }


def write_qa_markdown(report: Dict[str, Any], out_path: str) -> None:
    lines = []
    status = "PASS (0 errors)" if report["passed"] else f"FAIL ({report['error_count']} errors)"
    lines.append(f"# INARI Chinese Translation QA Report — {status}\n")
    lines.append(f"- Generated: `{report['timestamp']}`")
    lines.append(f"- Keys: `{report['total_actual_keys']} / {report['total_expected_keys']}`")
    lines.append(f"- Errors: **{report['error_count']}** | Warnings: **{report['warning_count']}**\n")

    lines.append("## Per-Table Summary\n")
    lines.append("| Table | Expected | Actual | Non-Empty zh-CN | zh-CN Chars | Errors | Warnings |")
    lines.append("|---|---:|---:|---:|---:|---:|---:|")
    for tname, st in sorted(report["tables"].items()):
        lines.append(
            f"| `{tname}` | {st['expected_keys']} | {st['actual_keys']} | {st['non_empty_zh']} | {st['total_zh_chars']} | {st['errors']} | {st['warnings']} |"
        )
    lines.append("")

    if report["error_breakdown"]:
        lines.append("## Error Breakdown\n")
        for code, cnt in sorted(report["error_breakdown"].items(), key=lambda x: -x[1]):
            lines.append(f"- `{code}`: {cnt}")
        lines.append("")

    if report["warning_breakdown"]:
        lines.append("## Warning Breakdown\n")
        for code, cnt in sorted(report["warning_breakdown"].items(), key=lambda x: -x[1]):
            lines.append(f"- `{code}`: {cnt}")
        lines.append("")

    if report["errors"]:
        lines.append("## Errors (Action Required)\n")
        for e in report["errors"][:200]:
            lines.append(f"- **[{e['code']}]** `{e['table']}` / `{e['key']}`: {e['msg']}")
        if len(report["errors"]) > 200:
            lines.append(f"- ... ({len(report['errors']) - 200} more errors; see `qa_report.json`)")
        lines.append("")

    if report["warnings"]:
        lines.append("## Warnings (Review Recommended)\n")
        for w in report["warnings"][:150]:
            lines.append(f"- **[{w['code']}]** `{w['table']}` / `{w['key']}`: {w['msg']}")
        if len(report["warnings"]) > 150:
            lines.append(f"- ... ({len(report['warnings']) - 150} more warnings; see `qa_report.json`)")
        lines.append("")

    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    with open(out_path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines))


def write_merged_outputs(merged: Dict[str, Dict[str, str]], template: Dict[str, Any], out_dir: str, catalog_hash: str = "") -> None:
    os.makedirs(out_dir, exist_ok=True)
    # Write clean flat per-table JSON files (preserving template key order)
    for tname in EXPECTED_TABLES:
        tpl_keys = list(template["tables"].get(tname, {}).keys())
        table_dict = merged.get(tname, {})
        ordered = {}
        for k in tpl_keys:
            if k in table_dict:
                ordered[k] = table_dict[k]
        for k in sorted(table_dict.keys()):
            if k not in ordered:
                ordered[k] = table_dict[k]
        save_json(os.path.join(out_dir, f"{tname}.json"), ordered)

    # Create empty user overrides.json template if not already present
    ov_path = os.path.join(out_dir, "overrides.json")
    if not os.path.exists(ov_path):
        save_json(ov_path, {})

    # Write _source_snapshot.json for future Steam Playtest update diffing
    snapshot = {
        "_meta": {
            "game": "INARI: The Seven Daughters (Playtest)",
            "unity_version": template.get("_meta", {}).get("unity_version", "6000.3.9f1"),
            "catalog_hash": catalog_hash,
            "generated_at": datetime.datetime.now().isoformat(timespec="seconds"),
            "total_keys": sum(len(v) for v in template["tables"].values()),
        },
        "tables": {},
    }
    for tname, entries in template["tables"].items():
        snapshot["tables"][tname] = {
            k: {
                "id": info.get("id"),
                "ko": info.get("ko"),
                "en": info.get("en"),
                "smart": bool(info.get("smart", False)),
                "tags": info.get("tags", []),
                "placeholders": info.get("placeholders", []),
                "comments": info.get("comments", []),
            }
            for k, info in entries.items()
        }
    save_json(os.path.join(out_dir, "_source_snapshot.json"), snapshot)


def main() -> int:
    ap = argparse.ArgumentParser(description="Merge INARI Chinese translation shards and run strict QA validation.")
    ap.add_argument("--template", default=DEFAULT_TEMPLATE, help="Path to _source_snapshot.json or translation template")
    ap.add_argument("--glossary", default=DEFAULT_GLOSSARY, help="Path to glossary_locked.json")
    ap.add_argument("--shards-dir", default=DEFAULT_SHARDS_DIR, help="Directory containing split translation shard JSON files")
    ap.add_argument("--shard", action="append", help="Explicit shard JSON file(s) to merge (repeatable)")
    ap.add_argument("--input-dir", help="Validate an already-merged per-table translations directory instead of shards")
    ap.add_argument("--dry-run-template", action="store_true", help="Dry-run test using source text from translation_template.json")
    ap.add_argument("--out-dir", default=DEFAULT_OUT_DIR, help="Output directory for merged per-table JSONs & _source_snapshot.json")
    ap.add_argument("--report-dir", default=DEFAULT_REPORT_DIR, help="Output directory for qa_report.json & qa_report.md")
    ap.add_argument("--game-dir", default="", help="Optional game root directory to record current catalog.hash in _source_snapshot.json")
    ap.add_argument("--no-write-tables", action="store_true", help="Only run QA validation without writing output JSONs")
    args = ap.parse_args()

    template = load_json(args.template)
    glossary = load_json(args.glossary)

    if args.dry_run_template:
        merged = build_dry_run_from_template(template)
        merge_errors: List[str] = []
    elif args.input_dir:
        merged, merge_errors = load_per_table_dir(args.input_dir)
    else:
        shard_paths = args.shard if args.shard else [os.path.join(args.shards_dir, fn) for fn in DEFAULT_SHARD_FILES]
        merged, merge_errors = merge_shards(shard_paths)

    report = validate_translations(merged, template, glossary, merge_errors)

    os.makedirs(args.report_dir, exist_ok=True)
    qa_json_path = os.path.join(args.report_dir, "qa_report.json")
    qa_md_path = os.path.join(args.report_dir, "qa_report.md")
    save_json(qa_json_path, report)
    write_qa_markdown(report, qa_md_path)

    if not args.no_write_tables and not args.input_dir:
        catalog_hash = ""
        if args.game_dir:
            hp = os.path.join(args.game_dir, "Inari_Data", "StreamingAssets", "aa", "catalog.hash")
            if os.path.isfile(hp):
                with open(hp, "r", encoding="utf-8", errors="replace") as f:
                    catalog_hash = f.read().strip()
        write_merged_outputs(merged, template, args.out_dir, catalog_hash=catalog_hash)
        print(f"Wrote merged tables + _source_snapshot.json -> {args.out_dir}")

    print(f"QA Result: {'PASS' if report['passed'] else 'FAIL'} | Keys: {report['total_actual_keys']}/{report['total_expected_keys']} | Errors: {report['error_count']} | Warnings: {report['warning_count']}")
    if report["error_breakdown"]:
        print(f"  Error breakdown: {report['error_breakdown']}")
    if report["warning_breakdown"]:
        print(f"  Warning breakdown: {report['warning_breakdown']}")
    print(f"QA Reports -> {qa_md_path}")
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
