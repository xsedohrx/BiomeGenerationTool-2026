using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider))]
public class MarchingCube : MonoBehaviour
{
    // ─────────────────────────────────────────────
    // Internal
    // ─────────────────────────────────────────────
    const int numCorners = 8, numEdges = 12;

    private float[,,] terrainMap;
    private MeshFilter meshFilter;
    private MeshCollider meshCollider;
    private FastNoiseLite noise = new FastNoiseLite();
    private List<int> triangles = new List<int>();
    private List<Vector3> vertices = new List<Vector3>();
    private Dictionary<Vector3, int> vertexDictionary = new Dictionary<Vector3, int>();

    // ─────────────────────────────────────────────
    // Generator Injection
    // ─────────────────────────────────────────────

    /// <summary>
    /// When set by MarchingCubeGenerator, this grid is copied into terrainMap directly
    /// and the internal noise path is skipped. Set to null to revert to standalone mode.
    /// </summary>
    [HideInInspector] public float[,,] injectDensityGrid;

    /// <summary>
    /// Set to true by MarchingCubeGenerator before injecting data, so Update()
    /// and Start() do not overwrite the injected mesh.
    /// </summary>
    [HideInInspector] public bool managedByGenerator = false;

    /// <summary>
    /// Should we generate and attach a mesh collider? Driven by MarchingCubeGenerator when managed.
    /// </summary>
    [HideInInspector] public bool generateCollider = true;

    // ─────────────────────────────────────────────
    // Inspector — Terrain Properties
    // ─────────────────────────────────────────────
    [Header("Terrain Properties")]
    public string cubeName;

    [Header("Noise — Standalone Mode")]
    [Tooltip("Noise algorithm used in standalone (IsGenerating) mode.")]
    [SerializeField] private FastNoiseLite.NoiseType _noiseType = FastNoiseLite.NoiseType.Perlin;

    [Tooltip("Sampling frequency for standalone mode. Lower = larger features.")]
    [Range(0.001f, 0.1f)] public float noiseFrequency = 0.02f;

    [Tooltip("True = 3D volumetric noise. False = 2D heightmap noise.")]
    public bool is3D = true;

    [Header("Terrain Size — Standalone Mode")]
    [Tooltip("Grid width in voxels (overridden by generator in managed mode).")]
    public int width = 32;
    [Tooltip("Grid height in voxels (overridden by generator in managed mode).")]
    public int height = 16;
    [Tooltip("Grid depth in voxels (overridden by generator in managed mode).")]
    public int depth = 32;

    [Header("Iso Surface")]
    [Tooltip("Density threshold. Voxels above this = solid. Overridden by Biome_SO in managed mode.")]
    [Range(0f, 1f)] public float terrainSurface = 0.45f;

    [Header("Mesh Quality")]
    [Tooltip("Flat shading = low-poly faceted look. Smooth = interpolated normals.")]
    public bool flatShaded = true;

    [Tooltip("Smooth terrain interpolates vertex positions along edges rather than centering them.")]
    public bool smoothTerrain = false;

    [Header("Realtime Update — Standalone Only")]
    [Tooltip("Regenerate mesh every frame from internal noise. Disable when driven by MarchingCubeGenerator.")]
    public bool IsGenerating = false;

    [Tooltip("Noise offset added each frame when IsGenerating is true.")]
    public Vector3 speed;
    [Tooltip("Current noise offset. Animates when speed is non-zero.")]
    public Vector3 offset;

    [Header("Visual")]
    public Material terrainMaterial;

    [Header("Biome Properties — Standalone Mode")]
    [Tooltip("Additional uniform scale applied to the mesh transform. 0 = no extra scale (1×).")]
    [Range(0f, 32f)] public float terrainScale = 0f;

    [Tooltip("Voxels at Y >= platformHeight are forced solid in standalone 3D mode.")]
    [Range(0f, 32f)] public float platformHeight = 3f;

    // Optional child BoxCollider resized to match mesh bounds
    public Transform childObject;

    // ─────────────────────────────────────────────
    // Lifecycle
    // ─────────────────────────────────────────────

    private void Awake()
    {
        // Ensure noise is ready before Start fires
        if (noise == null) noise = new FastNoiseLite();
        noise.SetNoiseType(_noiseType);
        noise.SetFrequency(noiseFrequency);
    }

