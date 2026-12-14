using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[RequireComponent(typeof(LoreManager))]
public class AmbienteBarnilla : MonoBehaviour
{
    public GameObject peluche;
    public Light[] farolas;
    public Renderer[] postes;
    public Renderer[] bruma;
    public AudioClip risa;
    public AudioSource eco;
    [Range(0, .4f)] public float densidadRegreso = .19f;
    [Range(0, .4f)] public float aberracion = .135f;
    LoreManager lore;
    VolumeProfile perfil;
    ChromaticAberration cromatica;
    float nieblaInicial;
    bool inicio;

    void Start()
    {
        lore = GetComponent<LoreManager>();
        nieblaInicial = RenderSettings.fogDensity;
    }

    void Update()
    {
        if (inicio || lore.PasoActual != LoreManager.Paso.VolverACasa) return;
        inicio = true;
        peluche.SetActive(false);
        var volumen = gameObject.AddComponent<Volume>();
        volumen.isGlobal = true;
        volumen.priority = 500;
        perfil = ScriptableObject.CreateInstance<VolumeProfile>();
        volumen.sharedProfile = perfil;
        cromatica = perfil.Add<ChromaticAberration>(true);
        cromatica.intensity.Override(0);
        StartCoroutine(Transicion());
        StartCoroutine(Risas());
        for (int i=0; i<farolas.Length; i++) StartCoroutine(Fallos(i));
    }

    IEnumerator Transicion()
    {
        var bloque = new MaterialPropertyBlock();
        float baseBruma = bruma[0].sharedMaterial.GetFloat("_Density");
        for (float t=0; ; t+=Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0,1,t/4f);
            cromatica.intensity.Override(aberracion * Mathf.SmoothStep(0,1,t/.7f));
            RenderSettings.fogDensity = Mathf.Lerp(nieblaInicial,nieblaInicial*1.32f,k);
            foreach (var capa in bruma)
            {
                capa.GetPropertyBlock(bloque);
                bloque.SetFloat("_Density",Mathf.Lerp(baseBruma,densidadRegreso,k));
                capa.SetPropertyBlock(bloque);
            }
            if (t>=4) yield break;
            yield return null;
        }
    }

    IEnumerator Fallos(int i)
    {
        var luz = farolas[i];
        var poste = postes[i];
        float normal = luz.intensity;
        var materiales = poste.sharedMaterials;
        int lente = System.Array.FindIndex(materiales,m=>m && m.name.Contains("Lente"));
        var apagado = new MaterialPropertyBlock();
        apagado.SetColor("_EmissionColor",Color.black);
        apagado.SetColor("_BaseColor",new Color(.045f,.05f,.06f));
        yield return new WaitForSeconds(.45f+(farolas.Length-1-i)*.62f);
        while (lore.PasoActual == LoreManager.Paso.VolverACasa)
        {
            int cortes = Random.Range(1,3);
            for (int j=0;j<cortes;j++)
            {
                luz.intensity = normal * .025f;
                if(lente>=0) poste.SetPropertyBlock(apagado,lente);
                yield return new WaitForSeconds(Random.Range(.22f,.54f));
                luz.intensity = normal;
                if(lente>=0) poste.SetPropertyBlock(null,lente);
                yield return new WaitForSeconds(Random.Range(.32f,.66f));
            }
            yield return new WaitForSeconds(Random.Range(2.6f,5.9f));
        }
    }

    IEnumerator Risas()
    {
        float lado = -1;
        yield return new WaitForSeconds(6.4f);
        while (lore.PasoActual == LoreManager.Paso.VolverACasa)
        {
            eco.panStereo = lado * .34f;
            eco.pitch = Random.Range(.81f,1.02f);
            eco.PlayOneShot(risa,.54f);
            lado *= -1;
            yield return new WaitForSeconds(Random.Range(11f,17f));
        }
    }

    void OnDestroy()
    {
        if (!inicio) return;
        RenderSettings.fogDensity = nieblaInicial;
        if(perfil) {
            foreach(var efecto in perfil.components) Destroy(efecto);
            Destroy(perfil);
        }
    }
}