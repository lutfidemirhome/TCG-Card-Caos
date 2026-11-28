Shader "TCG/Wardrobe Floor"
{
    Properties
    {
        [HideInInspector] _LeftSole ("Left sole in world XZ", Vector) = (0,0,0,0)
        [HideInInspector] _RightSole ("Right sole in world XZ", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Background" "RenderType"="Opaque" }
        Pass
        {
            // Draw behind the shoes, including soles that extend slightly below the rig origin.
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _LeftSole;
                float4 _RightSole;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 floorXZ : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(positionOS);
                output.positionCS = TransformWorldToHClip(world);
                output.floorXZ = world.xz;
                return output;
            }

            half ShoeContact(float2 floorXZ, float4 sole)
            {
                float2 axis = sole.zw - sole.xy;
                float along = saturate(dot(floorXZ - sole.xy, axis) / max(dot(axis, axis), 0.0001));
                float2 delta = floorXZ - (sole.xy + along * axis);
                return 1.0h - smoothstep(0.025, 0.155, length(delta));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 center = (_LeftSole.xy + _LeftSole.zw + _RightSole.xy + _RightSole.zw) * 0.25;
                float radius = length(input.floorXZ - center);
                half3 floorColor = lerp(half3(0.123, 0.160, 0.445), half3(0.250, 0.305, 0.680),
                    smoothstep(0.0, 7.0, radius));
                half broad = 1.0h - smoothstep(0.0, 0.64, radius);
                half contact = max(ShoeContact(input.floorXZ, _LeftSole), ShoeContact(input.floorXZ, _RightSole));
                return half4(floorColor * (1.0h - 0.34h * broad - 0.30h * contact), 1.0h);
            }
            ENDHLSL
        }
    }
}