    private void Start()
    {
        // Guard: if generator has already injected, do nothing here.
        if (managedByGenerator || injectDensityGrid != null) return;

        Initialize();
        PopulateTerrainMap();
        CreateMeshData();
    }

    private void Update()
    {
        if (managedByGenerator || !IsGenerating) return;

        offset += speed;
        // Keep noise in sync with inspector changes
        noise.SetNoiseType(_noiseType);
        noise.SetFrequency(noiseFrequency);

        PopulateTerrainMap();
        CreateMeshData();
    }

    // ─────────────────────────────────────────────
    // Public API
    // ─────────────────────────────────────────────

    /// <summary>
    /// Caches component references and allocates terrainMap to current dimensions.
    /// Called by Start() in standalone mode and by MarchingCubeGenerator before injecting.
    /// </summary>
    public void Initialize()
    {
        if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
        if (meshCollider == null) meshCollider = GetComponent<MeshCollider>();
        if (noise == null) noise = new FastNoiseLite();

        noise.SetNoiseType(_noiseType);
        noise.SetFrequency(noiseFrequency);   // was hardcoded 0.01f — now uses the field

        int needW = width + 1;
        int needH = height + 1;
        int needD = depth + 1;

        if (terrainMap == null
            || terrainMap.GetLength(0) != needW
            || terrainMap.GetLength(1) != needH
            || terrainMap.GetLength(2) != needD)
        {
            terrainMap = new float[needW, needH, needD];
        }
    }

    /// <summary>
    /// Fills terrainMap. Uses injected grid when available, otherwise samples internal noise.
    /// </summary>
    public void PopulateTerrainMap()
    {
        // ── Injection path (managed by generator) ───────────────────────────
        if (injectDensityGrid != null)
        {
            int iw = injectDensityGrid.GetLength(0);
            int ih = injectDensityGrid.GetLength(1);
            int id = injectDensityGrid.GetLength(2);

            terrainMap = new float[iw, ih, id];
            for (int x = 0; x < iw; x++)
                for (int y = 0; y < ih; y++)
                    for (int z = 0; z < id; z++)
                        terrainMap[x, y, z] = injectDensityGrid[x, y, z];

            return;
        }

        // ── Standalone noise path ────────────────────────────────────────────
        terrainMap = new float[width + 1, height + 1, depth + 1];

        for (int x = 0; x <= width; x++)
            for (int y = 0; y <= height; y++)
                for (int z = 0; z <= depth; z++)
                    terrainMap[x, y, z] = is3D
                        ? Generate3DTerrainValue(x, y, z)
                        : Generate2DTerrainValue(x, y);
    }

    /// <summary>Marches all cubes and builds the mesh. Safe to call from the generator.</summary>
    public void CreateMeshData()
    {
        if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
        if (meshCollider == null) meshCollider = GetComponent<MeshCollider>();

        if (terrainMap == null)
        {
            Debug.LogWarning("[MarchingCube] terrainMap is null — call PopulateTerrainMap first.");
            return;
        }

        int mW = terrainMap.GetLength(0) - 1;
        int mH = terrainMap.GetLength(1) - 1;
        int mD = terrainMap.GetLength(2) - 1;

        ClearMeshData();

        for (int x = 0; x < mW; x++)
            for (int y = 0; y < mH; y++)
                for (int z = 0; z < mD; z++)
                    MarchCubeAt(new Vector3Int(x, y, z));

        BuildMesh();
    }

    /// <summary>Wipes the mesh and resets injection state.</summary>
    public void Clear()
    {
        if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
        if (meshCollider == null) meshCollider = GetComponent<MeshCollider>();

        ClearMeshData();
        terrainMap = null;
        injectDensityGrid = null;
        managedByGenerator = false;

        if (meshFilter.sharedMesh != null)
        {
#if UNITY_EDITOR
            DestroyImmediate(meshFilter.sharedMesh);
#else
            Destroy(meshFilter.sharedMesh);
#endif
            meshFilter.sharedMesh = null;
        }
        if (meshCollider.sharedMesh != null) meshCollider.sharedMesh = null;
    }

    // ─────────────────────────────────────────────
    // Terrain Value Sampling — Standalone Mode
    // ─────────────────────────────────────────────

