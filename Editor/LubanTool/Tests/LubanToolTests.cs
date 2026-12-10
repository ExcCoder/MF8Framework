using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using F8Framework.Core;
using F8Framework.Core.Editor;
using F8Framework.F8ExcelDataClass;
using NUnit.Framework;
using UnityEngine;

namespace F8Framework.LubanConfig.Editor.Tests
{
    public sealed class LubanToolTests
    {
        private string _testParentRoot;
        private string _testRoot;

        [SetUp]
        public void SetUp()
        {
            _testParentRoot = Path.Combine(
                Path.GetFullPath(Path.Combine(Application.dataPath, "..")),
                "Library/F8LubanToolTests");
            _testRoot = Path.Combine(_testParentRoot, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_testRoot);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_testRoot))
            {
                Directory.Delete(_testRoot, true);
            }

            if (Directory.Exists(_testParentRoot) &&
                Directory.GetFileSystemEntries(_testParentRoot).Length == 0)
            {
                Directory.Delete(_testParentRoot);
            }
        }

        [Test]
        public void ConfModelRoundTripPreservesFields()
        {
            LubanConfModel original = LubanConfModel.CreateDefault();
            original.Targets.Add(new LubanTargetConfig
            {
                Name = "qa",
                Manager = "QaTables",
                Groups = new List<string> { "c", "e" },
                TopModule = "qa_cfg",
            });

            string json = original.ToJson();
            LubanConfModel parsed = LubanConfModel.Parse(json);

            Assert.AreEqual(original.DataDir, parsed.DataDir);
            Assert.AreEqual(original.Groups.Count, parsed.Groups.Count);
            Assert.AreEqual(original.SchemaFiles.Count, parsed.SchemaFiles.Count);
            Assert.AreEqual(original.Targets.Count, parsed.Targets.Count);
            Assert.AreEqual("QaTables", parsed.FindTarget("qa")?.Manager);
            CollectionAssert.AreEqual(original.XArgs, parsed.XArgs);
        }

        [Test]
        public void TablesWorkbookReaderParsesSampleTables()
        {
            string sampleConfPath = Path.Combine(LubanSettings.DefaultSampleWorkspacePath, "luban.conf");
            LubanConfModel conf = LubanConfModel.LoadFromFile(sampleConfPath);
            List<LubanTableDefinitionEntry> tables = LubanTablesWorkbookReader.ReadFromConf(sampleConfPath, conf);

            Assert.IsTrue(tables.Any(t => t.FullName == "TbSheet1"));
            Assert.IsTrue(tables.Any(t => t.FullName == "TbSheet2"));
            Assert.IsTrue(tables.Any(t => t.FullName == "TbLocalizedStrings"));
        }

        [Test]
        public void ProjectAssetsDirectoryIsRejectedAsDataOutput()
        {
            Assert.Throws<InvalidOperationException>(() =>
                LubanRunner.ValidateOutputDirectory(Application.dataPath, null));
        }

        [Test]
        public void ExistingNonConfigFileStopsDataDirectoryReplacement()
        {
            string outputPath = Path.Combine(_testRoot, "BinConfigData");
            string stagingPath = Path.Combine(_testRoot, ".BinConfigData.f8-staging-test");
            Directory.CreateDirectory(outputPath);
            Directory.CreateDirectory(stagingPath);
            File.WriteAllText(Path.Combine(outputPath, "Keep.cs"), "user code");
            File.WriteAllText(Path.Combine(stagingPath, "tbsheet1.bytes"), "new");

            TargetInvocationException ex = Assert.Throws<TargetInvocationException>(() =>
                InvokeRunnerPrivate("CommitGeneratedDirectory", stagingPath, outputPath, null, null));

            Assert.IsInstanceOf<InvalidOperationException>(ex.InnerException);
            Assert.AreEqual("user code", File.ReadAllText(Path.Combine(outputPath, "Keep.cs")));
        }

        [Test]
        public void CommandLineRejectsUnsupportedLegacyFormat()
        {
            Assert.Throws<ArgumentException>(() =>
                LubanSettings.ApplyCommandLineArguments(new[]
                {
                    "ConvertExcelToOtherFormats-",
                    "toml",
                }));
        }

        [Test]
        public void CommandLineAppliesLubanAndBatchLoadArguments()
        {
            bool prevEnabled = LubanSettings.Enabled;
            bool prevBatch = LubanSettings.BatchLoadEnabled;
            string prevTarget = LubanSettings.Target;
            string prevCode = LubanSettings.CodeTarget;
            string prevData = LubanSettings.DataTarget;

            try
            {
                LubanSettings.ApplyCommandLineArguments(new[]
                {
                    "UseLubanTool-", "false",
                    BuildPkgTool.ConfigBatchLoadCommandLineKey, "true",
                    "LubanTarget-", "all",
                    "LubanCodeTarget-", "cs-simple-json",
                    "LubanDataTarget-", "json",
                });

                Assert.IsFalse(LubanSettings.Enabled);
                Assert.IsTrue(LubanSettings.BatchLoadEnabled);
                Assert.AreEqual("all", LubanSettings.Target);
                Assert.AreEqual("cs-simple-json", LubanSettings.CodeTarget);
                Assert.AreEqual("json", LubanSettings.DataTarget);
            }
            finally
            {
                LubanSettings.Enabled = prevEnabled;
                LubanSettings.BatchLoadEnabled = prevBatch;
                LubanSettings.Target = prevTarget;
                LubanSettings.CodeTarget = prevCode;
                LubanSettings.DataTarget = prevData;
            }
        }

        [Test]
        public void DataManagerGeneratorSupportsSequentialAndBatchModes()
        {
            LubanGeneratedSchemaSummary summary = new LubanGeneratedSchemaSummary
            {
                ManagerNamespace = "cfg",
                ManagerName = "Tables",
                LoaderParameterType = "ByteBuf",
                Tables = new List<LubanGeneratedTableInfo>
                {
                    new LubanGeneratedTableInfo { PropertyName = "TbB", TypeName = "cfg.TbB", DataFile = "tbb" },
                    new LubanGeneratedTableInfo { PropertyName = "TbA", TypeName = "cfg.TbA", DataFile = "tba" },
                },
            };

            string sequential = LubanDataManagerGenerator.GenerateDataManagerSource(summary, batchLoadEnabled: false);
            StringAssert.Contains("AssetLoadTracker.Load<TextAsset>(dataFile)", sequential);
            StringAssert.DoesNotContain("ConfigBatchAnchor", sequential);

            string batch = LubanDataManagerGenerator.GenerateDataManagerSource(summary, batchLoadEnabled: true);
            StringAssert.Contains("ConfigBatchAnchor = \"tba\"", batch);
            StringAssert.Contains("LoadAll<TextAsset>(ConfigBatchAnchor)", batch);
            StringAssert.Contains("LoadAllAsync<TextAsset>(ConfigBatchAnchor", batch);
        }

        [Test]
        public void PipelineContributorRespectsEnabledFlag()
        {
            bool prev = LubanSettings.Enabled;
            try
            {
                LubanSettings.Enabled = true;
                var stepsEnabled = F8BuildPipeline.CreateBuilder(F8BuildRequest.CreateF8Run()).GetOrderedSteps();
                Assert.IsTrue(stepsEnabled.Any(s => s.Id == LubanPipelineStepIds.Generate));
                Assert.IsTrue(stepsEnabled.Any(s => s.Id == LubanPipelineStepIds.Refresh));

                LubanSettings.Enabled = false;
                var stepsDisabled = F8BuildPipeline.CreateBuilder(F8BuildRequest.CreateF8Run()).GetOrderedSteps();
                Assert.IsFalse(stepsDisabled.Any(s => s.Id == LubanPipelineStepIds.Generate));
                Assert.IsFalse(stepsDisabled.Any(s => s.Id == LubanPipelineStepIds.Refresh));
            }
            finally
            {
                LubanSettings.Enabled = prev;
            }
        }

        [Test]
        public void ExecuteEndToEndGeneratesBinAndJsonAndAvoidsRedundantCodeWrites()
        {
            string workspaceDir = Path.Combine(_testRoot, "LubanWorkspace");
            LubanWorkspaceInitializer.CreateSampleWorkspace(workspaceDir, overwriteExisting: true);
            string confPath = Path.Combine(workspaceDir, "luban.conf");
            string configDataRoot = Path.Combine(_testRoot, "ConfigData");
            string codeOut = Path.Combine(configDataRoot, "F8ExcelDataClass");
            string dataOut = Path.Combine(_testRoot, "BinConfigData");

            LubanRunRequest binRequest = new LubanRunRequest
            {
                Mode = LubanExportMode.CodeAndData,
                LubanDllPath = LubanSettings.DefaultLubanDllPath,
                DotnetPath = LubanSettings.DotnetPath,
                ConfPath = confPath,
                CodeOutputPath = codeOut,
                DataOutputPath = dataOut,
                Target = "client",
                CodeTarget = "cs-bin",
                DataTarget = "bin",
                AutoGenerateDataManager = true,
                BatchLoadEnabled = false,
                LocalizationTableName = "LocalizedStrings",
                ProjectRoot = _testRoot,
                AssetsRoot = Path.Combine(_testRoot, "Assets"),
                PrevalidatedBatchLoadError = string.Empty,
            };

            LubanRunResult firstBin = LubanRunner.Execute(binRequest);
            Assert.IsTrue(firstBin.Success, firstBin.ErrorMessage);
            Assert.IsTrue(firstBin.CodeChanged);
            Assert.IsTrue(File.Exists(Path.Combine(codeOut, "Tables.cs")));
            Assert.IsTrue(File.Exists(Path.Combine(dataOut, "tbsheet1.bytes")));
            Assert.IsTrue(File.Exists(Path.Combine(dataOut, "tblocalizedstrings.bytes")));

            string managerCs = File.ReadAllText(Path.Combine(configDataRoot, "F8DataManager", "F8DataManager.cs"));
            StringAssert.Contains("public sealed partial class LocalizedStrings : F8Framework.Core.ILocalizationItem", managerCs);
            StringAssert.Contains("nameof(ChineseSimplified)", managerCs);
            StringAssert.Contains("nameof(English)", managerCs);

            LubanRunResult secondBin = LubanRunner.Execute(binRequest);
            Assert.IsTrue(secondBin.Success, secondBin.ErrorMessage);
            Assert.IsFalse(secondBin.CodeChanged, "重复导出相同结构时不应改写 C# 文件");

            LubanRunRequest validateRequest = new LubanRunRequest
            {
                Mode = LubanExportMode.ValidateOnly,
                LubanDllPath = LubanSettings.DefaultLubanDllPath,
                DotnetPath = LubanSettings.DotnetPath,
                ConfPath = confPath,
                Target = "client",
                CodeTarget = "cs-bin",
                DataTarget = "bin",
                ProjectRoot = _testRoot,
                AssetsRoot = Path.Combine(_testRoot, "Assets"),
            };
            LubanRunResult validateResult = LubanRunner.Execute(validateRequest);
            Assert.IsTrue(validateResult.Success, validateResult.ErrorMessage);

            LubanRunRequest jsonRequest = new LubanRunRequest
            {
                Mode = LubanExportMode.CodeAndData,
                LubanDllPath = LubanSettings.DefaultLubanDllPath,
                DotnetPath = LubanSettings.DotnetPath,
                ConfPath = confPath,
                CodeOutputPath = codeOut,
                DataOutputPath = dataOut,
                Target = "client",
                CodeTarget = "cs-simple-json",
                DataTarget = "json",
                AutoGenerateDataManager = true,
                BatchLoadEnabled = false,
                LocalizationTableName = "LocalizedStrings",
                ProjectRoot = _testRoot,
                AssetsRoot = Path.Combine(_testRoot, "Assets"),
                PrevalidatedBatchLoadError = string.Empty,
            };
            LubanRunResult jsonResult = LubanRunner.Execute(jsonRequest);
            Assert.IsTrue(jsonResult.Success, jsonResult.ErrorMessage);
            Assert.IsTrue(File.Exists(Path.Combine(dataOut, "tbsheet1.json")));
            Assert.IsFalse(File.Exists(Path.Combine(dataOut, "tbsheet1.bytes")));
            string jsonManagerCs = File.ReadAllText(Path.Combine(configDataRoot, "F8DataManager", "F8DataManager.cs"));
            StringAssert.Contains("JSON.Parse", jsonManagerCs);
        }

        [Test]
        public void RuntimeLoadAllPopulatesTablesAndLocalizationFromExportedBytes()
        {
            string workspaceDir = Path.Combine(_testRoot, "LubanWorkspace");
            LubanWorkspaceInitializer.CreateSampleWorkspace(workspaceDir, overwriteExisting: true);
            string confPath = Path.Combine(workspaceDir, "luban.conf");
            string dataOut = Path.Combine(_testRoot, "BinConfigData");

            LubanRunResult result = LubanRunner.Execute(new LubanRunRequest
            {
                Mode = LubanExportMode.DataOnly,
                LubanDllPath = LubanSettings.DefaultLubanDllPath,
                DotnetPath = LubanSettings.DotnetPath,
                ConfPath = confPath,
                DataOutputPath = dataOut,
                Target = "client",
                CodeTarget = "cs-bin",
                DataTarget = "bin",
                ProjectRoot = _testRoot,
                AssetsRoot = Path.Combine(_testRoot, "Assets"),
            });
            Assert.IsTrue(result.Success, result.ErrorMessage);

            var runtimeObjs = new Dictionary<string, object>();
            foreach (string file in Directory.GetFiles(dataOut, "*.bytes"))
            {
                byte[] bytes = File.ReadAllBytes(file);
                runtimeObjs[Path.GetFileName(file)] = bytes;
                runtimeObjs[Path.GetFileNameWithoutExtension(file)] = bytes;
            }

            F8DataManager manager = F8DataManager.EditorInstance;
            manager.RuntimeLoadAll(runtimeObjs);

            Assert.IsNotNull(manager.Tables);
            Assert.IsNotNull(manager.TbSheet1);
            Assert.AreEqual("item2", manager.TbSheet1.Get(2).Name);
            Assert.AreEqual(3, manager.TbSheet1.Get(2).Price.Length);
            Assert.AreEqual("item4", manager.TbSheet2.Get(4).Name);

            string previousLanguage = F8EditorPrefs.GetString(LocalizationConst.CurrentLanguageKey, string.Empty);
            Localization localization = Localization.EditorInstance;
            localization.OnTermination();
            localization = new Localization();
            try
            {
                F8EditorPrefs.SetString(LocalizationConst.CurrentLanguageKey, "English");
                localization.Load(manager.GetLocalizedStrings());
                Assert.AreEqual("Hello, World!", localization.GetTextFromId("helloworld"));
                Assert.AreEqual("你好世界", localization.GetTextFromIdLanguage("helloworld", "ChineseSimplified"));
            }
            finally
            {
                localization.OnTermination();
                F8EditorPrefs.SetString(LocalizationConst.CurrentLanguageKey, previousLanguage);
                manager.OnTermination();
            }
        }

        private static object InvokeRunnerPrivate(string methodName, params object[] args)
        {
            MethodInfo method = typeof(LubanRunner).GetMethod(
                methodName,
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(method, "找不到方法：" + methodName);
            return method.Invoke(null, args);
        }
    }
}
