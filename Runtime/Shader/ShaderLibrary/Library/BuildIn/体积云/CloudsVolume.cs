using UnityEngine;

namespace UPandaGF.Gameplay.ShaderControl
{
    [ExecuteInEditMode]
    public class CloudsVolume : MonoBehaviour
    {
        // DrawMeshInstanced 单次调用允许的最大实例数。
        private const int MaxSlices = 1023;
        private static readonly int PositionId = Shader.PropertyToID("_cloudsPosition");
        private static readonly int HeightId = Shader.PropertyToID("_cloudsHeight");

        [Space(10)]
        [Range(1, MaxSlices)]
        public int volumeSamples = 50;
        public float volumeSize = 500f;

        [Space(10)]
        public Mesh Coludmesh;
        public Material cloudsMaterial;

        private Matrix4x4[] matrices;
        private MaterialPropertyBlock properties;

        private void Update()
        {
            // 编辑模式下可能尚未绑定资源。无效参数不提交绘制，也不分配缓存。
            if (Coludmesh == null || cloudsMaterial == null || Coludmesh.subMeshCount == 0 ||
                volumeSamples <= 0 || volumeSize <= 0f || float.IsNaN(volumeSize) || float.IsInfinity(volumeSize)) return;

            int count = Mathf.Min(volumeSamples, MaxSlices);
            if (matrices == null || matrices.Length < count) matrices = new Matrix4x4[count];
            if (properties == null) properties = new MaterialPropertyBlock();

            // 每个云层只覆盖本次绘制参数，避免编辑模式修改材质或多组云层相互影响。
            Transform owner = transform;
            Vector3 center = owner.position;
            properties.SetFloat(PositionId, center.y);
            properties.SetFloat(HeightId, volumeSize);

            // 沿世界 Y 轴分层。切片共用旋转、缩放和水平位置，只需更新平移分量。
            float spacing = volumeSize / count / 2f;
            float top = center.y + spacing * count / 2f;
            Matrix4x4 matrix = Matrix4x4.TRS(center, owner.rotation, owner.localScale);
            for (int i = 0; i < count; i++)
            {
                matrix.m13 = top - spacing * i;
                matrices[i] = matrix;
            }

            if (SystemInfo.supportsInstancing && cloudsMaterial.enableInstancing)
            {
                Graphics.DrawMeshInstanced(Coludmesh, 0, cloudsMaterial, matrices, count, properties);
                return;
            }

            // 设备或材质未开启实例化时才逐片绘制。
            for (int i = 0; i < count; i++)
                Graphics.DrawMesh(Coludmesh, matrices[i], cloudsMaterial, 0, null, 0, properties);
        }
    }
}