    private float Generate3DTerrainValue(int x, int y, int z)
    {
        float xCoord = x * noiseFrequency + offset.x;
        float yCoord = y * noiseFrequency + offset.y;
        float zCoord = z * noiseFrequency + offset.z;

        // FastNoiseLite returns [-1, 1] — remap to [0, 1]
        float noiseVal = (noise.GetNoise(xCoord, yCoord, zCoord) + 1f) * 0.5f;

        // Vertical gradient: full density at the bottom, zero at the top
        float verticalGradient = 1f - ((float)y / Mathf.Max(height, 1));

        // platformHeight: force solid at and above this Y level
        if (y >= platformHeight) return 1f;
        // Force open at the very top voxel row
        if (y == 0) return 0f;

        return Mathf.Clamp01(noiseVal * verticalGradient);
    }

    private float Generate2DTerrainValue(int x, int y)
    {
        // Noise in [-1,1] → remap to a height in [0, height]
        float heightValue = ((noise.GetNoise(x * noiseFrequency, y * noiseFrequency) + 1f) * 0.5f) * height;
        // Density increases below the noise-defined surface
        return Mathf.Clamp01((heightValue - y) / Mathf.Max(height, 1) + 0.5f);
    }

    // ─────────────────────────────────────────────
    // Marching Cubes Core
    // ─────────────────────────────────────────────

    private int GetCubeConfiguration(float[] cube)
    {
        int configIndex = 0;
        for (int i = 0; i < numCorners; i++)
            if (cube[i] > terrainSurface)
                configIndex |= 1 << i;
        return configIndex;
    }

    private void MarchCubeAt(Vector3Int position)
    {
        float[] cube = new float[8];
        for (int i = 0; i < 8; i++)
            cube[i] = SampleTerrain(position + CornerTable[i]);

        int configIndex = GetCubeConfiguration(cube);
        if (configIndex == 0 || configIndex == 255) return;

        int edgeIndex = 0;
        for (int i = 0; i < 5; i++)
        {
            for (int p = 0; p < 3; p++)
            {
                int indice = TriangleTable[configIndex, edgeIndex];
                if (indice == -1) return;

                Vector3 vert1 = position + CornerTable[EdgeIndexes[indice, 0]];
                Vector3 vert2 = position + CornerTable[EdgeIndexes[indice, 1]];

                Vector3 vertPosition;
                if (smoothTerrain)
                {
                    float v1s = cube[EdgeIndexes[indice, 0]];
                    float v2s = cube[EdgeIndexes[indice, 1]];
                    float diff = v2s - v1s;
                    diff = diff == 0 ? terrainSurface : (terrainSurface - v1s) / diff;
                    vertPosition = vert1 + (vert2 - vert1) * diff;
                }
                else
                {
                    vertPosition = (vert1 + vert2) / 2f;
                }

                if (flatShaded)
                {
                    vertices.Add(vertPosition);
                    triangles.Add(vertices.Count - 1);
                }
                else
                {
                    triangles.Add(VertForIndice(vertPosition));
                }

                edgeIndex++;
            }
        }
    }

    private void ClearMeshData()
    {
        vertices.Clear();
        triangles.Clear();
        vertexDictionary.Clear();
    }

    private float SampleTerrain(Vector3Int point)
    {
        int cx = Mathf.Clamp(point.x, 0, terrainMap.GetLength(0) - 1);
        int cy = Mathf.Clamp(point.y, 0, terrainMap.GetLength(1) - 1);
        int cz = Mathf.Clamp(point.z, 0, terrainMap.GetLength(2) - 1);
        return terrainMap[cx, cy, cz];
    }

    private int VertForIndice(Vector3 vert)
    {
        if (vertexDictionary.TryGetValue(vert, out int existing))
            return existing;
        int idx = vertices.Count;
        vertices.Add(vert);
        vertexDictionary[vert] = idx;
        return idx;
    }

    // ─────────────────────────────────────────────
    // Mesh Assembly
    // ─────────────────────────────────────────────

