Shader "PillarsAbove/MushroomNetwork"
{
    SubShader
    {
        Tags { "Queue" = "Transparent+30" "RenderType" = "Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct Vertex { float4 position : POSITION; fixed4 color : COLOR; };
            struct Fragment { float4 position : SV_POSITION; fixed4 color : COLOR; };

            Fragment vert(Vertex input)
            {
                Fragment output;
                output.position = UnityObjectToClipPos(input.position);
                output.color = input.color;
                return output;
            }

            fixed4 frag(Fragment input) : SV_Target { return input.color; }
            ENDCG
        }
    }
}
