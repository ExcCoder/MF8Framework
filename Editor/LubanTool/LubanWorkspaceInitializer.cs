using System;
using System.IO;
using F8Framework.Core;
using UnityEditor;

namespace F8Framework.LubanConfig.Editor
{
    public static class LubanWorkspaceInitializer
    {
        public static bool EnsureWorkspaceExists(string confPath, out bool created)
        {
            created = false;
            if (string.IsNullOrWhiteSpace(confPath))
            {
                return false;
            }

            if (File.Exists(confPath))
            {
                return true;
            }

            string targetDir = Path.GetDirectoryName(confPath);
            if (string.IsNullOrEmpty(targetDir))
            {
                return false;
            }

            CreateSampleWorkspace(targetDir, overwriteExisting: false);
            created = File.Exists(confPath);
            return created;
        }

        public static void CreateSampleWorkspace(string targetDirectory, bool overwriteExisting)
        {
            if (string.IsNullOrWhiteSpace(targetDirectory))
            {
                throw new ArgumentException("目标目录不能为空。", nameof(targetDirectory));
            }

            string sampleRoot = LubanSettings.DefaultSampleWorkspacePath;
            if (!Directory.Exists(sampleRoot))
            {
                throw new DirectoryNotFoundException("找不到内置 Luban 示例模板目录：" + sampleRoot);
            }

            Directory.CreateDirectory(targetDirectory);
            foreach (string sourceFile in Directory.EnumerateFiles(sampleRoot, "*", SearchOption.AllDirectories))
            {
                string relative = GetRelativePath(sampleRoot, sourceFile);
                string destinationFile = Path.Combine(targetDirectory, relative);
                string destinationDir = Path.GetDirectoryName(destinationFile);
                if (!string.IsNullOrEmpty(destinationDir))
                {
                    Directory.CreateDirectory(destinationDir);
                }

                if (!overwriteExisting && File.Exists(destinationFile))
                {
                    continue;
                }

                File.Copy(sourceFile, destinationFile, overwriteExisting);
            }

            LogF8.LogConfig($"已初始化 Luban 示例工程：{targetDirectory}");
        }

        private static string GetRelativePath(string rootDir, string fullPath)
        {
            string normalizedRoot = Path.GetFullPath(rootDir)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string normalizedFull = Path.GetFullPath(fullPath);
            if (normalizedFull.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                return normalizedFull.Substring(normalizedRoot.Length);
            }

            return Path.GetFileName(normalizedFull);
        }

        public static void OpenFileOrDirectory(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            if (File.Exists(path) || Directory.Exists(path))
            {
                EditorUtility.OpenWithDefaultApp(path);
            }
        }

        public static void RevealInFinder(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            if (File.Exists(path) || Directory.Exists(path))
            {
                EditorUtility.RevealInFinder(path);
            }
        }
    }
}
