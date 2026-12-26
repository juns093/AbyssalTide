using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace AbyssalTide.EditorTools
{
    /// <summary>
    /// Puts a new shape into a mesh asset that is already in use. EditorUtility.CopySerialized changes the asset but
    /// the old shape goes on being drawn until the next import, so everything is set through the mesh itself.
    /// </summary>
    public static class MeshOverwrite
    {
        public static void Into(Mesh existing, Mesh mesh)
        {
            string name = existing.name;
            existing.Clear();
            existing.indexFormat = mesh.vertexCount > 65535 ? IndexFormat.UInt32 : mesh.indexFormat;
            existing.vertices = mesh.vertices;
            existing.normals = mesh.normals;
            existing.tangents = mesh.tangents;
            existing.colors = mesh.colors;
            existing.uv = mesh.uv;
            existing.uv2 = mesh.uv2;
            if (mesh.bindposes.Length > 0)
            {
                existing.boneWeights = mesh.boneWeights;
                existing.bindposes = mesh.bindposes;
            }
            existing.subMeshCount = mesh.subMeshCount;
            for (int i = 0; i < mesh.subMeshCount; i++) existing.SetTriangles(mesh.GetTriangles(i), i);
            existing.RecalculateBounds();
            existing.name = name;
            EditorUtility.SetDirty(existing);
        }
    }
}
