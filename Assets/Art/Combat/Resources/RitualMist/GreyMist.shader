Shader "Mysterious Cards/Ritual Mist"
{
    Properties
    {
        [PerRendererData] _MainTex("Texture", 2D) = "white" {}
        [HideInInspector] _Ritual("Ritual", Vector) = (1440,900,5,1)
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

            CBUFFER_START(UnityPerMaterial)
                float4 _Ritual; // 逻辑宽高、抬笔后秒数、覆盖进度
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

            float MistNoise(float2 p)
            {
                float4 h = dot(floor(p), float2(1, 73)) + float4(0,1,73,74);
                h = frac(h * .1031);
                h *= h + 33.33;
                h = frac(h * (h + h));
                float2 t = frac(p);
                t = t * t * (3 - 2 * t);
                return lerp(lerp(h.x,h.y,t.x), lerp(h.z,h.w,t.x), t.y);
            }

            // 旋转各层雾气的采样方向，保留大块柔软轮廓。
            float Cloud(float2 p)
            {
                float2 q = float2(.8*p.x - .6*p.y, .6*p.x + .8*p.y);
                return .6 * MistNoise(p) + .28 * MistNoise(2.1*q) + .12 * MistNoise(4.3*p);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float time = _Ritual.z;
                float2 screen = (input.uv - .5) * _Ritual.xy;
                float2 p = screen / 900;
                // 后方一层云海缓慢上浮，前方薄雾横过画面，两者互相卷绕。
                float2 drift = float2(MistNoise(p*3.1 + float2(.11,-.14)*time),
                                      MistNoise(p*3.6 + float2(9-.13*time,.08*time))) - .5;
                float2 air = p + .22 * drift;
                float farFog = Cloud(air * float2(3.3,4.5) - float2(.09,.25)*time);
                float nearFog = Cloud(air * float2(4.4,8.5) + float2(.27*time,1.9*farFog-.12*time));
                float mist = .56 * farFog + .44 * nearFog;

                // 从纸心向最远角扩散。消散时先露出中心卡牌。进度为 1 时所有像素都不透明。
                float2 origin = float2(0,25);
                float radial = length(screen - origin) / length(.5 * _Ritual.xy + origin);
                float edge = saturate(.84 * radial + .45 * (.55 - mist));
                if (time >= 6) edge = 1 - edge;
                float coverage = smoothstep(edge-.22, edge+.22, 1.46 * _Ritual.w - .23);

                // 深紫灰衬底压暗文字区域，边缘银白雾带流动。明暗交界保留手绘色阶。
                float sides = smoothstep(.18,.74,length(p * float2(.90,1.50)));
                float body = smoothstep(.22,.83,mist + .09*p.y);
                half3 color = lerp(half3(.085,.081,.151), half3(.32,.31,.41), body);
                float veil = .55 * body + .25 * smoothstep(.43,.49,farFog) + .2 * smoothstep(.59,.69,nearFog);
                color = lerp(color,half3(.81,.83,.91),sides*veil);
                float wisp = 1 - smoothstep(.012,.11,abs(nearFog-.49));
                color += (.075 * wisp * sides + .035 * body) * half3(.88,.85,1);
                color *= 1 - .36 * smoothstep(.5,.72,length(input.uv-.5));
                // 灰雾初现时以银色轮廓掠过桌面。
                color = lerp(color, half3(.84,.85,.93), .76 * (1 - coverage));

                // 呼应大厅的细线与菱形分隔，始终让开三行尊名。
                float2 d = abs(screen);
                float lineY = abs(d.y-179);
                float aa = max(.5,fwidth(screen.y));
                float rule = saturate((.8-lineY)/aa+.5) * smoothstep(18,38,d.x) * (1-smoothstep(75,225,d.x));
                float diamond = abs(d.x + lineY - 9);
                float mark = saturate((1-diamond)/aa+.5) + saturate((3-d.x-lineY)/aa+.5);
                float ornament = smoothstep(2,3,time) * (1 - smoothstep(6,6.4,time));
                color = lerp(color,half3(.93,.82,.68),(.64*rule+.88*mark)*ornament);
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = SRGBToLinear(color);
                #endif
                return half4(color, coverage);
            }
            ENDHLSL
        }
    }
}
