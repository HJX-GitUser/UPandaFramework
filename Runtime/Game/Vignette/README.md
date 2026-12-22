# 隧道暗角资源

[TunnelingVignette.cs](TunnelingVignette.cs) 当前是占位组件，Start 与 Update 为空。它不创建暗角、读取运动速度或注册任何 Volume 和 Renderer Feature。暗角素材单独放在 [Shader 资源库](../../Shader/ShaderLibrary/Library/BuildIn/Tunneling%20Vignette/)。

## 使用素材

目录包含手写 [Shader](../../Shader/ShaderLibrary/Library/BuildIn/Tunneling%20Vignette/TunnelingVignette.shader)、[旧版 Universal Unlit Shader Graph](../../Shader/ShaderLibrary/Library/BuildIn/Tunneling%20Vignette/TunnelingVignetteSG.shadergraph)、半球模型、材质和预制体。手写版本是半球网格上的透明覆盖效果，使用 UV 和 Alpha 计算开口及过渡。材质属性包括 `_ApertureSize`、`_FeatheringEffect`、`_VignetteColor` 和 `_VignetteColorBlend`。

[预制体](../../Shader/ShaderLibrary/Library/BuildIn/Tunneling%20Vignette/TunnelingVignette.prefab) 已绑定半球 FBX 内的网格和使用手写 Shader 的[材质](../../Shader/ShaderLibrary/Library/BuildIn/Tunneling%20Vignette/TunnelingVignette.mat)。把预制体作为子对象放在目标相机下，重置局部位置与旋转，按视野与裁剪面调整尺寸。复制材质给需要独立控制的对象，调低 `_ApertureSize` 观察开口收缩，用 `_FeatheringEffect` 调整边缘过渡。

运行时动态收缩视野仍需业务驱动材质参数。旧版 Shader Graph 单独提供，使用时请在目标 Unity 和渲染管线中验证导入、透明层顺序及实际画面。 [视觉资源说明](../../Shader/README.md)
