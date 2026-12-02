// Shared code for the Golfie uGUI shaders: the UI/Default vertex path (masking, clipping,
// gamma vertex colours), rect size from derivatives, signed distance shapes and noise.
#ifndef GOLFIE_UI_INCLUDED
#define GOLFIE_UI_INCLUDED

#include "UnityCG.cginc"
#include "UnityUI.cginc"

struct appdata_t
{
    float4 vertex   : POSITION;
    float4 color    : COLOR;
    float2 texcoord : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct v2f
{
    float4 vertex : SV_POSITION;
    half4  color  : COLOR;
    float2 uv     : TEXCOORD0;
    float4 local  : TEXCOORD1; // canvas-space position, in canvas units
    float4 mask   : TEXCOORD2;
    UNITY_VERTEX_OUTPUT_STEREO
};

float4 _ClipRect;
float _UIMaskSoftnessX;
float _UIMaskSoftnessY;
int _UIVertexColorAlwaysGammaSpace;

v2f GolfieVert(appdata_t v, half4 tint)
{
    v2f o;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float4 clipPos = UnityObjectToClipPos(v.vertex);
    o.vertex = clipPos;
    o.local = v.vertex;
    o.uv = v.texcoord;

    float2 pixelSize = clipPos.w;
    pixelSize /= abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));
    float4 clampedRect = clamp(_ClipRect, -2e10, 2e10);
    o.mask = float4(v.vertex.xy * 2 - clampedRect.xy - clampedRect.zw,
                    0.25 / (0.25 * half2(_UIMaskSoftnessX, _UIMaskSoftnessY) + abs(pixelSize.xy)));

    if (_UIVertexColorAlwaysGammaSpace && !IsGammaSpace())
        v.color.rgb = UIGammaToLinear(v.color.rgb);
    o.color = v.color * tint;
    return o;
}

// Applies RectMask2D clipping and alpha clip, then premultiplies for "Blend One OneMinusSrcAlpha".
half4 GolfieFinish(half4 c, v2f i)
{
    #ifdef UNITY_UI_CLIP_RECT
    half2 m = saturate((_ClipRect.zw - _ClipRect.xy - abs(i.mask.xy)) * i.mask.zw);
    c.a *= m.x * m.y;
    #endif
    #ifdef UNITY_UI_ALPHACLIP
    clip(c.a - 0.001);
    #endif
    c.rgb *= c.a;
    return c;
}

// Width and height of the drawn rect in canvas units, from how uv (0-1 across an Image
// without a sprite) and canvas position change between pixels. Works for rotated rects too,
// so materials can use sizes in canvas units without a script feeding them per element.
// axisU and axisV are the rect's x and y directions on the canvas, for lighting rotated rects.
float2 RectAxes(float2 uv, float2 pos, out float2 axisU, out float2 axisV)
{
    float2 dux = ddx(uv), duy = ddy(uv);
    float2 dpx = ddx(pos), dpy = ddy(pos);
    float det = dux.x * duy.y - duy.x * dux.y;
    det = abs(det) < 1e-12 ? 1e-12 : det;
    float2 alongU = (dpx * duy.y - dpy * dux.y) / det;
    float2 alongV = (dpy * dux.x - dpx * duy.x) / det;
    float2 size = float2(length(alongU), length(alongV));
    axisU = alongU / max(size.x, 1e-5);
    axisV = alongV / max(size.y, 1e-5);
    return size;
}

float2 RectSize(float2 uv, float2 pos)
{
    float2 axisU, axisV;
    return RectAxes(uv, pos, axisU, axisV);
}

// Canvas units covered by one screen pixel, for anti-aliasing.
float PixelSize(float2 pos)
{
    return max(length(ddx(pos)), 1e-4);
}

float Sq(float x) { return x * x; }

float SdRoundBox(float2 p, float2 halfSize, float radius)
{
    float2 q = abs(p) - halfSize + radius;
    return length(max(q, 0)) + min(max(q.x, q.y), 0) - radius;
}

// Cheap ellipse distance, exact on the axes and close enough elsewhere for edges and bevels.
float SdEllipse(float2 p, float2 halfSize)
{
    float k0 = length(p / halfSize);
    float k1 = length(p / (halfSize * halfSize));
    return k0 * (k0 - 1.0) / max(k1, 1e-5);
}

float Hash21(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float ValueNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3 - 2 * f);
    return lerp(lerp(Hash21(i), Hash21(i + float2(1, 0)), u.x),
                lerp(Hash21(i + float2(0, 1)), Hash21(i + 1), u.x), u.y);
}

// About 0 to 0.94, centred near 0.47.
float Fbm(float2 p)
{
    float sum = 0, amp = 0.5;
    for (int k = 0; k < 4; k++)
    {
        sum += amp * ValueNoise(p);
        p = p * 2.03 + 17.1;
        amp *= 0.5;
    }
    return sum;
}

// Distance to the nearest random cell centre: 0 in the middle of a pebble, about 0.6 in the cracks.
float Cells(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float best = 8;
    for (int y = -1; y <= 1; y++)
    for (int x = -1; x <= 1; x++)
    {
        float2 cell = float2(x, y);
        float h = Hash21(i + cell);
        float2 centre = cell + float2(h, Hash21(i + cell + h));
        best = min(best, length(centre - f));
    }
    return best;
}

#endif
