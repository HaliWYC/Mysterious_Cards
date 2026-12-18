Shader "Mysterious Cards/Prayer Ink"
{
    Properties
    {
        [PerRendererData] _MainTex("Crest", 2D) = "white" {}
        _Ink("Ink", Color) = (0.30, 0.17, 0.27, 1)
        [Toggle] _DarkOnLight("Dark symbols on light paper", Float) = 0
        [HideInInspector] _InkOpacity("Opacity", Range(0,1)) = 1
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
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _Ink;
                half _InkOpacity;
                half _DarkOnLight;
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
                half4 crest = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                #ifndef UNITY_COLORSPACE_GAMMA
                    crest.rgb = LinearToSRGB(crest.rgb);
                #endif
                // 愚者卡框取象牙白的徽记，途径图集则取浅色纸面上的深色剪影。
                half light = min(crest.r, min(crest.g, crest.b));
                half mask = _DarkOnLight > .5h ? 1 - smoothstep(.38h, .75h, light)
                                              : smoothstep(.57h, .78h, light);
                half alpha = mask * crest.a * _InkOpacity;
                return half4(_Ink.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
