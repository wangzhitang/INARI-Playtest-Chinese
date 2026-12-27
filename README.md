最新版本下载请前往右侧 [Releases](https://github.com/wangzhitang/INARI-Playtest-Chinese/releases)

## 《INARI: The Seven Daughters (Playtest)》非官方简体中文汉化补丁 v1.0.0

### 核心特点
- **977 / 977 全量汉化**：覆盖 UI、主线剧情、NPC 对话、收集品文献、教程弹窗与 CRT 战报，以韩文原稿对照英文逐条精校，并修正测试版原英文中的多处未译韩文、空缺、截断及按键提示错误。
- **原生内置中文字体 + 水墨特效**：不夹带第三方字体，通过 `Unity.Localization` 调用游戏内置的 `NotoSerifSC`（完整保留原生水墨笔触动画 `InkStroke`）、`LXGWWenKaiGB`（霞鹜文楷）与 `RealTypeWriter`，100% 字形覆盖零缺字，并修复 CRT 战报中文断行溢出。
- **零原文件改动 · 免 BepInEx**：仅通过开源 `UnityDoorstop v4.6.0 (x64)` 外挂加载，不修改 `Inari_Data/` 内任何文件；首次启动自动切为简体中文，原版韩/英完整保留可随时切换。
- **易修改 · 易跟进更新**：译文为外置 UTF-8 JSON，支持游戏内按 **`F5` 实时热重载** 与 `overrides.json` 自定义覆盖，并附带纯 Python 增量同步工具方便跟进后续 Playtest 更新。

### 安装与卸载（无需安装 Python）
1. 下载下方附件 **`INARI_Playtest_Chinese_v1.0.0.zip`**，直接解压到游戏根目录（与 `Inari.exe` 同级），启动游戏即可自动生效。
2. **Steam Deck / Linux (Proton)** 用户请在 Steam 启动选项添加：`WINEDLLOVERRIDES="winhttp=n,b" %command%`
3. **卸载**：关闭游戏后运行 `InariChineseMod\卸载汉化.bat`（或删除根目录 `winhttp.dll` 与 `doorstop_config.ini`）即 100% 恢复原版。

### SHA-256 校验值
```text
03b8b92e5628c62b450a5ab1d8036f0cc21282d67414ae9b1a699c0d71f4f12e  INARI_Playtest_Chinese_v1.0.0.zip
0f39399eba05dea9419781187ae2a6b0555afcdf1859f1319b6213be7729013b  winhttp.dll (UnityDoorstop v4.6.0 x64)
02d118d047408814b3360bee4bfdf030ae765f8e6de2ff83d4cde07df31e8eb6  InariChineseMod/InariChineseMod.dll
```

### 制作与免责声明 / Disclosure
- 本补丁的程序逆向适配、韩英双语精翻与多轮术语/口吻校对均由 **AI 辅助完成**，并已通过作者实机游玩验证。区别于简单机翻，制作前先整理了世界观与韩语敬语术语表并逐条交叉精校，欢迎各位通过 Issues / PR 反馈润色建议。
- 本项目为非商业民间社区汉化，不包含/不分发任何游戏本体资产与字体；待官方正式推出简体中文后将让位于官方版本。
- *Note: This non-commercial community fan localization (code, glossary-guided KR/EN translation, and multi-pass proofreading) was created with AI assistance and verified in-game. Zero game assets or fonts are redistributed.*
