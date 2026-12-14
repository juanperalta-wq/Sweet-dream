using System.Collections;
using UnityEngine;

/// Parpadeo aleatorio de una luz.
[RequireComponent(typeof(Light))]
public class FarolaParpadeo : MonoBehaviour
{
    [SerializeField] private Vector2 pausaEstable = new Vector2(1f, 5f);
    [SerializeField] private Vector2 destello = new Vector2(0.04f, 0.15f);

    private Light luz;
    private float intensidadBase;

    private void Awake()
    {
        luz = GetComponent<Light>();
        intensidadBase = luz.intensity;
    }

    private void OnEnable() => StartCoroutine(Parpadear());

    private IEnumerator Parpadear()
    {
        while (true)
        {
            luz.intensity = intensidadBase;
            yield return new WaitForSeconds(Random.Range(pausaEstable.x, pausaEstable.y));

            int golpes = Random.Range(2, 7);
            for (int i = 0; i < golpes; i++)
            {
                luz.intensity = intensidadBase * Random.Range(0f, 0.3f);
                yield return new WaitForSeconds(Random.Range(destello.x, destello.y));
                luz.intensity = intensidadBase;
                yield return new WaitForSeconds(Random.Range(destello.x, destello.y));
            }
        }
    }
}
