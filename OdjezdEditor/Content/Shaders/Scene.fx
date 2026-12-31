#include "Common.fxh"

float4x4 ViewProj;
float4x4 InvViewProj;
float3 CameraPos;

float Translucency;   // subsurface scattering (listí)
float Emissive;       // náhled stavby a výběr
float BumpStrength;   // síla normal mapy
float DetailStrength; // druhá, hrubší vrstva normal mapy
float Puddles;        // kaluže s odrazem (jen zem)
float ClipOn;         // 1 při kreslení odrazu
float ClipHeight;
float ReflectionOn;
float3 HeadPos;       // čelní reflektor vlaku
float3 HeadDir;
float HeadOn;

texture2D AlbedoMap;
sampler2D AlbedoSampler = sampler_state
{
    Texture = <AlbedoMap>;
    MinFilter = Anisotropic; MagFilter = Linear; MipFilter = Linear; MaxAnisotropy = 8;
    AddressU = Wrap; AddressV = Wrap;
};
texture2D NormalMap;
sampler2D NormalSampler = sampler_state
{
    Texture = <NormalMap>;
    MinFilter = Anisotropic; MagFilter = Linear; MipFilter = Linear; MaxAnisotropy = 8;
    AddressU = Wrap; AddressV = Wrap;
};
texture2D OrmMap;   // R = ambient occlusion, G = roughness, B = metalness
sampler2D OrmSampler = sampler_state
{
    Texture = <OrmMap>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Wrap; AddressV = Wrap;
};
texture2D ReflectionMap;
sampler2D ReflectionSampler = sampler_state
{
    Texture = <ReflectionMap>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

struct VsIn
{
    float4 Position : POSITION0;
    float3 Normal : NORMAL0;
    float3 Tangent : TANGENT0;
    float3 Bitangent : BINORMAL0;
    float2 Uv : TEXCOORD0;
    float4 Color : COLOR0;
};

struct VsOut
{
    float4 Position : POSITION0;
    float2 Uv : TEXCOORD0;
    float3 World : TEXCOORD1;
    float3 Normal : TEXCOORD2;
    float3 Tangent : TEXCOORD3;
    float3 Bitangent : TEXCOORD4;
    float4 Clip : TEXCOORD5;
    float4 Color : COLOR0;
};

VsOut LitVS(VsIn i)
{
    VsOut o;
    o.Position = mul(i.Position, ViewProj);
    o.Clip = o.Position;
    o.World = i.Position.xyz;
    o.Normal = i.Normal;
    o.Tangent = i.Tangent;
    o.Bitangent = i.Bitangent;
    o.Uv = i.Uv;
    o.Color = i.Color;
    return o;
}

float4 LitPS(VsOut i) : COLOR0
{
    clip(lerp(1.0, i.World.y - ClipHeight, ClipOn));

    float3 albedo = pow(abs(tex2D(AlbedoSampler, i.Uv).rgb * i.Color.rgb), 2.2);
    float3 orm = tex2D(OrmSampler, i.Uv).rgb;
    float3 bump = tex2D(NormalSampler, i.Uv).xyz * 2 - 1;
    // hrubší vrstva v jiném měřítku a pootočená, rozbije opakování dlaždic
    float2 detailUv = float2(i.Uv.x * 0.8 - i.Uv.y * 0.6, i.Uv.x * 0.6 + i.Uv.y * 0.8) * 0.23;
    float2 detail = tex2D(NormalSampler, detailUv).xy * 2 - 1;
    detail = float2(detail.x * 0.8 + detail.y * 0.6, detail.y * 0.8 - detail.x * 0.6);
    bump.xy = bump.xy * BumpStrength + detail * DetailStrength;
    bump = normalize(bump);

    float3 V = normalize(CameraPos - i.World);
    float3 geo = normalize(i.Normal);
    geo *= dot(geo, V) < 0 ? -1.0 : 1.0;
    // tečny srovnáme do roviny povrchu, aby reliéf fungoval i na svazích
    float3 T = normalize(i.Tangent - geo * dot(geo, i.Tangent));
    float3 B = i.Bitangent - geo * dot(geo, i.Bitangent);
    B = normalize(B - T * dot(T, B));
    float3 N = normalize(bump.x * T + bump.y * B + bump.z * geo);

    // velké barevné skvrny, ať se textura viditelně neopakuje
    float macro = Noise(i.World.xz * 0.011);
    albedo *= 0.75 + macro * 0.5;

    float puddle = smoothstep(0.60, 0.68, Noise(i.World.xz * 0.019 + 0.37)) * Puddles * step(i.World.y, -0.05);   // na svazích kaluže nejsou
    float rough = lerp(orm.g, 0.04, puddle);
    float metal = orm.b * (1 - puddle);
    albedo *= 1 - puddle * 0.6;
    float2 ripple = float2(Noise(i.World.xz * 0.21 + Time * 0.02), Noise(i.World.xz * 0.19 - Time * 0.017)) - 0.5;
    N = normalize(lerp(N, float3(ripple.x * 0.07, 1, ripple.y * 0.07), puddle));

    float3 L = SunDir;
    float3 H = normalize(L + V);
    float nl = saturate(dot(N, L));
    float nv = saturate(dot(N, V)) + 0.001;
    float nh = saturate(dot(N, H));
    float vh = saturate(dot(V, H));

    float angle = frac(sin(dot(i.World.xz, float2(12.9898, 78.233))) * 43758.5453) * 6.2831;
    float bias = 0.0006 + 0.0016 * (1 - saturate(dot(geo, L)));
    float shadow = Shadow(i.World + geo * 0.03, bias, angle);

    // GGX
    float a = max(rough * rough, 0.012);
    float a2 = a * a;
    float d = nh * nh * (a2 - 1) + 1;
    float D = a2 / (3.14159 * d * d);
    float k = a * 0.5;
    float G = 0.25 / ((nl * (1 - k) + k) * (nv * (1 - k) + k));
    float3 f0 = lerp(float3(0.04, 0.04, 0.04), albedo, metal);
    float3 F = f0 + (1 - f0) * pow(1 - vh, 5);

    float3 sun = SunColor * shadow;
    float3 color = (albedo * (1 - metal) + min(D * G, 30.0) * F * 3.14159) * sun * nl;

    float3 ambient = lerp(float3(0.13, 0.11, 0.08), float3(0.30, 0.42, 0.66), N.y * 0.5 + 0.5);
    color += albedo * (1 - metal) * ambient * orm.r;

    float3 R = reflect(-V, N);
    float3 Fr = f0 + (max(float3(1 - rough, 1 - rough, 1 - rough), f0) - f0) * pow(1 - nv, 5);
    float3 env = lerp(SkyGradient(R), ambient, rough);
    color += env * Fr * orm.r * (1 - rough * 0.75);

    // planární odraz v kalužích
    float2 screen = i.Clip.xy / i.Clip.w * float2(0.5, -0.5) + 0.5;
    float3 mirror = tex2Dlod(ReflectionSampler, float4(screen + ripple * 0.012, 0, 0)).rgb;
    float fresnel = 0.12 + 0.88 * pow(1 - nv, 3);
    color = lerp(color, mirror, puddle * fresnel * ReflectionOn);

    // subsurface scattering: světlo prosvítá listím
    float wrapped = saturate((dot(N, L) + 0.6) / 1.6);
    float back = pow(saturate(dot(V, -L)), 4.0);
    color += albedo * float3(1.5, 1.7, 0.5) * SunColor * Translucency
             * (back * 0.9 + wrapped * 0.18) * (0.35 + 0.65 * shadow);

    float3 toPoint = i.World - HeadPos;
    float range = length(toPoint) + 0.001;
    float cone = smoothstep(0.86, 0.98, dot(toPoint / range, HeadDir));
    float facing = saturate(dot(N, -toPoint / range) * 0.5 + 0.5);
    color += albedo * float3(1.0, 0.92, 0.75) * cone * facing * HeadOn * 6.0 / (1 + range * range * 0.003);

    color = lerp(color, albedo * 2.2, Emissive);

    float dist = length(i.World - CameraPos);
    float fog = 1 - exp(-max(dist - 40, 0) * 0.0028);
    color = lerp(color, SkyGradient(normalize(float3(-V.x, 0.03, -V.z))), fog * (1 - Emissive));

    return float4(color, i.Clip.w);   // alfa = hloubka pro postprocess
}

// ---------- stínová mapa ----------

struct ShadowOut
{
    float4 Position : POSITION0;
    float2 Depth : TEXCOORD0;
};

ShadowOut ShadowVS(float4 position : POSITION0)
{
    ShadowOut o;
    o.Position = mul(position, LightViewProj);
    o.Depth = o.Position.zw;
    return o;
}

float4 ShadowPS(ShadowOut i) : COLOR0
{
    return float4(i.Depth.x / i.Depth.y, 0, 0, 1);
}

// ---------- obloha ----------

struct SkyOut
{
    float4 Position : POSITION0;
    float2 Ndc : TEXCOORD0;
};

SkyOut SkyVS(float4 position : POSITION0, float2 uv : TEXCOORD0)
{
    SkyOut o;
    o.Position = float4(position.xy, 0, 1);
    o.Ndc = position.xy;
    return o;
}

float4 SkyPS(SkyOut i) : COLOR0
{
    float4 far = mul(float4(i.Ndc, 1, 1), InvViewProj);
    float3 dir = normalize(far.xyz / far.w - CameraPos);
    return float4(Sky(dir), 5000);
}

// ---------- částice ----------

struct PartIn
{
    float4 Position : POSITION0;
    float4 Color : COLOR0;
    float2 Uv : TEXCOORD0;
};

struct PartOut
{
    float4 Position : POSITION0;
    float4 Color : COLOR0;
    float2 Uv : TEXCOORD0;
};

PartOut PartVS(PartIn i)
{
    PartOut o;
    o.Position = mul(i.Position, ViewProj);
    o.Color = i.Color;
    o.Uv = i.Uv;
    return o;
}

float4 PartPS(PartOut i) : COLOR0
{
    float2 p = i.Uv * 2 - 1;
    float soft = saturate(1 - dot(p, p));
    return float4(i.Color.rgb * 1.6, i.Color.a * soft * soft);
}

technique Lit      { pass P0 { VertexShader = compile vs_3_0 LitVS();    PixelShader = compile ps_3_0 LitPS(); } }
technique Shadows  { pass P0 { VertexShader = compile vs_3_0 ShadowVS(); PixelShader = compile ps_3_0 ShadowPS(); } }
technique Skybox   { pass P0 { VertexShader = compile vs_3_0 SkyVS();    PixelShader = compile ps_3_0 SkyPS(); } }
technique Particle { pass P0 { VertexShader = compile vs_3_0 PartVS();   PixelShader = compile ps_3_0 PartPS(); } }
