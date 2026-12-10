using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using F8Framework.Core;
using F8Framework.Core.Editor;
using UnityEngine;

namespace F8Framework.LubanConfig.Editor
{
    public sealed class LubanGeneratedTableInfo
    {
        public string PropertyName;
        public string TypeName;
        public string DataFile;
    }

    public sealed class LubanGeneratedSchemaSummary
    {
        public string ManagerNamespace;
        public string ManagerName = "Tables";
        public string LoaderParameterType = "ByteBuf";
        public List<LubanGeneratedTableInfo> Tables = new List<LubanGeneratedTableInfo>();

        public string ManagerFullType =>
            string.IsNullOrEmpty(ManagerNamespace) ? ManagerName : $"{ManagerNamespace}.{ManagerName}";

        public bool IsJsonLoader =>
            !string.Equals(LoaderParameterType, "ByteBuf", StringComparison.Ordinal);

        public LubanLocalizationBeanInfo LocalizationInfo;
    }

    public sealed class LubanLocalizationBeanInfo
    {
        public string TablePropertyName;
        public string TableTypeName;
        public string TableDataFile;
        public string RowNamespace;
        public string RowTypeName;
        public string IdMemberName;
        public string TextIdMemberName;
        public List<string> LanguageMemberNames = new List<string>();

        public string RowFullType =>
            string.IsNullOrEmpty(RowNamespace) ? RowTypeName : $"{RowNamespace}.{RowTypeName}";
    }

    public static class LubanDataManagerGenerator
    {
        private static readonly Regex NamespaceRegex = new Regex(
            @"^\s*namespace\s+([A-Za-z_][A-Za-z0-9_.]*)",
            RegexOptions.Multiline);

        private static readonly Regex ManagerClassRegex = new Regex(
            @"public\s+partial\s+class\s+([A-Za-z_][A-Za-z0-9_]*)",
            RegexOptions.Multiline);

        private static readonly Regex LoaderCtorRegex = new Regex(
            @"public\s+([A-Za-z_][A-Za-z0-9_]*)\s*\(\s*(?:System\.)?Func<\s*string\s*,\s*([A-Za-z_][A-Za-z0-9_.]*)\s*>\s+loader\s*\)",
            RegexOptions.Multiline);

        private static readonly Regex TableInitRegex = new Regex(
            @"^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*new\s+([A-Za-z_][A-Za-z0-9_.]*)\s*\(\s*loader\s*\(\s*""([^""]+)""\s*\)\s*\)\s*;",
            RegexOptions.Multiline);

        private static readonly Regex DataMapFieldRegex = new Regex(
            @"Dictionary<\s*[^,]+\s*,\s*([A-Za-z_][A-Za-z0-9_.]*)\s*>\s+_dataMap\s*;",
            RegexOptions.Multiline);

        private static readonly Regex BeanClassRegex = new Regex(
            @"public\s+(?:sealed\s+|abstract\s+)?partial\s+class\s+([A-Za-z_][A-Za-z0-9_]*)",
            RegexOptions.Multiline);

        private static readonly Regex BeanFieldRegex = new Regex(
            @"public\s+readonly\s+([A-Za-z_][A-Za-z0-9_.<>\[\],\s\?]*?)\s+([A-Za-z_][A-Za-z0-9_]*)\s*;",
            RegexOptions.Multiline);

        public static bool GenerateAll(
            string codeOutputPath,
            string configDataRootPath,
            string managerName,
            string localizationTableName,
            bool batchLoadEnabled,
            bool generateDataManager,
            string assetsRootPath = null,
            string prevalidatedBatchLoadError = null)
        {
            if (string.IsNullOrWhiteSpace(codeOutputPath))
            {
                throw new ArgumentException("代码输出目录不能为空。", nameof(codeOutputPath));
            }

            bool changed = false;
            changed |= EnsureAsmdef(configDataRootPath, assetsRootPath);

            if (!generateDataManager)
            {
                return changed;
            }

            LubanGeneratedSchemaSummary summary = InspectGeneratedCode(
                codeOutputPath,
                managerName,
                localizationTableName);

            if (batchLoadEnabled)
            {
                if (!string.IsNullOrEmpty(prevalidatedBatchLoadError))
                {
                    throw new InvalidOperationException("配置表批量加载设置无效：" + prevalidatedBatchLoadError);
                }

                if (prevalidatedBatchLoadError == null &&
                    !ABBuildTool.TryGetConfigBatchAssetBundleName(
                        LubanSettings.DataOutputPath,
                        out _,
                        out string batchLoadError))
                {
                    throw new InvalidOperationException("配置表批量加载设置无效：" + batchLoadError);
                }
            }

            string dataManagerDir = Path.Combine(configDataRootPath, "F8DataManager");
            Directory.CreateDirectory(dataManagerDir);
            string dataManagerPath = Path.Combine(dataManagerDir, "F8DataManager.cs");
            string content = GenerateDataManagerSource(summary, batchLoadEnabled);

            changed |= WriteTextIfChanged(dataManagerPath, content, assetsRootPath);
            changed |= DeleteUnexpectedFiles(dataManagerDir, new[] { dataManagerPath });

            return changed;
        }

        public static LubanGeneratedSchemaSummary InspectGeneratedCode(
            string codeOutputPath,
            string expectedManagerName,
            string localizationTableName)
        {
            LubanGeneratedSchemaSummary summary = new LubanGeneratedSchemaSummary
            {
                ManagerName = string.IsNullOrWhiteSpace(expectedManagerName) ? "Tables" : expectedManagerName.Trim(),
            };

            if (!Directory.Exists(codeOutputPath))
            {
                return summary;
            }

            string[] csFiles = Directory.GetFiles(codeOutputPath, "*.cs", SearchOption.AllDirectories)
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToArray();

            string managerSource = FindManagerSource(csFiles, summary.ManagerName);
            if (!string.IsNullOrEmpty(managerSource))
            {
                Match nsMatch = NamespaceRegex.Match(managerSource);
                if (nsMatch.Success)
                {
                    summary.ManagerNamespace = nsMatch.Groups[1].Value.Trim();
                }

                Match ctorMatch = LoaderCtorRegex.Match(managerSource);
                if (ctorMatch.Success)
                {
                    summary.ManagerName = ctorMatch.Groups[1].Value.Trim();
                    summary.LoaderParameterType = ctorMatch.Groups[2].Value.Trim();
                }
                else
                {
                    Match clsMatch = ManagerClassRegex.Match(managerSource);
                    if (clsMatch.Success)
                    {
                        summary.ManagerName = clsMatch.Groups[1].Value.Trim();
                    }
                }

                foreach (Match tableMatch in TableInitRegex.Matches(managerSource))
                {
                    string propName = tableMatch.Groups[1].Value.Trim();
                    string rawTypeName = tableMatch.Groups[2].Value.Trim();
                    string dataFile = tableMatch.Groups[3].Value.Trim();
                    string fullTypeName = QualifyType(rawTypeName, summary.ManagerNamespace);

                    summary.Tables.Add(new LubanGeneratedTableInfo
                    {
                        PropertyName = propName,
                        TypeName = fullTypeName,
                        DataFile = dataFile,
                    });
                }
            }

            summary.LocalizationInfo = DetectLocalizationBean(csFiles, summary, localizationTableName);
            return summary;
        }

