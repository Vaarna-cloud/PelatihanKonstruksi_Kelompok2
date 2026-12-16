
Shader "UI/ScreenBlur"
{
    Properties
    {
        _BlurSize ("Maximum Blur", Range(0, 10)) = 5
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "RenderType"="Transparent"
            "IgnoreProjector"="True"
        }

        Cull Off
        ZWrite Off
        ZTest Always
        Blend Off

        GrabPass
        {
            "_BackgroundTexture"
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _BackgroundTexture;
            float4 _BackgroundTexture_TexelSize;
            float _BlurSize;

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float4 grabPos : TEXCOORD0;
                float alpha : TEXCOORD1;
            };

            v2f vert(appdata v)
            {
                v2f o;

                o.vertex = UnityObjectToClipPos(v.vertex);
                o.grabPos = ComputeGrabScreenPos(o.vertex);
                o.alpha = v.color.a;

                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 uv = i.grabPos.xy / i.grabPos.w;

                float blur = _BlurSize * i.alpha;
                float2 offset = _BackgroundTexture_TexelSize.xy * blur;

                fixed4 col = tex2D(_BackgroundTexture, uv) * 0.20;

                col += tex2D(_BackgroundTexture, uv + float2(offset.x, 0)) * 0.12;
                col += tex2D(_BackgroundTexture, uv - float2(offset.x, 0)) * 0.12;

                col += tex2D(_BackgroundTexture, uv + float2(0, offset.y)) * 0.12;
                col += tex2D(_BackgroundTexture, uv - float2(0, offset.y)) * 0.12;

                col += tex2D(_BackgroundTexture, uv + offset) * 0.08;
                col += tex2D(_BackgroundTexture, uv - offset) * 0.08;

                col += tex2D(_BackgroundTexture, uv + float2(offset.x, -offset.y)) * 0.08;
                col += tex2D(_BackgroundTexture, uv + float2(-offset.x, offset.y)) * 0.08;

                return col;
            }
            ENDCG
        }
    }
}
