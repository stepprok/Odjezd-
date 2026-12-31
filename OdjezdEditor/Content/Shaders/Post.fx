#include "Common.fxh"

float4x4 InvView;
float3 CameraPos;
float2 ProjScale;     // Projection.M11, M22
float2 Texel;         // 1 / rozlišení scény

float AoStrength;
float VolumetricStrength;
float Exposure;
float Saturation;
float Contrast;
float GradeOn;

texture2D SceneMap;   // rgb = HDR barva, a = hloubka
sampler2D SceneSampler = sampler_state
{
    Texture = <SceneMap>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
texture2D EffectsMap; // rgb = volumetrické světlo, a = ambient occlusion
sampler2D EffectsSampler = sampler_state
{
    Texture = <EffectsMap>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

struct VsOut
{
    float4 Position : POSITION0;
    float2 Uv : TEXCOORD0;
};

VsOut QuadVS(float4 position : POSITION0, float2 uv : TEXCOORD0)
{
    VsOut o;
    o.Position = float4(position.xy, 0, 1);
    o.Uv = uv;
    return o;
}

float Depth(float2 uv)
{
    return tex2Dlod(SceneSampler, float4(uv, 0, 0)).a;
}

float3 WorldPos(float2 uv, float depth)
{
    float2 ndc = float2(uv.x * 2 - 1, 1 - uv.y * 2);
    float3 view = float3(ndc / ProjScale * depth, -depth);
    return mul(float4(view, 1), InvView).xyz;
}

float Hash(float2 p)
{
    return frac(52.9829189 * frac(dot(p, float2(0.06711056, 0.00583715))));
}

float4 EffectsPS(VsOut i) : COLOR0
{
    float depth = Depth(i.Uv);
    float noise = Hash(i.Uv / Texel);

    // SSAO: porovnává protilehlé vzorky v 1/z, rovné plochy se nezatmaví
    float radius = clamp(0.55 * ProjScale.y / depth, 0.004, 0.08);
    float aspect = Texel.x / Texel.y;
    float occlusion = 0;
    [unroll]
    for (int n = 0; n < 8; n++)
    {
        float a = n * 2.39996 + noise * 6.2831;
        float2 o = float2(cos(a) * aspect, sin(a)) * radius * ((n + 1) / 8.0);
        float d1 = Depth(i.Uv + o);
        float d2 = Depth(i.Uv - o);
        float closer = (0.5 / d1 + 0.5 / d2 - 1.0 / depth) * depth * depth;
        float range = saturate(1.6 - max(abs(depth - d1), abs(depth - d2)));
        occlusion += saturate((closer - 0.02) * 4.0) * range;
    }
    float ao = 1 - saturate(occlusion / 8.0 * 1.6) * AoStrength;

    // volumetrické světlo: pochod paprskem přes stínovou mapu
    float3 world = WorldPos(i.Uv, min(depth, 90.0));
    float3 ray = world - CameraPos;
    float len = min(length(ray), 90.0);
    float3 dir = normalize(ray);
    float stepLength = len / 20.0;
    float sunlit = 0;
    [unroll]
    for (int k = 0; k < 20; k++)
    {
        float3 p = CameraPos + dir * stepLength * (k + noise);
        float4 s = mul(float4(p, 1), LightViewProjFar);
        float2 uv = saturate(s.xy * float2(0.5, -0.5) + 0.5);
        float stored = tex2Dlod(ShadowSampler, float4(uv.x * 0.5 + 0.5, uv.y, 0, 0)).r;
        float density = exp(-max(p.y, 0) * 0.09);
        sunlit += max(step(s.z - 0.001, stored), 1 - ShadowsOn) * density;
    }
    float g = 0.55;
    float phase = (1 - g * g) / pow(1 + g * g - 2 * g * dot(dir, SunDir), 1.5);
    float scatter = sunlit * stepLength * 0.0022 * phase * VolumetricStrength;

    return float4(SunColor * scatter, ao);
}

float3 Aces(float3 x)
{
    return saturate((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14));
}

float4 CompositePS(VsOut i) : COLOR0
{
    float4 center = tex2D(SceneSampler, i.Uv);

    float3 color = center.rgb;

    float4 effects = tex2D(EffectsSampler, i.Uv + Texel * float2(1.5, 0.5))
                   + tex2D(EffectsSampler, i.Uv + Texel * float2(-0.5, 1.5))
                   + tex2D(EffectsSampler, i.Uv + Texel * float2(-1.5, -0.5))
                   + tex2D(EffectsSampler, i.Uv + Texel * float2(0.5, -1.5));
    effects *= 0.25;

    color = color * effects.a + effects.rgb;
    color = Aces(color * Exposure);
    color = pow(abs(color), 1.0 / 2.2);

    // color grade: chladné stíny, teplá světla, viněta, jemné zrno
    float luma = dot(color, float3(0.2126, 0.7152, 0.0722));
    float3 graded = lerp(float3(luma, luma, luma), color, Saturation);
    graded = (graded - 0.5) * Contrast + 0.5;
    graded *= lerp(float3(0.93, 1.00, 1.09), float3(1.07, 1.01, 0.92), smoothstep(0.1, 0.8, luma));
    float2 v = i.Uv - 0.5;
    graded *= 1 - dot(v, v) * 0.45;
    graded += (Hash(i.Uv / Texel + frac(Time) * 100) - 0.5) / 90.0;

    return float4(saturate(lerp(color, graded, GradeOn)), 1);
}

technique Effects   { pass P0 { VertexShader = compile vs_3_0 QuadVS(); PixelShader = compile ps_3_0 EffectsPS(); } }
technique Composite { pass P0 { VertexShader = compile vs_3_0 QuadVS(); PixelShader = compile ps_3_0 CompositePS(); } }
