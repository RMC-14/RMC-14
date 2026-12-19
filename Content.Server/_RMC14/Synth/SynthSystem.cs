using Content.Server.Body.Systems;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._RMC14.Humanoid;
using Content.Shared._RMC14.Synth;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Explosion.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Server._RMC14.Synth;

public sealed partial class SynthSystem : SharedSynthSystem
{
    private const string GrenadeTag = "Grenade";

    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private TagSystem _tags = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TagComponent, UseInHandEvent>(OnTaggedUseInHand, before: [typeof(TriggerSystem)]);
    }

    protected override void MakeSynth(Entity<SynthComponent> ent)
    {
        base.MakeSynth(ent);

        if (TryComp<DamageableComponent>(ent.Owner, out var damageable))
            _damageable.SetDamageModifierSetId(ent.Owner, ent.Comp.NewDamageModifier, damageable);

        if (TryComp<BloodstreamComponent>(ent.Owner, out var bloodstream)) // These TryComps are so tests don't fail
        {
            // This makes it so the synth doesn't take bloodloss damage.
            _bloodstream.SetBloodLossThreshold((ent, bloodstream), 0f);
            _bloodstream.ChangeBloodReagent((ent, bloodstream), ent.Comp.NewBloodReagent);
        }

        var repOverrideComp = EnsureComp<RMCHumanoidRepresentationOverrideComponent>(ent);
        repOverrideComp.Species = ent.Comp.SpeciesName;
        Dirty(ent, repOverrideComp);

        if (!HasComp<BodyComponent>(ent.Owner))
            return;

        var organComps = _body.GetBodyOrganEntityComps<OrganComponent>(ent.Owner);

        foreach (var organ in organComps)
        {
            Del(organ); // Synths do not metabolize chems or breathe
        }

        var headSlots = _body.GetBodyChildrenOfType(ent, BodyPartType.Head);

        foreach (var part in headSlots)
        {
            var newBrain = SpawnNextToOrDrop(ent.Comp.NewBrain, ent);
            _body.AddOrganToFirstValidSlot(part.Id, newBrain);
        }

        var torsos = _body.GetBodyChildrenOfType(ent, BodyPartType.Torso);

        foreach (var part in torsos)
        {
            var newHeart = SpawnNextToOrDrop(ent.Comp.NewHeart, ent);
            if (!_body.InsertOrgan(part.Id, newHeart, ent.Comp.NewHeartSlot, part.Component))
                Del(newHeart);
        }
    }

    private void OnTaggedUseInHand(Entity<TagComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (!TryComp<SynthComponent>(args.User, out var synth) || synth.CanUseGuns)
            return;

        if (!_tags.HasTag(ent.Owner, GrenadeTag))
            return;

        if (!HasComp<OnUseTimerTriggerComponent>(ent.Owner))
            return;

        DoSynthUnableToUsePopup(args.User, ent.Owner);
        args.Handled = true;
    }
}
