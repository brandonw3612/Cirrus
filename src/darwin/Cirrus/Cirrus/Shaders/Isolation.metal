// Animated four-color background for the playback detail page.
//
// Metal port of the WinUI `Isolation` ComputeSharp pixel shader, itself ported by jayfunc from
// https://github.com/Storyteller-Studios/Isolation (ShaderTest.UWP/Shaders/effect.hlsl) and edited by RaspberryKan.
// The light-wave pass is omitted because the Windows app ships with it disabled.

#include <metal_stdlib>
#include <SwiftUI/SwiftUI_Metal.h>
using namespace metal;

namespace isolation {

float2 rotate(float2 p, float a) {
    float c = cos(a);
    float s = sin(a);
    return float2(p.x * c - p.y * s, p.x * s + p.y * c);
}

float2 hash(float2 p) {
    p = float2(dot(p, float2(2127.1, 81.17)), dot(p, float2(1269.5, 283.37)));
    return fract(sin(p) * 43758.5453);
}

float noise(float2 p) {
    float2 i = floor(p);
    float2 f = fract(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float n = mix(
        mix(dot(-1.0 + 2.0 * hash(i + float2(0.0, 0.0)), f - float2(0.0, 0.0)),
            dot(-1.0 + 2.0 * hash(i + float2(1.0, 0.0)), f - float2(1.0, 0.0)),
            u.x),
        mix(dot(-1.0 + 2.0 * hash(i + float2(0.0, 1.0)), f - float2(0.0, 1.0)),
            dot(-1.0 + 2.0 * hash(i + float2(1.0, 1.0)), f - float2(1.0, 1.0)),
            u.x),
        u.y);
    return 0.5 + 0.5 * n;
}

float linearToSrgb(float c) {
    return c <= 0.0031308 ? 12.92 * c : 1.055 * pow(max(c, 0.0), 1.0 / 2.4) - 0.055;
}

float3 oklabToSrgb(float3 c) {
    float l_ = c.x + 0.3963377774 * c.y + 0.2158037573 * c.z;
    float m_ = c.x - 0.1055613458 * c.y - 0.0638541728 * c.z;
    float s_ = c.x - 0.0894841775 * c.y - 1.2914855480 * c.z;

    float l = l_ * l_ * l_;
    float m = m_ * m_ * m_;
    float s = s_ * s_ * s_;

    float r = +4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s;
    float g = -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s;
    float b = -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s;

    return saturate(float3(linearToSrgb(r), linearToSrgb(g), linearToSrgb(b)));
}

// Hermite step that, unlike Metal's `smoothstep`, is defined for edge0 > edge1 (as HLSL's is in practice).
float hermite(float edge0, float edge1, float x) {
    float t = saturate((x - edge0) / (edge1 - edge0));
    return t * t * (3.0 - 2.0 * t);
}

// Zero-mean triangle-distributed noise in [-1, 1] from a uniform value in [0, 1].
float remapTri(float v) {
    float orig = v * 2.0 - 1.0;
    float s = sign(orig);
    return s * sqrt(abs(orig)) - s;
}

float3 screenSpaceDither(float2 position, float time) {
    float value = dot(float2(131.0, 312.0), position + time);
    float3 d = fract(float3(value) / float3(103.0, 71.0, 97.0));
    return float3(remapTri(d.x), remapTri(d.y), remapTri(d.z)) / 255.0;
}

} // namespace isolation

/// SwiftUI color effect. `size` is the view size in points; colors are in Oklab space.
[[ stitchable ]] half4 isolationBackground(
    float2 position,
    half4 currentColor,
    float2 size,
    float time,
    float3 color1,
    float3 color2,
    float3 color3,
    float3 color4
) {
    float2 uv = position / max(size, float2(1.0));
    float2 tuv = uv - 0.5;

    float degree = isolation::noise(float2(time * 0.1, tuv.x * tuv.y));
    tuv = isolation::rotate(tuv, ((degree - 0.5) * 720.0 + 180.0) * M_PI_F / 180.0);

    const float frequency = 5.0;
    const float amplitude = 25.0;
    float speed = time * 0.75;
    tuv.x += sin(tuv.y * frequency + speed) / amplitude;
    tuv.y += sin(tuv.x * frequency * 1.5 + speed) / (amplitude * 0.5);

    float rotatedX = isolation::rotate(tuv, -5.0 * M_PI_F / 180.0).x;
    float3 layer1 = mix(color1, color2, isolation::hermite(-0.3, 0.2, rotatedX));
    float3 layer2 = mix(color3, color4, isolation::hermite(-0.3, 0.2, rotatedX));
    float3 composed = mix(layer1, layer2, isolation::hermite(0.5, -0.3, tuv.y));

    float3 dither = isolation::screenSpaceDither(position, time);
    return half4(half3(saturate(isolation::oklabToSrgb(composed) + dither)), 1.0h);
}
