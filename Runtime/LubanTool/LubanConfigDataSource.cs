using System;
using System.Collections.Generic;
using System.IO;
using F8Framework.Core;
using UnityEngine;

namespace F8Framework.LubanConfig
{
    /// <summary>
    /// Luban 运行时数据源。Core 只认识 IConfigDataSource，不依赖本程序集。
    /// 从 Luban 导出目录（编辑器）或 StreamingAssets（运行时回退）读取 .bytes / .json 数据。
    /// </summary>
    public sealed class LubanConfigDataSource : IConfigDataSource
    {
        public const string SourceId = "luban";
        public const string DefaultOutputPath = "Assets/AssetBundles/Config/BinConfigData";
        public const string OutputPathPrefKey = "ExcelBinDataFolderKey";
        public const string StreamingAssetsSubDir = "Luban";
        public const string StreamingAssetsLegacySubDir = "config";

        public string Id => SourceId;
        public int Priority => 100;

        public bool IsAvailable
        {
            get
            {
                string inputPath = GetInputPath();
                if (string.IsNullOrEmpty(inputPath))
                {
                    return false;
                }

#if UNITY_EDITOR
                return Directory.Exists(inputPath);
#else
                return true;
#endif
            }
        }

        public void LoadAll(IDictionary<string, object> destination)
        {
            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            string inputPath = GetInputPath();
            if (string.IsNullOrEmpty(inputPath))
            {
                throw new InvalidOperationException("找不到 Luban 配置数据目录。");
            }

            int loadedCount = 0;
#if !UNITY_EDITOR && UNITY_ANDROID
            string relativeBase = GetStreamingAssetsRelativePath();
            string[] lines = SyncStreamingAssetsLoader.Instance.ReadAllLines(relativeBase + "/fileindex.txt");
            foreach (string line in lines)
            {
                string trimmed = line?.Trim();
                if (string.IsNullOrEmpty(trimmed))
                {
                    continue;
                }

                string fullRelative = relativeBase + "/" + trimmed;
                string fileName = Path.GetFileName(trimmed);
                string keyWithoutExtension = Path.GetFileNameWithoutExtension(trimmed);
                string extension = Path.GetExtension(trimmed);
                if (string.Equals(extension, ".bytes", StringComparison.OrdinalIgnoreCase))
                {
                    byte[] bytes = SyncStreamingAssetsLoader.Instance.LoadBytes(fullRelative);
                    if (bytes != null)
                    {
                        destination[fileName] = bytes;
                        destination[keyWithoutExtension] = bytes;
                        loadedCount++;
                    }
                }
                else if (string.Equals(extension, ".json", StringComparison.OrdinalIgnoreCase))
                {
                    string json = SyncStreamingAssetsLoader.Instance.LoadText(fullRelative);
                    if (json != null)
                    {
                        destination[fileName] = json;
                        if (!destination.ContainsKey(keyWithoutExtension))
                        {
                            destination[keyWithoutExtension] = json;
                        }
                        loadedCount++;
                    }
                }
            }
#else
            if (!Directory.Exists(inputPath))
            {
                throw new DirectoryNotFoundException("找不到 Luban 配置数据目录：" + inputPath);
            }

            string[] files = Directory.GetFiles(inputPath, "*.*", SearchOption.TopDirectoryOnly);
            Array.Sort(files, StringComparer.Ordinal);
            foreach (string filePath in files)
            {
                string extension = Path.GetExtension(filePath);
                string fileName = Path.GetFileName(filePath);
                string keyWithoutExtension = Path.GetFileNameWithoutExtension(filePath);
                if (string.IsNullOrEmpty(keyWithoutExtension))
                {
                    continue;
                }

                if (string.Equals(extension, ".bytes", StringComparison.OrdinalIgnoreCase))
                {
                    byte[] bytes = File.ReadAllBytes(filePath);
                    destination[fileName] = bytes;
                    destination[keyWithoutExtension] = bytes;
                    loadedCount++;
                }
                else if (string.Equals(extension, ".json", StringComparison.OrdinalIgnoreCase))
                {
                    string json = File.ReadAllText(filePath);
                    destination[fileName] = json;
                    if (!destination.ContainsKey(keyWithoutExtension))
                    {
                        destination[keyWithoutExtension] = json;
                    }
                    loadedCount++;
                }
            }
#endif

            if (loadedCount == 0)
            {
                throw new InvalidOperationException("Luban 配置数据目录中没有可用的 .bytes 或 .json 文件：" + inputPath);
            }
        }

#if !UNITY_EDITOR && UNITY_ANDROID
        private static string GetStreamingAssetsRelativePath()
        {
            if (SyncStreamingAssetsLoader.Instance.FileExists(StreamingAssetsSubDir + "/fileindex.txt"))
            {
                return StreamingAssetsSubDir;
            }

            return StreamingAssetsLegacySubDir;
        }
#endif

        internal static string GetInputPath()
        {
#if UNITY_EDITOR
            string configured = F8EditorPrefs.GetString(OutputPathPrefKey, null);
            if (!string.IsNullOrEmpty(configured))
            {
                return URLSetting.AddRootPath(configured);
            }

            string defaultAssetPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", DefaultOutputPath));
            if (Directory.Exists(defaultAssetPath))
            {
                return defaultAssetPath;
            }
#endif
            string lubanStreamingPath = URLSetting.CS_STREAMINGASSETS_URL + StreamingAssetsSubDir;
            if (Directory.Exists(lubanStreamingPath))
            {
                return lubanStreamingPath;
            }

            return URLSetting.CS_STREAMINGASSETS_URL + StreamingAssetsLegacySubDir;
        }
    }

    internal static class LubanConfigDataSourceBootstrap
    {
        private static readonly LubanConfigDataSource Source = new LubanConfigDataSource();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterAtRuntime()
        {
            ConfigDataSourceRegistry.Register(Source);
        }
    }
}
