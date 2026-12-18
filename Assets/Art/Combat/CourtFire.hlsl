#ifndef MYSTERIOUS_COURT_FIRE
#define MYSTERIOUS_COURT_FIRE

// 默认跟随引擎时间。进入结算时锁定当前帧，退出后保留相位差。
float CourtTime()
{
    return (1 - _CourtClock.x) * _Time.y + _CourtClock.y;
}

// 在格子的局部坐标中画火。用缓慢摆动的焰根与更快上升的气流切出分离的焰尖。
float FlameNoise(float2 p)
{
    float2 id = floor(p);
    float2 t = frac(p);
    t = t * t * (3 - 2 * t);
    float4 h = dot(id, float2(1, 73)) + float4(0, 1, 73, 74);
    h = frac(h * 0.1031);
    h *= h + 33.33;
    h = frac(h * (h + h));
    return lerp(lerp(h.x, h.y, t.x), lerp(h.z, h.w, t.x), t.y);
}

half4 CourtFire(float2 uv, float phase, bool onCard)
{
    float time = CourtTime();
    float y = uv.y;
    float x = uv.x;
    float side = min(x, 1 - x);
    float drift = sin(y * 8 - time * 3 + phase);
    float sway = 0.075 * drift + 0.065 * sin(y * 13 - time * 5.1 + 2 * phase);
    float2 p = float2(x + (0.23 + y) * sway + phase, y - time * 0.71);
    float flow = FlameNoise(p * float2(4.6, 2.3));
    float fold = FlameNoise(p * float2(8.2, 3.1) + float2(flow * 1.5, -time * 0.55));
    float tip = FlameNoise(p * float2(13, 5) + float2(fold * 1.7, -time * 1.15));

    // 立绘上将火舌约束在下沿和左右两侧。空地从底部铺满，保留中央的暖光与炭火。
    float field = 0.39 + 0.67 * (flow - 0.5) + 0.46 * (fold - 0.5) + 0.22 * (tip - 0.5);
    float height = onCard ? y + 0.62 * smoothstep(0.04, 0.27, side) : y + 0.19 * abs(x - 0.5);
    float fuel = field + 0.10 * sin(15 * x + sway * 9 + phase) - height;
    fuel = max(fuel, (onCard ? 0.16 : 0.22) + 0.20 * tip - 1.5 * y);
    float aa = clamp(fwidth(fuel) * 0.55, 0.008, 0.045);

    // 朱红、橘、琥珀与奶油黄分四层，保持与火弹术立绘相同的硬边色块。
    half3 color = half3(0.69, 0.033, 0.012);
    color = lerp(color, half3(1, 0.134, 0.012), smoothstep(0.055-aa, 0.055+aa, fuel));
    color = lerp(color, half3(1, 0.43, 0.028), smoothstep(0.17-aa, 0.17+aa, fuel));
    color = lerp(color, half3(1, 0.84, 0.31), smoothstep(0.32-aa, 0.32+aa, fuel));
    float flame = smoothstep(-aa, aa, fuel);
    float halo = saturate(1.0 + 2.6 * fuel);
    float glow = halo * halo;
    half3 smoke = lerp(half3(0.075, 0.014, 0.026), half3(0.56, 0.054, 0.008), glow);
    color = lerp(smoke, color, flame);

    // 少量菱形余烬，随热流上浮，在格子顶端熄灭。
    float column = (x + 0.35 * sway) * 5;
    float2 sparks = float2(column, y * 2.5 - time * 1.25 + phase + floor(column) * 0.618);
    float jitter = frac(dot(floor(sparks), float2(0.618, 0.361)) + phase);
    float2 delta = abs(frac(sparks) - float2(0.24 + 0.52 * jitter, 0.5));
    float spark = (1 - smoothstep(0.035, 0.13, delta.x + delta.y)) * smoothstep(0.38, 0.77, jitter);
    spark *= 1 - smoothstep(0.82, 0.98, y);
    color = lerp(color, half3(1.0, 0.76, 0.19), spark);

    float alpha = onCard ? (0.27 * glow + 0.63 * flame + spark) * (1 - smoothstep(0.08, 0.28, side) * smoothstep(0.05, 0.27, y))
                         : 0.43 + 0.42 * glow + 0.12 * flame + spark;
    return half4(color, saturate(alpha));
}
#endif
