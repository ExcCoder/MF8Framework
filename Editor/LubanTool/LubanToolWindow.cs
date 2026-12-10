using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using F8Framework.Core;
using UnityEditor;
using UnityEngine;

namespace F8Framework.LubanConfig.Editor
{
    public sealed class LubanToolWindow : EditorWindow
    {
        private enum TabPage
        {
            ExportConsole = 0,
            TablesBrowser = 1,
            ConfEditor = 2,
            LogsAndDiagnostics = 3,
        }

        private static readonly string[] TabTitles =
        {
            "导表控制台",
            "配置表浏览",
            "luban.conf 编辑",
            "执行日志",
        };

        private TabPage _activeTab = TabPage.ExportConsole;
        private Vector2 _scrollPos;
        private bool _showAdvancedOptions;
        private bool _showCommandPreview;
        private bool _isRunning;
        private string _runningStatusText = string.Empty;

        private bool? _dotnetAvailable;
        private string _resolvedDotnetPath = string.Empty;

        private LubanConfModel _cachedConf;
        private string _cachedConfPath;
        private string _confLoadError;
        private List<LubanTableDefinitionEntry> _cachedTables = new List<LubanTableDefinitionEntry>();
        private List<string> _cachedDataFiles = new List<string>();
        private string _tableSearchFilter = string.Empty;

        private LubanConfModel _editableConf;
        private bool _editableConfDirty;

        private LubanRunResult _lastResult;
        private bool _logErrorsAndWarningsOnly;
        private string _logSearch = string.Empty;

        private GUIStyle _headerTitleStyle;
        private GUIStyle _cardBoxStyle;
        private GUIStyle _codePreviewStyle;
        private GUIStyle _logInfoStyle;
        private GUIStyle _logWarnStyle;
        private GUIStyle _logErrorStyle;

        public static void OpenWindow()
        {
            LubanToolWindow window = GetWindow<LubanToolWindow>("Luban 导表工具 F7");
            window.minSize = new Vector2(820f, 600f);
            window.Show();
        }

        private void OnEnable()
        {
            LubanSettings.EnsureDefaults();
            _lastResult = LubanDataTool.LastResult;
            RefreshEnvironmentAndWorkspace();
        }

        private void OnFocus()
        {
            RefreshEnvironmentAndWorkspace(preserveDirtyEditableConf: true);
        }

        private void RefreshEnvironmentAndWorkspace(bool preserveDirtyEditableConf = false)
        {
            _dotnetAvailable = LubanRunner.IsDotnetAvailable(LubanSettings.DotnetPath, out _resolvedDotnetPath);
            ReloadConfAndTables(preserveDirtyEditableConf);
        }

        private void ReloadConfAndTables(bool preserveDirtyEditableConf = false)
        {
            _cachedConfPath = LubanSettings.ConfPath;
            _confLoadError = null;
            _cachedTables.Clear();
            _cachedDataFiles.Clear();

            if (!string.IsNullOrEmpty(_cachedConfPath) && File.Exists(_cachedConfPath))
            {
                try
                {
                    _cachedConf = LubanConfModel.LoadFromFile(_cachedConfPath);
                    _cachedTables = LubanTablesWorkbookReader.ReadFromConf(_cachedConfPath, _cachedConf);
                    string dataDir = _cachedConf.ResolveDataDir(_cachedConfPath);
                    if (Directory.Exists(dataDir))
                    {
                        _cachedDataFiles = Directory.GetFiles(dataDir, "*.*", SearchOption.AllDirectories)
                            .Where(f => !Path.GetFileName(f).StartsWith("~$", StringComparison.Ordinal) &&
                                        !f.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                            .ToList();
                    }

                    if (!preserveDirtyEditableConf || !_editableConfDirty || _editableConf == null)
                    {
                        _editableConf = LubanConfModel.LoadFromFile(_cachedConfPath);
                        _editableConfDirty = false;
                    }
                }
                catch (Exception ex)
                {
                    _cachedConf = null;
                    _confLoadError = ex.Message;
                }
            }
            else
            {
                _cachedConf = null;
                if (!preserveDirtyEditableConf)
                {
                    _editableConf = null;
                    _editableConfDirty = false;
                }
            }
        }

        private void InitStyles()
        {
            if (_headerTitleStyle == null)
            {
                _headerTitleStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 16,
                };
            }

            if (_cardBoxStyle == null)
            {
                _cardBoxStyle = new GUIStyle("HelpBox")
                {
                    padding = new RectOffset(12, 12, 10, 10),
                };
            }

            if (_codePreviewStyle == null)
            {
                _codePreviewStyle = new GUIStyle(EditorStyles.textArea)
                {
                    wordWrap = true,
                    fontSize = 11,
                };
            }

            if (_logInfoStyle == null)
            {
                _logInfoStyle = new GUIStyle(EditorStyles.label)
                {
                    wordWrap = true,
                    richText = false,
                };
            }

            if (_logWarnStyle == null)
            {
                _logWarnStyle = new GUIStyle(_logInfoStyle);
                _logWarnStyle.normal.textColor = new Color(0.95f, 0.72f, 0.2f);
            }

            if (_logErrorStyle == null)
            {
                _logErrorStyle = new GUIStyle(_logInfoStyle);
                _logErrorStyle.normal.textColor = new Color(1f, 0.38f, 0.38f);
            }
        }

