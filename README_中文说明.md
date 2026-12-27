# 《INARI: The Seven Daughters (Playtest)》简体中文汉化补丁说明

本汉化采用**无损外置 JSON + Unity.Localization 官方 `ITableProvider` 运行时挂载**方案，直接复用游戏内置的官方中文字体（`NotoSerifSC-Regular SDF` 含原版水墨笔触动画、`霞鹜文楷 LXGWWenKaiGB-Regular SDF` 手写笔记体、`RealTypeWriter SDF` 电报打字机体），零 `□□□` 缺字，支持随时修改文本与 Steam 更新后一键同步。

---

## 一、安装与卸载

- **快速安装（无需 Python）**：
  1. 在 Steam 游戏库右键 **`INARI Playtest`** → **管理** → **浏览本地文件**（通常位于 `Steam\steamapps\common\INARI Playtest\`）。
  2. 将压缩包内的全部文件直接解压到游戏根目录，确保 `winhttp.dll`、`doorstop_config.ini` 与 `InariChineseMod` 文件夹与 `Inari.exe` 位于同一级目录。
  3. 直接通过 Steam 启动游戏，首次启动将自动启用简体中文。
- **修复引导（无需 Python）**：本汉化通过游戏根目录的开源引导器 **UnityDoorstop v4.6.0 x64**（`winhttp.dll` + `doorstop_config.ini`）加载 `InariChineseMod\InariChineseMod.dll`，**不修改 `Inari_Data\` 内任何原版文件**，Steam 推送更新后通常无需重新安装。如因验证文件完整性导致根目录引导缺失，双击 **`InariChineseMod\安装或修复汉化.bat`** 即可一键修复（不依赖 Python）。
- **一键卸载（无需 Python）**：关闭游戏后双击 **`InariChineseMod\卸载汉化.bat`**（或手动删除游戏根目录的 `winhttp.dll` 与 `doorstop_config.ini`），即刻 **100% 恢复原版**。`InariChineseMod\` 内的译文与个人 `overrides.json` 默认保留方便随时恢复；如需彻底清除，直接删除 `InariChineseMod\` 文件夹即可。

### 目录结构一览
- `InariChineseMod\InariChineseMod.dll` / `config.json`：汉化运行时核心与开关配置（可设置是否启用、`F5` 热重载、电报自动换行字数等）。
- `InariChineseMod\SHA256SUMS.txt`：关键二进制文件（`winhttp.dll`、`InariChineseMod.dll`）与全部 6 张译文 JSON 的 SHA-256 校验值清单，方便安全核验。
- `InariChineseMod\translations\`：全部 6 张外置简中文本表、`overrides.json`（个人自定义覆盖）与 `_source_snapshot.json`（更新比对基准）。
- `InariChineseMod\tools\`：可选的更新同步与校验工具（`sync_update.py`、`merge_and_validate.py`、`unity_bundle_lite.py`、`mod_installer.py`，仅同步后续游戏更新时需要 Python 3）及自包含 `doorstop\` 备份（`winhttp.dll`、`doorstop_config.ini`、`LICENSE`）。
- `InariChineseMod\src\`：完整 C# 源码（`InariChineseMod.cs`）与一键重编译脚本（`build.ps1`，使用 Windows 自带 `csc.exe` 即可自行编译验证）。
- `InariChineseMod\reference\`：最终锁定术语表与人设语气规范（`glossary_locked.md` / `glossary_locked.json`）及全量质检报告（`qa_report.md`）。

---

## 二、切换语言

1. 启动游戏，首次加载汉化时将自动启用 **简体中文 (`zh-CN`)**。
2. 如需切换回韩文或英文，可在主菜单点击 **`语言 - 简体中文`** 按钮在 **韩文 / 英文 / 简体中文** 之间自由循环切换，原版语言完全保留。

---

## 三、自定义修改译文与 `F5` 实时热重载

所有译文均以纯文本 UTF-8 JSON 存放在 `InariChineseMod\translations\` 目录中，结构为最简洁的 `{"词条键名": "简体中文译文"}`：

| 文件名 | 内容说明 |
|---|---|
| `UITable.json` | 菜单、设置、提示弹窗、区域名称、首领名牌 |
| `DialogueTable.json` | 主线剧情对话、过场字幕、对话选项 |
| `BarkTable.json` | 场景 NPC 闲聊与战斗短台词 |
| `ItemTable.json` | 收集品、研究日志、书信、文献 |
| `TutorialTable.json` | 新手教程弹窗与按键操作提示 |
| `ReportTable.json` | 加载界面电报战况简报 |
| `overrides.json` | **个人自定义覆盖表**（优先级最高，后续更新汉化包时不会被覆盖！） |

### 实时热重载步骤
1. 用记事本、VS Code 或任意编辑器修改 `translations\*.json` 或 `translations\overrides.json`（务必保存为 **UTF-8** 编码）。
2. 切回游戏窗口按下 **`F5`** 键，汉化将立即重新加载并刷新当前界面文字，无需重启游戏。

> **编辑注意**：请勿破坏原文中的富文本与动画标签（如 `<color=...>`, `<waitfor=...>`, `<shake>`, `<size=...>`, `{impact ...}...{/impact}`）以及按键图标占位符（如 `{Key:Throw}`, `{0}`）。

---

## 四、Steam Playtest 更新后一键同步维护

当 Steam 推送新版本更新时，**绝对不会丢失已翻译内容**；游戏新增的词条在未翻译前会自动安全回退到官方英文/韩文，绝不崩溃。

同步增量文本只需 3 步：
1. 双击运行 **`InariChineseMod\同步游戏更新.bat`**
   - 自动扫描游戏更新后的 `.bundle` 文本包，与基准快照 `_source_snapshot.json` 对比。
   - **绝不覆盖**现有中文译文。
   - 在 `update_reports\` 中生成：
     - `diff_report.md`：中文更新摘要（列出新增、原文改动、缺译、已移除条目数）。
     - `pending_translation.json`：仅包含**新增**与**原文有变动**的条目（附新旧韩/英原文对照）。
2. 编辑 `update_reports\pending_translation.json`，填入新增/改动条目的 `"zh_CN"` 译文（若原文变动但旧译文无需修改，将 `"keep_existing"` 改为 `true`）。
3. 双击运行 **`InariChineseMod\合并新增翻译.bat`**
   - 自动先备份当前 `translations\*.json` 至 `update_reports\backup_时间戳\`。
   - 合并译文并自动校验标签、占位符和 JSON 语法。
   - 自动刷新基准快照 `_source_snapshot.json`。

---

## 五、日志与故障排查

- **`InariChineseMod\mod.log`**：查看汉化启动、字体绑定、`F5` 热重载及错误日志。
- **`InariChineseMod\missing_keys.log`**：游戏游玩过程中如遇到尚未翻译的新词条键名，会自动记录于此，便于补译。
- 若编辑 JSON 后热重载失败，请检查 JSON 是否漏了引号或末尾多了逗号，查看 `mod.log` 可定位具体文件名与行号。
