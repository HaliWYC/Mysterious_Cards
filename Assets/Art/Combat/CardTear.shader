Shader "Mysterious Cards/Card Tear"
{
    Properties
    {
        [PerRendererData] _MainTex("Portrait", 2D) = "white" {}
        _Color("Frame", Color) = (0.92, 0.74, 0.47, 1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CardRip.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Crop;
                float4 _Piece;
                half4 _Color;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(float4 position : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.position = TransformObjectToHClip(position.xyz);
                output.uv = uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float2 edge = min(uv, 1 - uv) * float2(1, 1.34);
                float border = min(edge.x, edge.y);
                float2 artUV = saturate((uv - float2(0.023, 0.017)) / float2(0.954, 0.966));
                half4 art = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, _Crop.xy + artUV * _Crop.zw);
                half3 rim = lerp(_Color.rgb, half3(0.008, 0.012, 0.02), smoothstep(0.007, 0.014, border));
                half3 rgb = lerp(rim, art.rgb, smoothstep(0.018, 0.026, border));
                if (_Piece.x != 0)
                    rgb = CardRip(rgb, uv, _Piece.xy, 1);
                return half4(rgb, _Piece.z);
            }
            ENDHLSL
        }
    }
}
