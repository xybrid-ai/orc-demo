#ifndef XYBRID_MARSH_NOISE
#define XYBRID_MARSH_NOISE

float MarshHash(float2 p)
{
    float3 q = frac(p.xyx * float3(.1031, .1030, .0973));
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

float MarshNoise(float2 p)
{
    float2 cell = floor(p), t = frac(p);
    t = t * t * (3 - 2 * t);
    return lerp(lerp(MarshHash(cell), MarshHash(cell + float2(1, 0)), t.x),
                lerp(MarshHash(cell + float2(0, 1)), MarshHash(cell + 1), t.x), t.y);
}

float MarshFbm(float2 p)
{
    const float2x2 octave = float2x2(1.72, 1.21, -1.21, 1.72);
    float sum = 0, weight = .54;
    [unroll] for (int i = 0; i < 4; i++)
    {
        sum += weight * MarshNoise(p);
        p = mul(octave, p) + 8.7;
        weight *= .5;
    }
    return sum;
}
#endif
