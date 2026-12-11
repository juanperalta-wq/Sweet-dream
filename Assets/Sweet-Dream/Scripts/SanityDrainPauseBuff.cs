using UnityEngine;

// Pausa el drenaje de cordura mientras el buff está activo.
public class SanityDrainPauseBuff : Buff
{
    public SanityDrainPauseBuff(float duration)
    {
        BuffName = "SanityDrainPauseBuff";
        Duration = duration;
    }

    public override void Apply(PlayerStats entity) => entity.PauseDrain();

    public override void Remove(PlayerStats entity) => entity.ResumeDrain();
}
