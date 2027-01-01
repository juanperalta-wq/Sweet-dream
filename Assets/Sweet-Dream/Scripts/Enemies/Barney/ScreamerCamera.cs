using Unity.Cinemachine;
using UnityEngine;

// Mezcla la vista del jugador con la cámara animada del screamer.
public class ScreamerCamera : CinemachineExtension
{
    public Transform Target { get; set; }
    public Transform Owner { get; set; }
    public Transform Player { get; set; }
    public float Weight { get; set; }
    public float Shake { get; set; }

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize || Weight <= 0f || Target == null) return;

        // Si hay una pared entre Barney y la cámara, no se atraviesa
        Vector3 position = Target.position;
        Vector3 head = Owner.position + Vector3.up * 1.5f;
        Vector3 ray = position - head;
        float distance = ray.magnitude;
        foreach (var hit in Physics.RaycastAll(head, ray / distance, distance, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform.IsChildOf(Owner) || hit.transform.IsChildOf(Player) || hit.distance >= distance) continue;
            distance = hit.distance;
            position = head + ray.normalized * Mathf.Max(0.3f, distance - 0.15f);
        }

        float time = Time.time * 28f;
        var jitter = Quaternion.Euler((Mathf.PerlinNoise(time, 0f) - 0.5f) * 2f * Shake,
            (Mathf.PerlinNoise(0f, time) - 0.5f) * 2f * Shake, (Mathf.PerlinNoise(time, time) - 0.5f) * 2f * Shake);

        state.RawPosition = Vector3.Lerp(state.GetCorrectedPosition(), position, Weight);
        state.RawOrientation = Quaternion.Slerp(state.GetCorrectedOrientation(), Target.rotation * jitter, Weight);
        state.PositionCorrection = Vector3.zero;
        state.OrientationCorrection = Quaternion.identity;
    }
}
