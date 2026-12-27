#!/usr/bin/env python3
"""
INARI: The Seven Daughters (Playtest) - Simplified Chinese Mod Installer / Repair / Uninstaller.
Pure Python 3 standard library; zero third-party dependencies.

Manages the UnityDoorstop v4.6.0 x64 bootstrapper (winhttp.dll + doorstop_config.ini)
in the game root without modifying any file inside Inari_Data/.
"""

import argparse
import hashlib
import json
import os
import shutil
import sys
from pathlib import Path

EXPECTED_TABLE_FILES = (
    "UITable.json",
    "DialogueTable.json",
    "BarkTable.json",
    "ItemTable.json",
    "TutorialTable.json",
    "ReportTable.json",
)

DEFAULT_CONFIG = {
    "enabled": True,
    "autoSelectChineseOnFirstRun": True,
    "firstRunApplied": False,
    "enableHotReloadF5": True,
    "wrapReportCjkCharsPerLine": 24,
    "enableOsFontFallback": True,
    "logMissingKeys": True,
    "localeCode": "zh-CN",
    "localeDisplayName": "Chinese (Simplified) (zh-CN)",
}


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest()


def find_doorstop_sources(mod_dir: Path, source_dir: Path | None) -> tuple[Path | None, Path | None, Path | None]:
    """Locate winhttp.dll, doorstop_config.ini, and LICENSE from either source_dir or mod_dir/tools/doorstop."""
    candidates_dll = []
    candidates_ini = []
    candidates_lic = []

    if source_dir is not None:
        candidates_dll.extend([
            source_dir / "doorstop" / "extracted" / "x64" / "winhttp.dll",
            source_dir / "doorstop" / "winhttp.dll",
            source_dir / "winhttp.dll",
        ])
        candidates_ini.extend([
            source_dir / "doorstop_config.ini",
            source_dir / "doorstop" / "doorstop_config.ini",
        ])
        candidates_lic.extend([
            source_dir / "doorstop" / "extracted" / "LICENSE",
            source_dir / "doorstop" / "LICENSE",
            source_dir / "LICENSE",
        ])

    candidates_dll.append(mod_dir / "tools" / "doorstop" / "winhttp.dll")
    candidates_ini.append(mod_dir / "tools" / "doorstop" / "doorstop_config.ini")
    candidates_lic.append(mod_dir / "tools" / "doorstop" / "LICENSE")

    dll = next((p for p in candidates_dll if p.is_file()), None)
    ini = next((p for p in candidates_ini if p.is_file()), None)
    lic = next((p for p in candidates_lic if p.is_file()), None)
    return dll, ini, lic


def copy_if_different(src: Path, dst: Path) -> bool:
    dst.parent.mkdir(parents=True, exist_ok=True)
    if dst.is_file() and sha256_file(src) == sha256_file(dst):
        return False
    shutil.copy2(src, dst)
    return True


def check_status(game_dir: Path, mod_dir: Path, source_dir: Path | None = None) -> dict:
    winhttp_dst = game_dir / "winhttp.dll"
    ini_dst = game_dir / "doorstop_config.ini"
    mod_dll = mod_dir / "InariChineseMod.dll"
    config_path = mod_dir / "config.json"
    trans_dir = mod_dir / "translations"
    src_dll, src_ini, _ = find_doorstop_sources(mod_dir, source_dir)

    winhttp_match = (
        winhttp_dst.is_file()
        and src_dll is not None
        and sha256_file(winhttp_dst) == sha256_file(src_dll)
    )
    ini_ok = False
    if ini_dst.is_file():
        ini_text = ini_dst.read_text(encoding="utf-8", errors="ignore")
        ini_ok = (
            "enabled=true" in ini_text.lower()
            and "target_assembly=inarichinesemod\\inarichinesemod.dll" in ini_text.lower()
        )

    present_tables = []
    missing_tables = []
    for name in EXPECTED_TABLE_FILES:
        if (trans_dir / name).is_file():
            present_tables.append(name)
        else:
            missing_tables.append(name)

    return {
        "game_dir": str(game_dir),
        "mod_dir": str(mod_dir),
        "game_exe_found": (game_dir / "Inari.exe").is_file(),
        "winhttp_present": winhttp_dst.is_file(),
        "winhttp_verified": winhttp_match if src_dll is not None else winhttp_dst.is_file(),
        "doorstop_config_present": ini_dst.is_file(),
        "doorstop_config_valid": ini_ok,
        "mod_dll_present": mod_dll.is_file(),
        "config_json_present": config_path.is_file(),
        "translations_present": len(present_tables),
        "translations_expected": len(EXPECTED_TABLE_FILES),
        "missing_tables": missing_tables,
        "mod_log_present": (mod_dir / "mod.log").is_file(),
        "healthy": (
            winhttp_dst.is_file()
            and (winhttp_match if src_dll is not None else True)
            and ini_ok
            and mod_dll.is_file()
            and config_path.is_file()
        ),
    }


