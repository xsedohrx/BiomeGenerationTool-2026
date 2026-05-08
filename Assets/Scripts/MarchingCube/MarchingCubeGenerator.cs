using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Central generator that orchestrates the ocean biome creation pipeline.
///
/// Single-object mode: add MarchingCube to the same GameObject, leave chunkPrefab empty.
/// Chunked mode:       assign a chunkPrefab that has a MarchingCube component.
///
/// Safe to call from editor buttons, Start(), or runtime events.
/// </summary>
[RequireComponent(typeof(OceanDensityBlender))]
[RequireComponent(typeof(POISpawner))]
public class MarchingCubeGenerator : MonoBehaviour
{
    // ─────────────────────────────────────────────
    // Inspector
    // ─────────────────────────────────────────────
    [Header("Biome Config")]
    [SerializeField] private Biome_SO biomeConfig;

    [Header("Mesh — Chunked Mode (optional)")]
    [Tooltip("Leave empty to drive the MarchingCube on this object directly.")]
    [SerializeField] private GameObject chunkPrefab;
    [SerializeField] private Transform chunkParent;

    [Header("Generation")]
    public bool generateOnStart = true;

    // ─────────────────────────────────────────────
    // State
    // ─────────────────────────────────────────────
    private OceanDensityBlender _blender;
    private POISpawner _poiSpawner;
    private MarchingCube _localMC;
    private float[,,] _densityGrid;
    private List<GameObject> _activeChunks = new List<GameObject>();

    // ─────────────────────────────────────────────
    // Lifecycle
    // ─────────────────────────────────────────────
    private void Awake() => CacheComponents();
    private void Start() { if (generateOnStart) Generate(); }

    private void CacheComponents()
    {
        _blender = GetComponent<OceanDensityBlender>();
        _poiSpawner = GetComponent<POISpawner>();
        _localMC = GetComponent<MarchingCube>();
    }

    // ─────────────────────────────────────────────
    // Main API
    // ─────────────────────────────────────────────

    public void Generate()
    {
        CacheComponents();

        if (biomeConfig == null)
        {
            Debug.LogError("[Generator] No Biome_SO assigned. Create one via " +
                           "Assets > Create > Scriptable Objects > Biome and drag it here.");
            return;
        }
        if (_blender == null)
        {
            Debug.LogError("[Generator] OceanDensityBlender component missing.");
            return;
        }

        Debug.Log("[Generator] Starting...");

        // Pass Biome_SO so the blender uses the correct worldScale
        _blender.Initialise(biomeConfig);
        BuildDensityGrid();

        if (chunkPrefab != null)
            BuildChunks();
        else
            DriveLocal();

        if (Application.isPlaying && _poiSpawner != null)
            StartCoroutine(SpawnPOIsDeferred());

        Debug.Log("[Generator] Done.");

#if UNITY_EDITOR
        UnityEditor.SceneView.RepaintAll();
#endif
    }

    public void Clear()
    {
        CacheComponents();
        ClearChunks();

        if (_localMC != null) _localMC.Clear();
        if (_poiSpawner != null) _poiSpawner.ClearAll();

        _densityGrid = null;

#if UNITY_EDITOR
        UnityEditor.SceneView.RepaintAll();
#endif
    }

    // ─────────────────────────────────────────────
    // Density Grid
    // ─────────────────────────────────────────────

    private void BuildDensityGrid()
    {
        Vector3Int s = biomeConfig.gridDimensions;
        _densityGrid = new float[s.x, s.y, s.z];

        float min = float.MaxValue;
        float max = float.MinValue;

        for (int x = 0; x < s.x; x++)
            for (int y = 0; y < s.y; y++)
                for (int z = 0; z < s.z; z++)
                {
                    float d = _blender.GetDensity(new Vector3Int(x, y, z), s);
                    _densityGrid[x, y, z] = d;
                    if (d < min) min = d;
                    if (d > max) max = d;
                }

        // ── Density Range Diagnostic ────────────────────────────────────────
        // The mesh only appears where density crosses isoSurfaceThreshold.
        // If min and max are both above or both below the threshold, you will
        // get no mesh. Adjust globalHeightBias in OceanDensityBlender until
        // the threshold sits between these two values.
        Debug.Log($"[Generator] Grid {s.x}×{s.y}×{s.z} built. " +
                  $"Density range: {min:F3} → {max:F3} | " +
                  $"Threshold: {biomeConfig.isoSurfaceThreshold:F3} | " +
                  $"{(min < biomeConfig.isoSurfaceThreshold && max > biomeConfig.isoSurfaceThreshold ? "OK — surface will appear" : "WARNING — threshold outside range, no mesh will generate")}");
    }

    // ─────────────────────────────────────────────
    // Single-Object Mode
    // ─────────────────────────────────────────────

