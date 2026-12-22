using UnityEditor;
using UnityEngine;

namespace UPandaGF.GFEditor
{
    /// <summary>日志菜单只控制编译宏，输出设置由 UPGameRoot 面板统一管理。</summary>
    public class PLoggerEditor
    {
        [MenuItem("UPandaGF/日志系统/启动日志", false, 0)]
        public static void EnablePLoger()
        {
            ScriptingDefineSymbols.AddScriptingDefineSymbol("OPEN_PLOG");
            Debug.Log("已为 Standalone / iOS / Android / WebGL 添加 OPEN_PLOG 宏定义，重新编译后生效。");
        }

        [MenuItem("UPandaGF/日志系统/剔除日志", false, 1)]
        public static void ClosePLoger()
        {
            ScriptingDefineSymbols.RemoveScriptingDefineSymbol("OPEN_PLOG");
            Debug.Log("已移除 OPEN_PLOG，重新编译后剔除普通日志、警告和文件输出，仍保留错误与异常。");
        }
    }
}
