using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// Flujo del prólogo: nota -> frasco en el callejón -> volver a casa y consumir.
public class LoreManager : MonoBehaviour
{
    public enum Paso { LeerNota, RecogerFrasco, VolverACasa, Final }

    public static LoreManager Instance { get; private set; }

    [Header("UI")]
    [SerializeField] private TMP_Text textoObjetivo;
    [SerializeField] private TMP_Text textoAviso;
    [SerializeField] private GameObject panelNota;
    [SerializeField] private CanvasGroup fundido;
    [SerializeField] private TMP_Text textoFinal;

    [Header("Jugador")]
    [SerializeField] private Transform jugador;
    [SerializeField] private Camera camara;
    [SerializeField] private Light linterna;
    [Tooltip("Z a partir de la cual se considera que salió de casa")]
    [SerializeField] private float zSalidaCasa = 1.5f;

    [Header("Audio")]
    [Tooltip("Opcional. Si está vacío se genera una risa provisional")]
    [SerializeField] private AudioClip risaLejana;
    [SerializeField] private AudioSource fuenteRisa;

    [Header("Siguiente escena")]
    [Tooltip("Nombre de la escena de la fábrica (debe estar en Build Settings)")]
    [SerializeField] private string escenaFabrica = "";

    public Paso PasoActual { get; private set; } = Paso.LeerNota;
    public bool NotaLeida { get; private set; }

    private float finAviso;
    private Vector3 posAlLeer;

    private void Awake()
    {
        Instance = this;
        panelNota.SetActive(false);
        fundido.alpha = 0f;
        textoFinal.text = "";
        textoAviso.text = "";
        ActualizarObjetivo();
    }

    private void OnEnable() => PlayerInputs.OnFlashlight += AlternarLinterna;
    private void OnDisable() => PlayerInputs.OnFlashlight -= AlternarLinterna;

    private void AlternarLinterna()
    {
        if (linterna != null) linterna.enabled = !linterna.enabled;
    }

    private void Update()
    {
        if (PasoActual == Paso.LeerNota && NotaLeida && jugador.position.z > zSalidaCasa)
            Avanzar(Paso.RecogerFrasco);

        if (panelNota.activeSelf && Vector3.Distance(jugador.position, posAlLeer) > 1.5f)
            panelNota.SetActive(false);

        MostrarIndicacion();
    }

    private void MostrarIndicacion()
    {
        if (Time.time < finAviso) return;

        string texto = "";
        if (PasoActual != Paso.Final &&
            Physics.Raycast(camara.transform.position, camara.transform.forward, out RaycastHit hit, 2f, LayerMask.GetMask("Interactable")) &&
            hit.collider.TryGetComponent(out InteractuableLore objeto))
        {
            texto = objeto.Indicacion(this);
        }
        textoAviso.text = texto;
    }

    private void Avisar(string mensaje)
    {
        textoAviso.text = mensaje;
        finAviso = Time.time + 2.5f;
    }

    private void Avanzar(Paso paso)
    {
        PasoActual = paso;
        ActualizarObjetivo();
    }

    private void ActualizarObjetivo()
    {
        switch (PasoActual)
        {
            case Paso.LeerNota:
                textoObjetivo.text = "Objetivo: Lee la nota en casa y sal hacia la gasolinera"; break;
            case Paso.RecogerFrasco:
                textoObjetivo.text = "Objetivo: Encuentra la gasolinera y recoge la Barnilla detrás de la tienda 24/7"; break;
            case Paso.VolverACasa:
                textoObjetivo.text = "Objetivo: Vuelve a casa y consume la Barnilla (cama o mesa)"; break;
            default:
                textoObjetivo.text = ""; break;
        }
    }

    public void AlternarNota()
    {
        if (PasoActual == Paso.Final) return;
        panelNota.SetActive(!panelNota.activeSelf);
        posAlLeer = jugador.position;
        NotaLeida = true;
    }

    public bool RecogerFrasco(GameObject frasco)
    {
        if (!NotaLeida)
        {
            Avisar("Primero lee la nota que dejaste en casa");
            return false;
        }
        if (PasoActual == Paso.VolverACasa || PasoActual == Paso.Final) return false;

        frasco.SetActive(false);
        fuenteRisa.PlayOneShot(risaLejana != null ? risaLejana : GenerarRisa());
        Avanzar(Paso.VolverACasa);
        return true;
    }

    public void Consumir()
    {
        if (PasoActual != Paso.VolverACasa) return;
        Avanzar(Paso.Final);
        StartCoroutine(FundidoFinal());
    }

private IEnumerator FundidoFinal()
    {
        panelNota.SetActive(false);
        textoAviso.text = "";
        if (jugador.TryGetComponent(out PlayerInputs entradas)) entradas.enabled = false;

        for (float t = 0f; t < 3f; t += Time.deltaTime)
        {
            fundido.alpha = t / 3f;
            yield return null;
        }
        fundido.alpha = 1f;
        textoFinal.text = "Dulces sueños...";
        yield return new WaitForSeconds(2.5f);

        string rutaEscena = escenaFabrica.EndsWith(".unity", System.StringComparison.OrdinalIgnoreCase)
            ? escenaFabrica
            : "Assets/Scenes/" + escenaFabrica + ".unity";
        int indiceEscena = SceneUtility.GetBuildIndexByScenePath(rutaEscena);
        if (indiceEscena >= 0)
            SceneManager.LoadScene(indiceEscena);
        else
            Debug.LogError("LoreManager: la escena de fábrica no está en Build Settings: " + rutaEscena);
    }

    // Placeholder: ráfagas "ja ja ja" graves, saturadas y con eco.
    private static AudioClip GenerarRisa()
    {
        const int sr = 22050;
        float[] datos = new float[sr * 3];
        float fase = 0f;
        for (int k = 0; k < 7; k++)
        {
            int inicio = (int)(sr * (0.1f + k * 0.24f));
            int largo = (int)(sr * 0.17f);
            float tono = 230f - k * 14f;
            for (int i = 0; i < largo; i++)
            {
                float t = i / (float)largo;
                fase += 2f * Mathf.PI * tono * (1f - 0.25f * t) / sr;
                float voz = Mathf.Sin(fase) + 0.5f * Mathf.Sin(2.02f * fase) + 0.3f * Mathf.Sin(3.05f * fase);
                datos[inicio + i] += Mathf.Clamp(voz * 1.8f, -1f, 1f) * Mathf.Sin(Mathf.PI * t) * 0.35f;
            }
        }
        int retardo = (int)(sr * 0.31f);
        for (int i = retardo; i < datos.Length; i++)
            datos[i] = Mathf.Clamp(datos[i] + datos[i - retardo] * 0.45f, -1f, 1f);

        AudioClip clip = AudioClip.Create("RisaProvisional", datos.Length, 1, sr, false);
        clip.SetData(datos, 0);
        return clip;
    }
}
