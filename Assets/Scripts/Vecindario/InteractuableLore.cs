using UnityEngine;

/// Objeto del prólogo que usa el sistema de interacción existente (IInteractable).
public class InteractuableLore : MonoBehaviour, IInteractable
{
    public enum Tipo { Nota, Frasco, Consumir }

    [SerializeField] private Tipo tipo;

    public void Interact()
    {
        LoreManager lore = LoreManager.Instance;
        if (lore == null) return;

        switch (tipo)
        {
            case Tipo.Nota: lore.AlternarNota(); break;
            case Tipo.Frasco: lore.RecogerFrasco(gameObject); break;
            case Tipo.Consumir: lore.Consumir(); break;
        }
    }

    public string Indicacion(LoreManager lore)
    {
        switch (tipo)
        {
            case Tipo.Nota: return "[E] Leer nota";
            case Tipo.Frasco: return "[E] Recoger Frasco de Barnilla";
            default: return lore.PasoActual == LoreManager.Paso.VolverACasa ? "[E] Consumir la Barnilla" : "";
        }
    }
}
