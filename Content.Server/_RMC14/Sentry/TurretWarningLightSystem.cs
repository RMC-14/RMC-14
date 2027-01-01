using Content.Server._RMC14.NPC;
using Content.Shared._RMC14.Dropship;
using Content.Shared.Light;
using Content.Shared.NPC;

namespace Content.Server._RMC14.Sentry;

public sealed partial class TurretWarningLightSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private EntityLookupSystem _entityLookup = default!;
    [Dependency] private SharedPointLightSystem _pointLight = default!;

    private readonly HashSet<Entity<TurretWarningLightSourceComponent>> _turrets = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<DropshipLandedOnPlanetEvent>(OnDropshipLandedOnPlanet, after: [typeof(RMCNPCSystem)]);

        SubscribeLocalEvent<TurretWarningLightComponent, ComponentRemove>(OnLightRemove);
        SubscribeLocalEvent<TurretWarningLightComponent, EntityTerminatingEvent>(OnLightRemove);

        SubscribeLocalEvent<TurretWarningLightSourceComponent, ComponentRemove>(OnSourceRemove);
        SubscribeLocalEvent<TurretWarningLightSourceComponent, EntityTerminatingEvent>(OnSourceRemove);
    }

    private void OnDropshipLandedOnPlanet(ref DropshipLandedOnPlanetEvent ev)
    {
        var map = Transform(ev.Dropship).MapUid;
        var lights = EntityQueryEnumerator<TurretWarningLightComponent, TransformComponent>();
        while (lights.MoveNext(out var uid, out var light, out var xform))
        {
            if (xform.MapUid != map)
                continue;

            _turrets.Clear();
            _entityLookup.GetEntitiesInRange(xform.Coordinates, light.Range, _turrets);
            foreach (var turret in _turrets)
            {
                // only the turrets at the lz the dropship landed at wake up - surely mappers won't put LZ's close enough to cause issues
                if (!HasComp<ActiveNPCComponent>(turret))
                    continue;

                light.Turrets.Add(turret);
                turret.Comp.Lights.Add(uid);
            }

            if (light.Turrets.Count > 0)
                SetLit(uid, true);
        }
    }

    private void OnLightRemove<T>(Entity<TurretWarningLightComponent> ent, ref T args)
    {
        foreach (var turret in ent.Comp.Turrets)
        {
            if (TryComp(turret, out TurretWarningLightSourceComponent? source))
                source.Lights.Remove(ent);
        }

        ent.Comp.Turrets.Clear();
    }

    private void OnSourceRemove<T>(Entity<TurretWarningLightSourceComponent> ent, ref T args)
    {
        foreach (var lightId in ent.Comp.Lights)
        {
            if (!TryComp(lightId, out TurretWarningLightComponent? light))
                continue;

            light.Turrets.Remove(ent);
            if (light.Turrets.Count == 0 && !TerminatingOrDeleted(lightId))
                SetLit(lightId, false);
        }

        ent.Comp.Lights.Clear();
    }

    private void SetLit(EntityUid light, bool lit)
    {
        _pointLight.SetEnabled(light, lit);
        _appearance.SetData(light, PoweredLightVisuals.BulbState, lit ? PoweredLightState.On : PoweredLightState.Off);
    }
}
