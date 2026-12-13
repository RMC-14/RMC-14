using Content.Shared._RMC14.NightVision;
using Content.Shared._RMC14.Xenonids.Burrow;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.Ghost;
using Robust.Client.GameObjects;
using Robust.Client.Player;

namespace Content.Client._RMC14.Xenonids.Burrow;

public sealed partial class XenoBurrowSystem : SharedXenoBurrowSystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var localEntity = _player.LocalEntity;

        var burrowQuery = EntityQueryEnumerator<XenoBurrowComponent, SpriteComponent, RMCNightVisionVisibleComponent>();

        while (burrowQuery.MoveNext(out var xeno, out var burrowed, out var sprite, out var nightVision))
        {
            if (localEntity != xeno)
                sprite.Visible = !burrowed.Active;
            else
                sprite.Color = burrowed.Active ? Color.White.WithAlpha(0.4f) : Color.White;

            if (burrowed.Active && (localEntity != null &&
                (_hive.FromSameHive(xeno, localEntity.Value) || HasComp<GhostComponent>(localEntity.Value))))
                nightVision.Transparency = burrowed.NightVisionTransparencyInvisible;
            else
                nightVision.Transparency = burrowed.NightVisionTransparencyBase;
        }
    }
}
