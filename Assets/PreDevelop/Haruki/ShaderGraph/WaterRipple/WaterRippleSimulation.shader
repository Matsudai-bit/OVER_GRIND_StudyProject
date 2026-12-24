Shader "Hidden/WaterRippleSimulation"
{
    Properties
    {
        _MainTex ("Wave State (RG: Curr, Prev)", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            Name "WaterRippleStep"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            float4 _MainTex_TexelSize; // x: 1/w, y: 1/h, z: w, w: h
            float2 _UvShift;           // deltaCenterXZ / areaSize (exact integer texel shift)
            float _WaveSpeedSq;        // CFL-safe wave propagation factor (0 .. 0.48)
            float _Damping;            // Energy retention per step (e.g. 0.96 .. 0.995)
            float _BorderWidth;        // Absorbing boundary margin in UV (e.g. 0.08)

            int _StampCount;
            float4 _StampSegments[32]; // xy: startUV, zw: endUV
            float4 _StampParams[32];   // x: radiusUV, y: strength, z: mode (0=gaussian, 1=ring), w: ringThicknessRatio

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            float2 SampleStateSafe(float2 uv)
            {
                float2 texel = _MainTex_TexelSize.xy;
                if (uv.x < texel.x || uv.x > 1.0 - texel.x || uv.y < texel.y || uv.y > 1.0 - texel.y)
                {
                    return float2(0.0, 0.0);
                }
                return SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, 0).rg;
            }

            float DistanceToSegment(float2 p, float2 a, float2 b)
            {
                float2 ab = b - a;
                float lenSq = dot(ab, ab);
                float t = (lenSq > 1e-8) ? saturate(dot(p - a, ab) / lenSq) : 0.0;
                float2 closest = a + ab * t;
                return length(p - closest);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float2 shiftedUV = uv + _UvShift;
                float2 texel = _MainTex_TexelSize.xy;

                float2 centerState = SampleStateSafe(shiftedUV);
                float hC = centerState.r;
                float hPrev = centerState.g;

                float hL = SampleStateSafe(shiftedUV + float2(-texel.x, 0.0)).r;
                float hR = SampleStateSafe(shiftedUV + float2( texel.x, 0.0)).r;
                float hD = SampleStateSafe(shiftedUV + float2(0.0, -texel.y)).r;
                float hU = SampleStateSafe(shiftedUV + float2(0.0,  texel.y)).r;

                // 2D Verlet wave equation: h_next = (2*h_curr - h_prev + c^2 * laplacian) * damping
                float laplacian = (hL + hR + hD + hU) - 4.0 * hC;
                float nextH = (2.0 * hC - hPrev + _WaveSpeedSq * laplacian) * _Damping;

                // Sponge absorbing boundary so waves dissolve gently without reflecting off the moving box
                float edgeDist = min(min(uv.x, 1.0 - uv.x), min(uv.y, 1.0 - uv.y));
                float borderFade = smoothstep(0.0, max(_BorderWidth, 0.01), edgeDist);
                float borderDamp = lerp(0.75, 1.0, borderFade);
                nextH *= borderDamp;

                // Inject player skate strokes & external object/explosion impulses
                [loop]
                for (int i = 0; i < _StampCount; i++)
                {
                    float4 seg = _StampSegments[i];
                    float4 prm = _StampParams[i];
                    float radius = max(prm.x, 1e-5);
                    float strength = prm.y;
                    float mode = prm.z;

                    float dist = DistanceToSegment(uv, seg.xy, seg.zw);

                    if (mode < 0.5)
                    {
                        // Gaussian depression / wake stroke
                        float normD = dist / radius;
                        if (normD < 2.2)
                        {
                            float falloff = exp(-normD * normD * 2.5);
                            nextH += falloff * strength;
                        }
                    }
                    else
                    {
                        // Ring shockwave (e.g., explosions / heavy impacts)
                        float ringThickness = max(radius * max(prm.w, 0.15), 1e-5);
                        float ringDist = abs(dist - radius) / ringThickness;
                        if (ringDist < 2.5)
                        {
                            float falloff = exp(-ringDist * ringDist * 2.0);
                            nextH += falloff * strength;
                        }
                    }
                }

                // Kill tiny residual floating-point noise & clamp for stability
                if (abs(nextH) < 1e-5)
                {
                    nextH = 0.0;
                }
                nextH = clamp(nextH, -2.0, 2.0);

                return float4(nextH, hC, 0.0, 1.0);
            }
            ENDHLSL
        }
    }
}
