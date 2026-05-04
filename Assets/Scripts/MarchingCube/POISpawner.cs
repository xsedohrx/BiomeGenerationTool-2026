using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Handles runtime placement and instantiation of Points of Interest.
/// Works in both Auto mode (finds valid terrain positions) and Manual mode (designer-set positions).
/// Attach to the same GameObject as MarchingCubeGenerator.
/// </summary>
public class POISpawner : MonoBehaviour
{
    // ─────────────────────────────────────────────
    // Config
    // ─────────────────────────────────────────────
    [Header("POI Definitions")]
    [Tooltip("All POI definitions to spawn in this biome.")]
    public List<POIData_SO> poiDefinitions = new List<POIData_SO>();

    [Header("Auto-Placement Settings")]
    [Tooltip("How many random candidate positions to test when placing an Auto POI.")]
    [Range(10, 200)] public int placementAttempts = 50;

    [Tooltip("Layer mask for terrain surface raycasts during auto-placement.")]
    public LayerMask terrainLayerMask;

    [Tooltip("Raycast distance used to snap POIs to terrain surface.")]
    [Range(1f, 500f)] public float snapRayDistance = 300f;

    [Header("Grid Reference")]
    [Tooltip("Grid dimensions used to compute world bounds.")]
    public Vector3Int gridDimensions = new Vector3Int(128, 64, 128);
    private OceanDensityBlender _blender;
    private void Awake() => _blender = GetComponent<OceanDensityBlender>();
    [Header("Debug")]
    public bool drawGizmosInEditor = true;
    public bool showPlacementLogs = false;

    // ─────────────────────────────────────────────
    // State
    // ─────────────────────────────────────────────

    private List<PlacedPOI> _placedPOIs = new List<PlacedPOI>();
    private List<GameObject> _spawnedObjects = new List<GameObject>();

    private Vector3 GetWorldSize() =>
    Vector3.Scale(gridDimensions, _blender != null ? _blender.WorldScale : Vector3.one);

    // ─────────────────────────────────────────────
    // Public API
    // ─────────────────────────────────────────────

    /// <summary>Clear existing spawns and place all POIs fresh.</summary>
    public void SpawnAll()
    {
        ClearAll();
        _placedPOIs.Clear();

        foreach (var poi in poiDefinitions)
        {
            if (poi == null) continue;
            TrySpawnPOI(poi);
        }
    }

    /// <summary>Destroy all spawned objects.</summary>
    public void ClearAll()
    {
        foreach (var obj in _spawnedObjects)
        {
            if (obj != null)
#if UNITY_EDITOR
                DestroyImmediate(obj);
#else
                Destroy(obj);
#endif
        }
        _spawnedObjects.Clear();
    }

    /// <summary>Returns all successfully placed POI data (used by OceanDensityBlender).</summary>
    public IReadOnlyList<PlacedPOI> PlacedPOIs => _placedPOIs;

    // ─────────────────────────────────────────────
    // Placement Logic
    // ─────────────────────────────────────────────

    private void TrySpawnPOI(POIData_SO poi)
    {
        Vector3 spawnPos = Vector3.zero;
        Vector3 surfaceNormal = Vector3.up;
        bool placed = false;

        if (poi.placementMode == POIPlacementMode.Manual)
        {
            spawnPos = poi.manualPosition;
            if (poi.snapToSurface)
                spawnPos = SnapToSurface(spawnPos, poi.surfaceOffset, out surfaceNormal);
            placed = true;
        }
        else
        {
            // Auto: try random positions until we find one that satisfies all constraints
            for (int attempt = 0; attempt < placementAttempts; attempt++)
            {
                Vector3 candidate = GetRandomCandidatePosition(poi);

                if (!IsFarEnoughFromOthers(candidate, poi))
                    continue;

                if (!IsInDepthRange(candidate, poi))
                    continue;

                if (poi.snapToSurface)
                    candidate = SnapToSurface(candidate, poi.surfaceOffset, out surfaceNormal);

                spawnPos = candidate;
                placed = true;

                if (showPlacementLogs)
                    Debug.Log($"[POISpawner] Placed '{poi.poiName}' at {spawnPos} after {attempt + 1} attempt(s).");
                break;
            }

            if (!placed && showPlacementLogs)
                Debug.LogWarning($"[POISpawner] Could not place '{poi.poiName}' after {placementAttempts} attempts.");
        }

        if (!placed) return;

        // Record placement so density blender can read it
        var record = new PlacedPOI { data = poi, position = spawnPos };
        _placedPOIs.Add(record);

        // Instantiate prefab
        SpawnPrefab(poi, spawnPos, surfaceNormal);
    }

    private Vector3 GetRandomCandidatePosition(POIData_SO poi)
    {
        Vector3 worldSize = Vector3.Scale(gridDimensions, GetWorldSize());

        float x = transform.position.x + Random.Range(0f, worldSize.x);
        float z = transform.position.z + Random.Range(0f, worldSize.z);

        // Y from depth range
        float yMin = transform.position.y + worldSize.y * poi.minDepth;
        float yMax = transform.position.y + worldSize.y * poi.maxDepth;
        float y = Random.Range(yMin, yMax);

        return new Vector3(x, y, z);
    }

