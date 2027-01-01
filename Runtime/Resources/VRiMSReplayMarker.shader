Shader "Hidden/VRiMS/ReplayMarker"
{
    Properties { _Color ("Color", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            struct Output { float4 pos : SV_POSITION; half shade : TEXCOORD0; };
            Output vert(appdata_base v)
            {
                Output o;
                o.pos = UnityObjectToClipPos(v.vertex);
                half3 normal = UnityObjectToWorldNormal(v.normal);
                o.shade = 0.65h + 0.35h * dot(normal, normalize(half3(-0.4h,0.8h,-0.45h)));
                return o;
            }
            fixed4 frag(Output i) : SV_Target { return fixed4(_Color.rgb * i.shade, 1); }
            ENDCG
        }
    }
}
