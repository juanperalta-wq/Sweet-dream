Shader "Hidden/SweetDream/VolumetricDust"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" }
        Pass
        {
            Name "Dust Scattering"
            Cull Off
            ZTest Always
            ZWrite Off
            Blend One OneMinusSrcAlpha
            ColorMask RGB

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _DustApex;
                float4 _DustAxis;
                float4 _DustColor;
                float4 _DustDensity;
                float4 _DustNoise;
                float4 _DustRect;
                float4 _RoomLight;
                float _DustInnerCos;
                float _DustShadowIndex;
            CBUFFER_END

            struct Attributes
            {
                uint vertexID : SV_VertexID;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                uint vertices[6] = { 0, 1, 2, 2, 1, 3 };
                uint corner = vertices[input.vertexID];
                float2 uv = lerp(_DustRect.xy, _DustRect.zw, float2(corner & 1u, corner >> 1u));
                float2 clip = uv * 2.0 - 1.0;
                clip.y *= _ProjectionParams.x;
                output.positionCS = float4(clip, 0.5, 1.0);
                return output;
            }

            float DustHash(float3 cell)
            {
                cell = frac(cell * 0.1031);
                cell += dot(cell, cell.yzx + 33.33);
                return frac((cell.x + cell.y) * cell.z);
            }

            float DustNoise3D(float3 sampleWS)
            {
                float3 cell = floor(sampleWS);
                float3 blend = frac(sampleWS);
                blend = blend * blend * (3.0 - 2.0 * blend);

                float4 a = float4(DustHash(cell), DustHash(cell + float3(1, 0, 0)),
                    DustHash(cell + float3(0, 1, 0)), DustHash(cell + float3(1, 1, 0)));
                float4 b = float4(DustHash(cell + float3(0, 0, 1)), DustHash(cell + float3(1, 0, 1)),
                    DustHash(cell + float3(0, 1, 1)), DustHash(cell + 1.0));
                return lerp(lerp(lerp(a.x, a.y, blend.x), lerp(a.z, a.w, blend.x), blend.y),
                    lerp(lerp(b.x, b.y, blend.x), lerp(b.z, b.w, blend.x), blend.y), blend.z);
            }

            // Clip to a sphere (the real light range), the forward half-space and the cone.
            bool ClipBeam(float3 relativeOrigin, float3 ray, inout float nearT, inout float farT)
            {
                float range = _DustApex.w;
                float sphereB = dot(relativeOrigin, ray);
                float sphereDisc = sphereB * sphereB - dot(relativeOrigin, relativeOrigin) + range * range;
                if (sphereDisc <= 0.0)
                    return false;
                float sphereRoot = sqrt(sphereDisc);
                nearT = max(nearT, -sphereB - sphereRoot);
                farT = min(farT, -sphereB + sphereRoot);
                if (_DustAxis.w < 0)
                    return farT > nearT;

                float z = dot(relativeOrigin, _DustAxis.xyz);
                float dz = dot(ray, _DustAxis.xyz);
                if (dz > 0.00001)
                    nearT = max(nearT, -z / dz);
                else if (dz < -0.00001)
                    farT = min(farT, -z / dz);
                else if (z < 0.0)
                    return false;

                float cosine2 = _DustAxis.w * _DustAxis.w;
                float a = dz * dz - cosine2;
                float b = z * dz - cosine2 * sphereB;
                float c = z * z - cosine2 * dot(relativeOrigin, relativeOrigin);
                if (abs(a) < 0.000001)
                {
                    if (b > 0.000001)
                        nearT = max(nearT, -c / (2.0 * b));
                    else if (b < -0.000001)
                        farT = min(farT, -c / (2.0 * b));
                    else if (c < 0.0)
                        return false;
                }
                else
                {
                    float disc = b * b - a * c;
                    if (disc <= 0.0)
                        return a > 0.0 && farT > nearT;
                    float root = sqrt(disc);
                    float r0 = (-b - root) / a;
                    float r1 = (-b + root) / a;
                    float first = min(r0, r1);
                    float last = max(r0, r1);
                    if (a < 0.0)
                    {
                        nearT = max(nearT, first);
                        farT = min(farT, last);
                    }
                    else if (nearT < min(farT, first))
                        farT = min(farT, first);
                    else
                        nearT = max(nearT, last);
                }
                return farT > nearT;
            }

            float SpotVisibility(float3 sampleWS)
            {
                float visibility = 1.0;
                #if defined(ADDITIONAL_LIGHT_CALCULATE_SHADOWS)
                int lightIndex = (int)_DustShadowIndex;
                if (lightIndex >= 0)
                {
                    half4 shadow = GetAdditionalLightShadowParams(lightIndex);
                    int slice = (int)shadow.w;
                    if (slice >= 0 && shadow.x > 0.0)
                    {
                        if (shadow.z > 0)
                            slice += CubeMapFaceID(sampleWS - _DustApex.xyz);
                        #if USE_STRUCTURED_BUFFER_FOR_LIGHT_DATA
                            float4 coord = mul(_AdditionalLightsWorldToShadow_SSBO[slice], float4(sampleWS, 1));
                        #else
                            float4 coord = mul(_AdditionalLightsWorldToShadow[slice], float4(sampleWS, 1));
                        #endif
                        if (coord.w > 0.0)
                        {
                            coord.xyz /= coord.w;
                            if (!BEYOND_SHADOW_FAR(coord))
                            {
                                float shadowSample = SAMPLE_TEXTURE2D_SHADOW(_AdditionalLightsShadowmapTexture,
                                    sampler_LinearClampCompare, coord.xyz);
                                float strength = shadow.x * (1.0 - GetAdditionalLightShadowFade(sampleWS));
                                visibility = lerp(1.0, shadowSample, strength);
                            }
                        }
                    }
                }
                #endif
                return visibility;
            }

            // Integrate diffuse room light over a feathered sphere, even outside the cone.
            // Two quadrature samples are enough for the low-frequency ambient haze.
            float4 RoomHaze(float3 origin, float3 ray, float opaqueT)
            {
                if (_RoomLight.w <= 0)
                    return 0;
                float radius = 0.7 * _DustApex.w;
                float3 center = _DustApex.xyz + _DustAxis.xyz * (_DustApex.w * 0.5);
                float3 delta = origin - center;
                float closest = -dot(delta, ray);
                float3 radial = delta + ray * closest;
                float chord = sqrt(max(0, radius * radius - dot(radial, radial)));
                float start = max(0, closest - chord);
                float end = min(opaqueT, closest + chord);
                if (end <= start)
                    return 0;
                float density = 0;
                [unroll]
                for (int i = 0; i < 2; i++)
                {
                    float3 p = origin + ray * lerp(start, end, i == 0 ? 0.211325 : 0.788675);
                    float3 local = (p - center) / radius;
                    float fade = saturate(1.0 - dot(local, local));
                    float3 drift = float3(0.41, 0.22, -0.29) * (_DustNoise.y * _DustNoise.w);
                    density += fade * fade * lerp(0.55, 1.45, DustNoise3D(p * _DustNoise.x * 0.5 - drift));
                }
                float opacity = _RoomLight.w * (1.0 - exp(-0.5 * density * (end - start) * _DustDensity.x * _DustDensity.y));
                return float4(_RoomLight.rgb * (0.14 * opacity), opacity);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);
                float rawDepth = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    float3 rayStart = ComputeWorldSpacePosition(uv, 1.0, UNITY_MATRIX_I_VP);
                    float opaqueDepth = rawDepth;
                    bool hasOpaque = rawDepth > 0.000001;
                #else
                    float3 rayStart = ComputeWorldSpacePosition(uv, UNITY_NEAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
                    float opaqueDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
                    bool hasOpaque = rawDepth < 0.999999;
                #endif
                float3 rayPoint = ComputeWorldSpacePosition(uv, 0.5, UNITY_MATRIX_I_VP);
                float3 ray = normalize(rayPoint - rayStart);
                float nearT = 0;
                float farT = _ProjectionParams.z / max(0.1, abs(mul((float3x3)UNITY_MATRIX_V, ray).z));
                if (hasOpaque)
                {
                    float3 surface = ComputeWorldSpacePosition(uv, opaqueDepth, UNITY_MATRIX_I_VP);
                    farT = min(farT, dot(surface - rayStart, ray));
                }

                float3 relative = rayStart - _DustApex.xyz;
                float4 room = RoomHaze(rayStart, ray, farT);
                if (_DustColor.w <= 0 || !ClipBeam(relative, ray, nearT, farT))
                    return room;

                float lengthInBeam = farT - nearT;
                int steps = clamp((int)ceil(_DustNoise.z * min(1.0, lengthInBeam / (_DustApex.w * 0.65))), 4, (int)_DustNoise.z);
                float stepLength = lengthInBeam / steps;
                float jitter = frac(52.9829189 * frac(dot(floor(input.positionCS.xy), float2(0.06711056, 0.00583715))));
                float transmittance = 1;
                float lightAccumulation = 0;
                float g = _DustDensity.z;
                float3 drift = float3(0.41, 0.22, -0.29) * (_DustNoise.y * _DustNoise.w);
                [loop]
                for (int i = 0; i < steps && transmittance > 0.04; i++)
                {
                    float3 sampleWS = rayStart + ray * (nearT + (i + lerp(0.12, 0.88, jitter)) * stepLength);
                    float3 fromLamp = sampleWS - _DustApex.xyz;
                    float distanceToLamp = length(fromLamp);
                    fromLamp /= max(distanceToLamp, 0.001);
                    float normalizedDistance = distanceToLamp / _DustApex.w;
                    float cone = _DustAxis.w < 0 ? 1.0 : smoothstep(_DustAxis.w, _DustInnerCos, dot(fromLamp, _DustAxis.xyz));
                    float edges = cone * (1.0 - smoothstep(0.70, 1.0, normalizedDistance))
                        * smoothstep(0.004, 0.037, normalizedDistance);
                    if (edges < 0.001)
                        continue;

                    float3 volumeUV = sampleWS * _DustNoise.x - drift;
                    float low = DustNoise3D(volumeUV);
                    float detail = DustNoise3D(volumeUV * 2.35 + float3(9, 13, 27) - drift);
                    float clouds = smoothstep(0.24, 0.76, low * 0.76 + detail * 0.24);
                    float sigma = _DustDensity.x * (0.17 + 1.15 * clouds) * edges;
                    float sampleAlpha = 1.0 - exp2(-sigma * stepLength * 1.442695);
                    float angular = dot(fromLamp, -ray);
                    float phase = (1.0 - g * g) * pow(max(1.0 + g * g - 2.0 * g * angular, 0.08), -1.5);
                    float falloff = rcp(1.0 + _DustDensity.w * normalizedDistance * normalizedDistance * 4.0);
                    float visibility = SpotVisibility(sampleWS);
                    lightAccumulation += transmittance * sampleAlpha * phase * falloff * visibility;
                    transmittance *= 1.0 - sampleAlpha;
                }

                float powered = _DustColor.w / (1.0 + 0.35 * _DustColor.w);
                float3 tint = lerp(float3(0.69, 0.70, 0.72), _DustColor.rgb, 0.62);
                float3 illumination = tint * (lightAccumulation * powered * _DustDensity.y);
                float alpha = (1.0 - transmittance) * 0.20 * saturate(powered);
                return float4(illumination, alpha) + (1.0 - alpha) * room;
            }
            ENDHLSL
        }
    }
}
