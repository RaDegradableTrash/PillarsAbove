#ifndef PILLARS_MUSHROOM_ATLAS
#define PILLARS_MUSHROOM_ATLAS

fixed3 SampleMushroomPatch(sampler2D atlas, float2 position, float2 patch)
{
    const float2 tileSize = float2(0.25, 0.5);
    const float padding = 0.045;
    float2 uv = (patch + padding + frac(position) * (1.0 - 2.0 * padding)) * tileSize;
    return tex2Dgrad(atlas, uv, ddx(position) * tileSize, ddy(position) * tileSize).rgb;
}

fixed3 SampleMushroomTriplanar(sampler2D atlas, float3 position, float3 normal, float2 patch)
{
    float3 weights = abs(normal);
    weights *= weights;
    weights *= weights;
    weights /= max(dot(weights, float3(1, 1, 1)), 0.0001);
    return SampleMushroomPatch(atlas, position.zy, patch) * weights.x
         + SampleMushroomPatch(atlas, position.xz, patch) * weights.y
         + SampleMushroomPatch(atlas, position.xy, patch) * weights.z;
}

#endif
