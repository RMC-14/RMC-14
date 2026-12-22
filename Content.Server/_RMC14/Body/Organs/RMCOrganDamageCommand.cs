using System.Linq;
using Content.Server.Administration;
using Content.Shared._RMC14.Body.Organs;
using Content.Shared.Administration;
using Content.Shared.Body.Components;
using Content.Shared.Body.Prototypes;
using Content.Shared.Body.Systems;
using Content.Shared.Prototypes;
using Robust.Shared.Console;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._RMC14.Body.Organs;

[AdminCommand(AdminFlags.Fun)]
public sealed partial class RMCOrganDamageCommand : LocalizedEntityCommands
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private RMCOrganSystem _organ = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    public override string Command => "rmcorgandamage";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 2 or > 3)
        {
            shell.WriteError(Help);
            return;
        }

        if (!float.TryParse(args[1], out var amount))
        {
            shell.WriteError(Loc.GetString("shell-argument-number-invalid", ("index", 2)));
            return;
        }

        EntityUid target;
        if (args.Length == 3)
        {
            if (!EntityManager.TryParseNetEntity(args[2], out var parsed))
            {
                shell.WriteError(Loc.GetString("shell-invalid-entity-uid", ("uid", args[2])));
                return;
            }

            target = parsed.Value;
        }
        else if (shell.Player?.AttachedEntity is { } player)
        {
            target = player;
        }
        else
        {
            shell.WriteError(Loc.GetString("shell-must-be-attached-to-entity"));
            return;
        }

        var slot = SharedBodySystem.GetOrganContainerId(args[0]);
        var organs = new List<Entity<RMCOrganComponent>>();
        _organ.GetOrgans(target, organs);
        foreach (var organ in organs)
        {
            if (!_container.TryGetContainingContainer((organ.Owner, null, null), out var container) ||
                container.ID != slot)
            {
                continue;
            }

            _organ.SetOrganDamage(organ.AsNullable(), organ.Comp.Damage + amount);
            var damage = organ.Comp.Damage;
            var status = organ.Comp.Status;
            shell.WriteLine(Loc.GetString("cmd-rmcorgandamage-done",
                ("organ", organ.Owner),
                ("target", target),
                ("damage", damage.Float()),
                ("status", status.ToString())));
            return;
        }

        shell.WriteError(Loc.GetString("cmd-rmcorgandamage-error-organ", ("organ", args[0]), ("target", target)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(GetOrganSlots(), Loc.GetString("cmd-rmcorgandamage-arg-organ")),
            2 => CompletionResult.FromHint(Loc.GetString("cmd-rmcorgandamage-arg-amount")),
            3 => CompletionResult.FromHintOptions(
                CompletionHelper.Components<BodyComponent>(args[2], EntityManager),
                Loc.GetString("cmd-rmcorgandamage-arg-target")),
            _ => CompletionResult.Empty,
        };
    }

    private IEnumerable<string> GetOrganSlots()
    {
        return _prototype.EnumeratePrototypes<BodyPrototype>()
            .SelectMany(body => body.Slots.Values)
            .SelectMany(part => part.Organs)
            .Where(organ => _prototype.TryIndex<EntityPrototype>(organ.Value, out var proto) &&
                            proto.HasComponent<RMCOrganComponent>())
            .Select(organ => organ.Key)
            .Distinct()
            .Order();
    }
}
