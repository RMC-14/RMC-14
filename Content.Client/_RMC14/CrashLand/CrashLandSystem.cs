using Content.Client._RMC14.ParaDrop;
using Content.Shared._RMC14.CrashLand;
using Content.Shared._RMC14.ParaDrop;
using Robust.Client.ComponentTrees;
using Robust.Client.GameObjects;
using Robust.Shared.Map;

namespace Content.Client._RMC14.CrashLand;

public sealed partial class CrashLandSystem : SharedCrashLandSystem
{
    [Dependency] private AnimationPlayerSystem _animPlayer = default!;
    [Dependency] private ParaDropSystem _paraDrop = default!;
    [Dependency] private SpriteTreeSystem _spriteTree = default!;

    private const string CrashingAnimationKey = "crashing-animation";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CrashLandingComponent, ComponentRemove>(OnRemove);
    }

    private void OnRemove(Entity<CrashLandingComponent> ent, ref ComponentRemove args)
    {
        _paraDrop.StopFallAnimation(ent.Owner, CrashingAnimationKey, ent.Comp.OriginalSpriteOffset);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<CrashLandableComponent, CrashLandingComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var crashLandable, out var crashLanding, out var sprite, out var xform))
        {
            if (xform.MapID == MapId.Nullspace || HasComp<SkyFallingComponent>(uid))
                continue;

            if (crashLanding.OriginalSpriteOffset == null && crashLandable.LastCrash != null &&
                !_animPlayer.HasRunningAnimation(uid, CrashingAnimationKey))
            {
                _paraDrop.PlayFallAnimation(uid, crashLandable.CrashDuration, crashLanding.RemainingTime, crashLandable.FallHeight, CrashingAnimationKey, out crashLanding.OriginalSpriteOffset);
            }

            _spriteTree.QueueTreeUpdate((uid, sprite), xform);
        }
    }
}
