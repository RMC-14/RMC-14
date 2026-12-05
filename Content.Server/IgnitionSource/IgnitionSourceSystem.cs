using Content.Server.Atmos.EntitySystems;
using Content.Shared._RMC14.CCVar;
using Content.Shared.IgnitionSource;
using Robust.Shared.Configuration;

namespace Content.Server.IgnitionSource;

public sealed partial class IgnitionSourceSystem : SharedIgnitionSourceSystem
{
    [Dependency] private readonly AtmosphereSystem _atmosphere = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    // RMC14
    [Dependency] private readonly IConfigurationManager _config = default!;

    private bool _enabled;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_config, RMCCVars.RMCEnableIgnitionSourceSystemUpdate, v => _enabled = v, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // RMC14
        if (!_enabled)
            return;

        var query = EntityQueryEnumerator<IgnitionSourceComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (!comp.Ignited)
                continue;

            if (xform.GridUid is { } gridUid)
            {
                var position = _transform.GetGridOrMapTilePosition(uid, xform);
                // TODO: Should this be happening every single tick?
                _atmosphere.HotspotExpose(gridUid, position, comp.Temperature, 50, uid, true);
            }
        }
    }
}
