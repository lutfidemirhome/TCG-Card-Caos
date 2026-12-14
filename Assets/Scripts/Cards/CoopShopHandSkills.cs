using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class CoopShopCards
{
    uint localAssembleRun;
    readonly Dictionary<(ulong actor, int skill), (double effectEnds, double readyAt)> guestClocks = new();

    bool CanActorUse(ulong actor, int skill) => SkillProgress.Level(skill) > 0 && (actor == local
        ? SkillProgress.CanUse(skill) : !guestClocks.TryGetValue((actor, skill), out var clock) || clock.readyAt <= Time.timeAsDouble);

    bool ActorHasActiveSkill(ulong actor, int skill) => actor == local ? SkillProgress.ActiveTime(skill) > 0f :
        guestClocks.TryGetValue((actor, skill), out var clock) && clock.effectEnds > Time.timeAsDouble;

    Vector2 GuestTimes(ulong actor, int skill)
    {
        if (!guestClocks.TryGetValue((actor, skill), out var clock)) return Vector2.zero;
        double now = Time.timeAsDouble;
        return new Vector2((float)Math.Max(0, clock.readyAt - Math.Max(clock.effectEnds, now)),
            (float)Math.Max(0, clock.effectEnds - now));
    }

    void StartActorTimers(ulong actor, int skill, int level, float duration)
    {
        float active = skill == (int)CardSkill.Assemble ? duration : skill >= 2 ? SkillCatalog.Effect(skill, level) : 0f;
        float cooldown = SkillCatalog.Cooldown(skill, level);
        if (actor == local) SkillProgress.SetRoomSkill(skill, SkillProgress.Level(skill), cooldown, active, true);
        else SetGuestTimes(actor, skill, cooldown, active);
    }

    void SetGuestTimes(ulong actor, int skill, float cooldown, float active)
    {
        double end = Time.timeAsDouble + active;
        guestClocks[(actor, skill)] = (end, end + cooldown);
    }

    float RunGrantedEffect(CoopCardMessage grant, Func<float> use)
    {
        if (grant.PhysicalPose != (int)CardSkill.Assemble) return use();
        localAssembleRun = grant.SkillRun;
        try { return use(); }
        finally { localAssembleRun = 0; }
    }

}
