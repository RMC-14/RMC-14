using Content.Shared._RMC14.CCVar;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Shared._RMC14.GMRequest;

public abstract class SharedGMRequestVerbSystem : EntitySystem
{
    public override void Initialize()
    {
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(AddRequestVerb);
    }

    private void AddRequestVerb(GetVerbsEvent<Verb> args)
    {
        var cfg = IoCManager.Resolve<IConfigurationManager>();
        var requestEnabled = cfg.GetCVar(RMCCVars.RMCGMRequestEnabled);

        if (!requestEnabled)
            return;

        if (!TryComp(args.User, out ActorComponent? actor))
            return;

        // The verb shows in the context menu of yourself
        if (args.User != args.Target)
            return;

        args.Verbs.Add(GetVerb(actor.PlayerSession));
    }

    protected virtual Verb GetVerb(ICommonSession? actor)
    {
        return new Verb
        {
            Text = Loc.GetString("rmc-gm-request-verb"),
            Priority = -30,
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/group.svg.192dpi.png")),
        };
    }
}
