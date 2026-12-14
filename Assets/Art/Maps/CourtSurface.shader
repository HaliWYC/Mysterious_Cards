Shader "Mysterious Cards/Court Surface"
{
    Properties
    {
        [MainTexture] _BaseMap("Map", 2D) = "white" {}
        [MainColor] _Tint("Zone", Color) = (0.2,0.2,0.2,1)
        _Backdrop("Backdrop", Float) = 0
        [HideInInspector] _TileHighlight("Highlight", Color) = (0,0,0,0)
        [HideInInspector] _TileFocus("Focus", Float) = 0
        [HideInInspector] _TileBlocked("Blocked", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float4 _Ground;
                float4 _Projection;
                float4 _Framing;
                float _Backdrop;
                float _TileAspect;
                half4 _TileHighlight;
                half _TileFocus;
                half _TileBlocked;
            CBUFFER_END

            struct Interpolators
            {
                float4 positionCS : SV_POSITION;
                float2 floorXZ : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 local : TEXCOORD2;
                float height : TEXCOORD3;
            };

            Interpolators Vert(float4 vertex : POSITION, float3 normal : NORMAL)
            {
                Interpolators o;
                float3 world = TransformObjectToWorld(vertex.xyz);
                o.positionCS = TransformWorldToHClip(world);
                o.floorXZ = world.xz - _Ground.xy;
                o.normalWS = TransformObjectToWorldNormal(normal);
                o.local = vertex.xz;
                o.height = world.y - _Framing.w;
                return o;
            }

            // 使用地砖模型的局部坐标，边缘、切角和侧壁跟随同一台相机投影。
            half3 Highlight(half3 surface, float2 inset, float normalY)
            {
                // 与 CourtTile 的两个切角尺寸一致，避免在斜切面处断线。
                float2 cut = float2(0.046, 0.033 * _TileAspect);
                float diagonal = (dot(inset, cut.yx) - cut.x * cut.y) / length(cut);
                float edge = min(min(inset.x, inset.y), diagonal);
                float aa = max(0.003, 0.5 * fwidth(edge));
                float width = 0.019 + 0.008 * _TileFocus;
                half rim = 1 - smoothstep(width - aa, width + aa, edge);
                half glow = 1 - smoothstep(0.012, 0.105, edge);
                half corner = 1 - smoothstep(0.065, 0.155, max(inset.x, inset.y));
                half3 tint = _TileHighlight.rgb;
                half3 body = lerp(surface, tint, _TileHighlight.a * (1 + 0.5 * _TileFocus));
                body += tint * glow * (0.11 + 0.09 * _TileFocus);

                // 阻挡使用断纹，与能攻击的敌军区分。悬停仅加强棱线，不盖住石纹。
                half stripe = smoothstep(-0.35, 0.35, cos((inset.x + inset.y) * 76));
                half intensity = 0.85 + 0.15 * _TileFocus - _TileBlocked * 0.55 * stripe;
                half3 enamel = lerp(tint, half3(1, 0.96, 0.82), corner * (0.19 + 0.38 * _TileFocus));
                half3 result = lerp(body, enamel, intensity * rim);
                return normalY < 0.2 ? result * 0.48 : result;
            }

            half4 Frag(Interpolators input) : SV_Target
            {
                // 桌面纹章平铺在 XZ 平面上，随近远透视缩短。桌外场景保持原画的构图。
                float2 pos = input.floorXZ;
                float2 uv = 0.5 + pos * _Projection.xy;
                if (_Backdrop > 0.5)
                    uv = (pos * _Projection.xy + float2(0, input.height * _Framing.z)) /
                        (1 + pos.y * _Projection.z - input.height * _Projection.w) + _Framing.xy;
                half3 paint = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb;
                half light = smoothstep(0.28, 0.86, max(paint.r, paint.g));
                half flicker = sin(_Time.y * 2.2 + uv.x * 18) * 0.04 + sin(_Time.y * 4.7 + uv.y * 23) * 0.02;
                paint *= 1.0 + light * flicker;
                if (_Backdrop > 0.5)
                {
                    // 仅压暗地砖下的缝隙，战区外保持底图原貌。
                    float2 inside = _Ground.zw - abs(pos);
                    half seam = smoothstep(0.0, 0.045, min(inside.x, inside.y));
                    return half4(paint * (1 - 0.6 * seam), 1);
                }

                // 竖砖内沿镶一圈磨旧的细铜线，四角稍亮。按投影比例维持上下、左右近似等宽。
                float3 n = normalize(input.normalWS);
                float2 inset = (0.5 - abs(input.local)) * float2(1, _TileAspect);
                float edge = min(inset.x, inset.y);
                half corner = 1.0 - smoothstep(0.085, 0.17, max(inset.x, inset.y));
                float aa = max(0.004, 0.5 * fwidth(edge));
                half trace = 1.0 - smoothstep(0.011 - aa, 0.011 + aa, abs(edge - 0.045));
                half3 zone = _Tint.rgb / max(0.001, max(_Tint.r, max(_Tint.g, _Tint.b)));
                half3 stone = paint * (0.64 + 0.26 * zone) + 0.013 * zone;
                stone *= 0.65 + 0.35 * smoothstep(0.0, 0.065, edge);
                stone += half3(0.22, 0.14, 0.064) * trace * (0.19 + 0.52 * corner);
                half topLight = saturate(dot(n, normalize(float3(-0.58,0.55,0.6))));
                half3 bevel = stone * (0.74 + 0.39 * topLight) + half3(0.011,0.008,0.005) * topLight;
                if (n.y < 0.2)
                    bevel = 0.57 * stone;
                half3 surface = n.y > 0.99 ? stone : bevel;
                if (_TileHighlight.a > 0)
                    surface = Highlight(surface, inset, n.y);
                return half4(surface, 1);
            }
            ENDHLSL
        }
    }
}