        public static string GenerateDataManagerSource(
            LubanGeneratedSchemaSummary summary,
            bool batchLoadEnabled)
        {
            if (summary == null)
            {
                throw new ArgumentNullException(nameof(summary));
            }

            StringBuilder sb = new StringBuilder();
            sb.Append("/*\n");
            sb.Append(" *   This file was generated by F8Framework Luban Tool.\n");
            sb.Append(" *   Do not edit it, otherwise the changes will be overwritten.\n");
            sb.Append(" */\n\n");
            sb.Append("using System;\n");
            sb.Append("using System.Collections;\n");
            sb.Append("using System.Collections.Generic;\n");
            sb.Append("using System.Threading.Tasks;\n");
            sb.Append("using UnityEngine;\n");
            sb.Append("using UnityEngine.Scripting;\n");
            sb.Append("using F8Framework.Core;\n");
            sb.Append("using Luban;\n");
            if (summary.IsJsonLoader)
            {
                sb.Append("using SimpleJSON;\n");
            }
            sb.Append("\n");

            sb.Append("namespace " + LubanSettings.CodeNamespace + "\n");
            sb.Append("{\n");
            sb.Append("\tpublic class F8DataManager : ModuleSingleton<F8DataManager>, IModule\n");
            sb.Append("\t{\n");
            sb.Append("\t\tpublic string VariantName;\n");
            sb.Append("\t\tprivate AssetLoadTracker _assetLoadTracker;\n");
            sb.Append("\t\tprivate AssetLoadTracker AssetLoadTracker => _assetLoadTracker ??= new AssetLoadTracker();\n\n");

            bool hasManager = summary.Tables.Count > 0;
            if (hasManager)
            {
                sb.Append("\t\t[Preserve]\n");
                sb.Append($"\t\tpublic {summary.ManagerFullType} Tables {{ get; private set; }}\n\n");
                foreach (LubanGeneratedTableInfo table in summary.Tables)
                {
                    sb.Append("\t\t[Preserve]\n");
                    sb.Append($"\t\tpublic {table.TypeName} {table.PropertyName} => Tables?.{table.PropertyName};\n");
                }
                sb.Append("\n");
            }

            LubanLocalizationBeanInfo loc = summary.LocalizationInfo;
            if (loc != null)
            {
                sb.Append($"\t\tprivate {loc.TableTypeName} _localizedStringsTable;\n\n");
            }

            sb.Append("\t\tprivate static readonly string[] TableDataFiles =\n");
            sb.Append("\t\t{\n");
            foreach (LubanGeneratedTableInfo table in summary.Tables)
            {
                sb.Append($"\t\t\t\"{EscapeString(table.DataFile)}\",\n");
            }
            sb.Append("\t\t};\n\n");

            if (hasManager)
            {
                AppendLoaderHelpers(sb, summary);
            }

            AppendLocalizationMethods(sb, summary, loc);

            if (batchLoadEnabled && hasManager)
            {
                AppendBatchLoadMethods(sb, summary);
            }
            else
            {
                AppendSequentialLoadMethods(sb, summary);
            }

            AppendGenericLoadHelpers(sb, summary);

            sb.Append("\t\tpublic void OnInit(object createParam)\n\t\t{\n\t\t}\n\n");
            sb.Append("\t\tpublic void OnUpdate()\n\t\t{\n\t\t}\n\n");
            sb.Append("\t\tpublic void OnLateUpdate()\n\t\t{\n\t\t}\n\n");
            sb.Append("\t\tpublic void OnFixedUpdate()\n\t\t{\n\t\t}\n\n");
            sb.Append("\t\tpublic void OnTermination()\n");
            sb.Append("\t\t{\n");
            sb.Append("\t\t\tClearAssetLoadTracker(true);\n");
            if (hasManager)
            {
                sb.Append("\t\t\tTables = null;\n");
            }
            if (loc != null)
            {
                sb.Append("\t\t\t_localizedStringsTable = null;\n");
            }
            sb.Append("\t\t\tbase.Destroy();\n");
            sb.Append("\t\t}\n");
            sb.Append("\t}\n");
            sb.Append("}\n");

            if (loc != null)
            {
                AppendLocalizationPartialClass(sb, loc);
            }

            return sb.ToString();
        }

