#ifndef SWEET_DREAM_DUST_SPAWN_INCLUDED
#define SWEET_DREAM_DUST_SPAWN_INCLUDED

// Remap the existing random sphere to the beam's envelope. Some motes start
// just outside the cone so the turbulence can bring them into view.
void DustSpawnNearBeam(inout VFXAttributes attributes, float4 BeamGeometry, float4 BeamMotes)
{
    if (BeamMotes.x < 0.5)
        return;

    float3 seedPosition = attributes.position / float3(3.2, 1.44, 3.2);
    float range = BeamGeometry.x;
    if (BeamGeometry.z < 0)
    {
        attributes.position = seedPosition * range;
        return;
    }
    float z = range * lerp(0.08, 0.96, saturate(seedPosition.z * 0.5 + 0.5));
    float outerCos = max(BeamGeometry.z, 0.001);
    float coneRadius = z * sqrt(1.0 - outerCos * outerCos) / outerCos;
    float sphereRadius = sqrt(max(0.0, range * range - z * z));
    float radius = min(min(coneRadius, sphereRadius) * 1.45, 4.75);
    attributes.position = float3(seedPosition.xy * radius, BeamGeometry.y + z);
}
#endif