        private void OnGUI()
        {
            InitStyles();

            DrawTopHeaderBar();

            EditorGUILayout.Space(4);
            _activeTab = (TabPage)GUILayout.Toolbar((int)_activeTab, TabTitles, GUILayout.Height(26));
            EditorGUILayout.Space(6);

            using (new EditorGUI.DisabledScope(_isRunning || EditorApplication.isCompiling))
            using (var scroll = new EditorGUILayout.ScrollViewScope(_scrollPos))
            {
                _scrollPos = scroll.scrollPosition;
                switch (_activeTab)
                {
                    case TabPage.ExportConsole:
                        DrawExportConsoleTab();
                        break;
                    case TabPage.TablesBrowser:
                        DrawTablesBrowserTab();
                        break;
                    case TabPage.ConfEditor:
                        DrawConfEditorTab();
                        break;
                    case TabPage.LogsAndDiagnostics:
                        DrawLogsTab();
                        break;
                }
            }

            DrawBottomStatusBar();
        }

        private void DrawTopHeaderBar()
        {
            using (new EditorGUILayout.VerticalScope(_cardBoxStyle))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("F8Framework Luban 可视化导表工作台", _headerTitleStyle);
                    GUILayout.FlexibleSpace();

                    if (GUILayout.Button("刷新环境", GUILayout.Width(76), GUILayout.Height(22)))
                    {
                        RefreshEnvironmentAndWorkspace(preserveDirtyEditableConf: true);
                    }

                    if (GUILayout.Button("打开配置表目录", GUILayout.Width(108), GUILayout.Height(22)))
                    {
                        string dataDir = _cachedConf != null
                            ? _cachedConf.ResolveDataDir(LubanSettings.ConfPath)
                            : Path.GetDirectoryName(LubanSettings.ConfPath);
                        LubanWorkspaceInitializer.OpenFileOrDirectory(dataDir);
                    }

                    if (GUILayout.Button("打开数据输出目录", GUILayout.Width(116), GUILayout.Height(22)))
                    {
                        Directory.CreateDirectory(LubanSettings.DataOutputPath);
                        LubanWorkspaceInitializer.OpenFileOrDirectory(LubanSettings.DataOutputPath);
                    }
                }

                EditorGUILayout.Space(6);

                using (new EditorGUI.DisabledScope(_isRunning || EditorApplication.isCompiling))
                using (new EditorGUILayout.HorizontalScope())
                {
                    Color prevBg = GUI.backgroundColor;
                    GUI.backgroundColor = new Color(0.28f, 0.72f, 0.44f);
                    if (GUILayout.Button("一键导表 (代码 + 数据)", GUILayout.Height(32)))
                    {
                        RunExportAsync(LubanExportMode.CodeAndData);
                    }
                    GUI.backgroundColor = prevBg;

                    if (GUILayout.Button("仅导出数据", GUILayout.Width(110), GUILayout.Height(32)))
                    {
                        RunExportAsync(LubanExportMode.DataOnly);
                    }

                    if (GUILayout.Button("仅生成代码", GUILayout.Width(110), GUILayout.Height(32)))
                    {
                        RunExportAsync(LubanExportMode.CodeOnly);
                    }

                    if (GUILayout.Button("仅校验配置 (-f)", GUILayout.Width(120), GUILayout.Height(32)))
                    {
                        RunExportAsync(LubanExportMode.ValidateOnly);
                    }

                    if (EditorApplication.isPlaying)
                    {
                        GUI.backgroundColor = new Color(0.92f, 0.72f, 0.25f);
                        if (GUILayout.Button("运行中热重载", GUILayout.Width(110), GUILayout.Height(32)))
                        {
                            LubanDataTool.TryHotReloadInPlayMode();
                        }
                        GUI.backgroundColor = prevBg;
                    }
                }

