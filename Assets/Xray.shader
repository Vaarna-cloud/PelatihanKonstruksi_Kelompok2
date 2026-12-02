
Shader "Custom/XRayShader"
{
    Properties
    {
        _Color ("X-Ray Color", Color) = (0, 1, 1, 1)
    }

    SubShader
    {
        Tags { "Queue"="Overlay" }

        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off

            Blend SrcAlpha OneMinusSrcAlpha

            Color [_Color]
        }
    }
}
