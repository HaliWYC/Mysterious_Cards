#ifndef MYSTERIOUS_CARDS_MANUSCRIPT_INCLUDED
#define MYSTERIOUS_CARDS_MANUSCRIPT_INCLUDED

// 两种框与飞行的纸片共用立绘坐标（左上角为原点）和同一张时间表。
static const float2 ScrapGrid = float2(10, 14);

float ScrapSeed(float2 cell)
{
    float3 p = frac(cell.xyx * float3(.1031, .1137, .1379));
    p += dot(p, p.yzx + 31.32);
    return frac((p.x + p.y) * p.z);
}

float ScrapArrival(float2 cell)
{
    float2 offset = abs((cell + .5) / ScrapGrid - .5);
    return .26 + .79 * max(offset.x, offset.y) + .24 * ScrapSeed(cell);
}

// 横刷六道，在边缘折返。鬃毛长短沿刷头变化，带出参差的扫痕。
float BrushArrival(float2 pos)
{
    float v = clamp(pos.y * 6 + .038 * sin(pos.x * 17), 0, 5.999);
    float row = floor(v);
    float u = frac(row * .5) > .25 ? 1 - pos.x : pos.x;
    float teeth = .04 * sin(v * 16) + .023 * sin(v * 57) + .019 * sin(v * 157);
    return .024 + .138 * (row + .93 * u + .035 + teeth + .12 * abs(frac(v) - .5));
}

half3 ManuscriptArt(half3 rgb, float2 uv, float4 state)
{
    if (state.x == 0 && state.y == 0) return rgb;
    half luma = dot(rgb, half3(.2126h, .7152h, .0722h));
    half3 grey = luma * half3(.55h, .59h, .64h) + half3(.012h, .018h, .027h);
    if (state.y == 0) return grey;

    float2 pos = float2(uv.x, 1 - uv.y);
    const half3 paper = half3(1, .82h, .48h);
    if (state.y > 0)
    {
        // 在每张纸片落地时显色。打散接缝，避免整齐的方块网格。
        float2 p = pos * ScrapGrid;
        p += .16 * sin(p.yx * 2.3) + .055 * sin(p.yx * 14);
        float2 cell = clamp(floor(p), 0, ScrapGrid - 1);
        float age = state.z - ScrapArrival(cell);
        half3 tinted = lerp(grey, rgb, smoothstep(-.012, .048, age));
        return lerp(tinted, paper, .71 * (1 - smoothstep(0, .062, abs(age))));
    }

    float age = state.z - BrushArrival(pos);
    // 拆掉最后一张后保留灰色底稿，还有副本时扫痕后逐渐露出下一层彩色画面。
    half3 under = lerp(grey, rgb, (1 - state.x) * smoothstep(.012, .116, age));
    half3 brushed = lerp(rgb, under, smoothstep(-.004, .004, age));
    return lerp(brushed, paper, .85 * (1 - smoothstep(.001, .016, abs(age))));
}

#endif
