// InariChineseMod.cs
// Lightweight managed runtime Simplified Chinese localization mod for
// INARI: The Seven Daughters (Playtest) (Unity 6000.3.9f1, Mono, .NET Standard 2.1).
//
// Bootstrapped via UnityDoorstop v4.6.0 (winhttp.dll -> Doorstop.Entrypoint.Start()).
// Compiled strictly with C# 5 syntax for zero-dependency Windows csc.exe compatibility.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.InputSystem;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;

namespace Doorstop
{
    /// <summary>
    /// UnityDoorstop v4.x entrypoint.
    /// Runs during mono_jit_init_version BEFORE Unity native icalls are ready.
    /// Must touch ONLY pure .NET BCL APIs here; defer all Unity calls until SceneManager.sceneLoaded.
    /// </summary>
    public static class Entrypoint
    {
        private static int _started;
        private static int _sceneHooked;

        public static void Start()
        {
            if (System.Threading.Interlocked.Exchange(ref _started, 1) != 0)
            {
                return;
            }

            try
            {
                string dllPath = typeof(Entrypoint).Assembly.Location;
                string modDir = !string.IsNullOrEmpty(dllPath) ? Path.GetDirectoryName(dllPath) : null;
                if (string.IsNullOrEmpty(modDir))
                {
                    modDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "InariChineseMod");
                }
                string gameRoot = Path.GetDirectoryName(modDir);
                if (string.IsNullOrEmpty(gameRoot))
                {
                    gameRoot = AppDomain.CurrentDomain.BaseDirectory;
                }

                InariChineseMod.ModPaths.Initialize(gameRoot, modDir);
                InariChineseMod.ModLogger.Initialize(Path.Combine(modDir, "mod.log"), Path.Combine(modDir, "missing_keys.log"));
                InariChineseMod.ModLogger.Info("========================================================");
                InariChineseMod.ModLogger.Info("InariChineseMod v" + InariChineseMod.ModConstants.Version + " bootstrap started via Doorstop");
                InariChineseMod.ModLogger.Info("GameRoot: " + gameRoot);
                InariChineseMod.ModLogger.Info("ModDir:   " + modDir);
                InariChineseMod.ModLogger.Info("CLR:      " + Environment.Version.ToString());

                // Early check: if user disabled mod in config.json, skip hooking cleanly.
                InariChineseMod.ModConfig earlyCfg = InariChineseMod.ModConfig.LoadOrCreate(InariChineseMod.ModPaths.ConfigPath);
                if (!earlyCfg.enabled)
                {
                    InariChineseMod.ModLogger.Info("Mod disabled via config.json (enabled=false). Standing down.");
                    return;
                }

                AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;

                // In case UnityEngine.CoreModule is already loaded in the AppDomain.
                Assembly[] loaded = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < loaded.Length; i++)
                {
                    TryAttachOnAssembly(loaded[i]);
                }
            }
            catch (Exception ex)
            {
                try
                {
                    InariChineseMod.ModLogger.Error("Fatal error in Doorstop.Entrypoint.Start", ex);
                }
                catch
                {
                    // Never crash game boot from Doorstop entrypoint.
                }
            }
        }

        private static void OnAssemblyLoad(object sender, AssemblyLoadEventArgs args)
        {
            if (args != null && args.LoadedAssembly != null)
            {
                TryAttachOnAssembly(args.LoadedAssembly);
            }
        }

        private static void TryAttachOnAssembly(Assembly asm)
        {
            if (asm == null)
            {
                return;
            }
            try
            {
                string asmName = asm.GetName().Name;
                if (string.Equals(asmName, "UnityEngine.CoreModule", StringComparison.Ordinal))
                {
                    if (System.Threading.Interlocked.Exchange(ref _sceneHooked, 1) == 0)
                    {
                        AppDomain.CurrentDomain.AssemblyLoad -= OnAssemblyLoad;
                        AttachSceneHook();
                    }
                }
            }
            catch (Exception ex)
            {
                InariChineseMod.ModLogger.Error("Error inspecting loaded assembly", ex);
            }
        }

        // NoInlining guarantees JIT will not resolve UnityEngine.SceneManagement types
        // until UnityEngine.CoreModule has actually been loaded into Mono.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AttachSceneHook()
        {
            InariChineseMod.UnityBootstrapBridge.HookSceneLoaded();
        }
    }
}

namespace InariChineseMod
{
    internal static class ModConstants
    {
        public const string Version = "1.0.0";
        public const string DefaultLocaleCode = "zh-CN";
        public const string DefaultLocaleName = "Chinese (Simplified) (zh-CN)";
        public const string FontTableName = "FontTable";
        public const string ReportTableName = "ReportTable";

        public const string NotoSerifScName = "NotoSerifSC-Regular SDF";
        public const string NotoSerifScFallbackName = "NotoSerifSC-Regular SDF_Fallback";
        public const string LxgwWenKaiGbName = "LXGWWenKaiGB-Regular SDF";
        public const string RealTypeWriterName = "RealTypeWriter SDF";

        public const string LxgwWenKaiGbAddress = "LXGWWenKaiGB-Regular SDF";
        public const string RealTypeWriterAddress = "RealTypeWriter SDF";
        public const string SharedFontBundleRelPath = "Inari_Data\\StreamingAssets\\aa\\StandaloneWindows64\\localization-assets-shared_assets_all.bundle";
    }

    internal static class ModPaths
    {
        public static string GameRoot { get; private set; }
        public static string ModDir { get; private set; }
        public static string TranslationsDir { get; private set; }
        public static string ConfigPath { get; private set; }
        public static string OverridesPath { get; private set; }
        public static string LogPath { get; private set; }
        public static string MissingKeysLogPath { get; private set; }

        public static void Initialize(string gameRoot, string modDir)
        {
            GameRoot = gameRoot;
            ModDir = modDir;
            TranslationsDir = Path.Combine(modDir, "translations");
            ConfigPath = Path.Combine(modDir, "config.json");
            OverridesPath = Path.Combine(TranslationsDir, "overrides.json");
            LogPath = Path.Combine(modDir, "mod.log");
            MissingKeysLogPath = Path.Combine(modDir, "missing_keys.log");
        }
    }

    internal static class ModLogger
    {
        private static readonly object _logLock = new object();
        private static readonly HashSet<string> _loggedMissing = new HashSet<string>(StringComparer.Ordinal);
        private static string _logPath;
        private static string _missingPath;
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static void Initialize(string logPath, string missingPath)
        {
            _logPath = logPath;
            _missingPath = missingPath;
            lock (_logLock)
            {
                try
                {
                    string dir = Path.GetDirectoryName(_logPath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }
                    File.WriteAllText(_logPath, string.Empty, Utf8NoBom);
                }
                catch
                {
                    // Ignore file lock issues during initialization.
                }
            }
        }

        public static void Info(string message)
        {
            WriteLine("INFO", message);
        }

        public static void Warn(string message)
        {
            WriteLine("WARN", message);
        }

        public static void Error(string message, Exception ex)
        {
            if (ex != null)
            {
                WriteLine("ERROR", message + " | " + ex.GetType().Name + ": " + ex.Message + Environment.NewLine + ex.StackTrace);
            }
            else
            {
                WriteLine("ERROR", message);
            }
        }

        public static void ResetMissingKeysLog()
        {
            lock (_logLock)
            {
                _loggedMissing.Clear();
                if (!string.IsNullOrEmpty(_missingPath) && File.Exists(_missingPath))
                {
                    try
                    {
                        File.WriteAllText(_missingPath, string.Empty, Utf8NoBom);
                    }
                    catch
                    {
                    }
                }
            }
        }

        public static void LogMissingKey(string tableName, string key, string fallbackPreview)
        {
            if (string.IsNullOrEmpty(_missingPath) || string.IsNullOrEmpty(key))
            {
                return;
            }

            string id = tableName + "::" + key;
            lock (_logLock)
            {
                if (_loggedMissing.Contains(id))
                {
                    return;
                }
                _loggedMissing.Add(id);

                try
                {
                    string preview = fallbackPreview ?? string.Empty;
                    preview = preview.Replace("\r", " ").Replace("\n", "\\n");
                    if (preview.Length > 80)
                    {
                        preview = preview.Substring(0, 80) + "...";
                    }
                    string line = string.Format("[{0}] [{1}] {2}  (fallback: {3}){4}",
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                        tableName,
                        key,
                        preview,
                        Environment.NewLine);
                    File.AppendAllText(_missingPath, line, Utf8NoBom);
                }
                catch
                {
                }
            }
        }

