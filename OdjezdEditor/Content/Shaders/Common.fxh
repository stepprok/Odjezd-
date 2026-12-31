// Společné funkce: procedurální HDR obloha a měkké stíny.
float3 SunDir;
float3 SunColor;
float Time;

// stíny mají dvě úrovně v jedné textuře: vlevo ostrá blízká, vpravo vzdálená
float4x4 LightViewProj;
float4x4 LightViewProjFar;
float2 ShadowOffset;   // velikost texelu ve světě (blízká, vzdálená)
float2 ShadowBias;     // v jednotkách hloubky (blízká, vzdálená)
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

// 1 = na slunci, 0 = ve stínu. PCF se 12 vzorky ve spirále.
float Shadow(float3 world, float3 normal, float nl, float angle)
{
    float slope = 1 + 2 * (1 - nl);
    float4 pn = mul(float4(world + normal * ShadowOffset.x * slope, 1), LightViewProj);
    float4 pf = mul(float4(world + normal * ShadowOffset.y * slope, 1), LightViewProjFar);
    float2 uvn = pn.xy * float2(0.5, -0.5) + 0.5;
    float2 uvf = pf.xy * float2(0.5, -0.5) + 0.5;
    float near = step(abs(uvn.x - 0.5), 0.47) * step(abs(uvn.y - 0.5), 0.47);
    float2 uv = lerp(uvf, uvn, near);
    float z = lerp(pf.z, pn.z, near) - lerp(ShadowBias.y, ShadowBias.x, near) * slope;
    float inside = step(abs(uv.x - 0.5), 0.495) * step(abs(uv.y - 0.5), 0.495);
    float radius = lerp(1.3, 2.2, near) * ShadowTexel;
    float2 turn = float2(cos(angle), sin(angle)) * radius;

    float sunlit = 0;
    [unroll]
    for (int i = 0; i < 12; i++)
    {
        float r = sqrt((i + 0.5) / 12.0);
        float2 o = float2(cos(i * 2.39996), sin(i * 2.39996)) * r;
        float2 at = uv + float2(o.x * turn.x - o.y * turn.y, o.x * turn.y + o.y * turn.x);
        float depth = tex2Dlod(ShadowSampler, float4(at.x * 0.5 + 0.5 * (1 - near), at.y, 0, 0)).r;
        sunlit += step(z, depth);
    }
    return lerp(1.0, sunlit / 12.0, inside * ShadowsOn);
}
