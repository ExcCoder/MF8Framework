using System.IO;
using System.Linq;
using MCPForUnity.Editor.Clients;
using MCPForUnity.Editor.Helpers;
using MCPForUnity.Editor.Services;
using MCPForUnity.Editor.Tools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.UIElements;

namespace MCPForUnity.Editor.Tests
{
    public sealed class EmbeddedMcpSmokeTests
    {
        [Test]
        public void PackageRootAndVersionResolveToEmbeddedMcpDirectory()
        {
            string root = AssetPathUtility.GetMcpPackageRootPath();
            Assert.IsNotEmpty(root);
            StringAssert.EndsWith("Plugins/MCPForUnity", root.Replace('\\', '/'));

            string version = AssetPathUtility.GetPackageVersion();
            Assert.AreEqual("10.0.0", version);

            string serverSource = AssetPathUtility.GetMcpServerPackageSource();
            Assert.IsNotEmpty(serverSource);
        }

        [Test]
        public void EditorWindowUxmlAssetsLoadSuccessfully()
        {
            string root = AssetPathUtility.GetMcpPackageRootPath();
            var mainWindow = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                $"{root}/Editor/Windows/MCPForUnityEditorWindow.uxml");
            var setupWindow = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                $"{root}/Editor/Windows/MCPSetupWindow.uxml");

            Assert.IsNotNull(mainWindow, "MCPForUnityEditorWindow.uxml should load cleanly.");
            Assert.IsNotNull(setupWindow, "MCPSetupWindow.uxml should load cleanly.");
        }

        [Test]
        public void DeploymentTargetResolvesToEmbeddedDirectory()
        {
            var service = new PackageDeploymentService();
            string targetPath = service.GetTargetPath();
            Assert.IsNotEmpty(targetPath);
            Assert.IsTrue(Directory.Exists(targetPath));
            StringAssert.EndsWith("Plugins/MCPForUnity", targetPath.Replace('\\', '/'));
        }

        [Test]
        public void ClientConfiguratorsAndToolRegistryInitialize()
        {
            Assert.IsNotEmpty(McpClientRegistry.All);
            Assert.IsTrue(McpClientRegistry.All.Any(c => c.DisplayName.Contains("Antigravity")));

            CommandRegistry.Initialize();
            Assert.IsNotNull(CommandRegistry.GetHandler("manage_gameobject"));
            Assert.IsNotNull(CommandRegistry.GetHandler("manage_scene"));
        }
    }
}
