using UnityEngine;

/// <summary>
/// Defines a single terrain layer (seabed, cavern, abyss, etc.) for the ocean biome.
/// Stack multiple layers in OceanDensityBlender to compose complex underwater terrain.
/// </summary>
[CreateAssetMenu(fileName = "New Terrain Layer", menuName = "Ocean Biome/Terrain Layer")]
public class OceanTerrainLayer_SO : ScriptableObject
{
    // ─────────────────────────────────────────────
    // Identity
    // ─────────────────────────────────────────────
    [Header("Layer Identity")]
    [Tooltip("Display name shown in the editor panel.")]
    public string layerName = "New Layer";

    [Tooltip("Preset type. Drives the smart defaults below — change anytime.")]
    public OceanLayerType layerType = OceanLayerType.Seabed;

    [Tooltip("Master weight for this layer's contribution. 0 = off, 1 = full.")]
    [Range(0f, 1f)] public float blendWeight = 1f;

    [Tooltip("Toggle this layer without removing it.")]
    public bool enabled = true;

    // ─────────────────────────────────────────────
    // Noise
    // ─────────────────────────────────────────────
    [Header("Noise Profile")]
    [Tooltip("Primary noise asset that drives this layer's shape.")]
    public NoiseProfile_SO noiseProfile;

    // ─────────────────────────────────────────────
    // Height & Depth
    // ─────────────────────────────────────────────
    [Header("Height & Depth")]
    [Tooltip(
        "Vertical centre of this layer as a fraction of the total grid height. " +
        "0 = top of the grid, 1 = bottom. A seabed sits near 1, a ceiling near 0.")]
    [Range(0f, 1f)] public float baseDepth = 0.5f;

    [Tooltip(
        "How much the noise displaces terrain away from baseDepth. " +
        "Higher = more dramatic hills and valleys.")]
    [Range(0f, 1f)] public float heightVariance = 0.2f;

    [Tooltip(
        "Remaps raw noise output [-1,1] before it feeds the density formula. " +
        "Default is a straight linear ramp. Use S-curves for softer transitions, " +
        "stepped curves for terracing.")]
    public AnimationCurve heightRemap = AnimationCurve.Linear(-1f, 0f, 1f, 1f);

    // ─────────────────────────────────────────────
    // Surface Character
    // ─────────────────────────────────────────────
    [Header("Surface Character")]
    [Tooltip(
        "Smoothing: blends density toward 0.5 before edginess is applied. " +
        "High values produce rolling, rounded terrain. Applied first so edginess " +
        "can then sharpen the softened result.")]
    [Range(0f, 1f)] public float smoothing = 0.5f;

    [Tooltip(
        "Edginess: pushes density values toward 0 or 1 (empty or solid), " +
        "creating sharper cliff faces and rock edges. Applied after smoothing.")]
    [Range(0f, 1f)] public float edginess = 0.3f;

    [Tooltip(
        "Overhang strength: inverts mid-range densities using a second noise pass, " +
        "creating ledges, archways, and cave ceilings. 0 = no overhangs.")]
    [Range(0f, 1f)] public float overhangStrength = 0f;

    [Tooltip(
        "Overhang scale: frequency multiplier for the overhang noise pass. " +
        "Lower values = large sweeping overhangs. Higher = small frequent nooks.")]
    [Range(0.1f, 5f)] public float overhangScale = 1f;

    // ─────────────────────────────────────────────
    // Cavern / Tunnel Settings
    // ─────────────────────────────────────────────
    [Header("Cavern & Tunnel Settings")]
    [Tooltip("Punch hollow caverns through the terrain using a secondary noise pass.")]
    public bool enableCaverns = false;

    [Tooltip("Separate noise asset used to carve cavern shapes. Should differ from the primary noise.")]
    public NoiseProfile_SO cavernNoiseProfile;

    [Tooltip(
        "Density threshold for cavern carving. Voxels whose cavern noise magnitude " +
        "falls below this are carved out. Lower = bigger caverns.")]
    [Range(0f, 1f)] public float cavernThreshold = 0.45f;

