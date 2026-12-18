Shader "Mysterious Cards/Pathway Frame"
{
    Properties
    {
        [PerRendererData] _MainTex("Portrait", 2D) = "white" {}
        [NoScaleOffset] _RimTex("Frame", 2D) = "white" {}
        [NoScaleOffset] _FrameMask("Window (R), Tentacles (G)", 2D) = "black" {}
        _ArmOpacity("Tentacle opacity", Range(0, 1)) = 0.86
        _Steel("Silver brightness", Range(0, 1)) = 0.9
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "../../Combat/CardRip.hlsl"
            #include "Manuscript.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_RimTex);
            SAMPLER(sampler_RimTex);
            TEXTURE2D(_FrameMask);
            SAMPLER(sampler_FrameMask);
            CBUFFER_START(UnityPerMaterial)
                float4 _Crop;
                float4 _Tear;
                float4 _Manuscript;
                half4 _FrameStyle; // 暗银灰、悬停、卡图变暗、整牌透明度
                half _ArmOpacity;
                half _Steel;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 frameUV : TEXCOORD1;
            };

            Varyings Vert(float4 position : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.position = TransformObjectToHClip(position.xyz);
                output.uv = uv;
                // 在 2:3 外框中去掉源图四边的透明留白，保留最上方的符号。
                output.frameUV = (uv + float2(0.004, 0.0265)) / float2(1.0105, 1.0275);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.frameUV;
                half2 mask = SAMPLE_TEXTURE2D(_FrameMask, sampler_FrameMask, uv).rg;
                half4 rim = SAMPLE_TEXTURE2D(_RimTex, sampler_RimTex, uv);
                rim.a *= lerp(1.0h, _ArmOpacity, mask.g);

                // 在 sRGB 中保持与定稿一致的灰阶亮度。只对框调色，卡图保留自身颜色。
                #ifndef UNITY_COLORSPACE_GAMMA
                    rim.rgb = LinearToSRGB(rim.rgb);
                #endif
                half gray = dot(rim.rgb, half3(0.2126h, 0.7152h, 0.0722h));
                half silver = (gray * _Steel - 0.5h) * 1.03h + 0.5h;
                rim.rgb = saturate(lerp(lerp(gray.xxx, rim.rgb, 1.03h), silver.xxx, _FrameStyle.x));
                rim.rgb = lerp(rim.rgb, 1.0h, 0.22h * _FrameStyle.y);
                #ifndef UNITY_COLORSPACE_GAMMA
                    rim.rgb = SRGBToLinear(rim.rgb);
                #endif

                // 立绘宽度取源图的 92.4%，上缘距顶 9.9%。通过异形窗口露出，避免矩形四角穿帮。
                const float artHeight = 0.924 * 1.0105 / (1.5 * 1.0275 * 0.7);
                float2 face = saturate((uv - float2(0.038, 0.901 - artHeight)) / float2(0.924, artHeight));
                half4 art = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, _Crop.xy + face * _Crop.zw);
                // 只改变开窗内的画面，保留可识别稀有度的框色。
                art.rgb = ManuscriptArt(art.rgb, face, _Manuscript);
                art.rgb = lerp(art.rgb, half3(0.004h, 0.008h, 0.014h), _FrameStyle.z);
                half behind = mask.r * art.a * (1 - rim.a);
                half opacity = rim.a + behind;
                half3 rgb = rim.rgb * rim.a + art.rgb * behind;
                // 先合成框和立绘再撕开。透明边缘的纸纤维与框一起按覆盖率预乘。
                if (_Tear.x != 0)
                    rgb = CardRip(rgb, input.uv, _Tear.xy, opacity);
                return half4(rgb, opacity) * _FrameStyle.w;
            }
            ENDHLSL
        }
    }
}
