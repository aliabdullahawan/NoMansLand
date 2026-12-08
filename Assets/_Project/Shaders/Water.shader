// Sea / lake water for URP (Forward / Forward+).
//  - Gerstner waves in the vertex shader (set Wave Height 0 for calm lakes)
//  - two scrolling normal maps, depth-based colour, refraction of what is under the surface
//  - reflections: screen-space ray march (buildings, cranes, trees) falling back to the reflection probe / sky
//  - sun glint + lamp / fire glints from additional lights, shore foam, fog
// Needs Depth Texture and Opaque Texture on the URP asset.
Shader "NoMansLand/Water"
{
    Properties
    {
        _ShallowColor ("Shallow Color", Color) = (0.17, 0.45, 0.44, 1)
        _DeepColor ("Deep Color", Color) = (0.02, 0.11, 0.17, 1)
        _Clarity ("Clarity (m)", Float) = 2.5
        [Normal][NoScaleOffset] _NormalMap ("Normal Map", 2D) = "bump" {}
        _NormalStrength ("Normal Strength", Range(0, 2)) = 0.7
        _NormalTiling ("Normal Tile Size (m)", Float) = 9
        _FlowSpeed ("Flow Speed", Float) = 0.035
        _WaveHeight ("Wave Height (m)", Float) = 0.22
        _WaveLength ("Wave Length (m)", Float) = 24
        _WaveSpeed ("Wave Speed", Float) = 1
        _Smoothness ("Smoothness", Range(0, 1)) = 0.95
        _Refraction ("Refraction", Range(0, 0.15)) = 0.035
        _FoamColor ("Foam Color", Color) = (0.86, 0.9, 0.9, 1)
        _FoamDepth ("Foam Depth (m)", Float) = 0.8
        _ReflectionStrength ("Reflection Strength", Range(0, 1)) = 1
        _SSRSteps ("SSR Steps (0 = off)", Range(0, 48)) = 28
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-50" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back
            Blend Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS _ADDITIONAL_LIGHTS_VERTEX
            #pragma multi_compile _ _FORWARD_PLUS _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _DeepColor, _FoamColor;
                float _Clarity, _NormalStrength, _NormalTiling, _FlowSpeed, _WaveHeight, _WaveLength, _WaveSpeed;
                half _Smoothness, _Refraction, _FoamDepth, _ReflectionStrength, _SSRSteps;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float4 screenPos  : TEXCOORD2;
                float  fogCoord   : TEXCOORD3;
            };

            // One Gerstner wave; accumulates the tangent / binormal for the normal.
            float3 Gerstner(float3 p, float2 dir, float height, float wl, inout float3 t, inout float3 b)
            {
                float k = TWO_PI / wl;
                float c = sqrt(9.8 / k);
                float2 d = normalize(dir);
                float f = k * (dot(d, p.xz) - c * _Time.y * _WaveSpeed);
                float steep = height * k;
                float s = sin(f), co = cos(f);
                t += float3(-d.x * d.x * steep * s, d.x * steep * co, -d.x * d.y * steep * s);
                b += float3(-d.x * d.y * steep * s, d.y * steep * co, -d.y * d.y * steep * s);
                return float3(d.x * height * co, height * s, d.y * height * co);
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                float3 t = float3(1, 0, 0), b = float3(0, 0, 1);
                if (_WaveHeight > 0.001)
                {
                    float3 g = Gerstner(p, float2(1, 0.6), _WaveHeight, _WaveLength, t, b);
                    g += Gerstner(p, float2(-0.4, 1), _WaveHeight * 0.55, _WaveLength * 0.61, t, b);
                    g += Gerstner(p, float2(0.8, -0.7), _WaveHeight * 0.3, _WaveLength * 0.37, t, b);
                    p += g;
                }
                o.positionWS = p;
                o.normalWS = normalize(cross(b, t));
                o.positionCS = TransformWorldToHClip(p);
                o.screenPos = ComputeScreenPos(o.positionCS);
                o.fogCoord = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float2 ViewToScreenUV(float3 pVS)
            {
                float4 cs = TransformWViewToHClip(pVS);
                float2 uv = cs.xy / cs.w;
                uv.y *= _ProjectionParams.x;
                return uv * 0.5 + 0.5;
            }

            // Screen-space reflection: march the reflected ray in view space against the depth texture.
            half4 ScreenSpaceReflection(float3 posWS, float3 R)
            {
                int steps = (int)_SSRSteps;
                if (steps < 1) return 0;
                float3 pVS = TransformWorldToView(posWS);
                float3 rVS = normalize(TransformWorldToViewDir(R));
                if (rVS.z > -0.02) return 0; // ray comes back towards the camera: nothing on screen to reflect

                float stepLen = 0.35 + -pVS.z * 0.012;
                float3 p = pVS;
                float2 hitUV = 0;
                bool hit = false;
                [loop] for (int s = 0; s < 48; s++)
                {
                    if (s >= steps) break;
                    float3 prev = p;
                    p += rVS * stepLen;
                    float2 uv = ViewToScreenUV(p);
                    if (uv.x < 0 || uv.x > 1 || uv.y < 0 || uv.y > 1) break;
                    float sceneZ = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                    float diff = -p.z - sceneZ;
                    if (diff > 0 && diff < stepLen * 1.5 + 0.4)
                    {
                        // refine between prev and p
                        float3 a = prev, bb = p;
                        [unroll] for (int r = 0; r < 4; r++)
                        {
                            float3 m = (a + bb) * 0.5;
                            float2 muv = ViewToScreenUV(m);
                            float mz = LinearEyeDepth(SampleSceneDepth(muv), _ZBufferParams);
                            if (-m.z > mz) bb = m; else a = m;
                        }
                        hitUV = ViewToScreenUV(bb);
                        hit = true;
                        break;
                    }
                    stepLen *= 1.16;
                }
                if (!hit) return 0;
                float2 e = smoothstep(0, 0.08, hitUV) * smoothstep(1, 0.92, hitUV);
                return half4(SampleSceneColor(hitUV), e.x * e.y);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 posWS = i.positionWS;
                float3 V = GetWorldSpaceNormalizeViewDir(posWS);
                float dist = distance(posWS, _WorldSpaceCameraPos);

                // ---- normals
                float2 uv1 = posWS.xz / _NormalTiling + _Time.y * _FlowSpeed * float2(1, 0.4);
                float2 uv2 = posWS.xz / (_NormalTiling * 2.3) + _Time.y * _FlowSpeed * float2(-0.55, -0.8);
                half3 n1 = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv1), _NormalStrength);
                half3 n2 = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv2), _NormalStrength);
                half3 nt = normalize(half3(n1.xy + n2.xy, n1.z * n2.z));
                nt.xy *= lerp(1.0, 0.35, saturate(dist / 300.0)); // calmer far away (less shimmer)
                float3 N = normalize(i.normalWS * nt.z + float3(nt.x, 0, nt.y));

                // ---- depth under the surface + refraction
                float2 suv = i.screenPos.xy / i.screenPos.w;
                float surfEye = i.screenPos.w;
                float sceneEye = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                float thick = max(0, sceneEye - surfEye);
                float2 ruv = suv + N.xz * _Refraction * saturate(thick * 0.5);
                float rEye = LinearEyeDepth(SampleSceneDepth(ruv), _ZBufferParams);
                if (rEye < surfEye) { ruv = suv; rEye = sceneEye; }
                float rThick = max(0, rEye - surfEye);
                half3 under = SampleSceneColor(ruv);

                float4 shadowCoord = TransformWorldToShadowCoord(posWS);
                Light ml = GetMainLight(shadowCoord);
                half3 ambient = SampleSH(float3(0, 1, 0));
                half3 bodyLight = ml.color * saturate(ml.direction.y + 0.15) * 0.6 + ambient;

                half murk = 1 - exp(-rThick / max(0.05, _Clarity));
                half3 water = lerp(under * _ShallowColor.rgb * 1.7, _DeepColor.rgb * bodyLight, murk);

                // ---- reflections
                float3 R = reflect(-V, N);
                R.y = abs(R.y);
                half3 env = GlossyEnvironmentReflection(R, 1 - _Smoothness, 1);
                half4 ssr = ScreenSpaceReflection(posWS, R);
                half3 refl = lerp(env, ssr.rgb, ssr.a);
                half fres = 0.02 + 0.98 * pow(1 - saturate(dot(N, V)), 5);
                half3 col = lerp(water, refl, saturate(fres * _ReflectionStrength));

                // ---- sun glint
                float3 H = normalize(ml.direction + V);
                half nh = saturate(dot(N, H));
                col += (pow(nh, 900) * 5 + pow(nh, 90) * 0.12) * ml.color * ml.shadowAttenuation * _Smoothness;

                // ---- lamp / fire glints (Forward and Forward+)
                #if defined(_ADDITIONAL_LIGHTS) || USE_FORWARD_PLUS || USE_CLUSTER_LIGHT_LOOP
                InputData inputData = (InputData)0;
                inputData.positionWS = posWS;
                inputData.normalWS = N;
                inputData.viewDirectionWS = V;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                uint lightCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(lightCount)
                    Light l = GetAdditionalLight(lightIndex, posWS);
                    float3 h = normalize(l.direction + V);
                    half a = l.distanceAttenuation;
                    col += (pow(saturate(dot(N, h)), 260) * 4 + 0.04) * l.color * a;
                LIGHT_LOOP_END
                #endif

                // ---- shore foam
                half foamTex = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv1 * 2.7).r;
                half shore = 1 - saturate(thick / max(0.05, _FoamDepth));
                half foam = smoothstep(0.4, 0.8, shore + (foamTex - 0.5) * 0.9) * shore;
                col = lerp(col, _FoamColor.rgb * bodyLight, foam * 0.85);

                col = MixFog(col, i.fogCoord);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
