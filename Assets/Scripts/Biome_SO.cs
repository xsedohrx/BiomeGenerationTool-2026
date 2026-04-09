using UnityEngine;

public enum NoiseType { Perlin, Cellular, Simplex }
public enum POIType { Auto, Manual }

[CreateAssetMenu(fileName = "New Biome", menuName = "Scriptable Objects/Biome")]
public class Biome_SO : ScriptableObject
{

    // ─────────────────────────────────────────────
    // Terrain Grid — read by MarchingCubeGenerator
    // ─────────────────────────────────────────────
    [Header("Terrain Grid")]
    [Tooltip("Total voxel dimensions of the world. X and Z are horizontal, Y is vertical.")]
    public Vector3Int gridDimensions = new Vector3Int(64, 32, 64);

    [Tooltip("Size of each voxel in world units. Scales the entire terrain uniformly.")]
    public float voxelScale = 1f;

    [Tooltip("Voxel size per chunk when using chunked mode.")]
    [Range(8, 64)] public int chunkSize = 16;

    [Tooltip("Maximum number of chunks to spawn. Raise if you get a cutoff warning.")]
    [Range(1, 512)] public int maxActiveChunks = 64;

    // ─────────────────────────────────────────────
    // Iso Surface — read by MarchingCube via DriveLocal / BuildChunks
    // ─────────────────────────────────────────────
    [Header("Iso Surface")]
    [Tooltip(
        "The density threshold that separates solid terrain from empty space. " +
        "Values above this = solid. Tune this alongside GlobalHeightBias in OceanDensityBlender. " +
        "Typical working range: 0.3 – 0.6.")]
    [Range(0f, 1f)] public float isoSurfaceThreshold = 0.45f;

    // ─────────────────────────────────────────────
    // Visuals — read by MarchingCube.BuildMesh
    // ─────────────────────────────────────────────
    [Header("Visuals")]
    [Tooltip("Flat shading gives a low-poly look. Smooth shading interpolates normals.")]
    public bool useFlatShading = true;

    [Tooltip("Material applied to every generated mesh chunk.")]
    public Material baseMaterial;

    // ─────────────────────────────────────────────
    // World Scale — read by OceanDensityBlender
    // ─────────────────────────────────────────────
    [Header("World Scale")]
    [Tooltip(
        "Maps normalised grid coordinates [0,1] to world-space units. " +
        "Set this to match your desired world size in metres. " +
        "e.g. (100, 50, 100) makes the terrain 100m wide and 50m tall.")]
    public Vector3 worldScale = new Vector3(100f, 50f, 100f);

    // ─────────────────────────────────────────────
    // Performance — read by MarchingCubeGenerator
    // ─────────────────────────────────────────────
    [Header("Performance")]
    [Tooltip("Bake MeshCollider on each chunk. Disable for non-walkable decorative terrain.")]
    public bool generateColliders = true;

    // ─────────────────────────────────────────────
    // Atmosphere — read by post-process / fog systems (hook up in your camera stack)
    // ─────────────────────────────────────────────
    [Header("Atmosphere")]
    [Tooltip("Underwater fog tint. Wire this into your camera fog or post-process volume.")]
    public Color fogColor = new Color(0.1f, 0.2f, 0.4f, 0.8f);

    [Tooltip("Exponential fog density. Wire into your fog system.")]
    [Range(0f, 0.1f)] public float fogDensity = 0.02f;

    [Tooltip("Caustics overlay intensity. Wire into your caustics shader parameter.")]
    [Range(0f, 1f)] public float causticsIntensity = 0.5f;
}
