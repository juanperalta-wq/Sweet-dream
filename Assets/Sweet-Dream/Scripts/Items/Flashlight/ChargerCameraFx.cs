using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

// Movimientos de cámara que se suman encima de la mirada mientras se usa el cargador.
public class ChargerCameraFx : CinemachineExtension
{
    private const float Stiffness = 180f;
    private const float Damping = 18f;
    private const float KickSpeed = 30f;

    public float Intensity { get; set; } = 1f;
    public bool Breathing { get; set; }

    // Desplazamiento sostenido (en ejes de la cámara) hacia el que se mueve con suavidad
    public Vector3 Lean { get; set; }

    private Vector3 angle, angleSpeed, offset, offsetSpeed;
    private float breath, breathTime;

    // Golpe seco: grados de giro y metros de empuje que alcanza aproximadamente
    public void Kick(Vector3 degrees, Vector3 meters, float delay = 0f)
    {
        if (delay > 0f) StartCoroutine(KickLater(degrees, meters, delay));
        else
        {
            angleSpeed += degrees * KickSpeed;
            offsetSpeed += meters * KickSpeed;
        }
    }

    private IEnumerator KickLater(Vector3 degrees, Vector3 meters, float delay)
    {
        yield return new WaitForSeconds(delay);
        Kick(degrees, meters);
    }

    private void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.033f);

        angleSpeed += (-angle * Stiffness - angleSpeed * Damping) * dt;
        angle += angleSpeed * dt;
        offsetSpeed += ((Lean - offset) * Stiffness - offsetSpeed * Damping) * dt;
        offset += offsetSpeed * dt;

        breath = Mathf.MoveTowards(breath, Breathing ? 1f : 0f, dt * 2f);
        breathTime = breath > 0f ? breathTime + dt : 0f;
    }

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize) return;

        // Respiración lenta: cabeceo y balanceo desfasados
        var sway = new Vector3(Mathf.Sin(breathTime * 2.6f) * 0.6f, Mathf.Sin(breathTime * 1.3f) * 0.35f,
            Mathf.Sin(breathTime * 1.3f) * 0.5f) * breath;

        state.PositionCorrection += state.RawOrientation * (offset * Intensity);
        state.OrientationCorrection *= Quaternion.Euler((angle + sway) * Intensity);
    }
}
