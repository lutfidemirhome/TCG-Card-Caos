Shader "TCG/Wardrobe Floor"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Background" "RenderType"="Opaque" }
        Pass
        {
            // Draw behind the shoes, including soles that extend slightly below the rig origin.
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 offset : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS);
                output.offset = positionOS.xy;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float r2 = dot(input.offset, input.offset);
                // Distribute the soft edge over subpixels of the supersampled portrait.
                // A uniform alpha rounds to visible rings on the dark 8-bit backdrop.
                float density = 0.78 * exp2(-46.0 * r2);
                float dither = frac(52.9829189 * frac(dot(floor(input.positionCS.xy), float2(0.06711056, 0.00583715))));
                return half4(0, 0, 0, density > dither ? 0.36h : 0.0h);
            }
            ENDHLSL
        }
    }
}