        private static void AppendLoaderHelpers(StringBuilder sb, LubanGeneratedSchemaSummary summary)
        {
            string returnType = summary.IsJsonLoader ? "JSONNode" : "ByteBuf";
            string dataExt = summary.IsJsonLoader ? ".json" : ".bytes";

            sb.Append($"\t\tprivate {returnType} CreateLoaderFromAssets(Dictionary<string, TextAsset> assets, string fileName)\n");
            sb.Append("\t\t{\n");
            sb.Append("\t\t\tTextAsset textAsset = FindAssetByName(assets, fileName);\n");
            sb.Append("\t\t\tif (textAsset == null)\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tthrow new InvalidOperationException(\"找不到 Luban 配置数据资源：\" + fileName);\n");
            sb.Append("\t\t\t}\n");
            if (summary.IsJsonLoader)
            {
                sb.Append("\t\t\treturn JSON.Parse(textAsset.text);\n");
            }
            else
            {
                sb.Append("\t\t\treturn new ByteBuf(textAsset.bytes);\n");
            }
            sb.Append("\t\t}\n\n");

            sb.Append($"\t\tprivate {returnType} CreateLoaderFromRuntimeObjects(Dictionary<string, object> objs, string fileName)\n");
            sb.Append("\t\t{\n");
            sb.Append("\t\t\tobject raw = null;\n");
            sb.Append("\t\t\tif (objs != null)\n");
            sb.Append("\t\t\t{\n");
            sb.Append($"\t\t\t\tif (!objs.TryGetValue(fileName + \"{dataExt}\", out raw))\n");
            sb.Append("\t\t\t\t{\n");
            sb.Append("\t\t\t\t\tobjs.TryGetValue(fileName, out raw);\n");
            sb.Append("\t\t\t\t}\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t\tif (raw == null)\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tthrow new InvalidOperationException(\"找不到 Luban 运行时配置数据：\" + fileName);\n");
            sb.Append("\t\t\t}\n");
            if (summary.IsJsonLoader)
            {
                sb.Append("\t\t\tif (raw is string jsonText)\n");
                sb.Append("\t\t\t{\n");
                sb.Append("\t\t\t\treturn JSON.Parse(jsonText);\n");
                sb.Append("\t\t\t}\n");
                sb.Append("\t\t\tif (raw is byte[] bytes)\n");
                sb.Append("\t\t\t{\n");
                sb.Append("\t\t\t\treturn JSON.Parse(System.Text.Encoding.UTF8.GetString(bytes));\n");
                sb.Append("\t\t\t}\n");
                sb.Append("\t\t\tthrow new InvalidOperationException(\"无效的 JSON 配置数据类型：\" + fileName);\n");
            }
            else
            {
                sb.Append("\t\t\tif (raw is byte[] bytes)\n");
                sb.Append("\t\t\t{\n");
                sb.Append("\t\t\t\treturn new ByteBuf(bytes);\n");
                sb.Append("\t\t\t}\n");
                sb.Append("\t\t\tthrow new InvalidOperationException(\"无效的二进制配置数据类型：\" + fileName);\n");
            }
            sb.Append("\t\t}\n\n");

            sb.Append("\t\tprivate TextAsset FindAssetByName(Dictionary<string, TextAsset> assets, string name)\n");
            sb.Append("\t\t{\n");
            sb.Append("\t\t\tif (assets == null || string.IsNullOrEmpty(name))\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\treturn null;\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t\tif (assets.TryGetValue(name, out TextAsset asset) && asset != null)\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\treturn asset;\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t\tforeach (KeyValuePair<string, TextAsset> pair in assets)\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tif (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase) ||\n");
            sb.Append("\t\t\t\t\t(pair.Value != null && string.Equals(pair.Value.name, name, StringComparison.OrdinalIgnoreCase)))\n");
            sb.Append("\t\t\t\t{\n");
            sb.Append("\t\t\t\t\treturn pair.Value;\n");
            sb.Append("\t\t\t\t}\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t\treturn null;\n");
            sb.Append("\t\t}\n\n");
        }

        private static void AppendLocalizationMethods(
            StringBuilder sb,
            LubanGeneratedSchemaSummary summary,
            LubanLocalizationBeanInfo loc)
        {
            if (loc != null)
            {
                string loaderParam = summary.IsJsonLoader ? "JSON.Parse(textAsset.text)" : "new ByteBuf(textAsset.bytes)";
                sb.Append("\t\t[Preserve]\n");
                sb.Append($"\t\tpublic IDictionary GetLocalizedStrings()\n");
                sb.Append("\t\t{\n");
                sb.Append($"\t\t\tif (_localizedStringsTable != null) return _localizedStringsTable.DataMap;\n");
                sb.Append($"\t\t\treturn Tables?.{loc.TablePropertyName}?.DataMap;\n");
                sb.Append("\t\t}\n\n");

                sb.Append("\t\t[Preserve]\n");
                sb.Append("\t\tpublic void LoadLocalizedStrings()\n");
                sb.Append("\t\t{\n");
                sb.Append("#if UNITY_EDITOR\n");
                sb.Append("\t\t\tif (AssetManager.Instance.IsEditorMode)\n");
                sb.Append("\t\t\t{\n");
                sb.Append("\t\t\t\tRuntimeLoadAll();\n");
                sb.Append("\t\t\t\treturn;\n");
                sb.Append("\t\t\t}\n");
                sb.Append("#endif\n");
                sb.Append($"\t\t\tTextAsset textAsset = AssetLoadTracker.Load<TextAsset>(\"{EscapeString(loc.TableDataFile)}\");\n");
                sb.Append("\t\t\tif (textAsset != null)\n");
                sb.Append("\t\t\t{\n");
                sb.Append($"\t\t\t\t_localizedStringsTable = new {loc.TableTypeName}({loaderParam});\n");
                sb.Append($"\t\t\t\tUnloadAsset(\"{EscapeString(loc.TableDataFile)}\", false);\n");
                sb.Append("\t\t\t}\n");
                sb.Append("\t\t}\n\n");

                sb.Append("\t\t[Preserve]\n");
                sb.Append("\t\tpublic void LoadLocalizedStringsCallback(Action onLoadComplete)\n");
                sb.Append("\t\t{\n");
                sb.Append("\t\t\tUtil.Unity.StartCoroutine(LoadLocalizedStringsIEnumerator(onLoadComplete));\n");
                sb.Append("\t\t}\n\n");

                sb.Append("\t\t[Preserve]\n");
                sb.Append("\t\tpublic IEnumerator LoadLocalizedStringsIEnumerator(Action onLoadComplete = null)\n");
                sb.Append("\t\t{\n");
                sb.Append("#if UNITY_EDITOR\n");
                sb.Append("\t\t\tif (AssetManager.Instance.IsEditorMode)\n");
                sb.Append("\t\t\t{\n");
                sb.Append("\t\t\t\tRuntimeLoadAll();\n");
                sb.Append("\t\t\t\tonLoadComplete?.Invoke();\n");
                sb.Append("\t\t\t\tyield break;\n");
                sb.Append("\t\t\t}\n");
                sb.Append("#endif\n");
                sb.Append($"\t\t\tTextAsset textAsset = null;\n");
                sb.Append($"\t\t\tyield return AssetLoadTracker.LoadAsync<TextAsset>(\"{EscapeString(loc.TableDataFile)}\", result => textAsset = result);\n");
                sb.Append("\t\t\tif (textAsset != null)\n");
                sb.Append("\t\t\t{\n");
                sb.Append($"\t\t\t\t_localizedStringsTable = new {loc.TableTypeName}({loaderParam});\n");
                sb.Append($"\t\t\t\tUnloadAsset(\"{EscapeString(loc.TableDataFile)}\", false);\n");
                sb.Append("\t\t\t}\n");
                sb.Append("\t\t\tonLoadComplete?.Invoke();\n");
                sb.Append("\t\t}\n\n");
            }
            else
            {
                sb.Append("\t\t[Preserve]\n");
                sb.Append("\t\tpublic IDictionary GetLocalizedStrings() => new Dictionary<int, ILocalizationItem>();\n\n");
                sb.Append("\t\t[Preserve]\n");
                sb.Append("\t\tpublic void LoadLocalizedStrings() { }\n\n");
                sb.Append("\t\t[Preserve]\n");
                sb.Append("\t\tpublic void LoadLocalizedStringsCallback(Action onLoadComplete)\n");
                sb.Append("\t\t{\n\t\t\tonLoadComplete?.Invoke();\n\t\t}\n\n");
                sb.Append("\t\t[Preserve]\n");
                sb.Append("\t\tpublic IEnumerator LoadLocalizedStringsIEnumerator(Action onLoadComplete = null)\n");
                sb.Append("\t\t{\n\t\t\tonLoadComplete?.Invoke();\n\t\t\tyield break;\n\t\t}\n\n");
            }
        }

