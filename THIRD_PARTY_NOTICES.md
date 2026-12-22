# 第三方声明 / Third-Party Notices

UPandaFramework 的原创部分采用根目录的 MIT 许可。随附第三方内容沿用其权利人的版权声明和适用许可。许可全文与来源说明统一放在 [`Documentation~/LICENSES/`](Documentation~/LICENSES/README.md)；本文件负责说明每一项的本地形态、核对状态与分发结论。

完整仓库和从 `Tools/ci/export_upm.py` 导出的本地分包内容不同。核心包保留本声明、许可文本和下列两份 ExcelDataReader DLL。六个分包均排除 `Editor/AssetBundleTools` 和 `Runtime/Shader`。以下两处目录中的资源路径仅供在完整仓库中定位。

## Unity Asset Bundle Browser

完整仓库的 `Editor/AssetBundleTools/AssetEditor/` 包含基于 Unity Asset Bundle Browser 的源码、图标和本地扩展。上游 `1.7.0` 许可文件署名 `Copyright © 2017 Unity Technologies ApS`，采用 Unity Companion License。该版本仅作为许可对照，当前仓库没有能确认本地导入版本的记录。重新纳入分包前需核对实际版本并保留对应的许可与版权声明。[许可全文](Documentation~/LICENSES/Unity-Companion-License-1.0.md) · [上游 1.7.0 许可](https://github.com/Unity-Technologies/AssetBundles-Browser/blob/1.7.0/license.md)

## ExcelDataReader

随附的 `ExcelDataReader.dll` 与 `ExcelDataReader.DataSet.dll` 来自 NuGet 包 `ExcelDataReader 3.6.0` / `ExcelDataReader.DataSet 3.6.0` 的 `netstandard2.0` 目标，用于编辑器的 Excel 导表（`ExcelReaderFactory.CreateOpenXmlReader` 读取 `.xlsx`，`AsDataSet()` 转 `DataTable`）。上游采用 **MIT** 许可，NuGet 元数据已声明 `license type="expression">MIT`；该版本在 `netstandard2.0` 目标下不依赖 SharpZipLib（改用 `System.IO.Compression`），因此包内不再需要 GPL 组件。已在 Unity 2021.3 中实测读取含中文的 xlsx。 [本地 DLL](Libraries/ExcelDataReader.dll) · [DataSet DLL](Libraries/ExcelDataReader.DataSet.dll) · [3.6.0 包元数据](https://www.nuget.org/packages/ExcelDataReader/3.6.0) · [上游 MIT 许可](https://github.com/ExcelDataReader/ExcelDataReader/blob/develop/LICENSE)

SHA-256 `FE5129647F6E46CDF51C59DD5198527EBA24512439DCBAB8C32D8BD1A8809F19`（ExcelDataReader.dll）
SHA-256 `ED43E87D86EE8EA5385F55BCE311CE12427BD25C7DA5DA125404F12F5E51CF97`（ExcelDataReader.DataSet.dll）

本次核对读取了两份本地程序集的标识，版本均为 `3.6.0.0`，文件散列均与上列记录一致。导出校验核对 DLL 所在包、相对路径和 SHA-256，同时验证许可与声明文件随包保留。更换版本时须重新核对上游和本地文件。

## Unity XR Tunneling Vignette

完整仓库的 `Runtime/Shader/ShaderLibrary/Library/BuildIn/Tunneling Vignette/` 包含暗角材质、预制体、Shader、Shader Graph 和半球模型。Unity XR Interaction Toolkit Starter Assets 有同名资产。官方包采用 Unity Companion License，本地文件对应的具体发布版本及随附声明待核对。[许可全文](Documentation~/LICENSES/Unity-Companion-License-1.0.md) · [官方样例清单](https://docs.unity.cn/Packages/com.unity.xr.interaction.toolkit@2.6/manual/samples-starter-assets.html#tunneling-vignette) · [官方包许可](https://docs.unity3d.com/Packages/com.unity.xr.interaction.toolkit@2.6/license/LICENSE.html)

## 待核对的随附素材

完整仓库 `Runtime/Shader/UnityShader学习文档/案例/` 内的 `NoiseClouds01.png`、`NoiseClouds02.png` 和 `WaterBump.jpeg` 等贴图仍需确认来源与再分发条款。体积云 Shader 中的 Amplify Shader Editor 标记只能说明生成工具。`Sword.rar` 已移除。**来源未确认的素材不得随对外发布包分发**，包括放在包内 `Samples~` 目录的副本。

## 结论与待办

| 组件 | 核对状态 | 分发结论 |
|---|---|---|
| Unity Asset Bundle Browser | 上游许可有对照，本地版本待核对 | 排除整个编辑器工具目录 |
| ExcelDataReader 3.6.0 | 本地程序集版本和散列已核对 | 核心包保留两份 DLL 和 MIT 声明 |
| Tunneling Vignette | 本地版本和随附声明待核对 | 排除 |
| Shader 教学素材 | 来源待核对 | 排除 |

分包过滤只对导出目录生效。完整 Git 包及源码检出仍包含上述待核对内容，发布前还需单独审查。
