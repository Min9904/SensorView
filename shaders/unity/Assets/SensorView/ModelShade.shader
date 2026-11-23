// Sensor View model shading on the graphics card (to-do 102). Same formula as the CPU version (src/ModelShade.cs) and the demo
// (SensorView/demos/model-shading.html option 3). Unlit: it does its own lighting from _LightDir (set by GpuShade.Begin), so it needs no
// scene lights - Sensor View draws with Graphics.DrawMeshNow in Camera.OnPostRender. Premultiplied alpha, no depth write, ZTest LEqual
// (front surface only: Sensor View lays the depth down first), both sides (the normal is flipped toward the camera).
Shader "SensorView/ModelShade"
{
    Properties
    {
        _BaseColor ("Side colour", Color) = (0.35, 0.8, 1, 1)
        _LightDir ("Light direction (world)", Vector) = (0, 1, 0, 0)
        _P1 ("wrap, dark, glow, glow white", Vector) = (0.45, 0.25, 0.3, 0.55)
        _P2 ("sheen, sheen power, rim, rim power", Vector) = (0, 64, 1, 2.4)
        _P3 ("contrast, saturation, opacity, -", Vector) = (1.15, 1.2, 1, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _BaseColor, _LightDir, _P1, _P2, _P3;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 n : TEXCOORD0;
                float3 wp : TEXCOORD1;
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.n = UnityObjectToWorldNormal(v.normal);
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.n);
                float3 v = normalize(_WorldSpaceCameraPos - i.wp);
                if (dot(n, v) < 0) n = -n;
                float3 L = normalize(_LightDir.xyz);
                float ndl = dot(n, L), ndv = saturate(dot(n, v)), ndh = saturate(dot(n, normalize(L + v)));
                float d = saturate((ndl + _P1.x) / (1 + _P1.x));
                float lit = d * sqrt(d);
                float k = _P1.y + (1 - _P1.y) * lit + _P1.z * (0.3 + 0.7 * lit) + _P2.z * pow(1 - ndv, _P2.w);
                float3 c = _BaseColor.rgb * k + (_P1.w * _P1.z * lit * 0.5 + _P2.x * 0.6 * pow(ndh, _P2.y));
                float lum = dot(c, float3(0.299, 0.587, 0.114));
                c = lerp(lum.xxx, c, _P3.y);
                c = saturate((c - 0.5) * _P3.x + 0.5);
                float a = saturate(_P3.z);
                return float4(c * a, a);
            }
            ENDCG
        }
    }
}
