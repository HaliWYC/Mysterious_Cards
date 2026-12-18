Shader "Mysterious Cards/Turn Dial"
{
    Properties
    {
        [PerRendererData] _MainTex("Watch", 2D) = "white" {}
        _Sweep("Elapsed clockwise", Range(0, 1)) = 0
        _GearTurns("Drive wheel turns", Float) = 0
        _Unwind("Spring release", Range(0, 1)) = 0
        _Urgency("Low time tint", Range(0, 1)) = 0
        _Arc("Brass rim accent", Color) = (0.38, 0.92, 0.83, 1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float _Sweep;
                float _GearTurns;
                float _Unwind;
                float _Urgency;
                half4 _Arc;
            CBUFFER_END
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(float4 position : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.position = TransformObjectToHClip(position.xyz);
                output.uv = uv;
                return output;
            }

            // 机芯半径为 1。用实际屏幕像素宽度平滑齿尖与簧片边缘。
            float Cover(float distanceToEdge, float pixel)
            {
                return 1 - smoothstep(-pixel, pixel, distanceToEdge);
            }

            // 两侧的轮轴固定，八齿与十齿按齿数比反向旋转。轮毂、辐条和齿尖共用转角。
            half3 GearTrain(float2 p, half3 under, float pixel)
            {
                bool upper = p.x + p.y > 0;
                float2 q = p - (upper ? float2(0.51, 0.48) : float2(-0.49, -0.47));
                float teeth = upper ? 8 : 10;
                float turns = upper ? _GearTurns : -_GearTurns * 8 / 10;
                float angle = atan2(q.x, q.y + 0.000001) / TWO_PI - turns;
                float r = length(q);
                float tip = 0.031 * teeth + 0.064;
                float flank = abs(frac(angle * teeth + 0.5) - 0.5) * 0.195;
                float tooth = max(r - tip, flank - 0.043 + 0.11 * (r - tip));
                float rim = abs(r - (tip - 0.14)) - 0.036;
                float spoke = r * abs(sin(angle * 3 * PI)) - 0.029;
                float wheel = min(rim, max(tooth, tip - 0.14 - r));
                wheel = min(wheel, max(r - (tip - 0.14), spoke));
                wheel = min(wheel, r - 0.07);
                half3 bronze = lerp(half3(0.55, 0.195, 0.029), half3(1.0, 0.68, 0.20),
                    saturate(0.55 + 1.55 * (q.y - q.x)));
                half3 color = lerp(under, half3(0.003, 0.009, 0.012), Cover(wheel - 0.037, pixel));
                color = lerp(color, bronze, Cover(wheel, pixel));
                return lerp(color, half3(0.048, 0.026, 0.013), Cover(r - 0.036, pixel));
            }

            // 外端固定在左上方夹板。用半径积分得到圈数，内圈展开时簧片向外转移，
            // 近似保持簧片总长度。局部螺距换算为距离，确保簧片本身始终等宽。
            float SpringDistance(float radius, float angle)
            {
                const float inner = 0.075, outer = 0.72;
                float u = saturate((radius - inner) / (outer - inner));
                float bias = lerp(0.60, -0.64, _Unwind);
                float turns = 2.36 / (1 - bias * (outer - inner) / (3 * (outer + inner)));
                float phase = angle + 0.125 + turns * (1 - u) * (1 - bias * u);
                float radial = turns * (1 + bias - 2 * bias * u) / (outer - inner);
                float circular = rcp(TWO_PI * max(radius, inner));
                // 限制在夹板和轴之间，避免首尾越过固定端后多画半圈。
                float coil = clamp(floor(phase + 0.5), ceil(angle + 0.125), floor(turns + angle + 0.125));
                float d = abs(phase - coil) * rsqrt(radial * radial + circular * circular);
                return max(d - 0.050, radius - outer);
            }

            half3 Movement(float2 p, float r, float angle, float pixel)
            {
                half3 ink = half3(0.003, 0.006, 0.009);
                half3 color = half3(0.002, 0.016, 0.021);
                float shine = abs(0.40 * p.x + 0.92 * p.y) / max(r, 0.01);
                half3 brass = lerp(half3(0.37, 0.131, 0.033), half3(0.99, 0.54, 0.17), shine);
                float spring = SpringDistance(r, angle);
                color = lerp(color, brass, Cover(spring, pixel));
                color = GearTrain(p, color, pixel);

                // 两根夹板、螺钉和轴帽在齿轮上方，固定不随齿轮旋转。
                float2 mount = p.x < 0 ? p : -p;
                float2 screw = mount - float2(-0.523, 0.523);
                float bridge = length(screw - float2(clamp(screw.x, -0.32, 0), 0)) - 0.142;
                color = lerp(color, ink, Cover(bridge - 0.03, pixel));
                color = lerp(color, brass, Cover(bridge, pixel));
                color = lerp(color, ink, Cover(length(screw) - 0.091, pixel));
                float slot = abs(dot(screw, float2(-0.44, 0.90)));
                color = lerp(color, half3(1.0, 0.81, 0.52),
                    Cover(max(length(screw) - 0.068, 0.012 - slot), pixel));
                color = lerp(color, ink, Cover(r - 0.136, pixel));
                color = lerp(color, brass, Cover(r - 0.092, pixel));
                color = lerp(color, ink, 1 - Cover(r - 0.89, pixel));
                return lerp(color, brass * 0.82, Cover(abs(r - 0.938) - 0.031, pixel));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // 上弦钮使表心偏下。以十二点为起点，顺时针填充完整的 360 度扇区。
                float2 p = i.uv - float2(0.5, 0.445);
                float radius = length(p);
                half4 watch = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                float phase = atan2(p.x, p.y + 0.000001) / TWO_PI;
                float aa = max(fwidth(radius), 0.0001);
                // 只替换表壳内的静态机芯。刻度、外齿、表冠与上弦钮沿用原画。
                const float barrel = 0.219;
                float pixel = max(0.0001, abs(ddx(p.x))) * 0.65;
                if (radius < barrel + pixel)
                    watch.rgb = lerp(watch.rgb, Movement(p / barrel, radius / barrel, phase, pixel / barrel),
                        Cover(radius - barrel, pixel));
                // 表壳与机芯一起转为暗红至亮红。保留金属高光、齿轮和簧片之间的明暗差。
                half light = dot(watch.rgb, half3(0.30, 0.59, 0.11));
                half3 red = saturate(light * half3(1.95, 0.064, 0.035)
                    + max(light - 0.58, 0) * half3(0, 0.92, 0.63));
                watch.rgb = lerp(watch.rgb, red, _Urgency);
                float rim = 1 - smoothstep(0.012, 0.012 + aa, abs(radius - 0.241));
                float inside = 1 - smoothstep(0.25, 0.25 + aa, radius);
                float elapsed = 1 - step(_Sweep, frac(phase + 1));
                watch.rgb = lerp(watch.rgb, _Arc.rgb, rim * (0.13 + 0.82 * elapsed) + inside * elapsed * 0.052);
                return watch;
            }
            ENDHLSL
        }
    }
}
