cbuffer CubeDraw : register(b0, space1)
{
    float4 Column0;
    float4 Column1;
    float4 Column2;
    float4 Column3;
    float4 Tint;
};

struct CubeInput
{
    float3 Position : TEXCOORD0;
    float3 Color : TEXCOORD1;
};

struct CubeVaryings
{
    float4 Position : SV_Position;
    float3 Color : TEXCOORD0;
};

CubeVaryings CubeVS(CubeInput input)
{
    CubeVaryings output;
    output.Position = Column0 * input.Position.x + Column1 * input.Position.y +
        Column2 * input.Position.z + Column3;
    output.Color = input.Color * Tint.rgb;
    return output;
}

float4 CubePS(CubeVaryings input) : SV_Target0
{
    return float4(input.Color, 1.0);
}
