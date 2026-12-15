Shader "SawtakBeidak/Universe/Holo Sphere"
{
    Properties
    {
        _RimColorA ("Rim colour (top)", Color) = (0.62, 0.36, 1, 1)
        _RimColorB ("Rim colour (bottom)", Color) = (0.25, 0.9, 1, 1)
        _GridColor ("Grid colour", Color) = (0.45, 0.55, 1, 1)
        _FillColor ("Inner fill", Color) = (0.12, 0.08, 0.3, 1)
        _RimPower ("Rim sharpness", Range(0.5, 8)) = 2.6
        _RimIntensity ("Rim intensity", Range(0, 4)) = 1.4
        _GridIntensity ("Grid intensity", Range(0, 2)) = 0.35
        _GridLongitudes ("Longitude lines", Float) = 24
        _GridLatitudes ("Latitude lines", Float) = 12
        _GridWidth ("Grid line width", Range(0.2, 3)) = 1.0
        _ScanIntensity ("Scan band intensity", Range(0, 1)) = 0.12
        _ScanSpeed ("Scan band speed", Float) = 0.08
        _FillIntensity ("Fill intensity", Range(0, 1)) = 0.08
        _BackFace ("Far side brightness", Range(0, 1)) = 0.35
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Holo"
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _RimColorA;
                half4 _RimColorB;
                half4 _GridColor;
                half4 _FillColor;
                half _RimPower;
                half _RimIntensity;
                half _GridIntensity;
                float _GridLongitudes;
                float _GridLatitudes;
                half _GridWidth;
                half _ScanIntensity;
                float _ScanSpeed;
                half _FillIntensity;
                half _BackFace;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 viewDirWS : TEXCOORD2;
                float heightOS : TEXCOORD3;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.viewDirWS = GetWorldSpaceViewDir(positionWS);
                output.uv = input.uv;
                output.heightOS = input.positionOS.y * 2.0;
                return output;
            }

            half GridLine(float coordinate, float count, half width)
            {
                float v = coordinate * count;
                float d = abs(frac(v - 0.5) - 0.5);
                float w = fwidth(v) * width;
                return 1.0 - smoothstep(0.0, max(w, 1e-4), d);
            }

            half4 frag(Varyings input, FRONT_FACE_TYPE frontFace : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float3 v = normalize(input.viewDirWS);
                half facing = saturate(abs(dot(n, v)));
                half rim = pow(1.0 - facing, _RimPower);

                float t = _Time.y;
                half blend = saturate(input.heightOS * 0.5 + 0.5 + 0.15 * sin(t * 0.4));
                half3 rimColor = lerp(_RimColorB.rgb, _RimColorA.rgb, blend);

                half grid = max(GridLine(input.uv.x, _GridLongitudes, _GridWidth), GridLine(input.uv.y, _GridLatitudes, _GridWidth));
                grid *= saturate(1.0 - abs(input.heightOS) * 0.9);

                half scan = pow(saturate(1.0 - abs(frac(input.uv.y - t * _ScanSpeed) - 0.5) * 2.0), 24.0);

                half3 color = rimColor * rim * _RimIntensity
                            + _GridColor.rgb * grid * _GridIntensity
                            + rimColor * scan * _ScanIntensity
                            + _FillColor.rgb * _FillIntensity;
                color *= IS_FRONT_VFACE(frontFace, 1.0, _BackFace);
                return half4(color, 0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