        private static void AppendSequentialLoadMethods(StringBuilder sb, LubanGeneratedSchemaSummary summary)
        {
            bool hasManager = summary.Tables.Count > 0;
            sb.Append("\t\t[Preserve]\n");
            sb.Append("\t\tpublic void RuntimeLoadAll(Dictionary<string, object> objs = null)\n");
            sb.Append("\t\t{\n");
            if (hasManager)
            {
                sb.Append("\t\t\tif (objs == null)\n");
                sb.Append("\t\t\t{\n");
                sb.Append("\t\t\t\tif (!ConfigDataSourceRegistry.TryLoadAll(out objs))\n");
                sb.Append("\t\t\t\t{\n");
                sb.Append("\t\t\t\t\tLogF8.LogError(\"没有可用的配置数据源。请确保 Luban 配置数据已导出并注册数据源。\");\n");
                sb.Append("\t\t\t\t\treturn;\n");
                sb.Append("\t\t\t\t}\n");
                sb.Append("\t\t\t}\n");
                sb.Append($"\t\t\tTables = new {summary.ManagerFullType}(file => CreateLoaderFromRuntimeObjects(objs, file));\n");
                if (summary.LocalizationInfo != null)
                {
                    sb.Append($"\t\t\t_localizedStringsTable = Tables.{summary.LocalizationInfo.TablePropertyName};\n");
                }
            }
            sb.Append("\t\t}\n\n");

            sb.Append("\t\t[Preserve]\n");
            sb.Append("\t\tpublic void LoadAll()\n");
            sb.Append("\t\t{\n");
            if (hasManager)
            {
                sb.Append("#if UNITY_EDITOR\n");
                sb.Append("\t\t\tif (AssetManager.Instance.IsEditorMode)\n");
                sb.Append("\t\t\t{\n");
                sb.Append("\t\t\t\tRuntimeLoadAll();\n");
                sb.Append("\t\t\t\treturn;\n");
                sb.Append("\t\t\t}\n");
                sb.Append("#endif\n");
                sb.Append("\t\t\tDictionary<string, TextAsset> assets = new Dictionary<string, TextAsset>(TableDataFiles.Length, StringComparer.OrdinalIgnoreCase);\n");
                sb.Append("\t\t\tforeach (string dataFile in TableDataFiles)\n");
                sb.Append("\t\t\t{\n");
                sb.Append("\t\t\t\tassets[dataFile] = AssetLoadTracker.Load<TextAsset>(dataFile);\n");
                sb.Append("\t\t\t}\n");
                sb.Append("\t\t\ttry\n");
                sb.Append("\t\t\t{\n");
                sb.Append($"\t\t\t\tTables = new {summary.ManagerFullType}(file => CreateLoaderFromAssets(assets, file));\n");
                if (summary.LocalizationInfo != null)
                {
                    sb.Append($"\t\t\t\t_localizedStringsTable = Tables.{summary.LocalizationInfo.TablePropertyName};\n");
                }
                sb.Append("\t\t\t}\n");
                sb.Append("\t\t\tfinally\n");
                sb.Append("\t\t\t{\n");
                sb.Append("\t\t\t\tforeach (string dataFile in TableDataFiles)\n");
                sb.Append("\t\t\t\t{\n");
                sb.Append("\t\t\t\t\tUnloadAsset(dataFile, false);\n");
                sb.Append("\t\t\t\t}\n");
                sb.Append("\t\t\t}\n");
            }
            sb.Append("\t\t}\n\n");

            sb.Append("\t\t[Preserve]\n");
            sb.Append("\t\tpublic IEnumerable LoadAllAsync()\n");
            sb.Append("\t\t{\n");
            if (hasManager)
            {
                sb.Append("#if UNITY_EDITOR\n");
                sb.Append("\t\t\tif (AssetManager.Instance.IsEditorMode)\n");
                sb.Append("\t\t\t{\n");
                sb.Append("\t\t\t\tRuntimeLoadAll();\n");
                sb.Append("\t\t\t\tyield break;\n");
                sb.Append("\t\t\t}\n");
                sb.Append("#endif\n");
                sb.Append("\t\t\tDictionary<string, TextAsset> assets = new Dictionary<string, TextAsset>(TableDataFiles.Length, StringComparer.OrdinalIgnoreCase);\n");
                sb.Append("\t\t\tforeach (string dataFile in TableDataFiles)\n");
                sb.Append("\t\t\t{\n");
                sb.Append("\t\t\t\tyield return AssetLoadTracker.LoadAsync<TextAsset>(dataFile, result => assets[dataFile] = result);\n");
                sb.Append("\t\t\t}\n");
                sb.Append("\t\t\ttry\n");
                sb.Append("\t\t\t{\n");
                sb.Append($"\t\t\t\tTables = new {summary.ManagerFullType}(file => CreateLoaderFromAssets(assets, file));\n");
                if (summary.LocalizationInfo != null)
                {
                    sb.Append($"\t\t\t\t_localizedStringsTable = Tables.{summary.LocalizationInfo.TablePropertyName};\n");
                }
                sb.Append("\t\t\t}\n");
                sb.Append("\t\t\tfinally\n");
                sb.Append("\t\t\t{\n");
                sb.Append("\t\t\t\tforeach (string dataFile in TableDataFiles)\n");
                sb.Append("\t\t\t\t{\n");
                sb.Append("\t\t\t\t\tUnloadAsset(dataFile, false);\n");
                sb.Append("\t\t\t\t}\n");
                sb.Append("\t\t\t}\n");
            }
            else
            {
                sb.Append("\t\t\tyield break;\n");
            }
            sb.Append("\t\t}\n\n");

            sb.Append("\t\t[Preserve]\n");
            sb.Append("\t\tpublic async Task LoadAllAsyncTask()\n");
            sb.Append("\t\t{\n");
            if (hasManager)
            {
                sb.Append("#if UNITY_EDITOR\n");
                sb.Append("\t\t\tif (AssetManager.Instance.IsEditorMode)\n");
                sb.Append("\t\t\t{\n");
                sb.Append("\t\t\t\tRuntimeLoadAll();\n");
                sb.Append("\t\t\t\treturn;\n");
                sb.Append("\t\t\t}\n");
                sb.Append("#endif\n");
                sb.Append("\t\t\tDictionary<string, TextAsset> assets = new Dictionary<string, TextAsset>(TableDataFiles.Length, StringComparer.OrdinalIgnoreCase);\n");
                sb.Append("\t\t\tforeach (string dataFile in TableDataFiles)\n");
                sb.Append("\t\t\t{\n");
                sb.Append("\t\t\t\tBaseLoader loader = AssetLoadTracker.LoadAsync<TextAsset>(dataFile, result => assets[dataFile] = result);\n");
                sb.Append("\t\t\t\tawait loader;\n");
                sb.Append("\t\t\t}\n");
                sb.Append("\t\t\ttry\n");
                sb.Append("\t\t\t{\n");
                sb.Append($"\t\t\t\tTables = new {summary.ManagerFullType}(file => CreateLoaderFromAssets(assets, file));\n");
                if (summary.LocalizationInfo != null)
                {
                    sb.Append($"\t\t\t\t_localizedStringsTable = Tables.{summary.LocalizationInfo.TablePropertyName};\n");
                }
                sb.Append("\t\t\t}\n");
                sb.Append("\t\t\tfinally\n");
                sb.Append("\t\t\t{\n");
                sb.Append("\t\t\t\tforeach (string dataFile in TableDataFiles)\n");
                sb.Append("\t\t\t\t{\n");
                sb.Append("\t\t\t\t\tUnloadAsset(dataFile, false);\n");
                sb.Append("\t\t\t\t}\n");
                sb.Append("\t\t\t}\n");
            }
            else
            {
                sb.Append("\t\t\tawait Task.CompletedTask;\n");
            }
            sb.Append("\t\t}\n\n");

            sb.Append("\t\t[Preserve]\n");
            sb.Append("\t\tpublic void LoadAllAsyncCallback(Action onLoadComplete = null)\n");
            sb.Append("\t\t{\n");
            sb.Append("\t\t\tUtil.Unity.StartCoroutine(LoadAllAsyncIEnumerator(onLoadComplete));\n");
            sb.Append("\t\t}\n\n");

            sb.Append("\t\t[Preserve]\n");
            sb.Append("\t\tpublic IEnumerator LoadAllAsyncIEnumerator(Action onLoadComplete = null)\n");
            sb.Append("\t\t{\n");
            sb.Append("\t\t\tforeach (var item in LoadAllAsync())\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tyield return item;\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t\tonLoadComplete?.Invoke();\n");
            sb.Append("\t\t}\n\n");
        }

