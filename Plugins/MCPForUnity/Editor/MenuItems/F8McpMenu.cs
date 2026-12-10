using MCPForUnity.Editor.Setup;
using MCPForUnity.Editor.Windows;
using UnityEditor;

namespace MCPForUnity.Editor.MenuItems
{
    public static class F8McpMenu
    {
        [MenuItem("开发工具/MCP AI 工具 (Unity-MCP)", false, 107)]
        public static void OpenMcpWindow()
        {
            MCPForUnityEditorWindow.ShowWindow();
        }

        [MenuItem("开发工具/MCP 初始化向导", false, 108)]
        public static void OpenMcpSetupWizard()
        {
            SetupWindowService.ShowSetupWindow();
        }
    }
}
