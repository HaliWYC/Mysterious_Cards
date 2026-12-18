Shader "Mysterious Cards/Manuscript"
{
    Properties
    {
        [PerRendererData] _MainTex("Portrait", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../../Manuscript.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _Crop;
            float4 _Manuscript; // 最终灰度、编纂 +1 / 拆解 -1、归一化时间
        CBUFFER_END
        struct Varyings
        {
            float4 position : SV_POSITION;
            float2 uv : TEXCOORD0;
            float2 paper : TEXCOORD1;
        };
        ENDHLSL

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            Varyings Vert(float4 position : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.position = TransformObjectToHClip(position.xyz);
                output.uv = uv;
                output.paper = 0;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                half4 art = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, _Crop.xy + input.uv * _Crop.zw);
                return half4(ManuscriptArt(art.rgb, input.uv, _Manuscript), art.a);
            }
            ENDHLSL
        }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            Varyings Vert(float3 vertex : POSITION)
            {
                float i = vertex.z;
                float2 cell = float2(fmod(i, ScrapGrid.x), floor(i / ScrapGrid.x));
                float2 target = (cell + .5) / ScrapGrid;
                float seed = ScrapSeed(cell);
                float angle = 2.4 * i;
                float2 dir = float2(cos(angle), sin(angle));
                float2 center;
                float size, fade, turn;
                if (_Manuscript.y > 0)
                {
                    float age = _Manuscript.z - ScrapArrival(cell);
                    float d = saturate(-age / .31);
                    float2 edge = .5 + dir * (.62 / max(abs(dir.x), abs(dir.y)));
                    center = lerp(target, edge, d * d) + float2(-dir.y, dir.x) * (.64 * d * (1 - d));
                    size = lerp(.95, .38 + seed * .36, d);
                    turn = (seed - .5) * (d * 11 + .17);
                    fade = smoothstep(-.31, -.24, age) * (1 - smoothstep(-.01, .046, age));
                }
                else
                {
                    float d = saturate((_Manuscript.z - BrushArrival(target)) / .12);
                    center = target + d * (dir * .11 - float2(0, .07));
                    size = (.18 + .27 * seed) * (1 - d);
                    turn = angle + d * 4;
                    fade = smoothstep(0, .1, d) * (1 - d);
                }
                float2 corner = vertex.xy * float2(.8 + .2 * cos(turn * 2), 1);
                float2 rotated = corner * cos(turn) + float2(-corner.y, corner.x) * sin(turn);
                Varyings output;
                output.position = TransformObjectToHClip(float3(center + rotated * size / ScrapGrid, 0));
                output.uv = vertex.xy + .5;
                output.paper = float2(seed, fade);
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv;
                float seed = input.paper.x;
                float2 edge = min(p, 1 - p) - .04 + .028 * sin(p.yx * 19 + seed * 13);
                clip(min(min(edge.x, edge.y), p.x + p.y - .28));
                half3 paper = lerp(half3(.70, .39, .14), half3(1, .88, .57), .28 + .55 * seed + .17 * p.x);
                // 翘起的折角和两行残墨。
                if (p.x + p.y < .47) paper *= .62;
                if (p.x > .2 && p.x < .65 + seed * .2 && abs(abs(p.y - .55) - .09) < .025)
                    paper *= .48;
                return half4(paper, input.paper.y);
            }
            ENDHLSL
        }
    }
}
