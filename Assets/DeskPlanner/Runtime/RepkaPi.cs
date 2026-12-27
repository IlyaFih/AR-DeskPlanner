using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeskPlanner
{
    public static partial class Furniture
    {
        // Original Repka Pi 5 CAD mesh from https://repka-pi.ru/docs/136.
        // Tools/ConvertRepka.py precomputes orientation, scale and vertex colours.
        // Cache only the packed source. Clear() owns and releases each GPU mesh.
        static TextAsset piSource;

        public static void RepkaPi(Transform parent)
        {
            if (!piSource) piSource = Resources.Load<TextAsset>("RepkaPi5");
            var shader = Resources.Load<Shader>("Surface");
            if (!piSource || !shader) throw new InvalidOperationException("Repka Pi 5 resource missing");

            // Read directly from TextAsset memory without allocating a managed copy.
            var words = piSource.GetData<int>();
            if (words.Length < 3 || words[0] != 0x41355052)
                throw new InvalidOperationException("Unknown Repka Pi 5 mesh format");
            int vertexCount = words[1], indexCount = words[2];
            if (vertexCount < 1 || indexCount < 3 || indexCount % 3 != 0 ||
                3L + vertexCount * 5L + indexCount != words.Length)
                throw new InvalidOperationException("Invalid Repka Pi 5 mesh buffers");

            const string model = "Repka Pi 5";
            var mesh = new Mesh { name = Prefix + model };
            mesh.SetVertexBufferParams(vertexCount,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4));
            mesh.SetVertexBufferData(words, 3, 0, vertexCount * 5);
            mesh.SetIndexBufferParams(indexCount, IndexFormat.UInt32);
            mesh.SetIndexBufferData(words, 3 + vertexCount * 5, 0, indexCount);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indexCount));
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);

            var child = new GameObject(model) { layer = parent.gameObject.layer };
            child.transform.SetParent(parent, false);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = new Material(shader) { name = mesh.name };
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
    }
}