    private Vector3 SnapToSurface(Vector3 pos, float offset, out Vector3 normal)
    {
        normal = Vector3.up;
        // Raycast downward from above to find terrain surface
        Ray ray = new Ray(pos + Vector3.up * snapRayDistance * 0.5f, Vector3.down);
        if (Physics.Raycast(ray, out RaycastHit hit, snapRayDistance, terrainLayerMask))
        {
            normal = hit.normal;
            return hit.point + normal * offset;
        }
        return pos;
    }

    private bool IsFarEnoughFromOthers(Vector3 candidate, POIData_SO poi)
    {
        foreach (var placed in _placedPOIs)
        {
            if (placed.data.category != poi.category) continue;
            if (Vector3.Distance(candidate, placed.position) < poi.exclusionRadius)
                return false;
        }
        return true;
    }

    private bool IsInDepthRange(Vector3 pos, POIData_SO poi)
    {
        Vector3 worldSize = Vector3.Scale(gridDimensions, GetWorldSize());
        float normalizedY = Mathf.InverseLerp(
            transform.position.y,
            transform.position.y + worldSize.y,
            pos.y);
        return normalizedY >= poi.minDepth && normalizedY <= poi.maxDepth;
    }

    private void SpawnPrefab(POIData_SO poi, Vector3 position, Vector3 surfaceNormal)
    {
        if (poi.prefabOptions == null || poi.prefabOptions.Length == 0) return;

        // Pick a random prefab
        GameObject prefab = poi.prefabOptions[Random.Range(0, poi.prefabOptions.Length)];
        if (prefab == null) return;

        // Rotation
        Quaternion baseRot = poi.alignToSurfaceNormal ? Quaternion.FromToRotation(Vector3.up, surfaceNormal) : Quaternion.identity;
        Quaternion rotation = poi.randomiseRotation
            ? baseRot * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f)
            : baseRot;

        // Scale
        float scale = Random.Range(poi.scaleRange.x, poi.scaleRange.y);

        GameObject instance = Instantiate(prefab, position, rotation, transform);
        instance.transform.localScale = Vector3.one * scale;
        instance.name = $"POI_{poi.poiName}";

        _spawnedObjects.Add(instance);

        // Spawn decorations
        if (poi.decorations != null)
        {
            foreach (var deco in poi.decorations)
                SpawnDecorations(deco, position);
        }
    }

    private void SpawnDecorations(POIDecoration deco, Vector3 centre)
    {
        if (deco.prefab == null) return;

        for (int i = 0; i < deco.count; i++)
        {
            Vector2 rand2D = Random.insideUnitCircle * deco.scatterRadius;
            Vector3 pos = centre + new Vector3(rand2D.x, 0f, rand2D.y);
            Vector3 norm = Vector3.up;

            if (deco.snapToTerrain)
                pos = SnapToSurface(pos, 0f, out norm);

            Quaternion baseRot = deco.alignToSurfaceNormal ? Quaternion.FromToRotation(Vector3.up, norm) : Quaternion.identity;
            Quaternion rot = baseRot * Quaternion.Euler(0, Random.Range(0f, 360f), 0);

            GameObject instance = Instantiate(deco.prefab, pos, rot, transform);
            _spawnedObjects.Add(instance);
        }
    }

    // ─────────────────────────────────────────────
    // Gizmos
    // ─────────────────────────────────────────────

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (!drawGizmosInEditor) return;

        foreach (var placed in _placedPOIs)
        {
            if (placed.data == null) continue;
            Gizmos.color = placed.data.gizmoColor;
            Gizmos.DrawSphere(placed.position, 1.5f);
            Gizmos.DrawWireSphere(placed.position, placed.data.exclusionRadius);

            if (placed.data.flattenArea)
            {
                Gizmos.color = new Color(0f, 1f, 0.5f, 0.2f);
                Gizmos.DrawSphere(placed.position, placed.data.flattenRadius);
            }

            if (placed.data.carveSpace)
            {
                Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.2f);
                Gizmos.DrawSphere(placed.position, placed.data.carveRadius);
            }

            UnityEditor.Handles.Label(
                placed.position + Vector3.up * 2.5f,
                $"{placed.data.poiName}\n[{placed.data.category}]");
        }

        // Preview unplaced manual POIs
        if (poiDefinitions == null) return;
        foreach (var poi in poiDefinitions)
        {
            if (poi == null || poi.placementMode != POIPlacementMode.Manual) continue;
            Gizmos.color = poi.gizmoColor;
            Gizmos.DrawWireSphere(poi.manualPosition, 2f);
            UnityEditor.Handles.Label(poi.manualPosition + Vector3.up * 2.5f, poi.poiName);
        }
    }
#endif
}

/// <summary>Runtime record of a successfully placed POI.</summary>
[System.Serializable]
public class PlacedPOI
{
    public POIData_SO data;
    public Vector3 position;
}