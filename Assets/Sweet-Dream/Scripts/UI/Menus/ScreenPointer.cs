using UnityEngine;

// Convierte un rayo contra la pantalla del monitor en coordenadas UV (0..1).
public class ScreenPointer : MonoBehaviour
{
    [SerializeField] private Transform surface;     // objeto con la malla del monitor
    [SerializeField] private Collider hitCollider;  // collider fino sobre la pantalla
    [SerializeField] private Vector3 origin;        // posicion (espacio objeto) en uv (0,0)
    [SerializeField] private Vector3 axisU;         // vector objeto para uv.x de 0 a 1
    [SerializeField] private Vector3 axisV;         // vector objeto para uv.y de 0 a 1
    [SerializeField] private bool flipV;

    public bool TryGetUV(Ray ray, out Vector2 uv)
    {
        uv = Vector2.zero;
        if (hitCollider == null || surface == null) return false;
        RaycastHit hit;
        if (!hitCollider.Raycast(ray, out hit, 1000f)) return false;
        Vector3 p = surface.InverseTransformPoint(hit.point) - origin;
        float uu = Vector3.Dot(p, axisU) / axisU.sqrMagnitude;
        float vv = Vector3.Dot(p, axisV) / axisV.sqrMagnitude;
        if (uu < 0f || uu > 1f || vv < 0f || vv > 1f) return false;
        uv = new Vector2(uu, flipV ? 1f - vv : vv);
        return true;
    }
}
