namespace PrairieStatic.Runner.Ui
{
    /// <summary>
    /// One program for everything. The mode travels with the vertex, so a panel, its picture and its text are a single draw call. Colours arrive as sRGB bytes, all work is in
    /// linear light and the output is premultiplied.
    /// </summary>
    internal static class UiShaders
    {
        public const string Vertex = @"#version 320 es
precision highp float;
layout(location = 0) in vec2 aPos; layout(location = 1) in vec2 aUv; layout(location = 2) in vec4 aColor; layout(location = 3) in uvec4 aBits;
uniform mat4 uMatrix; uniform float uAlpha;
out vec2 vUv; out vec2 vPos; out vec4 vColor; flat out uvec4 vBits;
vec3 linear(vec3 c) { return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c)); }
void main() { gl_Position = uMatrix * vec4(aPos, 0.0, 1.0); vUv = aUv; vPos = aPos; vColor = vec4(linear(aColor.rgb), aColor.a * uAlpha); vBits = aBits; }
";
        public const string Fragment = @"#version 320 es
precision highp float; precision highp int; precision highp sampler2D;
uniform sampler2D uImage; uniform sampler2D uFont; uniform float uSpread; uniform int uEncode; uniform vec4 uOuterRect; uniform vec4 uOuterSoft;
layout(std140) uniform Clips { vec4 clips[256]; };
layout(std140) uniform Styles { vec4 styles[384]; };
in vec2 vUv; in vec2 vPos; in vec4 vColor; flat in uvec4 vBits;
layout(location = 0) out vec4 oColor;

float inside(vec4 rect, vec4 soft) { vec4 d = clamp(vec4(vPos - rect.xy, rect.zw - vPos) * soft.xyxy + soft.z, 0.0, 1.0); return d.x * d.y * d.z * d.w; }
// Distance to the outline in atlas texels, positive inside the letter.
float field(vec2 uv) { return (textureLod(uFont, uv, 0.0).r - 0.5) * uSpread; }

void main()
{
    vec2 dx = dFdx(vUv), dy = dFdy(vUv); uint mode = vBits.z; vec4 c = vColor; float cover = 1.0;
    if (mode == 0u) c *= textureGrad(uImage, vUv, dx, dy);
    else if (mode == 1u || mode == 3u)
    {
        vec2 size = vec2(textureSize(uFont, 0)), gx = dx * size, gy = dy * size; float texels = max(1e-3, sqrt(0.5 * (dot(gx, gx) + dot(gy, gy)))), em = float(vBits.w), width; vec4 d;
        // Small letters shrink several texels into a pixel: four samples on a turned grid, each with half the filter, keep thin strokes even.
        if (texels > 1.4) { vec2 p = dx * 0.375 + dy * 0.125, q = dy * 0.375 - dx * 0.125; d = vec4(field(vUv + p), field(vUv + q), field(vUv - p), field(vUv - q)); width = texels * 0.6; }
        else { d = vec4(field(vUv)); width = texels; }
        int s = int(vBits.y) * 3; vec4 shape = styles[s];
        if (mode == 3u) { width = max(width, 2.0 * styles[s + 1].x * em); cover = dot(clamp((d + shape.w * em) / width + 0.5, 0.0, 1.0), vec4(0.25)); }
        else
        {
            d += shape.x * em; width = max(width, 2.0 * shape.y * em); float half_ = shape.z * em;
            if (half_ > 0.0)
            {
                float outer = dot(clamp((d + half_) / width + 0.5, 0.0, 1.0), vec4(0.25)), inner = dot(clamp((d - half_) / width + 0.5, 0.0, 1.0), vec4(0.25)); vec4 o = styles[s + 2]; o.a *= c.a;
                vec4 mixed = mix(vec4(o.rgb * o.a, o.a), vec4(c.rgb * c.a, c.a), inner); c = mixed.a > 0.0 ? vec4(mixed.rgb / mixed.a, mixed.a) : vec4(0.0); cover = outer;
            }
            else cover = dot(clamp(d / width + 0.5, 0.0, 1.0), vec4(0.25));
        }
    }
    else if (mode == 4u) { float g = max(1e-5, length(vec2(dx.x, dy.x))); cover = clamp((vUv.y - abs(vUv.x)) / g + 0.5, 0.0, min(1.0, 2.0 * vUv.y / g)); }
    int k = int(vBits.x) * 2; cover *= inside(clips[k], clips[k + 1]) * inside(uOuterRect, uOuterSoft);
    if (uEncode != 0) c.rgb = mix(c.rgb * 12.92, 1.055 * pow(max(c.rgb, vec3(0.0031308)), vec3(1.0 / 2.4)) - 0.055, step(vec3(0.0031308), c.rgb));
    c.a *= cover; oColor = vec4(c.rgb * c.a, c.a);
}
";
    }
}