        private static void AppendBatchLoadMethods(StringBuilder sb, LubanGeneratedSchemaSummary summary)
        {
            string anchor = summary.Tables
                .Select(t => t.DataFile)
                .OrderBy(file => file, StringComparer.Ordinal)
                .First();

            sb.Append($"\t\tprivate const string ConfigBatchAnchor = \"{EscapeString(anchor)}\";\n\n");

            sb.Append("\t\t[Preserve]\n");
            sb.Append("\t\tpublic void RuntimeLoadAll(Dictionary<string, object> objs = null)\n");
            sb.Append("\t\t{\n");
            sb.Append("\t\t\tif (objs == null)\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tif (!ConfigDataSourceRegistry.TryLoadAll(out objs))\n");
            sb.Append("\t\t\t\t{\n");
            sb.Append("\t\t\t\t\tLogF8.LogError(\"没有可用的配置数据源。请确保 Luban 配置数据已导出并注册数据源。\");\n");
            sb.Append("\t\t\t\t\treturn;\n");
            sb.Append("\t\t\t\t}\n");
            sb.Append("\t\t\t}\n");
            sb.Append($"\t\t\tTables = new {summary.ManagerFullType}(file => CreateLoaderFromRuntimeObjects(objs, file));\n");
            if (summary.LocalizationInfo != null)
            {
                sb.Append($"\t\t\t_localizedStringsTable = Tables.{summary.LocalizationInfo.TablePropertyName};\n");
            }
            sb.Append("\t\t}\n\n");

            sb.Append("\t\tprivate void ApplyConfigBatchAssets(Dictionary<string, TextAsset> assets)\n");
            sb.Append("\t\t{\n");
            sb.Append($"\t\t\tTables = new {summary.ManagerFullType}(file => CreateLoaderFromAssets(assets, file));\n");
            if (summary.LocalizationInfo != null)
            {
                sb.Append($"\t\t\t_localizedStringsTable = Tables.{summary.LocalizationInfo.TablePropertyName};\n");
            }
            sb.Append("\t\t}\n\n");

            sb.Append("\t\t[Preserve]\n");
            sb.Append("\t\tpublic void LoadAll()\n");
            sb.Append("\t\t{\n");
            sb.Append("#if UNITY_EDITOR\n");
            sb.Append("\t\t\tif (AssetManager.Instance.IsEditorMode)\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tRuntimeLoadAll();\n");
            sb.Append("\t\t\t\treturn;\n");
            sb.Append("\t\t\t}\n");
            sb.Append("#endif\n");
            sb.Append("\t\t\tDictionary<string, TextAsset> assets = AssetLoadTracker.LoadAll<TextAsset>(ConfigBatchAnchor);\n");
            sb.Append("\t\t\ttry\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tApplyConfigBatchAssets(assets);\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t\tfinally\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tUnloadAsset(ConfigBatchAnchor, false);\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t}\n\n");

            sb.Append("\t\t[Preserve]\n");
            sb.Append("\t\tpublic IEnumerable LoadAllAsync()\n");
            sb.Append("\t\t{\n");
            sb.Append("#if UNITY_EDITOR\n");
            sb.Append("\t\t\tif (AssetManager.Instance.IsEditorMode)\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tRuntimeLoadAll();\n");
            sb.Append("\t\t\t\tyield break;\n");
            sb.Append("\t\t\t}\n");
            sb.Append("#endif\n");
            sb.Append("\t\t\tDictionary<string, TextAsset> assets = null;\n");
            sb.Append("\t\t\tyield return AssetLoadTracker.LoadAllAsync<TextAsset>(ConfigBatchAnchor, result => assets = result);\n");
            sb.Append("\t\t\ttry\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tApplyConfigBatchAssets(assets);\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t\tfinally\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tUnloadAsset(ConfigBatchAnchor, false);\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t}\n\n");

            sb.Append("\t\t[Preserve]\n");
            sb.Append("\t\tpublic async Task LoadAllAsyncTask()\n");
            sb.Append("\t\t{\n");
            sb.Append("#if UNITY_EDITOR\n");
            sb.Append("\t\t\tif (AssetManager.Instance.IsEditorMode)\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tRuntimeLoadAll();\n");
            sb.Append("\t\t\t\treturn;\n");
            sb.Append("\t\t\t}\n");
            sb.Append("#endif\n");
            sb.Append("\t\t\tDictionary<string, TextAsset> assets = null;\n");
            sb.Append("\t\t\tBaseLoader loader = AssetLoadTracker.LoadAllAsync<TextAsset>(ConfigBatchAnchor, result => assets = result);\n");
            sb.Append("\t\t\tawait loader;\n");
            sb.Append("\t\t\ttry\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tApplyConfigBatchAssets(assets);\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t\tfinally\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tUnloadAsset(ConfigBatchAnchor, false);\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t}\n\n");

            sb.Append("\t\t[Preserve]\n");
            sb.Append("\t\tpublic void LoadAllAsyncCallback(Action onLoadComplete = null)\n");
            sb.Append("\t\t{\n");
            sb.Append("\t\t\tUtil.Unity.StartCoroutine(LoadAllAsyncIEnumerator(onLoadComplete));\n");
            sb.Append("\t\t}\n\n");

            sb.Append("\t\t[Preserve]\n");
            sb.Append("\t\tpublic IEnumerator LoadAllAsyncIEnumerator(Action onLoadComplete = null)\n");
            sb.Append("\t\t{\n");
            sb.Append("#if UNITY_EDITOR\n");
            sb.Append("\t\t\tif (AssetManager.Instance.IsEditorMode)\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tRuntimeLoadAll();\n");
            sb.Append("\t\t\t\tonLoadComplete?.Invoke();\n");
            sb.Append("\t\t\t\tyield break;\n");
            sb.Append("\t\t\t}\n");
            sb.Append("#endif\n");
            sb.Append("\t\t\tDictionary<string, TextAsset> assets = null;\n");
            sb.Append("\t\t\tyield return AssetLoadTracker.LoadAllAsync<TextAsset>(ConfigBatchAnchor, result => assets = result);\n");
            sb.Append("\t\t\ttry\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tApplyConfigBatchAssets(assets);\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t\tfinally\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tUnloadAsset(ConfigBatchAnchor, false);\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t\tonLoadComplete?.Invoke();\n");
            sb.Append("\t\t}\n\n");
        }

