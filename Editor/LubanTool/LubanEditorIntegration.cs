using System;
using System.IO;
using F8Framework.Core;
using F8Framework.Core.Editor;
using F8Framework.LubanConfig;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace F8Framework.LubanConfig.Editor
{
    public static class LubanEditorMenus
    {
        [InitializeOnLoadMethod]
        private static void RegisterLubanDataSourceInEditor()
        {
            ConfigDataSourceRegistry.Register(new LubanConfigDataSource());
        }

        [MenuItem("开发工具/Luban 导表工具 _F7", false, 101)]
        private static void OpenLubanWindow()
        {
            LubanToolWindow.OpenWindow();
        }

        [MenuItem("开发工具/2: Luban导表-F8", false, 205)]
        private static void ExportLubanMenu()
        {
            LubanDataTool.ExportWithPipeline();
        }
    }

    public sealed class LubanBuildPipelineContributor : IF8BuildPipelineContributor
    {
        public int Order => 100;

        public void Configure(F8EditorPipelineBuilder builder, F8BuildRequest request)
        {
            if (!LubanSettings.Enabled)
            {
                return;
            }

            builder.Add(
                LubanPipelineStepIds.Generate,
                F8BuildPipelineOrder.ConfigurationGenerate,
                "执行 Luban 导表与代码生成");
            builder.Add(
                LubanPipelineStepIds.Refresh,
                F8BuildPipelineOrder.ConfigurationSerialize,
                "刷新 Luban 配置资源");
        }
    }

    public sealed class LubanBuildCommandLineConfigurator : IF8BuildCommandLineConfigurator
    {
        public int Order => 100;

        public void Apply(string[] arguments)
        {
            LubanSettings.ApplyCommandLineArguments(arguments);
        }
    }

    public sealed class LubanBuildSettingsSection : IF8BuildSettingsSection
    {
        private static readonly GUILayoutOption ButtonWidth = GUILayout.Width(110);
        private static readonly GUILayoutOption ButtonHeight = GUILayout.Height(20);

        public int Order => 100;

        public void DrawGUI()
        {
            LubanSettings.EnsureDefaults();

            GUILayout.Space(5);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("【Luban 配置数据】",
                    new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 16 });
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("打开 Luban 可视化工具", GUILayout.Width(160), ButtonHeight))
                {
                    LubanToolWindow.OpenWindow();
                }

                if (GUILayout.Button("立即导表", GUILayout.Width(80), ButtonHeight))
                {
                    LubanDataTool.ExportWithPipeline();
                }
            }

            GUILayout.Space(8);

            LubanSettings.Enabled = EditorGUILayout.ToggleLeft(
                "构建前自动执行 Luban 导表",
                LubanSettings.Enabled);

            LubanSettings.BatchLoadEnabled = EditorGUILayout.ToggleLeft(
                "配置表使用同 AB 批量加载",
                LubanSettings.BatchLoadEnabled);

            if (LubanSettings.BatchLoadEnabled)
            {
                EditorGUILayout.HelpBox(
                    "构建时会把导表数据目录中的配置文件归入同一个 AB，运行时执行 1 次 AB 加载、1 次 LoadAllAssetsAsync。导表数据目录需要位于 Assets/AssetBundles 下。",
                    MessageType.Info);
                if (!ABBuildTool.TryGetConfigBatchAssetBundleName(
                        LubanSettings.DataOutputPath,
                        out _,
                        out string batchLoadError))
                {
                    EditorGUILayout.HelpBox(batchLoadError, MessageType.Error);
                }
            }

            GUILayout.Space(6);
            if (!LubanSettings.Enabled)
            {
                EditorGUILayout.HelpBox(
                    "已关闭构建前自动 Luban 导表；F8Run、Player 或热更新构建将跳过 Luban 步骤。",
                    MessageType.Info);
                GUILayout.Space(5);
                GUILayout.Box(string.Empty, GUILayout.Height(2), GUILayout.ExpandWidth(true));
                GUILayout.Space(5);
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("选择 luban.conf", ButtonWidth, ButtonHeight))
                {
                    string startDir = File.Exists(LubanSettings.ConfPath)
                        ? Path.GetDirectoryName(LubanSettings.ConfPath)
                        : LubanSettings.ProjectRoot;
                    string selected = EditorUtility.OpenFilePanel("选择 luban.conf", startDir, "conf");
                    if (!string.IsNullOrEmpty(selected))
                    {
                        LubanSettings.ConfPath = selected;
                    }
                }

                DrawPath(LubanSettings.ConfPath, "未设置 luban.conf");
            }

            GUILayout.Space(6);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("设置数据输出目录", ButtonWidth, ButtonHeight))
                {
                    string selectedPath = EditorUtility.OpenFolderPanel(
                        "设置 Luban 导出数据目录（仅替换配置数据文件）",
                        LubanSettings.DataOutputPath,
                        string.Empty);
                    if (!string.IsNullOrEmpty(selectedPath))
                    {
                        LubanSettings.DataOutputPath = selectedPath;
                    }
                }

                DrawPath(LubanSettings.DataOutputPath, "未设置数据输出目录");
            }

            GUILayout.Space(6);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(
                    $"Target: {LubanSettings.Target}   |   Code: {LubanSettings.CodeTarget}   |   Data: {LubanSettings.DataTarget}",
                    EditorStyles.miniLabel);
            }

            GUILayout.Space(5);
            GUILayout.Box(string.Empty, GUILayout.Height(2), GUILayout.ExpandWidth(true));
            GUILayout.Space(5);
        }

        private static void DrawPath(string path, string warning)
        {
            if (string.IsNullOrEmpty(path))
            {
                EditorGUILayout.HelpBox(warning, MessageType.Warning);
            }
            else
            {
                GUILayout.Label(path);
            }
        }
    }

    public static class LubanPipelineStepIds
    {
        public const string Generate = "f8.luban.generate";
        public const string Refresh = "f8.luban.refresh";
    }

    internal sealed class LubanGenerateStep : IF8EditorPipelineStep
    {
        public string Id => LubanPipelineStepIds.Generate;

        public F8EditorPipelineStepResult Execute(F8EditorPipelineContext context)
        {
            LubanRunResult result = LubanDataTool.Export(
                LubanExportMode.CodeAndData,
                refreshAssets: false);
            if (!result.Success)
            {
                throw new BuildFailedException(result.ErrorMessage ?? "Luban 导表失败。");
            }

            return result.CodeChanged
                ? F8EditorPipelineStepResult.RequestScriptReload
                : F8EditorPipelineStepResult.Completed;
        }
    }

    internal sealed class LubanRefreshStep : IF8EditorPipelineStep
    {
        public string Id => LubanPipelineStepIds.Refresh;

        public F8EditorPipelineStepResult Execute(F8EditorPipelineContext context)
        {
            AssetDatabase.Refresh();
            return F8EditorPipelineStepResult.Completed;
        }
    }
}
