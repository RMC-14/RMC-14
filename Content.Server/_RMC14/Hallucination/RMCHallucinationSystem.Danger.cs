using System.Numerics;
using Content.Shared._RMC14.Hallucination;
using Content.Shared._RMC14.Hallucination.Events;
using Content.Shared._RMC14.Marines.Squads;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Server._RMC14.Hallucination;

public sealed partial class RMCHallucinationSystem
{
    private void InitializeDanger()
    {
        SubscribeLocalEvent<RMCHallucinationDangerFlashComponent, RMCHallucinateEvent>(OnDangerFlash);
        SubscribeLocalEvent<RMCHallucinationFakeGrenadeComponent, RMCHallucinateEvent>(OnFakeGrenade);
        SubscribeLocalEvent<RMCHallucinationFakeOrbitalStrikeComponent, RMCHallucinateEvent>(OnFakeOrbitalStrike);
        SubscribeLocalEvent<RMCHallucinationFakeMortarComponent, RMCHallucinateEvent>(OnFakeMortar);
        SubscribeLocalEvent<RMCHallucinationFakeCasComponent, RMCHallucinateEvent>(OnFakeCas);
        SubscribeLocalEvent<RMCHallucinationLightFlickerComponent, RMCHallucinateEvent>(OnLightFlicker);
    }

    private void OnDangerFlash(Entity<RMCHallucinationDangerFlashComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = DangerFlash(ent.Comp, args);
    }

    private void OnFakeGrenade(Entity<RMCHallucinationFakeGrenadeComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeGrenade(args.Victim, ent.Comp);
    }

    private void OnFakeOrbitalStrike(Entity<RMCHallucinationFakeOrbitalStrikeComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeOrbitalStrike(ent.Comp, args);
    }

    private void OnFakeMortar(Entity<RMCHallucinationFakeMortarComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeMortar(ent.Comp, args);
    }

    private void OnFakeCas(Entity<RMCHallucinationFakeCasComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeCas(ent.Comp, args);
    }

    private void OnLightFlicker(Entity<RMCHallucinationLightFlickerComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = LightFlicker(ent.Comp, args);
    }

    private bool DangerFlash(RMCHallucinationDangerFlashComponent settings, in RMCHallucinateEvent args)
    {
        var ent = args.Victim;
        if (OnCooldown(args) || !TryPickFloorInView(ent, out var coords))
            return false;

        var duration = RandomTime(settings.DurationMin, settings.DurationMax);
        StartCooldown(args, duration);

        var c4 = _random.Prob(settings.C4Chance);
        SendToVictim(ent, new RMCHallucinationVisualEvent(c4 ? settings.C4Visual : settings.FireVisual, null, GetNetCoordinates(coords), duration));

        if (c4 && settings.C4BeepEvery > TimeSpan.Zero)
        {
            for (var beep = TimeSpan.Zero; beep < duration; beep += settings.C4BeepEvery)
            {
                AddStep(ent, beep, new RMCHallucinationStep { Sound = settings.C4BeepSound, Coordinates = coords });
            }
        }

        return true;
    }

    private bool FakeGrenade(Entity<RMCHallucinatingComponent> ent, RMCHallucinationFakeGrenadeComponent settings)
    {
        if (Transform(ent).GridUid is not { } grid ||
            !TryComp(grid, out MapGridComponent? gridComp) ||
            !TryGetLocalPosition(ent, grid, out var victim))
        {
            return false;
        }

        var landing = victim + _random.NextAngle().ToVec();
        if (IsBlocked((grid, gridComp), victim, landing - victim))
            landing = victim;

        var thrownFrom = landing + _random.NextAngle().ToVec() * settings.ThrowDistance;
        if (IsBlocked((grid, gridComp), landing, thrownFrom - landing))
            thrownFrom = landing;

        var landingCoords = new EntityCoordinates(grid, landing);
        SendToVictim(ent, new RMCHallucinationMovingVisualEvent(
            settings.Visual,
            null,
            GetNetCoordinates(new EntityCoordinates(grid, thrownFrom)),
            GetNetCoordinates(landingCoords),
            TimeSpan.Zero,
            settings.ThrowTime,
            settings.Fuse,
            settings.SpinSpeed));

        _audio.PlayStatic(settings.PrimeSound, ent, landingCoords);
        AddStep(ent,
            settings.ThrowTime + settings.Fuse,
            new RMCHallucinationStep { Sound = settings.ExplosionSound, Coordinates = landingCoords, Visuals = settings.Explosion });

        return true;
    }

