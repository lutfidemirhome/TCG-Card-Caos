Shader "TCG/UI/Album Portrait"
{
    Properties
    {
        [PerRendererData] _MainTex ("Portrait", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 tint : COLOR;
            };

            sampler2D _MainTex;

            Varyings vert(appdata_full input)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(input.vertex);
                o.uv = input.texcoord.xy;
                o.tint = input.color;
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 color = tex2D(_MainTex, input.uv);
                half low = min(color.r, min(color.g, color.b));
                half high = max(color.r, max(color.g, color.b));
                half luma = dot(color.rgb, half3(0.2126, 0.7152, 0.0722));
                // Give muted colors more chroma while preserving the saturated navy backdrop.
                half boost = 0.24h * smoothstep(0.03h, 0.20h, low / max(high, 0.0001h));
                // Keep each channel in gamut without clipping highlights or shifting luminance.
                boost = min(boost, low / max(luma - low, 0.0001h));
                boost = min(boost, (1.0h - high) / max(high - luma, 0.0001h));
                color.rgb += (color.rgb - luma) * boost;
                return color * input.tint;
            }
            ENDCG
        }
    }
}
