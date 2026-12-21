using System.IO;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.PackageManager;
using UnityEditor.UnityLinker;

namespace UPandaGF.GFEditor
{
    /// <summary>UPM 的 link.xml 不在 Assets 扫描范围内，显式交给 UnityLinker。</summary>
    internal sealed class SerializationLinkerProcessor : IUnityLinkerProcessor
    {
        public int callbackOrder => 0;

        public string GenerateAdditionalLinkXmlFile(BuildReport report, UnityLinkerBuildPipelineData data)
        {
            var package = PackageInfo.FindForAssembly(typeof(SerializationLinkerProcessor).Assembly);
            if (package == null) return null;
            // 与源码安装共用同一份规则，只保留字段图编码需要的字典比较器属性。
            string path = Path.Combine(package.resolvedPath, "Runtime/Assets/Serialization/link.xml");
            if (!File.Exists(path)) throw new BuildFailedException("缺少 UPanda 字典序列化裁剪规则：" + path);
            return path;
        }
    }
}