    [Tooltip("Spatial scale of caverns. Higher = larger individual cave chambers.")]
    [Range(0.1f, 10f)] public float cavernSize = 2f;

    [Tooltip(
        "Vertical bias for cavern placement. Negative values push caverns toward " +
        "the bottom of the grid; positive pushes them toward the top.")]
    [Range(-1f, 1f)] public float cavernVerticalBias = -0.3f;

    // ─────────────────────────────────────────────
    // Abyssal / Deep-Water Features
    // ─────────────────────────────────────────────
    [Header("Abyssal Features")]
    [Tooltip("Pull terrain downward in a region to create a trench or abyss.")]
    public bool enableAbyssalDrop = false;

    [Tooltip("How far the abyss drops relative to normal terrain. 1 = maximum drop.")]
    [Range(0f, 1f)] public float abyssalDepth = 0.8f;

    [Tooltip("Horizontal radius of the abyssal zone in world units.")]
    [Range(1f, 200f)] public float abyssalRadius = 40f;

    [Tooltip("World-space XZ centre of the abyss. Leave at zero to place at grid centre.")]
    public Vector3 abyssalCenter = Vector3.zero;

    [Tooltip("Transition distance between normal terrain and the abyss edge.")]
    [Range(0f, 50f)] public float abyssalFalloff = 15f;

    // ─────────────────────────────────────────────
    // Floor Clamp
    // ─────────────────────────────────────────────
    [Header("Floor Clamp")]
    [Tooltip("Force terrain solid below a certain normalised depth. Useful for flat abyssal plains.")]
    public bool enableFloorClamp = false;

    [Tooltip(
        "Normalised Y depth (0 = top, 1 = bottom) below which terrain is forced solid. " +
        "e.g. 0.9 keeps the very bottom of the grid always filled.")]
    [Range(0f, 1f)] public float floorClampDepth = 0.9f;

    // ─────────────────────────────────────────────
    // Seabed Detail
    // ─────────────────────────────────────────────
    [Header("Seabed Detail")]
    [Tooltip("Add a high-frequency ripple pass on top of the base density (sand, gravel texture).")]
    public bool enableSeabedDetail = false;

    [Tooltip("Amplitude of the ripple. Keep small (< 0.15) to avoid overriding the base shape.")]
    [Range(0f, 0.5f)] public float detailAmplitude = 0.05f;

    [Tooltip("Frequency of ripples as a multiplier on top of the primary noise frequency.")]
    [Range(1f, 20f)] public float detailFrequency = 8f;

    // ─────────────────────────────────────────────
    // Blending
    // ─────────────────────────────────────────────
    [Header("Layer Blending")]
    [Tooltip(
        "How this layer combines with layers below it in the stack:\n" +
        "Add = accumulate density (most layers use this)\n" +
        "Subtract = carve out terrain\n" +
        "Multiply = amplify or suppress existing shapes\n" +
        "Override = replace everything below")]
    public LayerBlendMode blendMode = LayerBlendMode.Add;

    [Tooltip("Restrict this layer to a normalised Y-depth band so it only appears at certain depths.")]
    public bool enableDepthMask = false;

    [Tooltip("Normalised Y below which this layer fades in (0 = top).")]
    [Range(0f, 1f)] public float depthMaskMin = 0f;

    [Tooltip("Normalised Y above which this layer fades out (1 = bottom).")]
    [Range(0f, 1f)] public float depthMaskMax = 1f;

    [Tooltip("Softness of the depth mask edges. 0 = hard cut, 0.5 = very gradual.")]
    [Range(0f, 0.5f)] public float depthMaskFalloff = 0.05f;

    // ─────────────────────────────────────────────
    // Density Sampling — every field above is used here
    // ─────────────────────────────────────────────

