// Thermal scopes: what a warm body (soldier, bot, dummy, fresh corpse) draws as, only inside a thermal scope's camera.
// It writes a marker colour (full red + full blue) the ThermalView shader recognises as heat; green carries how hot the
// spot is: 0 facing the scope (hottest, core of the body), up to 0.35 at the silhouette's edge (cooler rim).
// No lighting, no fog: the marker must reach the scope picture unchanged.
Shader "NoMansLand/ThermalHeat"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct V { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; };
            V vert(A a)
            {
                V o;
                float3 p = TransformObjectToWorld(a.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(p);
                o.normalWS = TransformObjectToWorldNormal(a.normalOS);
                o.viewWS = GetWorldSpaceViewDir(p);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                float f = saturate(abs(dot(normalize(i.normalWS), normalize(i.viewWS))));
                return half4(1.0, (1.0 - f) * 0.35, 1.0, 1.0);
            }
            ENDHLSL
        }
    }
}
