# 切片式体积云

`Custom/Clouds` 是 Built-in 的半透明 Surface Shader。`CloudsVolume` 把同一网格沿世界 Y 轴分层提交，Shader 按世界位置采样两层滚动噪声，并用高度、视距和覆盖率计算密度。各层叠加形成厚度和明暗，采用的是切片近似。组件编入 `UPandaGF.Visuals`，通过 `ExecuteInEditMode` 在编辑模式也会执行。 [云 Shader](Clouds.shader) [绘制组件](CloudsVolume.cs)

## 配置

1. 在 Built-in 场景里创建一个云层对象，挂 `CloudsVolume`，分配一个平面网格给 `Coludmesh`。设置对象旋转，使平面沿世界 XZ 展开。
2. 将[配套材质](Custom_Clouds.mat)拖入 `cloudsMaterial`，或用 `Custom/Clouds` 自建材质，分别绑定两张噪声贴图并启用 GPU Instancing。多个云层可共用同一材质，组件通过各自的 `MaterialPropertyBlock` 传入中心高度和厚度。
3. `volumeSamples` 设为 1 到 1023，超过上限时按 1023 片绘制。`volumeSize` 为正数。相邻切片在世界 Y 轴上的间隔为 `volumeSize / 实际切片数 / 2`。缺少网格、材质或参数无效时跳过绘制。
4. 调整 `_Coverage`、`_Softness`、`_ViewDistance` 和 `_DirectionSpeed` 控制外观。可用 `_Tiling01`、`_Tiling02` 和两层权重分开调整大块轮廓与细节。

[噪声一](../../../../UnityShader学习文档/案例/8.体积云/NoiseClouds01.png) [噪声二](../../../../UnityShader学习文档/案例/8.体积云/NoiseClouds02.png) [体积云学习笔记](../../../../UnityShader学习文档/案例/8.体积云/体积云.md)

## 示例与性能边界

[示例场景](ShaderScene.unity)中的 Volume 使用内置 Quad 和随包云材质，主相机挂载[自由相机控制器](../../../../../Game/SimpleCameraControl/README.md)，Water 层的 Plane 使用[水面材质](../../../../UnityShader学习文档/案例/9.水效果/README.md)。旧烘焙文件保留在 `ShaderScene/`，场景已移除失效的烘焙数据引用。要重新烘焙，请先把场景复制到宿主 Assets 的可写目录。

矩阵数组只在首次绘制和容量不足时分配。设备支持实例化且材质已启用时，每组云层调用一次 `Graphics.DrawMeshInstanced`。其余情况用 `Graphics.DrawMesh` 逐片提交，每片一次。示例使用 100 片，关闭实例化会明显增加提交次数。减少重复绘制后，透明叠加的浓度可能与旧版不同，可按需要调整 `_Coverage`。

建议用 Frame Debugger 核对目标设备上的批次和透明层开销。示例依赖 Built-in 的光照和 Surface Shader，迁移到 URP 或 HDRP 需要独立实现。发布前请核对[教学素材再分发说明](../../../../../../THIRD_PARTY_NOTICES.md)。
