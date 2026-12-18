#ifndef MYSTERIOUS_CARDS_RIP_INCLUDED
#define MYSTERIOUS_CARDS_RIP_INCLUDED

// 两半在同一张纸的局部坐标内取样，锯齿随纸片转动，裂口两侧互补。
float CardRipJitter(float y)
{
    float i = floor(y);
    float a = frac((i * 0.73 + 1.27) * i);
    float b = frac(((i + 1) * 0.73 + 1.27) * (i + 1));
    return lerp(a, b, frac(y)) - 0.5;
}

half3 CardRip(half3 rgb, float2 uv, float2 piece, half coverage)
{
    float seam = 0.5 + CardRipJitter(uv.y * 14) * 0.105 + CardRipJitter(uv.y * 49) * 0.037;
    float d = (uv.x - seam) * piece.x;
    float aa = max(0.002, fwidth(d));
    clip(d);
    float cut = smoothstep(0, 0.06, piece.y - (1 - uv.y));
    float fiber = 1 - smoothstep(0.006, 0.012 + aa, abs(d));
    return lerp(rgb, half3(1, 0.82, 0.54) * coverage, cut * fiber);
}

#endif
