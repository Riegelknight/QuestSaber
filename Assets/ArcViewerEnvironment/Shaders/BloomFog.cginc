#ifndef BLOOM_FOG_CG_INCLUDED
#define BLOOM_FOG_CG_INCLUDED

uniform sampler2D _BloomfogTex;
uniform float _CustomFogOffset;
uniform float _CustomFogAttenuation;
uniform float _CustomFogHeightFogStartY;
uniform float _CustomFogHeightFogHeight;
uniform float2 _FogTextureToScreenRatio;

// VP of the ROOM-anchored capture camera (09.10o). The capture is fixed to the
// room anchor - every fog/reflection sample thereby becomes stage-locked: room rotation/-offset
// (menu/joystick) rotates everything with it, the player's head/body movement rotates NOTHING.
uniform float4x4 _BloomfogCaptureVP;
// View matrix of the same capture camera (world -> capture view). The fake reflection shifts the
// fog sample along the normal IN THIS SPACE, so reflections stay stage-locked. UNITY_MATRIX_V (the
// eye) made them slide whenever the head or the room (stick rotation) turned against the stage.
uniform float4x4 _BloomfogCaptureV;

// Saber light (SaberView.PublishLight): each blade is a coloured line light (xyz = base / tip,
// rgb = colour * extension). It lights only what is near the blade; a retracted, hidden or
// disabled saber publishes black, so without lights the stage stays black.
uniform float4 _SaberLightBaseL, _SaberLightTipL, _SaberLightColL;
uniform float4 _SaberLightBaseR, _SaberLightTipR, _SaberLightColR;

float3 SaberSegmentLight(float3 p, float3 n, float3 a, float3 b, float3 col)
{
    float3 ab = b - a;
    float t = saturate(dot(p - a, ab) / max(dot(ab, ab), 1e-5));
    float3 d = a + ab * t - p;
    float dist2 = max(dot(d, d), 1e-4);
    float facing = saturate(dot(n, d * rsqrt(dist2)) * 0.6 + 0.4);
    float atten = saturate(1.0 - dist2 * 0.11) / (1.0 + dist2 * 2.5);   // gone after ~3 m
    return col * (facing * atten);
}

float3 SaberLight(float3 p, float3 n)
{
    return SaberSegmentLight(p, n, _SaberLightBaseL.xyz, _SaberLightTipL.xyz, _SaberLightColL.rgb)
         + SaberSegmentLight(p, n, _SaberLightBaseR.xyz, _SaberLightTipR.xyz, _SaberLightColR.rgb);
}

// Room metric of the EnvironmentDirector (parent-child on `_gameRoot`): fog band,
// fog attenuation and capture follow the ROOM scaling/-position. At scale 1
// and room Y 0 these values are neutral (exactly ArcViewer), at a different room the fog grows/
// shrinks with the stage. _RoomScale > 0, otherwise 1 is assumed.
uniform float _RoomScale;
uniform float4 _RoomAnchorPos;

inline float2 ConvertUV(float2 uv)
{
  return float2(
    (uv.x + -0.5) * _FogTextureToScreenRatio.x + 0.5,
    (uv.y + -0.5) * _FogTextureToScreenRatio.y + 0.5
  );
}

inline float2 GetFogCoord(float3 worldPos) {
  // World point -> UV in the field of view of the (room-locked) capture camera.
  float4 clip = mul(_BloomfogCaptureVP, float4(worldPos, 1.0));
  // Behind the capture camera the division flips the point back into the image and it
  // picked up glow from the opposite side: such points get the (faded = black) corner.
  if (clip.w <= 0.0001) return ConvertUV(float2(0.0, 0.0));
  float2 uv = clip.xy / clip.w;
  uv = uv * 0.5 + 0.5;
  #if UNITY_UV_STARTS_AT_TOP
  uv.y = 1.0 - uv.y;
  #endif
  uv = clamp(uv, 0.0, 1.0);
  return ConvertUV(uv);
}

