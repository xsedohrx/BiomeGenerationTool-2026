using System.Collections.Generic;
using UnityEngine;
public struct MeshData{

    public List<Vector3> Vertices;
    public List<int> triangles;
    public List<Vector2> uvs;
    public Bounds bounds;
    public MeshData(int capacity){
        Vertices = new List<Vector3>(capacity);
        triangles = new List<int>(capacity);
        uvs = new List<Vector2>(capacity);
        bounds = new Bounds();
    }

    public void Clear(){
        Vertices.Clear();
        triangles.Clear();
        uvs.Clear();
        bounds = new Bounds();
    }

}