    private void DriveLocal()
    {
        if (_localMC == null)
        {
            Debug.LogWarning("[Generator] No MarchingCube on this object and no chunkPrefab assigned.");
            return;
        }

        Vector3Int s = biomeConfig.gridDimensions;

        // managedByGenerator must be set FIRST to prevent Start() overwriting the injection
        _localMC.managedByGenerator = true;
        _localMC.IsGenerating = false;
        _localMC.generateCollider = biomeConfig.generateColliders;
        _localMC.width = s.x;
        _localMC.height = s.y;
        _localMC.depth = s.z;
        _localMC.terrainSurface = biomeConfig.isoSurfaceThreshold;
        _localMC.flatShaded = biomeConfig.useFlatShading;

        if (biomeConfig.baseMaterial != null)
            _localMC.terrainMaterial = biomeConfig.baseMaterial;

        // Initialize caches MeshFilter + MeshCollider references before we inject
        _localMC.Initialize();
        _localMC.injectDensityGrid = _densityGrid;
        _localMC.PopulateTerrainMap();
        _localMC.CreateMeshData();

        Debug.Log("[Generator] Local MarchingCube rebuilt.");
    }

    // ─────────────────────────────────────────────
    // Chunked Mode
    // ─────────────────────────────────────────────

    private void BuildChunks()
    {
        ClearChunks();

        Vector3Int s = biomeConfig.gridDimensions;
        int cs = biomeConfig.chunkSize;
        Transform p = chunkParent != null ? chunkParent : transform;

        int cX = Mathf.CeilToInt((float)s.x / cs);
        int cY = Mathf.CeilToInt((float)s.y / cs);
        int cZ = Mathf.CeilToInt((float)s.z / cs);

        int spawned = 0;

        for (int cx = 0; cx < cX; cx++)
            for (int cy = 0; cy < cY; cy++)
                for (int cz = 0; cz < cZ; cz++)
                {
                    if (spawned >= biomeConfig.maxActiveChunks)
                    {
                        Debug.LogWarning($"[Generator] Hit maxActiveChunks ({biomeConfig.maxActiveChunks}). " +
                                          "Raise the limit in Biome_SO.");
                        goto done;
                    }

                    Vector3 origin = new Vector3(cx * cs, cy * cs, cz * cs) * biomeConfig.voxelScale;
                    var go = Instantiate(chunkPrefab, transform.position + origin, Quaternion.identity, p);
                    go.name = $"Chunk_{cx}_{cy}_{cz}";

                    var mc = go.GetComponent<MarchingCube>();
                    if (mc != null)
                    {
                        int w = Mathf.Min(cs, s.x - cx * cs);
                        int h = Mathf.Min(cs, s.y - cy * cs);
                        int d = Mathf.Min(cs, s.z - cz * cs);

                        // managedByGenerator must be set FIRST
                        mc.managedByGenerator = true;
                        mc.IsGenerating = false;
                        mc.generateCollider = biomeConfig.generateColliders;
                        mc.width = w;
                        mc.height = h;
                        mc.depth = d;
                        mc.terrainSurface = biomeConfig.isoSurfaceThreshold;
                        mc.flatShaded = biomeConfig.useFlatShading;

                        if (biomeConfig.baseMaterial != null)
                            mc.terrainMaterial = biomeConfig.baseMaterial;

                        // Initialize before injecting so MeshFilter/Collider are cached
                        mc.Initialize();
                        mc.injectDensityGrid = Slice(cx * cs, cy * cs, cz * cs, w, h, d, s);
                        mc.PopulateTerrainMap();
                        mc.CreateMeshData();
                    }

                    _activeChunks.Add(go);
                    spawned++;
                }

    done:
        Debug.Log($"[Generator] Built {spawned} chunk(s).");
    }

    /// <summary>
    /// Extracts a [w+1, h+1, d+1] sub-array from _densityGrid so the chunk's
    /// MarchingCube can sample the +1 border neighbours at edges.
    /// </summary>
    private float[,,] Slice(int ox, int oy, int oz, int w, int h, int d, Vector3Int gs)
    {
        int sw = w + 1, sh = h + 1, sd = d + 1;
        var slice = new float[sw, sh, sd];

        for (int x = 0; x < sw; x++)
            for (int y = 0; y < sh; y++)
                for (int z = 0; z < sd; z++)
                    slice[x, y, z] = _densityGrid[
                        Mathf.Min(ox + x, gs.x - 1),
                        Mathf.Min(oy + y, gs.y - 1),
                        Mathf.Min(oz + z, gs.z - 1)];

        return slice;
    }

    private void ClearChunks()
    {
        foreach (var c in _activeChunks)
        {
            if (c == null) continue;
#if UNITY_EDITOR
            DestroyImmediate(c);
#else
            Destroy(c);
#endif
        }
        _activeChunks.Clear();
    }

    // ─────────────────────────────────────────────
    // POI Deferred Spawn
    // ─────────────────────────────────────────────

    private IEnumerator SpawnPOIsDeferred()
    {
        yield return new WaitForFixedUpdate();
        _poiSpawner.SpawnAll();
    }

    // ─────────────────────────────────────────────
    // Public Helpers
    // ─────────────────────────────────────────────

    /// <summary>Sample the built density grid at a grid coordinate.</summary>
    public float SampleDensity(Vector3Int p)
    {
        if (_densityGrid == null) return 0f;
        var s = biomeConfig.gridDimensions;
        if (p.x < 0 || p.x >= s.x || p.y < 0 || p.y >= s.y || p.z < 0 || p.z >= s.z) return 0f;
        return _densityGrid[p.x, p.y, p.z];
    }

    /// <summary>Exposed so the editor window can read it without reflection.</summary>
    public Biome_SO BiomeConfig => biomeConfig;
}