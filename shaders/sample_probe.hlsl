Texture2D<float4> FirstImage : register(t0, space2);
Texture2D<float4> SecondImage : register(t1, space2);
SamplerState FirstSampler : register(s0, space2);
SamplerState SecondSampler : register(s1, space2);

float4 SampleProbePS(float2 uv : TEXCOORD0) : SV_Target0
{
    return FirstImage.Sample(FirstSampler, uv) * 0.75 + SecondImage.Sample(SecondSampler, uv) * 0.25;
}
