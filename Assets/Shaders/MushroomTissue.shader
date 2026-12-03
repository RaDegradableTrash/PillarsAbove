Shader "PillarsAbove/MushroomTissue"
{
    Properties
    {
        _MainTex ("Mushroom UV Atlas", 2D) = "white" {}
        _TopTint ("Surface Tint", Color) = (1, 1, 1, 1)
        _SideTint ("Side Tint", Color) = (1, 1, 1, 1)
        _TopPatch ("Surface Atlas Cell", Vector) = (0, 0, 0, 0)
        _SidePatch ("Side Atlas Cell", Vector) = (1, 1, 0, 0)
        _PatternScale ("Texture Tiling", Float) = 0.45
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0
        #include "MushroomAtlas.cginc"

        sampler2D _MainTex;
        fixed4 _TopTint;
        fixed4 _SideTint;
        float4 _TopPatch;
        float4 _SidePatch;
        float _PatternScale;

        struct Input
        {
            float3 worldPos;
            float3 worldNormal;
        };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 normal = normalize(IN.worldNormal);
            float3 pos = IN.worldPos * _PatternScale;
            fixed3 skin = SampleMushroomTriplanar(_MainTex, pos, normal, _TopPatch.xy);
            fixed3 rib = SampleMushroomTriplanar(_MainTex, pos * float3(1.8, 0.72, 1.8), normal, _SidePatch.xy);
            float skinWeight = smoothstep(-0.08, 0.58, normal.y);
            o.Albedo = lerp(rib * _SideTint.rgb, skin * _TopTint.rgb, skinWeight);
            o.Smoothness = 0.24;
            o.Occlusion = 1;
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
