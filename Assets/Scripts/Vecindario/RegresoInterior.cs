using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class RegresoInterior : MonoBehaviour
{
    public LoreManager lore;
    public Transform jugador;
    public Light comedor, lectura, mesita;
    public Light[] luces;
    public Renderer retrato;
    public bool CambioActivo { get; private set; }

    IEnumerator Start()
    {
        var pausa = new WaitForSeconds(.2f);
        bool cerca = true;
        while (jugador && lore)
        {
            Vector3 p = jugador.position;
            float distancia = (p - new Vector3(0, 1, -4)).sqrMagnitude;
            if (cerca ? distancia > 576 : distancia < 400)
            {
                cerca = !cerca;
                foreach (var luz in luces) luz.enabled = cerca;
            }
            if (!CambioActivo && lore.PasoActual == LoreManager.Paso.VolverACasa &&
                Mathf.Abs(p.x) < 1.1f && p.z < -.35f && p.z > -4.8f)
            {
                CambioActivo = true;
                StartCoroutine(Umbral());
            }
            yield return pausa;
        }
    }

    IEnumerator Umbral()
    {
        var baseColor = comedor.color;
        var potencia = comedor.intensity;
        var inicial = lectura.intensity;
        var cama = mesita.intensity;
        bool cambiado = false;
        for (float t = 0; t < 2.4f; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0, 1, t / 2.4f);
            float bajon = Mathf.Exp(-Mathf.Pow((t - .52f) / .21f, 2));
            comedor.intensity = potencia * (1 - .28f*k - .81f*bajon);
            comedor.color = Color.Lerp(baseColor, new Color(.68f,.81f,1), k);
            lectura.intensity = inicial * (1 - .9f*k);
            mesita.intensity = cama * (1 + .26f*k);
            if (!cambiado && t >= .47f)
            {
                var bloque = new MaterialPropertyBlock();
                retrato.GetPropertyBlock(bloque);
                bloque.SetColor("_BaseColor", new Color(.013f,.009f,.008f,1));
                retrato.SetPropertyBlock(bloque);
                cambiado = true;
            }
            yield return null;
        }
    }
}
