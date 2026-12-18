Shader "Mysterious Cards/Mist Shield"
{
    Properties
    {
        [PerRendererData] _MainTex("Texture", 2D) = "white" {}
        _Tint("Mist", Color) = (0.745, 0.49, 1, 1)
        _Film("Film opacity", Range(0, 0.2)) = 0.038
        _Rim("Rim opacity", Range(0, 1)) = 0.6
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
                half _Film;
                half _Rim;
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
                // 在整张牌的 UV 上计算至四边的距离。横纵尺度按卡面宽高比统一。
                float2 uv = input.uv;
                float2 edge = min(uv, 1.0 - uv) * float2(1.0, 1.3);
                float d = min(edge.x, edge.y);
                float aa = max(0.004, fwidth(d));
                // 反光落在阵营色与内描边交界处，留出外沿的青色或红色。
                float seam = 5.0 / 160.0;
                float rim = 1.0 - smoothstep(0.0, 0.013 + aa, abs(d - seam));
                float mist = 1.0 - smoothstep(seam, 0.142, d);
                float corner = 1.0 - smoothstep(0.0, 0.18, max(edge.x, edge.y));

                // 微弱的斜向高光止于牌边，中央只留透明薄膜。
                float glint = abs(uv.x - uv.y);
                float ray = 1.0 - smoothstep(0.0, 0.085, abs(glint - 0.66));
                float shine = (0.34 * corner + ray * 0.54) * mist;
                float edgeLight = (0.77 * rim + 0.44 * mist + shine) * smoothstep(0.0, seam, d);
                // 框外一圈紫光在抵达相邻卡片前淡出，不覆盖阵营色。
                float halo = smoothstep(-0.019, -0.008, d) * (1.0 - smoothstep(-0.004, 0.006, d));
                float alpha = _Film + _Rim * (edgeLight + 1.08 * halo);
                return half4(lerp(_Tint.rgb, 1.0, shine + 0.18 * rim), saturate(alpha) * _Tint.a);
            }
            ENDHLSL
        }
    }
}
