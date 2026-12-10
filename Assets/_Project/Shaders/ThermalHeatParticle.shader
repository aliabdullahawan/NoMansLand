// Thermal scopes: what a flame particle (camp fires, burning houses, molotov fire, torches) draws as inside a thermal
// scope's camera: the flame's own shape (texture brightness x alpha, flipbook UVs kept) in the heat marker colour the
// ThermalView shader reads as hot (see ThermalHeat). Faint edges of the sprite are cut off.
Shader "NoMansLand/ThermalHeatParticle"
{
    Properties
    {
        _MainTex ("Flame texture", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct V { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            V vert(A a)
            {
                V o;
                o.positionCS = TransformObjectToHClip(a.positionOS.xyz);
                o.color = a.color; o.uv = TRANSFORM_TEX(a.uv, _MainTex);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                // erosion-style flame shaders fade particles out through vertex alpha: count it softly
                half a = t.a * max(t.r, max(t.g, t.b)) * sqrt(saturate(i.color.a));
                clip(a - 0.06);
                return half4(1.0, (1.0 - saturate(a * 1.6)) * 0.3, 1.0, 1.0);
            }
            ENDHLSL
        }
    }
}
