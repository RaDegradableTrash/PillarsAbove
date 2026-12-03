Shader "PillarsAbove/SporeParticles"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct ParticleVertex
            {
                float4 position : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct ParticleFragment
            {
                float4 position : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            ParticleFragment vert(ParticleVertex input)
            {
                ParticleFragment output;
                output.position = UnityObjectToClipPos(input.position);
                output.color = input.color;
                output.uv = input.uv * 2.0 - 1.0;
                return output;
            }

            fixed4 frag(ParticleFragment input) : SV_Target
            {
                float coverage = 1.0 - smoothstep(0.38, 1.0, dot(input.uv, input.uv));
                return fixed4(input.color.rgb, input.color.a * coverage);
            }
            ENDCG
        }
    }
}
