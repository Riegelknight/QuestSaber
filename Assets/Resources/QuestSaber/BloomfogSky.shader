// Glow sky: the blurred glow (_BloomfogTex) behind the stage, like Beat Saber's bloom-fog haze.
// Sampled through the ROOM-FIXED capture camera (GetFogCoord = _BloomfogCaptureVP), never by screen
// position: so the haze stays on the stage and turns with the room. Drawn first, writes no depth.
Shader "QuestSaber/BloomfogSky"
{
    Properties
    {
        _Intensity ("Intensity", float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Background+1" "RenderType"="Background" "IgnoreProjector"="True" }
        Cull Front
        ZWrite Off
        pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "Assets/ArcViewerEnvironment/Shaders/BloomFog.cginc"

            float _Intensity;

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float3 worldPos : TEXCOORD0;
            };

            v2f vert(float4 vertex : POSITION)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(vertex);
                o.worldPos = mul(unity_ObjectToWorld, vertex).xyz;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Only the part of the sky in front of the capture camera carries glow; straight below,
                // above or behind it the projection degenerates (it left a grey spot under the feet).
                float3 v = mul(_BloomfogCaptureV, float4(i.worldPos, 1.0)).xyz;
                float ahead = saturate(-v.z * rsqrt(max(dot(v, v), 1e-4)) * 4.0);
                fixed4 col = ahead > 0.0 ? tex2D(_BloomfogTex, GetFogCoord(i.worldPos)) : 0;
                col.rgb *= _Intensity * ahead;
                col.a = 1;
                return col;
            }
            ENDCG
        }
    }
    FallBack Off
}