    private bool FakeOrbitalStrike(RMCHallucinationFakeOrbitalStrikeComponent settings, in RMCHallucinateEvent args)
    {
        var ent = args.Victim;
        if (OnCooldown(args) ||
            !HasComp<SquadMemberComponent>(ent) ||
            !_planet.IsOnPlanet(Transform(ent)) ||
            settings.Warheads.Count == 0 ||
            !_prototypes.TryIndex(_random.Pick(settings.Warheads), out var warhead))
        {
            return false;
        }

        var target = OffsetFromVictim(ent, settings.TargetDistanceMin, settings.TargetDistanceMax);
        StartCooldown(args, settings.ImpactDelay + settings.CooldownPadding);

        AddStep(ent, settings.AlertDelay, new RMCHallucinationStep
        {
            Sound = settings.AlertSound,
            Message = Loc.GetString("rmc-ob-launch-detected"),
        });

        if (_area.TryGetArea(target, out _, out var area))
        {
            AddStep(ent, settings.AlertDelay, new RMCHallucinationStep
            {
                Message = Loc.GetString("rmc-ob-launch-area", ("warhead", warhead.Name), ("area", area.Name)),
            });
        }

        AddStep(ent, settings.TravelDelay, new RMCHallucinationStep
        {
            Coordinates = target,
            Sound = settings.TravelSound,
            Warning = "rmc-ob-warning-one",
            WarningAbove = "rmc-ob-warning-above-one",
            WarningChat = true,
        });

        AddStep(ent, settings.WarnTwoDelay, new RMCHallucinationStep
        {
            Coordinates = target,
            Warning = "rmc-ob-warning-two",
            WarningAbove = "rmc-ob-warning-above-two",
            WarningChat = true,
        });

        AddStep(ent, settings.WarnThreeDelay, new RMCHallucinationStep
        {
            Coordinates = target,
            Warning = "rmc-ob-warning-three",
            WarningAbove = "rmc-ob-warning-above-three",
            WarningChat = true,
        });

        AddStep(ent, settings.ImpactDelay, new RMCHallucinationStep
        {
            Coordinates = target,
            Sound = settings.ExplosionSound,
            Visuals = settings.Explosion,
        });

        for (var i = 1; i < settings.Blasts; i++)
        {
            AddStep(ent, settings.ImpactDelay + settings.BlastInterval * i, new RMCHallucinationStep
            {
                Coordinates = target.Offset(_random.NextAngle().ToVec() * _random.NextFloat(settings.BlastSpreadMin, settings.BlastSpreadMax)),
                Visuals = settings.Explosion,
            });
        }

        return true;
    }

    private bool FakeMortar(RMCHallucinationFakeMortarComponent settings, in RMCHallucinateEvent args)
    {
        var ent = args.Victim;
        if (OnCooldown(args) || !_planet.IsOnPlanet(Transform(ent)))
            return false;

        var shells = _random.Next(settings.ShellsMin, settings.ShellsMax + 1);
        var start = TimeSpan.Zero;
        for (var i = 0; i < shells; i++)
        {
            var target = OffsetFromVictim(ent, settings.TargetDistanceMin, settings.TargetDistanceMax);
            AddStep(ent, start, new RMCHallucinationStep
            {
                Coordinates = target,
                Sound = settings.TravelSound,
                Warning = "rmc-mortar-shell-warning",
                WarningAbove = "rmc-mortar-shell-warning-above",
            });

            AddStep(ent, start + settings.ImpactWarnDelay, new RMCHallucinationStep
            {
                Coordinates = target,
                Warning = "rmc-mortar-shell-impact-warning",
                WarningAbove = "rmc-mortar-shell-impact-warning-above",
            });

            AddStep(ent, start + settings.ImpactDelay, new RMCHallucinationStep
            {
                Coordinates = target,
                Sound = settings.ExplosionSound,
                Visuals = settings.Explosion,
            });

            start += RandomTime(settings.ShellIntervalMin, settings.ShellIntervalMax);
        }

        StartCooldown(args, start + settings.ImpactDelay);
        return true;
    }

    private bool FakeCas(RMCHallucinationFakeCasComponent settings, in RMCHallucinateEvent args)
    {
        var ent = args.Victim;
        if (OnCooldown(args) || !_planet.IsOnPlanet(Transform(ent)))
            return false;

        var target = OffsetFromVictim(ent, settings.TargetDistanceMin, settings.TargetDistanceMax);
        AddStep(ent, TimeSpan.Zero, new RMCHallucinationStep { Coordinates = target, Sound = settings.FireSound });

        var impact = new List<RMCHallucinationVisual> { new(settings.ImpactVisual, settings.ImpactTime) };
        for (var i = 0; i < settings.Shots; i++)
        {
            var spread = new Vector2(_random.NextFloat(-settings.Spread, settings.Spread), _random.NextFloat(-settings.Spread, settings.Spread));
            AddStep(ent, settings.FirstShotDelay + settings.ShotDelay * i, new RMCHallucinationStep
            {
                Coordinates = target.Offset(spread),
                Sound = settings.SoundEveryShots > 0 && i % settings.SoundEveryShots == 0 ? settings.ImpactSound : null,
                Visuals = impact,
            });
        }

        StartCooldown(args, settings.FirstShotDelay + settings.ShotDelay * settings.Shots);
        return true;
    }

    private bool LightFlicker(RMCHallucinationLightFlickerComponent settings, in RMCHallucinateEvent args)
    {
        var ent = args.Victim;
        if (OnCooldown(args))
            return false;

        var duration = RandomTime(settings.DurationMin, settings.DurationMax);
        StartCooldown(args, duration);
        SendToVictim(ent, new RMCHallucinationLightsEvent(
            duration,
            settings.Range,
            settings.OnMin,
            settings.OnMax,
            settings.OffMin,
            settings.OffMax,
            settings.BrownoutDepth));

        if (_random.Prob(settings.HissChance))
        {
            AddStep(ent, duration, new RMCHallucinationStep
            {
                Coordinates = OffsetFromVictim(ent, settings.HissDistanceMin, settings.HissDistanceMax),
                Sound = settings.HissSound,
            });
        }

        return true;
    }
}
