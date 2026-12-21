using System.Linq;
using Content.Shared._RMC14.Commendations;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._RMC14.Commendations;

public sealed partial class CommendationsManager : IPostInjectInit
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    private CommendationsWindow? _receivedWindow;
    private CommendationsWindow? _givenWindow;

    private readonly List<Commendation> _commendationsReceived = new();
    private readonly List<Commendation> _commendationsGiven = new();

    private sealed record CommendationInfo(SpriteSpecifier Icon, string Name, string Description);
    private readonly Dictionary<string, CommendationInfo> _commendationsInfo =
        new(StringComparer.InvariantCultureIgnoreCase);
    private bool _commendationsInfoBuilt;

    public void PostInject()
    {
        _net.RegisterNetMessage<CommendationsMsg>(OnCommendations);
    }

    private void OnCommendations(CommendationsMsg message)
    {
        _commendationsReceived.Clear();
        _commendationsReceived.AddRange(message.CommendationsReceived.OrderByDescending(c => c.Round));

        _commendationsGiven.Clear();
        _commendationsGiven.AddRange(message.CommendationsGiven.OrderByDescending(c => c.Round));
    }

    private void BuildCommendationsInfo()
    {
        _commendationsInfo.Clear();

        var commendationSystem = _systems.GetEntitySystem<CommendationSystem>();
        var ids = commendationSystem.GetAwardableMedalIds()
            .Concat(commendationSystem.GetSpecialMedalIds())
            .Concat(commendationSystem.GetJellyIds())
            .Concat(commendationSystem.GetSpecialJellyIds());

        foreach (var id in ids)
        {
            if (!_prototype.TryIndex(id, out var proto) || string.IsNullOrWhiteSpace(proto.Name))
                continue;

            _commendationsInfo[proto.Name] = new CommendationInfo(
                new SpriteSpecifier.EntityPrototype(id),
                proto.Name,
                proto.Description);
        }
    }

    private void OpenWindow(ref CommendationsWindow? window, Action onClose, List<Commendation> commendations)
    {
        if (window != null)
        {
            window.MoveToFront();
            return;
        }

        window = new CommendationsWindow();
        window.OnClose += onClose;
        window.OpenCentered();

        foreach (var commendation in commendations)
        {
            window.AddCommendation(commendation.Type, CreateCommendationContainer(commendation));
        }
    }

    public CommendationContainer CreateCommendationContainer(Commendation commendation)
    {
        if (!_commendationsInfoBuilt)
        {
            BuildCommendationsInfo();
            _commendationsInfoBuilt = true;
        }

        var spriteSystem = IoCManager.Resolve<IEntityManager>().System<SpriteSystem>();

        var container = new CommendationContainer();
        container.Title.Text = Loc.GetString("rmc-commendation-title",
            ("round", commendation.Round),
            ("name", commendation.Name));
        container.Description.Text = Loc.GetString("rmc-commendation-description",
            ("receiver", commendation.Receiver),
            ("giver", commendation.Giver),
            ("text", commendation.Text));

        if (_commendationsInfo.TryGetValue(commendation.Name, out var info))
        {
            var tooltipText = $"[bold]{info.Name}[/bold]\n[font size=10]{info.Description}[/font]";

            container.Icon.Texture = spriteSystem.Frame0(info.Icon);
            container.Icon.Visible = true;
            container.Icon.MouseFilter = Control.MouseFilterMode.Pass;
            container.Icon.TooltipDelay = 0f;

            container.Icon.TooltipSupplier = _ =>
            {
                var label = new RichTextLabel { MaxWidth = 400 };
                label.SetMessage(FormattedMessage.FromMarkupOrThrow(tooltipText));

                var tooltip = new Tooltip();
                tooltip.GetChild(0).Children.Clear();
                tooltip.GetChild(0).Children.Add(label);

                return tooltip;
            };
        }

        return container;
    }

    public void OpenReceivedWindow()
    {
        OpenWindow(ref _receivedWindow, () => _receivedWindow = null, _commendationsReceived);
    }

    public void OpenGivenWindow()
    {
        OpenWindow(ref _givenWindow, () => _givenWindow = null, _commendationsGiven);
    }
}
