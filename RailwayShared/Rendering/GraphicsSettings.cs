namespace RailwayShared.Rendering;

public class GraphicsSettings
{
    public bool Shadows = true;
    public bool AmbientOcclusion = true;
    public bool Volumetric = true;
    public bool Reflections = true;
    public bool Particles = true;
    public bool ColorGrade = true;

    public float SunAzimuth = 52f;      // stupně
    public float SunElevation = 27f;
    public float Exposure = 1.0f;
    public float Saturation = 1.12f;
    public float Contrast = 1.06f;
    public float VolumetricStrength = 1.0f;
    public float Puddles = 1.0f;
}
