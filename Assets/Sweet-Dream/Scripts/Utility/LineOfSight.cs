using UnityEngine;

// Golpe a un objetivo solo si no hay una pared en medio.
public static class LineOfSight
{
    public static bool TryHit(Ray ray, float distance, LayerMask targetMask, LayerMask obstacleMask, out RaycastHit hit, float radius = 0f)
    {
        bool found = radius > 0f
            ? Physics.SphereCast(ray, radius, out hit, distance, targetMask)
            : Physics.Raycast(ray, out hit, distance, targetMask);

        if (!found) return false;

        // Si una pared queda antes que el objetivo, no cuenta
        if (obstacleMask.value != 0 &&
            Physics.Raycast(ray, hit.distance, obstacleMask, QueryTriggerInteraction.Ignore))
            return false;

        return true;
    }
}