    /// <summary>
    /// Returns this layer's density contribution at the given world position.
    /// normalizedY is the grid Y coordinate remapped to [0,1] (0 = top, 1 = bottom).
    /// </summary>
    public float SampleDensity(Vector3 worldPos, float normalizedY)
    {
        if (!enabled || noiseProfile == null) return 0f;

        // ── 1. Raw noise → [-1, 1] ──────────────────────────────────────────
        float rawNoise = noiseProfile.GetNoise(worldPos);

        // ── 2. AnimationCurve remap ─────────────────────────────────────────
        // heightRemap expects input in [-1, 1] and should output [0, 1].
        float remapped = heightRemap.Evaluate(rawNoise);

        // ── 3. Smoothing ────────────────────────────────────────────────────
        // Pull toward 0.5 first so edginess sharpens an already-rounded result.
        remapped = Mathf.Lerp(remapped, 0.5f, smoothing);

        // ── 4. Edginess ─────────────────────────────────────────────────────
        // Push values toward 0 or 1 to create hard rock faces.
        float edgeTarget = remapped < 0.5f ? 0f : 1f;
        remapped = Mathf.Lerp(remapped, edgeTarget, edginess);

        // ── 5. Overhang ─────────────────────────────────────────────────────
        // A second noise pass inverts mid-range densities to create ledges and arches.
        if (overhangStrength > 0f)
        {
            float overhangNoise = noiseProfile.GetNoise(worldPos * overhangScale);
            // midMask peaks at 1 when remapped == 0.5, falls to 0 at 0 and 1.
            float midMask = 1f - Mathf.Abs(remapped - 0.5f) * 2f;
            remapped -= overhangNoise * midMask * overhangStrength;
        }

        // ── 6. Base density from depth offset ───────────────────────────────
        // (1 - baseDepth) shifts the layer so it is centred at baseDepth.
        // Subtracting normalizedY means: deeper voxels get higher density = more solid.
        // heightVariance * 5 scales the effect into a useful range.
        float density = (remapped + (1f - baseDepth) - normalizedY) * (heightVariance * 5f);

        // ── 7. Seabed ripple detail ─────────────────────────────────────────
        if (enableSeabedDetail)
        {
            // detailFrequency is a multiplier on the world position, not a separate noise.
            float detail = noiseProfile.GetNoise(worldPos * detailFrequency) * detailAmplitude;
            density += detail;
        }

        // ── 8. Cavern carving ───────────────────────────────────────────────
        if (enableCaverns && cavernNoiseProfile != null)
        {
            // Sample cavern noise at a lower frequency (divided by cavernSize).
            float cavernNoise = cavernNoiseProfile.GetNoise(worldPos / cavernSize);

            // Carve where the absolute cavern noise is below the threshold —
            // this creates tube-like hollow regions.
            float cavernMask = 1f - Mathf.InverseLerp(
                cavernThreshold - 0.1f, cavernThreshold, Mathf.Abs(cavernNoise));

            // Vertical bias: push caverns deeper (negative bias) or higher.
            float verticalFactor = Mathf.Clamp01(normalizedY - cavernVerticalBias);

            density -= cavernMask * verticalFactor * blendWeight;
        }

        // ── 9. Abyssal drop ─────────────────────────────────────────────────
        if (enableAbyssalDrop)
        {
            float dist = Vector2.Distance(
                new Vector2(worldPos.x, worldPos.z),
                new Vector2(abyssalCenter.x, abyssalCenter.z));
            float abyssMask = 1f - Mathf.SmoothStep(
                abyssalRadius - abyssalFalloff, abyssalRadius, dist);
            density -= abyssMask * abyssalDepth;
        }

        // ── 10. Depth mask ───────────────────────────────────────────────────
        if (enableDepthMask)
        {
            // lo fades in from depthMaskMin downward; hi fades out at depthMaskMax.
            float lo = Mathf.SmoothStep(
                depthMaskMin, depthMaskMin + depthMaskFalloff, normalizedY);
            float hi = 1f - Mathf.SmoothStep(
                depthMaskMax - depthMaskFalloff, depthMaskMax, normalizedY);
            density *= lo * hi;
        }

        // ── 11. Floor clamp ──────────────────────────────────────────────────
        // Uses normalizedY (0 top, 1 bottom) — forces solid below floorClampDepth.
        if (enableFloorClamp && normalizedY > floorClampDepth)
            density = Mathf.Max(density, 1f);

        return density * blendWeight;
    }