        private static void AppendGenericLoadHelpers(StringBuilder sb, LubanGeneratedSchemaSummary summary)
        {
            sb.Append("\t\t[Preserve]\n");
            sb.Append("\t\tpublic T Load<T>(string name) where T : class\n");
            sb.Append("\t\t{\n");
            sb.Append("\t\t\tTextAsset textAsset = AssetLoadTracker.Load<TextAsset>(name);\n");
            sb.Append("\t\t\tif (textAsset == null)\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\treturn default(T);\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t\ttry\n");
            sb.Append("\t\t\t{\n");
            if (summary.IsJsonLoader)
            {
                sb.Append("\t\t\t\treturn Activator.CreateInstance(typeof(T), JSON.Parse(textAsset.text)) as T;\n");
            }
            else
            {
                sb.Append("\t\t\t\treturn Activator.CreateInstance(typeof(T), new ByteBuf(textAsset.bytes)) as T;\n");
            }
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t\tfinally\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tUnloadAsset(name, false);\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t}\n\n");

            sb.Append("\t\t[Preserve]\n");
            sb.Append("\t\tpublic IEnumerator LoadAsync<T>(string name, Action<T> callback) where T : class\n");
            sb.Append("\t\t{\n");
            sb.Append("\t\t\tTextAsset textAsset = null;\n");
            sb.Append("\t\t\tyield return AssetLoadTracker.LoadAsync<TextAsset>(name, result => textAsset = result);\n");
            sb.Append("\t\t\tif (textAsset == null)\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tcallback?.Invoke(default(T));\n");
            sb.Append("\t\t\t\tyield break;\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t\ttry\n");
            sb.Append("\t\t\t{\n");
            if (summary.IsJsonLoader)
            {
                sb.Append("\t\t\t\tcallback?.Invoke(Activator.CreateInstance(typeof(T), JSON.Parse(textAsset.text)) as T);\n");
            }
            else
            {
                sb.Append("\t\t\t\tcallback?.Invoke(Activator.CreateInstance(typeof(T), new ByteBuf(textAsset.bytes)) as T);\n");
            }
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t\tfinally\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tUnloadAsset(name, false);\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t}\n\n");

