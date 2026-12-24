using System;
using UnityEngine;

/// <summary>
/// Canal central de ruidos del mundo. Cualquier sistema (pasos del jugador, puertas, etc.)
/// emite un ruido con una posición y un radio audible; los enemigos con oído lo escuchan.
/// </summary>
public static class NoiseSystem
{
    /// <summary>Posición del ruido, radio audible en metros y GameObject que lo originó.</summary>
    public static event Action<Vector3, float, GameObject> OnNoise;

    public static void EmitNoise(Vector3 position, float radius, GameObject source = null)
    {
        if (radius <= 0f) return;
        OnNoise?.Invoke(position, radius, source);
    }
}
