using Content.Shared._RMC14.Damage;
using Content.Shared._RMC14.Medical.Stasis;
using Content.Shared.Body.Organ;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared._RMC14.Body.Organs;

// what bruised and broken organs do to the body and the breaths a mob misses because of it
// TODO RMC14 the liver clears alcohol out of the blood and when its hurt it clears less and every drink in there deals toxin damage
// TODO RMC14 poison wine hurts the heart the longer its in you with a 5 percent chance of 5 damage after 5 minutes then 100 damage every tick after 10 minutes
// TODO RMC14 show the oxygen alert while missing breaths once rmc mobs have breathing alerts
// TODO RMC14 using machines and apcs fails one percent of the time per brain damage and always from 60 with a popup
// TODO RMC14 from 60 brain damage you cant set up airlock electronics
// TODO RMC14 from 60 brain damage the health analyzer has a 50 percent chance to scan the floor instead
// TODO RMC14 from 60 brain damage the penlight has a 50 percent chance to just hit them in the head
// TODO RMC14 from 60 brain damage a mousetrap has a 50 percent chance to go off on your hand when you disarm or pick it up
public sealed partial class RMCOrganSystem
{
    private void OnLostBreathNonDeadAttempt(Entity<RMCLostBreathComponent> ent, ref DamageStateNonDeadAttemptEvent args)
    {
        // thats how living mobs get their breath back
        args.Cancelled = true;
    }

    public void AddLostBreaths(EntityUid body, int breaths)
    {
        if (_net.IsClient || breaths <= 0)
            return;

        if (!EnsureComp<RMCLostBreathComponent>(body, out var lost))
            lost.NextBreath = _timing.CurTime + _random.Next(lost.BreathEvery);

        lost.Breaths += breaths;
        Dirty(body, lost);
    }

    private void UpdateLostBreaths(TimeSpan time)
    {
        _breathCaught.Clear();
        var lostBreaths = EntityQueryEnumerator<RMCLostBreathComponent>();
        while (lostBreaths.MoveNext(out var uid, out var lost))
        {
            if (time < lost.NextBreath)
                continue;

            lost.NextBreath += lost.BreathEvery;
            Dirty(uid, lost);
            if (_mobState.IsDead(uid) || HasComp<CMInStasisComponent>(uid))
                continue;

            MissBreath((uid, lost));
            if (lost.Breaths <= 0)
                _breathCaught.Add(uid);
        }

        foreach (var uid in _breathCaught)
        {
            RemComp<RMCLostBreathComponent>(uid);
        }
    }

    private void MissBreath(Entity<RMCLostBreathComponent> ent)
    {
        ent.Comp.Breaths--;
        Dirty(ent);
        DealDamage(ent, ent.Comp.DamageType, ent.Comp.Damage);
        if (_random.Prob(ent.Comp.GaspChance))
            _emote.TryEmoteWithChat(ent, ent.Comp.GaspEmote, ignoreActionBlocker: true, forceEmote: true);
    }

    private void UpdateBruised(Entity<RMCOrganComponent> organ)
    {
        if (_net.IsClient)
            return;

        if (organ.Comp.Status < RMCOrganStatus.Bruised)
        {
            RemComp<RMCBruisedOrganComponent>(organ);
            return;
        }

        if (!EnsureComp<RMCBruisedOrganComponent>(organ, out var bruised))
            bruised.NextEffects = _timing.CurTime + _random.Next(organ.Comp.EffectsEvery);
    }

    private void UpdateBruisedOrgans(TimeSpan time)
    {
        var bruisedOrgans = EntityQueryEnumerator<RMCBruisedOrganComponent, RMCOrganComponent, OrganComponent>();
        while (bruisedOrgans.MoveNext(out var uid, out var bruised, out var organ, out var inBody))
        {
            if (time < bruised.NextEffects)
                continue;

            bruised.NextEffects += organ.EffectsEvery;
            if (inBody.Body is not { } body ||
                _mobState.IsDead(body) ||
                HasComp<CMInStasisComponent>(body) ||
                IsInOrganStasis(body))
            {
                continue;
            }

            if (_lungsQuery.TryComp(uid, out var lungs))
                LungsActUp(body, lungs);

            if (_poisoningQuery.TryComp(uid, out var poisoning))
                PoisonBody(body, organ, poisoning);

            if (_brainQuery.TryComp(uid, out var brain))
                BrainActsUp(body, organ, brain);

            if (_eyesQuery.TryComp(uid, out var eyes))
                EyesActUp(body, organ, eyes);
        }
    }

    private void LungsActUp(EntityUid body, RMCLungsComponent lungs)
    {
        if (_random.Prob(lungs.CoughBloodChance))
        {
            _emote.TryEmoteWithChat(body, lungs.CoughBloodEmote, forceEmote: true);
            _bloodstream.TryModifyBloodLevel(body, -lungs.CoughBloodLoss);
        }

        if (!_random.Prob(lungs.GaspChance))
            return;

        _emote.TryEmoteWithChat(body, lungs.GaspEmote, forceEmote: true);
        AddLostBreaths(body, lungs.LostBreaths);
    }

    private void PoisonBody(EntityUid body, RMCOrganComponent organ, RMCPoisoningOrganComponent poisoning)
    {
        if (_random.Prob(poisoning.BruisedChance))
            DealDamage(body, poisoning.PoisonType, organ.Damage * poisoning.BruisedPoisonPerDamage);
        else if (organ.Status >= RMCOrganStatus.Broken && _random.Prob(poisoning.BrokenChance))
            DealDamage(body, poisoning.PoisonType, organ.Damage * poisoning.BrokenPoisonPerDamage);
    }

    private void BrainActsUp(EntityUid body, RMCOrganComponent organ, RMCBrainComponent brain)
    {
        if (_random.Prob(brain.WanderChance))
            MindWanders(body);

        if (organ.Status >= RMCOrganStatus.Broken && _random.Prob(brain.SeizureChance))
            HaveSeizure(body, brain);
    }

    private void MindWanders(EntityUid body)
    {
        foreach (var hand in _hands.EnumerateHands(body))
        {
            _hands.TryDrop(body, hand, checkActionBlocker: false);
        }

        // TODO RMC14 figure out a better way of implementing movement related issues when brain damaged
        _popup.PopupEntity(Loc.GetString("rmc-organ-brain-wander"), body, body, PopupType.MediumCaution);
    }

    private void HaveSeizure(EntityUid body, RMCBrainComponent brain)
    {
        _stun.TryParalyze(body, brain.SeizureTime, true);
        _jitter.DoJitter(body, brain.SeizureJitterTime, true);
        _popup.PopupEntity(Loc.GetString("rmc-organ-brain-seizure"), body, body, PopupType.MediumCaution);
    }

    private void DealDamage(EntityUid body, ProtoId<DamageTypePrototype> type, FixedPoint2 amount)
    {
        if (amount <= FixedPoint2.Zero || !_prototype.TryIndex(type, out var damageType))
            return;

        _damageable.TryChangeDamage(body, new DamageSpecifier(damageType, amount), true, interruptsDoAfters: false);
    }
}
