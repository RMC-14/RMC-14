using Content.Shared._RMC14.Xenonids;
using Robust.Client.GameObjects;
using Robust.Client.Player;

namespace Content.Client._RMC14.Light;

public sealed partial class RMCXenoLightVisualsSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private PointLightSystem _pointLight = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RMCXenoLightVisualsComponent, ComponentStartup>(OnStartup);
    }

    private void OnStartup(Entity<RMCXenoLightVisualsComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp(ent, out PointLightComponent? light))
            return;

        ent.Comp.NormalEnergy = light.Energy;
        ent.Comp.NormalRadius = light.Radius;
    }

    // every frame because each server state for the light puts its normal values back
    public override void FrameUpdate(float frameTime)
    {
        var isXeno = HasComp<XenoComponent>(_player.LocalEntity);
        var query = EntityQueryEnumerator<RMCXenoLightVisualsComponent, PointLightComponent>();
        while (query.MoveNext(out var uid, out var visuals, out var light))
        {
            _pointLight.SetEnergy(uid, isXeno ? visuals.XenoEnergy : visuals.NormalEnergy, light);
            _pointLight.SetRadius(uid, isXeno ? visuals.XenoRadius : visuals.NormalRadius, light);
        }
    }
}