            sb.Append("\t\t[Preserve]\n");
            sb.Append("\t\tpublic async Task LoadAsyncTask<T>(string name, Action<T> callback) where T : class\n");
            sb.Append("\t\t{\n");
            sb.Append("\t\t\tTextAsset textAsset = null;\n");
            sb.Append("\t\t\tBaseLoader loader = AssetLoadTracker.LoadAsync<TextAsset>(name, result => textAsset = result);\n");
            sb.Append("\t\t\tawait loader;\n");
            sb.Append("\t\t\tif (textAsset == null)\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tcallback?.Invoke(default(T));\n");
            sb.Append("\t\t\t\treturn;\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t\ttry\n");
            sb.Append("\t\t\t{\n");
            if (summary.IsJsonLoader)
            {
                sb.Append("\t\t\t\tcallback?.Invoke(Activator.CreateInstance(typeof(T), JSON.Parse(textAsset.text)) as T);\n");
            }
            else
            {
                sb.Append("\t\t\t\tcallback?.Invoke(Activator.CreateInstance(typeof(T), new ByteBuf(textAsset.bytes)) as T);\n");
            }
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t\tfinally\n");
            sb.Append("\t\t\t{\n");
            sb.Append("\t\t\t\tUnloadAsset(name, false);\n");
            sb.Append("\t\t\t}\n");
            sb.Append("\t\t}\n\n");

            sb.Append("\t\t[Preserve]\n");
            sb.Append("\t\tpublic void UnloadAsset(string assetName, bool isUnloadAllLoadedObjects = false)\n");
            sb.Append("\t\t{\n");
            sb.Append("\t\t\t_assetLoadTracker?.Release(assetName, isUnloadAllLoadedObjects);\n");
            sb.Append("\t\t}\n\n");

