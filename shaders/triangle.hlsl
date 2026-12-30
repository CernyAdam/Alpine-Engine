#include "triangle_io.hlsli"

cbuffer TriangleColor : register(b0, space3)
{
    float4 Tint : packoffset(c0);
    float4 Bias : packoffset(c1);
};

TriangleVaryings TriangleVS(uint vertexId : SV_VertexID)
{
    const float2 positions[3] = { float2(-0.75, -0.75), float2(0, 0.75), float2(0.75, -0.75) };
    const float3 colors[3] = { float3(1, 0, 0), float3(0, 1, 0), float3(0, 0, 1) };
    TriangleVaryings output;
    output.position = float4(positions[vertexId], 0, 1);
    output.color = colors[vertexId];
    return output;
}

float4 TrianglePS(TriangleVaryings input) : SV_Target0
{
    return float4(input.color * Tint.rgb + Bias.rgb, Tint.a + Bias.a);
}
