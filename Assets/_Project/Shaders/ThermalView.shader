// Thermal scope picture (UI RawImage showing the scope camera). Two palettes:
//  _Red 0  white-hot: the world turns into dim, low-contrast grey (cold), warm bodies and flames (drawn by ThermalHeat /
//          ThermalHeatParticle) glow white with a slightly cooler rim. Sensor grain and a faint scan pattern.
//  _Red 1  red heat: the world stays in its own colours (a little muted so the heat stands out), warm bodies and flames
//          show bright red with a hotter orange core and a soft red glow around them.
// Works under a UI Mask (stencil block as in UI/Default).
Shader "NoMansLand/ThermalView"
{
    Properties
    {
        [PerRendererData] _MainTex ("Scope picture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Gain ("World brightness", Float) = 0.42
        _Floor ("Coldest grey", Float) = 0.06
        _Grain ("Grain", Float) = 0.05
        _Red ("Red heat palette (0 white-hot grey, 1 red on the normal world)", Float) = 0

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct A { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float4 screen : TEXCOORD1; };
            sampler2D _MainTex; float4 _MainTex_ST; float4 _MainTex_TexelSize;
            fixed4 _Color; float _Gain, _Floor, _Grain, _Red;
            V vert(A a)
            {
                V o;
                o.pos = UnityObjectToClipPos(a.vertex);
                o.uv = TRANSFORM_TEX(a.uv, _MainTex);
                o.color = a.color * _Color;
                o.screen = ComputeScreenPos(o.pos);
                return o;
            }
            float Heat(float3 c) { return saturate((min(c.r, c.b) - c.g - 0.3) * 5.0) * saturate(1.0 - (abs(c.r - c.b) - 0.15) * 4.0); }
            float Hash(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }
            fixed4 frag(V i) : SV_Target
            {
                float3 c = tex2D(_MainTex, i.uv).rgb;
                float heat = Heat(c);
                float lum = dot(c, float3(0.3, 0.59, 0.11));
                // auto gain (white-hot): the picture's average brightness, from its smallest mip, is brought up to a
                // daylight level, so a dark night reads like noon
                float avg = dot(tex2Dlod(_MainTex, float4(0.5, 0.5, 0, 12)).rgb, float3(0.3, 0.59, 0.11));
                float gain = _Red > 0.5 ? 1.0 : clamp(0.22 / max(avg, 0.005), 1.0, 5.0);
                // world: cold grey, a touch of local contrast from a small blur so shapes still read
                float2 t = _MainTex_TexelSize.xy * 1.5;
                float3 b = (tex2D(_MainTex, i.uv + float2(t.x, 0)).rgb + tex2D(_MainTex, i.uv - float2(t.x, 0)).rgb
                          + tex2D(_MainTex, i.uv + float2(0, t.y)).rgb + tex2D(_MainTex, i.uv - float2(0, t.y)).rgb) * 0.25;
                float bl = dot(b, float3(0.3, 0.59, 0.11));
                float gl = saturate(lum * gain);
                float world = _Floor + _Gain * gl + (lum - bl) * gain * 0.35 + 0.5 * smoothstep(0.9, 1.0, lum);
                // a warm body: core white, rim a little cooler; the heat of neighbouring pixels glows softly around it
                float core = 1.0 - c.g / 0.35 * 0.22;
                float halo = max(max(Heat(tex2D(_MainTex, i.uv + float2(t.x, 0) * 2).rgb), Heat(tex2D(_MainTex, i.uv - float2(t.x, 0) * 2).rgb)),
                                 max(Heat(tex2D(_MainTex, i.uv + float2(0, t.y) * 2).rgb), Heat(tex2D(_MainTex, i.uv - float2(0, t.y) * 2).rgb)));
                float2 sp = i.screen.xy / max(i.screen.w, 1e-5) * _ScreenParams.xy;
                float n = Hash(floor(sp * 0.5) + frac(_Time.y * 37.0) * 91.0) - 0.5;
                if (_Red > 0.5)
                {
                    float3 seen = lerp(c, lum.xxx, 0.2) * 0.9;
                    float3 hot = lerp(float3(0.6, 0.0, 0.0), float3(1.0, 0.08, 0.04), saturate(core * 1.4 - 0.4));
                    seen = lerp(seen, float3(0.9, 0.05, 0.03), halo * 0.45);
                    float3 rc = lerp(seen, hot, heat) + n * _Grain * 0.3;
                    return fixed4(saturate(rc), i.color.a);
                }
                float v = lerp(world + halo * 0.25, 0.78 + 0.22 * core, heat);
                // sensor grain (changes every frame) and a faint line pattern
                v += n * _Grain;
                v *= 0.97 + 0.03 * sin(sp.y * 1.6);
                v = saturate(v);
                return fixed4(v * 0.97, v, v * 0.98, i.color.a);
            }
            ENDCG
        }
    }
}
