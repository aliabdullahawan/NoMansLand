// Soldiers: URP's normal physically based lighting with the ORIGINAL colours of the model (the texture is never made
// lighter or tinted). A soldier is easy to spot because of light only, all of it neutral:
//  - _Gloss           shiny gear: sun and sky show on it
//  - _Fill            soft light from where you look, so his own colours show in the shade instead of plain black
//  - _Rim             light on his outline, thin when he is near, wider the farther away he is; weak on bright
//                     ground (there his dark gear shows by itself), stronger in shade, storm, dusk and at night
//  - _Glint           two lights behind him, left and right above: highlights that run over the gear when he moves
//  - _Skin            bare skin in the texture (pink) lets a little light through like real skin
//  - _ClearAir        fog hides him less than the ground around him
// All of it is scaled with the light of the sky (sun + ambient), so he shines by day and only glimmers at night.
Shader "NoMansLand/Soldier"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.5
        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        _MetallicGlossMap("Metallic (R) Smoothness (A)", 2D) = "white" {}
        _BumpScale("Normal Scale", Float) = 1.0
        _BumpMap("Normal Map", 2D) = "bump" {}
        _OcclusionStrength("Occlusion", Range(0.0, 1.0)) = 1.0
        _OcclusionMap("Occlusion Map", 2D) = "white" {}
        [HDR] _EmissionColor("Emission", Color) = (0,0,0)
        _EmissionMap("Emission Map", 2D) = "white" {}

        [Header(Easy to spot)]
        _Gloss("Shiny gear", Range(0, 1)) = 0.15
        _Fill("Fill light", Range(0, 3)) = 0.8
        _Rim("Edge light", Range(0, 4)) = 1.0
        _Glint("Moving highlights", Range(0, 4)) = 1.0
        [HDR] _ShineColor("Colour of the shine (neutral)", Color) = (1, 1, 1, 1)
        _Skin("Real skin", Range(0, 1)) = 0
        _ClearAir("Seen through fog", Range(0, 0.9)) = 0.5

        _Cull("Cull", Float) = 2.0
        [HideInInspector] _MainTex("BaseMap", 2D) = "white" {}
        [HideInInspector] _Color("Base Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "True" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex LitPassVertex
            #pragma fragment SoldierFragment

            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma shader_feature_local_fragment _OCCLUSIONMAP

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_fragment _ REFLECTION_PROBE_ROTATION
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer

            #include "SoldierInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            half Highlight(half3 n, half3 l, half3 v, half power)
            {
                return pow(saturate(dot(n, SafeNormalize(l + v))), power);
            }

            void SoldierFragment(
                Varyings input
                , FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC
                , out half4 outColor : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                SurfaceData s;
                InitializeStandardLitSurfaceData(input.uv, s);
                // two-sided soldiers: the inside of a sleeve or a small gap is dark cloth, you never look through him
                half inside = IS_FRONT_VFACE(face, half(0.0), half(1.0));
                input.normalWS = lerp(input.normalWS, -input.normalWS, inside);
                s.albedo *= half(1.0) - half(0.75) * inside; s.smoothness *= half(1.0) - inside; s.emission *= half(1.0) - inside;
                InputData d;
                InitializeInputData(input, s.normalTS, d);
                InitializeBakedGIData(input, d);

                half4 color = UniversalFragmentPBR(d, s);

                // ---- the light soldiers get on top
                half3 V = d.viewDirectionWS, N = d.normalWS, G = NormalizeNormalPerPixel(input.normalWS);   // G: without the fine normal map = a clean edge
                float dist = distance(GetCameraPositionWS(), d.positionWS);
                half far01 = saturate(dist / 75.0), near01 = saturate((dist - 0.6) / 1.4);      // our own arms and legs stay calm
                half3 sky = SampleSH(half3(0.0, 1.0, 0.0));
                half3 light = sky * 0.85 + _MainLightColor.rgb * 0.26;
                half amount = max(dot(light, half3(0.33, 0.34, 0.33)), 0.01);
                // nearly neutral light, and the darker the weather the more he is helped (1 at noon, 2 in a storm and at night)
                light = lerp(light, amount.xxx, 0.6) * min(pow(max(0.77 / amount, 1.0), 0.5), 2.1);
                half nv = saturate(dot(N, V)), gv = saturate(dot(G, V)), top = saturate(G.y * 0.5 + 0.62);
                // help: 0 on bright ground (sun, or an open white sky): his own dark gear shows best there and stays as it is;
                // 1 in the shade, in a storm, at dusk and at night. The sun is asked 1.3 m closer to it, so the shadow he
                // throws on himself does not count.
                half sunHere = 1.0;
            #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                sunHere = MainLightRealtimeShadow(TransformWorldToShadowCoord(d.positionWS + _MainLightPosition.xyz * 1.3));
            #endif
                half ground = dot(sky * 0.85 + _MainLightColor.rgb * (sunHere * 0.6 * saturate(_MainLightPosition.y * 1.6)), half3(0.33, 0.34, 0.33));
                half help = 1.0 - smoothstep(0.30, 0.75, ground);

                // his own colours, lit from where you look
                half3 paint = lerp(s.albedo, max(s.albedo, s.albedo / max(Max3(s.albedo.r, s.albedo.g, s.albedo.b), 0.02) * 0.035), 1.0 - s.metallic);
                half3 fill = paint * light * (_Fill * (1.0 + 0.3 * far01) * lerp(0.2, 1.0, help) * (0.35 + 0.5 * nv + 0.25 * top) * lerp(1.0, s.occlusion, 0.8));
                // light on his outline; against a bright sky it stays thin, there the darker body is what shows
                half backSky = smoothstep(0.0, 0.14, -V.y) * saturate(sky.g * 1.5);
                half rim = smoothstep(lerp(0.55, 0.12, far01), lerp(0.95, 0.48, far01), 1.0 - gv) * lerp(top, 1.0, 0.4) * (1.0 - 0.7 * backSky) * lerp(0.35, 1.0, help);
                // highlights: only smooth gear shines (helmet, goggles, armour, buckles), cloth stays cloth
                half3 R = UNITY_MATRIX_V[0].xyz, U = UNITY_MATRIX_V[1].xyz;
                half gloss = s.smoothness * s.smoothness, power = lerp(16.0, 120.0, gloss) * (1.0 - 0.6 * far01);
                half glint = Highlight(N, SafeNormalize(U * 0.8 - R * 0.75 - V * 0.15), V, power) + Highlight(N, SafeNormalize(U * 0.5 + R * 0.95 - V * 0.15), V, power);
                glint *= lerp(0.03, 1.2, gloss);
                half3 shine = (0.4 * _ShineColor.rgb + 0.6 * saturate(s.albedo * 5.0)) * (rim * _Rim) + _ShineColor.rgb * (glint * _Glint);
                color.rgb += fill * lerp(0.5, 1.0, near01) + shine * light * (near01 * (1.0 - inside));

                if (_Skin > 0.0)
                {
                    half skin = SkinMask(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb);
                    color.rgb += skin * s.albedo * light * half3(0.14, 0.08, 0.06) * (0.45 + 0.55 * nv);
                }

                // fog: how much of him is left at this distance, thinner than for everything else
                half seen = MixFogColor(half3(1.0, 1.0, 1.0), half3(0.0, 0.0, 0.0), d.fogCoord).r;
                seen = pow(max(seen, 0.0001), 1.0 - _ClearAir);
                color.rgb = lerp(unity_FogColor.rgb, color.rgb, seen);
                outColor = half4(color.rgb, 1.0);

            #ifdef _WRITE_RENDERING_LAYERS
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "SoldierInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #include "SoldierInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_instancing
            #include "SoldierInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
