Shader "Custom/VFX/WaterBulletStylized"
{
    Properties
    {
        _NoiseTex("Dual Noise Texture (R=Cell, G=Smooth, B=Caustic)", 2D) = "white" {}

        [Header(Stylized Gradient Palette)]
        [HDR] _DeepColor("Deep Water Color", Color) = (0.04, 0.28, 0.85, 1.0)
        [HDR] _MidColor("Mid Aqua Color", Color) = (0.12, 0.78, 1.25, 1.0)
        [HDR] _CoreColor("Bright Core / Foam Color", Color) = (1.35, 1.85, 2.20, 1.0)
        [HDR] _FresnelColor("Fresnel Rim Color", Color) = (0.85, 1.65, 2.35, 1.0)

        [Header(Fresnel and Opacity)]
        _FresnelPower("Fresnel Power", Range(0.5, 8.0)) = 2.4
        _FresnelIntensity("Fresnel Intensity", Range(0.0, 3.0)) = 1.15
        _Opacity("Overall Opacity", Range(0.0, 1.5)) = 0.95
        _VertexColorInfluence("Weapon Tier Color Influence", Range(0.0, 1.0)) = 0.45

        [Header(Dual Panning Flow)]
        _NoiseScaleA("Noise Scale A", Vector) = (1.4, 2.0, 0, 0)
        _ScrollSpeedA("Scroll Speed A (XY)", Vector) = (0.25, -2.4, 0, 0)
        _NoiseScaleB("Noise Scale B", Vector) = (2.6, 3.4, 0, 0)
        _ScrollSpeedB("Scroll Speed B (XY)", Vector) = (-0.42, -3.6, 0, 0)
        _CausticBoost("Caustic Streak Boost", Range(0.0, 2.0)) = 0.65

        [Header(Erosion and Silhouette)]
        [KeywordEnum(MeshBullet, RibbonTrail)] _MaskMode("UV Mask Mode (0=Mesh, 1=Trail)", Float) = 0
        _Cutoff("Water Erosion Cutoff", Range(0.0, 0.95)) = 0.28
        _Softness("Water Edge Softness", Range(0.01, 0.40)) = 0.08
        _NoseBoost("Nose / Head Density Boost", Range(0.0, 1.5)) = 0.55
        _TailFadePower("Tail Erosion Power", Range(0.3, 4.0)) = 1.35

        [Header(Vertex Ripple)]
        _VertexWaveAmp("Vertex Wave Amplitude", Range(0.0, 0.25)) = 0.035
        _WaveFreq("Vertex Wave Frequency", Range(1.0, 24.0)) = 10.0
        _WaveSpeed("Vertex Wave Speed", Range(0.0, 30.0)) = 14.0

        [Header(Render State)]
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull Mode", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _NoiseTex_ST;
                half4 _DeepColor;
                half4 _MidColor;
                half4 _CoreColor;
                half4 _FresnelColor;
                float _FresnelPower;
                float _FresnelIntensity;
                float _Opacity;
                float _VertexColorInfluence;
                float4 _NoiseScaleA;
                float4 _ScrollSpeedA;
                float4 _NoiseScaleB;
                float4 _ScrollSpeedB;
                float _CausticBoost;
                float _MaskMode;
                float _Cutoff;
                float _Softness;
                float _NoseBoost;
                float _TailFadePower;
                float _VertexWaveAmp;
                float _WaveFreq;
                float _WaveSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                half4 color       : COLOR;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color       : COLOR;
                float2 uv         : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 viewDirWS  : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 posOS = input.positionOS.xyz;

                // Subtle organic fluid ripple along body/tail, keeping tip crisp
                float rippleWeight = (_MaskMode < 0.5)
                    ? smoothstep(0.08, 0.75, input.uv.y)
                    : smoothstep(0.05, 0.50, input.uv.x);
                float wavePhase = (_MaskMode < 0.5 ? input.uv.y : input.uv.x) * _WaveFreq
                                - _Time.y * _WaveSpeed
                                + (_MaskMode < 0.5 ? input.uv.x : input.uv.y) * 6.2831853;
                float waveOffset = sin(wavePhase) * _VertexWaveAmp * rippleWeight;
                posOS += normalize(input.normalOS + float3(0, 0.0001, 0)) * waveOffset;

                VertexPositionInputs posInputs = GetVertexPositionInputs(posOS);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);

                output.positionCS = posInputs.positionCS;
                output.color = input.color;
                output.uv = input.uv;
                output.normalWS = normInputs.normalWS;
                output.viewDirWS = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;

                // Dual-panning Voronoi/cell + smooth Perlin turbulence
                float2 uvA = uv * _NoiseScaleA.xy + _Time.y * _ScrollSpeedA.xy;
                float2 uvB = uv * _NoiseScaleB.xy + _Time.y * _ScrollSpeedB.xy;

                half3 sampleA = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uvA).rgb;
                half3 sampleB = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uvB).rgb;

                float cellFlow = saturate(sampleA.r * 0.62 + sampleB.r * 0.38);
                float smoothFlow = saturate(sampleA.g * 0.55 + sampleB.g * 0.45);
                float caustic = pow(saturate(sampleA.b * sampleB.b * 2.6), 1.35) * _CausticBoost;

                float combinedNoise = saturate(lerp(cellFlow * smoothFlow * 1.75, (cellFlow + smoothFlow) * 0.52, 0.32));

                // Silhouette & directional erosion mask
                float shapeMask = 1.0;
                float headHighlight = 0.0;
                if (_MaskMode < 0.5)
                {
                    // Mode 0: 3D Teardrop / Spiral Shell (uv.y = 0 at leading nose, 1 at trailing tail)
                    float alongBody = saturate(1.0 - uv.y);
                    shapeMask = pow(alongBody, _TailFadePower);
                    headHighlight = smoothstep(0.28, 0.0, uv.y) * _NoseBoost;
                }
                else
                {
                    // Mode 1: TrailRenderer Ribbon (uv.x = 0 at newest head -> 1 at oldest tail, uv.y = 0..1 across width)
                    float widthDist = abs(uv.y * 2.0 - 1.0);
                    float widthMask = smoothstep(1.0, 0.15, widthDist);
                    float alongTrail = saturate(1.0 - uv.x);
                    float headFade = smoothstep(0.0, 0.12, uv.x);
                    float tailMask = pow(alongTrail, _TailFadePower) * headFade;
                    shapeMask = widthMask * tailMask;
                    headHighlight = smoothstep(0.35, 0.08, uv.x) * headFade * widthMask * _NoseBoost;
                }

                // Organic water erosion: retains head density, breaks into cellular wisps toward tail
                float waterDensity = saturate(combinedNoise * (0.35 + 0.90 * shapeMask) + headHighlight - (1.0 - shapeMask) * 0.58);
                float alphaMask = smoothstep(_Cutoff - _Softness, _Cutoff + _Softness, waterDensity);

                // Fresnel rim for glossy stylized water edges
                float3 N = normalize(input.normalWS);
                float3 V = normalize(input.viewDirWS);
                float ndotv = saturate(abs(dot(N, V)));
                float fresnel = pow(saturate(1.0 - ndotv), _FresnelPower) * _FresnelIntensity;

                // 3-tone gradient remap: Rich Deep Ocean Blue -> Electric Aqua -> Crisp White Caustics/Fresnel
                float gradT = saturate(combinedNoise * 0.52 + caustic * 0.55 + headHighlight * 0.35);
                half3 waterRGB = (gradT < 0.55)
                    ? lerp(_DeepColor.rgb, _MidColor.rgb, gradT / 0.55)
                    : lerp(_MidColor.rgb, _CoreColor.rgb, (gradT - 0.55) / 0.45);

                waterRGB += _FresnelColor.rgb * fresnel * (0.45 + 0.55 * shapeMask);

                // Preserve stylized water palette while reflecting weapon tier tint
                half3 tierTint = lerp(half3(1.0, 1.0, 1.0), input.color.rgb, _VertexColorInfluence);
                waterRGB *= tierTint;

                half finalAlpha = saturate(alphaMask * _Opacity * input.color.a * (0.72 + 0.28 * fresnel + 0.20 * headHighlight));
                return half4(waterRGB, finalAlpha);
            }
            ENDHLSL
        }
    }
}
