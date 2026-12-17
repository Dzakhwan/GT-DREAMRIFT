Shader "Custom/VFX/DirectionalSlashWipe"
{
    Properties
    {
        [MainTexture] _BaseMap("Crescent Map (R=Body, G=Streaks, B=Rim, A=Alpha)", 2D) = "white" {}
        [HDR] [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)

        [Header(Crescent Multi Tone Palette)]
        [HDR] _HeadColor("Head Glow Color (White Pink)", Color) = (2.20, 1.55, 2.35, 1.0)
        [HDR] _MidColor("Mid Body Color (Magenta Violet)", Color) = (1.30, 0.32, 1.75, 1.0)
        [HDR] _BlueColor("Inner Trail Color (Royal Blue)", Color) = (0.12, 0.36, 1.25, 1.0)
        [HDR] _TailColor("Tail Wisp Color (Teal Cyan)", Color) = (0.06, 0.68, 0.82, 1.0)
        [HDR] _OuterRimColor("Outer Rim Color", Color) = (1.75, 1.35, 2.25, 1.0)
        _OuterRimIntensity("Outer Rim Intensity", Range(0.0, 3.0)) = 1.15
        _StreakContrast("Internal Streak Contrast", Range(0.0, 2.0)) = 0.85

        [Header(Directional Sweep)]
        _SweepDirection("Sweep Direction (1 = CW, -1 = CCW)", Float) = 1.0
        _ArcCenter("Arc Center UV", Vector) = (0.50, 0.50, 0, 0)
        _StartAngleDeg("Start Angle (Deg)", Range(-180, 180)) = 145.0
        _SweepSpanDeg("Total Sweep Span (Deg)", Range(60, 340)) = 270.0

        [Header(Progressive Timing)]
        _RevealDuration("Head Reveal Duration (0..1 Lifetime)", Range(0.05, 0.95)) = 0.42
        _TailStart("Tail Dissolve Start (0..1 Lifetime)", Range(0.0, 0.95)) = 0.22
        _HeadSoftness("Head Edge Softness", Range(0.01, 0.35)) = 0.08
        _TailSoftness("Tail Edge Softness", Range(0.02, 0.45)) = 0.16

        [Header(Leading Blade Glow)]
        [HDR] _LeadingGlowColor("Leading Edge Glow Color", Color) = (2.4, 1.85, 2.5, 1.0)
        _LeadingGlowIntensity("Leading Edge Glow Intensity", Range(0.0, 4.0)) = 1.35
        _LeadingGlowWidth("Leading Edge Glow Width", Range(0.01, 0.4)) = 0.16

        [Header(Debug)]
        _ManualProgress("Manual Progress (-1 = Use Particle Age)", Range(-1.0, 1.0)) = -1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
        }

        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _HeadColor;
                half4 _MidColor;
                half4 _BlueColor;
                half4 _TailColor;
                half4 _OuterRimColor;
                half _OuterRimIntensity;
                half _StreakContrast;
                float _SweepDirection;
                float4 _ArcCenter;
                float _StartAngleDeg;
                float _SweepSpanDeg;
                float _RevealDuration;
                float _TailStart;
                float _HeadSoftness;
                float _TailSoftness;
                half4 _LeadingGlowColor;
                half _LeadingGlowIntensity;
                float _LeadingGlowWidth;
                float _ManualProgress;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color       : COLOR;
                // Custom Vertex Streams on ParticleSystemRenderer:
                // TEXCOORD0.xy = UV, TEXCOORD0.z = AgePercent (0..1)
                float4 uvAndAge   : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color       : COLOR;
                float2 uv         : TEXCOORD0;
                float age         : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = TRANSFORM_TEX(input.uvAndAge.xy, _BaseMap);
                output.age = input.uvAndAge.z;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                // Flip U horizontally when sweeping opposite direction so crescent orientation matches swing
                float2 sampleUV = input.uv;
                if (_SweepDirection < 0.0)
                    sampleUV.x = 1.0 - sampleUV.x;

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, sampleUV);

                float2 d = sampleUV - _ArcCenter.xy;
                float radius = length(d);
                float radialClean = smoothstep(0.05, 0.14, radius);

                // Angle around center: 0 deg = +Y (front), +90 deg = +X (right), -90 deg = -X (left)
                float angleDeg = degrees(atan2(d.x, d.y));

                // Map angular sweep to arcT in [0..1] where 0 = tail origin and 1 = leading blade tip
                // Note: tex crescent is authored from tail (0) -> leading tip (1) sweeping around +270 deg
                float deltaAngle = _StartAngleDeg - angleDeg;
                deltaAngle = deltaAngle - 360.0 * floor(deltaAngle / 360.0); // wrap into [0..360)
                float arcT = saturate(deltaAngle / max(30.0, _SweepSpanDeg));

                float age = (_ManualProgress >= 0.0) ? saturate(_ManualProgress) : saturate(input.age);

                // 1. Progressive Head Reveal (0 -> 1 along arcT)
                float revealNorm = saturate(age / max(0.01, _RevealDuration));
                float revealEased = 1.0 - pow(saturate(1.0 - revealNorm), 1.65);
                float headPos = lerp(-_HeadSoftness, 1.0 + _HeadSoftness, revealEased);
                float headMask = smoothstep(headPos + _HeadSoftness, headPos - _HeadSoftness, arcT);

                // 2. Progressive Tail Dissolve (0 -> 1 along arcT)
                float tailNorm = saturate((age - _TailStart) / max(0.01, 1.0 - _TailStart));
                float tailEased = pow(tailNorm, 1.35);
                float tailPos = lerp(-_TailSoftness, 1.0 + _TailSoftness, tailEased);
                float tailMask = smoothstep(tailPos - _TailSoftness, tailPos + _TailSoftness, arcT);

                float wipeMask = headMask * tailMask * radialClean;

                // 3. Multi-tone Crescent Gradient (0 at leading head -> 1 at trailing teal tail)
                float behindHead = saturate((headPos - arcT) / max(0.25, headPos + 0.05));
                float streak = tex.g;
                float gradCoord = saturate(behindHead * 0.92 + (1.0 - streak) * (0.14 * _StreakContrast));

                half3 slashCol;
                if (gradCoord < 0.24)
                    slashCol = lerp(_HeadColor.rgb, _MidColor.rgb, gradCoord / 0.24);
                else if (gradCoord < 0.62)
                    slashCol = lerp(_MidColor.rgb, _BlueColor.rgb, (gradCoord - 0.24) / 0.38);
                else
                    slashCol = lerp(_BlueColor.rgb, _TailColor.rgb, (gradCoord - 0.62) / 0.38);

                // Internal bright energy streaks & crisp outer rim
                slashCol += _MidColor.rgb * (streak * _StreakContrast * 0.45 * (1.0 - behindHead * 0.65));
                slashCol += _OuterRimColor.rgb * (tex.b * _OuterRimIntensity);

                // Leading Blade Tip HDR Bloom highlight
                float distFromHead = headPos - arcT;
                float leadingBand = smoothstep(_LeadingGlowWidth, 0.0, distFromHead)
                                  * smoothstep(-0.02, 0.02, distFromHead)
                                  * (1.0 - revealNorm * 0.35);
                slashCol += _LeadingGlowColor.rgb * (leadingBand * _LeadingGlowIntensity);

                slashCol *= _BaseColor.rgb * input.color.rgb;
                half finalAlpha = saturate(tex.a * wipeMask * _BaseColor.a * input.color.a);

                return half4(slashCol, finalAlpha);
            }
            ENDHLSL
        }
    }
}
