using UnityEngine;

[CreateAssetMenu(menuName = "Terrain/Noise Profile")]
public class NoiseProfile_SO : ScriptableObject
{
    public enum FractalType { None, FBm, Ridged, PingPong }

    [Header("Base Settings")]
    public FastNoiseLite.NoiseType noiseType = FastNoiseLite.NoiseType.Perlin;
    public FractalType fractalType = FractalType.FBm;
    [Range(0.001f, 0.1f)] public float frequency = 0.01f;
    public Vector3 offset;
    
    [Header("Fractal Settings")]
    [Range(1, 8)] public int octaves = 4;
    [Range(1, 4)] public float lacunarity = 2f;
    [Range(0, 1)] public float persistence = 0.5f;
    
    [Header("Domain Warp")]
    public bool enableDomainWarp;
    public FastNoiseLite.DomainWarpType domainWarpType;
    [Range(0, 1)] public float warpAmplitude = 0.5f;

    private FastNoiseLite _baseNoise;
    private FastNoiseLite _domainWarp;

    public void Initialize()
    {
        ConfigureBaseNoise();
        if(enableDomainWarp) ConfigureDomainWarp();
    }

    private void ConfigureBaseNoise()
    {
        _baseNoise = new FastNoiseLite();
        _baseNoise.SetNoiseType(noiseType);
        _baseNoise.SetFrequency(frequency);

        if(fractalType != FractalType.None)
        {
            _baseNoise.SetFractalType((FastNoiseLite.FractalType)fractalType);
            _baseNoise.SetFractalOctaves(octaves);
            _baseNoise.SetFractalLacunarity(lacunarity);
            _baseNoise.SetFractalGain(persistence);
        }
    }

    private void ConfigureDomainWarp()
    {
        _domainWarp = new FastNoiseLite();
        _domainWarp.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        _domainWarp.SetDomainWarpType(domainWarpType);
        _domainWarp.SetDomainWarpAmp(warpAmplitude);
    }

    public float GetNoise(Vector3 position)
    {
        if (_baseNoise == null) Initialize(); // ← guard against domain reload
        Vector3 warpedPos = enableDomainWarp ? WarpPosition(position) : position;
        return _baseNoise.GetNoise(
            warpedPos.x + offset.x,
            warpedPos.y + offset.y,
            warpedPos.z + offset.z);
    }

    private Vector3 WarpPosition(Vector3 pos)
    {
        Vector3 warped = pos;
        _domainWarp.DomainWarp(ref warped.x, ref warped.y, ref warped.z);
        return warped;
    }
}