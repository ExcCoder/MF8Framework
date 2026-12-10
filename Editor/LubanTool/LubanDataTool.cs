using System;
using F8Framework.Core;
using F8Framework.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace F8Framework.LubanConfig.Editor
{
    public static class LubanDataTool
    {
        public static LubanRunResult LastResult { get; private set; }

        internal static void RecordLastResult(LubanRunResult result)
        {
            LastResult = result;
        }

        public static void ExportWithPipeline()
        {
            LubanSettings.EnsureDefaults();
            F8EditorPipelineBuilder builder = new F8EditorPipelineBuilder("Luban 导表");
            builder.Add(
                LubanPipelineStepIds.Generate,
                F8BuildPipelineOrder.ConfigurationGenerate,
                "执行 Luban 导表与代码生成");
            builder.Add(
                LubanPipelineStepIds.Refresh,
                F8BuildPipelineOrder.ConfigurationSerialize,
                "刷新 Luban 配置资源");
            F8EditorPipeline.Start(builder);
        }

        public static LubanRunResult Export(
            LubanExportMode mode = LubanExportMode.CodeAndData,
            string overrideOutputTables = null,
            bool refreshAssets = true)
        {
            LubanSettings.EnsureDefaults();
            if (LubanWorkspaceInitializer.EnsureWorkspaceExists(LubanSettings.ConfPath, out bool created) && created)
            {
                LogF8.LogConfig("未检测到 luban.conf，已自动初始化 Luban 示例工程：" + LubanSettings.ConfPath);
            }

            LubanRunRequest request = LubanRunRequest.FromSettings(mode);
            if (!string.IsNullOrWhiteSpace(overrideOutputTables))
            {
                request.OutputTables = overrideOutputTables;
            }

            LubanRunResult result = LubanRunner.Execute(request);
            LastResult = result;

            if (result.Success)
            {
                LogF8.LogConfig(
                    $"<color=green>Luban {GetModeDisplayName(mode)}成功！</color>" +
                    $"耗时 {result.DurationSeconds:F2}s，代码文件 {result.GeneratedCodeFiles.Count} 个，数据文件 {result.GeneratedDataFiles.Count} 个");
                if (refreshAssets && !Application.isBatchMode)
                {
                    AssetDatabase.Refresh();
                }
            }
            else
            {
                LogF8.LogError(result.ErrorMessage ?? "Luban 执行失败。");
            }

            return result;
        }

        public static void TryHotReloadInPlayMode()
        {
            if (!EditorApplication.isPlaying)
            {
                return;
            }

            try
            {
                Util.Assembly.InvokeMethod("F8DataManager", "RuntimeLoadAll", "Instance", new object[] { null });
                LogF8.LogConfig("<color=yellow>已在运行模式下热重载 Luban 配置数据！</color>");
            }
            catch (Exception ex)
            {
                LogF8.LogWarning("运行时热重载 Luban 配置失败：" + ex.Message);
            }
        }

        private static string GetModeDisplayName(LubanExportMode mode)
        {
            switch (mode)
            {
                case LubanExportMode.DataOnly:
                    return "仅导出数据";
                case LubanExportMode.CodeOnly:
                    return "仅生成代码";
                case LubanExportMode.ValidateOnly:
                    return "配置校验";
                default:
                    return "全量导表";
            }
        }
    }
}
