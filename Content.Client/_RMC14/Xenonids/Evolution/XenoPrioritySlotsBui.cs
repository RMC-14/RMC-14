using System.Linq;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared._RMC14.Xenonids.Hive;
using JetBrains.Annotations;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Client._RMC14.Xenonids.Evolution;

[UsedImplicitly]
public sealed partial class XenoPrioritySlotsBui : BoundUserInterface
{
    [Dependency] private IPrototypeManager _prototype = default!;

    private readonly SpriteSystem _sprite;
    private readonly XenoEvolutionSystem _xenoEvolution;
    private XenoPrioritySlotsWindow? _window;
    private Dictionary<string, int> _raffleCandidates = new();

    public XenoPrioritySlotsBui(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        _sprite = EntMan.System<SpriteSystem>();
        _xenoEvolution = EntMan.System<XenoEvolutionSystem>();
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<XenoPrioritySlotsWindow>();
        Refresh();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not XenoPrioritySlotsBuiState s)
            return;

        _raffleCandidates = s.RaffleCandidates;
        Refresh();
    }

    public void Refresh()
    {
        if (_window == null ||
            !EntMan.TryGetComponent(Owner, out HiveMemberComponent? member) ||
            member.Hive is not { } hive ||
            !EntMan.TryGetComponent(hive, out XenoHiveRaffleComponent? raffle))
        {
            return;
        }

        var used = raffle.PrioritySlots.Values.Sum();
        _window.UsedLabel.Text = $"Priority slots used: {used}/{raffle.PrioritySlotCap}";
        _window.CastesContainer.RemoveAllChildren();

        foreach (var caste in _xenoEvolution.GetPrioritySlotCastes(raffle.PrioritySlotTier))
        {
            if (!_prototype.TryIndex(caste, out var proto))
                continue;

            var count = raffle.PrioritySlots.GetValueOrDefault(caste);
            var row = new XenoPrioritySlotRow();
            row.Icon.Texture = _sprite.Frame0(proto);
            row.NameLabel.Text = proto.Name;
            row.SelectedLabel.Text = $"{_raffleCandidates.GetValueOrDefault(caste.Id)} in raffle";
            row.CountLabel.Text = count.ToString();
            row.MinusButton.Disabled = count <= 0;
            row.PlusButton.Disabled = used >= raffle.PrioritySlotCap;
            row.MinusButton.OnPressed += _ => SendPredictedMessage(new XenoPrioritySlotsChangeBuiMsg(caste, -1));
            row.PlusButton.OnPressed += _ => SendPredictedMessage(new XenoPrioritySlotsChangeBuiMsg(caste, 1));

            _window.CastesContainer.AddChild(row);
        }
    }
}
