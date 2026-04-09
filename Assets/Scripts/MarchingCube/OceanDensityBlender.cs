using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Blends multiple OceanTerrainLayer_SO layers into a final density field
/// that MarchingCubeGenerator samples. Reads world scale from Biome_SO so
/// noise coordinates match physical world-space distances.
///
/// Attach to the same GameObject as MarchingCubeGenerator.
/// </summary>
public class OceanDensityBlender : MonoBehaviour
{
    // ─────────────────────────────────────────────
    // Designer Configuration
    // ─────────────────────────────────────────────
    [Header("Terrain Layers")]
    [Tooltip("Ordered list of terrain layers blended top-to-bottom.")]
    public List<OceanTerrainLayer_SO> terrainLayers = new List<OceanTerrainLayer_SO>();

    [Header("Global Modifiers")]
    [Tooltip(
        "Multiplies the final blended density. " +
        "Raise this if the density range debug log shows values that are all too low.")]
    [Range(0.1f, 3f)] public float globalDensityScale = 1f;

    [Tooltip(
        "Vertical scale applied before the global bias. " +
        "Higher = taller terrain features, more dramatic height differences.")]
    [Range(0.1f, 5f)] public float verticalScale = 1f;

    [Tooltip(
        "Shifts the entire density field up (positive) or down (negative). " +
        "This is the primary knob for making terrain appear: raise it until the " +
        "Console density range log shows values that straddle isoSurfaceThreshold.")]
    [Range(-2f, 2f)] public float globalHeightBias = 0.3f;

    [Header("Water Column")]
    [Tooltip("Reserve the top portion of the grid as open water (no solid terrain).")]
    public bool enforceWaterColumn = true;

    [Tooltip("Fraction of grid height (from top) that stays empty. 0.2 = top 20%.")]
    [Range(0f, 0.9f)] public float waterColumnDepth = 0.2f;

    [Tooltip("Blend distance at the water column boundary. Higher = softer transition.")]
    [Range(0f, 0.2f)] public float waterColumnFalloff = 0.05f;

    [Header("POI Terrain Influence")]
    [Tooltip(
        "POIs whose flattenArea or carveSpace should affect the density grid. " +
        "Only list POIs that have those options enabled.")]
    public List<POIData_SO> terrainInfluencePOIs = new List<POIData_SO>();

    [Header("Debug")]
    [Tooltip(
        "Logs density range min/max after grid build. " +
        "Use this to tune globalHeightBias and isoSurfaceThreshold.")]
    public bool showDebugLogs = false;

    // ─────────────────────────────────────────────
    // Internal
    // ─────────────────────────────────────────────
    private Vector3 _worldscale = Vector3.one;

    public Vector3 WorldScale
    {
        get { return _worldscale; }
        set { _worldscale = value; }
    }


    // ─────────────────────────────────────────────
    // Initialisation
    // ─────────────────────────────────────────────

    /// <summary>
    /// Call before sampling. Caches worldScale from Biome_SO and initialises all noise.
    /// MarchingCubeGenerator calls this at the start of Generate().
    /// </summary>
    public void Initialise(Biome_SO biome)
    {
        WorldScale = biome != null ? biome.worldScale : Vector3.one;

        foreach (var layer in terrainLayers)
        {
            if (layer == null || !layer.enabled) continue;
            layer.noiseProfile?.Initialize();
            layer.cavernNoiseProfile?.Initialize();
        }

        if (showDebugLogs)
            Debug.Log($"[OceanDensityBlender] Initialised {terrainLayers.Count} layer(s). " +
                      $"World scale: {WorldScale}");
    }

    // ─────────────────────────────────────────────
    // Core Sampling
    // ─────────────────────────────────────────────

    /// <summary>
    /// Returns the final blended density at a grid position.
    /// Density > Biome_SO.isoSurfaceThreshold = solid terrain.
    /// </summary>
    /// <param name="gridPos">Integer voxel coordinate.</param>
    /// <param name="gridSize">Total grid dimensions from Biome_SO.</param>
    public float GetDensity(Vector3Int gridPos, Vector3Int gridSize)
    {
        // Normalised grid coordinates in [0, 1]
        float nX = gridSize.x > 1 ? (float)gridPos.x / (gridSize.x - 1) : 0f;
        float nY = gridSize.y > 1 ? (float)gridPos.y / (gridSize.y - 1) : 0f;
        float nZ = gridSize.z > 1 ? (float)gridPos.z / (gridSize.z - 1) : 0f;

        // Convert to world-space so noise frequencies match real-world metres
        Vector3 worldPos = Vector3.Scale(new Vector3(nX, nY, nZ), WorldScale);
        worldPos += transform.position;

        float density = 0f;

        foreach (var layer in terrainLayers)
        {
            if (layer == null || !layer.enabled) continue;

            float layerDensity = layer.SampleDensity(worldPos, nY);

            switch (layer.blendMode)
            {
                case LayerBlendMode.Add: density += layerDensity; break;
                case LayerBlendMode.Subtract: density -= layerDensity; break;
                case LayerBlendMode.Multiply: density *= layerDensity; break;
                case LayerBlendMode.Override: density = layerDensity; break;
            }
        }

        // Global modifiers
        density = density * verticalScale + globalHeightBias;
        density *= globalDensityScale;

        // Water column — forces the top portion empty
        if (enforceWaterColumn)
        {
            float waterMask = Mathf.SmoothStep(
                waterColumnDepth - waterColumnFalloff,
                waterColumnDepth + waterColumnFalloff,
                nY);
            density *= waterMask;
        }

        // POI terrain influence (flatten / carve)
        density = ApplyPOIInfluences(density, worldPos, nY);

        return density;
    }

    // ─────────────────────────────────────────────
    // POI Terrain Influence
    // ─────────────────────────────────────────────

    private float ApplyPOIInfluences(float density, Vector3 worldPos, float normalizedY)
    {
        foreach (var poi in terrainInfluencePOIs)
        {
            if (poi == null) continue;

            // Use manualPosition for both modes — POISpawner writes auto-placed
            // positions back into manualPosition when it resolves placement.
            Vector3 poiPos = poi.manualPosition;

            float dist = Vector2.Distance(
                new Vector2(worldPos.x, worldPos.z),
                new Vector2(poiPos.x, poiPos.z));

            if (poi.flattenArea && dist < poi.flattenRadius)
            {
                float flatMask = 1f - Mathf.SmoothStep(
                    poi.flattenRadius * (1f - poi.flattenFalloff),
                    poi.flattenRadius, dist);
                // Pull density toward a stable seabed value
                density = Mathf.Lerp(density, 0.6f, flatMask);
            }

            if (poi.carveSpace && dist < poi.carveRadius)
            {
                float carveMask = 1f - Mathf.SmoothStep(
                    poi.carveRadius * 0.5f, poi.carveRadius, dist);
                density -= carveMask * 1.5f;
            }
        }
        return density;
    }

    // ─────────────────────────────────────────────
    // Editor Helpers
    // ─────────────────────────────────────────────

    /// <summary>Create an in-memory layer SO and add it. Save as an asset in the Editor.</summary>
    public OceanTerrainLayer_SO CreateAndAddLayer(OceanLayerType type)
    {
        var layer = ScriptableObject.CreateInstance<OceanTerrainLayer_SO>();
        layer.layerType = type;
        layer.ApplyLayerTypeDefaults();
        terrainLayers.Add(layer);
        return layer;
    }

    private void OnValidate()
    {
        foreach (var layer in terrainLayers)
            layer?.noiseProfile?.Initialize();
    }
}