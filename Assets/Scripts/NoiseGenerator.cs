//public class NoiseGenerator
//{
//    private FastNoiseLite noise;

//    public NoiseGenerator(FastNoiseLite.NoiseType noiseType, float frequency)
//    {
//        
//    }

//    public float GetNoiseValue(float x, float y, float z = 0)
//    {
//        return noise.GetNoise(x, y, z);
//    }
//}

// NoiseGenerator.cs
public class NoiseGenerator  // ← remove ": MonoBehaviour"
{
    private FastNoiseLite noise;
    public NoiseGenerator(FastNoiseLite.NoiseType noiseType, float frequency) {
        noise = new FastNoiseLite();
        noise.SetNoiseType(noiseType);
        noise.SetFrequency(frequency);    
    }
    public float GetNoiseValue(float x, float y, float z = 0) => noise.GetNoise(x, y, z);
}
