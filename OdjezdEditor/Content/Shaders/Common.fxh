// Společné funkce: procedurální HDR obloha a měkké stíny.
float3 SunDir;
float3 SunColor;
float Time;

float4x4 LightViewProj;
float ShadowTexel;
float ShadowsOn;

texture2D NoiseMap;
sampler2D NoiseSampler = sampler_state
{
    Texture = <NoiseMap>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Wrap; AddressV = Wrap;
};

texture2D ShadowMap;
sampler2D ShadowSampler = sampler_state
{
    Texture = <ShadowMap>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

float Noise(float2 uv)
{
    return tex2Dlod(NoiseSampler, float4(uv, 0, 0)).r;
}

float3 SkyGradient(float3 dir)
{
    float h = saturate(dir.y);
    float3 zenith = float3(0.07, 0.19, 0.52);
    float3 horizon = float3(0.62, 0.68, 0.78);
    float3 sky = lerp(horizon, zenith, pow(h, 0.55));
    float toSun = saturate(dot(dir, SunDir));
    sky += SunColor * (pow(toSun, 8.0) * 0.14 + pow(toSun, 64.0) * 0.25);
    return lerp(sky, float3(0.16, 0.15, 0.13), saturate(-dir.y * 6.0));
}

// Obloha s mraky a sluncem, hodnoty výrazně nad 1 (HDR).
float3 Sky(float3 dir)
{
    float3 sky = SkyGradient(dir);
    float2 uv = dir.xz / (abs(dir.y) + 0.12) * 0.11 + Time * float2(0.0022, 0.0009);
    float cloud = Noise(uv) * 0.62 + Noise(uv * 2.7) * 0.26 + Noise(uv * 7.1) * 0.12;
    cloud = smoothstep(0.50, 0.78, cloud) * smoothstep(0.0, 0.14, dir.y);
    float toSun = saturate(dot(dir, SunDir));
    float3 cloudColor = float3(0.80, 0.82, 0.88) + SunColor * (0.08 + pow(toSun, 6.0) * 0.45);
    sky = lerp(sky, cloudColor, cloud * 0.9);
    sky += SunColor * smoothstep(0.99955, 0.99985, dot(dir, SunDir)) * 14.0 * (1.0 - cloud);
    return sky;
}

// 1 = na slunci, 0 = ve stínu. PCF se 16 vzorky ve spirále.
float Shadow(float3 world, float bias, float angle)
{
    float4 p = mul(float4(world, 1), LightViewProj);
    float2 uv = p.xy * float2(0.5, -0.5) + 0.5;
    float inside = step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0) * step(p.z, 1.0);
    float sunlit = 0;
    [unroll]
    for (int i = 0; i < 16; i++)
    {
        float r = sqrt((i + 0.5) / 16.0) * 3.2 * ShadowTexel;
        float a = i * 2.39996 + angle;
        float depth = tex2Dlod(ShadowSampler, float4(uv + float2(cos(a), sin(a)) * r, 0, 0)).r;
        sunlit += step(p.z - bias, depth);
    }
    return lerp(1.0, sunlit / 16.0, inside * ShadowsOn);
}