        private static void WriteLine(string level, string message)
        {
            if (string.IsNullOrEmpty(_logPath))
            {
                return;
            }
            lock (_logLock)
            {
                try
                {
                    string line = string.Format("[{0}] [{1}] {2}{3}",
                        DateTime.Now.ToString("HH:mm:ss.fff"),
                        level,
                        message ?? string.Empty,
                        Environment.NewLine);
                    File.AppendAllText(_logPath, line, Utf8NoBom);
                }
                catch
                {
                }
            }
        }
    }

    internal sealed class ModConfig
    {
        public bool enabled = true;
        public bool autoSelectChineseOnFirstRun = true;
        public bool firstRunApplied = false;
        public bool enableHotReloadF5 = true;
        public int wrapReportCjkCharsPerLine = 24;
        public bool enableOsFontFallback = true;
        public bool logMissingKeys = true;
        public string localeCode = ModConstants.DefaultLocaleCode;
        public string localeDisplayName = ModConstants.DefaultLocaleName;

        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static ModConfig LoadOrCreate(string path)
        {
            ModConfig cfg = new ModConfig();
            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    ModConfig loaded = JsonConvert.DeserializeObject<ModConfig>(json);
                    if (loaded != null)
                    {
                        cfg = loaded;
                    }
                }
                else
                {
                    cfg.Save(path);
                }
            }
            catch (Exception ex)
            {
                ModLogger.Error("Failed to read config.json; using defaults", ex);
            }

