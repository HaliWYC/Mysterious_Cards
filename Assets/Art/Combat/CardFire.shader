Shader "Mysterious Cards/Card Fire"
{
    Properties
    {
        [PerRendererData] _MainTex("Texture", 2D) = "white" {}
        [MainColor] _Tint("Tint", Color) = (1,1,1,1)
        [HideInInspector] _CourtClock("Court clock", Vector) = (0,0,0,0)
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

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float4 _CourtClock;
            CBUFFER_END
            #include "CourtFire.hlsl"
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float phase : TEXCOORD1;
            };

            Varyings Vert(float4 position : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.position = TransformObjectToHClip(position.xyz);
                output.uv = uv;
                output.phase = dot(TransformObjectToWorld(float3(0,0,0)).xz, float2(4.17, 7.53));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return CourtFire(input.uv, input.phase, true) * _Tint;
            }
            ENDHLSL
        }
    }
}
