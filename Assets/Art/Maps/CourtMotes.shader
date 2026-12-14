Shader "Mysterious Cards/Court Motes"
{
    Properties
    {
        [MainColor] _Tint("Light", Color) = (1,0.8,0.4,1)
        _Bubbles("Bubbles", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float _Bubbles;
            CBUFFER_END

            struct Interpolators
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half alpha : TEXCOORD1;
            };

            Interpolators Vert(float4 vertex : POSITION, float2 uv : TEXCOORD0, half4 color : COLOR)
            {
                Interpolators o;
                o.positionCS = TransformObjectToHClip(vertex.xyz);
                o.uv = uv * 2 - 1;
                o.alpha = color.a;
                return o;
            }

            half4 Frag(Interpolators input) : SV_Target
            {
                float2 p = input.uv;
                float r = length(p);
                float core = 1 - smoothstep(0.04, 0.23, r);
                float halo = pow(saturate(1 - r), 3);
                float ray = saturate(1 - min(abs(p.x), abs(p.y)) * 16) * saturate(1 - r);
                float glint = 1 - smoothstep(0.06, 0.25, length(p - float2(-0.29, 0.38)));
                float bubble = 1 - smoothstep(0.015, 0.14, abs(r - 0.69));
                float light = lerp(core + 0.54 * halo + 0.62 * ray, 0.5 * bubble + glint + 0.09 * halo, _Bubbles);
                return half4(_Tint.rgb, saturate(light) * input.alpha);
            }
            ENDHLSL
        }
    }
}