                if (_isRunning)
                {
                    EditorGUILayout.Space(4);
                    EditorGUILayout.HelpBox(_runningStatusText, MessageType.Info);
                }
                else if (!File.Exists(LubanSettings.ConfPath))
                {
                    EditorGUILayout.Space(4);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.HelpBox(
                            $"未找到 luban.conf（{LubanSettings.ConfPath}）。你可以一键初始化标准 Luban 示例工程（含 DemoWorkSheet 与 LocalizedStrings）。",
                            MessageType.Warning);
                        if (GUILayout.Button("初始化示例工程", GUILayout.Width(130), GUILayout.Height(36)))
                        {
                            InitializeWorkspaceInteractive();
                        }
                    }
                }
                else if (!string.IsNullOrEmpty(_confLoadError))
                {
                    EditorGUILayout.Space(4);
                    EditorGUILayout.HelpBox("读取 luban.conf 失败：" + _confLoadError, MessageType.Error);
                }
            }
        }

        private void DrawExportConsoleTab()
        {
            // 1. 核心目标与格式
            using (new EditorGUILayout.VerticalScope(_cardBoxStyle))
            {
                EditorGUILayout.LabelField("导出目标与格式", EditorStyles.boldLabel);
                EditorGUILayout.Space(4);

                DrawTargetSelectorRow();

                using (new EditorGUILayout.HorizontalScope())
                {
                    List<string> codeTargets = new List<string>(LubanSettings.GetAvailableCodeTargets());
                    string currentCode = LubanSettings.CodeTarget;
                    if (!codeTargets.Contains(currentCode, StringComparer.OrdinalIgnoreCase))
                    {
                        codeTargets.Insert(0, currentCode);
                    }

                    int codeIdx = Mathf.Max(0, codeTargets.FindIndex(x => string.Equals(x, currentCode, StringComparison.OrdinalIgnoreCase)));
                    EditorGUILayout.LabelField("Code Target (-c)", GUILayout.Width(130));
                    int newCodeIdx = EditorGUILayout.Popup(codeIdx, codeTargets.ToArray());
                    if (newCodeIdx != codeIdx)
                    {
                        string nextCode = codeTargets[newCodeIdx];
                        LubanSettings.CodeTarget = nextCode;
                        if (string.Equals(nextCode, "cs-bin", StringComparison.OrdinalIgnoreCase))
                        {
                            LubanSettings.DataTarget = "bin";
                        }
                        else if (nextCode.IndexOf("json", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            LubanSettings.DataTarget = "json";
                        }
                    }

                    GUILayout.Space(12);

                    List<string> dataTargets = new List<string>(LubanSettings.PresetDataTargets);
                    string currentData = LubanSettings.DataTarget;
                    if (!dataTargets.Contains(currentData, StringComparer.OrdinalIgnoreCase))
                    {
                        dataTargets.Insert(0, currentData);
                    }

                    int dataIdx = Mathf.Max(0, dataTargets.FindIndex(x => string.Equals(x, currentData, StringComparison.OrdinalIgnoreCase)));
                    EditorGUILayout.LabelField("Data Target (-d)", GUILayout.Width(120));
                    int newDataIdx = EditorGUILayout.Popup(dataIdx, dataTargets.ToArray());
                    if (newDataIdx != dataIdx)
                    {
                        LubanSettings.DataTarget = dataTargets[newDataIdx];
                    }
                }
            }

            EditorGUILayout.Space(6);

            // 2. 路径设置
            using (new EditorGUILayout.VerticalScope(_cardBoxStyle))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("工程路径配置", EditorStyles.boldLabel);
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("恢复默认路径与参数", GUILayout.Width(140)))
                    {
                        if (EditorUtility.DisplayDialog("恢复默认设置", "确定将 Luban 导表路径和参数重置为框架默认值吗？", "确定", "取消"))
                        {
                            LubanSettings.ResetToDefaults();
                            ReloadConfAndTables();
                        }
                    }
                }

                EditorGUILayout.Space(4);

                LubanSettings.ConfPath = DrawFilePickerRow(
                    "luban.conf 路径",
                    LubanSettings.ConfPath,
                    "选择 luban.conf",
                    "conf");

                LubanSettings.CodeOutputPath = DrawFolderPickerRow(
                    "代码输出目录",
                    LubanSettings.CodeOutputPath,
                    "选择 C# 代码输出目录");

                LubanSettings.DataOutputPath = DrawFolderPickerRow(
                    "数据输出目录",
                    LubanSettings.DataOutputPath,
                    "选择导表数据输出目录");

                LubanSettings.LubanDllPath = DrawFilePickerRow(
                    "Luban.dll 路径",
                    LubanSettings.LubanDllPath,
                    "选择 Luban.dll",
                    "dll");

                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("dotnet 命令/路径", GUILayout.Width(130));
                    LubanSettings.DotnetPath = EditorGUILayout.TextField(LubanSettings.DotnetPath);
                    if (GUILayout.Button("检测", GUILayout.Width(60)))
                    {
                        _dotnetAvailable = LubanRunner.IsDotnetAvailable(LubanSettings.DotnetPath, out _resolvedDotnetPath);
                    }
                }

                if (_dotnetAvailable == false)
                {
                    string exeFallback = Path.Combine(Path.GetDirectoryName(LubanSettings.LubanDllPath) ?? string.Empty, "Luban.exe");
                    if (Application.platform == RuntimePlatform.WindowsEditor && File.Exists(exeFallback))
                    {
                        EditorGUILayout.HelpBox("未在 PATH 中检测到 dotnet，Windows 下将自动回退使用内置 Luban.exe（若运行失败请安装 .NET 8 Runtime）。", MessageType.Warning);
                    }
                    else
                    {
                        EditorGUILayout.HelpBox("未检测到可用的 dotnet 运行时，请安装 .NET 8+ SDK/Runtime 或填写正确的 dotnet 路径。", MessageType.Error);
                    }
                }
            }

            EditorGUILayout.Space(6);

            // 3. F8 框架集成
            using (new EditorGUILayout.VerticalScope(_cardBoxStyle))
            {
                EditorGUILayout.LabelField("F8 框架集成", EditorStyles.boldLabel);
                EditorGUILayout.Space(4);

                LubanSettings.Enabled = EditorGUILayout.ToggleLeft("构建流水线（F8Run / F5打包 / 热更新）前自动执行 Luban 导表", LubanSettings.Enabled);
                LubanSettings.BatchLoadEnabled = EditorGUILayout.ToggleLeft("配置表使用同 AB 批量加载（构建时合入单个 _batch AssetBundle）", LubanSettings.BatchLoadEnabled);
                LubanSettings.AutoGenerateDataManager = EditorGUILayout.ToggleLeft("导表后自动生成 F8DataManager.cs 与 ILocalizationItem 适配", LubanSettings.AutoGenerateDataManager);

                if (LubanSettings.AutoGenerateDataManager)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField("本地化表名匹配", GUILayout.Width(130));
                        LubanSettings.LocalizationTableName = EditorGUILayout.TextField(LubanSettings.LocalizationTableName);
                    }
                }

                if (LubanSettings.BatchLoadEnabled &&
                    !F8Framework.Core.Editor.ABBuildTool.TryGetConfigBatchAssetBundleName(
                        LubanSettings.DataOutputPath,
                        out _,
                        out string batchError))
                {
                    EditorGUILayout.HelpBox(batchError, MessageType.Error);
                }
            }

            EditorGUILayout.Space(6);

            // 4. 高级 CLI 参数
            using (new EditorGUILayout.VerticalScope(_cardBoxStyle))
            {
                _showAdvancedOptions = EditorGUILayout.Foldout(_showAdvancedOptions, "高级命令行参数（替代手动修改 bat）", true, EditorStyles.foldoutHeader);
                if (_showAdvancedOptions)
                {
                    EditorGUILayout.Space(4);
                    LubanSettings.ValidationFailAsError = EditorGUILayout.ToggleLeft("校验失败视为错误 (--validationFailAsError)", LubanSettings.ValidationFailAsError);
                    LubanSettings.ForceLoadTableDatas = EditorGUILayout.ToggleLeft("强制加载并校验所有表数据 (-f)", LubanSettings.ForceLoadTableDatas);
                    LubanSettings.Verbose = EditorGUILayout.ToggleLeft("输出详细调试日志 (-v)", LubanSettings.Verbose);

                    EditorGUILayout.Space(4);
                    LubanSettings.IncludeTag = EditorGUILayout.TextField("包含标签 (-i，逗号分隔)", LubanSettings.IncludeTag);
                    LubanSettings.ExcludeTag = EditorGUILayout.TextField("排除标签 (-e，逗号分隔)", LubanSettings.ExcludeTag);
                    LubanSettings.OutputTables = EditorGUILayout.TextField("仅导出指定表 (-o，逗号分隔)", LubanSettings.OutputTables);
                    LubanSettings.Variant = EditorGUILayout.TextField("字段变体 (--variant)", LubanSettings.Variant);
                    LubanSettings.TimeZone = EditorGUILayout.TextField("时区 (--timeZone)", LubanSettings.TimeZone);
                    LubanSettings.CustomTemplateDir = DrawFolderPickerRow(
                        "自定义模板目录",
                        LubanSettings.CustomTemplateDir,
                        "选择自定义 Scriban 模板目录");

                    EditorGUILayout.LabelField("附加 -x 参数（每行一条，例如 namingConvention.bean=PascalCase）");
                    LubanSettings.ExtraXArgs = EditorGUILayout.TextArea(LubanSettings.ExtraXArgs, GUILayout.MinHeight(46));
                }
            }

            EditorGUILayout.Space(6);

            // 5. 命令行预览与导出脚本
            using (new EditorGUILayout.VerticalScope(_cardBoxStyle))
            {
                _showCommandPreview = EditorGUILayout.Foldout(_showCommandPreview, "等效 CLI 命令预览", true, EditorStyles.foldoutHeader);
                if (_showCommandPreview)
                {
                    string cmd = LubanRunner.BuildCommandPreview(LubanRunRequest.FromSettings());
                    EditorGUILayout.TextArea(cmd, _codePreviewStyle, GUILayout.MinHeight(48));
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.FlexibleSpace();
                        if (GUILayout.Button("复制命令", GUILayout.Width(90)))
                        {
                            EditorGUIUtility.systemCopyBuffer = cmd;
                            ShowNotification(new GUIContent("已复制 CLI 命令"));
                        }
                    }
                }
            }
        }

        private void DrawTargetSelectorRow()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Target (-t)", GUILayout.Width(130));
                if (_cachedConf != null && _cachedConf.Targets.Count > 0)
                {
                    List<string> targetNames = _cachedConf.Targets
                        .Select(t => t.Name)
                        .Where(n => !string.IsNullOrWhiteSpace(n))
                        .ToList();
                    string current = LubanSettings.Target;
                    if (!targetNames.Contains(current, StringComparer.OrdinalIgnoreCase))
                    {
                        targetNames.Add(current);
                    }

                    int idx = Mathf.Max(0, targetNames.FindIndex(x => string.Equals(x, current, StringComparison.OrdinalIgnoreCase)));
                    int newIdx = EditorGUILayout.Popup(idx, targetNames.ToArray());
                    if (newIdx != idx)
                    {
                        LubanSettings.Target = targetNames[newIdx];
                    }
                }
                else
                {
                    LubanSettings.Target = EditorGUILayout.TextField(LubanSettings.Target);
                }

                LubanTargetConfig activeTarget = _cachedConf?.FindTarget(LubanSettings.Target);
                if (activeTarget != null)
                {
                    EditorGUILayout.LabelField(
                        $"Manager: {activeTarget.Manager}  |  TopModule: {activeTarget.TopModule}  |  Groups: {string.Join(",", activeTarget.Groups)}",
                        EditorStyles.miniLabel);
                }
            }
        }

        private void DrawTablesBrowserTab()
        {
            using (new EditorGUILayout.VerticalScope(_cardBoxStyle))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("配置表与数据文件", EditorStyles.boldLabel);
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("重新扫描", GUILayout.Width(80)))
                    {
                        ReloadConfAndTables(preserveDirtyEditableConf: true);
                    }
                }

                EditorGUILayout.Space(4);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("搜索过滤", GUILayout.Width(65));
                    _tableSearchFilter = EditorGUILayout.TextField(_tableSearchFilter);
                    if (GUILayout.Button("清空", GUILayout.Width(50)))
                    {
                        _tableSearchFilter = string.Empty;
                    }
                }
            }

            EditorGUILayout.Space(6);

            string confDir = Path.GetDirectoryName(LubanSettings.ConfPath) ?? string.Empty;
            string dataDir = _cachedConf != null ? _cachedConf.ResolveDataDir(LubanSettings.ConfPath) : confDir;

            using (new EditorGUILayout.VerticalScope(_cardBoxStyle))
            {
                EditorGUILayout.LabelField($"已注册配置表（共 {_cachedTables.Count} 张）", EditorStyles.boldLabel);
                if (_cachedTables.Count == 0)
                {
                    EditorGUILayout.HelpBox("未在 __tables__.xlsx 中检测到表定义（如果使用 XML Schema 定义表，可在下方文件列表直接打开查看）。", MessageType.Info);
                }
                else
                {
                    foreach (LubanTableDefinitionEntry table in _cachedTables)
                    {
                        if (!MatchesFilter(table.FullName, table.ValueType, table.Input, table.Comment))
                        {
                            continue;
                        }

                        using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                        {
                            using (new EditorGUILayout.VerticalScope())
                            {
                                string modeText = string.IsNullOrEmpty(table.Mode) ? "map" : table.Mode;
                                string groupText = string.IsNullOrEmpty(table.Group) ? "all" : table.Group;
                                EditorGUILayout.LabelField(
                                    $"{table.FullName}  [{table.ValueType}]  (mode:{modeText}, group:{groupText})",
                                    EditorStyles.boldLabel);
                                EditorGUILayout.LabelField(
                                    $"输入: {table.Input}" + (string.IsNullOrEmpty(table.Comment) ? string.Empty : $"  |  {table.Comment}"),
                                    EditorStyles.miniLabel);
                            }

                            GUILayout.FlexibleSpace();
                            string firstInputFile = ExtractFirstExcelPath(dataDir, table.Input);
                            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(firstInputFile) || !File.Exists(firstInputFile)))
                            {
                                if (GUILayout.Button("打开表格", GUILayout.Width(72), GUILayout.Height(24)))
                                {
                                    LubanWorkspaceInitializer.OpenFileOrDirectory(firstInputFile);
                                }
                            }

                            if (GUILayout.Button("仅导此表", GUILayout.Width(72), GUILayout.Height(24)))
                            {
                                RunExportAsync(LubanExportMode.CodeAndData, table.FullName);
                            }
                        }
                    }
                }
            }

            EditorGUILayout.Space(6);

            using (new EditorGUILayout.VerticalScope(_cardBoxStyle))
            {
                EditorGUILayout.LabelField($"数据目录文件（{dataDir}）", EditorStyles.boldLabel);
                if (_cachedDataFiles.Count == 0)
                {
                    EditorGUILayout.LabelField("目录下暂无数据文件", EditorStyles.miniLabel);
                }
                else
                {
                    foreach (string file in _cachedDataFiles)
                    {
                        string fileName = Path.GetFileName(file);
                        if (!MatchesFilter(fileName, file))
                        {
                            continue;
                        }

                        using (new EditorGUILayout.HorizontalScope())
                        {
                            string relative = file.StartsWith(dataDir, StringComparison.OrdinalIgnoreCase)
                                ? file.Substring(dataDir.Length).TrimStart('/', '\\')
                                : fileName;
                            EditorGUILayout.LabelField(relative);
                            if (GUILayout.Button("打开", GUILayout.Width(54)))
                            {
                                LubanWorkspaceInitializer.OpenFileOrDirectory(file);
                            }
                            if (GUILayout.Button("定位", GUILayout.Width(54)))
                            {
                                LubanWorkspaceInitializer.RevealInFinder(file);
                            }
                        }
                    }
                }
            }
        }

        private void DrawConfEditorTab()
        {
            if (_editableConf == null)
            {
                using (new EditorGUILayout.VerticalScope(_cardBoxStyle))
                {
                    EditorGUILayout.HelpBox("当前没有可编辑的 luban.conf 文件。请先设置有效的 luban.conf 路径或初始化示例工程。", MessageType.Warning);
                    if (GUILayout.Button("初始化示例工程", GUILayout.Width(140), GUILayout.Height(28)))
                    {
                        InitializeWorkspaceInteractive();
                    }
                }
                return;
            }

            using (new EditorGUILayout.VerticalScope(_cardBoxStyle))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("luban.conf 可视化编辑器", EditorStyles.boldLabel);
                    if (_editableConfDirty)
                    {
                        EditorGUILayout.LabelField("* 未保存", EditorStyles.miniBoldLabel);
                    }
                    GUILayout.FlexibleSpace();

                    if (GUILayout.Button("重新加载", GUILayout.Width(80)))
                    {
                        ReloadConfAndTables(preserveDirtyEditableConf: false);
                        GUI.FocusControl(null);
                    }

                    if (GUILayout.Button("重置为默认模板", GUILayout.Width(112)))
                    {
                        if (EditorUtility.DisplayDialog("重置 luban.conf", "确定将编辑区重置为默认 luban.conf 模板吗？（点击保存后写入文件）", "确定", "取消"))
                        {
                            _editableConf = LubanConfModel.CreateDefault();
                            _editableConfDirty = true;
                        }
                    }

                    Color prev = GUI.backgroundColor;
                    GUI.backgroundColor = _editableConfDirty ? new Color(0.28f, 0.72f, 0.44f) : prev;
                    if (GUILayout.Button("保存 luban.conf", GUILayout.Width(116)))
                    {
                        _editableConf.SaveToFile(LubanSettings.ConfPath);
                        _editableConfDirty = false;
                        ReloadConfAndTables(preserveDirtyEditableConf: false);
                        ShowNotification(new GUIContent("已保存 luban.conf"));
                    }
                    GUI.backgroundColor = prev;
                }

                EditorGUILayout.Space(6);
                EditorGUI.BeginChangeCheck();
                _editableConf.DataDir = EditorGUILayout.TextField("dataDir（数据根目录）", _editableConf.DataDir);
                if (EditorGUI.EndChangeCheck())
                {
                    _editableConfDirty = true;
                }
            }

            EditorGUILayout.Space(6);
            DrawConfGroupsSection();
            EditorGUILayout.Space(6);
            DrawConfSchemaFilesSection();
            EditorGUILayout.Space(6);
            DrawConfTargetsSection();
            EditorGUILayout.Space(6);
            DrawConfXArgsSection();
        }

        private void DrawConfGroupsSection()
        {
            using (new EditorGUILayout.VerticalScope(_cardBoxStyle))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("Groups（分组）", EditorStyles.boldLabel);
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("+ 添加分组", GUILayout.Width(88)))
                    {
                        _editableConf.Groups.Add(new LubanGroupConfig { Names = new List<string> { "c" }, Default = true });
                        _editableConfDirty = true;
                    }
                }

                for (int i = 0; i < _editableConf.Groups.Count; i++)
                {
                    LubanGroupConfig group = _editableConf.Groups[i];
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUI.BeginChangeCheck();
                        string joined = EditorGUILayout.TextField("名称（逗号分隔）", string.Join(",", group.Names));
                        bool isDefault = EditorGUILayout.ToggleLeft("默认启用", group.Default, GUILayout.Width(80));
                        if (EditorGUI.EndChangeCheck())
                        {
                            group.Names = joined.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                                .Select(s => s.Trim())
                                .Where(s => !string.IsNullOrEmpty(s))
                                .ToList();
                            group.Default = isDefault;
                            _editableConfDirty = true;
                        }

                        if (GUILayout.Button("删除", GUILayout.Width(50)))
                        {
                            _editableConf.Groups.RemoveAt(i);
                            _editableConfDirty = true;
                            break;
                        }
                    }
                }
            }
        }

        private void DrawConfSchemaFilesSection()
        {
            using (new EditorGUILayout.VerticalScope(_cardBoxStyle))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("SchemaFiles（定义文件）", EditorStyles.boldLabel);
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("+ 添加定义", GUILayout.Width(88)))
                    {
                        _editableConf.SchemaFiles.Add(new LubanSchemaFileConfig { FileName = string.Empty, Type = "table" });
                        _editableConfDirty = true;
                    }
                }

                string[] schemaTypes = { "", "table", "bean", "enum" };
                for (int i = 0; i < _editableConf.SchemaFiles.Count; i++)
                {
                    LubanSchemaFileConfig schema = _editableConf.SchemaFiles[i];
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUI.BeginChangeCheck();
                        schema.FileName = EditorGUILayout.TextField(schema.FileName);
                        int typeIdx = Mathf.Max(0, Array.IndexOf(schemaTypes, schema.Type ?? string.Empty));
                        int newTypeIdx = EditorGUILayout.Popup(typeIdx, new[] { "(目录/XML)", "table", "bean", "enum" }, GUILayout.Width(100));
                        if (EditorGUI.EndChangeCheck())
                        {
                            schema.Type = schemaTypes[newTypeIdx];
                            _editableConfDirty = true;
                        }

                        if (GUILayout.Button("删除", GUILayout.Width(50)))
                        {
                            _editableConf.SchemaFiles.RemoveAt(i);
                            _editableConfDirty = true;
                            break;
                        }
                    }
                }
            }
        }

        private void DrawConfTargetsSection()
        {
            using (new EditorGUILayout.VerticalScope(_cardBoxStyle))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("Targets（导出目标）", EditorStyles.boldLabel);
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("+ 添加目标", GUILayout.Width(88)))
                    {
                        _editableConf.Targets.Add(new LubanTargetConfig
                        {
                            Name = "custom",
                            Manager = "Tables",
                            Groups = new List<string> { "c" },
                            TopModule = "cfg",
                        });
                        _editableConfDirty = true;
                    }
                }

                for (int i = 0; i < _editableConf.Targets.Count; i++)
                {
                    LubanTargetConfig target = _editableConf.Targets[i];
                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                    {
                        EditorGUI.BeginChangeCheck();
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            target.Name = EditorGUILayout.TextField("Name", target.Name);
                            target.Manager = EditorGUILayout.TextField("Manager", target.Manager);
                            if (GUILayout.Button("删除", GUILayout.Width(50)))
                            {
                                _editableConf.Targets.RemoveAt(i);
                                _editableConfDirty = true;
                                break;
                            }
                        }

                        using (new EditorGUILayout.HorizontalScope())
                        {
                            target.TopModule = EditorGUILayout.TextField("TopModule", target.TopModule);
                            string groupsStr = EditorGUILayout.TextField("Groups（逗号分隔）", string.Join(",", target.Groups));
                            target.Groups = groupsStr.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                                .Select(s => s.Trim())
                                .Where(s => !string.IsNullOrEmpty(s))
                                .ToList();
                        }

                        if (EditorGUI.EndChangeCheck())
                        {
                            _editableConfDirty = true;
                        }
                    }
                }
            }
        }

        private void DrawConfXArgsSection()
        {
            using (new EditorGUILayout.VerticalScope(_cardBoxStyle))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("xargs（全局解析参数）", EditorStyles.boldLabel);
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("+ 添加参数", GUILayout.Width(88)))
                    {
                        _editableConf.XArgs.Add(string.Empty);
                        _editableConfDirty = true;
                    }
                }

                for (int i = 0; i < _editableConf.XArgs.Count; i++)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUI.BeginChangeCheck();
                        _editableConf.XArgs[i] = EditorGUILayout.TextField(_editableConf.XArgs[i]);
                        if (EditorGUI.EndChangeCheck())
                        {
                            _editableConfDirty = true;
                        }

                        if (GUILayout.Button("删除", GUILayout.Width(50)))
                        {
                            _editableConf.XArgs.RemoveAt(i);
                            _editableConfDirty = true;
                            break;
                        }
                    }
                }
            }
        }

        private void DrawLogsTab()
        {
            using (new EditorGUILayout.VerticalScope(_cardBoxStyle))
            {
                if (_lastResult == null)
                {
                    EditorGUILayout.HelpBox("尚未在本次会话中执行过 Luban 导表。点击上方按钮即可开始导出或校验。", MessageType.Info);
                    return;
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    string status = _lastResult.Success ? "执行成功" : $"执行失败 (ExitCode={_lastResult.ExitCode})";
                    EditorGUILayout.LabelField($"{status}  |  耗时: {_lastResult.DurationSeconds:F2}s  |  日志数: {_lastResult.Logs.Count}", EditorStyles.boldLabel);
                    GUILayout.FlexibleSpace();
                    _logErrorsAndWarningsOnly = EditorGUILayout.ToggleLeft("仅显示警告/错误", _logErrorsAndWarningsOnly, GUILayout.Width(120));
                    if (GUILayout.Button("复制全部日志", GUILayout.Width(96)))
                    {
                        StringBuilder sb = new StringBuilder();
                        sb.AppendLine(_lastResult.CommandLine);
                        foreach (LubanLogEntry entry in _lastResult.Logs)
                        {
                            sb.AppendLine(entry.Message);
                        }
                        EditorGUIUtility.systemCopyBuffer = sb.ToString();
                        ShowNotification(new GUIContent("已复制执行日志"));
                    }
                }

                EditorGUILayout.Space(4);
                _logSearch = EditorGUILayout.TextField("搜索日志", _logSearch);
            }

            if (_lastResult == null)
            {
                return;
            }

            EditorGUILayout.Space(6);
            using (new EditorGUILayout.VerticalScope(_cardBoxStyle))
            {
                foreach (LubanLogEntry entry in _lastResult.Logs)
                {
                    if (_logErrorsAndWarningsOnly && entry.Severity == LubanLogSeverity.Info)
                    {
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(_logSearch) &&
                        entry.Message.IndexOf(_logSearch, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    GUIStyle style = entry.Severity == LubanLogSeverity.Error
                        ? _logErrorStyle
                        : entry.Severity == LubanLogSeverity.Warning
                            ? _logWarnStyle
                            : _logInfoStyle;
                    EditorGUILayout.SelectableLabel(entry.Message, style, GUILayout.Height(Mathf.Max(18f, style.CalcHeight(new GUIContent(entry.Message), Mathf.Max(300f, position.width - 60f)))));
                }
            }
        }

        private void DrawBottomStatusBar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                string envText = _dotnetAvailable == true ? "dotnet: 就绪" : "dotnet: 未检测到";
                GUILayout.Label($"{envText}  |  Target: {LubanSettings.Target}  |  Code: {LubanSettings.CodeTarget}  |  Data: {LubanSettings.DataTarget}", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                if (_lastResult != null)
                {
                    string summary = _lastResult.Success
                        ? $"上次结果: 成功 ({_lastResult.DurationSeconds:F2}s)"
                        : $"上次结果: 失败 (Exit {_lastResult.ExitCode})";
                    GUILayout.Label(summary, EditorStyles.miniLabel);
                }
            }
        }

        private string DrawFilePickerRow(string label, string value, string title, string extension)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(label, GUILayout.Width(130));
                string updated = EditorGUILayout.TextField(value);
                if (GUILayout.Button("浏览", GUILayout.Width(54)))
                {
                    string dir = !string.IsNullOrEmpty(value) && File.Exists(value)
                        ? Path.GetDirectoryName(value)
                        : LubanSettings.ProjectRoot;
                    string selected = EditorUtility.OpenFilePanel(title, dir, extension);
                    if (!string.IsNullOrEmpty(selected))
                    {
                        updated = selected;
                    }
                }
                if (GUILayout.Button("打开", GUILayout.Width(54)))
                {
                    LubanWorkspaceInitializer.OpenFileOrDirectory(updated);
                }
                return updated;
            }
        }

        private string DrawFolderPickerRow(string label, string value, string title)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(label, GUILayout.Width(130));
                string updated = EditorGUILayout.TextField(value);
                if (GUILayout.Button("浏览", GUILayout.Width(54)))
                {
                    string dir = !string.IsNullOrEmpty(value) && Directory.Exists(value)
                        ? value
                        : LubanSettings.ProjectRoot;
                    string selected = EditorUtility.OpenFolderPanel(title, dir, string.Empty);
                    if (!string.IsNullOrEmpty(selected))
                    {
                        updated = selected;
                    }
                }
                if (GUILayout.Button("打开", GUILayout.Width(54)))
                {
                    LubanWorkspaceInitializer.OpenFileOrDirectory(updated);
                }
                return updated;
            }
        }

        private void InitializeWorkspaceInteractive()
        {
            string confPath = LubanSettings.ConfPath;
            string targetDir = Path.GetDirectoryName(confPath);
            if (string.IsNullOrEmpty(targetDir))
            {
                targetDir = LubanSettings.DefaultWorkspacePath;
                LubanSettings.ConfPath = Path.Combine(targetDir, "luban.conf");
            }

            LubanWorkspaceInitializer.CreateSampleWorkspace(targetDir, overwriteExisting: false);
            ReloadConfAndTables(preserveDirtyEditableConf: false);
            ShowNotification(new GUIContent("已初始化 Luban 示例工程"));
        }

        private async void RunExportAsync(LubanExportMode mode, string overrideOutputTables = null)
        {
            if (_isRunning)
            {
                return;
            }

            LubanSettings.EnsureDefaults();
            if (LubanWorkspaceInitializer.EnsureWorkspaceExists(LubanSettings.ConfPath, out bool created) && created)
            {
                LogF8.LogConfig("未检测到 luban.conf，已自动初始化 Luban 示例工程：" + LubanSettings.ConfPath);
                ReloadConfAndTables(preserveDirtyEditableConf: false);
            }

            if (_editableConfDirty && _editableConf != null &&
                EditorUtility.DisplayDialog("检测到未保存的 luban.conf 修改", "是否先保存你在编辑器中修改的 luban.conf 再执行导表？", "保存并导表", "直接导表"))
            {
                _editableConf.SaveToFile(LubanSettings.ConfPath);
                _editableConfDirty = false;
                ReloadConfAndTables(preserveDirtyEditableConf: false);
            }

            LubanRunRequest request = LubanRunRequest.FromSettings(mode);
            if (!string.IsNullOrWhiteSpace(overrideOutputTables))
            {
                request.OutputTables = overrideOutputTables;
            }

            _isRunning = true;
            _runningStatusText = $"正在执行 Luban（Target={request.Target}, Code={request.CodeTarget}, Data={request.DataTarget}）...";
            Repaint();

            LubanRunResult result = null;
            try
            {
                result = await Task.Run(() => LubanRunner.Execute(request));
            }
            catch (Exception ex)
            {
                result = new LubanRunResult
                {
                    Success = false,
                    ExitCode = -1,
                    ErrorMessage = ex.Message,
                };
                result.Logs.Add(new LubanLogEntry
                {
                    Severity = LubanLogSeverity.Error,
                    Message = ex.ToString(),
                });
            }
            finally
            {
                _isRunning = false;
                _runningStatusText = string.Empty;
            }

            _lastResult = result;
            LubanDataTool.RecordLastResult(result);
            if (result.Success)
            {
                LogF8.LogConfig(
                    $"<color=green>Luban 导表成功！</color>耗时 {result.DurationSeconds:F2}s，代码文件 {result.GeneratedCodeFiles.Count} 个，数据文件 {result.GeneratedDataFiles.Count} 个");
                AssetDatabase.Refresh();
                if (EditorApplication.isPlaying && result.DataUpdated)
                {
                    LubanDataTool.TryHotReloadInPlayMode();
                }

                ShowNotification(new GUIContent($"导表成功 ({result.DurationSeconds:F2}s)"));
            }
            else
            {
                LogF8.LogError(result.ErrorMessage ?? "Luban 导表失败，请检查执行日志。");
                _activeTab = TabPage.LogsAndDiagnostics;
                ShowNotification(new GUIContent("导表失败，请查看日志"));
            }

            ReloadConfAndTables(preserveDirtyEditableConf: true);
            Repaint();
        }

        private bool MatchesFilter(params string[] fields)
        {
            if (string.IsNullOrWhiteSpace(_tableSearchFilter))
            {
                return true;
            }

            foreach (string field in fields)
            {
                if (!string.IsNullOrEmpty(field) &&
                    field.IndexOf(_tableSearchFilter, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static string ExtractFirstExcelPath(string dataDir, string input)
        {
            if (string.IsNullOrWhiteSpace(dataDir) || string.IsNullOrWhiteSpace(input))
            {
                return null;
            }

            string first = input.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)[0].Trim();
            int atIndex = first.IndexOf('@');
            string relativeFile = atIndex >= 0 ? first.Substring(atIndex + 1).Trim() : first;
            return Path.GetFullPath(Path.Combine(dataDir, relativeFile));
        }
    }
}
