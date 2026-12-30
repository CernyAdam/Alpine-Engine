struct MaterialVertex
{
    float3 Position : TEXCOORD0;
    float3 Normal : TEXCOORD1;
    float4 Tangent : TEXCOORD2;
    float2 Uv : TEXCOORD3;
};

struct MaterialVarying
{
    float4 Position : SV_Position;
    float3 Normal : TEXCOORD0;
    float4 Tangent : TEXCOORD1;
    float2 Uv : TEXCOORD2;
    nointerpolation float4 Tint : TEXCOORD3;
};

cbuffer MaterialDraw : register(b0, space1)
{
    float4 Clip0, Clip1, Clip2, Clip3;
    float4 Normal0, Normal1, Normal2;
    float4 World0, World1, World2;
};

MaterialVarying MaterialVS(MaterialVertex input)
{
    MaterialVarying output;
    output.Position = Clip0 * input.Position.x + Clip1 * input.Position.y + Clip2 * input.Position.z + Clip3;
    output.Normal = Normal0.xyz * input.Normal.x + Normal1.xyz * input.Normal.y + Normal2.xyz * input.Normal.z;
    output.Tangent.xyz = World0.xyz * input.Tangent.x + World1.xyz * input.Tangent.y + World2.xyz * input.Tangent.z;
    output.Tangent.w = input.Tangent.w * World0.w;
    output.Uv = input.Uv;
    output.Tint = 1.0;
    return output;
}

MaterialVarying MaterialInstanceVS(MaterialVertex input, float4 translationScale : TEXCOORD4, float4 tint : TEXCOORD5)
{
    // This stream supports translation and positive uniform scale, so the tangent frame stays in world axes.
    input.Position = input.Position * translationScale.w + translationScale.xyz;
    MaterialVarying output = MaterialVS(input);
    output.Tint = tint;
    return output;
}

Texture2D<float4> BaseImage : register(t0, space2);
Texture2D<float4> NormalImage : register(t1, space2);
Texture2D<float4> SurfaceImage : register(t2, space2);
Texture2D<float4> OcclusionImage : register(t3, space2);
Texture2D<float4> EmissionImage : register(t4, space2);
SamplerState BaseSampler : register(s0, space2);
SamplerState NormalSampler : register(s1, space2);
SamplerState SurfaceSampler : register(s2, space2);
SamplerState OcclusionSampler : register(s3, space2);
SamplerState EmissionSampler : register(s4, space2);

cbuffer MaterialLight : register(b0, space3)
{
    float4 Sun;
    float4 Ambient;
    float4 View;
};

cbuffer MaterialValues : register(b1, space3)
{
    float4 BaseFactor;
    float4 Surface;
    float4 EmissionCutoff;
    float4 Modes;
};

float3 EncodeSrgb(float3 linearRgb)
{
    linearRgb = saturate(linearRgb);
    return lerp(1.055 * pow(linearRgb, 1.0 / 2.4) - 0.055, 12.92 * linearRgb, step(linearRgb, 0.0031308));
}

float4 MaterialPS(MaterialVarying input, bool front : SV_IsFrontFace) : SV_Target0
{
    // Base and emission use sRGB texture formats. Sampling decodes their RGB and leaves alpha linear.
    float4 base = BaseImage.Sample(BaseSampler, input.Uv) * BaseFactor * input.Tint;
    float3 mapped = NormalImage.Sample(NormalSampler, input.Uv).rgb * 2.0 - 1.0;
    float2 roughMetal = SurfaceImage.Sample(SurfaceSampler, input.Uv).gb;
    float occlusion = OcclusionImage.Sample(OcclusionSampler, input.Uv).r;
    float3 emission = EmissionImage.Sample(EmissionSampler, input.Uv).rgb * EmissionCutoff.rgb;

    if (Modes.x > 0.5)
        clip(base.a - EmissionCutoff.a);

    float3 normal = normalize(input.Normal);
    float3 tangent = normalize(input.Tangent.xyz - normal * dot(input.Tangent.xyz, normal));
    float3 bitangent = cross(normal, tangent) * input.Tangent.w;
    mapped.xy *= Surface.z;
    normal = normalize(tangent * mapped.x + bitangent * mapped.y + normal * mapped.z);
    normal *= front ? 1.0 : -1.0;

    float metallic = roughMetal.y * Surface.x;
    float roughness = roughMetal.x * Surface.y;
    float nDotL = saturate(dot(normal, Sun.xyz));
    float3 halfDirection = normalize(Sun.xyz + View.xyz);
    float specular = pow(saturate(dot(normal, halfDirection)), lerp(96.0, 4.0, roughness));
    float3 diffuse = base.rgb * (1.0 - metallic);
    float3 reflectance = lerp(0.04, base.rgb, metallic);
    float ao = lerp(1.0, occlusion, Surface.w);
    float3 linearRgb = Ambient.rgb * diffuse * ao +
        Sun.w * nDotL * (diffuse + reflectance * specular) + emission;
    linearRgb = Ambient.w > 0.5 ? base.rgb : linearRgb;
    // The target and swapchain are UNORM. The blit preserves these display-encoded RGB values.
    return float4(EncodeSrgb(linearRgb), 1.0);
}
