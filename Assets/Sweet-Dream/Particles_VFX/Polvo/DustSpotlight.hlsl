#ifndef SWEET_DREAM_DUST_LIGHT_INCLUDED
#define SWEET_DREAM_DUST_LIGHT_INCLUDED

// The graph uses local space and the controller aligns its +Z axis with the spot.
void DustSpotlight(inout VFXAttributes attributes, float4 BeamGeometry, float4 BeamMotes, float4 BeamTint)
{
    if (BeamMotes.x < 0.5)
        return;

    float3 samplePoint = attributes.position - float3(0, 0, BeamGeometry.y);
    float distanceToLight = length(samplePoint);
    float relativeDistance = distanceToLight / max(BeamGeometry.x, 0.001);
    float angleCos = samplePoint.z / max(distanceToLight, 0.001);
    float cone = BeamGeometry.z < 0 ? 1.0 : smoothstep(BeamGeometry.z, BeamGeometry.w, angleCos);
    float rangeFade = 1.0 - smoothstep(0.75, 1.0, relativeDistance);
    float originFade = smoothstep(0.005, 0.035, relativeDistance);
    float falloff = rcp(1.0 + BeamMotes.z * relativeDistance * relativeDistance);
    float beam = cone * rangeFade * originFade * falloff * BeamMotes.y;
    float ambient = BeamMotes.w;
    float visibility = ambient + (1.0 - ambient) * beam;
    attributes.alpha *= visibility;
    attributes.color *= lerp(float3(1, 1, 1), BeamTint.rgb, 0.75 * beam / max(visibility, 0.0001));
}
#endif