            cfg.Sanitize();
            return cfg;
        }

        public void Sanitize()
        {
            if (string.IsNullOrEmpty(localeCode))
            {
                localeCode = ModConstants.DefaultLocaleCode;
            }
            if (string.IsNullOrEmpty(localeDisplayName))
            {
                localeDisplayName = ModConstants.DefaultLocaleName;
            }
            if (wrapReportCjkCharsPerLine < 0)
            {
                wrapReportCjkCharsPerLine = 0;
            }
            else if (wrapReportCjkCharsPerLine > 0 && wrapReportCjkCharsPerLine < 12)
            {
                wrapReportCjkCharsPerLine = 12;
            }
            else if (wrapReportCjkCharsPerLine > 48)
            {
                wrapReportCjkCharsPerLine = 48;
            }
        }

        public void Save(string path)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                string json = JsonConvert.SerializeObject(this, Formatting.Indented);
                File.WriteAllText(path, json + Environment.NewLine, Utf8NoBom);
            }
            catch (Exception ex)
            {
                ModLogger.Error("Failed to save config.json", ex);
            }
        }
    }

    internal static class UnityBootstrapBridge
    {
        private static InariChineseModController _controller;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void HookSceneLoaded()
        {
            // Verified against UnityEngine.CoreModule IL: SceneManager.sceneLoaded is a
            // pure managed C# static event with zero native icalls.
            SceneManager.sceneLoaded += OnSceneLoaded;
            ModLogger.Info("Subscribed to UnityEngine.SceneManagement.SceneManager.sceneLoaded");
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            try
            {
                if (_controller == null)
                {
                    GameObject go = new GameObject("[InariChineseMod]");
                    go.hideFlags = HideFlags.HideAndDontSave;
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    _controller = go.AddComponent<InariChineseModController>();
                    ModLogger.Info(string.Format("Spawned persistent controller on first scene '{0}' (mode={1})", scene.name, mode));
                }

                if (_controller != null)
                {
                    _controller.OnAnySceneLoaded(scene, mode);
                }
            }
            catch (Exception ex)
            {
                ModLogger.Error("Error in OnSceneLoaded", ex);
            }
        }
    }

    /// <summary>
    /// Loads and caches external UTF-8 JSON translation files from InariChineseMod\translations\
    /// plus optional overrides.json (supporting both flat key-value and table-grouped schemas).
    /// </summary>
    internal sealed class TranslationStore
    {
        private readonly Dictionary<string, Dictionary<string, string>> _tables =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<string, Dictionary<string, string>> _tableOverrides =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<string, string> _globalOverrides =
            new Dictionary<string, string>(StringComparer.Ordinal);

        public int TableCount { get; private set; }
        public int TotalEntryCount { get; private set; }
        public int OverrideCount { get; private set; }

        public bool ReloadAll(string translationsDir, string overridesPath, out int errorCount)
        {
            errorCount = 0;
            if (string.IsNullOrEmpty(translationsDir) || !Directory.Exists(translationsDir))
            {
                ModLogger.Warn("Translations directory does not exist: " + (translationsDir ?? "<null>"));
                return false;
            }

            Dictionary<string, Dictionary<string, string>> newTables =
                new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

            string[] files = Directory.GetFiles(translationsDir, "*.json", SearchOption.TopDirectoryOnly);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);

            int loadedEntries = 0;
            for (int i = 0; i < files.Length; i++)
            {
                string filePath = files[i];
                string fileName = Path.GetFileName(filePath);
                if (string.IsNullOrEmpty(fileName))
                {
                    continue;
                }
                if (string.Equals(fileName, "overrides.json", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (fileName.StartsWith("_", StringComparison.Ordinal))
                {
                    continue;
                }

                string tableName = Path.GetFileNameWithoutExtension(fileName);
                try
                {
                    string raw = File.ReadAllText(filePath, Encoding.UTF8);
                    Dictionary<string, string> dict = ParseFlatStringDictionary(raw);
                    newTables[tableName] = dict;
                    loadedEntries += dict.Count;
                }
                catch (Exception ex)
                {
                    errorCount++;
                    ModLogger.Error("Failed to parse translation JSON: " + filePath + " (keeping previous table if any)", ex);
                    Dictionary<string, string> existing;
                    if (_tables.TryGetValue(tableName, out existing))
                    {
                        newTables[tableName] = existing;
                        loadedEntries += existing.Count;
                    }
                }
            }

            _tables.Clear();
            foreach (KeyValuePair<string, Dictionary<string, string>> kv in newTables)
            {
                _tables[kv.Key] = kv.Value;
            }

            // Load overrides.json (optional)
            int overrideTotal = 0;
            if (!string.IsNullOrEmpty(overridesPath) && File.Exists(overridesPath))
            {
                try
                {
                    string rawOv = File.ReadAllText(overridesPath, Encoding.UTF8);
                    Dictionary<string, string> newGlobal = new Dictionary<string, string>(StringComparer.Ordinal);
                    Dictionary<string, Dictionary<string, string>> newScoped =
                        new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

                    JObject root = JObject.Parse(rawOv);
                    foreach (JProperty prop in root.Properties())
                    {
                        if (prop.Name.StartsWith("_", StringComparison.Ordinal))
                        {
                            continue;
                        }
                        if (prop.Value.Type == JTokenType.String)
                        {
                            newGlobal[prop.Name] = prop.Value.Value<string>() ?? string.Empty;
                            overrideTotal++;
                        }
                        else if (prop.Value.Type == JTokenType.Object)
                        {
                            JObject nested = (JObject)prop.Value;
                            Dictionary<string, string> scopedMap = new Dictionary<string, string>(StringComparer.Ordinal);
                            foreach (JProperty np in nested.Properties())
                            {
                                if (np.Name.StartsWith("_", StringComparison.Ordinal))
                                {
                                    continue;
                                }
                                if (np.Value.Type == JTokenType.String)
                                {
                                    scopedMap[np.Name] = np.Value.Value<string>() ?? string.Empty;
                                    overrideTotal++;
                                }
                            }
                            if (scopedMap.Count > 0)
                            {
                                newScoped[prop.Name] = scopedMap;
                            }
                        }
                    }

                    _globalOverrides.Clear();
                    foreach (KeyValuePair<string, string> kv in newGlobal)
                    {
                        _globalOverrides[kv.Key] = kv.Value;
                    }
                    _tableOverrides.Clear();
                    foreach (KeyValuePair<string, Dictionary<string, string>> kv in newScoped)
                    {
                        _tableOverrides[kv.Key] = kv.Value;
                    }
                }
                catch (Exception ex)
                {
                    errorCount++;
                    ModLogger.Error("Failed to parse overrides.json (keeping previous overrides if any)", ex);
                }
            }
            else
            {
                _globalOverrides.Clear();
                _tableOverrides.Clear();
            }

            TableCount = _tables.Count;
            TotalEntryCount = loadedEntries;
            OverrideCount = overrideTotal;
            return true;
        }

        public bool TryGetTranslation(string tableName, string key, out string value)
        {
            value = null;
            if (string.IsNullOrEmpty(key))
            {
                return false;
            }

            // Priority 1: table-scoped overrides.json entry
            Dictionary<string, string> scoped;
            if (!string.IsNullOrEmpty(tableName) &&
                _tableOverrides.TryGetValue(tableName, out scoped) &&
                scoped.TryGetValue(key, out value))
            {
                return true;
            }

            // Priority 2: flat global overrides.json entry
            if (_globalOverrides.TryGetValue(key, out value))
            {
                return true;
            }

            // Priority 3: per-table <TableName>.json entry
            Dictionary<string, string> table;
            if (!string.IsNullOrEmpty(tableName) &&
                _tables.TryGetValue(tableName, out table) &&
                table.TryGetValue(key, out value))
            {
                return true;
            }

            return false;
        }

        private static Dictionary<string, string> ParseFlatStringDictionary(string rawJson)
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(rawJson))
            {
                return result;
            }

            JObject obj = JObject.Parse(rawJson);
            foreach (JProperty prop in obj.Properties())
            {
                if (prop.Value.Type == JTokenType.String)
                {
                    result[prop.Name] = prop.Value.Value<string>() ?? string.Empty;
                }
                else if (prop.Value.Type == JTokenType.Null)
                {
                    result[prop.Name] = string.Empty;
                }
            }
            return result;
        }
    }

    /// <summary>
    /// Pre-wraps Chinese ReportTable *_BODY strings so LoadingReportView's ASCII-space-only
    /// WrapKeepAll never overflows the CRT viewport while keeping BodyPlain, Morse Code,
    /// Caret, and LiveLines 100% synchronized without Harmony patching.
    /// </summary>
    internal static class ReportTextWrapper
    {
        private sealed class Token
        {
            public string Text;
            public float Width;
            public bool IsTag;
            public bool IsNoLineStart;
            public bool IsNoLineEnd;
            public bool IsStrongClauseEnd;
            public bool IsWeakClauseEnd;
        }

        public static string WrapReportBody(string raw, int maxUnitsPerLine)
        {
            if (string.IsNullOrEmpty(raw) || maxUnitsPerLine <= 0)
            {
                return raw;
            }

            // Normalize CRLF to LF; split by explicit line breaks so authored paragraphs stay intact.
            string normalized = raw.Replace("\r\n", "\n").Replace("\r", "\n");
            string[] paragraphs = normalized.Split(new char[] { '\n' });
            StringBuilder output = new StringBuilder(normalized.Length + 16);

            for (int p = 0; p < paragraphs.Length; p++)
            {
                if (p > 0)
                {
                    output.Append('\n');
                }
                string para = paragraphs[p];
                if (string.IsNullOrEmpty(para))
                {
                    continue;
                }
                output.Append(WrapParagraph(para, (float)maxUnitsPerLine));
            }

            return output.ToString();
        }

        private static string WrapParagraph(string para, float maxUnits)
        {
            List<Token> tokens = Tokenize(para);
            float totalWidth = 0f;
            for (int i = 0; i < tokens.Count; i++)
            {
                totalWidth += tokens[i].Width;
            }
            if (totalWidth <= maxUnits + 0.01f)
            {
                return para;
            }

            StringBuilder sb = new StringBuilder(para.Length + 8);
            int lineStart = 0;
            int count = tokens.Count;

            while (lineStart < count)
            {
                // Skip leading ASCII spaces on wrapped continuation lines.
                while (lineStart < count && !tokens[lineStart].IsTag && tokens[lineStart].Text == " ")
                {
                    lineStart++;
                }
                if (lineStart >= count)
                {
                    break;
                }

                float width = 0f;
                int breakIdx = -1;
                int lastStrongBreak = -1;
                float lastStrongWidth = 0f;
                int lastWeakBreak = -1;
                float lastWeakWidth = 0f;

                int i = lineStart;
                while (i < count)
                {
                    Token tok = tokens[i];
                    if (tok.IsTag)
                    {
                        // If a <waitfor=...> immediately follows a clause boundary, move the candidate
                        // break point AFTER the tag so the pause occurs at end-of-line before wrapping.
                        if (lastStrongBreak == i)
                        {
                            lastStrongBreak = i + 1;
                        }
                        if (lastWeakBreak == i)
                        {
                            lastWeakBreak = i + 1;
                        }
                        i++;
                        continue;
                    }

                    if (width > 0f && width + tok.Width > maxUnits + 0.01f)
                    {
                        // Need to break before token i (or at an earlier natural clause boundary).
                        breakIdx = ChooseBreakIndex(tokens, lineStart, i, maxUnits, lastStrongBreak, lastStrongWidth, lastWeakBreak, lastWeakWidth);
                        break;
                    }

                    width += tok.Width;
                    if (tok.IsStrongClauseEnd)
                    {
                        lastStrongBreak = i + 1;
                        lastStrongWidth = width;
                    }
                    else if (tok.IsWeakClauseEnd)
                    {
                        lastWeakBreak = i + 1;
                        lastWeakWidth = width;
                    }
                    i++;
                }

                if (breakIdx < 0)
                {
                    // Remaining tokens fit on this final line.
                    AppendTokens(sb, tokens, lineStart, count);
                    break;
                }

                // Include any zero-width tags attached right at breakIdx (e.g. <waitfor=0.5>).
                while (breakIdx < count && tokens[breakIdx].IsTag)
                {
                    breakIdx++;
                }

                AppendTokens(sb, tokens, lineStart, breakIdx);
                if (breakIdx < count)
                {
                    sb.Append('\n');
                }
                lineStart = breakIdx;
            }

            return sb.ToString();
        }

        private static int ChooseBreakIndex(
            List<Token> tokens,
            int lineStart,
            int overflowIdx,
            float maxUnits,
            int lastStrongBreak,
            float lastStrongWidth,
            int lastWeakBreak,
            float lastWeakWidth)
        {
            // Prefer breaking right after a sentence boundary (。！？；) if it uses >= 42% of line width.
            if (lastStrongBreak > lineStart && lastStrongWidth >= maxUnits * 0.42f)
            {
                return lastStrongBreak;
            }

            // Next prefer breaking right after a comma/pause (，、) if it uses >= 55% of line width.
            if (lastWeakBreak > lineStart && lastWeakWidth >= maxUnits * 0.55f)
            {
                return lastWeakBreak;
            }

            // Otherwise break at overflowIdx while respecting CJK kinsoku rules:
            // - Do not start next line with prohibited punctuation (e.g. ，。！？）)
            // - Do not end current line with opening brackets/quotes (e.g. （《「“)
            int idx = overflowIdx;
            if (idx < tokens.Count && tokens[idx].IsNoLineStart && idx > lineStart + 1)
            {
                // Push the preceding character onto the next line with its punctuation if safe.
                int candidate = idx - 1;
                while (candidate > lineStart && tokens[candidate].IsTag)
                {
                    candidate--;
                }
                if (candidate > lineStart)
                {
                    idx = candidate;
                }
            }
            while (idx > lineStart + 1 && tokens[idx - 1].IsNoLineEnd)
            {
                idx--;
            }

            if (idx <= lineStart)
            {
                return overflowIdx > lineStart ? overflowIdx : lineStart + 1;
            }
            return idx;
        }

        private static void AppendTokens(StringBuilder sb, List<Token> tokens, int start, int end)
        {
            for (int i = start; i < end; i++)
            {
                sb.Append(tokens[i].Text);
            }
        }

        private static List<Token> Tokenize(string s)
        {
            List<Token> list = new List<Token>(s.Length);
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '<')
                {
                    int close = s.IndexOf('>', i + 1);
                    if (close > i)
                    {
                        string tag = s.Substring(i, close - i + 1);
                        list.Add(new Token
                        {
                            Text = tag,
                            Width = 0f,
                            IsTag = true
                        });
                        i = close + 1;
                        continue;
                    }
                }

                float w;
                if (c == ' ')
                {
                    w = 0.35f;
                }
                else if (c >= 0x2E80 || (c >= 0xFF00 && c <= 0xFFEF))
                {
                    w = 1.0f;
                }
                else
                {
                    w = 0.55f;
                }

                list.Add(new Token
                {
                    Text = c.ToString(),
                    Width = w,
                    IsTag = false,
                    IsNoLineStart = IsProhibitedLineStart(c),
                    IsNoLineEnd = IsProhibitedLineEnd(c),
                    IsStrongClauseEnd = (c == '。' || c == '！' || c == '？' || c == '；'),
                    IsWeakClauseEnd = (c == '，' || c == '、' || c == '：')
                });
                i++;
            }
            return list;
        }

        private static bool IsProhibitedLineStart(char c)
        {
            return c == '。' || c == '，' || c == '、' || c == '！' || c == '？' ||
                   c == '；' || c == '：' || c == '）' || c == '》' || c == '」' ||
                   c == '』' || c == '】' || c == '”' || c == '’' || c == '…' ||
                   c == '—' || c == '.' || c == ',' || c == '!' || c == '?' ||
                   c == ';' || c == ':' || c == ')' || c == ']';
        }

        private static bool IsProhibitedLineEnd(char c)
        {
            return c == '（' || c == '《' || c == '「' || c == '『' ||
                   c == '【' || c == '“' || c == '‘' || c == '(' || c == '[';
        }
    }

    /// <summary>
    /// Discovers studio-embedded Simplified Chinese TMP_FontAssets (preserving native InkStrokeData
    /// reference identity), loads Addressables/AssetBundle fonts, builds optional OS YaHei fallback,
    /// and configures TMP_Settings + style-matched per-font fallback chains for zero missing glyphs.
    /// </summary>
    internal sealed class FontManager
    {
        public TMP_FontAsset NotoSerifSc { get; private set; }
        public TMP_FontAsset NotoSerifScFallback { get; private set; }
        public TMP_FontAsset LxgwWenKaiGb { get; private set; }
        public TMP_FontAsset RealTypeWriter { get; private set; }
        public TMP_FontAsset OsYaHeiFallback { get; private set; }

        private readonly List<AsyncOperationHandle<TMP_FontAsset>> _pinnedHandles =
            new List<AsyncOperationHandle<TMP_FontAsset>>();

        private AssetBundle _fallbackLoadedBundle;
        private bool _osAndGlobalConfigured;
        private bool _inventoryLoggedOnce;

        public void Initialize(ModConfig config)
        {
            bool changed = false;

            if (NotoSerifSc == null || NotoSerifScFallback == null)
            {
                TMP_FontAsset prevSc = NotoSerifSc;
                TMP_FontAsset prevFb = NotoSerifScFallback;
                DiscoverNotoSerifSc();
                if (NotoSerifSc != prevSc || NotoSerifScFallback != prevFb)
                {
                    changed = true;
                }
            }

            if (LxgwWenKaiGb == null)
            {
                LxgwWenKaiGb = LoadFontByAddressOrBundle(ModConstants.LxgwWenKaiGbAddress, ModConstants.LxgwWenKaiGbName);
                if (LxgwWenKaiGb != null) changed = true;
            }

            if (RealTypeWriter == null)
            {
                RealTypeWriter = LoadFontByAddressOrBundle(ModConstants.RealTypeWriterAddress, ModConstants.RealTypeWriterName);
                if (RealTypeWriter != null) changed = true;
            }

            if (!_osAndGlobalConfigured)
            {
                _osAndGlobalConfigured = true;
                if (config != null && config.enableOsFontFallback)
                {
                    TryCreateOsYaHeiFallback();
                }
                ConfigureGlobalTmpSettingsFallbacks();
            }
            else if (changed)
            {
                // Ensure newly discovered NotoSerifScFallback is wired into TMP_Settings
                ConfigureGlobalTmpSettingsFallbacks();
            }

            ApplyStyleFallbacksToAllLoadedFonts();

            if (!_inventoryLoggedOnce || changed)
            {
                _inventoryLoggedOnce = true;
                ModLogger.Info(string.Format(
                    "Font inventory ready: NotoSerifSC={0}, NotoSerifSC_Fallback={1}, LXGWWenKaiGB={2}, RealTypeWriter={3}, OS_YaHei={4}",
                    NotoSerifSc != null ? NotoSerifSc.name : "<null>",
                    NotoSerifScFallback != null ? NotoSerifScFallback.name : "<null>",
                    LxgwWenKaiGb != null ? LxgwWenKaiGb.name : "<null>",
                    RealTypeWriter != null ? RealTypeWriter.name : "<null>",
                    OsYaHeiFallback != null ? OsYaHeiFallback.name : "<null>"));
            }
        }

        public TMP_FontAsset ResolveFontTableKey(string key)
        {
            if (string.Equals(key, "STORY_Font1", StringComparison.Ordinal))
            {
                return FirstNonNull(LxgwWenKaiGb, NotoSerifSc, NotoSerifScFallback, OsYaHeiFallback);
            }
            if (string.Equals(key, "STORY_Font2", StringComparison.Ordinal))
            {
                return FirstNonNull(RealTypeWriter, NotoSerifSc, NotoSerifScFallback, OsYaHeiFallback);
            }
            // DLG_Font, DLG_NameFont, and any future FontTable keys
            return FirstNonNull(NotoSerifSc, NotoSerifScFallback, LxgwWenKaiGb, OsYaHeiFallback);
        }

        private void DiscoverNotoSerifSc()
        {
            // Strategy 1: Retrieve live reference from InkStrokeAppearance.Current.strokeData
            // so InkStrokeAppearance.FindData(tmp.font) matches by object reference equality!
            try
            {
                InkStrokeAppearance ink = InkStrokeAppearance.Current;
                if (ink != null)
                {
                    FieldInfo strokeField = typeof(InkStrokeAppearance).GetField(
                        "strokeData",
                        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    if (strokeField != null)
                    {
                        InkStrokeData[] arr = strokeField.GetValue(ink) as InkStrokeData[];
                        if (arr != null)
                        {
                            for (int i = 0; i < arr.Length; i++)
                            {
                                InkStrokeData item = arr[i];
                                if (item != null && item.Font != null &&
                                    string.Equals(item.Font.name, ModConstants.NotoSerifScName, StringComparison.Ordinal))
                                {
                                    NotoSerifSc = item.Font;
                                    ModLogger.Info("Acquired NotoSerifSC-Regular SDF via InkStrokeAppearance.Current (native calligraphy InkStroke preserved)");
                                    break;
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ModLogger.Error("InkStrokeAppearance reflection failed; falling back to Resources scan", ex);
            }

            // Strategy 2: UnityEngine.Resources.FindObjectsOfTypeAll fallback
            TMP_FontAsset[] allFonts = UnityEngine.Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            if (NotoSerifSc == null)
            {
                for (int i = 0; i < allFonts.Length; i++)
                {
                    if (allFonts[i] != null && string.Equals(allFonts[i].name, ModConstants.NotoSerifScName, StringComparison.Ordinal))
                    {
                        NotoSerifSc = allFonts[i];
                        ModLogger.Info("Acquired NotoSerifSC-Regular SDF via Resources.FindObjectsOfTypeAll");
                        break;
                    }
                }
            }

            // Acquire NotoSerifSC-Regular SDF_Fallback (already attached to NotoSerifSc or in Resources)
            if (NotoSerifSc != null && NotoSerifSc.fallbackFontAssetTable != null)
            {
                for (int i = 0; i < NotoSerifSc.fallbackFontAssetTable.Count; i++)
                {
                    TMP_FontAsset fb = NotoSerifSc.fallbackFontAssetTable[i];
                    if (fb != null && string.Equals(fb.name, ModConstants.NotoSerifScFallbackName, StringComparison.Ordinal))
                    {
                        NotoSerifScFallback = fb;
                        break;
                    }
                }
            }

            if (NotoSerifScFallback == null)
            {
                for (int i = 0; i < allFonts.Length; i++)
                {
                    if (allFonts[i] != null && string.Equals(allFonts[i].name, ModConstants.NotoSerifScFallbackName, StringComparison.Ordinal))
                    {
                        NotoSerifScFallback = allFonts[i];
                        break;
                    }
                }
            }
        }

        private TMP_FontAsset LoadFontByAddressOrBundle(string exactAddress, string fontName)
        {
            // 1. Check already-loaded objects
            TMP_FontAsset[] loaded = UnityEngine.Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null && string.Equals(loaded[i].name, fontName, StringComparison.Ordinal))
                {
                    return loaded[i];
                }
            }

            // 2. Load via exact Addressables address
            TMP_FontAsset asset = TryLoadAddressablesFont(exactAddress);
            if (asset != null)
            {
                ModLogger.Info("Loaded " + fontName + " via Addressables key: " + exactAddress);
                return asset;
            }

            // 3. Scan Addressables.ResourceLocators for matching key (Steam-update resilient)
            try
            {
                foreach (IResourceLocator locator in Addressables.ResourceLocators)
                {
                    if (locator == null || locator.Keys == null)
                    {
                        continue;
                    }
                    foreach (object keyObj in locator.Keys)
                    {
                        string keyStr = keyObj as string;
                        if (string.IsNullOrEmpty(keyStr))
                        {
                            continue;
                        }
                        if (keyStr.IndexOf(fontName, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            asset = TryLoadAddressablesFont(keyStr);
                            if (asset != null)
                            {
                                ModLogger.Info("Loaded " + fontName + " via ResourceLocator key: " + keyStr);
                                return asset;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ModLogger.Warn("ResourceLocator scan error for " + fontName + ": " + ex.Message);
            }

            // 4. Scan already-loaded AssetBundles
            try
            {
                foreach (AssetBundle bundle in AssetBundle.GetAllLoadedAssetBundles())
                {
                    if (bundle == null)
                    {
                        continue;
                    }
                    TMP_FontAsset fromBundle = TryLoadFromBundle(bundle, fontName);
                    if (fromBundle != null)
                    {
                        ModLogger.Info("Loaded " + fontName + " from already-loaded AssetBundle: " + bundle.name);
                        return fromBundle;
                    }
                }
            }
            catch (Exception ex)
            {
                ModLogger.Warn("Loaded AssetBundle scan error for " + fontName + ": " + ex.Message);
            }

            // 5. Last resort: load shared font bundle directly from StreamingAssets
            try
            {
                if (_fallbackLoadedBundle == null && !string.IsNullOrEmpty(ModPaths.GameRoot))
                {
                    string bundlePath = Path.Combine(ModPaths.GameRoot, ModConstants.SharedFontBundleRelPath);
                    if (File.Exists(bundlePath))
                    {
                        _fallbackLoadedBundle = AssetBundle.LoadFromFile(bundlePath);
                    }
                }
                if (_fallbackLoadedBundle != null)
                {
                    TMP_FontAsset direct = TryLoadFromBundle(_fallbackLoadedBundle, fontName);
                    if (direct != null)
                    {
                        ModLogger.Info("Loaded " + fontName + " directly from shared AssetBundle file");
                        return direct;
                    }
                }
            }
            catch (Exception ex)
            {
                ModLogger.Warn("Direct AssetBundle load error for " + fontName + ": " + ex.Message);
            }

            ModLogger.Warn("Could not load font '" + fontName + "'; will degrade gracefully to NotoSerifSC");
            return null;
        }

        private TMP_FontAsset TryLoadAddressablesFont(string key)
        {
            try
            {
                AsyncOperationHandle<TMP_FontAsset> handle = Addressables.LoadAssetAsync<TMP_FontAsset>(key);
                TMP_FontAsset font = handle.WaitForCompletion();
                if (handle.Status == AsyncOperationStatus.Succeeded && font != null)
                {
                    _pinnedHandles.Add(handle);
                    return font;
                }
                if (handle.IsValid())
                {
                    Addressables.Release(handle);
                }
            }
            catch
            {
            }
            return null;
        }

        private static TMP_FontAsset TryLoadFromBundle(AssetBundle bundle, string fontName)
        {
            string[] names = bundle.GetAllAssetNames();
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i].IndexOf(fontName, StringComparison.OrdinalIgnoreCase) >= 0 &&
                    names[i].EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                {
                    TMP_FontAsset f = bundle.LoadAsset<TMP_FontAsset>(names[i]);
                    if (f != null)
                    {
                        return f;
                    }
                }
            }
            return null;
        }

        private void TryCreateOsYaHeiFallback()
        {
            try
            {
                string[] preferred = new string[] { "Microsoft YaHei", "SimHei", "SimSun", "DengXian" };
                Font osFont = Font.CreateDynamicFontFromOSFont(preferred, 32);
                if (osFont == null)
                {
                    ModLogger.Warn("No Windows CJK OS font found for last-resort dynamic fallback");
                    return;
                }

                TMP_FontAsset tmpFont = TMP_FontAsset.CreateFontAsset(
                    osFont,
                    90,
                    5,
                    GlyphRenderMode.SDFAA,
                    1024,
                    1024,
                    AtlasPopulationMode.Dynamic,
                    true);

                if (tmpFont != null)
                {
                    tmpFont.name = "InariChineseMod_OS_YaHei_Fallback";
                    tmpFont.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    osFont.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    OsYaHeiFallback = tmpFont;
                }
            }
            catch (Exception ex)
            {
                ModLogger.Warn("OS dynamic CJK fallback creation skipped: " + ex.Message);
            }
        }

        private void ConfigureGlobalTmpSettingsFallbacks()
        {
            try
            {
                if (TMP_Settings.instance == null)
                {
                    TMP_Settings.LoadDefaultSettings();
                }

                List<TMP_FontAsset> globalFallbacks = TMP_Settings.fallbackFontAssets;
                if (globalFallbacks == null)
                {
                    globalFallbacks = new List<TMP_FontAsset>();
                    TMP_Settings.fallbackFontAssets = globalFallbacks;
                }

                AddUnique(globalFallbacks, NotoSerifScFallback, false);
                AddUnique(globalFallbacks, OsYaHeiFallback, false);
                ModLogger.Info("Configured TMP_Settings.fallbackFontAssets (count=" + globalFallbacks.Count + ")");
            }
            catch (Exception ex)
            {
                ModLogger.Error("Failed to configure TMP_Settings.fallbackFontAssets", ex);
            }
        }

        public void ApplyStyleFallbacksToAllLoadedFonts()
        {
            try
            {
                TMP_FontAsset[] allFonts = UnityEngine.Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
                int patched = 0;
                for (int i = 0; i < allFonts.Length; i++)
                {
                    TMP_FontAsset f = allFonts[i];
                    if (f == null || f == NotoSerifScFallback || f == OsYaHeiFallback)
                    {
                        continue;
                    }

                    string n = f.name ?? string.Empty;
                    bool changed = false;

                    if (n.StartsWith("NanumPenScript", StringComparison.OrdinalIgnoreCase))
                    {
                        // Handwritten journal/memo preset -> LXGWWenKaiGB preserves brush/pen aesthetic
                        changed |= EnsureFallback(f, LxgwWenKaiGb, true);
                        changed |= EnsureFallback(f, NotoSerifScFallback, false);
                        changed |= EnsureFallback(f, OsYaHeiFallback, false);
                    }
                    else if (n.StartsWith("HeirofLight", StringComparison.OrdinalIgnoreCase))
                    {
                        // Chapter card serif preset -> NotoSerifSC preserves dramatic serif aesthetic
                        changed |= EnsureFallback(f, NotoSerifSc, true);
                        changed |= EnsureFallback(f, NotoSerifScFallback, false);
                        changed |= EnsureFallback(f, OsYaHeiFallback, false);
                    }
                    else if (n.StartsWith("RealTypeWriter", StringComparison.OrdinalIgnoreCase))
                    {
                        // Covers 123 GB2312 punctuation chars missing in RealTypeWriter
                        changed |= EnsureFallback(f, NotoSerifScFallback, false);
                        changed |= EnsureFallback(f, OsYaHeiFallback, false);
                    }
                    else if (string.Equals(n, ModConstants.NotoSerifScName, StringComparison.Ordinal))
                    {
                        changed |= EnsureFallback(f, NotoSerifScFallback, false);
                        changed |= EnsureFallback(f, OsYaHeiFallback, false);
                    }
                    else if (n.StartsWith("LXGWWenKaiGB", StringComparison.OrdinalIgnoreCase))
                    {
                        changed |= EnsureFallback(f, NotoSerifScFallback, false);
                        changed |= EnsureFallback(f, OsYaHeiFallback, false);
                    }
                    else
                    {
                        // Eulyoo1945, LiberationSans, Silver, Hoshiko, alagard, Ardeco, NotoSerif*, LaBelleAurore, etc.
                        changed |= EnsureFallback(f, NotoSerifScFallback, false);
                        changed |= EnsureFallback(f, OsYaHeiFallback, false);
                    }

                    if (changed)
                    {
                        patched++;
                    }
                }

                if (patched > 0)
                {
                    ModLogger.Info("Attached CJK fallbacks to " + patched + " loaded TMP_FontAsset(s)");
                }
            }
            catch (Exception ex)
            {
                ModLogger.Error("Error applying per-font CJK fallbacks", ex);
            }
        }

        private static bool EnsureFallback(TMP_FontAsset target, TMP_FontAsset fallback, bool prepend)
        {
            if (target == null || fallback == null || target == fallback)
            {
                return false;
            }

            // Prevent cyclic fallback graph
            if (fallback.fallbackFontAssetTable != null && fallback.fallbackFontAssetTable.Contains(target))
            {
                return false;
            }

            if (target.fallbackFontAssetTable == null)
            {
                target.fallbackFontAssetTable = new List<TMP_FontAsset>();
            }

            return AddUnique(target.fallbackFontAssetTable, fallback, prepend);
        }

        private static bool AddUnique(List<TMP_FontAsset> list, TMP_FontAsset item, bool prepend)
        {
            if (list == null || item == null)
            {
                return false;
            }
            int idx = list.IndexOf(item);
            if (idx >= 0)
            {
                if (prepend && idx > 0)
                {
                    list.RemoveAt(idx);
                    list.Insert(0, item);
                    return true;
                }
                return false;
            }
            if (prepend)
            {
                list.Insert(0, item);
            }
            else
            {
                list.Add(item);
            }
            return true;
        }

        private static TMP_FontAsset FirstNonNull(TMP_FontAsset a, TMP_FontAsset b, TMP_FontAsset c, TMP_FontAsset d)
        {
            if (a != null) return a;
            if (b != null) return b;
            if (c != null) return c;
            return d;
        }
    }

    internal sealed class BaseStringTableSnapshot
    {
        public SharedTableData SharedData;
        public Dictionary<long, string> FallbackById = new Dictionary<long, string>();
        public HashSet<long> SmartEntryIds = new HashSet<long>();
    }

    /// <summary>
    /// Recursion-safe Unity.Localization ITableProvider serving zh-CN StringTables from external UTF-8 JSONs
    /// with per-key fallback to en/ko and CRT ReportTable CJK auto-wrapping.
    /// Non-zh-CN locales return default(AsyncOperationHandle) to fall straight through to original Addressables.
    /// </summary>
    internal sealed class ChineseStringTableProvider : ITableProvider
    {
        private readonly InariChineseModController _owner;
        private readonly ITableProvider _previous;
        private readonly Dictionary<string, BaseStringTableSnapshot> _baseCache =
            new Dictionary<string, BaseStringTableSnapshot>(StringComparer.Ordinal);
        private bool _reentering;

        public ChineseStringTableProvider(InariChineseModController owner, ITableProvider previous)
        {
            _owner = owner;
            _previous = previous;
        }

        public AsyncOperationHandle<TTable> ProvideTableAsync<TTable>(string tableCollectionName, Locale locale)
            where TTable : LocalizationTable
        {
            if (_reentering || locale == null || !_owner.IsZhLocale(locale) || typeof(TTable) != typeof(StringTable))
            {
                if (_previous != null)
                {
                    return _previous.ProvideTableAsync<TTable>(tableCollectionName, locale);
                }
                return default(AsyncOperationHandle<TTable>);
            }

            _reentering = true;
            try
            {
                BaseStringTableSnapshot snap = GetOrLoadBaseSnapshot(tableCollectionName);
                if (snap == null || snap.SharedData == null)
                {
                    ModLogger.Warn("Could not acquire base SharedTableData for StringTable '" + tableCollectionName + "'; falling through");
                    return default(AsyncOperationHandle<TTable>);
                }

                StringTable zhTable = ScriptableObject.CreateInstance<StringTable>();
                zhTable.name = tableCollectionName + "_" + locale.Identifier.Code;
                zhTable.LocaleIdentifier = locale.Identifier;
                zhTable.SharedData = snap.SharedData;

                bool isReportTable = string.Equals(tableCollectionName, ModConstants.ReportTableName, StringComparison.OrdinalIgnoreCase);
                int wrapCols = _owner.Config.wrapReportCjkCharsPerLine;
                bool logMissing = _owner.Config.logMissingKeys;

                int hitCount = 0;
                int missCount = 0;
                int wrappedCount = 0;

                List<SharedTableData.SharedTableEntry> sharedEntries = snap.SharedData.Entries;
                for (int i = 0; i < sharedEntries.Count; i++)
                {
                    SharedTableData.SharedTableEntry se = sharedEntries[i];
                    if (se == null)
                    {
                        continue;
                    }

                    string text;
                    if (_owner.Translations.TryGetTranslation(tableCollectionName, se.Key, out text))
                    {
                        hitCount++;
                        if (isReportTable &&
                            wrapCols > 0 &&
                            !string.IsNullOrEmpty(text) &&
                            se.Key.EndsWith("_BODY", StringComparison.OrdinalIgnoreCase))
                        {
                            string wrapped = ReportTextWrapper.WrapReportBody(text, wrapCols);
                            if (!string.Equals(wrapped, text, StringComparison.Ordinal))
                            {
                                wrappedCount++;
                                text = wrapped;
                            }
                        }
                    }
                    else
                    {
                        missCount++;
                        string fb;
                        if (!snap.FallbackById.TryGetValue(se.Id, out fb))
                        {
                            fb = string.Empty;
                        }
                        text = fb;
                        if (logMissing)
                        {
                            ModLogger.LogMissingKey(tableCollectionName, se.Key, fb);
                        }
                    }

                    StringTableEntry entry = zhTable.AddEntry(se.Id, text ?? string.Empty);
                    if (entry != null && snap.SmartEntryIds.Contains(se.Id))
                    {
                        entry.IsSmart = true;
                    }
                }

                _owner.TrackRuntimeTable(zhTable);
                ModLogger.Info(string.Format(
                    "Provided zh-CN StringTable '{0}': {1} translated, {2} fallback{3}",
                    tableCollectionName,
                    hitCount,
                    missCount,
                    wrappedCount > 0 ? (", " + wrappedCount + " CRT body wrapped") : string.Empty));

                return Addressables.ResourceManager.CreateCompletedOperation<TTable>((TTable)(object)zhTable, null);
            }
            catch (Exception ex)
            {
                ModLogger.Error("Error providing zh-CN StringTable '" + tableCollectionName + "'", ex);
                return default(AsyncOperationHandle<TTable>);
            }
            finally
            {
                _reentering = false;
            }
        }

        private BaseStringTableSnapshot GetOrLoadBaseSnapshot(string tableCollectionName)
        {
            BaseStringTableSnapshot cached;
            if (_baseCache.TryGetValue(tableCollectionName, out cached) && cached != null && cached.SharedData != null)
            {
                return cached;
            }

            Locale primaryBase = _owner.EnglishLocale ?? _owner.KoreanLocale;
            Locale secondaryBase = _owner.KoreanLocale != primaryBase ? _owner.KoreanLocale : null;

            StringTable primaryTable = null;
            StringTable secondaryTable = null;
            bool triedSecondary = false;

            if (primaryBase != null)
            {
                primaryTable = LocalizationSettings.StringDatabase.GetTable(tableCollectionName, primaryBase);
            }
            if (primaryTable == null && secondaryBase != null)
            {
                primaryTable = LocalizationSettings.StringDatabase.GetTable(tableCollectionName, secondaryBase);
                secondaryBase = null;
            }

            if (primaryTable == null || primaryTable.SharedData == null)
            {
                return null;
            }

            BaseStringTableSnapshot snap = new BaseStringTableSnapshot();
            snap.SharedData = primaryTable.SharedData;

            List<SharedTableData.SharedTableEntry> entries = snap.SharedData.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                SharedTableData.SharedTableEntry se = entries[i];
                if (se == null)
                {
                    continue;
                }

                StringTableEntry pe = primaryTable.GetEntry(se.Id);
                string fbVal = pe != null ? (pe.Value ?? string.Empty) : string.Empty;
                bool isSmart = pe != null && pe.IsSmart;

                // Lazily load secondary locale (ko) if primary (en) entry is missing or empty,
                // so newly added Korean Steam-update keys cleanly fall back en -> ko.
                if ((pe == null || string.IsNullOrEmpty(fbVal)) && secondaryBase != null)
                {
                    if (!triedSecondary)
                    {
                        triedSecondary = true;
                        secondaryTable = LocalizationSettings.StringDatabase.GetTable(tableCollectionName, secondaryBase);
                    }
                    if (secondaryTable != null)
                    {
                        StringTableEntry se2 = secondaryTable.GetEntry(se.Id);
                        if (se2 != null && !string.IsNullOrEmpty(se2.Value))
                        {
                            fbVal = se2.Value;
                            isSmart = isSmart || se2.IsSmart;
                        }
                    }
                }

                snap.FallbackById[se.Id] = fbVal;
                if (isSmart)
                {
                    snap.SmartEntryIds.Add(se.Id);
                }
            }

            _baseCache[tableCollectionName] = snap;
            return snap;
        }
    }

    /// <summary>
    /// Recursion-safe Unity.Localization ITableProvider serving zh-CN FontTable with studio Simplified
    /// Chinese TMP_FontAssets (including live InkStrokeData reference for NotoSerifSC-Regular SDF).
    /// Non-FontTable AssetTables safely fall back to base en/ko AssetTable for Steam-update safety.
    /// </summary>
    internal sealed class ChineseAssetTableProvider : ITableProvider
    {
        private readonly InariChineseModController _owner;
        private readonly ITableProvider _previous;
        private SharedTableData _cachedFontSharedData;
        private bool _reentering;

        public ChineseAssetTableProvider(InariChineseModController owner, ITableProvider previous)
        {
            _owner = owner;
            _previous = previous;
        }

        public AsyncOperationHandle<TTable> ProvideTableAsync<TTable>(string tableCollectionName, Locale locale)
            where TTable : LocalizationTable
        {
            if (_reentering || locale == null || !_owner.IsZhLocale(locale) || typeof(TTable) != typeof(AssetTable))
            {
                if (_previous != null)
                {
                    return _previous.ProvideTableAsync<TTable>(tableCollectionName, locale);
                }
                return default(AsyncOperationHandle<TTable>);
            }

            _reentering = true;
            try
            {
                if (!string.Equals(tableCollectionName, ModConstants.FontTableName, StringComparison.OrdinalIgnoreCase))
                {
                    // Any future non-FontTable AssetTable safely falls back to base en/ko table.
                    Locale fbLocale = _owner.EnglishLocale ?? _owner.KoreanLocale;
                    if (fbLocale != null)
                    {
                        AssetTable fbTable = LocalizationSettings.AssetDatabase.GetTable(tableCollectionName, fbLocale);
                        if (fbTable != null)
                        {
                            ModLogger.Info("Fallback zh-CN AssetTable '" + tableCollectionName + "' -> " + fbLocale.Identifier.Code);
                            return Addressables.ResourceManager.CreateCompletedOperation<TTable>((TTable)(object)fbTable, null);
                        }
                    }
                    return default(AsyncOperationHandle<TTable>);
                }

                if (_cachedFontSharedData == null)
                {
                    Locale baseLocale = _owner.KoreanLocale ?? _owner.EnglishLocale;
                    if (baseLocale != null)
                    {
                        AssetTable baseFontTable = LocalizationSettings.AssetDatabase.GetTable(ModConstants.FontTableName, baseLocale);
                        if (baseFontTable != null)
                        {
                            _cachedFontSharedData = baseFontTable.SharedData;
                        }
                    }
                }

                if (_cachedFontSharedData == null)
                {
                    ModLogger.Warn("Could not acquire SharedTableData for FontTable; falling through");
                    return default(AsyncOperationHandle<TTable>);
                }

                _owner.Fonts.Initialize(_owner.Config);

                AssetTable zhFontTable = ScriptableObject.CreateInstance<AssetTable>();
                zhFontTable.name = ModConstants.FontTableName + "_" + locale.Identifier.Code;
                zhFontTable.LocaleIdentifier = locale.Identifier;
                zhFontTable.SharedData = _cachedFontSharedData;

                StringBuilder boundSummary = new StringBuilder();
                List<SharedTableData.SharedTableEntry> entries = _cachedFontSharedData.Entries;
                for (int i = 0; i < entries.Count; i++)
                {
                    SharedTableData.SharedTableEntry se = entries[i];
                    if (se == null)
                    {
                        continue;
                    }

                    TMP_FontAsset font = _owner.Fonts.ResolveFontTableKey(se.Key);
                    AssetTableEntry entry = zhFontTable.AddEntry(se.Id, string.Empty);
                    if (entry != null && font != null)
                    {
                        entry.SetAssetOverride<TMP_FontAsset>(font);
                    }

                    if (boundSummary.Length > 0)
                    {
                        boundSummary.Append(", ");
                    }
                    boundSummary.Append(se.Key);
                    boundSummary.Append("=");
                    boundSummary.Append(font != null ? font.name : "<null>");
                }

                _owner.TrackRuntimeTable(zhFontTable);
                ModLogger.Info("Provided zh-CN FontTable: " + boundSummary.ToString());
                return Addressables.ResourceManager.CreateCompletedOperation<TTable>((TTable)(object)zhFontTable, null);
            }
            catch (Exception ex)
            {
                ModLogger.Error("Error providing zh-CN AssetTable '" + tableCollectionName + "'", ex);
                return default(AsyncOperationHandle<TTable>);
            }
            finally
            {
                _reentering = false;
            }
        }
    }

    /// <summary>
    /// Persistent DontDestroyOnLoad MonoBehaviour orchestrating locale registration, ITableProvider
    /// installation, GameSettingManager language sync, per-scene font fallbacks, and F5 hot-reload.
    /// </summary>
    internal sealed class InariChineseModController : MonoBehaviour
    {
        public ModConfig Config { get; private set; }
        public TranslationStore Translations { get; private set; }
        public FontManager Fonts { get; private set; }
        public Locale ZhLocale { get; private set; }
        public Locale EnglishLocale { get; private set; }
        public Locale KoreanLocale { get; private set; }

        private readonly List<LocalizationTable> _runtimeTables = new List<LocalizationTable>();
        private bool _initialized;
        private float _lastReloadTime = -10f;

        private void Start()
        {
            Config = ModConfig.LoadOrCreate(ModPaths.ConfigPath);
            Translations = new TranslationStore();
            Fonts = new FontManager();

            if (!Config.enabled)
            {
                ModLogger.Info("Controller standing down because config.enabled=false");
                return;
            }

            StartCoroutine(InitializeRoutine());
        }

        public bool IsZhLocale(Locale locale)
        {
            if (locale == null)
            {
                return false;
            }
            if (ZhLocale != null && locale == ZhLocale)
            {
                return true;
            }
            return string.Equals(locale.Identifier.Code, Config.localeCode, StringComparison.OrdinalIgnoreCase);
        }

        public void TrackRuntimeTable(LocalizationTable table)
        {
            if (table != null)
            {
                _runtimeTables.Add(table);
            }
        }

        public void OnAnySceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (_initialized && Fonts != null)
            {
                // Re-attempt font discovery if any studio font was not yet loaded on boot,
                // and always attach style-matched fallbacks to newly loaded scene fonts.
                Fonts.Initialize(Config);
            }
        }

        private IEnumerator InitializeRoutine()
        {
            ModLogger.Info("Waiting for Unity LocalizationSettings initialization...");

            float deadline = Time.realtimeSinceStartup + 60f;
            while (!LocalizationSettings.HasSettings)
            {
                if (Time.realtimeSinceStartup > deadline)
                {
                    ModLogger.Error("Timed out waiting for LocalizationSettings.HasSettings", null);
                    yield break;
                }
                yield return null;
            }

            AsyncOperationHandle<LocalizationSettings> initOp = LocalizationSettings.InitializationOperation;
            while (!initOp.IsDone)
            {
                if (Time.realtimeSinceStartup > deadline)
                {
                    ModLogger.Error("Timed out waiting for LocalizationSettings.InitializationOperation", null);
                    yield break;
                }
                yield return null;
            }

            // Ensure base locales (ko, en) are completely loaded before adding zh-CN
            // (LocalesProvider.get_PreloadOperation clears m_Locales on first access).
            while (LocalizationSettings.AvailableLocales == null ||
                   LocalizationSettings.AvailableLocales.Locales == null ||
                   LocalizationSettings.AvailableLocales.Locales.Count == 0)
            {
                if (Time.realtimeSinceStartup > deadline)
                {
                    ModLogger.Error("Timed out waiting for AvailableLocales.Locales", null);
                    yield break;
                }
                yield return null;
            }

            CacheBaseLocales();

            // 1. Load external UTF-8 JSON translations
            Stopwatch sw = Stopwatch.StartNew();
            int parseErrors;
            Translations.ReloadAll(ModPaths.TranslationsDir, ModPaths.OverridesPath, out parseErrors);
            sw.Stop();
            ModLogger.Info(string.Format(
                "Loaded external translations in {0} ms: {1} tables, {2} entries, {3} overrides, {4} parse errors",
                sw.ElapsedMilliseconds,
                Translations.TableCount,
                Translations.TotalEntryCount,
                Translations.OverrideCount,
                parseErrors));

            // 2. Discover studio CN fonts & configure global + per-font zero-tofu fallback chain
            Fonts.Initialize(Config);

            // 3. Install recursion-safe ITableProviders BEFORE registering/selecting zh-CN
            ITableProvider prevStr = LocalizationSettings.StringDatabase.TableProvider;
            if (!(prevStr is ChineseStringTableProvider))
            {
                LocalizationSettings.StringDatabase.TableProvider = new ChineseStringTableProvider(this, prevStr);
            }

            ITableProvider prevAsset = LocalizationSettings.AssetDatabase.TableProvider;
            if (!(prevAsset is ChineseAssetTableProvider))
            {
                LocalizationSettings.AssetDatabase.TableProvider = new ChineseAssetTableProvider(this, prevAsset);
            }
            ModLogger.Info("Installed ChineseStringTableProvider and ChineseAssetTableProvider");

            // 4. Register real 3rd Locale (zh-CN) keeping ko & en intact
            RegisterZhLocale();

            _initialized = true;

            // Early switch on first run so boot/splash/menu UI never flashes English/Korean
            if (Config.autoSelectChineseOnFirstRun && !Config.firstRunApplied && ZhLocale != null)
            {
                LocalizationSettings.SelectedLocale = ZhLocale;
                ModLogger.Info("Early-selected zh-CN on first run; waiting for GameSettingManager to persist");
            }

            // 5. Reconcile with GameSettingManager (EasySave3) once LoadGameSettingData completes
            StartCoroutine(SyncWithGameSettingManagerRoutine());
        }

        private void CacheBaseLocales()
        {
            List<Locale> locales = LocalizationSettings.AvailableLocales.Locales;
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < locales.Count; i++)
            {
                Locale l = locales[i];
                if (l == null) continue;
                string code = l.Identifier.Code ?? string.Empty;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(code);

                if (EnglishLocale == null && code.StartsWith("en", StringComparison.OrdinalIgnoreCase))
                {
                    EnglishLocale = l;
                }
                else if (KoreanLocale == null && code.StartsWith("ko", StringComparison.OrdinalIgnoreCase))
                {
                    KoreanLocale = l;
                }
            }
            ModLogger.Info("Detected vanilla locales: [" + sb.ToString() + "]");
        }

        private void RegisterZhLocale()
        {
            List<Locale> locales = LocalizationSettings.AvailableLocales.Locales;
            for (int i = 0; i < locales.Count; i++)
            {
                Locale existing = locales[i];
                if (existing != null &&
                    string.Equals(existing.Identifier.Code, Config.localeCode, StringComparison.OrdinalIgnoreCase))
                {
                    ZhLocale = existing;
                    ModLogger.Info("Locale '" + Config.localeCode + "' already present in AvailableLocales; reusing existing instance");
                    return;
                }
            }

            Locale zh = Locale.CreateLocale(Config.localeCode);
            zh.LocaleName = Config.localeDisplayName;
            zh.name = Config.localeDisplayName;
            zh.SortOrder = 2;
            zh.hideFlags = HideFlags.DontUnloadUnusedAsset;

            LocalizationSettings.AvailableLocales.AddLocale(zh);
            ZhLocale = zh;
            ModLogger.Info("Registered 3rd locale '" + zh.Identifier.Code + "' (" + zh.LocaleName + "), total locales=" +
                           LocalizationSettings.AvailableLocales.Locales.Count);
        }

        private IEnumerator SyncWithGameSettingManagerRoutine()
        {
            float deadline = Time.realtimeSinceStartup + 30f;
            while (Time.realtimeSinceStartup < deadline)
            {
                GameManager gm = GameManager.Instance;
                if (gm != null &&
                    gm.GameSettingManager != null &&
                    gm.GameSettingManager.screenResolutionData != null &&
                    gm.GameSettingManager.GameSettingData != null)
                {
                    // Yield one extra frame so synchronous LoadGameSettingData() + Presenter.AddModel() completes.
                    yield return null;
                    ReconcileLanguageWithSettings(gm.GameSettingManager);
                    yield break;
                }
                yield return null;
            }

            ModLogger.Warn("GameSettingManager did not become ready within 30s; skipping ES3 language sync");
        }

        private void ReconcileLanguageWithSettings(GameSettingManager gsm)
        {
            try
            {
                GameSettingData data = gsm.GameSettingData;
                if (data == null || ZhLocale == null)
                {
                    return;
                }

                string savedCode = data.LanguageCode ?? string.Empty;
                if (Config.autoSelectChineseOnFirstRun && !Config.firstRunApplied)
                {
                    ModLogger.Info("First run with GameSettingManager ready (savedCode='" + savedCode + "'): activating zh-CN");
                    data.LanguageCode = ZhLocale.Identifier.Code;
                    if (LocalizationSettings.SelectedLocale != ZhLocale)
                    {
                        LocalizationSettings.SelectedLocale = ZhLocale;
                    }
                    Config.firstRunApplied = true;
                    Config.Save(ModPaths.ConfigPath);
                    return;
                }

                if (string.Equals(savedCode, ZhLocale.Identifier.Code, StringComparison.OrdinalIgnoreCase))
                {
                    if (LocalizationSettings.SelectedLocale != ZhLocale)
                    {
                        ModLogger.Info("Restoring saved zh-CN language preference from GameSettingData");
                        LocalizationSettings.SelectedLocale = ZhLocale;
                    }
                }
                else
                {
                    ModLogger.Info("Respecting user's saved language choice '" + savedCode + "' (zh-CN stays selectable in Main Menu)");
                }
            }
            catch (Exception ex)
            {
                ModLogger.Error("Error reconciling language with GameSettingManager", ex);
            }
        }

        private void Update()
        {
            if (!_initialized || Config == null || !Config.enableHotReloadF5)
            {
                return;
            }

            try
            {
                Keyboard kb = Keyboard.current;
                if (kb != null && kb.f5Key != null && kb.f5Key.wasPressedThisFrame)
                {
                    if (Time.unscaledTime - _lastReloadTime >= 0.5f)
                    {
                        _lastReloadTime = Time.unscaledTime;
                        HotReloadTranslations();
                    }
                }
            }
            catch (Exception ex)
            {
                ModLogger.Error("Error polling F5 hotkey", ex);
            }
        }

        private void HotReloadTranslations()
        {
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                ModLogger.Info("F5 pressed: hot-reloading external translations...");

                Config = ModConfig.LoadOrCreate(ModPaths.ConfigPath);
                ModLogger.ResetMissingKeysLog();

                int parseErrors;
                Translations.ReloadAll(ModPaths.TranslationsDir, ModPaths.OverridesPath, out parseErrors);

                Fonts.ApplyStyleFallbacksToAllLoadedFonts();

                if (ZhLocale != null)
                {
                    LocalizationSettings.StringDatabase.ReleaseAllTables(ZhLocale);
                    LocalizationSettings.AssetDatabase.ReleaseAllTables(ZhLocale);
                }

                DestroyTrackedRuntimeTables();

                if (LocalizationSettings.Instance != null)
                {
                    LocalizationSettings.Instance.ForceRefresh();
                }

                sw.Stop();
                ModLogger.Info(string.Format(
                    "F5 hot-reload complete in {0} ms ({1} tables, {2} entries, {3} overrides, {4} parse errors)",
                    sw.ElapsedMilliseconds,
                    Translations.TableCount,
                    Translations.TotalEntryCount,
                    Translations.OverrideCount,
                    parseErrors));
            }
            catch (Exception ex)
            {
                ModLogger.Error("F5 hot-reload failed", ex);
            }
        }

        private void DestroyTrackedRuntimeTables()
        {
            for (int i = 0; i < _runtimeTables.Count; i++)
            {
                LocalizationTable t = _runtimeTables[i];
                if (t != null)
                {
                    UnityEngine.Object.Destroy(t);
                }
            }
            _runtimeTables.Clear();
        }
    }
}
