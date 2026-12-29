#ifndef SPACEAI2_COCKPIT_INCLUDED
#define SPACEAI2_COCKPIT_INCLUDED

#include "UnityCG.cginc"

// The seat provides the local camera position before rounding to world coordinates.
// Only use it for the occupying camera. Other views use the ordinary model transform.
float4 _PilotEye;

bool FromPilotSeat()
{
    float3 delta = _WorldSpaceCameraPos - mul(unity_ObjectToWorld, _PilotEye).xyz;
    return _PilotEye.w > 0 && dot(delta, delta) < .000025;
}

float4 CockpitClipPos(float4 vertex)
{
    if (!FromPilotSeat()) return UnityObjectToClipPos(vertex);
    float3 relative = mul((float3x3)unity_ObjectToWorld, vertex.xyz - _PilotEye.xyz);
    float3 eye = mul((float3x3)UNITY_MATRIX_V, relative);
    return mul(UNITY_MATRIX_P, float4(eye, 1));
}

#endif