    private void BuildMesh()
    {
        // Optionally resize a child BoxCollider to act as a trigger volume
        if (transform.childCount > 0)
        {
            childObject = transform.GetChild(0);
            var childCol = childObject.GetComponent<BoxCollider>();
            if (childCol != null)
            {
                var sz = new Vector3(
                    terrainMap.GetLength(0) - 1,
                    terrainMap.GetLength(1) - 1,
                    terrainMap.GetLength(2) - 1);
                childCol.size = sz;
                childCol.center = sz / 2f;
            }
        }

        var mesh = new Mesh { name = string.IsNullOrEmpty(cubeName) ? "GeneratedTerrain" : cubeName };
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32; // supports large grids
        mesh.vertices = vertices.ToArray();
        mesh.triangles = triangles.ToArray();
        mesh.uv = CalculateUVs();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        if (meshFilter.sharedMesh != null)
        {
#if UNITY_EDITOR
            DestroyImmediate(meshFilter.sharedMesh);
#else
            Destroy(meshFilter.sharedMesh);
#endif
        }

        meshFilter.sharedMesh = mesh;
        if (generateCollider)
        {
            meshCollider.sharedMesh = mesh;
        }
        else
        {
            meshCollider.sharedMesh = null;
        }

        var mr = GetComponent<MeshRenderer>();
        if (mr != null && terrainMaterial != null)
            mr.sharedMaterial = terrainMaterial;

        // terrainScale == 0 means no extra scale (transform stays at 1,1,1)
        float s = 1f + terrainScale;
        transform.localScale = new Vector3(s, s, s);
    }

    private Vector2[] CalculateUVs()
    {
        int w = terrainMap?.GetLength(0) - 1 ?? 1;
        int d = terrainMap?.GetLength(2) - 1 ?? 1;
        var uvs = new Vector2[vertices.Count];
        for (int i = 0; i < vertices.Count; i++)
            uvs[i] = new Vector2(vertices[i].x / Mathf.Max(w, 1), vertices[i].z / Mathf.Max(d, 1));
        return uvs;
    }

    // ─────────────────────────────────────────────
    // Lookup Tables
    // ─────────────────────────────────────────────
    #region LookupTables

    private static readonly Vector3Int[] CornerTable = new Vector3Int[numCorners]
    {
        new Vector3Int(0,0,0), new Vector3Int(1,0,0),
        new Vector3Int(1,1,0), new Vector3Int(0,1,0),
        new Vector3Int(0,0,1), new Vector3Int(1,0,1),
        new Vector3Int(1,1,1), new Vector3Int(0,1,1),
    };

    private static readonly int[,] EdgeIndexes = new int[numEdges, 2]
    {
        {0,1},{1,2},{3,2},{0,3},
        {4,5},{5,6},{7,6},{4,7},
        {0,4},{1,5},{2,6},{3,7}
    };