def cmd_install_or_repair(game_dir: Path, mod_dir: Path, source_dir: Path | None, quiet: bool) -> int:
    if not game_dir.is_dir():
        print(f"[错误] 游戏目录不存在: {game_dir}", file=sys.stderr)
        return 1

    src_dll, src_ini, src_lic = find_doorstop_sources(mod_dir, source_dir)
    if src_dll is None or src_ini is None:
        print(
            "[错误] 未找到 UnityDoorstop 引导文件 (winhttp.dll / doorstop_config.ini)。"
            f" 请检查 {mod_dir / 'tools' / 'doorstop'} 或指定 --source-dir。",
            file=sys.stderr,
        )
        return 1

    mod_dir.mkdir(parents=True, exist_ok=True)
    backup_dir = mod_dir / "tools" / "doorstop"
    backup_dir.mkdir(parents=True, exist_ok=True)

    actions = []

    # Keep self-contained backup inside InariChineseMod/tools/doorstop/
    if src_dll.resolve() != (backup_dir / "winhttp.dll").resolve():
        if copy_if_different(src_dll, backup_dir / "winhttp.dll"):
            actions.append("同步备份 tools/doorstop/winhttp.dll")
    if src_ini.resolve() != (backup_dir / "doorstop_config.ini").resolve():
        if copy_if_different(src_ini, backup_dir / "doorstop_config.ini"):
            actions.append("同步备份 tools/doorstop/doorstop_config.ini")
    if src_lic is not None and src_lic.resolve() != (backup_dir / "LICENSE").resolve():
        copy_if_different(src_lic, backup_dir / "LICENSE")

    # Optional: copy InariChineseMod.dll from source_dir if provided
    if source_dir is not None and (source_dir / "InariChineseMod.dll").is_file():
        src_mod = source_dir / "InariChineseMod.dll"
        dst_mod = mod_dir / "InariChineseMod.dll"
        if src_mod.resolve() != dst_mod.resolve():
            if copy_if_different(src_mod, dst_mod):
                actions.append("更新 InariChineseMod\\InariChineseMod.dll")

    # Install / repair Doorstop files in game root (zero files modified inside Inari_Data/)
    if copy_if_different(src_dll, game_dir / "winhttp.dll"):
        actions.append("安装/修复根目录 winhttp.dll (UnityDoorstop v4.6.0 x64)")
    if copy_if_different(src_ini, game_dir / "doorstop_config.ini"):
        actions.append("安装/修复根目录 doorstop_config.ini")

    # Create default config.json only if absent (never overwrite user preferences!)
    cfg_path = mod_dir / "config.json"
    if not cfg_path.is_file():
        cfg_src = (source_dir / "config.json") if (source_dir is not None and (source_dir / "config.json").is_file()) else None
        if cfg_src is not None:
            shutil.copy2(cfg_src, cfg_path)
        else:
            cfg_path.write_text(json.dumps(DEFAULT_CONFIG, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        actions.append("生成默认 InariChineseMod\\config.json")

    st = check_status(game_dir, mod_dir, source_dir)
    if not quiet:
        if actions:
            for act in actions:
                print(f"[修复/安装] {act}")
        else:
            print("[引导检查] UnityDoorstop 引导器 (winhttp.dll + doorstop_config.ini) 状态完好，无需修复。")

        if not st["mod_dll_present"]:
            print(f"[警告] 未找到 {mod_dir / 'InariChineseMod.dll'}，请确认核心 DLL 已放置到位。")
        if st["missing_tables"]:
            print(f"[提示] translations 目录缺少译文表: {', '.join(st['missing_tables'])}")

    if not st["winhttp_present"] or not st["doorstop_config_valid"]:
        print("[错误] 引导器校验未通过，请检查目录写入权限。", file=sys.stderr)
        return 2
    return 0


def cmd_uninstall(game_dir: Path, mod_dir: Path, purge: bool) -> int:
    removed = []
    for fname in ("winhttp.dll", "doorstop_config.ini"):
        p = game_dir / fname
        if p.is_file():
            p.unlink()
            removed.append(fname)

    if removed:
        print(f"[卸载] 已移除游戏根目录引导文件: {', '.join(removed)}")
    else:
        print("[卸载] 游戏根目录未发现汉化引导文件（可能已处于原版状态）。")

    if purge and mod_dir.is_dir():
        shutil.rmtree(mod_dir)
        print(f"[卸载] 已彻底删除汉化目录: {mod_dir}")
    else:
        print(f"[提示] 游戏已恢复 100% 原版状态（Inari_Data 未曾修改）。")
        print(f"[提示] 译文与配置仍保留在 {mod_dir} 中；如需重新启用请运行“安装或修复汉化.bat”，")
        print(f"       如需彻底清除可直接手动删除 InariChineseMod 文件夹。")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(
        description="INARI Playtest 简体中文汉化引导器安装 / 修复 / 状态 / 卸载工具"
    )
    parser.add_argument(
        "action",
        choices=("install", "repair", "status", "uninstall"),
        help="执行的操作：install / repair / status / uninstall",
    )
    parser.add_argument("--game-dir", required=True, help="游戏根目录（包含 Inari.exe）")
    parser.add_argument("--mod-dir", default=None, help="汉化目录（默认 <game-dir>\\InariChineseMod）")
    parser.add_argument("--source-dir", default=None, help="可选：构建产物源目录（用于初次打包安装）")
    parser.add_argument("--quiet", action="store_true", help="静默模式（仅在修复或出错时输出）")
    parser.add_argument("--purge", action="store_true", help="仅 uninstall 生效：同时删除整个 InariChineseMod 目录")
    parser.add_argument("--json", action="store_true", help="仅 status 生效：以 JSON 输出状态")

    args = parser.parse_args()
    game_dir = Path(args.game_dir).resolve()
    mod_dir = Path(args.mod_dir).resolve() if args.mod_dir else (game_dir / "InariChineseMod")
    source_dir = Path(args.source_dir).resolve() if args.source_dir else None

    if args.action in ("install", "repair"):
        return cmd_install_or_repair(game_dir, mod_dir, source_dir, args.quiet)

    if args.action == "uninstall":
        return cmd_uninstall(game_dir, mod_dir, args.purge)

    if args.action == "status":
        st = check_status(game_dir, mod_dir, source_dir)
        if args.json:
            print(json.dumps(st, ensure_ascii=False, indent=2))
        else:
            print("========== INARI 简中汉化状态检查 ==========")
            print(f"游戏目录:       {st['game_dir']} ({'发现 Inari.exe' if st['game_exe_found'] else '未发现 Inari.exe'})")
            print(f"Doorstop DLL:   {'正常' if st['winhttp_verified'] else ('存在但未校验' if st['winhttp_present'] else '缺失')}")
            print(f"Doorstop 配置:  {'正常' if st['doorstop_config_valid'] else ('存在但配置异常' if st['doorstop_config_present'] else '缺失')}")
            print(f"核心 Mod DLL:   {'正常' if st['mod_dll_present'] else '缺失'}")
            print(f"用户配置文件:   {'存在' if st['config_json_present'] else '缺失'}")
            print(f"外置译文文件:   {st['translations_present']} / {st['translations_expected']}")
            print(f"运行日志:       {'存在 (mod.log)' if st['mod_log_present'] else '尚未生成（首次启动游戏后生成）'}")
            print(f"总体状态:       {'正常 (READY)' if st['healthy'] else '需要修复 (请运行 安装或修复汉化.bat)'}")
        return 0 if st["healthy"] else 1

    return 0


if __name__ == "__main__":
    sys.exit(main())