    // ─────────────────────────────────────────────
    // Smart Defaults
    // ─────────────────────────────────────────────

    /// <summary>Apply preset values when the layer type is set in the editor.</summary>
    public void ApplyLayerTypeDefaults()
    {
        switch (layerType)
        {
            case OceanLayerType.Seabed:
                layerName = "Seabed";
                baseDepth = 0.15f;
                heightVariance = 0.25f;
                smoothing = 0.7f;
                edginess = 0.2f;
                overhangStrength = 0f;
                enableCaverns = false;
                enableAbyssalDrop = false;
                enableSeabedDetail = true;
                detailAmplitude = 0.05f;
                detailFrequency = 8f;
                enableFloorClamp = true;
                floorClampDepth = 0.95f;
                break;

            case OceanLayerType.RockyReef:
                layerName = "Rocky Reef";
                baseDepth = 0.3f;
                heightVariance = 0.4f;
                smoothing = 0.2f;
                edginess = 0.7f;
                overhangStrength = 0.2f;
                overhangScale = 1.5f;
                enableCaverns = false;
                break;

            case OceanLayerType.Cavern:
                layerName = "Cavern";
                baseDepth = 0.5f;
                heightVariance = 0.5f;
                smoothing = 0.3f;
                edginess = 0.6f;
                overhangStrength = 0.8f;
                overhangScale = 2f;
                enableCaverns = true;
                cavernThreshold = 0.4f;
                cavernSize = 3f;
                cavernVerticalBias = -0.2f;
                enableDepthMask = true;
                depthMaskMin = 0.1f;
                depthMaskMax = 0.9f;
                depthMaskFalloff = 0.1f;
                break;

            case OceanLayerType.Tunnel:
                layerName = "Tunnel";
                baseDepth = 0.5f;
                smoothing = 0.1f;
                edginess = 0.5f;
                overhangStrength = 1f;
                enableCaverns = true;
                cavernThreshold = 0.3f;
                cavernSize = 1.5f;
                cavernVerticalBias = 0f;
                break;

            case OceanLayerType.Abyss:
                layerName = "Abyss";
                baseDepth = 0.9f;
                heightVariance = 0.15f;
                smoothing = 0.3f;
                edginess = 0.5f;
                enableAbyssalDrop = true;
                abyssalDepth = 0.85f;
                abyssalRadius = 60f;
                abyssalFalloff = 20f;
                break;

            case OceanLayerType.HydrothermalVent:
                layerName = "Hydrothermal Vent";
                baseDepth = 0.8f;
                heightVariance = 0.6f;
                smoothing = 0.1f;
                edginess = 0.9f;
                overhangStrength = 0.4f;
                enableAbyssalDrop = true;
                abyssalDepth = 0.3f;
                abyssalRadius = 10f;
                abyssalFalloff = 5f;
                break;

            case OceanLayerType.CoralFormation:
                layerName = "Coral Formation";
                baseDepth = 0.2f;
                heightVariance = 0.5f;
                smoothing = 0.1f;
                edginess = 0.8f;
                overhangStrength = 0.3f;
                overhangScale = 3f;
                enableSeabedDetail = true;
                detailAmplitude = 0.15f;
                detailFrequency = 12f;
                break;
        }
    }
}

public enum OceanLayerType
{
    Seabed,
    RockyReef,
    Cavern,
    Tunnel,
    Abyss,
    HydrothermalVent,
    CoralFormation,
    Custom
}

public enum LayerBlendMode
{
    Add,        // Accumulate density (most layers)
    Subtract,   // Carve out terrain
    Multiply,   // Amplify or suppress existing shapes
    Override    // Replace all layers below
}