    private static readonly int[,] TriangleTable = new int[256, 15]
    {
        {-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {0,8,3,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {0,1,9,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {1,8,3,9,8,1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {1,2,10,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {0,8,3,1,2,10,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {9,2,10,0,2,9,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {2,8,3,2,10,8,10,9,8,-1,-1,-1,-1,-1,-1},
        {3,11,2,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {0,11,2,8,11,0,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {1,9,0,2,3,11,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {1,11,2,1,9,11,9,8,11,-1,-1,-1,-1,-1,-1},
        {3,10,1,11,10,3,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {0,10,1,0,8,10,8,11,10,-1,-1,-1,-1,-1,-1},
        {3,9,0,3,11,9,11,10,9,-1,-1,-1,-1,-1,-1},
        {9,8,10,10,8,11,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {4,7,8,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {4,3,0,7,3,4,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {0,1,9,8,4,7,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {4,1,9,4,7,1,7,3,1,-1,-1,-1,-1,-1,-1},
        {1,2,10,8,4,7,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {3,4,7,3,0,4,1,2,10,-1,-1,-1,-1,-1,-1},
        {9,2,10,9,0,2,8,4,7,-1,-1,-1,-1,-1,-1},
        {2,10,9,2,9,7,2,7,3,7,9,4,-1,-1,-1},
        {8,4,7,3,11,2,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {11,4,7,11,2,4,2,0,4,-1,-1,-1,-1,-1,-1},
        {9,0,1,8,4,7,2,3,11,-1,-1,-1,-1,-1,-1},
        {4,7,11,9,4,11,9,11,2,9,2,1,-1,-1,-1},
        {3,10,1,3,11,10,7,8,4,-1,-1,-1,-1,-1,-1},
        {1,11,10,1,4,11,1,0,4,7,11,4,-1,-1,-1},
        {4,7,8,9,0,11,9,11,10,11,0,3,-1,-1,-1},
        {4,7,11,4,11,9,9,11,10,-1,-1,-1,-1,-1,-1},
        {9,5,4,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {9,5,4,0,8,3,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {0,5,4,1,5,0,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {8,5,4,8,3,5,3,1,5,-1,-1,-1,-1,-1,-1},
        {1,2,10,9,5,4,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {3,0,8,1,2,10,4,9,5,-1,-1,-1,-1,-1,-1},
        {5,2,10,5,4,2,4,0,2,-1,-1,-1,-1,-1,-1},
        {2,10,5,3,2,5,3,5,4,3,4,8,-1,-1,-1},
        {9,5,4,2,3,11,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {0,11,2,0,8,11,4,9,5,-1,-1,-1,-1,-1,-1},
        {0,5,4,0,1,5,2,3,11,-1,-1,-1,-1,-1,-1},
        {2,1,5,2,5,8,2,8,11,4,8,5,-1,-1,-1},
        {10,3,11,10,1,3,9,5,4,-1,-1,-1,-1,-1,-1},
        {4,9,5,0,8,1,8,10,1,8,11,10,-1,-1,-1},
        {5,4,0,5,0,11,5,11,10,11,0,3,-1,-1,-1},
        {5,4,8,5,8,10,10,8,11,-1,-1,-1,-1,-1,-1},
        {9,7,8,5,7,9,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {9,3,0,9,5,3,5,7,3,-1,-1,-1,-1,-1,-1},
        {0,7,8,0,1,7,1,5,7,-1,-1,-1,-1,-1,-1},
        {1,5,3,3,5,7,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {9,7,8,9,5,7,10,1,2,-1,-1,-1,-1,-1,-1},
        {10,1,2,9,5,0,5,3,0,5,7,3,-1,-1,-1},
        {8,0,2,8,2,5,8,5,7,10,5,2,-1,-1,-1},
        {2,10,5,2,5,3,3,5,7,-1,-1,-1,-1,-1,-1},
        {7,9,5,7,8,9,3,11,2,-1,-1,-1,-1,-1,-1},
        {9,5,7,9,7,2,9,2,0,2,7,11,-1,-1,-1},
        {2,3,11,0,1,8,1,7,8,1,5,7,-1,-1,-1},
        {11,2,1,11,1,7,7,1,5,-1,-1,-1,-1,-1,-1},
        {9,5,8,8,5,7,10,1,3,10,3,11,-1,-1,-1},
        {5,7,0,5,0,9,7,11,0,1,0,10,11,10,0},
        {11,10,0,11,0,3,10,5,0,8,0,7,5,7,0},
        {11,10,5,7,11,5,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {10,6,5,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {0,8,3,5,10,6,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {9,0,1,5,10,6,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {1,8,3,1,9,8,5,10,6,-1,-1,-1,-1,-1,-1},
        {1,6,5,2,6,1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {1,6,5,1,2,6,3,0,8,-1,-1,-1,-1,-1,-1},
        {9,6,5,9,0,6,0,2,6,-1,-1,-1,-1,-1,-1},
        {5,9,8,5,8,2,5,2,6,3,2,8,-1,-1,-1},
        {2,3,11,10,6,5,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {11,0,8,11,2,0,10,6,5,-1,-1,-1,-1,-1,-1},
        {0,1,9,2,3,11,5,10,6,-1,-1,-1,-1,-1,-1},
        {5,10,6,1,9,2,9,11,2,9,8,11,-1,-1,-1},
        {6,3,11,6,5,3,5,1,3,-1,-1,-1,-1,-1,-1},
        {0,8,11,0,11,5,0,5,1,5,11,6,-1,-1,-1},
        {3,11,6,0,3,6,0,6,5,0,5,9,-1,-1,-1},
        {6,5,9,6,9,11,11,9,8,-1,-1,-1,-1,-1,-1},
        {5,10,6,4,7,8,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {4,3,0,4,7,3,6,5,10,-1,-1,-1,-1,-1,-1},
        {1,9,0,5,10,6,8,4,7,-1,-1,-1,-1,-1,-1},
        {10,6,5,1,9,7,1,7,3,7,9,4,-1,-1,-1},
        {6,1,2,6,5,1,4,7,8,-1,-1,-1,-1,-1,-1},
        {1,2,5,5,2,6,3,0,4,3,4,7,-1,-1,-1},
        {8,4,7,9,0,5,0,6,5,0,2,6,-1,-1,-1},
        {7,3,9,7,9,4,3,2,9,5,9,6,2,6,9},
        {3,11,2,7,8,4,10,6,5,-1,-1,-1,-1,-1,-1},
        {5,10,6,4,7,2,4,2,0,2,7,11,-1,-1,-1},
        {0,1,9,4,7,8,2,3,11,5,10,6,-1,-1,-1},
        {9,2,1,9,11,2,9,4,11,7,11,4,5,10,6},
        {8,4,7,3,11,5,3,5,1,5,11,6,-1,-1,-1},
        {5,1,11,5,11,6,1,0,11,7,11,4,0,4,11},
        {0,5,9,0,6,5,0,3,6,11,6,3,8,4,7},
        {6,5,9,6,9,11,4,7,9,7,11,9,-1,-1,-1},
        {10,4,9,6,4,10,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {4,10,6,4,9,10,0,8,3,-1,-1,-1,-1,-1,-1},
        {10,0,1,10,6,0,6,4,0,-1,-1,-1,-1,-1,-1},
        {8,3,1,8,1,6,8,6,4,6,1,10,-1,-1,-1},
        {1,4,9,1,2,4,2,6,4,-1,-1,-1,-1,-1,-1},
        {3,0,8,1,2,9,2,4,9,2,6,4,-1,-1,-1},
        {0,2,4,4,2,6,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {8,3,2,8,2,4,4,2,6,-1,-1,-1,-1,-1,-1},
        {10,4,9,10,6,4,11,2,3,-1,-1,-1,-1,-1,-1},
        {0,8,2,2,8,11,4,9,10,4,10,6,-1,-1,-1},
        {3,11,2,0,1,6,0,6,4,6,1,10,-1,-1,-1},
        {6,4,1,6,1,10,4,8,1,2,1,11,8,11,1},
        {9,6,4,9,3,6,9,1,3,11,6,3,-1,-1,-1},
        {8,11,1,8,1,0,11,6,1,9,1,4,6,4,1},
        {3,11,6,3,6,0,0,6,4,-1,-1,-1,-1,-1,-1},
        {6,4,8,11,6,8,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {7,10,6,7,8,10,8,9,10,-1,-1,-1,-1,-1,-1},
        {0,7,3,0,10,7,0,9,10,6,7,10,-1,-1,-1},
        {10,6,7,1,10,7,1,7,8,1,8,0,-1,-1,-1},
        {10,6,7,10,7,1,1,7,3,-1,-1,-1,-1,-1,-1},
        {1,2,6,1,6,8,1,8,9,8,6,7,-1,-1,-1},
        {2,6,9,2,9,1,6,7,9,0,9,3,7,3,9},
        {7,8,0,7,0,6,6,0,2,-1,-1,-1,-1,-1,-1},
        {7,3,2,6,7,2,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {2,3,11,10,6,8,10,8,9,8,6,7,-1,-1,-1},
        {2,0,7,2,7,11,0,9,7,6,7,10,9,10,7},
        {1,8,0,1,7,8,1,10,7,6,7,10,2,3,11},
        {11,2,1,11,1,7,10,6,1,6,7,1,-1,-1,-1},
        {8,9,6,8,6,7,9,1,6,11,6,3,1,3,6},
        {0,9,1,11,6,7,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {7,8,0,7,0,6,3,11,0,11,6,0,-1,-1,-1},
        {7,11,6,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {7,6,11,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {3,0,8,11,7,6,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {0,1,9,11,7,6,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {8,1,9,8,3,1,11,7,6,-1,-1,-1,-1,-1,-1},
        {10,1,2,6,11,7,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {1,2,10,3,0,8,6,11,7,-1,-1,-1,-1,-1,-1},
        {2,9,0,2,10,9,6,11,7,-1,-1,-1,-1,-1,-1},
        {6,11,7,2,10,3,10,8,3,10,9,8,-1,-1,-1},
        {7,2,3,6,2,7,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {7,0,8,7,6,0,6,2,0,-1,-1,-1,-1,-1,-1},
        {2,7,6,2,3,7,0,1,9,-1,-1,-1,-1,-1,-1},
        {1,6,2,1,8,6,1,9,8,8,7,6,-1,-1,-1},
        {10,7,6,10,1,7,1,3,7,-1,-1,-1,-1,-1,-1},
        {10,7,6,1,7,10,1,8,7,1,0,8,-1,-1,-1},
        {0,3,7,0,7,10,0,10,9,6,10,7,-1,-1,-1},
        {7,6,10,7,10,8,8,10,9,-1,-1,-1,-1,-1,-1},
        {6,8,4,11,8,6,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {3,6,11,3,0,6,0,4,6,-1,-1,-1,-1,-1,-1},
        {8,6,11,8,4,6,9,0,1,-1,-1,-1,-1,-1,-1},
        {9,4,6,9,6,3,9,3,1,11,3,6,-1,-1,-1},
        {6,8,4,6,11,8,2,10,1,-1,-1,-1,-1,-1,-1},
        {1,2,10,3,0,11,0,6,11,0,4,6,-1,-1,-1},
        {4,11,8,4,6,11,0,2,9,2,10,9,-1,-1,-1},
        {10,9,3,10,3,2,9,4,3,11,3,6,4,6,3},
        {8,2,3,8,4,2,4,6,2,-1,-1,-1,-1,-1,-1},
        {0,4,2,4,6,2,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {1,9,0,2,3,4,2,4,6,4,3,8,-1,-1,-1},
        {1,9,4,1,4,2,2,4,6,-1,-1,-1,-1,-1,-1},
        {8,1,3,8,6,1,8,4,6,6,10,1,-1,-1,-1},
        {10,1,0,10,0,6,6,0,4,-1,-1,-1,-1,-1,-1},
        {4,6,3,4,3,8,6,10,3,0,3,9,10,9,3},
        {10,9,4,6,10,4,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {4,9,5,7,6,11,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {0,8,3,4,9,5,11,7,6,-1,-1,-1,-1,-1,-1},
        {5,0,1,5,4,0,7,6,11,-1,-1,-1,-1,-1,-1},
        {11,7,6,8,3,4,3,5,4,3,1,5,-1,-1,-1},
        {9,5,4,10,1,2,7,6,11,-1,-1,-1,-1,-1,-1},
        {6,11,7,1,2,10,0,8,3,4,9,5,-1,-1,-1},
        {7,6,11,5,4,10,4,2,10,4,0,2,-1,-1,-1},
        {3,4,8,3,5,4,3,2,5,10,5,2,11,7,6},
        {7,2,3,7,6,2,5,4,9,-1,-1,-1,-1,-1,-1},
        {9,5,4,0,8,6,0,6,2,6,8,7,-1,-1,-1},
        {3,6,2,3,7,6,1,5,0,5,4,0,-1,-1,-1},
        {6,2,8,6,8,7,2,1,8,4,8,5,1,5,8},
        {9,5,4,10,1,6,1,7,6,1,3,7,-1,-1,-1},
        {1,6,10,1,7,6,1,0,7,8,7,0,9,5,4},
        {4,0,10,4,10,5,0,3,10,6,10,7,3,7,10},
        {7,6,10,7,10,8,5,4,10,4,8,10,-1,-1,-1},
        {6,9,5,6,11,9,11,8,9,-1,-1,-1,-1,-1,-1},
        {3,6,11,0,6,3,0,5,6,0,9,5,-1,-1,-1},
        {0,11,8,0,5,11,0,1,5,5,6,11,-1,-1,-1},
        {6,11,3,6,3,5,5,3,1,-1,-1,-1,-1,-1,-1},
        {1,2,10,9,5,11,9,11,8,11,5,6,-1,-1,-1},
        {0,11,3,0,6,11,0,9,6,5,6,9,1,2,10},
        {11,8,5,11,5,6,8,0,5,10,5,2,0,2,5},
        {6,11,3,6,3,5,2,10,3,10,5,3,-1,-1,-1},
        {5,8,9,5,2,8,5,6,2,3,8,2,-1,-1,-1},
        {9,5,6,9,6,0,0,6,2,-1,-1,-1,-1,-1,-1},
        {1,5,8,1,8,0,5,6,8,3,8,2,6,2,8},
        {1,5,6,2,1,6,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {1,3,6,1,6,10,3,8,6,5,6,9,8,9,6},
        {10,1,0,10,0,6,9,5,0,5,6,0,-1,-1,-1},
        {0,3,8,5,6,10,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {10,5,6,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {11,5,10,7,5,11,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {11,5,10,11,7,5,8,3,0,-1,-1,-1,-1,-1,-1},
        {5,11,7,5,10,11,1,9,0,-1,-1,-1,-1,-1,-1},
        {10,7,5,10,11,7,9,8,1,8,3,1,-1,-1,-1},
        {11,1,2,11,7,1,7,5,1,-1,-1,-1,-1,-1,-1},
        {0,8,3,1,2,7,1,7,5,7,2,11,-1,-1,-1},
        {9,7,5,9,2,7,9,0,2,2,11,7,-1,-1,-1},
        {7,5,2,7,2,11,5,9,2,3,2,8,9,8,2},
        {2,5,10,2,3,5,3,7,5,-1,-1,-1,-1,-1,-1},
        {8,2,0,8,5,2,8,7,5,10,2,5,-1,-1,-1},
        {9,0,1,5,10,3,5,3,7,3,10,2,-1,-1,-1},
        {9,8,2,9,2,1,8,7,2,10,2,5,7,5,2},
        {1,3,5,3,7,5,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {0,8,7,0,7,1,1,7,5,-1,-1,-1,-1,-1,-1},
        {9,0,3,9,3,5,5,3,7,-1,-1,-1,-1,-1,-1},
        {9,8,7,5,9,7,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {5,8,4,5,10,8,10,11,8,-1,-1,-1,-1,-1,-1},
        {5,0,4,5,11,0,5,10,11,11,3,0,-1,-1,-1},
        {0,1,9,8,4,10,8,10,11,10,4,5,-1,-1,-1},
        {10,11,4,10,4,5,11,3,4,9,4,1,3,1,4},
        {2,5,1,2,8,5,2,11,8,4,5,8,-1,-1,-1},
        {0,4,11,0,11,3,4,5,11,2,11,1,5,1,11},
        {0,2,5,0,5,9,2,11,5,4,5,8,11,8,5},
        {9,4,5,2,11,3,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {2,5,10,3,5,2,3,4,5,3,8,4,-1,-1,-1},
        {5,10,2,5,2,4,4,2,0,-1,-1,-1,-1,-1,-1},
        {3,10,2,3,5,10,3,8,5,4,5,8,0,1,9},
        {5,10,2,5,2,4,1,9,2,9,4,2,-1,-1,-1},
        {8,4,5,8,5,3,3,5,1,-1,-1,-1,-1,-1,-1},
        {0,4,5,1,0,5,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {8,4,5,8,5,3,9,0,5,0,3,5,-1,-1,-1},
        {9,4,5,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {4,11,7,4,9,11,9,10,11,-1,-1,-1,-1,-1,-1},
        {0,8,3,4,9,7,9,11,7,9,10,11,-1,-1,-1},
        {1,10,11,1,11,4,1,4,0,7,4,11,-1,-1,-1},
        {3,1,4,3,4,8,1,10,4,7,4,11,10,11,4},
        {4,11,7,9,11,4,9,2,11,9,1,2,-1,-1,-1},
        {9,7,4,9,11,7,9,1,11,2,11,1,0,8,3},
        {11,7,4,11,4,2,2,4,0,-1,-1,-1,-1,-1,-1},
        {11,7,4,11,4,2,8,3,4,3,2,4,-1,-1,-1},
        {2,9,10,2,7,9,2,3,7,7,4,9,-1,-1,-1},
        {9,10,7,9,7,4,10,2,7,8,7,0,2,0,7},
        {3,7,10,3,10,2,7,4,10,1,10,0,4,0,10},
        {1,10,2,8,7,4,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {4,9,1,4,1,7,7,1,3,-1,-1,-1,-1,-1,-1},
        {4,9,1,4,1,7,0,8,1,8,7,1,-1,-1,-1},
        {4,0,3,7,4,3,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {4,8,7,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {9,10,8,10,11,8,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {3,0,9,3,9,11,11,9,10,-1,-1,-1,-1,-1,-1},
        {0,1,10,0,10,8,8,10,11,-1,-1,-1,-1,-1,-1},
        {3,1,10,11,3,10,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {1,2,11,1,11,9,9,11,8,-1,-1,-1,-1,-1,-1},
        {3,0,9,3,9,11,1,2,9,2,11,9,-1,-1,-1},
        {0,2,11,8,0,11,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {3,2,11,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {2,3,8,2,8,10,10,8,9,-1,-1,-1,-1,-1,-1},
        {9,10,2,0,9,2,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {2,3,8,2,8,10,0,1,8,1,10,8,-1,-1,-1},
        {1,10,2,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {1,3,8,9,1,8,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {0,9,1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {0,3,8,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1},
        {-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1,-1}
    };

    #endregion
}