            sb.Append("\t\t[Preserve]\n");
            sb.Append("\t\tpublic void ClearAssetLoadTracker(bool unloadAllLoadedObjects = false)\n");
            sb.Append("\t\t{\n");
            sb.Append("\t\t\tif (_assetLoadTracker == null) return;\n");
            sb.Append("\t\t\t_assetLoadTracker.ReleaseAll(unloadAllLoadedObjects);\n");
            sb.Append("\t\t\t_assetLoadTracker = null;\n");
            sb.Append("\t\t}\n\n");
        }

        private static void AppendLocalizationPartialClass(StringBuilder sb, LubanLocalizationBeanInfo loc)
        {
            sb.Append("\n");
            bool hasNamespace = !string.IsNullOrEmpty(loc.RowNamespace);
            if (hasNamespace)
            {
                sb.Append($"namespace {loc.RowNamespace}\n");
                sb.Append("{\n");
            }

            string indent = hasNamespace ? "\t" : string.Empty;
            sb.Append($"{indent}public sealed partial class {loc.RowTypeName} : F8Framework.Core.ILocalizationItem\n");
            sb.Append($"{indent}{{\n");
            sb.Append($"{indent}\tstring F8Framework.Core.ILocalizationItem.Id => ((object){loc.IdMemberName})?.ToString() ?? string.Empty;\n");
            sb.Append($"{indent}\tstring F8Framework.Core.ILocalizationItem.TextId => ((object){loc.TextIdMemberName})?.ToString();\n");
            sb.Append($"{indent}\tIReadOnlyList<string> F8Framework.Core.ILocalizationItem.LanguageNames => new string[]\n");
            sb.Append($"{indent}\t{{\n");
            foreach (string lang in loc.LanguageMemberNames)
            {
                sb.Append($"{indent}\t\tnameof({lang}),\n");
            }
            sb.Append($"{indent}\t}};\n");
            sb.Append($"{indent}\tIReadOnlyList<string> F8Framework.Core.ILocalizationItem.LanguageValues => new string[]\n");
            sb.Append($"{indent}\t{{\n");
            foreach (string lang in loc.LanguageMemberNames)
            {
                sb.Append($"{indent}\t\t{lang},\n");
            }
            sb.Append($"{indent}\t}};\n");
            sb.Append($"{indent}}}\n");

            if (hasNamespace)
            {
                sb.Append("}\n");
            }
        }

        private static string FindManagerSource(string[] csFiles, string managerName)
        {
            string expectedFileName = managerName + ".cs";
            foreach (string file in csFiles)
            {
                if (string.Equals(Path.GetFileName(file), expectedFileName, StringComparison.OrdinalIgnoreCase))
                {
                    string text = File.ReadAllText(file, Encoding.UTF8);
                    if (LoaderCtorRegex.IsMatch(text))
                    {
                        return text;
                    }
                }
            }

            foreach (string file in csFiles)
            {
                string text = File.ReadAllText(file, Encoding.UTF8);
                if (LoaderCtorRegex.IsMatch(text))
                {
                    return text;
                }
            }

            return null;
        }

        private static LubanLocalizationBeanInfo DetectLocalizationBean(
            string[] csFiles,
            LubanGeneratedSchemaSummary summary,
            string localizationTableName)
        {
            if (summary.Tables.Count == 0 || string.IsNullOrWhiteSpace(localizationTableName))
            {
                return null;
            }

            string targetName = localizationTableName.Trim();
            string tbTargetName = targetName.StartsWith("Tb", StringComparison.OrdinalIgnoreCase)
                ? targetName
                : "Tb" + targetName;

            LubanGeneratedTableInfo locTable = summary.Tables.FirstOrDefault(t =>
                string.Equals(t.PropertyName, targetName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t.PropertyName, tbTargetName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(StripNamespace(t.TypeName), targetName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(StripNamespace(t.TypeName), tbTargetName, StringComparison.OrdinalIgnoreCase));

            if (locTable == null)
            {
                return null;
            }

            string tableClassName = StripNamespace(locTable.TypeName);
            string tableSource = FindClassSource(csFiles, tableClassName);
            if (string.IsNullOrEmpty(tableSource))
            {
                return null;
            }

            Match mapMatch = DataMapFieldRegex.Match(tableSource);
            if (!mapMatch.Success)
            {
                return null;
            }

            string tableNs = ExtractNamespace(tableSource);
            string rowFullType = QualifyType(mapMatch.Groups[1].Value.Trim(), tableNs);
            string rowClassName = StripNamespace(rowFullType);
            string rowSource = FindClassSource(csFiles, rowClassName);
            if (string.IsNullOrEmpty(rowSource))
            {
                return null;
            }

            string rowNs = ExtractNamespace(rowSource);
            List<(string Type, string Name)> fields = new List<(string, string)>();
            foreach (Match fieldMatch in BeanFieldRegex.Matches(rowSource))
            {
                string fieldType = fieldMatch.Groups[1].Value.Trim();
                string fieldName = fieldMatch.Groups[2].Value.Trim();
                fields.Add((fieldType, fieldName));
            }

            string idMember = fields
                .FirstOrDefault(f => string.Equals(f.Name, "Id", StringComparison.OrdinalIgnoreCase))
                .Name;
            string textIdMember = fields
                .FirstOrDefault(f =>
                    string.Equals(f.Name, "TextID", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(f.Name, "Text_ID", StringComparison.OrdinalIgnoreCase))
                .Name;

            if (string.IsNullOrEmpty(idMember) || string.IsNullOrEmpty(textIdMember))
            {
                return null;
            }

            List<string> languageMembers = fields
                .Where(f =>
                    !string.Equals(f.Name, idMember, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(f.Name, textIdMember, StringComparison.OrdinalIgnoreCase) &&
                    (string.Equals(f.Type, "string", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(f.Type, "System.String", StringComparison.OrdinalIgnoreCase)))
                .Select(f => f.Name)
                .ToList();

            if (languageMembers.Count == 0)
            {
                return null;
            }

            return new LubanLocalizationBeanInfo
            {
                TablePropertyName = locTable.PropertyName,
                TableTypeName = locTable.TypeName,
                TableDataFile = locTable.DataFile,
                RowNamespace = rowNs,
                RowTypeName = rowClassName,
                IdMemberName = idMember,
                TextIdMemberName = textIdMember,
                LanguageMemberNames = languageMembers,
            };
        }

        private static string FindClassSource(string[] csFiles, string className)
        {
            string expectedFile = className + ".cs";
            foreach (string file in csFiles)
            {
                if (string.Equals(Path.GetFileName(file), expectedFile, StringComparison.OrdinalIgnoreCase))
                {
                    return File.ReadAllText(file, Encoding.UTF8);
                }
            }

            foreach (string file in csFiles)
            {
                string text = File.ReadAllText(file, Encoding.UTF8);
                Match m = BeanClassRegex.Match(text);
                if (m.Success && string.Equals(m.Groups[1].Value.Trim(), className, StringComparison.Ordinal))
                {
                    return text;
                }
            }

            return null;
        }

        private static string ExtractNamespace(string source)
        {
            Match match = NamespaceRegex.Match(source ?? string.Empty);
            return match.Success ? match.Groups[1].Value.Trim() : string.Empty;
        }

        private static string QualifyType(string typeName, string defaultNamespace)
        {
            if (string.IsNullOrWhiteSpace(typeName))
            {
                return typeName;
            }

            if (string.IsNullOrEmpty(defaultNamespace) ||
                typeName.StartsWith(defaultNamespace + ".", StringComparison.Ordinal))
            {
                return typeName;
            }

            return defaultNamespace + "." + typeName;
        }

        private static string StripNamespace(string fullTypeName)
        {
            if (string.IsNullOrEmpty(fullTypeName))
            {
                return fullTypeName;
            }

            int idx = fullTypeName.LastIndexOf('.');
            return idx >= 0 ? fullTypeName.Substring(idx + 1) : fullTypeName;
        }

        private static string EscapeString(string value)
        {
            return (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        private static bool EnsureAsmdef(string configDataRootPath, string assetsRootPath = null)
        {
            string asmdefPath = Path.Combine(configDataRootPath, LubanSettings.CodeAssemblyName + ".asmdef");
            string asmdefContent = @"{
    ""name"": ""F8Framework.F8ExcelDataClass"",
    ""references"": [
        ""F8Framework.Core"",
        ""Luban.Runtime""
    ],
    ""includePlatforms"": [],
    ""excludePlatforms"": [],
    ""allowUnsafeCode"": false,
    ""overrideReferences"": false,
    ""precompiledReferences"": [],
    ""autoReferenced"": true,
    ""defineConstraints"": [],
    ""versionDefines"": [],
    ""noEngineReferences"": false
}";
            return WriteTextIfChanged(asmdefPath, asmdefContent, assetsRootPath);
        }

        internal static bool WriteTextIfChanged(string path, string content, string assetsRootPath = null)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            content ??= string.Empty;
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string resolvedAssetsRoot = string.IsNullOrEmpty(assetsRootPath)
                ? Application.dataPath
                : assetsRootPath;
            bool assetMetadataMissing = path.Replace('\\', '/')
                .StartsWith(resolvedAssetsRoot.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase) &&
                !File.Exists(path + ".meta");
            if (File.Exists(path) && File.ReadAllText(path, Encoding.UTF8) == content)
            {
                return assetMetadataMissing;
            }

            File.WriteAllText(path, content, new UTF8Encoding(false));
            return true;
        }

        internal static bool DeleteUnexpectedFiles(string directory, IEnumerable<string> expectedFiles)
        {
            if (!Directory.Exists(directory))
            {
                return false;
            }

            HashSet<string> expected = new HashSet<string>(
                expectedFiles.Select(Path.GetFullPath),
                StringComparer.OrdinalIgnoreCase);
            bool changed = false;

            foreach (string file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
            {
                if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) ||
                    expected.Contains(Path.GetFullPath(file)))
                {
                    continue;
                }

                FileTools.SafeDeleteFile(file);
                FileTools.SafeDeleteFile(file + ".meta");
                changed = true;
            }

            foreach (string meta in Directory.GetFiles(directory, "*.meta", SearchOption.AllDirectories))
            {
                string owner = meta.Substring(0, meta.Length - ".meta".Length);
                if (!File.Exists(owner) && !Directory.Exists(owner))
                {
                    FileTools.SafeDeleteFile(meta);
                    changed = true;
                }
            }

            return changed;
        }
    }
}