inline float GetHeightFogIntensity(float3 worldPos, float fogHeightOffset, float fogHeightScale) {
  // Translate world Y to ROOM-local height: (world Y - room Y) / room scaling.
  // The fog band is thereby relative to the stage and scales with it.
  float roomScale = max(_RoomScale, 0.001);
  float localY = (worldPos.y - _RoomAnchorPos.y) / roomScale;
  float heightFogIntensity = _CustomFogHeightFogHeight + _CustomFogHeightFogStartY;
  heightFogIntensity = ((localY * fogHeightScale) + fogHeightOffset) + -heightFogIntensity;
  heightFogIntensity = heightFogIntensity / _CustomFogHeightFogHeight;
  heightFogIntensity = clamp(heightFogIntensity, 0, 1);
  return ((-heightFogIntensity * 2) + 3) * (heightFogIntensity * heightFogIntensity);
}

inline float GetFogIntensity(float3 distance, float fogStartOffset, float fogScale) {
  // Distance in ROOM-local metric: at double the room the fog begins twice
  // as far away (it grows/shrinks with the stage).
  float roomScale = max(_RoomScale, 0.001);
  float3 localDist = distance / roomScale;
  float fogIntensity = max(dot(localDist, localDist) + -fogStartOffset, 0);
  fogIntensity = max((fogIntensity * fogScale) + -_CustomFogOffset, 0);
  fogIntensity = 1 / ((fogIntensity * _CustomFogAttenuation) + 1);
  return -fogIntensity;
}

inline void SampleBloomfog_float(float4 col, float3 worldPos, float fogStartOffset, float fogScale, out float4 outCol)
{
  float3 fogDistance = worldPos + -_WorldSpaceCameraPos;
  float4 fogCol = -float4(col.rgb, 1) + tex2D(_BloomfogTex, GetFogCoord(worldPos));
  fogCol.a = -col.a;
  outCol = col + ((GetFogIntensity(fogDistance, fogStartOffset, fogScale) + 1) * fogCol);
}

#define BLOOM_FOG_COORDS(screenPosIndex, fogCoordIndex, worldPosIndex) \
  float4 screenPos : TEXCOORD##screenPosIndex; \
  float2 fogCoord : TEXCOORD##fogCoordIndex; \
  float3 worldPos : TEXCOORD##worldPosIndex

#define BLOOM_FOG_SURFACE_INPUT \
  float4 screenPos; \
  float2 fogCoord; \
  float3 worldPos;

#define BLOOM_FOG_INITIALIZE_VERT(outputStruct, inputVertex) \
  outputStruct.screenPos = ComputeScreenPos(UnityObjectToClipPos(inputVertex)); \
  outputStruct.worldPos = mul(unity_ObjectToWorld, inputVertex)

#define BLOOM_FOG_INITIALIZE_FRAG(inoutStruct) \
  inoutStruct.fogCoord = GetFogCoord(inoutStruct.worldPos)

#define BLOOM_FOG_SAMPLE(fogCoord) \
  tex2D(_BloomfogTex, fogCoord)

#define BLOOM_FOG_APPLY(fogData, col, fogStartOffset, fogScale) \
  float3 fogDistance = fogData.worldPos + -_WorldSpaceCameraPos; \
  float4 fogCol = -float4(col.rgb, 1) + BLOOM_FOG_SAMPLE(fogData.fogCoord); \
  fogCol.a = -col.a; \
  col = col + ((GetFogIntensity(fogDistance, fogStartOffset, fogScale) + 1) * fogCol)

#define BLOOM_HEIGHT_FOG_APPLY(fogData, col, fogStartOffset, fogScale, fogHeightOffset, fogHeightScale) \
  float3 fogDistance = fogData.worldPos + -_WorldSpaceCameraPos; \
  float4 fogCol = -float4(col.rgb, 1) + BLOOM_FOG_SAMPLE(fogData.fogCoord); \
  fogCol.a = -col.a; \
  col = col + (((GetHeightFogIntensity(fogData.worldPos, fogHeightOffset, fogHeightScale) * GetFogIntensity(fogDistance, fogStartOffset, fogScale)) + 1) * fogCol)

#endif // BLOOM_FOG_CG_INCLUDED
